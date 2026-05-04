using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Service
{
    public class CreateFactBookService : ICreateFactBookService
    {
        private readonly MyDBContext _context;

        public CreateFactBookService(MyDBContext context)
        {
            _context = context;
        }

        public async Task<CreateFactBook?> GetByIdAsync(int id)
        {
            return await _context.CreateFactBooks
                .Include(x => x.State)
                .Include(x => x.District)
                .Include(x => x.TemplateFormat)
                .Include(x => x.CreateFactBookDetails)
                .FirstOrDefaultAsync(x => x.Id == id);
        }

        public async Task AddAsync(CreateFactBook model)
        {
            _context.CreateFactBooks.Add(model);
            await _context.SaveChangesAsync();
        }

        public async Task AddDetailsBulkAsync(List<CreateFactBookDetails> details)
        {
            if (details == null || !details.Any())
                return;

            try
            {
                var matrixData = await _context.BookContentMatrices
                    .Where(x => x.Sub_Content != null)
                    .ToListAsync();

                details = details
                    .Where(d => !string.IsNullOrEmpty(d.FolderName))
                    .ToList();

                var finalList = new List<CreateFactBookDetails>();

                // ✅ GROUP BY FOLDER (VERY IMPORTANT)
                var groupedDetails = details
                    .GroupBy(x => x.FolderName);

                foreach (var group in groupedDetails)
                {
                    var folderName = group.Key;

                    var files = group
                        .OrderBy(x => x.UploadFileName) // ensure order
                        .ToList();

                    var matches = matrixData
                        .Where(x => x.Chapter == folderName)
                        .ToList();

                    // 🟢 CASE 1: MULTIPLE DB ROWS → MAP 1:1
                    if (matches.Count > 1)
                    {
                        for (int i = 0; i < matches.Count && i < files.Count; i++)
                        {
                            var file = files[i];
                            var match = matches[i];

                            finalList.Add(new CreateFactBookDetails
                            {
                                FactbookId = file.FactbookId,
                                FolderName = folderName,
                                Sub_Content = match.Sub_Content, // ✅ correct mapping

                                UploadFileName = file.UploadFileName,
                                UploadExcelUrl = file.UploadExcelUrl,
                                UploadDocUrl = file.UploadDocUrl,
                                UploadExcelData = file.UploadExcelData,
                                UploadTextData = file.UploadTextData,
                                UploadImageData = file.UploadImageData
                            });
                        }
                    }
                    // 🟡 CASE 2: SINGLE DB ROW → USE FILE NAME
                    else
                    {
                        foreach (var file in files)
                        {
                            finalList.Add(new CreateFactBookDetails
                            {
                                FactbookId = file.FactbookId,
                                FolderName = folderName,
                                Sub_Content = Path.GetFileNameWithoutExtension(file.UploadFileName),

                                UploadFileName = file.UploadFileName,
                                UploadExcelUrl = file.UploadExcelUrl,
                                UploadDocUrl = file.UploadDocUrl,
                                UploadExcelData = file.UploadExcelData,
                                UploadTextData = file.UploadTextData,
                                UploadImageData = file.UploadImageData
                            });
                        }
                    }
                }

                // REMOVE DUPLICATES
                finalList = finalList
                    .GroupBy(x => new { x.FactbookId, x.FolderName, x.Sub_Content })
                    .Select(g => g.First())
                    .ToList();

                await _context.CreateFactBookDetails.AddRangeAsync(finalList);
                await _context.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                throw new Exception("DB Insert failed: " + (ex.InnerException?.Message ?? ex.Message));
            }
        }

        public async Task UpdateAsync(CreateFactBook model)
        {
            _context.CreateFactBooks.Update(model);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                // 🔥 Step 1: Delete child records
                var details = await _context.CreateFactBookDetails
                    .Where(x => x.FactbookId == id)
                    .ToListAsync();

                if (details.Any())
                {
                    _context.CreateFactBookDetails.RemoveRange(details);
                }

                // 🔥 Step 2: Delete main record
                var data = await _context.CreateFactBooks.FindAsync(id);

                if (data != null)
                {
                    _context.CreateFactBooks.Remove(data);
                }

                await _context.SaveChangesAsync();

                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        public async Task<(List<CreateFactBookListDto>, int)> SearchAsync(
            int? stateId, int? districtId, int page, int pageSize)
        {
            var query = _context.CreateFactBooks
                .Include(x => x.State)
                .Include(x => x.District)
                .Include(x => x.TemplateFormat)
                .AsQueryable();

            if (stateId.HasValue)
                query = query.Where(x => x.StateId == stateId);

            if (districtId.HasValue)
                query = query.Where(x => x.DistrictId == districtId);

            int total = await query.CountAsync();

            var items = await query
                .OrderByDescending(x => x.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(x => new CreateFactBookListDto
                {
                    Id = x.Id,
                    State = x.State!.Name,
                    District = x.District!.Name,
                    TemplateFormat = x.TemplateFormat!.Name,
                    Version = x.Version,
                    CreateDate = x.CreateDate ?? DateTime.Now,
                    StateId =x.StateId,
                    DistrictId=x.DistrictId
                })
                .ToListAsync();

            return (items, total);
        }

        public async Task<string> GetNextVersionAsync(int stateId, int districtId, int templateId)
        {
            var maxVersion = await _context.CreateFactBooks
                .Where(x =>
                    x.StateId == stateId &&
                    x.DistrictId == districtId &&
                    x.TemplateFormatId == templateId &&
                    x.Version != null)
                .Select(x => x.Version)
                .ToListAsync();

            int next = 1;

            if (maxVersion.Any())
            {
                next = maxVersion
                    .Select(v => int.TryParse(v.Replace("V", ""), out int n) ? n : 0)
                    .Max() + 1;
            }

            return $"V{next}";
        }

        public async Task UpdateExcelAsync(int id, string url)
        {
            var entity = await _context.CreateFactBookDetails
                .FirstOrDefaultAsync(x => x.Id == id);

            if (entity == null) return;

            entity.UploadExcelUrl = url;

            // 🔥 Re-process Excel (IMPORTANT based on your existing logic)
            var fullPath = Path.Combine(
                Directory.GetCurrentDirectory(),
                "wwwroot",
                url.TrimStart('/')
            );

            if (System.IO.File.Exists(fullPath))
            {
                try
                {
                    using var stream = System.IO.File.Open(fullPath, FileMode.Open, FileAccess.Read);
                    using var workbook = new ClosedXML.Excel.XLWorkbook(stream);

                    var result = new List<object>();

                    foreach (var sheet in workbook.Worksheets)
                    {
                        var range = sheet.RangeUsed();
                        if (range == null) continue;

                        var rows = range.RowsUsed().ToList();
                        if (!rows.Any()) continue;

                        var headers = rows.First().Cells().Select(c => c.Value.ToString()).ToList();

                        foreach (var row in rows.Skip(1))
                        {
                            var dict = new Dictionary<string, object>();

                            for (int i = 0; i < headers.Count; i++)
                            {
                                dict[headers[i]] = row.Cell(i + 1).Value.ToString();
                            }

                            result.Add(dict);
                        }
                    }

                    var json = Newtonsoft.Json.JsonConvert.SerializeObject(result);

                    entity.UploadExcelData = json.Length > 5000
                        ? json.Substring(0, 5000)
                        : json;
                }
                catch (Exception ex)
                {
                    entity.UploadTextData = "Excel processing error: " + ex.Message;
                }
            }

            await _context.SaveChangesAsync();
        }

        public async Task UpdateDocAsync(int id, string url)
        {
            var entity = await _context.CreateFactBookDetails
                .FirstOrDefaultAsync(x => x.Id == id);

            if (entity == null) return;

            entity.UploadDocUrl = url;

            var fullPath = Path.Combine(
                Directory.GetCurrentDirectory(),
                "wwwroot",
                url.TrimStart('/')
            );

            if (System.IO.File.Exists(fullPath))
            {
                try
                {
                    using (var doc = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(fullPath, false))
                    {
                        entity.UploadTextData =
                            doc.MainDocumentPart?.Document?.Body?.InnerText ?? "";
                    }
                }
                catch (Exception ex)
                {
                    entity.UploadTextData = "Doc processing error: " + ex.Message;
                }
            }

            await _context.SaveChangesAsync();
        }

        public async Task UpdateImageAsync(int id, string url)
        {
            var entity = await _context.CreateFactBookDetails
                .FirstOrDefaultAsync(x => x.Id == id);

            if (entity == null) return;

            entity.UploadImageData = Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                ImagePath = url
            });

            await _context.SaveChangesAsync();
        }

        //Html Binding and PDF Creation        
        public async Task<List<FactBookRenderVM>> GetFactbookRenderData(int stateId, int districtId)
        {
            // Step 1: Get Factbook
            var factbook = await _context.CreateFactBooks
                .FirstOrDefaultAsync(x => x.StateId == stateId && x.DistrictId == districtId);

            if (factbook == null)
                return new List<FactBookRenderVM>();

            // Step 2: Get Details
            var details = await _context.CreateFactBookDetails
                .Where(x => x.FactbookId == factbook.Id)
                .OrderBy(x => x.Id)
                .ToListAsync();

            // Step 3: Get Template (MASTER STRUCTURE)
            var allowedChapters = new List<string>
            {
                "Cover Page",
                "B&W Cover Page",
                "Details about Book",
                "Content",                
                "Blank Page",
                "Introduction",
                "Administrative Setup",
                "Demographics",
                "Economy",
                "Market Size",
                "Life Style",
                "Infrastructure"
            };

            var template = await _context.BookContentMatrices
                .Where(x => x.Folder != null && allowedChapters.Contains(x.Chapter)) // safety
                //.Where(x => x.Folder != null) // safety
                .OrderBy(x => x.DisplayOrder) // later replace with DisplayOrder
                .ToListAsync();

            // ✅ Step 4: Normalize helper
            string Normalize(string? value)
            {
                return (value ?? "")
                    .Replace(" ", "")
                    .Trim()
                    .ToLower();
            }

            // ✅ Step 5: Dictionary (FAST lookup)           
            var detailDict = details
                .Where(x => !string.IsNullOrEmpty(x.FolderName))
                .GroupBy(x => $"{Normalize(x.FolderName ?? "")}|{Normalize(x.Sub_Content ?? "")}")
                .ToDictionary(g => g.Key, g => g.First());

            // ✅ Step 6: Mapping
            var result = template.Select(t =>
            {               
                var key = $"{Normalize(t.Folder)}|{Normalize(t.Sub_Content)}";

                detailDict.TryGetValue(key, out var match);

                return new FactBookRenderVM
                {
                    Id = t.Id,
                    Chapter = t.Chapter ?? "",
                    SubContent = t.Sub_Content ?? "",
                    ContentType = t.Content_Type ?? "",
                    Folder = t.Folder ?? "",

                    ExcelData = string.IsNullOrWhiteSpace(match?.UploadExcelData) ? null : match.UploadExcelData,
                    TextData = string.IsNullOrWhiteSpace(match?.UploadTextData) ? null : match.UploadTextData,
                    ImageData = string.IsNullOrWhiteSpace(match?.UploadImageData) ? null : match.UploadImageData,

                    CreatedDate = factbook.CreateDate ?? DateTime.Now
                };
            }).ToList();

            // ✅ Step 7: Page Numbering (FIXED LOGIC)
            int page = 3; // Cover1 + Cover2 + TOC

            foreach (var item in result)
            {
                item.PageNo = page;
                page++;
            }

            return result;
        }
    }
}
