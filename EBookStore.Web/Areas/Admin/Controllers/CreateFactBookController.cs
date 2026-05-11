using EBookStore.Web.Helper;
using EBookStore.Web.Models;
using EBookStore.Web.Service;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;

namespace EBookStore.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class CreateFactBookController : Controller
    {
        private readonly ICreateFactBookService _service;
        private readonly IBookService _bookService;
        private readonly IBookTemplateService _templateService;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IFactbookPdfV1JobService _factbookPdfV1JobService;

        public CreateFactBookController(
            ICreateFactBookService service,
            IBookService bookService,
            IBookTemplateService templateService,
            IHttpContextAccessor httpContextAccessor,
            IFactbookPdfV1JobService factbookPdfV1JobService)
        {
            _service = service;
            _bookService = bookService;
            _templateService = templateService;
            _httpContextAccessor = httpContextAccessor;
            _factbookPdfV1JobService = factbookPdfV1JobService;
        }

        public async Task<IActionResult> Index(int? stateId, int? districtId, int page = 1)
        {
            var result = await _service.SearchAsync(stateId, districtId, page, 20);

            ViewBag.States = await _bookService.GetActiveStatesAsync();
            ViewBag.StateId = stateId;
            ViewBag.DistrictId = districtId;
            ViewBag.Page = page;
            ViewBag.Total = result.Total;

            return View(result.Items);
        }

        public async Task<IActionResult> CreateEdit(int id = 0, string mode = "edit")
        {
            var model = id == 0
                ? new Models.CreateFactBook()
                : await _service.GetByIdAsync(id) ?? new Models.CreateFactBook();

            ViewBag.Mode = mode;
            ViewBag.States = await _bookService.GetActiveStatesAsync();
            ViewBag.TemplateFormats =
                (await _templateService.SearchAsync(null, 1, 100)).Items;

            // ✅ KEY CHANGE
            if (id == 0)
                return PartialView("_FactBookAdd", model);
            else
                return PartialView("_FactBookEditView", model);
        }

        [HttpGet]
        public async Task<IActionResult> GetDistrictsByState(int stateId)
        {
            var districts = await _bookService.GetActiveDistrictsAsync(stateId);
            return Json(districts.Select(d => new { d.Id, d.Name }));
        }

        private async Task ProcessExtractedFolderSafe(string rootPath, int factbookId)
        {
            var files = Directory.GetFiles(rootPath, "*.*", SearchOption.AllDirectories);

            const int batchSize = 10;
            var batch = new List<CreateFactBookDetails>();

            // ✅ Move outside loop (performance)
            var allowed = new[] { ".xlsx", ".xls", ".docx", ".jpg", ".jpeg", ".png" };

            foreach (var file in files)
            {
                var ext = Path.GetExtension(file).ToLower();

                // ✅ Case-insensitive skip
                //if (file.ToLower().Contains("abbreviations") || file.ToLower().Contains("sources"))
                //    continue;

                if (!allowed.Contains(ext)) continue;

                var directoryPath = Path.GetDirectoryName(file);
                var folderName = directoryPath != null
                    ? new DirectoryInfo(directoryPath).Name
                    : "Unknown";

                var detail = new CreateFactBookDetails
                {
                    FactbookId = factbookId,
                    FolderName = folderName,
                    UploadFileName = Path.GetFileName(file),
                    UploadExcelUrl = GetRelativePath(file)
                };

                try
                {
                    ProcessFileByType(detail, file, ext);
                }
                catch (Exception ex)
                {
                    detail.UploadTextData = "Error: " + ex.Message;

                    // 🔥 Optional logging
                    Console.WriteLine($"File error: {file} | {ex.Message}");
                }

                batch.Add(detail);

                // 🔥 Batch insert
                if (batch.Count >= batchSize)
                {
                    await _service.AddDetailsBulkAsync(batch);
                    batch.Clear();
                }
            }

            // 🔥 Insert remaining
            if (batch.Any())
            {
                await _service.AddDetailsBulkAsync(batch);
            }
        }

        private bool IsValidExcel(string filePath)
        {
            try
            {
                using (var stream = System.IO.File.Open(filePath, FileMode.Open, FileAccess.Read))
                using (var wb = new ClosedXML.Excel.XLWorkbook(stream))
                {
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private void ProcessFileByType(CreateFactBookDetails detail, string path, string ext)
        {
            try
            {
                if (ext == ".xlsx")
                {
                    if (IsValidExcel(path))
                    {
                        var json = ReadExcelAsJson(path);

                        detail.UploadExcelData = json;
                    }
                    else
                        detail.UploadTextData = "Invalid or corrupted Excel file";
                }
                else if (ext == ".xls")
                {
                    detail.UploadTextData = ".xls format not supported. Please use .xlsx";
                }

                else if (ext == ".docx")
                    detail.UploadTextData = ReadWordFile(path);

                else if (ext == ".jpg" || ext == ".jpeg" || ext == ".png")
                    detail.UploadImageData = JsonConvert.SerializeObject(new
                    {
                        ImagePath = GetRelativePath(path)
                    });
            }
            catch (Exception ex)
            {
                detail.UploadTextData = $"Processing failed: {ex.Message}";
            }
        }

        private string GetRelativePath(string fullPath)
        {
            return fullPath
                .Replace(Path.Combine(Directory.GetCurrentDirectory(), "wwwroot"), "")
                .Replace("\\", "/");
        }

        private string SanitizeFolderName(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');

            return name.Replace(" ", "_");
        }

        public string ReadExcelAsJson(string filePath)
        {
            using var stream = System.IO.File.Open(filePath, FileMode.Open, FileAccess.Read);
            using var workbook = new ClosedXML.Excel.XLWorkbook(stream);
            var result = new List<object>();

            foreach (var sheet in workbook.Worksheets)
            {
                var range = sheet.RangeUsed();
                if (range == null) continue;

                var rows = range.RowsUsed().ToList();
                if (!rows.Any()) continue;

                var headerRowIndex = FindFactbookHeaderRow(rows);
                var headerRows = GetFactbookHeaderRows(rows, headerRowIndex);
                var headers = BuildFactbookHeaders(headerRows, range.ColumnCount());
                var data = new List<Dictionary<string, object>>();

                foreach (var row in rows.Skip(headerRowIndex + headerRows.Count))
                {
                    var dict = new Dictionary<string, object>();

                    for (int i = 0; i < headers.Count; i++)
                    {
                        dict[headers[i]] = row.Cell(i + 1).GetFormattedString();
                    }

                    data.Add(dict);
                }

                result.Add(new
                {
                    name = sheet.Name,
                    data
                });
            }

            return Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                worksheets = result
            });
        }

        private static int FindFactbookHeaderRow(List<ClosedXML.Excel.IXLRangeRow> rows)
        {
            var scanCount = Math.Min(rows.Count, 8);
            var bestIndex = 0;
            var bestScore = -1;

            for (var i = 0; i < scanCount; i++)
            {
                var values = rows[i].Cells().Select(c => c.GetString().Trim()).ToList();
                var score = values.Count(x => !string.IsNullOrWhiteSpace(x));
                if (values.Take(4).Any(x => MatchesFactbookHeaderSeed(x)))
                    score += 100;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        private static List<ClosedXML.Excel.IXLRangeRow> GetFactbookHeaderRows(List<ClosedXML.Excel.IXLRangeRow> rows, int headerRowIndex)
        {
            var headerRows = new List<ClosedXML.Excel.IXLRangeRow> { rows[headerRowIndex] };
            for (var i = headerRowIndex + 1; i < Math.Min(rows.Count, headerRowIndex + 3); i++)
            {
                var firstFour = rows[i].Cells().Take(4).Select(c => c.GetString().Trim()).ToList();
                var hasLeadingData = firstFour.Any(x => !string.IsNullOrWhiteSpace(x));
                var hasSubHeaders = rows[i].Cells().Skip(4).Any(c => !string.IsNullOrWhiteSpace(c.GetString()));
                if (!hasLeadingData && hasSubHeaders)
                    headerRows.Add(rows[i]);
                else
                    break;
            }

            return headerRows;
        }

        private static List<string> BuildFactbookHeaders(List<ClosedXML.Excel.IXLRangeRow> headerRows, int columnCount)
        {
            var headers = new List<string>();
            var previousByLevel = new string[headerRows.Count];

            for (var col = 1; col <= columnCount; col++)
            {
                var parts = new List<string>();
                for (var level = 0; level < headerRows.Count; level++)
                {
                    var value = headerRows[level].Cell(col).GetString().Trim();
                    if (!string.IsNullOrWhiteSpace(value))
                        previousByLevel[level] = value;
                    else if (level == 0 && !string.IsNullOrWhiteSpace(previousByLevel[level]) && col > 4)
                        value = previousByLevel[level];

                    if (!string.IsNullOrWhiteSpace(value) && !parts.Contains(value, StringComparer.OrdinalIgnoreCase))
                        parts.Add(value);
                }

                var header = parts.Count == 0 ? $"Column{col}" : string.Join(" - ", parts);
                header = MakeUniqueFactbookHeader(headers, header);
                headers.Add(header);
            }

            return headers;
        }

        private static string MakeUniqueFactbookHeader(List<string> headers, string header)
        {
            if (!headers.Contains(header, StringComparer.OrdinalIgnoreCase))
                return header;

            var index = 2;
            while (headers.Contains($"{header}_{index}", StringComparer.OrdinalIgnoreCase))
                index++;

            return $"{header}_{index}";
        }

        private static bool MatchesFactbookHeaderSeed(string value)
        {
            return value.Equals("State", StringComparison.OrdinalIgnoreCase) ||
                   value.Equals("States", StringComparison.OrdinalIgnoreCase) ||
                   value.Equals("District", StringComparison.OrdinalIgnoreCase) ||
                   value.Equals("Districts", StringComparison.OrdinalIgnoreCase);
        }

        //public string ReadExcelAsJson(string filePath)
        //{
        //    using var stream = System.IO.File.Open(filePath, FileMode.Open, FileAccess.Read);
        //    using var workbook = new ClosedXML.Excel.XLWorkbook(stream);

        //    var result = new List<Dictionary<string, string>>();

        //    foreach (var sheet in workbook.Worksheets)
        //    {
        //        var range = sheet.RangeUsed();
        //        if (range == null) continue;

        //        var rows = range.RowsUsed().ToList();

        //        // Skip title + empty row → start from header
        //        var headerRow = rows[2];   // Row 3
        //        var dataRow = rows[3];     // Row 4

        //        var headers = headerRow.Cells().Select(c => c.GetValue<string>().Trim()).ToList();
        //        var values = dataRow.Cells().Select(c => c.GetValue<string>().Trim()).ToList();

        //        var dict = new Dictionary<string, string>();

        //        // ✅ First 2 columns (normal)
        //        dict["States"] = values[0];
        //        dict["Districts"] = values[1];

        //        // ✅ Remaining columns (PAIR LOGIC)
        //        for (int i = 2; i < headers.Count; i += 2)
        //        {
        //            var key = headers[i];
        //            var value = (i + 1 < values.Count) ? values[i + 1] : "";

        //            if (!string.IsNullOrWhiteSpace(key))
        //            {
        //                dict[key] = value;
        //            }
        //        }

        //        result.Add(dict);
        //    }

        //    return JsonConvert.SerializeObject(result);
        //}

        public string ReadWordFile(string filePath)
        {
            using (var doc = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(filePath, false))
            {
                return doc.MainDocumentPart?.Document?.Body?.InnerText ?? "";
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(CreateFactBook model)
        {
            try
            {
                // 🔥 ALWAYS CREATE NEW VERSION
                model.Version = await _service.GetNextVersionAsync(
                    model.StateId,
                    model.DistrictId,
                    model.TemplateFormatId
                );

                model.CreateDate = DateTime.Now;

                if (model.Id == 0 && (model.ExcelFiles == null || !model.ExcelFiles.Any()))
                    ModelState.AddModelError("ExcelFiles", "Upload file is required.");

                if (!ModelState.IsValid)
                {
                    ViewBag.Mode = "edit";
                    ViewBag.States = await _bookService.GetActiveStatesAsync();
                    ViewBag.TemplateFormats =
                        (await _templateService.SearchAsync(null, 1, 100)).Items;

                    var html = await this.RenderViewAsync("_CreateEdit", model, true);
                    return Json(new { success = false, validation = true, html });
                }

                // ================= CREATE FOLDER =================
                string basePath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot/upload/factbook");

                string stateFolder = "";
                string districtFolder = "";

                if (model.StateId > 0)
                {
                    var state = (await _bookService.GetActiveStatesAsync())
                        .FirstOrDefault(x => x.Id == model.StateId);

                    stateFolder = Path.Combine(basePath, SanitizeFolderName(state?.Name ?? "State"));
                    Directory.CreateDirectory(stateFolder);
                }

                if (model.DistrictId > 0 && !string.IsNullOrEmpty(stateFolder))
                {
                    var district = (await _bookService.GetActiveDistrictsAsync(model.StateId))
                        .FirstOrDefault(x => x.Id == model.DistrictId);

                    districtFolder = Path.Combine(stateFolder, SanitizeFolderName(district?.Name ?? "District"));
                    Directory.CreateDirectory(districtFolder);
                }

                string uploadPath = !string.IsNullOrEmpty(districtFolder)
                    ? districtFolder
                    : (!string.IsNullOrEmpty(stateFolder) ? stateFolder : basePath);

                Directory.CreateDirectory(uploadPath);

                // ================= SAVE MAIN =================
                model.Id = 0;
                await _service.AddAsync(model);
                //if (model.Id == 0)
                //    await _service.AddAsync(model);
                //else
                //    await _service.UpdateAsync(model);

                // ================= PROCESS FILES =================
                foreach (var file in model.ExcelFiles ?? new List<IFormFile>())
                {
                    var ext = Path.GetExtension(file.FileName).ToLower();

                    // ================= ZIP =================
                    if (ext == ".zip")
                    {
                        var zipName = $"{Guid.NewGuid()}_{Path.GetFileName(file.FileName)}";
                        var zipPath = Path.Combine(uploadPath, zipName);

                        using (var fs = new FileStream(zipPath, FileMode.Create))
                            await file.CopyToAsync(fs);

                        var extractPath = Path.Combine(uploadPath, "unzipped_" + Guid.NewGuid());

                        if (Directory.Exists(extractPath))
                            Directory.Delete(extractPath, true);

                        Directory.CreateDirectory(extractPath);

                        try
                        {
                            System.IO.Compression.ZipFile.ExtractToDirectory(zipPath, extractPath, true);
                        }
                        catch (Exception ex)
                        {
                            throw new Exception("ZIP extraction failed: " + ex.Message);
                        }

                        // 🔥 FIX: detect actual root folder
                        var rootDir = Directory.GetDirectories(extractPath).FirstOrDefault() ?? extractPath;

                        await ProcessExtractedFolderSafe(rootDir, model.Id);
                    }
                    else
                    {
                        var fileName = $"{Guid.NewGuid()}_{Path.GetFileName(file.FileName)}";
                        var fullPath = Path.Combine(uploadPath, fileName);

                        using (var fs = new FileStream(fullPath, FileMode.Create))
                            await file.CopyToAsync(fs);

                        var fileUrl = GetRelativePath(fullPath);

                        var detail = new CreateFactBookDetails
                        {
                            FactbookId = model.Id,
                            FolderName = Path.GetFileNameWithoutExtension(file.FileName),
                            Sub_Content = Path.GetFileNameWithoutExtension(file.FileName),
                            UploadFileName = file.FileName,
                            UploadExcelUrl = fileUrl
                        };

                        ProcessFileByType(detail, fullPath, ext);

                        // 🔥 SAVE TO DB
                        await _service.AddDetailsBulkAsync(new List<CreateFactBookDetails> { detail });
                    }
                }                

                return Json(new
                {
                    success = true,
                    message = "Fact Book created successfully"
                });
            }
            catch (Exception ex)
            {
                return Json(new
                {
                    success = false,
                    message = ex.Message,
                    inner = ex.InnerException?.Message
                });
            }
        }

        [HttpPost]
        public async Task<IActionResult> Delete(int id)
        {
            try
            {
                await _service.DeleteAsync(id);

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                return Json(new
                {
                    success = false,
                    message = ex.Message
                });
            }
        }

        [HttpPost]
        public async Task<IActionResult> UpdateDetails()
        {
            try
            {
                foreach (var file in Request.Form.Files)
                {
                    if (file.Length == 0) continue;

                    var key = file.Name; // Excel_45, Doc_45, Image_45
                    int id = int.Parse(key.Split('_')[1]);

                    string folder = "upload/factbook/updated/";
                    Directory.CreateDirectory(Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", folder));

                    string fileName = $"{Guid.NewGuid()}_{file.FileName}";
                    string fullPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", folder, fileName);

                    using (var stream = new FileStream(fullPath, FileMode.Create))
                        await file.CopyToAsync(stream);

                    string fileUrl = "/" + folder + fileName;

                    // 🔥 Update based on type
                    if (key.StartsWith("Excel_"))
                        await _service.UpdateExcelAsync(id, fileUrl);

                    if (key.StartsWith("Doc_"))
                        await _service.UpdateDocAsync(id, fileUrl);

                    if (key.StartsWith("Image_"))
                        await _service.UpdateImageAsync(id, fileUrl);
                }

                return Json(new { success = true, message = "Updated successfully" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        //Html Binding and PDF Creation
        public async Task<IActionResult> Factbook(int stateId, int districtId)
        {
            // ✅ Step 0: Store for JS (PDF button)
            ViewBag.StateId = stateId;
            ViewBag.DistrictId = districtId;

            // ✅ Step 1: Get content
            var data = await _service.GetFactbookRenderData(stateId, districtId);

            // ✅ Step 2: Get State & District (SAFE)
            var states = await _bookService.GetActiveStatesAsync();
            var districts = await _bookService.GetActiveDistrictsAsync(stateId);

            var state = states?.FirstOrDefault(x => x.Id == stateId);
            var district = districts?.FirstOrDefault(x => x.Id == districtId);

            // ✅ Step 3: Build Cover (FULL SAFE)
            var cover = new FactBookCoverVM
            {
                StateName = state?.Name ?? "Unknown State",
                DistrictName = district?.Name ?? "Unknown District",

                CoverImagePath = !string.IsNullOrWhiteSpace(state?.StateImage)
                    ? state.StateImage
                    : "/img/default-cover.png",

                MapImagePath = !string.IsNullOrWhiteSpace(state?.StateMap)
                    ? state.StateMap
                    : "/img/default-map.svg", // ✅ FIXED

                MonthYear = data != null && data.Any()
                    ? data.First().CreatedDate.ToString("MMMM, yyyy")
                    : DateTime.Now.ToString("MMMM, yyyy")
            };

            // ✅ Step 4: Final ViewModel
            var vm = new FactBookPageVM
            {
                Cover = cover,
                Items = data ?? new List<FactBookRenderVM>()
            };

            return View("Factbook", vm);
        }

        [HttpPost]
        public async Task<IActionResult> StartFactbookPdfV1(int factbookId)
        {
            try
            {
                if (factbookId <= 0)
                    return Json(new { success = false, message = "Factbook is required." });

                var job = await _factbookPdfV1JobService.StartAsync(factbookId);

                return Json(new
                {
                    success = true,
                    factbookId = job.FactbookId,
                    jobId = job.Id,
                    status = job.Status,
                    message = "FactBook V1 PDF generation started."
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetFactbookPdfV1JobStatus(int jobId)
        {
            var status = await _factbookPdfV1JobService.GetStatusAsync(jobId);
            if (status == null)
                return Json(new { success = false, message = "Job not found." });

            return Json(new { success = true, job = status });
        }

        [HttpGet]
        public async Task<IActionResult> DownloadFactbookPdfV1(int jobId)
        {
            var status = await _factbookPdfV1JobService.GetStatusAsync(jobId);
            if (status == null || string.IsNullOrWhiteSpace(status.OutputFilePath))
                return NotFound("Generated PDF not found.");

            return Redirect(status.OutputFilePath);
        }
    }
}
