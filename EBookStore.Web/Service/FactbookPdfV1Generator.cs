using System.Text;
using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using EBookStore.Web.Data;
using EBookStore.Web.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Playwright;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PdfSharpCore.Pdf;
using PdfSharpCore.Pdf.IO;

namespace EBookStore.Web.Service
{
    public partial class FactbookPdfV1Generator
    {
        private readonly MyDBContext _context;
        private readonly IWebHostEnvironment _environment;

        public FactbookPdfV1Generator(MyDBContext context, IWebHostEnvironment environment)
        {
            _context = context;
            _environment = environment;
        }

        public async Task GenerateAsync(int jobId, CancellationToken cancellationToken)
        {
            var job = await _context.BookGenerationJobs.FirstOrDefaultAsync(x => x.Id == jobId, cancellationToken);
            if (job == null) return;

            try
            {
                await UpdateJobAsync(job, "Running", "Loading factbook data", 5, cancellationToken);

                if (!job.FactbookId.HasValue)
                    throw new InvalidOperationException("PDF job is missing FactbookId.");

                var factbook = await _context.CreateFactBooks
                    .FirstOrDefaultAsync(x => x.Id == job.FactbookId.Value, cancellationToken);

                if (factbook == null)
                    throw new InvalidOperationException("Selected factbook was not found.");

                job.StateId = factbook.StateId;
                job.DistrictId = factbook.DistrictId;
                await _context.SaveChangesAsync(cancellationToken);

                var state = await _context.States.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == job.StateId, cancellationToken);
                var district = await _context.Districts.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == job.DistrictId, cancellationToken);
                var theme = await LoadThemeAsync(job.StateId, job.DistrictId, cancellationToken);

                var details = await _context.CreateFactBookDetails.AsNoTracking()
                    .Where(x => x.FactbookId == factbook.Id)
                    .OrderBy(x => x.Id)
                    .ToListAsync(cancellationToken);

                var contentMatrix = await _context.BookContentMatrices.AsNoTracking()
                    .OrderBy(x => x.DisplayOrder)
                    .ThenBy(x => x.Id)
                    .ToListAsync(cancellationToken);
                var chapters = BuildChapterRenderRequests(details, contentMatrix);
                await ValidateRenderingConfigurationAsync(job.Id, chapters, contentMatrix, cancellationToken);

                var tempDir = Path.Combine(_environment.WebRootPath, "generated-books-temp", job.Id.ToString());
                var finalDir = Path.Combine(
                    _environment.WebRootPath,
                    "generated-books",
                    job.StateId.ToString(),
                    job.DistrictId.ToString(),
                    factbook.Id.ToString());
                Directory.CreateDirectory(tempDir);
                Directory.CreateDirectory(finalDir);

                var chapterPdfs = new List<string>();
                var pageRanges = new List<ChapterPageRange>();

                await UpdateJobAsync(job, "Running", "Rendering chapter PDFs", 15, cancellationToken);

                using var playwright = await Playwright.CreateAsync();
                await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
                {
                    Headless = true
                });

                for (var i = 0; i < chapters.Count; i++)
                {
                    var chapter = chapters[i];
                    var chapterPdf = Path.Combine(tempDir, $"{chapter.FileCode}.pdf");

                    try
                    {
                        if (chapter.Title == "Contents")
                        {
                            chapterPdfs.Add(chapterPdf);
                            pageRanges.Add(new ChapterPageRange(chapter.Title, 1));
                        }
                        else
                        {
                            var html = BuildChapterHtml(chapter, state, district, theme, 1);
                            await RenderPdfAsync(browser, html, chapterPdf, cancellationToken);

                            var pageCount = CountPages(chapterPdf);
                            chapterPdfs.Add(chapterPdf);
                            pageRanges.Add(new ChapterPageRange(chapter.Title, pageCount));
                        }
                    }
                    catch (Exception ex)
                    {
                        await AddLogAsync(job.Id, "Warning", chapter.Title, chapter.FileCode,
                            $"Chapter failed and was replaced with an error page: {chapter.Title}", ex, cancellationToken);

                        var errorHtml = BuildErrorHtml(chapter.Title, ex.Message, state, district, theme, 1);
                        await RenderPdfAsync(browser, errorHtml, chapterPdf, cancellationToken);

                        var pageCount = CountPages(chapterPdf);
                        chapterPdfs.Add(chapterPdf);
                        pageRanges.Add(new ChapterPageRange(chapter.Title, pageCount));
                    }

                    var progress = 15 + (int)Math.Round(((i + 1) / (double)chapters.Count) * 55);
                    await UpdateJobAsync(job, "Running", $"Rendered {chapter.Title}", progress, cancellationToken);
                }

                await UpdateJobAsync(job, "Running", "Regenerating contents page numbers", 75, cancellationToken);

                var contentsIndex = chapters.FindIndex(x => x.Title == "Contents");
                if (contentsIndex < 0)
                    throw new InvalidOperationException("Contents chapter is not configured.");
                var contentsChapter = chapters[contentsIndex];
                var contentsPath = Path.Combine(tempDir, $"{contentsChapter.FileCode}.pdf");
                var contentsHtml = BuildGeneratedContentsHtml(pageRanges, contentsChapter.Detail, contentMatrix, state, district, theme, 1);
                await RenderPdfAsync(browser, contentsHtml, contentsPath, cancellationToken);

                var contentsPageCount = CountPages(contentsPath);
                if (contentsIndex >= 0)
                    pageRanges[contentsIndex] = new ChapterPageRange(pageRanges[contentsIndex].Title, contentsPageCount);

                await UpdateJobAsync(job, "Running", "Applying final page numbering", 84, cancellationToken);

                var runningPage = 1;
                for (var i = 0; i < chapters.Count; i++)
                {
                    var chapter = chapters[i];
                    var chapterPdf = Path.Combine(tempDir, $"{chapter.FileCode}.pdf");
                    string html;

                    if (chapter.Title == "Contents")
                    {
                        html = BuildGeneratedContentsHtml(pageRanges, chapter.Detail, contentMatrix, state, district, theme, runningPage);
                    }
                    else
                    {
                        html = BuildChapterHtml(chapter, state, district, theme, runningPage);
                    }

                    await RenderPdfAsync(browser, html, chapterPdf, cancellationToken);
                    runningPage += Math.Max(pageRanges[i].PageCount, 1);
                }

                await UpdateJobAsync(job, "Running", "Merging final PDF", 90, cancellationToken);

                var timestamp = DateTime.Now.ToString("yyyyMMddHHmmss");
                var finalPath = Path.Combine(finalDir, $"factbook-{factbook.Id}-{job.StateId}-{job.DistrictId}-{timestamp}.pdf");
                MergePdfs(chapterPdfs, finalPath);

                var warnings = await _context.BookGenerationLogs
                    .AnyAsync(x => x.JobId == job.Id && x.Level == "Warning", cancellationToken);

                job.Status = warnings ? "CompletedWithWarnings" : "Completed";
                job.CurrentStep = "Completed";
                job.ProgressPercent = 100;
                job.OutputFilePath = "/" + Path.GetRelativePath(_environment.WebRootPath, finalPath).Replace("\\", "/");
                job.CompletedAt = DateTime.Now;
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                job.Status = "Failed";
                job.CurrentStep = "Failed";
                job.ErrorMessage = ex.Message;
                job.CompletedAt = DateTime.Now;
                await _context.SaveChangesAsync(CancellationToken.None);

                await AddLogAsync(job.Id, "Error", null, null, "PDF V1 generation failed.", ex, CancellationToken.None);
            }
        }

        private async Task<PdfThemeConfig> LoadThemeAsync(int stateId, int districtId, CancellationToken cancellationToken)
        {
            return await _context.PdfThemeConfigs.AsNoTracking()
                .Where(x => x.IsActive && (x.StateId == stateId || x.StateId == null) && (x.DistrictId == districtId || x.DistrictId == null))
                .OrderByDescending(x => x.StateId.HasValue)
                .ThenByDescending(x => x.DistrictId.HasValue)
                .FirstOrDefaultAsync(cancellationToken)
                ?? new PdfThemeConfig();
        }

        private static CreateFactBookDetails? FindDetail(List<CreateFactBookDetails> details, params string[] terms)
        {
            return details.FirstOrDefault(x =>
            {
                var haystack = $"{x.FolderName} {x.Sub_Content} {x.UploadFileName}".ToLowerInvariant();
                return terms.Any(t => haystack.Contains(t.ToLowerInvariant()));
            });
        }

        private static CreateFactBookDetails? FindDetailExcluding(List<CreateFactBookDetails> details, string[] terms, params string[] excludeTerms)
        {
            return details.FirstOrDefault(x =>
            {
                var haystack = $"{x.FolderName} {x.Sub_Content} {x.UploadFileName}".ToLowerInvariant();
                return terms.Any(t => haystack.Contains(t.ToLowerInvariant())) &&
                       !excludeTerms.Any(t => haystack.Contains(t.ToLowerInvariant()));
            });
        }

        private static List<ChapterRenderRequest> BuildChapterRenderRequests(List<CreateFactBookDetails> details, List<BookContentMatrix> contentMatrix)
        {
            var fallback = BuildDefaultChapterRenderRequests(details);
            var byTitle = fallback.ToDictionary(x => x.Title, StringComparer.OrdinalIgnoreCase);
            var chapters = new List<ChapterRenderRequest>
            {
                byTitle["Cover"],
                byTitle["B&W Cover Page"],
                byTitle["Contents"]
            };

            var matrixChapters = contentMatrix
                .Select(x => CanonicalChapterTitle(x.Chapter))
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(x => !IsFrontMatterContentsRange(x))
                .ToList();

            if (matrixChapters.Count == 0)
            {
                chapters.AddRange(fallback.Where(x => !IsFrontMatterContentsRange(x.Title)));
                return chapters;
            }

            foreach (var chapterTitle in matrixChapters)
            {
                if (byTitle.TryGetValue(chapterTitle, out var chapter) &&
                    !chapters.Any(x => x.Title.Equals(chapter.Title, StringComparison.OrdinalIgnoreCase)))
                {
                    chapters.Add(chapter);
                }
            }

            return chapters;
        }

        private static List<ChapterRenderRequest> BuildDefaultChapterRenderRequests(List<CreateFactBookDetails> details)
        {
            return new List<ChapterRenderRequest>
            {
                new("01-cover", "Cover", FindDetailExcluding(details, new[] { "coverpage", "cover page", "coverfront", "front cover", "half tile", "htp", "00. half" }, "b&w", "b & w", "black white", "black and white", "bw cover")),
                new("02-bw-cover", "B&W Cover Page", FindDetail(details, "b&w cover page", "b & w cover page", "black and white cover", "black white cover", "coverfront_b&w", "bw cover page")),
                new("03-contents", "Contents", FindDetail(details, "contents", "content", "00. contents")),
                new("04-introduction", "Introduction", FindDetail(details, "introductionoverview", "introduction overview", "overview"), FindDetail(details, "introductionstatistics", "introduction statistics", "statistics")),
                new("05-administrative-setup", "Administrative Setup", FindDetail(details, "administrative setup", "administrative", "admin setup")),
                new("06-demographics", "Demographics", FindDetail(details, "demographics", "demographic", "population")),
                new("07-economy", "Economy", FindDetail(details, "economy", "economic", "gddp")),
                new("08-market-size", "Market Size", FindDetail(details, "market size", "market", "expenditure")),
                new("09-life-style", "Life Style", FindDetail(details, "life style", "lifestyle", "life", "style")),
                new("10-infrastructure", "Infrastructure", FindDetail(details, "infrastructure", "07. infrastructure")),
                new("11-industries", "Industries", FindDetail(details, "industries", "industry", "industriesjsondata", "08. industries")),
                new("12-labour-workforce", "Labour and Workforce", FindDetail(details, "labour", "labor", "workforce", "laborandworkforcejson", "09. labour")),
                new("13-agriculture", "Agriculture", FindDetail(details, "agriculture", "agriculturejson", "10. agriculture")),
                new("14-education", "Education", FindDetail(details, "education", "educationjson", "11. education")),
                new("15-health", "Health", FindDetail(details, "health", "healthjson", "12. health")),
                new("16-environment-pollution", "Environment and Pollution", FindDetail(details, "environment", "pollution", "envpolljson", "environment and pollution", "13. environment")),
                new("17-housing", "Housing", FindDetail(details, "housing", "housingjson", "14. housing")),
                new("18-crime-law", "Crime & Law", FindDetail(details, "crime", "law", "crimeandlawjson", "crime and law")),
                new("19-social-welfare-scheme", "Social and Welfare Scheme", FindDetail(details, "social and welfare", "social welfare", "social", "15. social")),
                new("20-electoral", "Electoral", FindDetail(details, "electoral", "16. electoral")),
                new("21-annexure-i", "Annexure-I", FindDetail(details, "annexure-i", "annexure i", "annexure", "17. annexure"))
            };
        }

        private async Task ValidateRenderingConfigurationAsync(
            int jobId,
            List<ChapterRenderRequest> chapters,
            List<BookContentMatrix> contentMatrix,
            CancellationToken cancellationToken)
        {
            if (contentMatrix.Count == 0)
            {
                await AddLogAsync(jobId, "Warning", null, "BookContentMatrix",
                    "BookContentMatrix has no rows. Renderer used default chapter order.", null, cancellationToken);
                return;
            }

            var configuredChapters = contentMatrix
                .Select(x => CanonicalChapterTitle(x.Chapter))
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(x => !IsFrontMatterContentsRange(x))
                .ToList();

            foreach (var chapterTitle in configuredChapters)
            {
                var chapter = chapters.FirstOrDefault(x => x.Title.Equals(chapterTitle, StringComparison.OrdinalIgnoreCase));
                if (chapter == null)
                {
                    await AddLogAsync(jobId, "Warning", chapterTitle, "BookContentMatrix",
                        $"BookContentMatrix chapter '{chapterTitle}' is configured but no renderer mapping exists.", null, cancellationToken);
                    continue;
                }

                if (ChapterRequiresPrimaryData(chapter) && chapter.Detail == null && chapter.SecondaryDetail == null)
                {
                    await AddLogAsync(jobId, "Warning", chapter.Title, chapter.FileCode,
                        $"No uploaded Excel/JSON/MySQL data was found for configured chapter '{chapter.Title}'. No placeholder data will be generated.", null, cancellationToken);
                }
            }

            foreach (var row in contentMatrix.Where(RequiresMatrixDataSource))
            {
                var chapterTitle = CanonicalChapterTitle(row.Chapter);
                if (string.IsNullOrWhiteSpace(row.Excel_Sheet) && string.IsNullOrWhiteSpace(row.Folder))
                {
                    await AddLogAsync(jobId, "Warning", chapterTitle, "BookContentMatrix",
                        $"BookContentMatrix row '{row.Sub_Content ?? row.Details ?? row.Chapter}' requires data but has no Excel_Sheet or Folder mapping.", null, cancellationToken);
                }
            }
        }

        private static bool ChapterRequiresPrimaryData(ChapterRenderRequest chapter)
        {
            return !IsFrontMatterContentsRange(chapter.Title);
        }

        private static bool RequiresMatrixDataSource(BookContentMatrix row)
        {
            static bool Yes(string? value) =>
                !string.IsNullOrWhiteSpace(value) &&
                !value.Equals("No", StringComparison.OrdinalIgnoreCase) &&
                !value.Equals("N", StringComparison.OrdinalIgnoreCase) &&
                !value.Equals("0", StringComparison.OrdinalIgnoreCase);

            return Yes(row.Table) || Yes(row.Graph) || Yes(row.Image) ||
                   (row.Content_Type?.Contains("table", StringComparison.OrdinalIgnoreCase) ?? false) ||
                   (row.Content_Type?.Contains("graph", StringComparison.OrdinalIgnoreCase) ?? false) ||
                   (row.Content_Type?.Contains("image", StringComparison.OrdinalIgnoreCase) ?? false);
        }

        private static string CanonicalChapterTitle(string? chapter)
        {
            var key = NormalizeContentsSection(chapter);
            return key switch
            {
                "cover" or "coverpage" or "frontcover" => "Cover",
                "bwcoverpage" or "blackandwhitecover" or "blackwhitecover" => "B&W Cover Page",
                "contents" or "content" => "Contents",
                "introduction" or "introductionoverview" or "introductionstatistics" => "Introduction",
                "administrativesetup" or "administrative" or "adminsetup" => "Administrative Setup",
                "demographics" or "demographic" or "demography" => "Demographics",
                "economy" or "economic" => "Economy",
                "marketsize" => "Market Size",
                "lifestyle" or "life" or "lifestlye" => "Life Style",
                "infrastructure" => "Infrastructure",
                "industries" or "industry" => "Industries",
                "labourandworkforce" or "laborandworkforce" or "labourworkforce" or "laborworkforce" or "labour" or "labor" => "Labour and Workforce",
                "agriculture" => "Agriculture",
                "education" => "Education",
                "health" => "Health",
                "environmentandpollution" or "environmentpollution" or "environmentandpolution" or "environmentpolution" or "environment" => "Environment and Pollution",
                "housing" => "Housing",
                "crimeandlaw" or "crimelaw" => "Crime & Law",
                "socialandwelfareschemes" or "socialandwelfarescheme" or "socialwelfareschemes" or "socialwelfarescheme" or "socialwelfare" => "Social and Welfare Scheme",
                "electoral" => "Electoral",
                "annexurei" or "annexure" => "Annexure-I",
                _ => chapter?.Trim() ?? ""
            };
        }

        private string BuildChapterHtml(ChapterRenderRequest chapter, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            if (chapter.Title == "Cover")
                return BuildCoverHtml(chapter.Detail, state, district, theme, pageNumberStart,
                    "/upload/factbook/Uttarakhand/Nainital/unzipped_424bfbe9-cbd5-4083-82c6-6c3012d920ed/Nainital - Uttarakhand_Data File/Coverpage/coverfront.png");

            if (chapter.Title == "B&W Cover Page")
                return BuildCoverHtml(chapter.Detail, state, district, theme, pageNumberStart,
                    "/upload/factbook/Uttarakhand/Nainital/unzipped_424bfbe9-cbd5-4083-82c6-6c3012d920ed/Nainital - Uttarakhand_Data File/B&W Cover Page/coverfront_b&w.png");

            if (chapter.Title == "Contents")
                return BuildSourceWorkbookHtml("Uploaded Contents", chapter.Detail, state, district, theme, pageNumberStart);

            if (chapter.Title == "Introduction")
                return BuildIntroductionHtml(chapter.Detail, chapter.SecondaryDetail, state, district, theme, pageNumberStart);

            if (chapter.Title == "Administrative Setup")
                return BuildAdministrativeSetupHtml(chapter.Detail, state, district, theme, pageNumberStart);

            if (chapter.Title == "Demographics")
                return BuildDemographicsHtml(chapter.Detail, state, district, theme, pageNumberStart);

            if (chapter.Title == "Economy")
                return BuildEconomyHtml(chapter.Detail, state, district, theme, pageNumberStart);

            if (chapter.Title == "Market Size")
                return BuildMarketSizeHtml(chapter.Detail, state, district, theme, pageNumberStart);

            if (chapter.Title == "Life Style")
                return BuildLifeStyleHtml(chapter.Detail, state, district, theme, pageNumberStart);

            if (chapter.Title == "Infrastructure")
                return BuildInfrastructureHtml(chapter.Detail, state, district, theme, pageNumberStart);

            if (chapter.Title == "Industries")
                return BuildIndustriesHtml(chapter.Detail, state, district, theme, pageNumberStart);

            if (chapter.Title == "Labour and Workforce")
                return BuildLabourAndWorkforceHtml(chapter.Detail, state, district, theme, pageNumberStart);

            if (chapter.Title == "Agriculture")
                return BuildAgricultureHtml(chapter.Detail, state, district, theme, pageNumberStart);

            if (chapter.Title == "Education")
                return BuildEducationHtml(chapter.Detail, state, district, theme, pageNumberStart);

            if (chapter.Title == "Health")
                return BuildHealthHtml(chapter.Detail, state, district, theme, pageNumberStart);

            if (chapter.Title == "Environment and Pollution")
                return BuildEnvironmentPollutionHtml(chapter.Detail, state, district, theme, pageNumberStart);

            if (chapter.Title == "Housing")
                return BuildHousingHtml(chapter.Detail, state, district, theme, pageNumberStart);

            if (chapter.Title == "Crime & Law")
                return BuildCrimeAndLawHtml(chapter.Detail, state, district, theme, pageNumberStart);

            if (chapter.Title == "Social and Welfare Scheme")
                return BuildSocialWelfareSchemeHtml(chapter.Detail, state, district, theme, pageNumberStart);

            if (chapter.Title == "Electoral")
                return BuildElectoralHtml(chapter.Detail, state, district, theme, pageNumberStart);

            if (chapter.Title == "Annexure-I")
                return BuildAnnexureIHtml(chapter.Detail, state, district, theme, pageNumberStart);

            return BuildSourceWorkbookHtml(chapter.Title, chapter.Detail, state, district, theme, pageNumberStart);
        }

        private string BuildCoverHtml(CreateFactBookDetails? detail, States? state, District? district, PdfThemeConfig theme, int pageNumberStart, string? defaultCoverImagePath = null)
        {
            var rows = ExtractWorksheets(detail?.UploadExcelData).SelectMany(x => x.Rows).Take(6).ToList();
            var extra = rows.SelectMany(x => x.Properties().Take(6))
                .Select(x => Html($"{x.Name}: {ScalarToString(x.Value)}"))
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Take(8)
                .ToList();

            var sb = BeginHtml("District Factbook", theme, pageNumberStart);
            sb.AppendLine("<section class='page cover-page'>");
            var coverImage = ResolveCoverImageSource(detail, state, defaultCoverImagePath);
            var isFrontCoverImage = IsFrontCoverImage(defaultCoverImagePath) ||
                                    IsFrontCoverDetail(detail) ||
                                    IsFrontCoverImage(coverImage);
            if (!string.IsNullOrWhiteSpace(coverImage) && isFrontCoverImage)
            {
                sb.AppendLine($"<img src='{Html(coverImage)}' class='cover-front-image' alt='Cover page' />");
                sb.AppendLine("</section>");
                return EndHtml(sb);
            }

            sb.AppendLine("<div class='cover-band'></div>");
            sb.AppendLine("<main class='cover-main'>");
            sb.AppendLine($"<h1>{Html(state?.Name ?? "State")}</h1>");
            sb.AppendLine("<h2>District Factbook</h2>");
            sb.AppendLine($"<h3>{Html(district?.Name ?? "District")} District</h3>");
            if (!string.IsNullOrWhiteSpace(coverImage))
                sb.AppendLine($"<div class='cover-map-wrap'><img src='{Html(coverImage)}' class='cover-map' alt='District map' /></div>");
            sb.AppendLine($"<p class='month'>{Html(DateTime.Now.ToString("MMMM, yyyy"))}</p>");
            if (extra.Any())
            {
                sb.AppendLine("<div class='cover-meta'>");
                foreach (var item in extra)
                    sb.AppendLine($"<p>{item}</p>");
                sb.AppendLine("</div>");
            }
            sb.AppendLine("</main>");
            sb.AppendLine("</section>");
            return EndHtml(sb);
        }

        private string BuildIntroductionHtml(CreateFactBookDetails? overviewDetail, CreateFactBookDetails? statisticsDetail, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml("Introduction", theme, pageNumberStart);
            var overviewJson = ResolveIntroductionJson(overviewDetail, "IntroductionOverview.txt");
            var statisticsJson = ResolveIntroductionJson(statisticsDetail, "IntroductionStatistics.txt");
            var paragraphs = ExtractIntroductionParagraphs(overviewJson);
            var statistics = ExtractIntroductionStatistics(statisticsJson);

            if (paragraphs.Count == 0)
            {
                overviewJson = ReadJsonDataFile("IntroductionOverview.txt");
                paragraphs = ExtractIntroductionParagraphs(overviewJson);
            }

            if (statistics == null)
            {
                statisticsJson = ReadJsonDataFile("IntroductionStatistics.txt");
                statistics = ExtractIntroductionStatistics(statisticsJson);
            }

            if (string.IsNullOrWhiteSpace(overviewJson) && string.IsNullOrWhiteSpace(statisticsJson))
            {
                sb.AppendLine(RenderErrorPage("Introduction", "No uploaded JSON data was found for Introduction.", state, district));
                return EndHtml(sb);
            }

            if (paragraphs.Count == 0 && statistics == null)
            {
                sb.AppendLine(RenderErrorPage("Introduction", "Introduction JSON data is empty or could not be read.", state, district));
                return EndHtml(sb);
            }

            AppendIntroductionOverviewPages(sb, state, district, paragraphs);
            AppendIntroductionStatisticsPage(sb, state, district, statistics);

            return EndHtml(sb);
        }

        private void AppendIntroductionOverviewPages(StringBuilder sb, States? state, District? district, List<string> paragraphs)
        {
            if (paragraphs.Count == 0) return;

            var chunks = paragraphs.Chunk(4).ToList();
            for (var i = 0; i < chunks.Count; i++)
            {
                sb.AppendLine("<section class='page introduction-page'>");
                sb.AppendLine(RenderHeader("Introduction", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine(i == 0
                    ? "<div class='section-label chapter-label'><span>Introduction</span></div>"
                    : "<div class='section-label chapter-label'><span>Introduction</span><span>Contd...</span></div>");
                if (i == 0)
                    sb.AppendLine("<h1>Introduction</h1>");
                if (i == 0)
                    sb.AppendLine($"<h2 class='about-district-title'>About {Html(district?.Name ?? "District")} District</h2>");
                sb.AppendLine("<div class='intro-text'>");
                foreach (var paragraph in chunks[i])
                    sb.AppendLine($"<p>{Html(paragraph)}</p>");
                sb.AppendLine("</div>");
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private void AppendIntroductionStatisticsPage(StringBuilder sb, States? state, District? district, JObject? statistics)
        {
            if (statistics == null || !statistics.Properties().Any()) return;

            sb.AppendLine("<section class='page introduction-page introduction-stats-page'>");
            sb.AppendLine(RenderHeader("Introduction", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<h1>Introduction</h1>");
            sb.AppendLine($"<h2 class='district-glance-title'>{Html(district?.Name ?? "District")} District at a Glance</h2>");
            sb.AppendLine("<table class='pdf-table compact-table intro-stats-table'><tbody>");
            foreach (var item in BuildIntroductionStatItems(statistics).Take(36))
            {
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{Html(item.Label)}</td>");
                sb.AppendLine($"<td>{Html(item.Value)}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private string BuildAdministrativeSetupHtml(CreateFactBookDetails? detail, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml("Administrative Setup", theme, pageNumberStart);
            var fallbackJson = ReadJsonDataFile("Administrative Setup.txt");
            var rawJson = !string.IsNullOrWhiteSpace(detail?.UploadExcelData)
                ? detail.UploadExcelData
                : fallbackJson;
            var sheets = ExtractWorksheets(rawJson);
            if (!string.IsNullOrWhiteSpace(detail?.UploadExcelData))
                sheets = MergeMissingWorkbookSheets(sheets, ExtractWorksheets(fallbackJson));

            if (sheets.Count == 0)
            {
                sb.AppendLine(RenderErrorPage("Administrative Setup", "Administrative Setup JSON data is empty or could not be read.", state, district));
                return EndHtml(sb);
            }

            var byName = sheets.ToDictionary(x => x.Name, x => x.Rows, StringComparer.OrdinalIgnoreCase);

            AppendAdministrativeMapPage(sb, state, district, $"Location Map of {district?.Name ?? "District"} District",
                "/upload/factbook/Uttarakhand/Nainital/unzipped_cad9beeb-a06c-419e-b18b-db9b2ac6888f/Nainital - Uttarakhand_Data File/Administrative Setup/Location Map of District.png");
            AppendAdministrativeMapPage(sb, state, district, $"{district?.Name ?? "District"} District Map with Sub-Districts",
                "/upload/factbook/Uttarakhand/Nainital/unzipped_cad9beeb-a06c-419e-b18b-db9b2ac6888f/Nainital - Uttarakhand_Data File/Administrative Setup/District Map with Sub-Districts.png");
            AppendAdministrativeMapPage(sb, state, district, "Reference Map of District",
                "/upload/factbook/Uttarakhand/Nainital/unzipped_cad9beeb-a06c-419e-b18b-db9b2ac6888f/Nainital - Uttarakhand_Data File/Administrative Setup/Reference Map of the district.PNG");
            AppendAdministrativePopulationGrowthPage(sb, state, district, GetRows(byName, "GRAPH-Population Growth"));
            AppendAdministrativeSubDistrictPopulationPage(sb, state, district, GetRows(byName, "GRAPH-Sub-District population"));
            AppendAdministrativeUnitsPage(sb, state, district, byName);
            AppendAdministrativeSubDistrictTehsilTownPage(sb, state, district, GetRows(byName, "Sub-Dist.&Tehsils_Town"));
            AppendAdministrativePanchayatPage(sb, state, district, GetRows(byName, "Intermediate Panchayat"));
            AppendAdministrativePopulationSizePage(sb, state, district, GetRows(byName, "Villages by Population Size"), GetRows(byName, "Towns by Population Size"));

            return EndHtml(sb);
        }

        private void AppendAdministrativeMapPage(StringBuilder sb, States? state, District? district, string title, string imagePath)
        {
            sb.AppendLine("<section class='page administrative-page administrative-map-page'>");
            sb.AppendLine(RenderHeader("Administrative Setup", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            var resolvedImagePath = ResolveCoverImagePath(imagePath);
            if (!string.IsNullOrWhiteSpace(resolvedImagePath))
            {
                sb.AppendLine("<div class='admin-map-image-wrap'>");
                sb.AppendLine($"<img src='{Html(resolvedImagePath)}' class='admin-map-image' alt='{Html(title)}' />");
                sb.AppendLine("</div>");
            }
            else
            {
                sb.AppendLine("<div class='admin-map-placeholder'>");
                sb.AppendLine($"<strong>{Html(district?.Name ?? "District")} District</strong>");
                sb.AppendLine($"<span>{Html(state?.Name ?? "State")}</span>");
                sb.AppendLine("</div>");
            }
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendAdministrativePopulationGrowthPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterAdministrativeRows(rows, state, district)
                .OrderBy(x => TryParseInt(RowValue(x, "year")) ?? 0)
                .ToList();
            if (dataRows.Count == 0) return;

            var labels = dataRows.Select(x => RowValue(x, "year") ?? "").ToArray();
            var values = dataRows.Select(x => TryParseWorksheetDecimal(RowValue(x, "persons") ?? "") ?? 0m).ToArray();
            AppendAdministrativeChartPage(sb, state, district,
                $"Population Growth of {district?.Name ?? "District"} District (1901 to 2011)",
                RenderSvgGroupedBarChart($"Population Growth of {district?.Name ?? "District"} District (1901 to 2011)", labels, new List<ChartData> { new("Population", "#70ad47", values) }, 470));
        }

        private void AppendAdministrativeSubDistrictPopulationPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterAdministrativeRows(rows, state, district)
                .OrderByDescending(x => TryParseWorksheetDecimal(RowValue(x, "persons") ?? "") ?? 0m)
                .ToList();
            if (dataRows.Count == 0) return;

            var labels = dataRows.Select(x => RowValue(x, "sub_district") ?? "").ToArray();
            var values = dataRows.Select(x => TryParseWorksheetDecimal(RowValue(x, "persons") ?? "") ?? 0m).ToArray();
            var year = RowValue(dataRows.FirstOrDefault(), "year") ?? "2011";
            var title = $"Sub-district wise Population of {district?.Name ?? "District"} District ({year})";
            AppendAdministrativeChartPage(sb, state, district,
                title,
                RenderSvgGroupedBarChart(title, labels, new List<ChartData> { new("Population", "#70ad47", values) }, 470));
        }

        private void AppendAdministrativeChartPage(StringBuilder sb, States? state, District? district, string title, string chartHtml)
        {
            sb.AppendLine("<section class='page administrative-page administrative-chart-page'>");
            sb.AppendLine(RenderHeader("Administrative Setup", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine(chartHtml);
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendAdministrativeUnitsPage(StringBuilder sb, States? state, District? district, Dictionary<string, List<JObject>> byName)
        {
            var unitRows = GetRows(byName, "Sub-districts_T&CD");
            var districtUnits = FilterAdministrativeRows(unitRows, state, district).FirstOrDefault();
            var stateUnits = FindAdministrativeUnitRow(unitRows, state?.Name, null);
            var indiaUnits = FindAdministrativeUnitRow(unitRows, "India", null);
            var division = FilterAdministrativeRows(GetRows(byName, "Administrative Division"), state, district).FirstOrDefault();
            var subDistricts = FilterAdministrativeRows(GetRows(byName, "Name of Sub-districts"), state, district)
                .Select(x => RowValue(x, "sub_district"))
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToList();
            var towns = FilterAdministrativeRows(GetRows(byName, "Name of Towns"), state, district)
                .Select(x => RowValue(x, "town"))
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToList();
            if (districtUnits == null && subDistricts.Count == 0 && towns.Count == 0) return;

            sb.AppendLine("<section class='page administrative-page administrative-unit-page'>");
            sb.AppendLine(RenderHeader("Administrative Setup", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Administrative Setup</div>");
            sb.AppendLine("<h2>Administrative Units</h2>");
            if (districtUnits != null)
            {
                sb.AppendLine("<h3>Number of Sub-districts, Towns, CD Blocks and Villages</h3>");
                sb.AppendLine("<div class='subsection-title' style='font-size:9px;text-align:right;margin-top:-5px;margin-bottom:2px;'>(2011)</div>");
                sb.AppendLine("<table class='pdf-table compact-table admin-unit-table'><thead><tr><th>District</th><th>Sub-districts</th><th>Towns</th><th>CD Blocks</th><th>Villages</th></tr></thead><tbody>");
                AppendAdministrativeUnitRow(sb, district?.Name ?? RowValue(districtUnits, "district") ?? "District", districtUnits);
                AppendAdministrativeUnitRow(sb, state?.Name ?? "State", stateUnits);
                AppendAdministrativeUnitRankRow(sb, "Rank of District in State", districtUnits, "rank_state", "rank_in_state");
                AppendAdministrativeUnitRankRow(sb, "Rank of District in India", districtUnits, "rank_india", "rank_in_india");
                if (indiaUnits != null)
                    AppendAdministrativeUnitRow(sb, "India", indiaUnits);
                sb.AppendLine("</tbody></table>");
            }
            var divisionText = RowValue(division, "division");
            if (!string.IsNullOrWhiteSpace(divisionText))
                sb.AppendLine($"<p class='admin-division'><strong>Administrative Division:</strong> {Html(divisionText)}</p>");
            AppendAdministrativeInlineList(sb, "Name of Sub-districts", subDistricts);
            AppendAdministrativeInlineList(sb, "Name of Towns", towns);
            if (districtUnits != null)
            {
                var labels = new[] { "Sub-Districts", "Towns", "CD Blocks", "Villages" };
                var values = new[]
                {
                    ParseAdministrativeUnitDecimal(districtUnits, "sub_districts"),
                    ParseAdministrativeUnitDecimal(districtUnits, "towns"),
                    ParseAdministrativeUnitDecimal(districtUnits, "cd_blocks"),
                    ParseAdministrativeUnitDecimal(districtUnits, "villages")
                };
                sb.AppendLine(RenderAdministrativeUnitChart("Sub-districts, Towns, CD Blocks and Villages", labels, values));
            }
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static JObject? FindAdministrativeUnitRow(List<JObject> rows, string? stateName, string? districtName)
        {
            if (rows.Count == 0) return null;
            return rows.FirstOrDefault(row =>
            {
                var rowState = RowValue(row, "state", "states");
                var rowDistrict = RowValue(row, "district", "districts");
                var stateMatches = string.IsNullOrWhiteSpace(stateName) || Matches(rowState, stateName);
                var districtMatches = string.IsNullOrWhiteSpace(districtName) || Matches(rowDistrict, districtName);
                return stateMatches && districtMatches;
            });
        }

        private static void AppendAdministrativeUnitRow(StringBuilder sb, string label, JObject? row)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(row, "sub_districts", "sub-districts", "sub districts")))}</td>");
            sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(row, "towns")))}</td>");
            sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(row, "cd_blocks", "cd blocks", "cd_blocks_count")))}</td>");
            sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(row, "villages")))}</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendAdministrativeUnitRankRow(StringBuilder sb, string label, JObject? row, params string[] rankKeys)
        {
            var rank = rankKeys.Select(x => RowValue(row, x)).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
            if (string.IsNullOrWhiteSpace(rank)) return;

            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td colspan='4'>{Html(rank)}</td>");
            sb.AppendLine("</tr>");
        }

        private static decimal ParseAdministrativeUnitDecimal(JObject row, params string[] keys)
        {
            return TryParseWorksheetDecimal(RowValue(row, keys) ?? "") ?? 0m;
        }

        private static string RenderAdministrativeUnitChart(string title, string[] labels, decimal[] values)
        {
            const int width = 640;
            const int height = 285;
            const int left = 64;
            const int right = 24;
            const int top = 38;
            const int bottom = 44;
            var max = values.DefaultIfEmpty(0).Max();
            if (max <= 0) max = 1;
            var roundedMax = RoundAxisMax(max);
            var ticks = BuildTickValues(roundedMax);
            var plotWidth = width - left - right;
            var plotHeight = height - top - bottom;
            var groupWidth = plotWidth / Math.Max(labels.Length, 1);
            var barWidth = Math.Min(70, Math.Max(24, groupWidth - 34));

            var sb = new StringBuilder();
            sb.AppendLine($"<div class='chart-wrap admin-unit-chart'><div class='chart-title'>{Html(title)}</div><svg width='{width}' height='{height}' viewBox='0 0 {width} {height}' class='svg-chart'>");
            foreach (var tick in ticks)
            {
                var y = top + plotHeight - ((double)tick / (double)roundedMax) * plotHeight;
                sb.AppendLine($"<line x1='{left}' y1='{y:0.##}' x2='{width - right}' y2='{y:0.##}' stroke='#e5e7eb' stroke-width='1' />");
                sb.AppendLine($"<text x='{left - 10}' y='{y + 3:0.##}' text-anchor='end' font-size='9'>{tick:0}</text>");
            }

            sb.AppendLine($"<line x1='{left}' y1='{top}' x2='{left}' y2='{top + plotHeight}' stroke='#333' stroke-width='1' />");
            sb.AppendLine($"<line x1='{left}' y1='{top + plotHeight}' x2='{width - right}' y2='{top + plotHeight}' stroke='#333' stroke-width='1' />");
            for (var i = 0; i < labels.Length; i++)
            {
                var value = values[Math.Min(i, values.Length - 1)];
                var h = (double)(value / roundedMax) * plotHeight;
                var x = left + (i * groupWidth) + ((groupWidth - barWidth) / 2);
                var y = top + plotHeight - h;
                sb.AppendLine($"<rect x='{x:0.##}' y='{y:0.##}' width='{barWidth:0.##}' height='{h:0.##}' fill='#bfeff2' stroke='#bfeff2' />");
                sb.AppendLine($"<text x='{x + barWidth / 2:0.##}' y='{Math.Max(y - 8, 14):0.##}' text-anchor='middle' font-size='9' font-weight='700'>{Html(FormatChartValue(value))}</text>");
                sb.AppendLine($"<text x='{x + barWidth / 2:0.##}' y='{top + plotHeight + 18}' text-anchor='middle' font-size='9'>{Html(labels[i])}</text>");
            }
            sb.AppendLine("</svg></div>");
            return sb.ToString();
        }

        private static void AppendAdministrativeInlineList(StringBuilder sb, string title, List<string?> items)
        {
            if (items.Count == 0) return;
            const int columnCount = 5;
            var cleanItems = items
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => StripLeadingListNumber(x!.Trim()))
                .ToList();
            if (cleanItems.Count == 0) return;

            var rowCount = (int)Math.Ceiling(cleanItems.Count / (double)columnCount);
            sb.AppendLine($"<div class='admin-inline-title'>{Html(title)} :</div>");
            sb.AppendLine("<table class='admin-inline-table'><tbody>");
            for (var rowIndex = 0; rowIndex < rowCount; rowIndex++)
            {
                sb.AppendLine("<tr>");
                for (var colIndex = 0; colIndex < columnCount; colIndex++)
                {
                    var itemIndex = (rowIndex * columnCount) + colIndex;
                    if (itemIndex >= cleanItems.Count)
                    {
                        sb.AppendLine("<td>&nbsp;</td>");
                        continue;
                    }

                    sb.AppendLine($"<td><strong>{itemIndex + 1}.</strong> {Html(cleanItems[itemIndex])}</td>");
                }
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
        }

        private static string StripLeadingListNumber(string value)
        {
            return Regex.Replace(value, @"^\s*\d+\s*[\.)]\s*", "").Trim();
        }

        private void AppendAdministrativeSubDistrictTehsilTownPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            if (rows.Count == 0) return;

            var entries = BuildAdministrativeSubDistrictTehsilTownEntries(rows);
            if (entries.Count == 0) return;

            const int maxEntriesOnPage = 165;
            var displayEntries = entries.Take(maxEntriesOnPage).ToList();
            var columnCount = 5;
            var rowCount = (int)Math.Ceiling(displayEntries.Count / (double)columnCount);

            sb.AppendLine("<section class='page administrative-page administrative-subdist-page'>");
            sb.AppendLine(RenderHeader("Administrative Setup", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Administrative Setup</div>");
            sb.AppendLine("<h2>Names of Sub-Districts/Tehsils, Towns and their Wards and Villages</h2>");
            sb.AppendLine("<div class='subsection-title' style='font-size:8px;text-align:right;margin-top:-5px;margin-bottom:2px;'>(2011)</div>");
            sb.AppendLine("<table class='pdf-table compact-table admin-subdist-table'>");
            sb.AppendLine($"<thead><tr><th colspan='{columnCount}'>Sub-districts ({rows.Count:00})</th></tr></thead><tbody>");
            for (var rowIndex = 0; rowIndex < rowCount; rowIndex++)
            {
                sb.AppendLine("<tr>");
                for (var colIndex = 0; colIndex < columnCount; colIndex++)
                {
                    var entryIndex = (colIndex * rowCount) + rowIndex;
                    if (entryIndex >= displayEntries.Count)
                    {
                        sb.AppendLine("<td>&nbsp;</td>");
                        continue;
                    }

                    var entry = displayEntries[entryIndex];
                    sb.AppendLine($"<td class='{(entry.IsGroup ? "admin-subdist-group" : "")}'>{Html(entry.Text)}</td>");
                }
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("<p class='admin-note'>Note: List of remaining Sub-districts/Tehsils, Towns and their Wards and Villages are shown in Annexure-I.</p>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static List<AdministrativeNameEntry> BuildAdministrativeSubDistrictTehsilTownEntries(List<JObject> rows)
        {
            var entries = new List<AdministrativeNameEntry>();
            var index = 1;
            foreach (var row in rows)
            {
                var name = RowValue(row, "name", "sub_district", "tehsil");
                if (string.IsNullOrWhiteSpace(name)) continue;

                var label = $"{index}. {name}";
                var type = RowValue(row, "type");
                if (!string.IsNullOrWhiteSpace(type) && !label.Contains(type, StringComparison.OrdinalIgnoreCase))
                    label += $" {type}";
                entries.Add(new AdministrativeNameEntry(label, true));

                AppendAdministrativeStringArrayEntries(entries, row["villages"]);
                AppendAdministrativeStringArrayEntries(entries, row["wards"]);
                if (row["towns"] is JArray towns)
                {
                    foreach (var townToken in towns)
                    {
                        if (townToken is JObject town)
                        {
                            var townName = RowValue(town, "name", "town");
                            var townType = RowValue(town, "type");
                            if (!string.IsNullOrWhiteSpace(townName))
                            {
                                var text = !string.IsNullOrWhiteSpace(townType) && !townName.Contains($"({townType})", StringComparison.OrdinalIgnoreCase)
                                    ? $"{townName} ({townType})"
                                    : townName;
                                entries.Add(new AdministrativeNameEntry(text, false));
                            }
                            AppendAdministrativeStringArrayEntries(entries, town["wards"]);
                        }
                        else
                        {
                            var townName = townToken?.ToString();
                            if (!string.IsNullOrWhiteSpace(townName))
                                entries.Add(new AdministrativeNameEntry(townName, false));
                        }
                    }
                }
                index++;
            }
            return entries;
        }

        private static void AppendAdministrativeStringArrayEntries(List<AdministrativeNameEntry> entries, JToken? token)
        {
            if (token is JArray arr)
            {
                foreach (var item in arr)
                {
                    var text = item?.ToString();
                    if (!string.IsNullOrWhiteSpace(text))
                        entries.Add(new AdministrativeNameEntry(text, false));
                }
            }
            else
            {
                var text = token?.ToString();
                if (!string.IsNullOrWhiteSpace(text))
                    entries.Add(new AdministrativeNameEntry(text, false));
            }
        }

        private void AppendAdministrativePanchayatPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            if (rows.Count == 0) return;
            var displayRows = rows.Take(3).ToList();
            if (displayRows.Count == 0) return;
            var maxVillageRows = displayRows
                .Select(row => row["village_panchayats"] is JArray arr ? arr.Count : 0)
                .DefaultIfEmpty(0)
                .Max();
            maxVillageRows = Math.Min(maxVillageRows, 76);

            sb.AppendLine("<section class='page administrative-page administrative-list-page'>");
            sb.AppendLine(RenderHeader("Administrative Setup", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Administrative Setup</div>");
            sb.AppendLine("<h2>Names of District, Intermediate and Village Panchayats</h2>");
            sb.AppendLine($"<div class='subsection-title admin-pop-year'>({Html(RowValue(rows.FirstOrDefault(), "year") ?? "")})</div>");
            sb.AppendLine("<table class='pdf-table compact-table admin-panchayat-table'><thead>");
            sb.AppendLine($"<tr><th colspan='{displayRows.Count}'>District Panchayat - {Html(district?.Name ?? RowValue(rows.FirstOrDefault(), "district") ?? "District")}</th></tr>");
            sb.AppendLine($"<tr><th colspan='{displayRows.Count}'>Intermediate Panchayats ({rows.Count:00})</th></tr>");
            sb.AppendLine("<tr>");
            for (var i = 0; i < displayRows.Count; i++)
            {
                sb.AppendLine($"<th>{i + 1}. {Html(RowValue(displayRows[i], "name") ?? "-")}<br>Village Panchayats ({((displayRows[i]["village_panchayats"] as JArray)?.Count ?? 0):00})</th>");
            }
            sb.AppendLine("</tr></thead><tbody>");
            for (var villageIndex = 0; villageIndex < maxVillageRows; villageIndex++)
            {
                sb.AppendLine("<tr>");
                foreach (var row in displayRows)
                {
                    var villages = row["village_panchayats"] as JArray;
                    var village = villages != null && villageIndex < villages.Count ? villages[villageIndex]?.ToString() : "";
                    sb.AppendLine($"<td>{Html(village)}</td>");
                }
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("<p class='admin-note'>Note: List of remaining names of district, intermediate and village panchayats are shown in Annexure-II.</p>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendAdministrativePopulationSizePage(StringBuilder sb, States? state, District? district, List<JObject> villageRows, List<JObject> townRows)
        {
            if (villageRows.Count == 0 && townRows.Count == 0) return;
            sb.AppendLine("<section class='page administrative-page administrative-pop-size-page'>");
            sb.AppendLine(RenderHeader("Administrative Setup", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Administrative Setup</div>");
            if (villageRows.Count > 0)
            {
                sb.AppendLine("<h2>Number of Inhabited Villages by Population Size</h2>");
                sb.AppendLine("<div class='subsection-title admin-pop-year'>(2011)</div>");
                sb.AppendLine(RenderAdministrativeVillageSizeTable(villageRows, state, district));
            }
            if (townRows.Count > 0)
            {
                sb.AppendLine("<h2>Number of Towns by Population Size</h2>");
                sb.AppendLine("<div class='subsection-title admin-pop-year'>(2011)</div>");
                sb.AppendLine(RenderAdministrativeTownSizeTable(townRows, state, district));
            }
            sb.AppendLine("<p class='admin-note'>Note: List of Town/Villages with Population are shown in Annexure-III.</p>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static List<JObject> FilterAdministrativeRows(List<JObject> rows, States? state, District? district)
        {
            if (rows.Count == 0) return rows;

            var districtName = district?.Name;
            var stateName = state?.Name;
            var hasDistrictColumn = rows.Any(row => !string.IsNullOrWhiteSpace(RowValue(row, "district", "districts")));
            if (hasDistrictColumn && !string.IsNullOrWhiteSpace(districtName))
            {
                var districtRows = rows
                    .Where(row => Matches(RowValue(row, "district", "districts"), districtName))
                    .ToList();
                if (districtRows.Count > 0)
                    return districtRows;
            }

            if (!string.IsNullOrWhiteSpace(stateName))
            {
                var stateRows = rows
                    .Where(row => Matches(RowValue(row, "state", "states", "parent"), stateName))
                    .ToList();
                if (stateRows.Count > 0)
                    return stateRows;
            }

            return rows;
        }

        private static string RenderAdministrativeVillageSizeTable(List<JObject> rows, States? state, District? district)
        {
            var orderedRows = OrderAdministrativeRegionRows(rows, state, district);
            var ranges = new[]
            {
                "Less than 200",
                "200-499",
                "500-999",
                "1000-1999",
                "2000-4999",
                "5000-9999",
                "10000 and above"
            };

            var sb = new StringBuilder();
            sb.AppendLine("<table class='pdf-table compact-table admin-pop-size-table'><thead>");
            sb.AppendLine($"<tr><th></th><th></th><th></th><th colspan='{ranges.Length}'>Villages by Category (Rural)</th></tr>");
            sb.AppendLine("<tr>");
            sb.AppendLine("<th>District</th><th>Particulars</th><th>Total Number of Inhabited Villages</th>");
            foreach (var range in ranges)
                sb.AppendLine($"<th>{Html(range)}</th>");
            sb.AppendLine("</tr></thead><tbody>");

            foreach (var row in orderedRows)
            {
                var region = RowValue(row, "region", "district", "state") ?? "-";
                var categories = row["categories"] as JArray;

                sb.AppendLine("<tr>");
                sb.AppendLine($"<td rowspan='3'>{Html(region)}</td>");
                sb.AppendLine("<td>Number</td>");
                sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(row, "total_inhabited_villages")))}</td>");
                foreach (var range in ranges)
                    sb.AppendLine($"<td>{Html(GetAdministrativeCategoryValue(categories, range, "villages"))}</td>");
                sb.AppendLine("</tr>");

                sb.AppendLine("<tr>");
                sb.AppendLine("<td>Population</td>");
                sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(row, "total_population")))}</td>");
                foreach (var range in ranges)
                    sb.AppendLine($"<td>{Html(GetAdministrativeCategoryValue(categories, range, "population"))}</td>");
                sb.AppendLine("</tr>");

                sb.AppendLine("<tr>");
                sb.AppendLine("<td>%age Population</td>");
                sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(row, "percentage_population")))}</td>");
                foreach (var range in ranges)
                    sb.AppendLine($"<td>{Html(GetAdministrativeCategoryValue(categories, range, "percentage"))}</td>");
                sb.AppendLine("</tr>");
            }

            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static string RenderAdministrativeTownSizeTable(List<JObject> rows, States? state, District? district)
        {
            var orderedRows = OrderAdministrativeRegionRows(rows, state, district);
            var classes = new[]
            {
                ("class_I", "Class-I (100000 & Above)"),
                ("class_II", "Class-II (50000-99999)"),
                ("class_III", "Class-III (20000-49999)"),
                ("class_IV", "Class-IV (10000-19999)"),
                ("class_V", "Class-V (5000-9999)"),
                ("class_VI", "Class-VI (Less than 5000)")
            };

            var sb = new StringBuilder();
            sb.AppendLine("<table class='pdf-table compact-table admin-pop-size-table'><thead>");
            sb.AppendLine($"<tr><th></th><th></th><th></th><th colspan='{classes.Length}'>Town by Category (Urban)</th></tr>");
            sb.AppendLine("<tr>");
            sb.AppendLine("<th>District</th><th>Particulars</th><th>Total Towns</th>");
            foreach (var item in classes)
                sb.AppendLine($"<th>{Html(item.Item2)}</th>");
            sb.AppendLine("</tr></thead><tbody>");

            foreach (var row in orderedRows)
            {
                var region = RowValue(row, "district", "state", "region") ?? "-";
                if (Matches(region, ""))
                    region = RowValue(row, "state") ?? "-";

                sb.AppendLine("<tr>");
                sb.AppendLine($"<td rowspan='3'>{Html(region)}</td>");
                sb.AppendLine("<td>Number</td>");
                sb.AppendLine($"<td>{Html(GetAdministrativePathCell(row, "total_towns.number"))}</td>");
                foreach (var item in classes)
                    sb.AppendLine($"<td>{Html(GetAdministrativePathCell(row, $"town_categories.{item.Item1}.number"))}</td>");
                sb.AppendLine("</tr>");

                sb.AppendLine("<tr>");
                sb.AppendLine("<td>Population</td>");
                sb.AppendLine($"<td>{Html(GetAdministrativePathCell(row, "total_towns.population"))}</td>");
                foreach (var item in classes)
                    sb.AppendLine($"<td>{Html(GetAdministrativePathCell(row, $"town_categories.{item.Item1}.population"))}</td>");
                sb.AppendLine("</tr>");

                sb.AppendLine("<tr>");
                sb.AppendLine("<td>%age Population</td>");
                sb.AppendLine($"<td>{Html(GetAdministrativePathCell(row, "total_towns.percentage_population"))}</td>");
                foreach (var item in classes)
                    sb.AppendLine($"<td>{Html(GetAdministrativePathCell(row, $"town_categories.{item.Item1}.percentage_population"))}</td>");
                sb.AppendLine("</tr>");
            }

            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static List<JObject> OrderAdministrativeRegionRows(List<JObject> rows, States? state, District? district)
        {
            if (rows.Count == 0) return rows;

            var ordered = new List<JObject>();
            void AddFirst(Func<JObject, bool> predicate)
            {
                var row = rows.FirstOrDefault(predicate);
                if (row != null && !ordered.Contains(row))
                    ordered.Add(row);
            }

            AddFirst(row => Matches(RowValue(row, "region", "district"), district?.Name));
            AddFirst(row => Matches(RowValue(row, "region", "state", "parent"), state?.Name) &&
                            !Matches(RowValue(row, "region", "district"), district?.Name));
            AddFirst(row => Matches(RowValue(row, "region", "state"), "India"));

            if (ordered.Count == 0)
                ordered.AddRange(rows);
            else
                ordered.AddRange(rows.Where(row => !ordered.Contains(row)));

            return ordered;
        }

        private static string GetAdministrativeCategoryValue(JArray? categories, string range, string field)
        {
            if (categories == null) return "-";
            var row = categories
                .OfType<JObject>()
                .FirstOrDefault(x => Matches(RowValue(x, "population_range", "range"), range));
            return FormatAnnexureICell(RowValue(row, field));
        }

        private static string GetAdministrativePathCell(JObject row, string path)
        {
            var token = ResolvePathToken(row, path);
            if (token == null || token.Type is JTokenType.Null or JTokenType.Undefined)
                return "-";

            var value = token.Type switch
            {
                JTokenType.Float or JTokenType.Integer => token.Value<decimal>().ToString("0.##", CultureInfo.InvariantCulture),
                _ => token.ToString()
            };

            return FormatAnnexureICell(value);
        }

        private string BuildDemographicsHtml(CreateFactBookDetails? detail, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml("Demographics", theme, pageNumberStart);
            var rawJson = !string.IsNullOrWhiteSpace(detail?.UploadExcelData)
                ? detail.UploadExcelData
                : ReadJsonDataFile("Demographics.txt");
            var byName = ExtractDemographicsSections(rawJson);
            var fallbackByName = ExtractDemographicsSections(ReadJsonDataFile("Demographics.txt"));
            foreach (var section in fallbackByName)
            {
                if (!byName.TryGetValue(section.Key, out var rows) || rows.Count == 0)
                    byName[section.Key] = section.Value;
            }

            if (byName.Count == 0)
            {
                sb.AppendLine(RenderErrorPage("Demographics", "Demographics JSON data is empty or could not be read.", state, district));
                return EndHtml(sb);
            }

            AppendDemographicsPopulationPage(sb, state, district, GetRows(byName, "Population"), GetRows(byName, "ProjectedPopulation"));
            AppendDemographicsMetricPage(sb, state, district, "Sex Ratio", GetRows(byName, "SEXRatio"), "Female per 1000 Males", true);
            AppendDemographicsAgeGroupPage(sb, state, district, "Age Group Population - Total", GetRows(byName, "AgeGroupPopulationT"), "Age Group-wise Percentage of Total Population");
            AppendDemographicsAgeGroupPage(sb, state, district, "Age Group Population - Rural", GetRows(byName, "AgeGroupPopulationR"), "Age Group-wise Percentage of Rural Population");
            AppendDemographicsAgeGroupPage(sb, state, district, "Age Group Population - Urban", GetRows(byName, "AgeGroupPopulationU"), "Age Group-wise Percentage of Urban Population");
            AppendDemographicsEstimatedAgePage(sb, state, district, GetRows(byName, "PDP_AgeGroups_2019_21"));
            AppendDemographicsMarriedPage(sb, state, district, GetRows(byName, "AgeGroupCurrentlyMarried"));
            AppendDemographicsPopulationBlocksPage(sb, state, district, GetRows(byName, "EconomicallyActivePopulation"), GetRows(byName, "AgeingPopulation"));
            AppendDemographicsMetricPage(sb, state, district, "Dependency Ratio", GetRows(byName, "DependencyRatio"), "", true);
            AppendDemographicsSingleYearAgePage(sb, state, district, GetRows(byName, "SingleYearAgePopulation"));
            AppendDemographicsCommunityPage(sb, state, district, "Scheduled Castes Population", GetRows(byName, "ScheduledCastesPopulation"), "castes");
            AppendDemographicsCommunityPage(sb, state, district, "Scheduled Tribes Population", GetRows(byName, "ScheduledTribesPopulation"), "tribes");
            AppendDemographicsScStAgePage(sb, state, district, GetRows(byName, "PDPSC_ST_AgeGroups"));
            AppendDemographicsReligionPage(sb, state, district, "Religious Population - Total", GetRows(byName, "ReligiousPopulation_Total"));
            AppendDemographicsReligionPage(sb, state, district, "Religious Population - Rural", GetRows(byName, "ReligiousPopulation_Rural"));
            AppendDemographicsReligionPage(sb, state, district, "Religious Population - Urban", GetRows(byName, "ReligiousPopulation_Urban"));
            AppendDemographicsReligionAgePage(sb, state, district, GetRows(byName, "PDMRC_AgeGroups"));
            AppendDemographicsCdBlockPage(sb, state, district, GetRows(byName, "CDBlockwisePopulation"));

            return EndHtmlOrChapterError(sb, "Demographics", "Demographics data was read, but no rows matched the selected district or configured sections.", state, district);
        }

        private static Dictionary<string, List<JObject>> ExtractDemographicsSections(string? rawJson)
        {
            var result = new Dictionary<string, List<JObject>>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(rawJson)) return result;

            try
            {
                var token = JToken.Parse(rawJson);
                if (token.Type == JTokenType.String)
                    token = JToken.Parse(token.ToString());

                var worksheets = token["worksheets"] as JArray;
                if (worksheets == null) return result;

                foreach (var sheet in worksheets.OfType<JObject>())
                {
                    var namedData = sheet["name"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(namedData) && sheet["data"] != null)
                        result[namedData] = ExtractRows(sheet["data"]);

                    foreach (var prop in sheet.Properties())
                    {
                        if (prop.Name.Equals("name", StringComparison.OrdinalIgnoreCase) ||
                            prop.Name.Equals("type", StringComparison.OrdinalIgnoreCase) ||
                            prop.Name.Equals("columns", StringComparison.OrdinalIgnoreCase) ||
                            prop.Name.Equals("description", StringComparison.OrdinalIgnoreCase) ||
                            prop.Name.Equals("data", StringComparison.OrdinalIgnoreCase))
                            continue;

                        if (prop.Value is JArray arr)
                            result[prop.Name] = arr.OfType<JObject>().ToList();
                        else if (prop.Value is JObject obj)
                            result[prop.Name] = new List<JObject> { obj };
                    }
                }
            }
            catch
            {
                return new Dictionary<string, List<JObject>>(StringComparer.OrdinalIgnoreCase);
            }

            return result;
        }

        private void AppendDemographicsPopulationPage(StringBuilder sb, States? state, District? district, List<JObject> populationRows, List<JObject> projectedRows)
        {
            if (populationRows.Count == 0 && projectedRows.Count == 0) return;

            sb.AppendLine("<section class='page demographics-page'>");
            sb.AppendLine(RenderHeader("Demographics", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Demographics</div>");
            if (populationRows.Count > 0)
            {
                sb.AppendLine("<h2>Population</h2>");
                sb.AppendLine("<div class='unit-label'>(2011)</div>");
                sb.AppendLine(RenderDemographicsResidenceTable(populationRows, state, district));
            }

            if (projectedRows.Count > 0)
            {
                sb.AppendLine("<h2>Projected Population</h2>");
                sb.AppendLine(RenderDemographicsProjectedTable(projectedRows, state, district));
            }

            var districtRow = FindDemographicsGeoRow(populationRows, state, district, true);
            if (districtRow != null)
            {
                var labels = new[] { "Persons", "Male", "Female" };
                var rural = labels.Select(x => PercentageOf(ResolveDemographicsPathDecimal(districtRow, $"rural.{DemographicGenderKey(x)}"), ResolveDemographicsPathDecimal(districtRow, $"total.{DemographicGenderKey(x)}"))).ToArray();
                var urban = labels.Select(x => PercentageOf(ResolveDemographicsPathDecimal(districtRow, $"urban.{DemographicGenderKey(x)}"), ResolveDemographicsPathDecimal(districtRow, $"total.{DemographicGenderKey(x)}"))).ToArray();
                sb.AppendLine(RenderSvgGroupedBarChart("Percentage of Total Population", labels, new List<ChartData>
                {
                    new("Rural", "#70ad47", rural),
                    new("Urban", "#5b9bd5", urban)
                }, 280));
            }

            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static string RenderDemographicsResidenceTable(List<JObject> rows, States? state, District? district)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<table class='pdf-table compact-table demographics-table'><thead><tr><th>Residence</th><th>District</th><th>Persons</th><th>Males</th><th>Females</th></tr></thead><tbody>");
            foreach (var residence in new[] { "total", "rural", "urban" })
            {
                foreach (var item in BuildDemographicsGeoRows(rows, state, district))
                {
                    sb.AppendLine("<tr>");
                    sb.AppendLine($"<td>{Html(HeaderText(residence))}</td><td>{Html(item.Label)}</td>");
                    sb.AppendLine($"<td>{Html(GetDemographicsPathCell(item.Row, $"{residence}.persons"))}</td>");
                    sb.AppendLine($"<td>{Html(GetDemographicsPathCell(item.Row, $"{residence}.male"))}</td>");
                    sb.AppendLine($"<td>{Html(GetDemographicsPathCell(item.Row, $"{residence}.female"))}</td>");
                    sb.AppendLine("</tr>");
                }
            }
            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static string RenderDemographicsProjectedTable(List<JObject> rows, States? state, District? district)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<table class='pdf-table compact-table demographics-table'><thead><tr><th>District</th><th>Persons</th><th>Males</th><th>Females</th></tr></thead><tbody>");
            foreach (var item in BuildDemographicsGeoRows(rows, state, district))
            {
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{Html(item.Label)}</td><td>{Html(FormatAnnexureICell(RowValue(item.Row, "persons")))}</td><td>{Html(FormatAnnexureICell(RowValue(item.Row, "males", "male")))}</td><td>{Html(FormatAnnexureICell(RowValue(item.Row, "females", "female")))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private void AppendDemographicsMetricPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, string unit, bool chart)
        {
            if (rows.Count == 0) return;

            sb.AppendLine("<section class='page demographics-page'>");
            sb.AppendLine(RenderHeader("Demographics", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Demographics</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            if (!string.IsNullOrWhiteSpace(unit))
                sb.AppendLine($"<div class='unit-label'>{Html(unit)} ({Html(RowValue(rows.FirstOrDefault(), "year") ?? "")})</div>");
            sb.AppendLine("<table class='pdf-table compact-table demographics-table'><thead><tr><th>District</th><th>Total</th><th>Rural</th><th>Urban</th></tr></thead><tbody>");
            foreach (var item in BuildDemographicsGeoRows(rows, state, district))
                sb.AppendLine($"<tr><td>{Html(item.Label)}</td><td>{Html(GetDemographicsPathCell(item.Row, "total.persons", "total"))}</td><td>{Html(GetDemographicsPathCell(item.Row, "rural.persons", "rural"))}</td><td>{Html(GetDemographicsPathCell(item.Row, "urban.persons", "urban"))}</td></tr>");
            sb.AppendLine("</tbody></table>");

            if (chart)
            {
                var geoRows = BuildDemographicsGeoRows(rows, state, district).Take(3).ToList();
                if (geoRows.Count > 0)
                    sb.AppendLine(RenderSvgGroupedBarChart(title, geoRows.Select(x => x.Label).ToArray(), new List<ChartData>
                    {
                        new("Total", "#70ad47", geoRows.Select(x => ResolveDemographicMetric(x.Row, "total")).ToArray()),
                        new("Rural", "#5b9bd5", geoRows.Select(x => ResolveDemographicMetric(x.Row, "rural")).ToArray()),
                        new("Urban", "#a5a5a5", geoRows.Select(x => ResolveDemographicMetric(x.Row, "urban")).ToArray())
                    }, 300));
            }

            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendDemographicsAgeGroupPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, string chartTitle)
        {
            if (rows.Count == 0) return;
            var dataRows = FilterDemographicsRows(rows, state, district).ToList();
            if (dataRows.Count == 0) return;

            sb.AppendLine("<section class='page demographics-page demographics-age-page'>");
            sb.AppendLine(RenderHeader("Demographics", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Demographics</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine("<table class='pdf-table compact-table demographics-table'><thead><tr><th>Age Group</th><th>District</th><th>Persons</th><th>Males</th><th>Females</th></tr></thead><tbody>");
            foreach (var row in dataRows.Take(18))
                sb.AppendLine($"<tr><td>{Html(RowValue(row, "age_group") ?? "-")}</td><td>{Html(RowValue(row, "district") ?? RowValue(row, "state") ?? "-")}</td><td>{Html(FormatAnnexureICell(RowValue(row, "persons")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "male", "males")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "female", "females")))}</td></tr>");
            sb.AppendLine("</tbody></table>");

            var total = dataRows.Sum(x => TryParseWorksheetDecimal(RowValue(x, "persons") ?? "") ?? 0m);
            var chartRows = total > 0 ? dataRows : new List<JObject>();
            if (chartRows.Count > 0)
            {
                sb.AppendLine(RenderSvgGroupedBarChart(chartTitle,
                    chartRows.Select(x => RowValue(x, "age_group") ?? "").ToArray(),
                    new List<ChartData> { new("Percentage", "#70ad47", chartRows.Select(x => PercentageOf(TryParseWorksheetDecimal(RowValue(x, "persons") ?? ""), total)).ToArray()) },
                    300));
            }

            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendDemographicsEstimatedAgePage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            if (rows.Count == 0) return;
            var dataRows = FilterDemographicsRows(rows, state, district).ToList();
            if (dataRows.Count == 0) return;

            sb.AppendLine("<section class='page demographics-page demographics-wide-page'>");
            sb.AppendLine(RenderHeader("Demographics", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Demographics</div>");
            sb.AppendLine("<h2>Estimated Percentage Distribution of Population by Age-Groups</h2>");
            sb.AppendLine("<table class='pdf-table compact-table demographics-table'><thead><tr><th>Age Group</th><th>Rural</th><th>Urban</th><th>Total</th></tr></thead><tbody>");
            foreach (var row in dataRows.Take(24))
                sb.AppendLine($"<tr><td>{Html(RowValue(row, "age_group") ?? "-")}</td><td>{Html(FormatAnnexureICell(RowValue(row, "rural")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "urban")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "total")))}</td></tr>");
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendDemographicsMarriedPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            if (rows.Count == 0) return;
            var dataRows = FilterDemographicsRows(rows, state, district).ToList();
            if (dataRows.Count == 0) return;

            sb.AppendLine("<section class='page demographics-page demographics-wide-page'>");
            sb.AppendLine(RenderHeader("Demographics", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Demographics</div>");
            sb.AppendLine("<h2>Age Group Population of Currently Married</h2>");
            sb.AppendLine("<table class='pdf-table compact-table demographics-table'><thead><tr><th>Age Group</th><th>Persons</th><th>Males</th><th>Females</th><th>Persons (%)</th><th>Males (%)</th><th>Females (%)</th></tr></thead><tbody>");
            foreach (var row in dataRows.Take(22))
                sb.AppendLine($"<tr><td>{Html(RowValue(row, "age_group") ?? "-")}</td><td>{Html(FormatAnnexureICell(RowValue(row, "persons")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "males", "male")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "females", "female")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "persons_percent")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "males_percent")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "females_percent")))}</td></tr>");
            sb.AppendLine("</tbody></table>");
            sb.AppendLine(RenderSvgGroupedBarChart("Age Group-wise Percentage of Currently Married Population",
                dataRows.Select(x => RowValue(x, "age_group") ?? "").ToArray(),
                new List<ChartData> { new("Persons", "#70ad47", dataRows.Select(x => TryParseWorksheetDecimal(RowValue(x, "persons_percent") ?? "") ?? 0m).ToArray()) },
                280));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendDemographicsPopulationBlocksPage(StringBuilder sb, States? state, District? district, List<JObject> economicallyRows, List<JObject> ageingRows)
        {
            if (economicallyRows.Count == 0 && ageingRows.Count == 0) return;
            sb.AppendLine("<section class='page demographics-page demographics-wide-page'>");
            sb.AppendLine(RenderHeader("Demographics", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Demographics</div>");
            if (economicallyRows.Count > 0)
            {
                sb.AppendLine("<h2>Economically Active Population</h2>");
                sb.AppendLine(RenderDemographicsResidenceTable(economicallyRows, state, district));
            }
            if (ageingRows.Count > 0)
            {
                sb.AppendLine("<h2>Ageing Population</h2>");
                sb.AppendLine(RenderDemographicsResidenceTable(ageingRows, state, district));
            }
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendDemographicsSingleYearAgePage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var row = rows.FirstOrDefault();
            if (row?["ages"] is not JArray ages || ages.Count == 0) return;

            sb.AppendLine("<section class='page demographics-page demographics-single-age-page'>");
            sb.AppendLine(RenderHeader("Demographics", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Demographics</div>");
            sb.AppendLine("<h2>Single Year Age Population</h2>");
            sb.AppendLine("<table class='pdf-table compact-table demographics-table'><thead><tr><th>Age</th><th>Persons</th><th>Males</th><th>Females</th><th>Age</th><th>Persons</th><th>Males</th><th>Females</th></tr></thead><tbody>");
            var ageRows = ages.OfType<JObject>().ToList();
            var half = (int)Math.Ceiling(ageRows.Count / 2d);
            for (var i = 0; i < half; i++)
            {
                var left = ageRows[i];
                var right = i + half < ageRows.Count ? ageRows[i + half] : null;
                sb.AppendLine("<tr>");
                AppendDemographicsAgeCells(sb, left);
                AppendDemographicsAgeCells(sb, right);
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static void AppendDemographicsAgeCells(StringBuilder sb, JObject? row)
        {
            if (row == null)
            {
                sb.AppendLine("<td></td><td></td><td></td><td></td>");
                return;
            }

            sb.AppendLine($"<td>{Html(RowValue(row, "age") ?? "-")}</td><td>{Html(FormatAnnexureICell(RowValue(row, "persons")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "male", "males")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "female", "females")))}</td>");
        }

        private void AppendDemographicsCommunityPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, string arrayName)
        {
            var row = rows.FirstOrDefault();
            if (row?[arrayName] is not JArray items || items.Count == 0) return;

            sb.AppendLine("<section class='page demographics-page demographics-wide-page'>");
            sb.AppendLine(RenderHeader("Demographics", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Demographics</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine("<table class='pdf-table compact-table demographics-table'><thead><tr><th>Name</th><th>Rural</th><th>Urban</th><th>Total</th><th>%age to District</th></tr></thead><tbody>");
            var total = items.OfType<JObject>().Select(x => TryParseWorksheetDecimal(RowValue(x, "total") ?? "") ?? 0m).DefaultIfEmpty(0m).Max();
            foreach (var item in items.OfType<JObject>().Take(35))
            {
                var itemTotal = TryParseWorksheetDecimal(RowValue(item, "total") ?? "") ?? 0m;
                sb.AppendLine($"<tr><td>{Html(RowValue(item, "name") ?? "-")}</td><td>{Html(FormatAnnexureICell(RowValue(item, "rural")))}</td><td>{Html(FormatAnnexureICell(RowValue(item, "urban")))}</td><td>{Html(FormatAnnexureICell(RowValue(item, "total")))}</td><td>{Html(FormatChartValue(PercentageOf(itemTotal, total)))}</td></tr>");
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendDemographicsScStAgePage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            if (rows.Count == 0) return;
            var dataRows = FilterDemographicsRows(rows, state, district).ToList();
            if (dataRows.Count == 0) return;

            sb.AppendLine("<section class='page demographics-page demographics-wide-page'>");
            sb.AppendLine(RenderHeader("Demographics", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Demographics</div>");
            sb.AppendLine("<h2>Estimated Percentage Distribution of Scheduled Castes and Scheduled Tribes by Age-Groups</h2>");
            sb.AppendLine("<table class='pdf-table compact-table demographics-table'><thead><tr><th>Age Group</th><th>SCs</th><th>STs</th></tr></thead><tbody>");
            foreach (var row in dataRows.Take(24))
                sb.AppendLine($"<tr><td>{Html(RowValue(row, "age_group") ?? "-")}</td><td>{Html(FormatAnnexureICell(RowValue(row, "SCs")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "STs")))}</td></tr>");
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendDemographicsReligionPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            if (rows.Count == 0) return;
            var dataRows = FilterDemographicsRows(rows, state, district).ToList();
            if (dataRows.Count == 0) return;

            sb.AppendLine("<section class='page demographics-page demographics-wide-page'>");
            sb.AppendLine(RenderHeader("Demographics", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Demographics</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine("<table class='pdf-table compact-table demographics-table'><thead><tr><th>Religion</th><th>District/State</th><th>Persons</th><th>Males</th><th>Females</th></tr></thead><tbody>");
            foreach (var row in dataRows.Take(28))
                sb.AppendLine($"<tr><td>{Html(RowValue(row, "religion") ?? "-")}</td><td>{Html(RowValue(row, "district") ?? RowValue(row, "state") ?? "-")}</td><td>{Html(FormatAnnexureICell(RowValue(row, "persons")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "male", "males")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "female", "females")))}</td></tr>");
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendDemographicsReligionAgePage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            if (rows.Count == 0) return;
            var dataRows = BuildDemographicsReligionAgeRows(rows, state, district);
            if (dataRows.Count == 0) return;
            var ageGroups = dataRows
                .SelectMany(row => (row["age_groups"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
                .Select(row => RowValue(row, "age_group"))
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            sb.AppendLine("<section class='page demographics-page demographics-religion-age-page'>");
            sb.AppendLine(RenderHeader("Demographics", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Demographics</div>");
            sb.AppendLine("<h2>Estimated Percentage Distribution of Major Religious Communities by Age-Groups</h2>");
            sb.AppendLine("<div class='subsection-title admin-pop-year'>(2019-2021)</div>");
            sb.AppendLine("<table class='pdf-table compact-table demographics-table demographics-religion-age-table'><thead>");
            sb.AppendLine("<tr><th rowspan='2'>Age Group</th>");
            foreach (var group in dataRows.GroupBy(x => DemographicsReligionAgeRegionLabel(x, state, district)))
                sb.AppendLine($"<th colspan='{group.Count()}'>{Html(group.Key)}</th>");
            sb.AppendLine("</tr><tr>");
            foreach (var row in dataRows)
                sb.AppendLine($"<th>{Html(RowValue(row, "religion") ?? "-")}</th>");
            sb.AppendLine("</tr></thead><tbody>");
            foreach (var ageGroup in ageGroups)
            {
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{Html(ageGroup)}</td>");
                foreach (var row in dataRows)
                    sb.AppendLine($"<td>{Html(GetDemographicsReligionAgeValue(row, ageGroup))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static List<JObject> BuildDemographicsReligionAgeRows(List<JObject> rows, States? state, District? district)
        {
            var result = new List<JObject>();
            result.AddRange(rows.Where(row => Matches(RowValue(row, "district"), district?.Name)));
            result.AddRange(rows.Where(row => string.IsNullOrWhiteSpace(RowValue(row, "district")) && Matches(RowValue(row, "state"), state?.Name)));
            result.AddRange(rows.Where(row => string.IsNullOrWhiteSpace(RowValue(row, "district")) && Matches(RowValue(row, "state"), "India")));
            return result
                .Where(row => row["age_groups"] is JArray arr && arr.Count > 0)
                .Distinct()
                .ToList();
        }

        private static string DemographicsReligionAgeRegionLabel(JObject row, States? state, District? district)
        {
            if (Matches(RowValue(row, "district"), district?.Name))
                return district?.Name ?? RowValue(row, "district") ?? "District";
            if (Matches(RowValue(row, "state"), state?.Name))
                return state?.Name ?? RowValue(row, "state") ?? "State";
            return RowValue(row, "state") ?? "India";
        }

        private static string GetDemographicsReligionAgeValue(JObject row, string? ageGroup)
        {
            var item = (row["age_groups"] as JArray)?
                .OfType<JObject>()
                .FirstOrDefault(x => Matches(RowValue(x, "age_group"), ageGroup));
            return FormatAnnexureICell(RowValue(item, "percentage"));
        }

        private void AppendDemographicsCdBlockPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            if (rows.Count == 0) return;
            var dataRows = FilterDemographicsRows(rows, state, district).ToList();
            if (dataRows.Count == 0) return;

            sb.AppendLine("<section class='page demographics-page demographics-wide-page'>");
            sb.AppendLine(RenderHeader("Demographics", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Demographics</div>");
            sb.AppendLine("<h2>CD Block-wise Population</h2>");
            sb.AppendLine("<table class='pdf-table compact-table demographics-table'><thead><tr><th>CD Block</th><th>Households</th><th>Share (%)</th><th>Total Population</th><th>Males</th><th>Females</th><th>Literacy Rate</th></tr></thead><tbody>");
            foreach (var row in dataRows.Take(28))
                sb.AppendLine($"<tr><td>{Html(RowValue(row, "cd_block") ?? "-")}</td><td>{Html(FormatAnnexureICell(RowValue(row, "households")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "district_population_share")))}</td><td>{Html(GetDemographicsPathCell(row, "population.total"))}</td><td>{Html(GetDemographicsPathCell(row, "population.male"))}</td><td>{Html(GetDemographicsPathCell(row, "population.female"))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "literacy_rate")))}</td></tr>");
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static IEnumerable<(string Label, JObject Row)> BuildDemographicsGeoRows(List<JObject> rows, States? state, District? district)
        {
            var result = new List<(string Label, JObject Row)>();
            var districtRow = FindDemographicsGeoRow(rows, state, district, true);
            var stateRow = FindDemographicsGeoRow(rows, state, district, false);
            var indiaRow = rows.FirstOrDefault(x => Matches(RowValue(x, "state"), "India"));

            if (districtRow != null)
                result.Add((district?.Name ?? RowValue(districtRow, "district") ?? "District", districtRow));
            if (stateRow != null && !ReferenceEquals(stateRow, districtRow))
                result.Add((state?.Name ?? RowValue(stateRow, "state") ?? "State", stateRow));
            if (indiaRow != null && !ReferenceEquals(indiaRow, districtRow) && !ReferenceEquals(indiaRow, stateRow))
                result.Add(("India", indiaRow));

            if (result.Count == 0)
                result.AddRange(rows.Take(3).Select(x => (RowValue(x, "district") ?? RowValue(x, "state") ?? "District", x)));

            return result;
        }

        private static JObject? FindDemographicsGeoRow(List<JObject> rows, States? state, District? district, bool districtLevel)
        {
            if (districtLevel)
            {
                return rows.FirstOrDefault(x => Matches(RowValue(x, "district"), district?.Name))
                    ?? rows.FirstOrDefault(x => !string.IsNullOrWhiteSpace(RowValue(x, "district")));
            }

            return rows.FirstOrDefault(x => string.IsNullOrWhiteSpace(RowValue(x, "district")) && Matches(RowValue(x, "state"), state?.Name))
                ?? rows.FirstOrDefault(x => string.IsNullOrWhiteSpace(RowValue(x, "district")) && !Matches(RowValue(x, "state"), "India"));
        }

        private static IEnumerable<JObject> FilterDemographicsRows(List<JObject> rows, States? state, District? district)
        {
            if (rows.Count == 0) return rows;

            var districtRows = rows.Where(x => Matches(RowValue(x, "district"), district?.Name)).ToList();
            if (districtRows.Count > 0) return districtRows;

            districtRows = rows.Where(x => !string.IsNullOrWhiteSpace(RowValue(x, "district"))).ToList();
            if (districtRows.Count > 0) return districtRows;

            var stateRows = rows.Where(x => Matches(RowValue(x, "state"), state?.Name)).ToList();
            return stateRows.Count > 0 ? stateRows : rows;
        }

        private static string GetDemographicsPathCell(JObject? row, params string[] paths)
        {
            foreach (var path in paths)
            {
                var token = ResolvePathToken(row, path);
                if (token == null)
                {
                    var direct = RowValue(row, path);
                    if (!string.IsNullOrWhiteSpace(direct))
                        return FormatAnnexureICell(direct);
                    continue;
                }

                var value = token.Type switch
                {
                    JTokenType.Float or JTokenType.Integer => token.Value<decimal>().ToString("0.##", CultureInfo.InvariantCulture),
                    _ => token.ToString()
                };
                if (!string.IsNullOrWhiteSpace(value))
                    return FormatAnnexureICell(value);
            }

            return "-";
        }

        private static decimal ResolveDemographicMetric(JObject row, string residence)
        {
            return ResolveDemographicsPathDecimal(row, $"{residence}.persons")
                ?? TryParseWorksheetDecimal(RowValue(row, residence) ?? "")
                ?? 0m;
        }

        private static decimal? ResolveDemographicsPathDecimal(JObject? row, string path)
        {
            var token = ResolvePathToken(row, path);
            if (token == null) return null;
            return token.Type switch
            {
                JTokenType.Float or JTokenType.Integer => token.Value<decimal>(),
                _ => TryParseWorksheetDecimal(token.ToString())
            };
        }

        private static decimal PercentageOf(decimal? numerator, decimal? denominator)
        {
            if (!numerator.HasValue || !denominator.HasValue || denominator.Value == 0) return 0m;
            return Math.Round(numerator.Value * 100m / denominator.Value, 2);
        }

        private static string DemographicGenderKey(string label)
        {
            return NormalizeKey(label) switch
            {
                "male" or "males" => "male",
                "female" or "females" => "female",
                _ => "persons"
            };
        }

        private string BuildEconomyHtml(CreateFactBookDetails? detail, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml("Economy", theme, pageNumberStart);
            var rawJson = !string.IsNullOrWhiteSpace(detail?.UploadExcelData)
                ? detail.UploadExcelData
                : ReadJsonDataFile("Economy.txt");
            var sheets = ExtractWorksheets(rawJson);
            if (sheets.Count == 0)
            {
                sb.AppendLine(RenderErrorPage("Economy", "Economy JSON data is empty or could not be read.", state, district));
                return EndHtml(sb);
            }

            var byName = sheets.ToDictionary(x => x.Name, x => x.Rows, StringComparer.OrdinalIgnoreCase);

            AppendEconomyDomesticProductPage(sb, state, district, byName);
            AppendEconomyIncomeGroupsPage(sb, state, district, GetRows(byName, "EstimatedHouseholdsIG"));
            AppendEconomyBankingServicesPage(sb, state, district, GetRows(byName, "HouseholdsAvailingBS"));
            AppendEconomyScbPage(sb, state, district, GetRows(byName, "ScheduledCommercialBanks"), GetRows(byName, "ByBankGroup"));
            AppendEconomyBankGroupDepositsPage(sb, state, district, GetRows(byName, "AggregateDepositsBankGroup"));
            AppendEconomyPopulationGroupPage(sb, state, district, GetRows(byName, "ByPopulationGroup"));
            AppendEconomyOccupationPages(sb, state, district, byName, GetRows(byName, "GRAPH-5"));
            AppendEconomyCooperativeBanksPage(sb, state, district, GetRows(byName, "PhysicalFinancialCCBANKS"));
            AppendEconomyLeadBankPage(sb, state, district, GetRows(byName, "LeadBank"));
            AppendEconomyHouseholdDebtPage(sb, state, district, GetRows(byName, "InvestmentandDebtbyHouseholds"), GetRows(byName, "TotalPOLoanHouseholdsPurpose"));

            return EndHtml(sb);
        }

        private void AppendEconomyDomesticProductPage(StringBuilder sb, States? state, District? district, Dictionary<string, List<JObject>> byName)
        {
            sb.AppendLine("<section class='page economy-page economy-summary-page'>");
            sb.AppendLine(RenderHeader("Economy", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Economy</div>");
            AppendEconomyPriceTable(sb, "Gross District Domestic Product (GDDP)", GetRows(byName, "EGDDP"), state, district);
            AppendEconomyPriceTable(sb, "Net District Domestic Product (NDDP)", GetRows(byName, "ENDDP"), state, district);
            AppendEconomySectoralTable(sb, GetRows(byName, "SectoralGDP"), state, district);
            AppendEconomyPriceTable(sb, "Per Capita Income on NDDP", GetRows(byName, "PerCapitaNDDP"), state, district);
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static void AppendEconomyPriceTable(StringBuilder sb, string title, List<JObject> rows, States? state, District? district)
        {
            if (rows.Count == 0) return;
            var geoRows = BuildEconomyGeoRows(rows, state, district).ToList();
            if (geoRows.Count == 0) return;
            var year = RowValue(geoRows.First().Row, "Year") ?? "";
            var unit = RowValue(geoRows.First().Row, "Unit") ?? "";
            var constantHeader = HeaderText(EconomyFirstHeader(geoRows.Select(x => x.Row), "constant") ?? "At Constant Prices");

            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine($"<div class='unit-label'>{Html(unit)} {Html(string.IsNullOrWhiteSpace(year) ? "" : $"({year})")}</div>");
            sb.AppendLine("<table class='pdf-table compact-table economy-table'><thead><tr><th>District</th><th>At Current Prices</th><th>" + Html(constantHeader) + "</th></tr></thead><tbody>");
            foreach (var item in geoRows)
                sb.AppendLine($"<tr><td>{Html(item.Label)}</td><td>{Html(FormatAnnexureICell(RowValue(item.Row, "At Current Prices")))}</td><td>{Html(FormatAnnexureICell(EconomyFirstValue(item.Row, "constant")))}</td></tr>");
            sb.AppendLine("</tbody></table>");
            AppendEconomyFootnote(sb, geoRows.Select(x => RowValue(x.Row, "Footnote")).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)));
        }

        private static void AppendEconomySectoralTable(StringBuilder sb, List<JObject> rows, States? state, District? district)
        {
            if (rows.Count == 0) return;
            var geoRows = BuildEconomyGeoRows(rows, state, district).ToList();
            if (geoRows.Count == 0) return;
            var year = RowValue(geoRows.First().Row, "Year") ?? "";
            var unit = RowValue(geoRows.First().Row, "Unit") ?? "";

            sb.AppendLine("<h2>Sectoral Contribution of GDP</h2>");
            sb.AppendLine($"<div class='unit-label'>{Html(unit)} {Html(string.IsNullOrWhiteSpace(year) ? "" : $"({year})")}</div>");
            sb.AppendLine("<table class='pdf-table compact-table economy-table economy-sector-table'><thead><tr><th rowspan='2'>District</th><th colspan='3'>At Current Prices</th><th colspan='3'>At Constant Prices</th></tr><tr><th>Agriculture</th><th>Industries</th><th>Services</th><th>Agriculture</th><th>Industries</th><th>Services</th></tr></thead><tbody>");
            foreach (var item in geoRows)
            {
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{Html(item.Label)}</td>");
                sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(item.Row, "At Current Prices - Agriculture")))}</td>");
                sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(item.Row, "At Current Prices - Industries")))}</td>");
                sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(item.Row, "At Current Prices - Services")))}</td>");
                sb.AppendLine($"<td>{Html(FormatAnnexureICell(EconomyFirstValue(item.Row, "constant", "agriculture")))}</td>");
                sb.AppendLine($"<td>{Html(FormatAnnexureICell(EconomyFirstValue(item.Row, "constant", "industries")))}</td>");
                sb.AppendLine($"<td>{Html(FormatAnnexureICell(EconomyFirstValue(item.Row, "constant", "services")))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            AppendEconomyFootnote(sb, geoRows.Select(x => EconomyFirstValue(x.Row, "footnote")).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x) && x != "-"));
        }

        private void AppendEconomyIncomeGroupsPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            if (rows.Count == 0) return;
            var dataRows = BuildEconomyResidenceRows(rows, state, district).ToList();
            if (dataRows.Count == 0) return;
            var incomeHeaders = new[] { "<0.60", "0.60-1.20", "1.20-1.80", "1.80-2.40", "2.40-3.00", "3.00-4.00", "4.00-5.00", "5.00-7.50", "7.50-10.00", "Above 10.00" };

            sb.AppendLine("<section class='page economy-page economy-wide-page'>");
            sb.AppendLine(RenderHeader("Economy", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Economy</div>");
            sb.AppendLine("<h2>Estimated Households by Income Groups</h2>");
            sb.AppendLine($"<div class='unit-label'>{Html(RowValue(dataRows.First().Row, "Unit") ?? "")} ({Html(RowValue(dataRows.First().Row, "Year") ?? "")})</div>");
            sb.AppendLine("<table class='pdf-table compact-table economy-table'><thead><tr><th>Residence</th><th>District</th>");
            foreach (var header in incomeHeaders)
                sb.AppendLine($"<th>{Html(header)}</th>");
            sb.AppendLine("</tr></thead><tbody>");
            foreach (var item in dataRows)
            {
                sb.AppendLine($"<tr><td>{Html(RowValue(item.Row, "Residence") ?? "")}</td><td>{Html(item.Label)}</td>");
                foreach (var header in incomeHeaders)
                    sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(item.Row, header)))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEconomyBankingServicesPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            if (rows.Count == 0) return;
            var dataRows = BuildEconomyResidenceRows(rows, state, district).ToList();
            if (dataRows.Count == 0) return;

            sb.AppendLine("<section class='page economy-page'>");
            sb.AppendLine(RenderHeader("Economy", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Economy</div>");
            sb.AppendLine("<h2>Banking</h2>");
            sb.AppendLine("<h2>Households Availing Banking Services</h2>");
            sb.AppendLine($"<div class='unit-label'>({Html(RowValue(dataRows.First().Row, "Year") ?? "")})</div>");
            sb.AppendLine("<table class='pdf-table compact-table economy-table'><thead><tr><th>Residence</th><th>District</th><th>Total Number of Households</th><th>Total Number of Households Availing Banking Services (%)</th></tr></thead><tbody>");
            foreach (var item in dataRows)
                sb.AppendLine($"<tr><td>{Html(RowValue(item.Row, "Residence") ?? "")}</td><td>{Html(item.Label)}</td><td>{Html(FormatAnnexureICell(RowValue(item.Row, "Total Number of Households")))}</td><td>{Html(FormatAnnexureICell(RowValue(item.Row, "Total Number of Households Availing Banking Services (%)")))}</td></tr>");
            sb.AppendLine("</tbody></table>");

            var districtRows = dataRows.Where(x => Matches(x.Label, district?.Name) || !Matches(x.Label, state?.Name) && !Matches(x.Label, "India")).ToList();
            if (districtRows.Count > 0)
                sb.AppendLine(RenderSvgGroupedBarChart("Percentage of Households Availing Banking Services",
                    districtRows.Select(x => RowValue(x.Row, "Residence") ?? "").ToArray(),
                    new List<ChartData> { new("Percentage", "#70ad47", districtRows.Select(x => ExtractPercent(RowValue(x.Row, "Total Number of Households Availing Banking Services (%)"))).ToArray()) },
                    280));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEconomyScbPage(StringBuilder sb, States? state, District? district, List<JObject> scbRows, List<JObject> bankGroupRows)
        {
            if (scbRows.Count == 0 && bankGroupRows.Count == 0) return;
            sb.AppendLine("<section class='page economy-page economy-wide-page'>");
            sb.AppendLine(RenderHeader("Economy", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Economy</div>");
            if (scbRows.Count > 0)
                AppendEconomyMetricComparisonTable(sb, "Reporting Offices, Deposits, Credit and C-D Ratio of Scheduled Commercial Banks (SCBs)", scbRows, state, district, new[] { "Number of Offices", "Deposit", "Credit", "C-D Ratio" });
            if (bankGroupRows.Count > 0)
                AppendEconomyBankGroupTable(sb, "By Bank Group", bankGroupRows, state, district, new[] { "Number of Reporting Offices", "Deposit", "Credit", "C-D Ratio" });
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEconomyBankGroupDepositsPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            if (rows.Count == 0) return;
            sb.AppendLine("<section class='page economy-page economy-wide-page'>");
            sb.AppendLine(RenderHeader("Economy", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Economy</div>");
            AppendEconomyBankGroupTable(sb, "Aggregate Deposits with SCBs by Types/Bank Groups", rows, state, district, new[] { "Current Deposit", "Saving Deposit", "Term Deposit", "Deposit" });
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEconomyPopulationGroupPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            if (rows.Count == 0) return;
            var dataRows = FilterEconomyRows(rows, state, district).ToList();
            if (dataRows.Count == 0) return;
            sb.AppendLine("<section class='page economy-page economy-wide-page'>");
            sb.AppendLine(RenderHeader("Economy", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Economy</div>");
            sb.AppendLine("<h2>By Population Group</h2>");
            sb.AppendLine($"<div class='unit-label'>{Html(RowValue(dataRows.First(), "Unit") ?? "")} ({Html(RowValue(dataRows.First(), "Year") ?? "")})</div>");
            sb.AppendLine("<table class='pdf-table compact-table economy-table'><thead><tr><th>Population Group</th><th>No. of Offices</th><th>Deposits - No. of Account</th><th>Deposits - Amount</th><th>Credit Amount Outstanding</th></tr></thead><tbody>");
            foreach (var row in dataRows.Take(18))
                sb.AppendLine($"<tr><td>{Html(RowValue(row, "Population Group") ?? "")}</td><td>{Html(FormatAnnexureICell(RowValue(row, "No. of Offices")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "Deposits - No. of Account")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "Deposits - Amount")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "Deposits - Credit Amount Outstanding")))}</td></tr>");
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEconomyOccupationPages(StringBuilder sb, States? state, District? district, Dictionary<string, List<JObject>> byName, List<JObject> chartRows)
        {
            var firstPage = new[]
            {
                ("Agriculture Occupation", "AgricultureOccupation"),
                ("Industry Occupation", "IndustryOccupation")
            };
            AppendEconomyOccupationPage(sb, state, district, firstPage, byName, null);

            var secondPage = new[]
            {
                ("Transport Operators Occupation", "TransportOperatorsOccupation"),
                ("Professional/Other Services Occupation", "ProfessionalServicesOccupation"),
                ("Personal Loans Occupation", "PersonalLoansOccupation")
            };
            AppendEconomyOccupationPage(sb, state, district, secondPage, byName, null);

            var thirdPage = new[]
            {
                ("Trade Occupation", "TradeOccupation"),
                ("Financial Occupation", "FinancialOccupation"),
                ("Total Occupation", "TotalOccupation")
            };
            var chartHtml = BuildEconomyOccupationChart(chartRows, state, district);
            AppendEconomyOccupationPage(sb, state, district, thirdPage, byName, chartHtml);
        }

        private void AppendEconomyOccupationPage(StringBuilder sb, States? state, District? district, (string Title, string Sheet)[] tables, Dictionary<string, List<JObject>> byName, string? chartHtml)
        {
            if (!tables.Any(x => GetRows(byName, x.Sheet).Count > 0)) return;
            sb.AppendLine("<section class='page economy-page economy-wide-page'>");
            sb.AppendLine(RenderHeader("Economy", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Economy</div>");
            foreach (var table in tables)
                AppendEconomyOccupationTable(sb, table.Title, GetRows(byName, table.Sheet), state, district);
            if (!string.IsNullOrWhiteSpace(chartHtml))
                sb.AppendLine(chartHtml);
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static void AppendEconomyOccupationTable(StringBuilder sb, string title, List<JObject> rows, States? state, District? district)
        {
            var dataRows = FilterEconomyRows(rows, state, district).ToList();
            if (dataRows.Count == 0) return;
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine($"<div class='unit-label'>{Html(RowValue(dataRows.First(), "Unit") ?? "")} ({Html(RowValue(dataRows.First(), "Year") ?? "")})</div>");
            sb.AppendLine("<table class='pdf-table compact-table economy-table'><thead><tr><th>Particulars</th><th>Classification of Occupation</th><th>Number of Accounts</th><th>Amount Outstanding</th></tr></thead><tbody>");
            foreach (var row in dataRows.Take(16))
            {
                sb.AppendLine("<tr>");
                sb.AppendLine("<td>Number of Accounts / Amount Outstanding</td>");
                sb.AppendLine($"<td>{Html(RowValue(row, "Classification of Occupation") ?? title)}</td>");
                sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(row, "Number of\nAccounts", "Number of Accounts")))}</td>");
                sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(row, "Amount Outstanding")))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
        }

        private void AppendEconomyCooperativeBanksPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            if (rows.Count == 0) return;
            var geoRows = BuildEconomyGeoRows(rows, state, district).ToList();
            if (geoRows.Count == 0) return;
            var headers = BuildHeaders(rows).Where(x => !IsEconomyGeoColumn(x) && !Matches(x, "Footnote")).Take(38).ToList();
            sb.AppendLine("<section class='page economy-page economy-coop-page'>");
            sb.AppendLine(RenderHeader("Economy", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Economy</div>");
            sb.AppendLine("<h2>Physical and Financial Performance of District Central Cooperative Banks</h2>");
            sb.AppendLine($"<div class='unit-label'>{Html(RowValue(geoRows.First().Row, "Unit") ?? "")} ({Html(RowValue(geoRows.First().Row, "Year") ?? "")})</div>");
            sb.AppendLine("<table class='pdf-table compact-table economy-table'><thead><tr><th>Particulars</th>");
            foreach (var row in geoRows)
                sb.AppendLine($"<th>{Html(row.Label)}</th>");
            sb.AppendLine("</tr></thead><tbody>");
            foreach (var header in headers)
            {
                sb.AppendLine($"<tr><td>{Html(HeaderText(header))}</td>");
                foreach (var row in geoRows)
                    sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(row.Row, header)))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEconomyLeadBankPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var row = FilterEconomyRows(rows, state, district).FirstOrDefault();
            if (row == null) return;
            var fields = new[] { "Name of Lead Bank", "Designation", "Phone Number", "e-mail Id", "Address" };
            sb.AppendLine("<section class='page economy-page economy-lead-bank-page'>");
            sb.AppendLine(RenderHeader("Economy", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Economy</div>");
            sb.AppendLine("<h2>Lead Bank</h2>");
            sb.AppendLine("<table class='pdf-table compact-table economy-table economy-lead-table'><tbody>");
            foreach (var field in fields)
                sb.AppendLine($"<tr><td>{Html(HeaderText(field))}</td><td>{Html(FormatAnnexureICell(RowValue(row, field)))}</td></tr>");
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEconomyHouseholdDebtPage(StringBuilder sb, States? state, District? district, List<JObject> investmentRows, List<JObject> purposeRows)
        {
            if (investmentRows.Count == 0 && purposeRows.Count == 0) return;
            sb.AppendLine("<section class='page economy-page economy-wide-page'>");
            sb.AppendLine(RenderHeader("Economy", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Economy</div>");
            var investment = FilterEconomyRows(investmentRows, state, district).ToList();
            if (investment.Count > 0)
            {
                sb.AppendLine("<h2>Estimated of Investment and Debt by Households</h2>");
                sb.AppendLine("<table class='pdf-table compact-table economy-table'><thead><tr><th>Sector</th><th>Household Types</th><th>AOD</th><th>AVA</th><th>AODL</th><th>DAR (%)</th><th>IOI (%)</th></tr></thead><tbody>");
                foreach (var row in investment.Take(18))
                    sb.AppendLine($"<tr><td>{Html(RowValue(row, "Residence") ?? "")}</td><td>{Html(RowValue(row, "Household type") ?? "")}</td><td>{Html(FormatAnnexureICell(RowValue(row, "AOD (In Rs.)")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "AVA (In Rs.)")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "AODL (In Rs.)")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "DAR (%)")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "IOI (%)")))}</td></tr>");
                sb.AppendLine("</tbody></table>");
            }
            var purposes = FilterEconomyRows(purposeRows, state, district).ToList();
            if (purposes.Count > 0)
            {
                sb.AppendLine("<h2>Estimated Percentage of Outstanding Loan of Households and Amount of Cash Loan by Purpose</h2>");
                sb.AppendLine("<table class='pdf-table compact-table economy-table'><thead><tr><th>Sector</th><th>Purpose of Loan</th><th>%age of Total Outstanding Loan of Households</th><th>Amount of Cash Loan (Rs. in Crore)</th></tr></thead><tbody>");
                foreach (var row in purposes.Take(20))
                    sb.AppendLine($"<tr><td>{Html(RowValue(row, "Sector") ?? "")}</td><td>{Html(RowValue(row, "Purpose of Loans") ?? "")}</td><td>{Html(FormatAnnexureICell(RowValue(row, "%age of Total Outstanding Loan of Households")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "Amount of Cash Loan\n(Rs. in Crore)", "Amount of Cash Loan (Rs. in Crore)")))}</td></tr>");
                sb.AppendLine("</tbody></table>");
            }
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static void AppendEconomyMetricComparisonTable(StringBuilder sb, string title, List<JObject> rows, States? state, District? district, string[] metrics)
        {
            var geoRows = BuildEconomyGeoRows(rows, state, district).ToList();
            if (geoRows.Count == 0) return;
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine($"<div class='unit-label'>{Html(RowValue(geoRows.First().Row, "Unit") ?? "")} ({Html(RowValue(geoRows.First().Row, "Year") ?? "")})</div>");
            sb.AppendLine("<table class='pdf-table compact-table economy-table'><thead><tr><th>Particulars</th>");
            foreach (var item in geoRows)
                sb.AppendLine($"<th>{Html(item.Label)}</th>");
            sb.AppendLine("</tr></thead><tbody>");
            foreach (var metric in metrics)
            {
                sb.AppendLine($"<tr><td>{Html(metric)}</td>");
                foreach (var item in geoRows)
                    sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(item.Row, metric)))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
        }

        private static void AppendEconomyBankGroupTable(StringBuilder sb, string title, List<JObject> rows, States? state, District? district, string[] metrics)
        {
            var geoRows = BuildEconomyGeoRows(rows, state, district).ToList();
            if (geoRows.Count == 0) return;
            var bankGroups = new[] { "Regional Rural Banks", "Private Sector Banks", "Foreign Banks", "Public Sector Banks", "Small Finance Banks", "Payment Banks", "All Scheduled Commerce Bank", "All Scheduled Commercial Banks" };
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine($"<div class='unit-label'>{Html(RowValue(geoRows.First().Row, "Unit") ?? "")} ({Html(RowValue(geoRows.First().Row, "Year") ?? "")})</div>");
            sb.AppendLine("<table class='pdf-table compact-table economy-table'><thead><tr><th>Bank Group</th><th>Particulars</th>");
            foreach (var item in geoRows)
                sb.AppendLine($"<th>{Html(item.Label)}</th>");
            sb.AppendLine("</tr></thead><tbody>");
            foreach (var group in bankGroups)
            {
                if (!geoRows.Any(x => metrics.Any(m => RowValue(x.Row, $"{group} - {m}") != null)))
                    continue;
                foreach (var metric in metrics)
                {
                    sb.AppendLine("<tr>");
                    sb.AppendLine($"<td>{Html(group)}</td><td>{Html(metric)}</td>");
                    foreach (var item in geoRows)
                        sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(item.Row, $"{group} - {metric}")))}</td>");
                    sb.AppendLine("</tr>");
                }
            }
            sb.AppendLine("</tbody></table>");
        }

        private string? BuildEconomyOccupationChart(List<JObject> rows, States? state, District? district)
        {
            var row = FilterEconomyRows(rows, state, district).FirstOrDefault();
            if (row == null) return null;
            var headers = BuildHeaders(new[] { row }).Where(x => !IsEconomyGeoColumn(x)).ToList();
            if (headers.Count == 0) return null;
            return RenderSvgGroupedBarChart("Percentage of Amount Outstanding Credit by Occupation",
                headers.Select(HeaderText).ToArray(),
                new List<ChartData> { new("Percentage", "#70ad47", headers.Select(x => TryParseWorksheetDecimal(RowValue(row, x) ?? "") ?? 0m).ToArray()) },
                260);
        }

        private static IEnumerable<(string Label, JObject Row)> BuildEconomyResidenceRows(List<JObject> rows, States? state, District? district)
        {
            var orderedGeo = BuildEconomyGeoRows(rows, state, district).ToList();
            foreach (var residence in new[] { "Total", "Rural", "Urban", "Semi-urban", "Metropolitan" })
            {
                foreach (var geo in orderedGeo)
                {
                    var row = rows.FirstOrDefault(x =>
                        Matches(RowValue(x, "Residence", "Population Group"), residence) &&
                        Matches(RowValue(x, "States", "State"), RowValue(geo.Row, "States", "State")) &&
                        Matches(RowValue(x, "Districts", "District"), RowValue(geo.Row, "Districts", "District")));
                    if (row != null)
                        yield return (geo.Label, row);
                }
            }
        }

        private static IEnumerable<(string Label, JObject Row)> BuildEconomyGeoRows(List<JObject> rows, States? state, District? district)
        {
            var districtRow = FindEconomyGeoRow(rows, state, district, true);
            var stateRow = FindEconomyGeoRow(rows, state, district, false);
            var indiaRow = rows.FirstOrDefault(x => Matches(RowValue(x, "States", "State"), "India"));

            if (districtRow != null)
                yield return (district?.Name ?? RowValue(districtRow, "Districts", "District") ?? "District", districtRow);
            if (stateRow != null && !ReferenceEquals(stateRow, districtRow))
                yield return (state?.Name ?? RowValue(stateRow, "States", "State") ?? "State", stateRow);
            if (indiaRow != null && !ReferenceEquals(indiaRow, districtRow) && !ReferenceEquals(indiaRow, stateRow))
                yield return ("India", indiaRow);
        }

        private static JObject? FindEconomyGeoRow(List<JObject> rows, States? state, District? district, bool districtLevel)
        {
            if (districtLevel)
            {
                return rows.FirstOrDefault(x => Matches(RowValue(x, "Districts", "District"), district?.Name))
                    ?? rows.FirstOrDefault(x => !string.IsNullOrWhiteSpace(RowValue(x, "Districts", "District")));
            }

            return rows.FirstOrDefault(x => string.IsNullOrWhiteSpace(RowValue(x, "Districts", "District")) && Matches(RowValue(x, "States", "State"), state?.Name))
                ?? rows.FirstOrDefault(x => string.IsNullOrWhiteSpace(RowValue(x, "Districts", "District")) && !Matches(RowValue(x, "States", "State"), "India"));
        }

        private static IEnumerable<JObject> FilterEconomyRows(List<JObject> rows, States? state, District? district)
        {
            if (rows.Count == 0) return rows;
            var districtRows = rows.Where(x => Matches(RowValue(x, "Districts", "District"), district?.Name)).ToList();
            if (districtRows.Count > 0) return districtRows;
            districtRows = rows.Where(x => !string.IsNullOrWhiteSpace(RowValue(x, "Districts", "District"))).ToList();
            if (districtRows.Count > 0) return districtRows;
            var stateRows = rows.Where(x => Matches(RowValue(x, "States", "State"), state?.Name)).ToList();
            return stateRows.Count > 0 ? stateRows : rows;
        }

        private static string? EconomyFirstHeader(IEnumerable<JObject> rows, params string[] contains)
        {
            return rows.SelectMany(x => x.Properties())
                .Select(x => x.Name)
                .FirstOrDefault(name => contains.All(part => NormalizeKey(name).Contains(NormalizeKey(part), StringComparison.OrdinalIgnoreCase)));
        }

        private static string EconomyFirstValue(JObject row, params string[] contains)
        {
            var prop = row.Properties()
                .FirstOrDefault(x => contains.All(part => NormalizeKey(x.Name).Contains(NormalizeKey(part), StringComparison.OrdinalIgnoreCase)));
            return FormatAnnexureICell(prop?.Value?.ToString());
        }

        private static bool IsEconomyGeoColumn(string header)
        {
            var normalized = NormalizeKey(header);
            return normalized is "states" or "state" or "districts" or "district" or "year" or "unit";
        }

        private static decimal ExtractPercent(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return 0m;
            var match = Regex.Match(value, @"\(([-+]?\d+(\.\d+)?)\)");
            if (match.Success && decimal.TryParse(match.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
                return parsed;
            return TryParseWorksheetDecimal(value) ?? 0m;
        }

        private static void AppendEconomyFootnote(StringBuilder sb, string? note)
        {
            if (!string.IsNullOrWhiteSpace(note) && note != "-")
                sb.AppendLine($"<p class='economy-note'>{Html(note)}</p>");
        }

        private string BuildMarketSizeHtml(CreateFactBookDetails? detail, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml("Market Size", theme, pageNumberStart);
            var rawJson = !string.IsNullOrWhiteSpace(detail?.UploadExcelData)
                ? detail.UploadExcelData
                : ReadJsonDataFile("Market Size.txt");
            var sheets = ExtractWorksheets(rawJson);
            if (sheets.Count == 0)
            {
                sb.AppendLine(RenderErrorPage("Market Size", "Market Size JSON data is empty or could not be read.", state, district));
                return EndHtml(sb);
            }

            var byName = sheets.ToDictionary(x => x.Name, x => x.Rows, StringComparer.OrdinalIgnoreCase);
            AppendMarketSizePage(sb, state, district, "Broad Category-wise Estimated Monthly Per Capita Expenditure - Total", GetRows(byName, "BCWEMPCExpenditureTotal"), "MonthlyPerCapitaExpenditure");
            AppendMarketSizePage(sb, state, district, "Broad Category-wise Estimated Monthly Per Capita Expenditure - Rural", GetRows(byName, "BCWEMPCExpenditureRural"), "MonthlyPerCapitaExpenditure");
            AppendMarketSizePage(sb, state, district, "Broad Category-wise Estimated Monthly Per Capita Expenditure - Urban", GetRows(byName, "BCWEMPCExpenditureUrban"), "MonthlyPerCapitaExpenditure");
            AppendMarketSizePage(sb, state, district, "Broad Category-wise Estimated Annual Expenditure - Total", GetRows(byName, "BCWAExpenditureTotal"), "EstimatedAnnualExpenditure");
            AppendMarketSizePage(sb, state, district, "Broad Category-wise Estimated Annual Expenditure - Rural", GetRows(byName, "BCWAExpenditureRural"), "EstimatedAnnualExpenditure");
            AppendMarketSizePage(sb, state, district, "Broad Category-wise Estimated Annual Expenditure - Urban", GetRows(byName, "BCWAExpenditureUrban"), "EstimatedAnnualExpenditure");

            return EndHtml(sb);
        }

        private void AppendMarketSizePage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, string totalHeader)
        {
            if (rows.Count == 0) return;
            var geoRows = BuildMarketSizeGeoRows(rows, state, district).ToList();
            if (geoRows.Count == 0) return;
            var firstRow = geoRows.First().Row;
            var headers = BuildMarketSizeHeaders(rows, totalHeader);

            sb.AppendLine("<section class='page market-size-page'>");
            sb.AppendLine(RenderHeader("Market Size", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Market Size</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine($"<div class='unit-label'>{Html(RowValue(firstRow, "Unit") ?? "")} ({Html(RowValue(firstRow, "Year") ?? "")})</div>");
            sb.AppendLine("<table class='pdf-table compact-table market-size-table'><thead><tr><th>Particulars</th>");
            foreach (var item in geoRows)
                sb.AppendLine($"<th>{Html(item.Label)}</th>");
            sb.AppendLine("</tr></thead><tbody>");
            foreach (var header in headers)
            {
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{Html(MarketSizeHeaderText(header))}</td>");
                foreach (var item in geoRows)
                    sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(item.Row, header)))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static List<string> BuildMarketSizeHeaders(List<JObject> rows, string totalHeader)
        {
            var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "State",
                "States",
                "District",
                "Districts",
                "Year",
                "Unit",
                "Footnote"
            };

            var headers = BuildHeaders(rows)
                .Where(x => !excluded.Contains(x))
                .ToList();
            if (headers.Remove(totalHeader))
                headers.Add(totalHeader);
            return headers;
        }

        private static IEnumerable<(string Label, JObject Row)> BuildMarketSizeGeoRows(List<JObject> rows, States? state, District? district)
        {
            var districtRow = rows.FirstOrDefault(x => Matches(RowValue(x, "District", "Districts"), district?.Name))
                ?? rows.FirstOrDefault(x => !string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")));
            var stateRow = rows.FirstOrDefault(x => string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")) && Matches(RowValue(x, "State", "States"), state?.Name))
                ?? rows.FirstOrDefault(x => string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")) && !Matches(RowValue(x, "State", "States"), "India"));
            var indiaRow = rows.FirstOrDefault(x => Matches(RowValue(x, "State", "States"), "India"));

            if (districtRow != null)
                yield return (district?.Name ?? RowValue(districtRow, "District", "Districts") ?? "District", districtRow);
            if (stateRow != null && !ReferenceEquals(stateRow, districtRow))
                yield return (state?.Name ?? RowValue(stateRow, "State", "States") ?? "State", stateRow);
            if (indiaRow != null && !ReferenceEquals(indiaRow, districtRow) && !ReferenceEquals(indiaRow, stateRow))
                yield return ("India", indiaRow);
        }

        private static string MarketSizeHeaderText(string header)
        {
            return header switch
            {
                "PulsesAndPulseProducts" => "Pulses & Pulse Products",
                "MilkAndMilkProducts" => "Milk & Milk Products",
                "SaltAndSugar" => "Salt & Sugar",
                "EdibleOil" => "Edible Oil",
                "EggFishMeat" => "Egg, Fish & Meat",
                "FruitsFresh" => "Fruits (Fresh)",
                "FruitsDry" => "Fruits (Dry)",
                "ServedProcessedFood" => "Served Processed Food",
                "PackagedProcessedFood" => "Packaged Processed Food",
                "FuelAndLight" => "Fuel and Light",
                "MedicalHospitalisation" => "Medical Hospitalisation",
                "MedicalNonHospitalisation" => "Medical Non-Hospitalisation",
                "ToiletArticles" => "Toilet Articles",
                "OtherHouseholdConsumables" => "Other Household Consumables",
                "ConsumerServicesExcludingConveyance" => "Consumer Services Excluding Conveyance",
                "BeddingEtc" => "Bedding, Etc.",
                "SportsGoods" => "Sports Goods",
                "FurnitureAndFixtures" => "Furniture & Fixtures",
                "GoodsForRecreation" => "Goods for Recreation",
                "CrockeryAndUtensils" => "Crockery & Utensils",
                "CookingAndOtherHouseholdAppliances" => "Cooking & Other Household Appliances",
                "PersonalTransportEquipment" => "Personal Transport Equipment",
                "MedicalEquipment" => "Medical Equipment",
                "OtherPersonalGoods" => "Other Personal Goods",
                "ResidentialBuildingLandAndDurables" => "Residential Building, Land and Durables",
                "JewelleryAndOrnaments" => "Jewellery & Ornaments",
                "MonthlyPerCapitaExpenditure" => "Monthly Per Capita Expenditure",
                "EstimatedAnnualExpenditure" => "Estimated Annual Expenditure",
                _ => Regex.Replace(HeaderText(header), "([a-z])([A-Z])", "$1 $2")
            };
        }

        private string BuildLifeStyleHtml(CreateFactBookDetails? detail, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml("Life Style", theme, pageNumberStart);
            var rawJson = !string.IsNullOrWhiteSpace(detail?.UploadExcelData)
                ? detail.UploadExcelData
                : ReadJsonDataFile("Life Style.txt");
            var sheets = ExtractWorksheets(rawJson);
            if (sheets.Count == 0)
            {
                sb.AppendLine(RenderErrorPage("Life Style", "Life Style JSON data is empty or could not be read.", state, district));
                return EndHtml(sb);
            }

            var byName = sheets.ToDictionary(x => x.Name, x => x.Rows, StringComparer.OrdinalIgnoreCase);
            AppendLifeStyleAssetPage(sb, state, district, "Households having Radio/Transistor, Television", GetRows(byName, "HRTransistorTelevision"), new[] { "Radio /Transistor (%)", "Television (%)" }, "Percentage of Households having Radio/Transistor, Television");
            AppendLifeStyleAssetPage(sb, state, district, "Households having Computer/Laptop/Internet", GetRows(byName, "HCLaptopInternet"), new[] { "Computer/Laptop - With Internet  (%)", "Computer/Laptop - Without Internet  (%)", "Computer/Laptop - Total  (%)" }, "Percentage of Households having Computer/Laptop");
            AppendLifeStyleAssetPage(sb, state, district, "Households having Telephone/Mobile Phone", GetRows(byName, "HSTMobilePhone"), new[] { "Telephone/Mobile Phone - Landline Only  (%)", "Telephone/Mobile Phone - Mobile only  (%)", "Telephone/Mobile Phone - Both  (%)" }, "Percentage of Households having Telephone/Mobile Phone");
            AppendLifeStyleVehiclePage(sb, state, district, GetRows(byName, "HBSMCMCJeepVan"), GetRows(byName, "PHHM_Telephone"));
            AppendLifeStyleMediaPage(sb, state, district, GetRows(byName, "CirculationofDailyNewspapers"), GetRows(byName, "PDWB_Characteristics"), GetRows(byName, "UK_02"));

            return EndHtml(sb);
        }

        private void AppendLifeStyleAssetPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, string[] metricHeaders, string chartTitle)
        {
            if (rows.Count == 0) return;
            var dataRows = BuildLifeStyleResidenceRows(rows, state, district).ToList();
            if (dataRows.Count == 0) return;

            sb.AppendLine("<section class='page life-style-page'>");
            sb.AppendLine(RenderHeader("Life Style", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Life Style</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine($"<div class='unit-label'>({Html(RowValue(dataRows.First().Row, "Year") ?? "")})</div>");
            sb.AppendLine("<table class='pdf-table compact-table life-style-table'><thead><tr><th>Residence</th><th>District</th><th>Total Number of Households</th>");
            foreach (var metric in metricHeaders)
                sb.AppendLine($"<th>{Html(LifeStyleHeaderText(metric))}</th>");
            sb.AppendLine("</tr></thead><tbody>");
            foreach (var item in dataRows)
            {
                sb.AppendLine($"<tr><td>{Html(RowValue(item.Row, "Residence") ?? "")}</td><td>{Html(item.Label)}</td><td>{Html(FormatAnnexureICell(RowValue(item.Row, "Total Number of Households")))}</td>");
                foreach (var metric in metricHeaders)
                    sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(item.Row, metric)))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");

            var districtRows = dataRows.Where(x => IsDistrictLabel(x.Label, state, district)).ToList();
            if (districtRows.Count > 0)
            {
                sb.AppendLine(RenderSvgGroupedBarChart(chartTitle,
                    districtRows.Select(x => RowValue(x.Row, "Residence") ?? "").ToArray(),
                    metricHeaders.Select((metric, index) => new ChartData(
                        LifeStyleHeaderText(metric).Replace(" (%)", ""),
                        index == 0 ? "#70ad47" : index == 1 ? "#5b9bd5" : "#a5a5a5",
                        districtRows.Select(x => ExtractPercent(RowValue(x.Row, metric))).ToArray())).ToList(),
                    285));
            }

            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendLifeStyleVehiclePage(StringBuilder sb, States? state, District? district, List<JObject> vehicleRows, List<JObject> estimatedRows)
        {
            if (vehicleRows.Count == 0 && estimatedRows.Count == 0) return;

            sb.AppendLine("<section class='page life-style-page life-style-wide-page'>");
            sb.AppendLine(RenderHeader("Life Style", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Life Style</div>");
            if (vehicleRows.Count > 0)
            {
                sb.AppendLine("<h2>Households having Bicycle, Scooter/Motor Cycle/Moped & Car/Jeep/Van</h2>");
                sb.AppendLine(RenderLifeStyleResidenceTable(vehicleRows, state, district, new[] { "Bicycle  (%)", "Scooter/\nMotor-cycle/\nMoped (%)", "Car/Jeep/Van (%)" }));
            }
            if (estimatedRows.Count > 0)
            {
                sb.AppendLine("<h2>Estimated Percentage of Households having Mobile Telephone, Internet, Bicycle, Motorcycle or Scooter & Cars</h2>");
                sb.AppendLine(RenderLifeStyleResidenceTable(estimatedRows, state, district, new[] { "Mobile Telephone", "Internet", "Bicycle", "Motorcycle or Scooter", "Cars" }, false));
            }
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendLifeStyleMediaPage(StringBuilder sb, States? state, District? district, List<JObject> newspaperRows, List<JObject> mediaRows, List<JObject> cinemaRows)
        {
            if (newspaperRows.Count == 0 && mediaRows.Count == 0 && cinemaRows.Count == 0) return;

            sb.AppendLine("<section class='page life-style-page life-style-media-page'>");
            sb.AppendLine(RenderHeader("Life Style", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Life Style</div>");
            AppendLifeStyleNewspaperTable(sb, newspaperRows, state, district);
            AppendLifeStyleMediaExposureTable(sb, mediaRows, state, district);
            AppendLifeStyleCinemaTable(sb, cinemaRows, state, district);
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static string RenderLifeStyleResidenceTable(List<JObject> rows, States? state, District? district, string[] metricHeaders, bool includeHouseholds = true)
        {
            var dataRows = BuildLifeStyleResidenceRows(rows, state, district).ToList();
            if (dataRows.Count == 0) return "";
            var sb = new StringBuilder();
            sb.AppendLine("<table class='pdf-table compact-table life-style-table'><thead><tr><th>Residence</th><th>District</th>");
            if (includeHouseholds)
                sb.AppendLine("<th>Total Number of Households</th>");
            foreach (var metric in metricHeaders)
                sb.AppendLine($"<th>{Html(LifeStyleHeaderText(metric))}</th>");
            sb.AppendLine("</tr></thead><tbody>");
            foreach (var item in dataRows)
            {
                sb.AppendLine($"<tr><td>{Html(RowValue(item.Row, "Residence") ?? "")}</td><td>{Html(item.Label)}</td>");
                if (includeHouseholds)
                    sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(item.Row, "Total Number of Households")))}</td>");
                foreach (var metric in metricHeaders)
                    sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(item.Row, metric)))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static void AppendLifeStyleNewspaperTable(StringBuilder sb, List<JObject> rows, States? state, District? district)
        {
            var dataRows = FilterLifeStyleRows(rows, state, district).Take(9).ToList();
            if (dataRows.Count == 0) return;
            sb.AppendLine("<h2>Circulation of Daily Newspapers</h2>");
            sb.AppendLine($"<div class='unit-label'>({Html(RowValue(dataRows.First(), "Year") ?? "")})</div>");
            sb.AppendLine("<table class='pdf-table compact-table life-style-table'><thead><tr><th>Publication</th><th>Edition</th><th>Language</th><th>Average Circulation</th></tr></thead><tbody>");
            foreach (var row in dataRows)
                sb.AppendLine($"<tr><td>{Html(RowValue(row, "Publication") ?? "")}</td><td>{Html(RowValue(row, "Edition") ?? "")}</td><td>{Html(RowValue(row, "Language") ?? "")}</td><td>{Html(FormatAnnexureICell(RowValue(row, "Average\nCirculation", "Average Circulation")))}</td></tr>");
            sb.AppendLine("</tbody></table>");
        }

        private static void AppendLifeStyleMediaExposureTable(StringBuilder sb, List<JObject> rows, States? state, District? district)
        {
            var dataRows = FilterLifeStyleRows(rows, state, district).Take(18).ToList();
            if (dataRows.Count == 0) return;
            sb.AppendLine("<h2>Estimated Percentage Distribution of Women and Men (Age 15-49 Group) by Selected Background Characteristics</h2>");
            sb.AppendLine($"<div class='unit-label'>({Html(RowValue(dataRows.First(), "Year") ?? "")})</div>");
            sb.AppendLine("<table class='pdf-table compact-table life-style-table life-style-media-table'><thead><tr><th>District</th><th>Media</th><th>Women %</th><th>Men %</th><th>Weighted Women</th><th>Weighted Men</th><th>Unweighted Women</th><th>Unweighted Men</th></tr></thead><tbody>");
            foreach (var row in dataRows)
            {
                var label = RowValue(row, "Districts", "District");
                if (string.IsNullOrWhiteSpace(label))
                    label = RowValue(row, "States", "State");
                sb.AppendLine($"<tr><td>{Html(label)}</td><td>{Html(RowValue(row, "Media") ?? "")}</td><td>{Html(FormatAnnexureICell(RowValue(row, "Weighted %age - Women")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "Weighted %age - Men")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "No. of Weighted - Women")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "No. of Weighted - Men")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "No. of Unweighted - Women")))}</td><td>{Html(FormatAnnexureICell(RowValue(row, "No. of Unweighted - Men")))}</td></tr>");
            }
            sb.AppendLine("</tbody></table>");
        }

        private static void AppendLifeStyleCinemaTable(StringBuilder sb, List<JObject> rows, States? state, District? district)
        {
            var dataRows = FilterLifeStyleRows(rows, state, district).Take(3).ToList();
            if (dataRows.Count == 0) return;
            sb.AppendLine("<h2>Number of Cinema Halls with Seating Capacity</h2>");
            sb.AppendLine($"<div class='unit-label'>In Nos. ({Html(RowValue(dataRows.First(), "Year") ?? "")})</div>");
            sb.AppendLine("<table class='pdf-table compact-table life-style-table'><thead><tr><th>District</th><th>Cinema Halls</th></tr></thead><tbody>");
            foreach (var row in dataRows)
                sb.AppendLine($"<tr><td>{Html(RowValue(row, "Districts", "District") ?? RowValue(row, "State", "States") ?? "")}</td><td>{Html(FormatAnnexureICell(RowValue(row, "Cinema Halls")))}</td></tr>");
            sb.AppendLine("</tbody></table>");
        }

        private static IEnumerable<(string Label, JObject Row)> BuildLifeStyleResidenceRows(List<JObject> rows, States? state, District? district)
        {
            var geoRows = BuildLifeStyleGeoRows(rows, state, district).ToList();
            foreach (var residence in new[] { "Total", "Rural", "Urban" })
            {
                foreach (var geo in geoRows)
                {
                    var row = rows.FirstOrDefault(x =>
                        Matches(RowValue(x, "Residence"), residence) &&
                        Matches(RowValue(x, "States", "State"), RowValue(geo.Row, "States", "State")) &&
                        Matches(RowValue(x, "Districts", "District"), RowValue(geo.Row, "Districts", "District")));
                    if (row != null)
                        yield return (geo.Label, row);
                }
            }
        }

        private static IEnumerable<(string Label, JObject Row)> BuildLifeStyleGeoRows(List<JObject> rows, States? state, District? district)
        {
            var districtRow = rows.FirstOrDefault(x => Matches(RowValue(x, "Districts", "District"), district?.Name))
                ?? rows.FirstOrDefault(x => !string.IsNullOrWhiteSpace(RowValue(x, "Districts", "District")));
            var stateRow = rows.FirstOrDefault(x => string.IsNullOrWhiteSpace(RowValue(x, "Districts", "District")) && Matches(RowValue(x, "States", "State"), state?.Name))
                ?? rows.FirstOrDefault(x => string.IsNullOrWhiteSpace(RowValue(x, "Districts", "District")) && !Matches(RowValue(x, "States", "State"), "India"));
            var indiaRow = rows.FirstOrDefault(x => Matches(RowValue(x, "States", "State"), "India"));

            if (districtRow != null)
                yield return (district?.Name ?? RowValue(districtRow, "Districts", "District") ?? "District", districtRow);
            if (stateRow != null && !ReferenceEquals(stateRow, districtRow))
                yield return (state?.Name ?? RowValue(stateRow, "States", "State") ?? "State", stateRow);
            if (indiaRow != null && !ReferenceEquals(indiaRow, districtRow) && !ReferenceEquals(indiaRow, stateRow))
                yield return ("India", indiaRow);
        }

        private static IEnumerable<JObject> FilterLifeStyleRows(List<JObject> rows, States? state, District? district)
        {
            if (rows.Count == 0) return rows;
            var districtRows = rows.Where(x => Matches(RowValue(x, "Districts", "District"), district?.Name)).ToList();
            if (districtRows.Count > 0) return districtRows;
            districtRows = rows.Where(x => !string.IsNullOrWhiteSpace(RowValue(x, "Districts", "District"))).ToList();
            if (districtRows.Count > 0) return districtRows;
            var stateRows = rows.Where(x => Matches(RowValue(x, "States", "State"), state?.Name)).ToList();
            return stateRows.Count > 0 ? stateRows : rows;
        }

        private static bool IsDistrictLabel(string label, States? state, District? district)
        {
            if (!string.IsNullOrWhiteSpace(district?.Name))
                return Matches(label, district.Name);
            return !Matches(label, state?.Name) && !Matches(label, "India");
        }

        private static string LifeStyleHeaderText(string header)
        {
            return header.Replace("\n", " ") switch
            {
                "Radio /Transistor (%)" => "Radio / Transistor (%)",
                "Computer/Laptop - With Internet  (%)" => "With Internet (%)",
                "Computer/Laptop - Without Internet  (%)" => "Without Internet (%)",
                "Computer/Laptop - Total  (%)" => "Total (%)",
                "Telephone/Mobile Phone - Landline Only  (%)" => "Landline Only (%)",
                "Telephone/Mobile Phone - Mobile only  (%)" => "Mobile Only (%)",
                "Telephone/Mobile Phone - Both  (%)" => "Both (%)",
                "Bicycle  (%)" => "Bicycle (%)",
                "Scooter/ Motor-cycle/ Moped (%)" => "Scooter/Motor-cycle/Moped (%)",
                _ => HeaderText(header).Replace("\n", " ")
            };
        }

        private string? ResolveCoverImageSource(CreateFactBookDetails? detail, States? state, string? defaultCoverImagePath = null)
        {
            var stateMap = state?.GetType().GetProperty("StateMap")?.GetValue(state)?.ToString();
            var candidates = new[]
            {
                detail?.UploadExcelData,
                detail?.UploadImageData,
                detail?.UploadTextData,
                detail?.UploadFileName,
                defaultCoverImagePath,
                stateMap
            }.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();

            var worksheetMap = ExtractWorksheets(detail?.UploadExcelData)
                .SelectMany(x => x.Rows)
                .SelectMany(x => x.Properties())
                .Select(x => x.Value?.ToString())
                .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x) &&
                    (x!.Contains(".png", StringComparison.OrdinalIgnoreCase) ||
                     x.Contains(".jpg", StringComparison.OrdinalIgnoreCase) ||
                     x.Contains(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                     x.Contains(".svg", StringComparison.OrdinalIgnoreCase) ||
                     x.StartsWith("data:image", StringComparison.OrdinalIgnoreCase)));
            if (!string.IsNullOrWhiteSpace(worksheetMap))
                candidates.Insert(0, worksheetMap);

            foreach (var candidate in candidates!)
            {
                var value = candidate!.Trim();
                if (value.StartsWith("data:image", StringComparison.OrdinalIgnoreCase) ||
                    value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    return value;

                if (File.Exists(value))
                    return ResolveImageFileSource(value);

                var rootedCandidate = Path.Combine(_environment.ContentRootPath, value.TrimStart('~', '/', '\\'));
                if (File.Exists(rootedCandidate))
                    return ResolveImageFileSource(rootedCandidate);

                var wwwrootCandidate = Path.Combine(_environment.WebRootPath, value.TrimStart('~', '/', '\\'));
                if (File.Exists(wwwrootCandidate))
                    return ResolveImageFileSource(wwwrootCandidate);

                if (value.StartsWith("/", StringComparison.OrdinalIgnoreCase))
                {
                    var absoluteWebPath = Path.Combine(_environment.WebRootPath, value.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(absoluteWebPath))
                        return ResolveImageFileSource(absoluteWebPath);
                    return value;
                }

                try
                {
                    var token = JToken.Parse(value);
                    if (token.Type == JTokenType.String)
                    {
                        var nested = token.ToString();
                        if (!string.IsNullOrWhiteSpace(nested))
                        {
                            var resolved = ResolveCoverImagePath(nested);
                            if (!string.IsNullOrWhiteSpace(resolved))
                                return resolved;
                        }
                    }

                    if (token is JObject obj)
                    {
                        var imageValue = RowValue(obj, "ImagePath", "Image Path", "Coverpage", "CoverFront", "Cover Front", "Path", "Url")
                            ?? obj.Properties()
                                .Select(x => x.Value?.ToString())
                                .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x) &&
                                    (x.Contains(".png", StringComparison.OrdinalIgnoreCase) ||
                                     x.Contains(".jpg", StringComparison.OrdinalIgnoreCase) ||
                                     x.Contains(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                                     x.StartsWith("data:image", StringComparison.OrdinalIgnoreCase)));
                        if (!string.IsNullOrWhiteSpace(imageValue))
                        {
                            var resolved = ResolveCoverImagePath(imageValue);
                            if (!string.IsNullOrWhiteSpace(resolved))
                                return resolved;
                        }
                    }

                    if (token is JArray arr)
                    {
                        var imageValue = arr.Select(x => x?.ToString())
                            .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x) &&
                                (x!.Contains(".png", StringComparison.OrdinalIgnoreCase) ||
                                 x.Contains(".jpg", StringComparison.OrdinalIgnoreCase) ||
                                 x.Contains(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                                 x.StartsWith("data:image", StringComparison.OrdinalIgnoreCase)));
                        if (!string.IsNullOrWhiteSpace(imageValue))
                        {
                            var resolved = ResolveCoverImagePath(imageValue);
                            if (!string.IsNullOrWhiteSpace(resolved))
                                return resolved;
                        }
                    }
                }
                catch
                {
                    if (value.Contains(".png", StringComparison.OrdinalIgnoreCase) ||
                        value.Contains(".jpg", StringComparison.OrdinalIgnoreCase) ||
                        value.Contains(".jpeg", StringComparison.OrdinalIgnoreCase))
                        return value;
                }
            }

            var defaultMapPath = Path.Combine(_environment.WebRootPath, "img", "default-map.png");
            if (File.Exists(defaultMapPath))
                return ResolveImageFileSource(defaultMapPath);

            return null;
        }

        private string? ResolveCoverImagePath(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            value = value.Trim();

            if (value.StartsWith("data:image", StringComparison.OrdinalIgnoreCase) ||
                value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return value;

            if (File.Exists(value))
                return ResolveImageFileSource(value);

            var relativeValue = value.TrimStart('~', '/', '\\').Replace('/', Path.DirectorySeparatorChar);
            var contentRootPath = Path.Combine(_environment.ContentRootPath, relativeValue);
            if (File.Exists(contentRootPath))
                return ResolveImageFileSource(contentRootPath);

            var wwwrootPath = Path.Combine(_environment.WebRootPath, relativeValue);
            if (File.Exists(wwwrootPath))
                return ResolveImageFileSource(wwwrootPath);

            return value;
        }

        private static string ResolveImageFileSource(string filePath)
        {
            var fullPath = Path.GetFullPath(filePath);
            var extension = Path.GetExtension(fullPath).ToLowerInvariant();
            var contentType = extension switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                ".gif" => "image/gif",
                ".webp" => "image/webp",
                ".svg" => "image/svg+xml",
                _ => "application/octet-stream"
            };

            var bytes = File.ReadAllBytes(fullPath);
            return $"data:{contentType};base64,{Convert.ToBase64String(bytes)}";
        }

        private static bool IsFrontCoverImage(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;

            return value.Contains("coverfront", StringComparison.OrdinalIgnoreCase) ||
                   value.Contains("coverpage", StringComparison.OrdinalIgnoreCase) ||
                   value.Contains("cover-front", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsFrontCoverDetail(CreateFactBookDetails? detail)
        {
            if (detail == null) return false;

            return IsFrontCoverImage(detail.FolderName) ||
                   IsFrontCoverImage(detail.Sub_Content) ||
                   IsFrontCoverImage(detail.UploadFileName) ||
                   IsFrontCoverImage(detail.UploadImageData);
        }

        private string BuildSourceWorkbookHtml(string title, CreateFactBookDetails? detail, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml(title, theme, pageNumberStart);
            var sheets = ExtractWorksheets(detail?.UploadExcelData);

            if (detail == null || sheets.Count == 0)
            {
                sb.AppendLine(RenderErrorPage(title, "No uploaded JSON data was found for this chapter.", state, district));
                return EndHtml(sb);
            }

            foreach (var sheet in sheets)
            {
                if (sheet.Rows.Count == 0)
                    continue;

                var headers = BuildHeaders(sheet.Rows);
                var maxRows = headers.Count > 12 ? 12 : headers.Count > 8 ? 18 : 24;
                var chunks = sheet.Rows.Chunk(maxRows).ToList();

                for (var i = 0; i < chunks.Count; i++)
                {
                    var suffix = chunks.Count > 1 ? $" ({i + 1}/{chunks.Count})" : "";
                    sb.AppendLine("<section class='page'>");
                    sb.AppendLine(RenderHeader(title, state, district));
                    sb.AppendLine("<main>");
                    sb.AppendLine($"<h2>{Html(sheet.Name)}{Html(suffix)}</h2>");
                    sb.AppendLine(RenderTable(headers, chunks[i]));
                    sb.AppendLine("</main>");
                    sb.AppendLine(RenderFooter());
                    sb.AppendLine("</section>");
                }
            }

            return EndHtml(sb);
        }

        private string BuildInfrastructureHtml(CreateFactBookDetails? detail, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml("Infrastructure", theme, pageNumberStart);
            var sheets = ExtractWorksheets(detail?.UploadExcelData);
            var chartConfigs = _context.PdfChartConfigs.AsNoTracking()
                .Where(x => x.BlockCode.StartsWith("V1_INFRA_"))
                .ToList()
                .ToDictionary(x => x.BlockCode, StringComparer.OrdinalIgnoreCase);
            if (detail == null || sheets.Count == 0)
            {
                sb.AppendLine(RenderErrorPage("Infrastructure", "No uploaded JSON data was found for Infrastructure.", state, district));
                return EndHtml(sb);
            }

            var byName = sheets.ToDictionary(x => x.Name, x => x.Rows, StringComparer.OrdinalIgnoreCase);

            AppendInfrastructureShopsPage(
                sb,
                state,
                district,
                GetRows(byName, "01", "OccupiedHousesusedShopsOffices"),
                chartConfigs.GetValueOrDefault("V1_INFRA_01_CHART"));

            AppendInfrastructureLightingPage(
                sb,
                state,
                district,
                GetRows(byName, "02", "HMSourceLighting"),
                chartConfigs.GetValueOrDefault("V1_INFRA_02_CHART"));

            AppendInfrastructureElectricityAvailabilityPage(
                sb, state, district,
                GetRows(byName, "03", "PDP_AvailabilityElectricity"));

            AppendInfrastructureDrinkingWaterPage(sb, state, district, "Households by Main Source of Drinking Water - Total", GetRows(byName, "04", "HMSDWaterTotal"), chartConfigs.GetValueOrDefault("V1_INFRA_04_CHART"));
            AppendInfrastructureDrinkingWaterPage(sb, state, district, "Households by Main Source of Drinking Water - Rural", GetRows(byName, "05", "HMSDWaterRural"), chartConfigs.GetValueOrDefault("V1_INFRA_05_CHART"));
            AppendInfrastructureDrinkingWaterPage(sb, state, district, "Households by Main Source of Drinking Water - Urban", GetRows(byName, "06", "HMSDWaterUrban"), chartConfigs.GetValueOrDefault("V1_INFRA_06_CHART"));

            AppendInfrastructureSimpleResidencePage(
                sb, state, district, "Estimated Percentage Distribution of Population by Source of Drinking Water (Improved Source)",
                GetRows(byName, "07", "PDP_WaterImproved", "PDPSDWater", "Improved"),
                new[]
                {
                    MetricSpec.Percent("Piped water into Dwelling/ Yard/Plot", new[] { "Piped water into Dwelling/ Yard/Plot", "Piped_Dwelling" }),
                    MetricSpec.Percent("Public Tap/ Standpipe", new[] { "Public Tap/ Standpipe", "Public_Tap" }),
                    MetricSpec.Percent("Piped to Neighbour", new[] { "Piped to Neighbour", "Piped_Neighbour" }),
                    MetricSpec.Percent("Tube Well or Borehole", new[] { "Tube Well or Borehole", "Tube_Well" }),
                    MetricSpec.Percent("Other Improved", new[] { "Other Improved", "Other_Improved" })
                },
                chartConfigs.GetValueOrDefault("V1_INFRA_07_CHART"));

            AppendInfrastructureSimpleResidencePage(
                sb, state, district, "Households by Type of Fuel used for Cooking",
                GetRows(byName, "08", "HTFCooking"),
                new[]
                {
                    MetricSpec.Number("Total Number of Households", new[] { "Total Number of Households", "Total_Households" }),
                    MetricSpec.Compound("Fire Wood (%)", new[] { "Fire Wood (%)", "Fire_Wood" }),
                    MetricSpec.Compound("Crop Residue (%)", new[] { "Crop Residue (%)", "Crop_Residue" }),
                    MetricSpec.Compound("Cowdung Cake (%)", new[] { "Cowdung Cake (%)", "Cowdung_Cake" }),
                    MetricSpec.Compound("Coal/Lignite/Charcoal (%)", new[] { "Coal/Lignite/Charcoal (%)", "Coal_Lignite_Charcoal" }),
                    MetricSpec.Compound("Kerosene (%)", new[] { "Kerosene (%)", "Kerosene" }),
                    MetricSpec.Compound("LPG/PNG (%)", new[] { "LPG/PNG (%)", "LPG_PNG" })
                },
                chartConfigs.GetValueOrDefault("V1_INFRA_08_CHART"));

            AppendInfrastructureSimpleResidencePage(
                sb, state, district, "Estimated Percentage Distribution of Population by Cooking Fuel",
                GetRows(byName, "09", "PDP_Cooking"),
                new[]
                {
                    MetricSpec.Percent("Electricity", new[] { "Electricity" }),
                    MetricSpec.Percent("LPG/Natural Gas", new[] { "LPG/Natural Gas", "LPG_Natural_Gas" }),
                    MetricSpec.Percent("Biogas", new[] { "Biogas" }),
                    MetricSpec.Percent("Kerosene", new[] { "Kerosene" }),
                    MetricSpec.Percent("Coal/Lignite", new[] { "Coal/Lignite", "Coal_Lignite" }),
                    MetricSpec.Percent("Charcoal", new[] { "Charcoal" }),
                    MetricSpec.Percent("Wood", new[] { "Wood" })
                },
                chartConfigs.GetValueOrDefault("V1_INFRA_09_CHART"));

            AppendInfrastructureMetricComparisonPage(
                sb, state, district, "Households by Availability and Type of Latrine Facility",
                GetRows(byName, "10", "HATLatrineFacility"),
                new[]
                {
                    MetricSpec.Number("Total Number of Households", new[] { "Total Number of Households", "Total_Households" }),
                    MetricSpec.Number("Number of Households having Latrine Facility within the Premises", new[] { "Number of Households having Latrine Facility within the Premises", "Premises_Latrine" }),
                    MetricSpec.Number("Piped Sewer System", new[] { "Piped Sewer System", "Piped_Sewer_System" }),
                    MetricSpec.Number("Septic Tank", new[] { "Septic Tank" }),
                    MetricSpec.Number("Other System", new[] { "Other System" }),
                    MetricSpec.Number("With Slab/Ventilated Improved Pit", new[] { "With Slab/Ventilated Improved Pit", "Pit_With_Slab" }),
                    MetricSpec.Number("Without Slab/Open Pit", new[] { "Without Slab/Open Pit", "Pit_Open" }),
                    MetricSpec.Number("Night Soil Disposed into Open Drain", new[] { "Night Soil Disposed into Open Drain", "Open_Drain" })
                },
                chartConfig: chartConfigs.GetValueOrDefault("V1_INFRA_10_CHART"));

            AppendInfrastructureSanitationPage(
                sb, state, district, "Estimated Percentage Distribution of Population by Sanitation Facility",
                GetRows(byName, "11", "PDP_SanitationFacility", "SanitationFacility"));

            AppendInfrastructureSimpleResidencePage(
                sb, state, district, "Households by Availability of Bathing Facility",
                GetRows(byName, "12", "HABathingFacility"),
                new[]
                {
                    MetricSpec.Number("Total Number of Households", new[] { "Total Number of Households", "Total_Households" }),
                    MetricSpec.Number("Bathroom", new[] { "Bathroom" }),
                    MetricSpec.Number("Enclosure without Roof", new[] { "Enclosure without Roof", "Enclosure_Without_Roof" }),
                    MetricSpec.Number("Total", new[] { "Total", "Bathing_Total_Yes", "Number of Households having Bathing Facility within the Premises - Total" }),
                    MetricSpec.Number("No", new[] { "No", "Bathing_No", "Number of Households having Bathing Facility within the Premises - No" })
                },
                chartConfig: chartConfigs.GetValueOrDefault("V1_INFRA_12_CHART"));

            AppendInfrastructureDrainageRoadPage(
                sb, state, district,
                "Households by Type of Drainage Connectivity for Waste Water Outlet",
                GetRows(byName, "13", "HDCWWaterOutlet"),
                "Road Length Maintained by Public Works Department (PWD)",
                GetRows(byName, "UK_05"));
            AppendInfrastructureElectricityConsumptionVillagesPage(
                sb, state, district,
                GetRows(byName, "UK_04", "ElectricityConsumption", "ConsumptionElectricityConsumerCategories"),
                GetRows(byName, "UK_03", "ElectrifiedVillages", "NumberElectrifiedVillages"));
            AppendInfrastructureVehiclePage(sb, state, district, "Number of Registered Motor Vehicles by Categories", GetRows(byName, "UK_06"));
            AppendInfrastructureCommunicationPinPage(
                sb, state, district,
                "Number of Post Offices, Telephone Connections and Internet Subscribers", GetRows(byName, "UK_07"),
                "Post Offices & PIN Codes", GetRows(byName, "14_Annexure_IV", "PostOfficesPINCodes"));
            AppendInfrastructureTourismVisitsPage(
                sb, state, district,
                "Major Tourist Places", GetRows(byName, "15", "MajorTouristPlaces"),
                "Number of Domestic and Foreign Tourist Visits", GetRows(byName, "UK_08"));
            AppendInfrastructureRestHousesPage(
                sb, state, district,
                GetRows(byName, "RestHouses", "Rest_Houses", "RestHousesDakBungalows", "Rest_Houses_Dak_Bungalows", "UK_09", "UK_10"));
            AppendInfrastructureLpgPmuyPage(sb, state, district, "LPG Distributors", GetRows(byName, "16", "LPGDistributors"), "LPG Connections Provided under Pradhan Mantri Ujjwala Yojana (PMUY)", GetRows(byName, "17", "LPGConnections(PMUY)"));
            AppendInfrastructureUjalaPage(sb, state, district, "Distribution of LED Bulbs, Tubelights and Fans under Unnat Jyoti by Affordable LEDs for All(UJALA) Scheme", GetRows(byName, "18", "DLTFANS"), GetRows(byName, "18_Graph", "DLTFANS_Graph"));
            AppendInfrastructureSaubhagyaPage(sb, state, district, "Number of Electrified/Unelectrified Households under Pradhan Mantri Sahaj Bijli Har Ghar Yojana (SAUBHAGYA)", GetRows(byName, "19", "SAUBHAGYA"));

            return EndHtml(sb);
        }

        private string BuildIndustriesHtml(CreateFactBookDetails? detail, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml("Industries", theme, pageNumberStart);
            var sheets = ExtractWorksheets(detail?.UploadExcelData);
            if (detail == null || sheets.Count == 0)
            {
                sb.AppendLine(RenderErrorPage("Industries", "No uploaded JSON data was found for Industries.", state, district));
                return EndHtml(sb);
            }

            var byName = sheets.ToDictionary(x => x.Name, x => x.Rows, StringComparer.OrdinalIgnoreCase);

            AppendIndustriesBroadActivitiesPage(sb, state, district, GetRows(byName, "NEPEBroadActivities"));
            AppendIndustriesFdiPage(sb, state, district, GetRows(byName, "FDI_Equity_Inflows"));
            AppendIndustriesManufacturingAndScbPage(
                sb, state, district,
                GetRows(byName, "ManufacturingShareGDP"),
                GetRows(byName, "OCSCBIOccupation"));
            AppendIndustriesMainWorkersAndMsmePage(
                sb, state, district,
                GetRows(byName, "MainWorkers_1"),
                GetRows(byName, "UdyamMSMEnterprises"),
                GetRows(byName, "UdyogMSMEnterprises"));
            AppendIndustriesStateDistrictMetricPage(sb, state, district, "Number of Registered Factories", GetRows(byName, "UK_09"), new[] { ("Registered Factories", "Registered Factories") }, includeIndia: false);
            AppendIndustriesStateDistrictMetricPage(sb, state, district, "Number of Industrial Units and Employees", GetRows(byName, "UK_10"), new[] { ("No. of Units", "No. of Units"), ("No. of Employees", "No. of Employees") }, includeIndia: false);
            AppendIndustriesStateDistrictMetricPage(sb, state, district, "Number of Families Associated with Industries", GetRows(byName, "UK_11"), new[] { ("Number of Families", "Number of Families|Families") }, includeIndia: false);
            AppendIndustriesProjectsPages(sb, state, district, GetRows(byName, "ListOngoingProjects"));

            return EndHtml(sb);
        }

        private string BuildHousingHtml(CreateFactBookDetails? detail, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml("Housing", theme, pageNumberStart);
            var sheets = NormalizeHousingSheets(ExtractWorksheets(detail?.UploadExcelData));
            if (detail == null || sheets.Count == 0)
            {
                sb.AppendLine(RenderErrorPage("Housing", "No uploaded JSON data was found for Housing.", state, district));
                return EndHtml(sb);
            }

            var byName = sheets.ToDictionary(x => x.Name, x => x.Rows, StringComparer.OrdinalIgnoreCase);

            AppendHousingGeoComparisonPage(sb, state, district, "Total Households", GetRows(byName, "Total_Households"), 2011, 4, 5, 6);
            AppendHousingGeoComparisonPage(sb, state, district, "Houseless Households", GetRows(byName, "Houseless_Households"), 2011, 4, 5, 6);
            AppendHousingPopulationComparisonPage(sb, state, district, "Houseless Population", GetRows(byName, "Houseless_Population"), 2011);
            AppendHousingStandardOfLivingIndexPage(sb, state, district, "Standard of Living Index", GetRows(byName, "Format02_SLI"));
            AppendHousingEaseOfLivingIndexPage(sb, state, district, "Ease of Living Index", GetRows(byName, "Ease_Living_Index"));
            AppendHousingConditionComparisonPage(sb, state, district, "Housing Condition", GetRows(byName, "CHURR_Cum_Other"), 2011);
            AppendHousingConditionComparisonPage(sb, state, district, "Households by Condition of Census Houses Occupied by them", GetRows(byName, "HCCH_Occupied_them"), 2011);
            AppendHousingTwoPartResidencePage(sb, state, district, "Households by Predominant Material of Roof of Census Houses Occupied by them", GetRows(byName, "HPMRC_Houses_them"),
                "Material of Roof",
                new[] { "Grass/ Thatch/ Bamboo/ Wood/ Mud etc.", "Plastic/ Polythene", "Hand Made Tiles", "Machine Made Tiles" },
                new[] { "Burnt Brick", "Stone/ Slate", "G.I./ Metal/ Asbestos Sheets", "Concrete", "Any other Material" },
                6, 10, totalHouseholdsColumn: 5);
            AppendHousingTwoPartResidencePage(sb, state, district, "Households by Predominant Material of Wall of Census Houses Occupied by them", GetRows(byName, "HPMWCH_Occupied_them"),
                "Material of Wall",
                new[] { "Grass/ Thatch/ Bamboo/ Wood/ Mud etc.", "Plastic/ Polythene", "Mud/ Unburnt Brick", "Wood" },
                new[] { "Stone Not Packed with Mortar", "Stone Packed with Mortar", "G.I./ Metal/ Asbestos Sheets", "Burnt Brick", "Concrete", "Any other Material" },
                6, 10, totalHouseholdsColumn: 5);
            AppendHousingTwoPartResidencePage(sb, state, district, "Households by Predominant Material of Floor of Census Houses Occupied by them", GetRows(byName, "HPMFCH_Occupied_them"),
                "Material of Floor",
                new[] { "Mud", "Wood/ Bamboo", "Burnt Brick" },
                new[] { "Stone", "Cement", "Mosaic/ Floor Tiles", "Any Other Material" },
                6, 9, totalHouseholdsColumn: 5);
            AppendHousingResidenceMatrixPage(sb, state, district, "Estimated Percentage Distribution of Population by Type of Houses", GetRows(byName, "PDP_TypeHouses"), 2019, 2021, new[] { "Kachha", "Semi-pucca", "Pucca", "Missing" }, 5, groupHeader: "Type of House");
            AppendHousingTwoPartResidencePage(sb, state, district, "House and Their Uses", GetRows(byName, "House_Their_Uses"),
                "Occupied Census Houses Used as",
                new[] { "Residence", "Residence cum- Other Use", "Shops Office" },
                new[] { "School College etc.", "Hotel Lodge Guest House etc.", "Hospital Dispensary etc.", "Factory/ Workshop/ Workshed etc.", "Place of Worship", "Other Non-residential Use", "Number of Occupied Locked Census Houses" },
                8, 11, "Total Number of Census Houses", 5, 6, 7);
            AppendHousingResidenceMatrixPage(sb, state, district, "Households by Type of Structure of Census Houses Occupied", GetRows(byName, "HTSC_Houses_Occupied"), 2011, null, new[] { "Permanent", "SemiPermanent", "Temporary", "Un classifiable" }, 6, groupHeader: "Type of Census Houses");
            AppendHousingResidenceMatrixPage(sb, state, district, "Households Classified by Availability of Electricity", GetRows(byName, "HCA_Electricity"), 2011, null, new[] { "Latrine Available", "Latrine Not Available", "Latrine Available", "Latrine Not Available" }, 6, "Available", "Not Available", "Electricity");
            AppendHousingOwnershipRoomsPage(sb, state, district, "Households by Ownership Status of Census Houses and Number of Dwelling Rooms", GetRows(byName, "HOSCHN_Dwelling_Rooms"));
            AppendHousingSlumPopulationPage(sb, state, district, "Slum Population", GetRows(byName, "Slum_Population"));

            return EndHtml(sb);
        }

        private static List<WorkbookSheetData> NormalizeHousingSheets(List<WorkbookSheetData> sheets)
        {
            return sheets
                .Where(x => x.Rows.Count > 0)
                .Select(x => new WorkbookSheetData(x.Name, NormalizeHousingRows(x.Rows)))
                .Where(x => x.Rows.Count > 0)
                .ToList();
        }

        private static List<JObject> NormalizeHousingRows(List<JObject> rows)
        {
            return rows
                .Where(row => row.Properties().Any(prop => !string.IsNullOrWhiteSpace(prop.Value?.ToString())))
                .Select(NormalizeHousingRow)
                .ToList();
        }

        private static JObject NormalizeHousingRow(JObject row)
        {
            if (row.Property("C1", StringComparison.OrdinalIgnoreCase) != null)
                return row;

            var normalized = new JObject();
            var index = 1;
            foreach (var prop in row.Properties())
            {
                normalized[$"C{index}"] = prop.Value?.DeepClone() ?? "";
                index++;
            }

            return normalized;
        }

        private string BuildCrimeAndLawHtml(CreateFactBookDetails? detail, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml("Crime & Law", theme, pageNumberStart);
            var sheets = ExtractWorksheets(detail?.UploadExcelData);
            if (sheets.Count == 0)
            {
                var fallbackPath = ResolveWorkbookJsonPath("crimeandlaw-workbook-json.txt");
                if (!string.IsNullOrWhiteSpace(fallbackPath) && File.Exists(fallbackPath))
                    sheets = ExtractWorksheets(File.ReadAllText(fallbackPath));
            }

            if (detail == null && sheets.Count == 0)
            {
                sb.AppendLine(RenderErrorPage("Crime & Law", "No uploaded JSON data was found for Crime & Law.", state, district));
                return EndHtml(sb);
            }

            if (sheets.Count == 0)
            {
                sb.AppendLine(RenderErrorPage("Crime & Law", "Crime & Law workbook data could not be read.", state, district));
                return EndHtml(sb);
            }

            var byName = sheets.ToDictionary(x => x.Name, x => x.Rows, StringComparer.OrdinalIgnoreCase);

            AppendCrimeWorkbookPages(sb, state, district, "Incidence of IPC Crimes", GetRows(byName, "Incidence_IPC_Crime"), 3, 34);
            AppendCrimeChartPage(sb, state, district, "Incidence of IPC Crime", GetRows(byName, "C_IPC_Crime_Graph"));
            AppendCrimeWorkbookPages(sb, state, district, "Incidence of SLL Crime", GetRows(byName, "Incidence_SLL_Crime"), 3, 24);
            AppendCrimeWorkbookPages(sb, state, district, "Incidence of Cyber Crimes under IT Act 2000/IPC/SLL Crimes", GetRows(byName, "ICCUAISLL_CRIMES"), 2, 18);
            AppendCrimeTwoSmallTablesPage(sb, state, district,
                "Number of Police Stations", GetRows(byName, "UK_16"),
                "Number of Road Accidents and Persons Injured/Killed", GetRows(byName, "UK_17"));
            AppendCrimeWorkbookPages(sb, state, district, "Crimes Against Women", GetRows(byName, "Crimes_against_Women"), 3, 24);
            AppendCrimeChartPage(sb, state, district, "Top 10 Highest Crimes Against Women", GetRows(byName, "C_against_Women_Graph"));
            AppendCrimeWorkbookPages(sb, state, district, "Crimes Against Children", GetRows(byName, "Crimes_against_Children"), 4, 24);
            AppendCrimeWorkbookPages(sb, state, district, "Missing Persons", GetRows(byName, "Missing_Persons"), 2, 18, "Missing Persons", GetRows(byName, "C_Missing_Persons_Graph"));
            AppendCrimeWorkbookPages(sb, state, district, "Selected List of Police Officers", GetRows(byName, "Selected_list_Police_Officers"), 2, 20);
            AppendCrimeWorkbookPages(sb, state, district, "Selected List of Judicial Officer/Officials", GetRows(byName, "SLJ_Officer_Officials"), 2, 20);

            return EndHtmlOrChapterError(sb, "Crime & Law", "Crime & Law data was read, but no rows matched the selected district or configured sections.", state, district);
        }

        private string BuildSocialWelfareSchemeHtml(CreateFactBookDetails? detail, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml("Social and Welfare Scheme", theme, pageNumberStart);
            var sections = ExtractFlatWorksheetSections(detail?.UploadExcelData);

            if (detail == null && sections.Count == 0)
            {
                sb.AppendLine(RenderErrorPage("Social and Welfare Scheme", "No uploaded JSON data was found for Social and Welfare Scheme.", state, district));
                return EndHtml(sb);
            }

            if (sections.Count == 0)
            {
                sb.AppendLine(RenderErrorPage("Social and Welfare Scheme", "Social and Welfare Scheme JSON data could not be read.", state, district));
                return EndHtml(sb);
            }

            foreach (var section in sections)
                AppendSocialWelfarePages(sb, state, district, section.Key, section.Value);

            return EndHtmlOrChapterError(sb, "Social and Welfare Scheme", "Social and Welfare Scheme data was read, but no rows matched the selected district or configured sections.", state, district);
        }

        private void AppendSocialWelfarePages(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            var cleanedRows = rows
                .Where(HasWorksheetValues)
                .ToList();
            if (cleanedRows.Count == 0) return;

            var dataStartIndex = GetSocialWelfareDataStartIndex(cleanedRows, state, district);
            if (dataStartIndex < 0)
                dataStartIndex = Math.Min(1, cleanedRows.Count);

            var headerRows = cleanedRows.Take(dataStartIndex).ToList();
            var dataRows = FilterSocialWelfareRowsForBook(cleanedRows.Skip(dataStartIndex).ToList(), state, district);
            if (dataRows.Count == 0) return;
            if (headerRows.Count == 0)
                headerRows.Add(BuildSocialWelfareFallbackHeader(cleanedRows));

            var columnCount = GetWorksheetColumnKeys(headerRows.Concat(dataRows)).Count;
            var maxRows = columnCount >= 12 ? 10 : columnCount >= 9 ? 14 : 22;
            var chartHtml = BuildSocialWelfareChart(title, headerRows, dataRows, state, district);
            if (!string.IsNullOrWhiteSpace(chartHtml) && dataRows.Count <= 4)
                maxRows = Math.Max(maxRows, dataRows.Count);

            var chunks = dataRows.Chunk(maxRows).ToList();
            for (var i = 0; i < chunks.Count; i++)
            {
                var suffix = chunks.Count > 1 ? $" ({i + 1}/{chunks.Count})" : "";
                sb.AppendLine("<section class='page social-welfare-page'>");
                sb.AppendLine(RenderHeader("Social and Welfare Scheme", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Social and Welfare Scheme</div>");
                sb.AppendLine($"<h2>{Html(title)}{Html(suffix)}</h2>");
                var unit = TryGetSocialWelfareUnitLabel(dataRows);
                if (!string.IsNullOrWhiteSpace(unit))
                    sb.AppendLine($"<div class='unit-label'>{Html(unit)}</div>");
                sb.AppendLine(RenderWorksheetTable(headerRows, chunks[i]));
                if (i == 0 && !string.IsNullOrWhiteSpace(chartHtml))
                    sb.AppendLine(chartHtml);
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private string BuildElectoralHtml(CreateFactBookDetails? detail, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml("Electoral", theme, pageNumberStart);
            var sheets = ExtractWorksheets(detail?.UploadExcelData);

            if (detail == null && sheets.Count == 0)
            {
                sb.AppendLine(RenderErrorPage("Electoral", "No uploaded JSON data was found for Electoral.", state, district));
                return EndHtml(sb);
            }

            if (sheets.Count == 0)
            {
                sb.AppendLine(RenderErrorPage("Electoral", "Electoral workbook data could not be read.", state, district));
                return EndHtml(sb);
            }

            var byName = sheets.ToDictionary(x => x.Name, x => x.Rows, StringComparer.OrdinalIgnoreCase);

            AppendElectoralElectionPages(sb, state, district, "Votes Secured by Major Parties in Parliamentary Election", GetRows(byName, "VDMP_Parliamentary_Election"));
            AppendElectoralSimplePages(sb, state, district, "Sitting Member of Parliament", GetRows(byName, "SM_Parliament_District"), new[] { "PC", "Party", "Name", "Address", "Email" }, 12);
            AppendElectoralElectionPages(sb, state, district, "Votes Secured by Major Parties in Assembly Election", GetRows(byName, "VDMP_Assembly_Election"));
            AppendElectoralSimplePages(sb, state, district, "Sitting Members of Legislative Assembly", GetRows(byName, "Sitting_MLA_District"), new[] { "AC No.", "AC Name", "Party", "Name", "Address", "Email" }, 14);
            AppendElectoralElectorsPages(sb, state, district, "Number of Electors", GetRows(byName, "Number_of_Electors"));

            return EndHtmlOrChapterError(sb, "Electoral", "Electoral data was read, but no rows matched the selected district or configured sections.", state, district);
        }

        private void AppendElectoralElectionPages(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            var dataRows = FilterElectoralRowsForBook(rows, state, district)
                .OrderBy(x => TryParseInt(RowValue(x, "AC No.")) ?? int.MaxValue)
                .ThenByDescending(x => TryParseWorksheetDecimal(RowValue(x, "Votes") ?? "") ?? 0m)
                .ToList();
            if (dataRows.Count == 0) return;

            AppendElectoralSimplePages(sb, state, district, title, dataRows, new[] { "AC No.", "AC Name", "PC No.", "PC Name", "Party", "Votes", "Year" }, 24, BuildElectoralVotesChart(title, dataRows));
        }

        private void AppendElectoralElectorsPages(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            var dataRows = FilterElectoralRowsForBook(rows, state, district)
                .OrderBy(x => TryParseInt(RowValue(x, "AC No.")) ?? int.MaxValue)
                .ToList();
            if (dataRows.Count == 0) return;

            AppendElectoralSimplePages(sb, state, district, title, dataRows, new[] { "AC No.", "AC Name", "PC No.", "PC Name", "Male", "Female", "Others", "Total", "Year" }, 14, BuildElectoralElectorsChart(title, dataRows));
        }

        private void AppendElectoralSimplePages(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, string[] headers, int maxRows, string? chartHtml = null)
        {
            var dataRows = FilterElectoralRowsForBook(rows, state, district);
            if (dataRows.Count == 0) return;

            var chunks = dataRows.Chunk(maxRows).ToList();
            for (var i = 0; i < chunks.Count; i++)
            {
                var suffix = chunks.Count > 1 ? $" ({i + 1}/{chunks.Count})" : "";
                sb.AppendLine("<section class='page electoral-page'>");
                sb.AppendLine(RenderHeader("Electoral", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Electoral</div>");
                sb.AppendLine($"<h2>{Html(title)}{Html(suffix)}</h2>");
                sb.AppendLine(RenderElectoralTable(headers, chunks[i]));
                if (i == 0 && !string.IsNullOrWhiteSpace(chartHtml))
                    sb.AppendLine(chartHtml);
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private string BuildAnnexureIHtml(CreateFactBookDetails? detail, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml("Annexure-I", theme, pageNumberStart);
            var sheets = ExtractWorksheets(detail?.UploadExcelData);

            if (sheets.Count > 0)
            {
                foreach (var sheet in sheets.Where(x => x.Rows.Count > 0))
                    AppendAnnexureIWorkbookPages(sb, state, district, sheet.Name, sheet.Rows);

                return EndHtmlOrAnnexureError(sb, detail, state, district);
            }

            var sections = ExtractFlatWorksheetSections(detail?.UploadExcelData);
            if (sections.Count > 0)
            {
                foreach (var section in sections)
                    AppendAnnexureIFlatPages(sb, state, district, section.Key, section.Value);

                return EndHtmlOrAnnexureError(sb, detail, state, district);
            }

            sb.AppendLine(RenderErrorPage("Annexure-I", detail == null
                ? "No uploaded JSON data was found for Annexure-I."
                : "Annexure-I JSON data is empty or could not be read.", state, district));
            return EndHtml(sb);
        }

        private string EndHtmlOrAnnexureError(StringBuilder sb, CreateFactBookDetails? detail, States? state, District? district)
        {
            if (!sb.ToString().Contains("<section class='page annexure-i-page'", StringComparison.OrdinalIgnoreCase))
                sb.AppendLine(RenderErrorPage("Annexure-I", detail == null
                    ? "No uploaded JSON data was found for Annexure-I."
                    : "Annexure-I data was read, but no rows matched the selected district.", state, district));

            return EndHtml(sb);
        }

        private string EndHtmlOrChapterError(StringBuilder sb, string chapterTitle, string message, States? state, District? district)
        {
            if (!sb.ToString().Contains("<section class='page", StringComparison.OrdinalIgnoreCase))
                sb.AppendLine(RenderErrorPage(chapterTitle, message, state, district));

            return EndHtml(sb);
        }

        private void AppendAnnexureIWorkbookPages(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            var dataRows = FilterAnnexureIRowsForBook(rows.Where(HasJsonValues).ToList(), state, district);
            if (dataRows.Count == 0) return;

            var headers = BuildAnnexureIHeaders(dataRows);
            if (headers.Count == 0) return;

            var chunks = dataRows.Chunk(headers.Count > 8 ? 22 : 30).ToList();
            for (var i = 0; i < chunks.Count; i++)
                AppendAnnexureIPage(sb, state, district, title, chunks[i], chunks.Count, i, () => RenderAnnexureINamedTable(headers, chunks[i]));
        }

        private void AppendAnnexureIFlatPages(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            var cleanedRows = rows.Where(HasWorksheetValues).ToList();
            if (cleanedRows.Count == 0) return;

            var dataStartIndex = GetAnnexureIDataStartIndex(cleanedRows, state, district);
            if (dataStartIndex < 0)
                dataStartIndex = Math.Min(1, cleanedRows.Count);

            var headerRows = cleanedRows.Take(dataStartIndex).ToList();
            var dataRows = FilterAnnexureIWorksheetRowsForBook(cleanedRows.Skip(dataStartIndex).ToList(), state, district);
            if (dataRows.Count == 0) return;
            if (headerRows.Count == 0)
                headerRows.Add(BuildSocialWelfareFallbackHeader(cleanedRows));

            var chunks = dataRows.Chunk(GetWorksheetColumnKeys(headerRows.Concat(dataRows)).Count > 8 ? 22 : 30).ToList();
            for (var i = 0; i < chunks.Count; i++)
                AppendAnnexureIPage(sb, state, district, title, chunks[i], chunks.Count, i, () => RenderWorksheetTable(headerRows, chunks[i]));
        }

        private void AppendAnnexureIPage(StringBuilder sb, States? state, District? district, string title, JObject[] rows, int pageCount, int pageIndex, Func<string> renderTable)
        {
            var suffix = pageCount > 1 ? $" ({pageIndex + 1}/{pageCount})" : "";
            sb.AppendLine("<section class='page annexure-i-page'>");
            sb.AppendLine(RenderHeader("Annexure-I", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Annexure-I</div>");
            sb.AppendLine($"<h2>{Html(HeaderText(title))}{Html(suffix)}</h2>");
            sb.AppendLine(renderTable());
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendHousingWorkbookPages(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, int headerRowCount, int maxDataRowsPerPage)
        {
            if (rows.Count == 0) return;

            var cleanedRows = rows
                .Where(r => r.Properties().Any(p => !string.IsNullOrWhiteSpace(p.Value?.ToString())))
                .ToList();
            if (cleanedRows.Count == 0) return;

            var headerRows = cleanedRows.Take(headerRowCount).ToList();
            var dataRows = FilterHousingRowsForBook(cleanedRows.Skip(headerRowCount).ToList(), title, state, district);
            if (dataRows.Count == 0) return;

            var chunks = dataRows.Chunk(maxDataRowsPerPage).ToList();
            for (var i = 0; i < chunks.Count; i++)
            {
                var suffix = chunks.Count > 1 ? $" ({i + 1}/{chunks.Count})" : "";
                sb.AppendLine("<section class='page housing-page'>");
                sb.AppendLine(RenderHeader("Housing", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Housing</div>");
                sb.AppendLine($"<h2>{Html(title)}{Html(suffix)}</h2>");
                sb.AppendLine(RenderWorksheetTable(headerRows, chunks[i]));
                if (i == 0)
                {
                    var chartHtml = BuildHousingChart(title, cleanedRows, state, district);
                    if (!string.IsNullOrWhiteSpace(chartHtml))
                        sb.AppendLine(chartHtml);
                }
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private void AppendCrimeWorkbookPages(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, int headerRowCount, int maxDataRowsPerPage, string? inlineChartTitle = null, List<JObject>? inlineChartRows = null)
        {
            if (rows.Count == 0) return;

            var cleanedRows = rows
                .Where(r => r.Properties().Any(p => !string.IsNullOrWhiteSpace(p.Value?.ToString())))
                .ToList();
            if (cleanedRows.Count == 0) return;

            if (IsNamedCrimeSheet(cleanedRows))
            {
                AppendCrimeNamedWorkbookPages(sb, state, district, title, cleanedRows, maxDataRowsPerPage, inlineChartTitle, inlineChartRows);
                return;
            }

            var headerRows = cleanedRows.Take(headerRowCount).ToList();
            var dataRows = FilterCrimeRowsForBook(cleanedRows.Skip(headerRowCount).ToList(), title, state, district);
            if (dataRows.Count == 0) return;

            var chunks = dataRows.Chunk(maxDataRowsPerPage).ToList();
            for (var i = 0; i < chunks.Count; i++)
            {
                var suffix = chunks.Count > 1 ? $" ({i + 1}/{chunks.Count})" : "";
                sb.AppendLine("<section class='page crime-page'>");
                sb.AppendLine(RenderHeader("Crime & Law", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Crime & Law</div>");
                sb.AppendLine($"<h2>{Html(title)}{Html(suffix)}</h2>");
                var unit = TryGetCrimeUnitLabel(cleanedRows);
                if (!string.IsNullOrWhiteSpace(unit))
                    sb.AppendLine($"<div class='unit-label'>{Html(unit)}</div>");
                sb.AppendLine(RenderWorksheetTable(headerRows, chunks[i]));
                if (i == 0 && inlineChartRows is { Count: > 0 })
                {
                    var chart = BuildCrimeChart(inlineChartTitle ?? title, inlineChartRows, state, district);
                    if (!string.IsNullOrWhiteSpace(chart))
                        sb.AppendLine(chart);
                }
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private void AppendCrimeNamedWorkbookPages(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, int maxDataRowsPerPage, string? inlineChartTitle = null, List<JObject>? inlineChartRows = null)
        {
            if (IsCrimeListSheet(title))
            {
                AppendCrimeNamedListPages(sb, state, district, title, rows, maxDataRowsPerPage);
                return;
            }

            var metricRows = BuildCrimeMetricRows(rows, state, district);
            if (metricRows.Count == 0) return;
            var districtHeader = GetCrimeNamedGeoLabel(rows, state?.Name, district?.Name, district?.Name ?? "District");
            var stateHeader = GetCrimeNamedGeoLabel(rows, state?.Name, null, state?.Name ?? "State");
            var includeIndia = rows.Any(x => Matches(RowValue(x, "States", "State"), "India"));
            var inlineChart = inlineChartRows is { Count: > 0 } && metricRows.Count <= 12
                ? BuildCrimeChart(inlineChartTitle ?? title, inlineChartRows, state, district)
                : null;

            var chunks = metricRows.Chunk(maxDataRowsPerPage).ToList();
            for (var i = 0; i < chunks.Count; i++)
            {
                var suffix = chunks.Count > 1 ? $" ({i + 1}/{chunks.Count})" : "";
                sb.AppendLine("<section class='page crime-page'>");
                sb.AppendLine(RenderHeader("Crime & Law", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Crime & Law</div>");
                sb.AppendLine($"<h2>{Html(title)}{Html(suffix)}</h2>");
                var unit = TryGetCrimeNamedUnitLabel(rows);
                if (!string.IsNullOrWhiteSpace(unit))
                    sb.AppendLine($"<div class='unit-label'>{Html(unit)}</div>");
                sb.AppendLine(RenderCrimeMetricTable(chunks[i], districtHeader, stateHeader, includeIndia));
                if (i == 0 && !string.IsNullOrWhiteSpace(inlineChart))
                    sb.AppendLine(inlineChart);
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private void AppendCrimeNamedListPages(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, int maxDataRowsPerPage)
        {
            var dataRows = rows
                .Where(row => Matches(RowValue(row, "States", "State"), state?.Name) &&
                              Matches(RowValue(row, "Districts", "District"), district?.Name))
                .ToList();
            if (dataRows.Count == 0)
                dataRows = rows;

            var headers = BuildCrimeNamedHeaders(dataRows)
                .Where(x => !IsCrimeGeoColumn(x) && !Matches(x, "Footnote"))
                .ToList();
            if (headers.Count == 0) return;

            var chunks = dataRows.Chunk(maxDataRowsPerPage).ToList();
            for (var i = 0; i < chunks.Count; i++)
            {
                var suffix = chunks.Count > 1 ? $" ({i + 1}/{chunks.Count})" : "";
                sb.AppendLine("<section class='page crime-page'>");
                sb.AppendLine(RenderHeader("Crime & Law", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Crime & Law</div>");
                sb.AppendLine($"<h2>{Html(title)}{Html(suffix)}</h2>");
                sb.AppendLine(RenderCrimeNamedTable(headers, chunks[i]));
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private void AppendCrimeTwoSmallTablesPage(StringBuilder sb, States? state, District? district, string firstTitle, List<JObject> firstRows, string secondTitle, List<JObject> secondRows)
        {
            var firstTable = BuildCrimeSmallMetricTable(firstRows, state, district, out var firstUnit);
            var secondTable = BuildCrimeSmallMetricTable(secondRows, state, district, out var secondUnit);

            if (string.IsNullOrWhiteSpace(firstTable) && string.IsNullOrWhiteSpace(secondTable))
                return;

            if (!string.IsNullOrWhiteSpace(firstTable) && !string.IsNullOrWhiteSpace(secondTable))
            {
                sb.AppendLine("<section class='page crime-page'>");
                sb.AppendLine(RenderHeader("Crime & Law", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Crime & Law</div>");
                AppendCrimeSmallTableBlock(sb, firstTitle, firstUnit, firstTable);
                AppendCrimeSmallTableBlock(sb, secondTitle, secondUnit, secondTable);
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
                return;
            }

            if (!string.IsNullOrWhiteSpace(firstTable))
                AppendCrimeSmallTablePage(sb, state, district, firstTitle, firstUnit, firstTable);
            if (!string.IsNullOrWhiteSpace(secondTable))
                AppendCrimeSmallTablePage(sb, state, district, secondTitle, secondUnit, secondTable);
        }

        private void AppendCrimeSmallTablePage(StringBuilder sb, States? state, District? district, string title, string? unit, string table)
        {
            sb.AppendLine("<section class='page crime-page'>");
            sb.AppendLine(RenderHeader("Crime & Law", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Crime & Law</div>");
            AppendCrimeSmallTableBlock(sb, title, unit, table);
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static void AppendCrimeSmallTableBlock(StringBuilder sb, string title, string? unit, string table)
        {
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            if (!string.IsNullOrWhiteSpace(unit))
                sb.AppendLine($"<div class='unit-label'>{Html(unit)}</div>");
            sb.AppendLine(table);
        }

        private static string BuildCrimeSmallMetricTable(List<JObject> rows, States? state, District? district, out string? unit)
        {
            unit = null;
            var cleanedRows = rows
                .Where(r => r.Properties().Any(p => !string.IsNullOrWhiteSpace(p.Value?.ToString())))
                .ToList();
            if (cleanedRows.Count == 0) return "";

            if (!IsNamedCrimeSheet(cleanedRows))
                return "";

            var metricRows = BuildCrimeMetricRows(cleanedRows, state, district);
            if (metricRows.Count == 0) return "";

            unit = TryGetCrimeNamedUnitLabel(cleanedRows);
            var districtHeader = GetCrimeNamedGeoLabel(cleanedRows, state?.Name, district?.Name, district?.Name ?? "District");
            var stateHeader = GetCrimeNamedGeoLabel(cleanedRows, state?.Name, null, state?.Name ?? "State");
            var includeIndia = cleanedRows.Any(x => Matches(RowValue(x, "States", "State"), "India"));
            return RenderCrimeMetricTable(metricRows, districtHeader, stateHeader, includeIndia);
        }

        private void AppendCrimeChartPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            var chart = BuildCrimeChart(title, rows, state, district);
            if (string.IsNullOrWhiteSpace(chart)) return;

            sb.AppendLine("<section class='page crime-page'>");
            sb.AppendLine(RenderHeader("Crime & Law", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Crime & Law</div>");
            sb.AppendLine(chart);
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendHousingGeoComparisonPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, int year, int totalColumn, int ruralColumn, int urbanColumn)
        {
            if (rows.Count == 0) return;

            var districtRow = FindHousingWorkbookRow(rows, state?.Name, district?.Name, null);
            var stateRow = FindHousingWorkbookRow(rows, state?.Name, null, null);
            var indiaRow = FindHousingWorkbookRow(rows, "India", null, null);
            if (districtRow == null && stateRow == null && indiaRow == null) return;

            sb.AppendLine("<section class='page housing-page'>");
            sb.AppendLine(RenderHeader("Housing", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Housing</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine($"<div class='unit-label'>({year})</div>");
            sb.AppendLine("<table class='pdf-table'><thead><tr><th>District</th><th>Total</th><th>Rural</th><th>Urban</th></tr></thead><tbody>");
            AppendHousingGeoComparisonLine(sb, district?.Name ?? "District", districtRow, totalColumn, ruralColumn, urbanColumn);
            AppendHousingGeoComparisonLine(sb, state?.Name ?? "State", stateRow, totalColumn, ruralColumn, urbanColumn);
            AppendHousingGeoComparisonLine(sb, "India", indiaRow, totalColumn, ruralColumn, urbanColumn);
            sb.AppendLine("<tr><td>Rank of District in State</td><td>-</td><td>-</td><td>-</td></tr>");
            sb.AppendLine("<tr><td>Rank of District in India</td><td>-</td><td>-</td><td>-</td></tr>");
            sb.AppendLine("</tbody></table>");

            var chartData = new List<ChartData>
            {
                new("Total", "#e6b8b7", new[]
                {
                    GetHousingCellDecimal(districtRow, totalColumn),
                    GetHousingCellDecimal(stateRow, totalColumn),
                    GetHousingCellDecimal(indiaRow, totalColumn)
                }),
                new("Rural", "#c6e0b4", new[]
                {
                    GetHousingCellDecimal(districtRow, ruralColumn),
                    GetHousingCellDecimal(stateRow, ruralColumn),
                    GetHousingCellDecimal(indiaRow, ruralColumn)
                }),
                new("Urban", "#ffe699", new[]
                {
                    GetHousingCellDecimal(districtRow, urbanColumn),
                    GetHousingCellDecimal(stateRow, urbanColumn),
                    GetHousingCellDecimal(indiaRow, urbanColumn)
                })
            };
            sb.AppendLine(RenderSvgGroupedBarChart(title, new[] { district?.Name ?? "District", state?.Name ?? "State", "India" }, chartData, 240));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendHousingPopulationComparisonPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, int year)
        {
            if (rows.Count == 0) return;
            var districtRow = FindHousingWorkbookRow(rows, state?.Name, district?.Name, null);
            var stateRow = FindHousingWorkbookRow(rows, state?.Name, null, null);
            var indiaRow = FindHousingWorkbookRow(rows, "India", null, null);
            if (districtRow == null && stateRow == null && indiaRow == null) return;

            sb.AppendLine("<section class='page housing-page'>");
            sb.AppendLine(RenderHeader("Housing", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Housing</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine($"<div class='unit-label'>({year})</div>");
            sb.AppendLine("<table class='pdf-table'><thead>");
            sb.AppendLine("<tr><th rowspan='2'>District</th><th colspan='3'>Total</th><th colspan='3'>Rural</th><th colspan='3'>Urban</th></tr>");
            sb.AppendLine("<tr><th>Persons</th><th>Male</th><th>Female</th><th>Persons</th><th>Male</th><th>Female</th><th>Persons</th><th>Male</th><th>Female</th></tr>");
            sb.AppendLine("</thead><tbody>");
            AppendHousingPopulationLine(sb, district?.Name ?? "District", districtRow);
            AppendHousingPopulationLine(sb, state?.Name ?? "State", stateRow);
            AppendHousingPopulationLine(sb, "India", indiaRow);
            sb.AppendLine("<tr><td>Rank of District in State</td><td>-</td><td>-</td><td>-</td><td>-</td><td>-</td><td>-</td><td>-</td><td>-</td><td>-</td></tr>");
            sb.AppendLine("<tr><td>Rank of District in India</td><td>-</td><td>-</td><td>-</td><td>-</td><td>-</td><td>-</td><td>-</td><td>-</td><td>-</td></tr>");
            sb.AppendLine("</tbody></table>");
            sb.AppendLine(RenderSvgGroupedBarChart(
                "Percentage of Houseless Population",
                new[] { "Person", "Male", "Female" },
                new List<ChartData>
                {
                    new("Total", "#e6b8b7", new[]
                    {
                        CalculateHousingPercent(districtRow, 4, 0),
                        CalculateHousingPercent(districtRow, 5, 0),
                        CalculateHousingPercent(districtRow, 6, 0)
                    }),
                    new("Rural", "#c6e0b4", new[]
                    {
                        CalculateHousingPercent(districtRow, 7, 0),
                        CalculateHousingPercent(districtRow, 8, 0),
                        CalculateHousingPercent(districtRow, 9, 0)
                    }),
                    new("Urban", "#9dc3e6", new[]
                    {
                        CalculateHousingPercent(districtRow, 10, 0),
                        CalculateHousingPercent(districtRow, 11, 0),
                        CalculateHousingPercent(districtRow, 12, 0)
                    })
                },
                250));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendHousingStandardOfLivingIndexPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            if (rows.Count == 0) return;

            var dataRows = rows
                .Where(r => NormalizeWorksheetCell(r["C2"]).Equals(state?.Name, StringComparison.OrdinalIgnoreCase)
                         && !string.IsNullOrWhiteSpace(NormalizeWorksheetCell(r["C4"])))
                .ToList();
            if (dataRows.Count == 0) return;

            var year = dataRows.Select(r => NormalizeWorksheetCell(r["C5"])).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "2007-2008";

            sb.AppendLine("<section class='page housing-page'>");
            sb.AppendLine(RenderHeader("Housing", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Housing</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine($"<div class='unit-label'>({Html(year)})</div>");
            sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>District</th><th>Low (%) Total</th><th>Low (%) Rural</th><th>High (%) Total</th><th>High (%) Rural</th></tr></thead><tbody>");
            foreach (var row in dataRows)
            {
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{Html(NormalizeWorksheetCell(row["C4"]))}</td>");
                sb.AppendLine($"<td>{Html(NormalizeWorksheetCell(row["C6"]))}</td>");
                sb.AppendLine($"<td>{Html(NormalizeWorksheetCell(row["C7"]))}</td>");
                sb.AppendLine($"<td>{Html(NormalizeWorksheetCell(row["C8"]))}</td>");
                sb.AppendLine($"<td>{Html(NormalizeWorksheetCell(row["C9"]))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendHousingEaseOfLivingIndexPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            if (rows.Count == 0) return;

            var dataRows = rows
                .Where(r => !string.IsNullOrWhiteSpace(NormalizeWorksheetCell(r["C5"])))
                .ToList();
            if (dataRows.Count == 0) return;

            var year = dataRows.Select(r => NormalizeWorksheetCell(r["C3"])).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "2020";
            var unit = dataRows.Select(r => NormalizeWorksheetCell(r["C4"])).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "In %age";

            sb.AppendLine("<section class='page housing-page'>");
            sb.AppendLine(RenderHeader("Housing", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Housing</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine($"<div class='unit-label'>{Html(unit)} ({Html(year)})</div>");
            sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>Cities</th><th>Score</th><th>Rank in India</th></tr></thead><tbody>");
            foreach (var row in dataRows)
            {
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{Html(NormalizeWorksheetCell(row["C5"]))}</td>");
                sb.AppendLine($"<td>{Html(NormalizeWorksheetCell(row["C6"]))}</td>");
                sb.AppendLine($"<td>{Html(NormalizeWorksheetCell(row["C7"]))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("<div class='note-box compact-note'>Note : Rank in Selected 110 Cities of India.</div>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static void AppendHousingPopulationLine(StringBuilder sb, string label, JObject? row)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            for (var i = 4; i <= 12; i++)
                sb.AppendLine($"<td>{FormatHousingNumber(GetHousingCellDecimal(row, i))}</td>");
            sb.AppendLine("</tr>");
        }

        private void AppendHousingConditionComparisonPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, int year)
        {
            if (rows.Count == 0) return;
            var dataRows = rows.Where(r =>
                    !string.IsNullOrWhiteSpace(NormalizeWorksheetCell(r["C1"])) &&
                    !string.IsNullOrWhiteSpace(NormalizeWorksheetCell(r["C5"])) &&
                    GetHousingCellDecimal(r, 5) > 0)
                .ToList();
            if (dataRows.Count == 0) return;

            sb.AppendLine("<section class='page housing-page'>");
            sb.AppendLine(RenderHeader("Housing", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Housing</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine($"<div class='unit-label'>({year})</div>");
            sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>Residence</th><th>Residence and Residence-Cum-Other</th><th>Condition</th><th>District</th><th>" + Html(state?.Name ?? "State") + "</th><th>India</th><th>Rank of District in State</th><th>Rank of District in India</th></tr></thead><tbody>");

            var groupSpecs = new[]
            {
                ("Total", 5),
                ("Residence", 9),
                ("Residence-cum-other use", 13)
            };
            var conditions = new[] { "Total", "Good", "Livable", "Dilapidated" };

            foreach (var residence in new[] { "Total", "Rural", "Urban" })
            {
                var districtRow = dataRows.FirstOrDefault(r =>
                    NormalizeWorksheetCell(r["C1"]).Equals(state?.Name, StringComparison.OrdinalIgnoreCase) &&
                    NormalizeWorksheetCell(r["C2"]).Equals(district?.Name, StringComparison.OrdinalIgnoreCase) &&
                    NormalizeWorksheetCell(r["C5"]).Equals(residence, StringComparison.OrdinalIgnoreCase));
                var stateRow = dataRows.FirstOrDefault(r =>
                    NormalizeWorksheetCell(r["C1"]).Equals(state?.Name, StringComparison.OrdinalIgnoreCase) &&
                    string.IsNullOrWhiteSpace(NormalizeWorksheetCell(r["C2"])) &&
                    NormalizeWorksheetCell(r["C5"]).Equals(residence, StringComparison.OrdinalIgnoreCase));
                var indiaRow = dataRows.FirstOrDefault(r =>
                    NormalizeWorksheetCell(r["C1"]).Equals("India", StringComparison.OrdinalIgnoreCase) &&
                    NormalizeWorksheetCell(r["C5"]).Equals(residence, StringComparison.OrdinalIgnoreCase));

                var residenceRendered = false;
                foreach (var (groupTitle, startColumn) in groupSpecs)
                {
                    var groupRendered = false;
                    foreach (var (condition, index) in conditions.Select((c, i) => (c, i)))
                    {
                        sb.AppendLine("<tr>");
                        if (!residenceRendered)
                        {
                            sb.AppendLine($"<td rowspan='12'>{Html(residence)}</td>");
                            residenceRendered = true;
                        }

                        if (!groupRendered)
                        {
                            sb.AppendLine($"<td rowspan='4'>{Html(groupTitle)}</td>");
                            groupRendered = true;
                        }

                        sb.AppendLine($"<td>{Html(condition)}</td>");
                        sb.AppendLine($"<td>{FormatHousingNumber(GetHousingCellDecimal(districtRow, startColumn + index))}</td>");
                        sb.AppendLine($"<td>{FormatHousingNumber(GetHousingCellDecimal(stateRow, startColumn + index))}</td>");
                        sb.AppendLine($"<td>{FormatHousingNumber(GetHousingCellDecimal(indiaRow, startColumn + index))}</td>");
                        sb.AppendLine("<td>-</td><td>-</td>");
                        sb.AppendLine("</tr>");
                    }
                }
            }

            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendHousingResidenceMatrixPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, int yearFrom, int? yearTo, string[] metricLabels, int firstMetricColumn, string? groupHeader1 = null, string? groupHeader2 = null, string? groupHeader = null)
        {
            if (rows.Count == 0) return;
            var dataRows = rows.Where(r => !string.IsNullOrWhiteSpace(NormalizeWorksheetCell(r["C1"])) && !string.IsNullOrWhiteSpace(NormalizeWorksheetCell(r["C5"]))).ToList();
            if (dataRows.Count == 0) return;

            sb.AppendLine("<section class='page housing-page'>");
            sb.AppendLine(RenderHeader("Housing", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Housing</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine($"<div class='unit-label'>({(yearTo.HasValue ? $"{yearFrom}-{yearTo.Value}" : yearFrom.ToString())})</div>");
            sb.AppendLine("<table class='pdf-table compact-table'><thead>");
            if (!string.IsNullOrWhiteSpace(groupHeader1) && !string.IsNullOrWhiteSpace(groupHeader2) && metricLabels.Length == 4)
            {
                var groupColumnLabel = string.IsNullOrWhiteSpace(groupHeader) ? "" : $"<th colspan='4'>{Html(groupHeader)}</th>";
                sb.AppendLine($"<tr><th rowspan='3'>Residence</th><th rowspan='3'>District</th><th rowspan='3'>Total Number of Households</th>{groupColumnLabel}</tr>");
                sb.AppendLine($"<tr><th colspan='2'>{Html(groupHeader1)}</th><th colspan='2'>{Html(groupHeader2)}</th></tr>");
                sb.AppendLine($"<tr><th>{Html(metricLabels[0])}</th><th>{Html(metricLabels[1])}</th><th>{Html(metricLabels[2])}</th><th>{Html(metricLabels[3])}</th></tr>");
            }
            else
            {
                var headerRowSpan = string.IsNullOrWhiteSpace(groupHeader) ? "1" : "2";
                sb.AppendLine($"<tr><th rowspan='{headerRowSpan}'>Residence</th><th rowspan='{headerRowSpan}'>District</th><th rowspan='{headerRowSpan}'>Total Number of Households</th>");
                if (!string.IsNullOrWhiteSpace(groupHeader))
                    sb.AppendLine($"<th colspan='{metricLabels.Length}'>{Html(groupHeader)}</th></tr><tr>");
                foreach (var metric in metricLabels) sb.AppendLine($"<th>{Html(metric)}</th>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</thead><tbody>");

            foreach (var residence in new[] { "Total", "Rural", "Urban" })
            {
                AppendHousingResidenceMatrixRows(sb, dataRows, state, district, residence, metricLabels.Length, firstMetricColumn);
            }

            sb.AppendLine("</tbody></table>");
            var chart = BuildHousingChart(title, rows, state, district);
            if (!string.IsNullOrWhiteSpace(chart))
                sb.AppendLine(chart);
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendHousingTwoPartResidencePage(
            StringBuilder sb,
            States? state,
            District? district,
            string title,
            List<JObject> rows,
            string metricGroupHeader,
            string[] firstPartHeaders,
            string[] secondPartHeaders,
            int firstPartStartColumn,
            int secondPartStartColumn,
            string totalHouseholdsHeader = "Total Number of Households",
            int totalHouseholdsColumn = 6,
            int? secondBaseColumn1 = null,
            int? secondBaseColumn2 = null)
        {
            if (rows.Count == 0) return;
            var dataRows = rows.Where(r => !string.IsNullOrWhiteSpace(NormalizeWorksheetCell(r["C1"])) && !string.IsNullOrWhiteSpace(NormalizeWorksheetCell(r["C5"]))).ToList();
            if (dataRows.Count == 0) return;

            AppendHousingTwoPartResidenceSection(
                sb, state, district, title, dataRows, metricGroupHeader,
                firstPartHeaders, firstPartStartColumn, totalHouseholdsHeader, totalHouseholdsColumn);

            AppendHousingTwoPartResidenceSection(
                sb, state, district, $"{title} Contd...", dataRows, metricGroupHeader,
                secondPartHeaders, secondPartStartColumn, null, null, secondBaseColumn1, secondBaseColumn2);

            var chart = BuildHousingChart(title, rows, state, district);
            if (!string.IsNullOrWhiteSpace(chart))
            {
                sb.AppendLine("<section class='page housing-page'>");
                sb.AppendLine(RenderHeader("Housing", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Housing</div>");
                sb.AppendLine($"<h2>{Html(title)}</h2>");
                sb.AppendLine(chart);
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private void AppendHousingOwnershipRoomsPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            if (rows.Count == 0) return;
            var dataRows = rows.Where(r => !string.IsNullOrWhiteSpace(NormalizeWorksheetCell(r["C1"])) && !string.IsNullOrWhiteSpace(NormalizeWorksheetCell(r["C5"]))).ToList();
            if (dataRows.Count == 0) return;

            AppendHousingOwnershipRoomsSection(sb, state, district, title, dataRows, new[] { "No Exclusive Room", "One Room", "Two Rooms" }, 6);
            AppendHousingOwnershipRoomsSection(sb, state, district, $"{title} Contd...", dataRows, new[] { "Three Rooms", "Four Rooms", "Five Rooms", "Six Rooms and Above" }, 9);
        }

        private void AppendHousingSlumPopulationPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            if (rows.Count == 0) return;
            var dataRows = rows.Where(r => !string.IsNullOrWhiteSpace(NormalizeWorksheetCell(r["C1"])) && !string.IsNullOrWhiteSpace(NormalizeWorksheetCell(r["C5"]))).ToList();
            if (dataRows.Count == 0) return;

            var districtStateRows = dataRows
                .Where(r => NormalizeWorksheetCell(r["C1"]).Equals(state?.Name, StringComparison.OrdinalIgnoreCase))
                .ToList();
            var townRows = districtStateRows
                .Where(r => !string.IsNullOrWhiteSpace(NormalizeWorksheetCell(r["C2"])) &&
                            !NormalizeWorksheetCell(r["C2"]).Equals(district?.Name, StringComparison.OrdinalIgnoreCase))
                .ToList();
            var districtRow = districtStateRows.FirstOrDefault(r => NormalizeWorksheetCell(r["C2"]).Equals(district?.Name, StringComparison.OrdinalIgnoreCase));
            var stateRow = districtStateRows.FirstOrDefault(r => string.IsNullOrWhiteSpace(NormalizeWorksheetCell(r["C2"])));
            var indiaRow = dataRows.FirstOrDefault(r => NormalizeWorksheetCell(r["C1"]).Equals("India", StringComparison.OrdinalIgnoreCase));

            sb.AppendLine("<section class='page housing-page'>");
            sb.AppendLine(RenderHeader("Housing", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Housing</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine("<div class='unit-label'>(2011)</div>");
            sb.AppendLine("<table class='pdf-table compact-table'><thead>");
            sb.AppendLine("<tr><th rowspan='2'>Towns</th><th rowspan='2'>No. of House-holds</th><th colspan='3'>Total Slum Population</th><th colspan='3'>Child Population (Age Group 0-6 Years)</th><th colspan='3'>Literacy Rate</th></tr>");
            sb.AppendLine("<tr><th>Person</th><th>Male</th><th>Female</th><th>Person</th><th>Male</th><th>Female</th><th>Person</th><th>Male</th><th>Female</th></tr>");
            sb.AppendLine("</thead><tbody>");

            foreach (var row in townRows)
                AppendHousingSlumPopulationLine(sb, NormalizeWorksheetCell(row["C2"]), row);
            if (districtRow != null) AppendHousingSlumPopulationLine(sb, district?.Name ?? "District", districtRow);
            if (stateRow != null) AppendHousingSlumPopulationLine(sb, state?.Name ?? "State", stateRow);
            if (indiaRow != null) AppendHousingSlumPopulationLine(sb, "India", indiaRow);

            sb.AppendLine("</tbody></table>");

            var chart = BuildHousingChart(title, rows, state, district);
            if (!string.IsNullOrWhiteSpace(chart))
                sb.AppendLine(chart);

            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendHousingTwoPartResidenceSection(
            StringBuilder sb,
            States? state,
            District? district,
            string title,
            List<JObject> dataRows,
            string metricGroupHeader,
            string[] metricHeaders,
            int metricStartColumn,
            string? totalHouseholdsHeader = null,
            int? totalHouseholdsColumn = null,
            int? secondBaseColumn1 = null,
            int? secondBaseColumn2 = null)
        {
            sb.AppendLine("<section class='page housing-page housing-table-page'>");
            sb.AppendLine(RenderHeader("Housing", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Housing</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine("<div class='unit-label'>(2011)</div>");
            AppendHousingTwoPartResidenceTable(sb, dataRows, state, district, metricGroupHeader, metricHeaders, metricStartColumn, totalHouseholdsHeader, totalHouseholdsColumn, secondBaseColumn1, secondBaseColumn2);
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendHousingOwnershipRoomsSection(
            StringBuilder sb,
            States? state,
            District? district,
            string title,
            List<JObject> dataRows,
            string[] roomHeaders,
            int startColumn)
        {
            sb.AppendLine("<section class='page housing-page housing-table-page'>");
            sb.AppendLine(RenderHeader("Housing", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Housing</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine("<div class='unit-label'>(2011)</div>");
            AppendHousingOwnershipRoomsTable(sb, dataRows, state, district, roomHeaders, startColumn);
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendHousingTwoPartResidenceTable(
            StringBuilder sb,
            List<JObject> rows,
            States? state,
            District? district,
            string metricGroupHeader,
            string[] metricHeaders,
            int metricStartColumn,
            string? totalHouseholdsHeader = null,
            int? totalHouseholdsColumn = null,
            int? secondBaseColumn1 = null,
            int? secondBaseColumn2 = null,
            bool compactSpacing = false)
        {
            var groupedColumnCount = metricHeaders.Length;
            if (secondBaseColumn1.HasValue && secondBaseColumn2.HasValue)
                groupedColumnCount += 2;

            sb.AppendLine($"<table class='pdf-table compact-table housing-split-table{(compactSpacing ? " split-follow-table" : "")}'><thead>");
            sb.AppendLine("<tr><th rowspan='2'>Residence</th><th rowspan='2'>District</th>");
            if (!string.IsNullOrWhiteSpace(totalHouseholdsHeader) && totalHouseholdsColumn.HasValue)
                sb.AppendLine($"<th rowspan='2'>{Html(totalHouseholdsHeader)}</th>");
            sb.AppendLine($"<th colspan='{groupedColumnCount}'>{Html(metricGroupHeader)}</th></tr>");
            sb.AppendLine("<tr>");
            if (secondBaseColumn1.HasValue && secondBaseColumn2.HasValue)
            {
                sb.AppendLine("<th>Total Number of Vacant Census Houses</th>");
                sb.AppendLine("<th>Total Number of Occupied Census Houses</th>");
            }
            foreach (var header in metricHeaders)
                sb.AppendLine($"<th>{Html(header)}</th>");
            sb.AppendLine("</tr></thead><tbody>");

            foreach (var residence in new[] { "Total", "Rural", "Urban" })
            {
                var districtRow = FindHousingWorkbookRow(rows, state?.Name, district?.Name, residence);
                var stateRow = FindHousingWorkbookRow(rows, state?.Name, null, residence);
                var indiaRow = FindHousingWorkbookRow(rows, "India", null, residence);

                AppendHousingTwoPartResidenceGeoLine(sb, residence, district?.Name ?? "District", districtRow, true, metricHeaders.Length, metricStartColumn, totalHouseholdsHeader != null, totalHouseholdsColumn, secondBaseColumn1, secondBaseColumn2);
                AppendHousingTwoPartResidenceGeoLine(sb, null, state?.Name ?? "State", stateRow, false, metricHeaders.Length, metricStartColumn, totalHouseholdsHeader != null, totalHouseholdsColumn, secondBaseColumn1, secondBaseColumn2);
                AppendHousingTwoPartResidenceGeoLine(sb, null, "India", indiaRow, false, metricHeaders.Length, metricStartColumn, totalHouseholdsHeader != null, totalHouseholdsColumn, secondBaseColumn1, secondBaseColumn2);

                sb.AppendLine("<tr><td>Rank of District in State</td>");
                if (totalHouseholdsHeader != null) sb.AppendLine("<td>-</td>");
                for (var i = 0; i < groupedColumnCount; i++) sb.AppendLine("<td>-</td>");
                sb.AppendLine("</tr>");

                sb.AppendLine("<tr><td>Rank of District in India</td>");
                if (totalHouseholdsHeader != null) sb.AppendLine("<td>-</td>");
                for (var i = 0; i < groupedColumnCount; i++) sb.AppendLine("<td>-</td>");
                sb.AppendLine("</tr>");
            }

            sb.AppendLine("</tbody></table>");
        }

        private void AppendHousingOwnershipRoomsTable(StringBuilder sb, List<JObject> rows, States? state, District? district, string[] roomHeaders, int startColumn, bool compactSpacing = false)
        {
            sb.AppendLine($"<table class='pdf-table compact-table housing-split-table{(compactSpacing ? " split-follow-table" : "")}'><thead><tr><th>Ownership Status</th><th>District</th><th>Total Number of Households</th>");
            foreach (var header in roomHeaders)
                sb.AppendLine($"<th>{Html(header)}</th>");
            sb.AppendLine("</tr></thead><tbody>");

            var ownershipStatuses = rows
                .Select(r => NormalizeWorksheetCell(r["C5"]))
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var status in ownershipStatuses)
            {
                var districtRow = rows.FirstOrDefault(r => NormalizeWorksheetCell(r["C1"]).Equals(state?.Name, StringComparison.OrdinalIgnoreCase) && NormalizeWorksheetCell(r["C2"]).Equals(district?.Name, StringComparison.OrdinalIgnoreCase) && NormalizeWorksheetCell(r["C5"]).Equals(status, StringComparison.OrdinalIgnoreCase));
                var stateRow = rows.FirstOrDefault(r => NormalizeWorksheetCell(r["C1"]).Equals(state?.Name, StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(NormalizeWorksheetCell(r["C2"])) && NormalizeWorksheetCell(r["C5"]).Equals(status, StringComparison.OrdinalIgnoreCase));
                var indiaRow = rows.FirstOrDefault(r => NormalizeWorksheetCell(r["C1"]).Equals("India", StringComparison.OrdinalIgnoreCase) && NormalizeWorksheetCell(r["C5"]).Equals(status, StringComparison.OrdinalIgnoreCase));

                AppendHousingOwnershipRoomsLine(sb, status, district?.Name ?? "District", districtRow, true, startColumn, roomHeaders.Length);
                AppendHousingOwnershipRoomsLine(sb, null, state?.Name ?? "State", stateRow, false, startColumn, roomHeaders.Length);
                AppendHousingOwnershipRoomsLine(sb, null, "India", indiaRow, false, startColumn, roomHeaders.Length);
                sb.AppendLine("<tr><td>Rank of District in State</td><td>-</td>");
                for (var i = 0; i < roomHeaders.Length; i++) sb.AppendLine("<td>-</td>");
                sb.AppendLine("</tr>");
                sb.AppendLine("<tr><td>Rank of District in India</td><td>-</td>");
                for (var i = 0; i < roomHeaders.Length; i++) sb.AppendLine("<td>-</td>");
                sb.AppendLine("</tr>");
            }

            sb.AppendLine("</tbody></table>");
        }

        private static void AppendHousingTwoPartResidenceGeoLine(StringBuilder sb, string? residenceLabel, string districtLabel, JObject? row, bool showResidence, int metricCount, int metricStartColumn, bool showTotalHouseholds, int? totalHouseholdsColumn, int? secondBaseColumn1, int? secondBaseColumn2)
        {
            sb.AppendLine("<tr>");
            if (showResidence)
                sb.AppendLine($"<td rowspan='5'>{Html(residenceLabel ?? "")}</td>");
            sb.AppendLine($"<td>{Html(districtLabel)}</td>");
            if (showTotalHouseholds && totalHouseholdsColumn.HasValue)
                sb.AppendLine($"<td>{FormatHousingNumber(GetHousingCellDecimal(row, totalHouseholdsColumn.Value))}</td>");

            if (secondBaseColumn1.HasValue && secondBaseColumn2.HasValue)
            {
                sb.AppendLine($"<td>{FormatHousingNumber(GetHousingCellDecimal(row, secondBaseColumn1.Value))}</td>");
                sb.AppendLine($"<td>{FormatHousingNumber(GetHousingCellDecimal(row, secondBaseColumn2.Value))}</td>");
                for (var i = 0; i < metricCount; i++)
                    sb.AppendLine($"<td>{FormatHousingNumber(GetHousingCellDecimal(row, metricStartColumn + i))}</td>");
            }
            else
            {
                for (var i = 0; i < metricCount; i++)
                    sb.AppendLine($"<td>{FormatHousingNumber(GetHousingCellDecimal(row, metricStartColumn + i))}</td>");
            }

            sb.AppendLine("</tr>");
        }

        private static void AppendHousingOwnershipRoomsLine(StringBuilder sb, string? ownershipStatus, string districtLabel, JObject? row, bool showStatus, int startColumn, int roomCount)
        {
            sb.AppendLine("<tr>");
            if (showStatus)
                sb.AppendLine($"<td rowspan='5'>{Html(ownershipStatus ?? "")}</td>");
            sb.AppendLine($"<td>{Html(districtLabel)}</td>");
            sb.AppendLine($"<td>{FormatHousingNumber(GetHousingCellDecimal(row, 5))}</td>");
            for (var i = 0; i < roomCount; i++)
                sb.AppendLine($"<td>{FormatHousingNumber(GetHousingCellDecimal(row, startColumn + i))}</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendHousingSlumPopulationLine(StringBuilder sb, string label, JObject row)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            for (var i = 5; i <= 14; i++)
                sb.AppendLine($"<td>{FormatHousingNumber(GetHousingCellDecimal(row, i))}</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendHousingResidenceMatrixRows(StringBuilder sb, List<JObject> rows, States? state, District? district, string residence, int metricCount, int firstMetricColumn)
        {
            var districtRow = rows.FirstOrDefault(r => NormalizeWorksheetCell(r["C1"]).Equals(state?.Name, StringComparison.OrdinalIgnoreCase) && NormalizeWorksheetCell(r["C2"]).Equals(district?.Name, StringComparison.OrdinalIgnoreCase) && NormalizeWorksheetCell(r["C5"]).Equals(residence, StringComparison.OrdinalIgnoreCase));
            var stateRow = rows.FirstOrDefault(r => NormalizeWorksheetCell(r["C1"]).Equals(state?.Name, StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(NormalizeWorksheetCell(r["C2"])) && NormalizeWorksheetCell(r["C5"]).Equals(residence, StringComparison.OrdinalIgnoreCase));
            var indiaRow = rows.FirstOrDefault(r => NormalizeWorksheetCell(r["C1"]).Equals("India", StringComparison.OrdinalIgnoreCase) && NormalizeWorksheetCell(r["C5"]).Equals(residence, StringComparison.OrdinalIgnoreCase));
            var geoRows = new[] { (district?.Name ?? "District", districtRow, true), (state?.Name ?? "State", stateRow, false), ("India", indiaRow, false) };

            for (var rowIndex = 0; rowIndex < geoRows.Length; rowIndex++)
            {
                var (label, row, showResidence) = geoRows[rowIndex];
                sb.AppendLine("<tr>");
                if (showResidence)
                    sb.AppendLine($"<td rowspan='5'>{Html(residence)}</td>");
                sb.AppendLine($"<td>{Html(label)}</td>");
                sb.AppendLine($"<td>{FormatHousingNumber(GetHousingCellDecimal(row, 5))}</td>");
                for (var i = 0; i < metricCount; i++)
                    sb.AppendLine($"<td>{FormatHousingNumber(GetHousingCellDecimal(row, firstMetricColumn + i))}</td>");
                sb.AppendLine("</tr>");
            }

            sb.AppendLine("<tr><td>Rank of District in State</td>");
            for (var i = 0; i <= metricCount; i++) sb.AppendLine("<td>-</td>");
            sb.AppendLine("</tr>");
            sb.AppendLine("<tr><td>Rank of District in India</td>");
            for (var i = 0; i <= metricCount; i++) sb.AppendLine("<td>-</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendHousingGeoComparisonLine(StringBuilder sb, string label, JObject? row, int totalColumn, int ruralColumn, int urbanColumn)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td>{FormatHousingNumber(GetHousingCellDecimal(row, totalColumn))}</td>");
            sb.AppendLine($"<td>{FormatHousingNumber(GetHousingCellDecimal(row, ruralColumn))}</td>");
            sb.AppendLine($"<td>{FormatHousingNumber(GetHousingCellDecimal(row, urbanColumn))}</td>");
            sb.AppendLine("</tr>");
        }

        private static string FormatHousingNumber(decimal value)
        {
            return value == 0m ? "-" : value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static decimal CalculateHousingPercent(JObject? row, int valueColumn, int totalPopulationColumn)
        {
            var value = GetHousingCellDecimal(row, valueColumn);
            decimal baseValue;

            if (totalPopulationColumn > 0)
            {
                baseValue = GetHousingCellDecimal(row, totalPopulationColumn);
            }
            else
            {
                baseValue = valueColumn switch
                {
                    4 or 5 or 6 => GetHousingCellDecimal(row, 4) + GetHousingCellDecimal(row, 7) + GetHousingCellDecimal(row, 10),
                    7 or 8 or 9 => GetHousingCellDecimal(row, 7) + GetHousingCellDecimal(row, 8) + GetHousingCellDecimal(row, 9),
                    10 or 11 or 12 => GetHousingCellDecimal(row, 10) + GetHousingCellDecimal(row, 11) + GetHousingCellDecimal(row, 12),
                    _ => 0m
                };
            }

            if (baseValue <= 0m) return 0m;
            return Math.Round((value / baseValue) * 100m, 2);
        }

        private static List<JObject> FilterCrimeRowsForBook(List<JObject> rows, string title, States? state, District? district)
        {
            if (rows.Count == 0) return rows;

            var stateName = state?.Name?.Trim() ?? "";
            var districtName = district?.Name?.Trim() ?? "";

            bool MatchGeo(JObject row)
            {
                var c1 = NormalizeWorksheetCell(row["C1"]);
                var c2 = NormalizeWorksheetCell(row["C2"]);

                if (title.Contains("Selected List of Police Officers", StringComparison.OrdinalIgnoreCase) ||
                    title.Contains("Selected List of Judicial Officer/Officials", StringComparison.OrdinalIgnoreCase))
                {
                    return c1.Equals(stateName, StringComparison.OrdinalIgnoreCase) &&
                           c2.Equals(districtName, StringComparison.OrdinalIgnoreCase);
                }

                return c1.Equals("India", StringComparison.OrdinalIgnoreCase)
                       || (c1.Equals(stateName, StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(c2))
                       || (c1.Equals(stateName, StringComparison.OrdinalIgnoreCase) && c2.Equals(districtName, StringComparison.OrdinalIgnoreCase));
            }

            var filtered = rows.Where(MatchGeo).ToList();
            return filtered.Count > 0 ? filtered : rows;
        }

        private static bool IsNamedCrimeSheet(List<JObject> rows)
        {
            return rows.Any(row =>
                row.Property("C1", StringComparison.OrdinalIgnoreCase) == null &&
                (row.Property("States", StringComparison.OrdinalIgnoreCase) != null ||
                 row.Property("State", StringComparison.OrdinalIgnoreCase) != null ||
                 row.Property("Districts", StringComparison.OrdinalIgnoreCase) != null ||
                 row.Property("District", StringComparison.OrdinalIgnoreCase) != null));
        }

        private static bool IsCrimeListSheet(string title)
        {
            return title.Contains("Selected List of Police Officers", StringComparison.OrdinalIgnoreCase) ||
                   title.Contains("Selected List of Judicial Officer/Officials", StringComparison.OrdinalIgnoreCase);
        }

        private static List<CrimeMetricRow> BuildCrimeMetricRows(List<JObject> rows, States? state, District? district)
        {
            var districtRow = FindCrimeNamedGeoRow(rows, state?.Name, district?.Name) ??
                              rows.FirstOrDefault(x => !string.IsNullOrWhiteSpace(RowValue(x, "Districts", "District")));
            var stateName = RowValue(districtRow, "States", "State") ?? state?.Name;
            var stateRow = FindCrimeNamedGeoRow(rows, stateName, null) ??
                           FindCrimeNamedGeoRow(rows, state?.Name, null) ??
                           rows.FirstOrDefault(x =>
                               !Matches(RowValue(x, "States", "State"), "India") &&
                               string.IsNullOrWhiteSpace(RowValue(x, "Districts", "District")));
            var indiaRow = FindCrimeNamedGeoRow(rows, "India", null);
            if (districtRow == null && stateRow == null && indiaRow == null) return new List<CrimeMetricRow>();

            return BuildCrimeNamedHeaders(rows)
                .Where(x => !IsCrimeGeoColumn(x) && !Matches(x, "Footnote"))
                .Select(x => new CrimeMetricRow(
                    CleanCrimeMetricLabel(x),
                    CrimeNamedCellText(districtRow, x),
                    CrimeNamedCellText(stateRow, x),
                    CrimeNamedCellText(indiaRow, x)))
                .Where(x => !string.IsNullOrWhiteSpace(x.Particulars) &&
                            (!Matches(x.DistrictValue, "-") || !Matches(x.StateValue, "-") || !Matches(x.IndiaValue, "-")))
                .ToList();
        }

        private static string GetCrimeNamedGeoLabel(List<JObject> rows, string? stateName, string? districtName, string fallback)
        {
            var row = FindCrimeNamedGeoRow(rows, stateName, districtName);
            if (row == null && districtName != null)
                row = rows.FirstOrDefault(x => !string.IsNullOrWhiteSpace(RowValue(x, "Districts", "District")));
            if (row == null && districtName == null)
                row = rows.FirstOrDefault(x =>
                    !Matches(RowValue(x, "States", "State"), "India") &&
                    string.IsNullOrWhiteSpace(RowValue(x, "Districts", "District")));

            var label = districtName == null
                ? RowValue(row, "States", "State")
                : RowValue(row, "Districts", "District");

            return string.IsNullOrWhiteSpace(label) ? fallback : label!;
        }

        private static JObject? FindCrimeNamedGeoRow(List<JObject> rows, string? stateName, string? districtName)
        {
            return rows.FirstOrDefault(row =>
                (string.IsNullOrWhiteSpace(stateName) || Matches(RowValue(row, "States", "State"), stateName)) &&
                (districtName == null
                    ? string.IsNullOrWhiteSpace(RowValue(row, "Districts", "District"))
                    : Matches(RowValue(row, "Districts", "District"), districtName)));
        }

        private static List<string> BuildCrimeNamedHeaders(IEnumerable<JObject> rows)
        {
            var headers = new List<string>();
            foreach (var row in rows)
            {
                foreach (var prop in row.Properties())
                {
                    if (!headers.Any(x => Matches(x, prop.Name)))
                        headers.Add(prop.Name);
                }
            }

            return headers;
        }

        private static bool IsCrimeGeoColumn(string header)
        {
            var normalized = NormalizeKey(header);
            return normalized is "states" or "state" or "districts" or "district" or "year" or "unit";
        }

        private static string? TryGetCrimeNamedUnitLabel(List<JObject> rows)
        {
            var year = rows.Select(r => RowValue(r, "Year")).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
            var unit = rows.Select(r => RowValue(r, "Unit")).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
            if (string.IsNullOrWhiteSpace(year) && string.IsNullOrWhiteSpace(unit))
                return null;
            if (!string.IsNullOrWhiteSpace(unit) && !string.IsNullOrWhiteSpace(year))
                return $"{unit} ({year})";
            return !string.IsNullOrWhiteSpace(year) ? $"({year})" : unit;
        }

        private static string CrimeNamedCellText(JObject? row, string header)
        {
            var value = RowValue(row, header)?.Trim();
            if (string.IsNullOrWhiteSpace(value) || value == "-")
                return "-";

            if (decimal.TryParse(value.Replace(",", ""), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed) ||
                decimal.TryParse(value.Replace(",", ""), NumberStyles.Any, CultureInfo.CurrentCulture, out parsed))
                return parsed == decimal.Truncate(parsed) ? parsed.ToString("0") : parsed.ToString("0.##");

            return value;
        }

        private static string CleanCrimeMetricLabel(string header)
        {
            var label = HeaderText(header);
            if (label.Length > 120 && label.Contains(" - ", StringComparison.Ordinal))
            {
                var parts = label.Split(" - ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length > 0)
                    label = parts[^1];
            }

            return label;
        }

        private static string RenderCrimeMetricTable(IEnumerable<CrimeMetricRow> rows, string districtName, string stateName, bool includeIndia)
        {
            var sb = new StringBuilder();
            sb.AppendLine(includeIndia
                ? "<table class='pdf-table compact-table'><colgroup><col style='width:46%'><col style='width:18%'><col style='width:18%'><col style='width:18%'></colgroup><thead><tr>"
                : "<table class='pdf-table compact-table'><colgroup><col style='width:52%'><col style='width:24%'><col style='width:24%'></colgroup><thead><tr>");
            sb.AppendLine(includeIndia
                ? $"<th>Particulars</th><th>{Html(districtName)}</th><th>{Html(stateName)}</th><th>India</th>"
                : $"<th>Particulars</th><th>{Html(districtName)}</th><th>{Html(stateName)}</th>");
            sb.AppendLine("</tr></thead><tbody>");
            foreach (var row in rows)
            {
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{Html(row.Particulars)}</td>");
                sb.AppendLine($"<td>{Html(row.DistrictValue)}</td>");
                sb.AppendLine($"<td>{Html(row.StateValue)}</td>");
                if (includeIndia)
                    sb.AppendLine($"<td>{Html(row.IndiaValue)}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static string RenderCrimeNamedTable(List<string> headers, IEnumerable<JObject> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<table class='pdf-table compact-table'><thead><tr>");
            foreach (var header in headers)
                sb.AppendLine($"<th>{Html(HeaderText(header)).Replace("\n", "<br>")}</th>");
            sb.AppendLine("</tr></thead><tbody>");
            foreach (var row in rows)
            {
                sb.AppendLine("<tr>");
                foreach (var header in headers)
                    sb.AppendLine($"<td>{Html(CrimeNamedCellText(row, header)).Replace("\n", "<br>")}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static string? TryGetCrimeUnitLabel(List<JObject> rows)
        {
            var year = rows.Select(r => NormalizeWorksheetCell(r["C3"])).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
            var unit = rows.Select(r => NormalizeWorksheetCell(r["C4"])).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
            if (string.IsNullOrWhiteSpace(year) && string.IsNullOrWhiteSpace(unit))
                return null;
            if (!string.IsNullOrWhiteSpace(unit) && !string.IsNullOrWhiteSpace(year))
                return $"{unit} ({year})";
            return !string.IsNullOrWhiteSpace(year) ? $"({year})" : unit;
        }

        private static string? TryGetSocialWelfareUnitLabel(List<JObject> rows)
        {
            var year = rows.Select(r => NormalizeWorksheetCell(r["C3"])).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x) && !x.Equals("-", StringComparison.Ordinal));
            var unit = rows.Select(r => NormalizeWorksheetCell(r["C4"])).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x) && !x.Equals("-", StringComparison.Ordinal));
            if (string.IsNullOrWhiteSpace(year) && string.IsNullOrWhiteSpace(unit))
                return null;
            if (!string.IsNullOrWhiteSpace(unit) && !string.IsNullOrWhiteSpace(year))
                return $"{unit} ({year})";
            return !string.IsNullOrWhiteSpace(year) ? $"({year})" : unit;
        }

        private static int GetSocialWelfareDataStartIndex(List<JObject> rows, States? state, District? district)
        {
            for (var i = 0; i < rows.Count; i++)
            {
                if (IsSocialWelfareGeoRow(rows[i], state, district))
                    return i;
            }

            return -1;
        }

        private static List<JObject> FilterSocialWelfareRowsForBook(List<JObject> rows, States? state, District? district)
        {
            if (rows.Count == 0) return rows;

            var filtered = rows
                .Where(row => IsSocialWelfareGeoRow(row, state, district))
                .ToList();

            return filtered.Count > 0 ? filtered : rows;
        }

        private static bool IsSocialWelfareGeoRow(JObject row, States? state, District? district)
        {
            var first = NormalizeWorksheetCell(row["C1"]);
            var second = NormalizeWorksheetCell(row["C2"]);
            if (string.IsNullOrWhiteSpace(first) || first == "`")
                return false;

            var stateName = state?.Name?.Trim() ?? "";
            var districtName = district?.Name?.Trim() ?? "";

            return first.Equals("India", StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrWhiteSpace(stateName) && first.Equals(stateName, StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(second))
                || (!string.IsNullOrWhiteSpace(stateName) && first.Equals(stateName, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(districtName) && second.Equals(districtName, StringComparison.OrdinalIgnoreCase))
                || (!string.IsNullOrWhiteSpace(districtName) && first.Equals(districtName, StringComparison.OrdinalIgnoreCase))
                || (!string.IsNullOrWhiteSpace(districtName) && second.Equals(districtName, StringComparison.OrdinalIgnoreCase));
        }

        private static JObject BuildSocialWelfareFallbackHeader(List<JObject> rows)
        {
            var header = new JObject();
            var columns = GetWorksheetColumnKeys(rows);
            foreach (var column in columns)
                header[column] = column switch
                {
                    "C1" => "States",
                    "C2" => "Districts",
                    "C3" => "Year",
                    "C4" => "Unit",
                    _ => HeaderText(column)
                };

            return header;
        }

        private static string BuildSocialWelfareChart(string title, List<JObject> headerRows, List<JObject> dataRows, States? state, District? district)
        {
            if (!IsSocialWelfareChartSection(title))
                return "";

            var districtRow = dataRows.FirstOrDefault(row =>
                    Matches(NormalizeWorksheetCell(row["C2"]), district?.Name) ||
                    Matches(NormalizeWorksheetCell(row["C1"]), district?.Name))
                ?? dataRows.FirstOrDefault(row => Matches(NormalizeWorksheetCell(row["C1"]), state?.Name))
                ?? dataRows.FirstOrDefault();
            if (districtRow == null) return "";

            var points = GetWorksheetColumnKeys(headerRows.Concat(dataRows))
                .Where(column => GetWorksheetColumnIndex(column) >= 5)
                .Select(column => new
                {
                    Label = GetSocialWelfareHeaderText(headerRows, column),
                    Value = TryParseWorksheetDecimal(NormalizeWorksheetCell(districtRow[column]))
                })
                .Where(x => x.Value.HasValue && !string.IsNullOrWhiteSpace(x.Label) && !x.Label.Equals("Footnote", StringComparison.OrdinalIgnoreCase))
                .Take(8)
                .ToList();

            if (points.Count == 0) return "";

            var labels = points.Select(x => x.Label).ToArray();
            var seriesName = district?.Name ?? state?.Name ?? "District";
            var series = new List<ChartData>
            {
                new(seriesName, "#77a95f", points.Select(x => x.Value!.Value).ToArray())
            };
            return RenderSvgGroupedBarChart(title, labels, series, 330);
        }

        private static bool IsSocialWelfareChartSection(string title)
        {
            return title.Contains("Road Length Completed", StringComparison.OrdinalIgnoreCase)
                || title.Contains("Tap Connection", StringComparison.OrdinalIgnoreCase)
                || title.Contains("Toilets Approved", StringComparison.OrdinalIgnoreCase)
                || title.Contains("Aadhaar", StringComparison.OrdinalIgnoreCase);
        }

        private static string GetSocialWelfareHeaderText(List<JObject> headerRows, string column)
        {
            var parts = headerRows
                .Select(row => NormalizeWorksheetCell(row[column]))
                .Where(x => !string.IsNullOrWhiteSpace(x) &&
                            !x.Equals("States", StringComparison.OrdinalIgnoreCase) &&
                            !x.Equals("Districts", StringComparison.OrdinalIgnoreCase) &&
                            !x.Equals("Year", StringComparison.OrdinalIgnoreCase) &&
                            !x.Equals("Unit", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            return parts.Count == 0 ? HeaderText(column) : string.Join(" ", parts);
        }

        private static int GetWorksheetColumnIndex(string column)
        {
            return column.Length > 1 && int.TryParse(column[1..], out var index) ? index : 0;
        }

        private static decimal? TryParseWorksheetDecimal(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Equals("-", StringComparison.Ordinal))
                return null;

            value = value.Replace(",", "").Trim();
            if (decimal.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed) ||
                decimal.TryParse(value, NumberStyles.Any, CultureInfo.CurrentCulture, out parsed))
                return parsed;

            return null;
        }

        private static int? TryParseInt(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            return int.TryParse(value.Replace(",", "").Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed) ||
                   int.TryParse(value.Replace(",", "").Trim(), NumberStyles.Any, CultureInfo.CurrentCulture, out parsed)
                ? parsed
                : null;
        }

        private static List<JObject> FilterElectoralRowsForBook(List<JObject> rows, States? state, District? district)
        {
            if (rows.Count == 0) return rows;

            var filtered = rows
                .Where(row => Matches(RowValue(row, "States", "State"), state?.Name) &&
                              Matches(RowValue(row, "Districts", "District"), district?.Name))
                .ToList();

            if (filtered.Count > 0)
                return filtered;

            filtered = rows
                .Where(row => Matches(RowValue(row, "Districts", "District"), district?.Name))
                .ToList();

            return filtered.Count > 0 ? filtered : rows;
        }

        private static List<JObject> FilterAnnexureIRowsForBook(List<JObject> rows, States? state, District? district)
        {
            if (rows.Count == 0) return rows;

            var hasDistrictColumn = rows.Any(row => !string.IsNullOrWhiteSpace(RowValue(row, "Districts", "District", "District Name")));
            if (!hasDistrictColumn)
                return rows;

            var filtered = rows
                .Where(row => Matches(RowValue(row, "Districts", "District", "District Name"), district?.Name))
                .ToList();

            if (filtered.Count == 0 && !string.IsNullOrWhiteSpace(state?.Name))
            {
                filtered = rows
                    .Where(row => Matches(RowValue(row, "States", "State"), state?.Name))
                    .ToList();
            }

            return filtered.Count > 0 ? filtered : rows;
        }

        private static List<string> BuildAnnexureIHeaders(List<JObject> rows)
        {
            var headers = BuildHeaders(rows)
                .Where(x => !IsAnnexureIGeoColumn(x) || rows.Any(row => !Matches(RowValue(row, x), RowValue(rows.FirstOrDefault(), x))))
                .ToList();

            if (headers.Count == 0)
                headers = BuildHeaders(rows);

            return headers;
        }

        private static bool IsAnnexureIGeoColumn(string header)
        {
            var normalized = NormalizeKey(header);
            return normalized is "states" or "state" or "districts" or "district" or "districtname";
        }

        private static string RenderAnnexureINamedTable(List<string> headers, IEnumerable<JObject> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<table class='pdf-table compact-table annexure-i-table'><thead><tr>");
            foreach (var header in headers)
                sb.AppendLine($"<th>{Html(HeaderText(header)).Replace("\n", "<br>")}</th>");
            sb.AppendLine("</tr></thead><tbody>");

            foreach (var row in rows)
            {
                sb.AppendLine("<tr>");
                foreach (var header in headers)
                    sb.AppendLine($"<td>{Html(FormatAnnexureICell(RowValue(row, header))).Replace("\n", "<br>")}</td>");
                sb.AppendLine("</tr>");
            }

            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static string FormatAnnexureICell(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "-";

            var text = value.Trim();
            if (decimal.TryParse(text.Replace(",", ""), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed) ||
                decimal.TryParse(text.Replace(",", ""), NumberStyles.Any, CultureInfo.CurrentCulture, out parsed))
                return parsed == decimal.Truncate(parsed) ? parsed.ToString("0", CultureInfo.InvariantCulture) : parsed.ToString("0.##", CultureInfo.InvariantCulture);

            return text;
        }

        private static int GetAnnexureIDataStartIndex(List<JObject> rows, States? state, District? district)
        {
            for (var i = 0; i < rows.Count; i++)
            {
                if (IsAnnexureIWorksheetDataRow(rows[i], state, district))
                    return i;
            }

            return -1;
        }

        private static List<JObject> FilterAnnexureIWorksheetRowsForBook(List<JObject> rows, States? state, District? district)
        {
            if (rows.Count == 0) return rows;

            var hasGeoRows = rows.Any(row => IsAnnexureIWorksheetDataRow(row, state, district));
            if (!hasGeoRows)
                return rows;

            var filtered = rows
                .Where(row => IsAnnexureIWorksheetDataRow(row, state, district))
                .ToList();

            return filtered.Count > 0 ? filtered : rows;
        }

        private static bool IsAnnexureIWorksheetDataRow(JObject row, States? state, District? district)
        {
            var values = GetWorksheetColumnKeys(new[] { row })
                .Select(column => NormalizeWorksheetCell(row[column]))
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToList();

            if (values.Count == 0)
                return false;

            return values.Any(x => Matches(x, district?.Name)) ||
                   values.Any(x => Matches(x, state?.Name)) ||
                   values.Any(x => x.Equals("India", StringComparison.OrdinalIgnoreCase));
        }

        private static List<string> ExtractIntroductionParagraphs(string? rawJson)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(rawJson)) return result;

            try
            {
                var token = JToken.Parse(rawJson);
                if (token.Type == JTokenType.String)
                    token = JToken.Parse(token.ToString());

                if (token is not JArray arr)
                    return result;

                foreach (var row in arr.OfType<JObject>())
                {
                    foreach (var prop in row.Properties())
                    {
                        var text = prop.Value?.ToString()?.Trim();
                        if (!string.IsNullOrWhiteSpace(text))
                            result.Add(text);
                    }
                }
            }
            catch
            {
                return result;
            }

            return result;
        }

        private string? ResolveIntroductionJson(CreateFactBookDetails? detail, string fileName)
        {
            if (!string.IsNullOrWhiteSpace(detail?.UploadExcelData))
                return detail.UploadExcelData;

            return ReadJsonDataFile(fileName);
        }

        private string? ReadJsonDataFile(string fileName)
        {
            var path = ResolveJsonDataPath(fileName);
            return !string.IsNullOrWhiteSpace(path) && File.Exists(path)
                ? File.ReadAllText(path)
                : null;
        }

        private string? ResolveJsonDataPath(string fileName)
        {
            var candidates = new[]
            {
                Path.Combine(_environment.ContentRootPath, "Data", "json-data", fileName),
                Path.Combine(_environment.ContentRootPath, "..", "Data", "json-data", fileName),
                Path.Combine(Directory.GetCurrentDirectory(), "Data", "json-data", fileName),
                Path.Combine(Directory.GetCurrentDirectory(), "..", "Data", "json-data", fileName)
            };

            return candidates
                .Select(Path.GetFullPath)
                .FirstOrDefault(File.Exists);
        }

        private static JObject? ExtractIntroductionStatistics(string? rawJson)
        {
            if (string.IsNullOrWhiteSpace(rawJson)) return null;

            try
            {
                var token = JToken.Parse(rawJson);
                if (token.Type == JTokenType.String)
                    token = JToken.Parse(token.ToString());

                if (token is JArray arr)
                    return arr.OfType<JObject>().FirstOrDefault();

                if (token is JObject obj)
                {
                    if (obj["worksheets"] is JArray worksheets)
                        return worksheets
                            .OfType<JObject>()
                            .Select(x => x["data"])
                            .OfType<JArray>()
                            .SelectMany(x => x.OfType<JObject>())
                            .FirstOrDefault();

                    return obj;
                }
            }
            catch
            {
                return null;
            }

            return null;
        }

        private static IEnumerable<(string Label, string Value)> BuildIntroductionStatItems(JObject statistics)
        {
            var preferred = new (string Key, string Label)[]
            {
                ("state", "State"),
                ("district", "District"),
                ("district_established_year", "Established"),
                ("headquarter", "Headquarter"),
                ("distance_from_capital_km", "Distance from Capital (km)"),
                ("area_sq_km", "Area (sq. km)"),
                ("households", "Households"),
                ("population_2011_total", "Population 2011"),
                ("population_2026_total", "Estimated Population 2026"),
                ("population_growth_rate_percent", "Population Growth (%)"),
                ("sub_districts", "Sub Districts"),
                ("towns", "Towns"),
                ("villages", "Villages"),
                ("forest_cover_percent", "Forest Cover (%)"),
                ("urban_population_percent", "Urban Population (%)"),
                ("rural_population_percent", "Rural Population (%)"),
                ("population_density_per_sq_km", "Population Density"),
                ("sex_ratio_2011", "Sex Ratio 2011"),
                ("child_sex_ratio", "Child Sex Ratio"),
                ("literacy_rate_percent", "Literacy Rate (%)"),
                ("estimated_literacy_rate_percent", "Estimated Literacy Rate (%)"),
                ("administrative_language", "Administrative Language"),
                ("principal_languages", "Principal Languages"),
                ("major_religions", "Major Religions"),
                ("sc_population", "SC Population"),
                ("st_population", "ST Population"),
                ("total_workers", "Total Workers"),
                ("labour_force_participation_percent", "Labour Force Participation (%)"),
                ("major_income_source", "Major Income Source"),
                ("gddp_lakh", "GDDP (lakh)"),
                ("nddp_lakh", "NDDP (lakh)"),
                ("per_capita_income", "Per Capita Income"),
                ("tourists_2024_domestic", "Domestic Tourists 2024"),
                ("tourists_2024_foreign", "Foreign Tourists 2024"),
                ("major_tourist_places", "Major Tourist Places")
            };

            foreach (var item in preferred)
            {
                var value = RowValue(statistics, item.Key);
                if (!string.IsNullOrWhiteSpace(value))
                    yield return (item.Label, FormatAnnexureICell(value));
            }

            foreach (var prop in statistics.Properties())
            {
                if (preferred.Any(x => Matches(x.Key, prop.Name)))
                    continue;

                var value = prop.Value?.ToString();
                if (!string.IsNullOrWhiteSpace(value))
                    yield return (HeaderText(prop.Name), FormatAnnexureICell(value));
            }
        }

        private static string RenderElectoralTable(string[] headers, IEnumerable<JObject> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<table class='pdf-table compact-table electoral-table'><thead><tr>");
            foreach (var header in headers)
                sb.AppendLine($"<th>{Html(HeaderText(header))}</th>");
            sb.AppendLine("</tr></thead><tbody>");

            foreach (var row in rows)
            {
                sb.AppendLine("<tr>");
                foreach (var header in headers)
                    sb.AppendLine($"<td>{Html(FormatElectoralCell(RowValue(row, header))).Replace("\n", "<br>")}</td>");
                sb.AppendLine("</tr>");
            }

            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static string FormatElectoralCell(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "-";

            var text = value.Trim();
            if (decimal.TryParse(text.Replace(",", ""), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed) ||
                decimal.TryParse(text.Replace(",", ""), NumberStyles.Any, CultureInfo.CurrentCulture, out parsed))
                return parsed == decimal.Truncate(parsed) ? parsed.ToString("0", CultureInfo.InvariantCulture) : parsed.ToString("0.##", CultureInfo.InvariantCulture);

            return text;
        }

        private static string BuildElectoralVotesChart(string title, List<JObject> rows)
        {
            var points = rows
                .GroupBy(row => RowValue(row, "Party")?.Trim() ?? "", StringComparer.OrdinalIgnoreCase)
                .Select(group => new
                {
                    Party = group.Key,
                    Votes = group.Sum(row => TryParseWorksheetDecimal(RowValue(row, "Votes") ?? "") ?? 0m)
                })
                .Where(x => !string.IsNullOrWhiteSpace(x.Party) && x.Votes > 0)
                .OrderByDescending(x => x.Votes)
                .Take(8)
                .ToList();

            if (points.Count == 0) return "";

            return RenderSvgGroupedBarChart(
                $"{title} - Party Vote Share",
                points.Select(x => x.Party).ToArray(),
                new List<ChartData> { new("Votes", "#6aa84f", points.Select(x => x.Votes).ToArray()) },
                320);
        }

        private static string BuildElectoralElectorsChart(string title, List<JObject> rows)
        {
            var points = rows
                .Select(row => new
                {
                    Label = RowValue(row, "AC Name") ?? RowValue(row, "AC No.") ?? "",
                    Male = TryParseWorksheetDecimal(RowValue(row, "Male") ?? "") ?? 0m,
                    Female = TryParseWorksheetDecimal(RowValue(row, "Female") ?? "") ?? 0m,
                    Others = TryParseWorksheetDecimal(RowValue(row, "Others") ?? "") ?? 0m
                })
                .Where(x => !string.IsNullOrWhiteSpace(x.Label) && (x.Male > 0 || x.Female > 0 || x.Others > 0))
                .Take(8)
                .ToList();

            if (points.Count == 0) return "";

            return RenderSvgGroupedBarChart(
                title,
                points.Select(x => x.Label).ToArray(),
                new List<ChartData>
                {
                    new("Male", "#5b9bd5", points.Select(x => x.Male).ToArray()),
                    new("Female", "#ed7d31", points.Select(x => x.Female).ToArray()),
                    new("Others", "#a5a5a5", points.Select(x => x.Others).ToArray())
                },
                330);
        }

        private static List<JObject> FilterHousingRowsForBook(List<JObject> rows, string title, States? state, District? district)
        {
            if (rows.Count == 0) return rows;

            var stateName = state?.Name?.Trim() ?? "";
            var districtName = district?.Name?.Trim() ?? "";

            bool MatchGeo(JObject row)
            {
                var values = row.Properties()
                    .Select(p => p.Value?.ToString()?.Trim() ?? "")
                    .ToList();

                if (values.Any(v => v == "`")) return false;

                var first = values.ElementAtOrDefault(0) ?? "";
                var second = values.ElementAtOrDefault(1) ?? "";
                var fifth = values.ElementAtOrDefault(4) ?? "";

                if (title.Equals("Slum Population", StringComparison.OrdinalIgnoreCase))
                {
                    return first.Equals("India", StringComparison.OrdinalIgnoreCase)
                        || first.Equals(stateName, StringComparison.OrdinalIgnoreCase)
                        || (first.Equals(stateName, StringComparison.OrdinalIgnoreCase) && second.Equals(districtName, StringComparison.OrdinalIgnoreCase))
                        || second.Equals(districtName, StringComparison.OrdinalIgnoreCase);
                }

                if (title.Equals("Standard of Living Index", StringComparison.OrdinalIgnoreCase) ||
                    title.Equals("Ease of Living Index", StringComparison.OrdinalIgnoreCase))
                {
                    return first.Contains("India", StringComparison.OrdinalIgnoreCase)
                        || second.Equals(stateName, StringComparison.OrdinalIgnoreCase)
                        || fourth(values).Equals(districtName, StringComparison.OrdinalIgnoreCase);
                }

                return first.Equals("India", StringComparison.OrdinalIgnoreCase)
                    || first.Equals(stateName, StringComparison.OrdinalIgnoreCase)
                    || (first.Equals(stateName, StringComparison.OrdinalIgnoreCase) && second.Equals(districtName, StringComparison.OrdinalIgnoreCase))
                    || second.Equals(districtName, StringComparison.OrdinalIgnoreCase)
                    || fifth.Equals("Total", StringComparison.OrdinalIgnoreCase)
                    || fifth.Equals("Rural", StringComparison.OrdinalIgnoreCase)
                    || fifth.Equals("Urban", StringComparison.OrdinalIgnoreCase);

                static string fourth(List<string> values) => values.ElementAtOrDefault(3) ?? "";
            }

            var filtered = rows.Where(MatchGeo).ToList();
            return filtered.Count > 0 ? filtered : rows;
        }

        private static string RenderWorksheetTable(List<JObject> headerRows, IEnumerable<JObject> bodyRows)
        {
            var allRows = headerRows.Concat(bodyRows).ToList();
            var columns = GetWorksheetColumnKeys(allRows)
                .Where(c => !IsFootnoteWorksheetColumn(c, headerRows))
                .ToList();
            if (columns.Count == 0) return "";

            var sb = new StringBuilder();
            var cssClass = columns.Count >= 12 ? "pdf-table compact-table" : "pdf-table";
            sb.AppendLine($"<table class='{cssClass}'>");
            sb.AppendLine("<thead>");

            foreach (var row in headerRows)
            {
                var values = columns.Select(c => NormalizeWorksheetCell(row[c])).ToList();
                var nonEmptyCount = values.Count(v => !string.IsNullOrWhiteSpace(v));

                sb.AppendLine("<tr>");
                if (nonEmptyCount == 1 && !string.IsNullOrWhiteSpace(values[0]) && values.Skip(1).All(string.IsNullOrWhiteSpace))
                {
                    sb.AppendLine($"<th colspan='{columns.Count}' style='text-align:left'>{Html(values[0])}</th>");
                }
                else
                {
                    foreach (var value in values)
                    {
                        sb.AppendLine($"<th>{Html(value).Replace("\n", "<br>")}</th>");
                    }
                }
                sb.AppendLine("</tr>");
            }

            sb.AppendLine("</thead><tbody>");
            foreach (var row in bodyRows)
            {
                sb.AppendLine("<tr>");
                foreach (var column in columns)
                {
                    var value = NormalizeWorksheetCell(row[column]);
                    sb.AppendLine($"<td>{Html(value).Replace("\n", "<br>")}</td>");
                }
                sb.AppendLine("</tr>");
            }

            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static List<string> GetWorksheetColumnKeys(IEnumerable<JObject> rows)
        {
            var columns = new SortedDictionary<int, string>();
            foreach (var row in rows)
            {
                foreach (var prop in row.Properties())
                {
                    if (!prop.Name.StartsWith("C", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!int.TryParse(prop.Name[1..], out var index)) continue;
                    if (!columns.ContainsKey(index))
                        columns[index] = prop.Name;
                }
            }

            return columns.Values.ToList();
        }

        private static bool IsFootnoteWorksheetColumn(string column, List<JObject> headerRows)
        {
            foreach (var row in headerRows)
            {
                var value = NormalizeWorksheetCell(row[column]);
                if (value.Equals("Footnote", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private static string NormalizeWorksheetCell(JToken? token)
        {
            if (token == null) return "";

            var value = token.ToString().Trim();
            if (string.IsNullOrWhiteSpace(value)) return "";
            if (value == "`") return "";

            return value.Replace("\r", "").Trim();
        }

        private static bool HasWorksheetValues(JObject row)
        {
            return row.Properties().Any(prop => !string.IsNullOrWhiteSpace(NormalizeWorksheetCell(prop.Value)));
        }

        private static bool HasJsonValues(JObject row)
        {
            return row.Properties().Any(prop => !string.IsNullOrWhiteSpace(prop.Value?.ToString()));
        }

        private string? BuildHousingChart(string title, List<JObject> rows, States? state, District? district)
        {
            if (rows.Count == 0) return null;

            var geoLabels = new[] { district?.Name ?? "District", state?.Name ?? "State", "India" };

            if (title.Equals("Total Households", StringComparison.OrdinalIgnoreCase) ||
                title.Equals("Houseless Households", StringComparison.OrdinalIgnoreCase))
            {
                return RenderSvgGroupedBarChart(
                    title,
                    geoLabels,
                    new List<ChartData>
                    {
                        new("Total", "#e6b8b7", GetHousingGeoSeries(rows, state, district, 4, "Total")),
                        new("Rural", "#c6e0b4", GetHousingGeoSeries(rows, state, district, 5, "Rural")),
                        new("Urban", "#ffe699", GetHousingGeoSeries(rows, state, district, 6, "Urban"))
                    },
                    250);
            }

            if (title.Equals("Houseless Population", StringComparison.OrdinalIgnoreCase))
            {
                return RenderSvgGroupedBarChart(
                    "Houseless Population",
                    geoLabels,
                    new List<ChartData>
                    {
                        new("Persons", "#5b9bd5", GetHousingGeoSeries(rows, state, district, 4, null)),
                        new("Male", "#ed7d31", GetHousingGeoSeries(rows, state, district, 5, null)),
                        new("Female", "#a5a5a5", GetHousingGeoSeries(rows, state, district, 6, null))
                    },
                    250);
            }

            if (title.Equals("Estimated Percentage Distribution of Population by Type of Houses", StringComparison.OrdinalIgnoreCase))
            {
                return RenderSvgGroupedBarChart(
                    "Type of Houses (%)",
                    new[] { "Kachha", "Semi-pucca", "Pucca", "Missing" },
                    new List<ChartData>
                    {
                        new(district?.Name ?? "District", "#cfd8df", GetHousingCategorySeries(rows, state?.Name, district?.Name, "Total", 5, 6, 7, 8)),
                        new(state?.Name ?? "State", "#aebdc8", GetHousingCategorySeries(rows, state?.Name, null, "Total", 5, 6, 7, 8)),
                        new("India", "#d3cbc7", GetHousingCategorySeries(rows, "India", null, "Total", 5, 6, 7, 8))
                    },
                    255);
            }

            if (title.Equals("Households by Type of Structure of Census Houses Occupied", StringComparison.OrdinalIgnoreCase))
            {
                return RenderSvgGroupedBarChart(
                    "Type of Census Houses",
                    new[] { "Permanent", "Semi-Permanent", "Temporary", "Un-classifiable" },
                    new List<ChartData>
                    {
                        new(district?.Name ?? "District", "#cfd8df", GetHousingCategorySeries(rows, state?.Name, district?.Name, "Total", 6, 7, 8, 9)),
                        new(state?.Name ?? "State", "#aebdc8", GetHousingCategorySeries(rows, state?.Name, null, "Total", 6, 7, 8, 9)),
                        new("India", "#d3cbc7", GetHousingCategorySeries(rows, "India", null, "Total", 6, 7, 8, 9))
                    },
                    255);
            }

            if (title.Equals("Households Classified by Availability of Electricity", StringComparison.OrdinalIgnoreCase))
            {
                return RenderSvgGroupedBarChart(
                    "Availability of Electricity",
                    new[] { "Avail + Latrine", "Avail + No Latrine", "No Avail + Latrine", "No Avail + No Latrine" },
                    new List<ChartData>
                    {
                        new(district?.Name ?? "District", "#cfd8df", GetHousingCategorySeries(rows, state?.Name, district?.Name, "Total", 6, 7, 8, 9)),
                        new(state?.Name ?? "State", "#aebdc8", GetHousingCategorySeries(rows, state?.Name, null, "Total", 6, 7, 8, 9)),
                        new("India", "#d3cbc7", GetHousingCategorySeries(rows, "India", null, "Total", 6, 7, 8, 9))
                    },
                    255);
            }

            if (title.Equals("House and Their Uses", StringComparison.OrdinalIgnoreCase))
                return null;

            if (title.Equals("Slum Population", StringComparison.OrdinalIgnoreCase))
            {
                var districtStateRows = rows
                    .Where(r => NormalizeWorksheetCell(r["C1"]).Equals(state?.Name, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                var districtRow = districtStateRows.FirstOrDefault(r => NormalizeWorksheetCell(r["C2"]).Equals(district?.Name, StringComparison.OrdinalIgnoreCase));
                var stateRow = districtStateRows.FirstOrDefault(r => string.IsNullOrWhiteSpace(NormalizeWorksheetCell(r["C2"])));
                var indiaRow = rows.FirstOrDefault(r => NormalizeWorksheetCell(r["C1"]).Equals("India", StringComparison.OrdinalIgnoreCase));

                return RenderSvgGroupedBarChart(
                    "Percentage of Slum Population",
                    new[] { "Persons", "Male", "Female" },
                    new List<ChartData>
                    {
                        new(district?.Name ?? "District", "#cfd8df", new[]
                        {
                            GetHousingCellDecimal(districtRow, 6),
                            GetHousingCellDecimal(districtRow, 7),
                            GetHousingCellDecimal(districtRow, 8)
                        }),
                        new(state?.Name ?? "State", "#aebdc8", new[]
                        {
                            GetHousingCellDecimal(stateRow, 6),
                            GetHousingCellDecimal(stateRow, 7),
                            GetHousingCellDecimal(stateRow, 8)
                        }),
                        new("India", "#d3cbc7", new[]
                        {
                            GetHousingCellDecimal(indiaRow, 6),
                            GetHousingCellDecimal(indiaRow, 7),
                            GetHousingCellDecimal(indiaRow, 8)
                        })
                    },
                    250);
            }

            return null;
        }

        private string? BuildCrimeChart(string title, List<JObject> rows, States? state, District? district)
        {
            if (rows.Count == 0) return null;

            var dataRows = rows.Where(r => r.Properties().Any(p => !string.IsNullOrWhiteSpace(p.Value?.ToString()))).ToList();
            if (IsNamedCrimeSheet(dataRows))
                return BuildCrimeNamedChart(title, dataRows, state, district);

            if (dataRows.Count < 2) return null;

            var headerRow = dataRows.Skip(1).FirstOrDefault();
            var districtRow = dataRows.FirstOrDefault(r =>
                NormalizeWorksheetCell(r["C1"]).Equals(state?.Name, StringComparison.OrdinalIgnoreCase) &&
                NormalizeWorksheetCell(r["C2"]).Equals(district?.Name, StringComparison.OrdinalIgnoreCase));
            if (headerRow == null || districtRow == null) return null;

            var columnKeys = GetWorksheetColumnKeys(dataRows).Where(c => !c.Equals("C1", StringComparison.OrdinalIgnoreCase) && !c.Equals("C2", StringComparison.OrdinalIgnoreCase)).ToList();
            var labels = new List<string>();
            var values = new List<decimal>();

            foreach (var column in columnKeys)
            {
                var label = NormalizeWorksheetCell(headerRow[column]);
                if (string.IsNullOrWhiteSpace(label) || label.Equals("Footnote", StringComparison.OrdinalIgnoreCase))
                    continue;

                var rawValue = NormalizeWorksheetCell(districtRow[column]);
                if (!decimal.TryParse(rawValue, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed) &&
                    !decimal.TryParse(rawValue, NumberStyles.Any, CultureInfo.CurrentCulture, out parsed))
                    continue;

                labels.Add(label);
                values.Add(parsed);
            }

            if (labels.Count == 0 || values.Count == 0) return null;

            var chartTitle = title switch
            {
                "Top 10 Highest Crimes Against Women" => "Top 10 Highest Crimes Against Women",
                "Missing Persons" => "Missing Persons",
                _ => title
            };

            return RenderSvgGroupedBarChart(
                chartTitle,
                labels.ToArray(),
                new List<ChartData>
                {
                    new(district?.Name ?? "District", "#cfc698", values.ToArray())
                },
                270);
        }

        private string? BuildCrimeNamedChart(string title, List<JObject> rows, States? state, District? district)
        {
            var districtRow = FindCrimeNamedGeoRow(rows, state?.Name, district?.Name) ?? rows.FirstOrDefault();
            if (districtRow == null) return null;

            var labels = new List<string>();
            var values = new List<decimal>();
            foreach (var header in BuildCrimeNamedHeaders(rows).Where(x => !IsCrimeGeoColumn(x) && !Matches(x, "Footnote")))
            {
                var rawValue = RowValue(districtRow, header);
                if (!decimal.TryParse((rawValue ?? "").Replace(",", ""), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed) &&
                    !decimal.TryParse((rawValue ?? "").Replace(",", ""), NumberStyles.Any, CultureInfo.CurrentCulture, out parsed))
                    continue;

                labels.Add(HeaderText(header));
                values.Add(parsed);
            }

            if (labels.Count == 0 || values.Count == 0) return null;

            var chartTitle = title switch
            {
                "Top 10 Highest Crimes Against Women" => "Top 10 Highest Crimes Against Women",
                "Missing Persons" => "Missing Persons",
                _ => title
            };

            return RenderSvgGroupedBarChart(
                chartTitle,
                labels.ToArray(),
                new List<ChartData>
                {
                    new(district?.Name ?? "District", "#cfc698", values.ToArray())
                },
                270);
        }

        private static decimal[] GetHousingGeoSeries(List<JObject> rows, States? state, District? district, int columnIndex, string? residence)
        {
            return new[]
            {
                GetHousingCellDecimal(FindHousingWorkbookRow(rows, state?.Name, district?.Name, residence), columnIndex),
                GetHousingCellDecimal(FindHousingWorkbookRow(rows, state?.Name, null, residence), columnIndex),
                GetHousingCellDecimal(FindHousingWorkbookRow(rows, "India", null, residence), columnIndex)
            };
        }

        private static decimal[] GetHousingCategorySeries(List<JObject> rows, string? stateName, string? districtName, string? residence, params int[] columnIndexes)
        {
            var row = FindHousingWorkbookRow(rows, stateName, districtName, residence);
            return columnIndexes.Select(index => GetHousingCellDecimal(row, index)).ToArray();
        }

        private static JObject? FindHousingWorkbookRow(List<JObject> rows, string? stateName, string? districtName, string? residence)
        {
            var state = (stateName ?? "").Trim();
            var district = (districtName ?? "").Trim();
            var res = (residence ?? "").Trim();

            return rows.FirstOrDefault(row =>
            {
                var c1 = NormalizeWorksheetCell(row["C1"]);
                var c2 = NormalizeWorksheetCell(row["C2"]);
                var c5 = NormalizeWorksheetCell(row["C5"]);

                var stateOk = string.IsNullOrWhiteSpace(state)
                    ? true
                    : c1.Equals(state, StringComparison.OrdinalIgnoreCase);
                var districtOk = string.IsNullOrWhiteSpace(district)
                    ? string.IsNullOrWhiteSpace(c2)
                    : c2.Equals(district, StringComparison.OrdinalIgnoreCase);
                var residenceOk = string.IsNullOrWhiteSpace(res)
                    ? true
                    : c5.Equals(res, StringComparison.OrdinalIgnoreCase);

                return stateOk && districtOk && residenceOk;
            });
        }

        private static decimal GetHousingCellDecimal(JObject? row, int zeroBasedColumnIndex)
        {
            if (row == null) return 0m;
            var token = row[$"C{zeroBasedColumnIndex + 1}"];
            var value = NormalizeWorksheetCell(token);
            return decimal.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed)
                || decimal.TryParse(value, NumberStyles.Any, CultureInfo.CurrentCulture, out parsed)
                ? parsed
                : 0m;
        }

        private void AppendInfrastructureShopsPage(StringBuilder sb, States? state, District? district, List<JObject> rows, PdfChartConfig? chartConfig = null)
        {
            if (rows.Count == 0) return;
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            var metrics = new[]
            {
                MetricSpec.Number("Total Number<br>of Census<br>Houses", new[] { "Total_Census_Houses", "Total Number of Census Houses" }),
                MetricSpec.Number("Total Number of<br>Vacant Census<br>Houses", new[] { "Vacant_Houses", "Total Number of Vacant Census Houses" }),
                MetricSpec.Number("Total Number of<br>Occupied Census<br>Houses", new[] { "Occupied_Houses", "Total Number of Occupied Census Houses" }),
                MetricSpec.Compound("Total Number of<br>Shops/Offices<br>(%)", new[] { "Shops_Offices", "Total Number of Shops Offices", "Total Number of Shops/Offices (%)", "Total Number of Shops Offices (%)" })
            };

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");
            sb.AppendLine("<h2>Occupied Houses Used as Shops/Offices</h2>");
            sb.AppendLine("<table class='pdf-table'><thead><tr><th>Residence</th><th>District</th>");
            foreach (var metric in metrics) sb.AppendLine($"<th>{metric.Title}</th>");
            sb.AppendLine("</tr></thead><tbody>");

            foreach (var residence in new[] { "Total", "Rural", "Urban" })
            {
                AppendInfrastructureGroupedRows(sb, dataRows, state, district, residence, metrics);
            }

            sb.AppendLine("</tbody></table>");

            var fallbackLabels = TryBuildGeoLabelsFromWorkbook(state, district, "01", 1, 2, 5, "Total")
                ?? new[] { district?.Name ?? "District", state?.Name ?? "State", "India" };
            var chartData = ResolveConfiguredChart(chartConfig, dataRows, state, district, fallbackLabels) ?? TryBuildInfrastructureShopsChartData(state, district) ?? new List<ChartData>
            {
                new("Total", "#e6b8b7", new[]
                {
                    MetricValue.Parse(RowValue(FindGeoRow(dataRows, state?.Name, district?.Name, "Total"), "Shops_Offices", "Total Number of Shops Offices", "Total Number of Shops/Offices (%)")).Percent ?? 0m,
                    MetricValue.Parse(RowValue(FindGeoRow(dataRows, state?.Name, null, "Total"), "Shops_Offices", "Total Number of Shops Offices", "Total Number of Shops/Offices (%)")).Percent ?? 0m,
                    MetricValue.Parse(RowValue(FindGeoRow(dataRows, "India", null, "Total"), "Shops_Offices", "Total Number of Shops Offices", "Total Number of Shops/Offices (%)")).Percent ?? 0m
                }),
                new("Rural", "#c6e0b4", new[]
                {
                    MetricValue.Parse(RowValue(FindGeoRow(dataRows, state?.Name, district?.Name, "Rural"), "Shops_Offices", "Total Number of Shops Offices", "Total Number of Shops/Offices (%)")).Percent ?? 0m,
                    MetricValue.Parse(RowValue(FindGeoRow(dataRows, state?.Name, null, "Rural"), "Shops_Offices", "Total Number of Shops Offices", "Total Number of Shops/Offices (%)")).Percent ?? 0m,
                    MetricValue.Parse(RowValue(FindGeoRow(dataRows, "India", null, "Rural"), "Shops_Offices", "Total Number of Shops Offices", "Total Number of Shops/Offices (%)")).Percent ?? 0m
                }),
                new("Urban", "#ffe699", new[]
                {
                    MetricValue.Parse(RowValue(FindGeoRow(dataRows, state?.Name, district?.Name, "Urban"), "Shops_Offices", "Total Number of Shops Offices", "Total Number of Shops/Offices (%)")).Percent ?? 0m,
                    MetricValue.Parse(RowValue(FindGeoRow(dataRows, state?.Name, null, "Urban"), "Shops_Offices", "Total Number of Shops Offices", "Total Number of Shops/Offices (%)")).Percent ?? 0m,
                    MetricValue.Parse(RowValue(FindGeoRow(dataRows, "India", null, "Urban"), "Shops_Offices", "Total Number of Shops Offices", "Total Number of Shops/Offices (%)")).Percent ?? 0m
                })
            };
            var chartLabels = ResolveChartLabels(chartConfig, dataRows, state, district, fallbackLabels);
            sb.AppendLine(RenderSvgGroupedBarChart(chartConfig?.ChartTitle ?? "Percentage of Occupied House Used as Shops/Offices", chartLabels, chartData, 270));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructureLightingPage(StringBuilder sb, States? state, District? district, List<JObject> rows, PdfChartConfig? chartConfig = null)
        {
            if (rows.Count == 0) return;
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");
            sb.AppendLine("<h2>Amenities</h2>");
            sb.AppendLine("<h2>Households by Main Source of Lighting</h2>");
            sb.AppendLine("<table class='pdf-table'><thead>");
            sb.AppendLine("<tr><th rowspan='2'>Residence</th><th rowspan='2'>District</th><th rowspan='2'>Total Number of Households</th><th colspan='6' style='text-align:center;'>Main Source of Lighting</th></tr>");
            sb.AppendLine("<tr><th>Electricity (%)</th><th>Kerosene (%)</th><th>Solar Energy (%)</th><th>Other Oil (%)</th><th>Any Other (%)</th><th>No Lighting (%)</th></tr>");
            sb.AppendLine("</thead><tbody>");

            foreach (var residence in new[] { "Total", "Rural", "Urban" })
            {
                AppendInfrastructureLightingRows(sb, dataRows, state, district, residence);
            }

            sb.AppendLine("</tbody></table>");

            var totalDistrict = FindGeoRow(dataRows, state?.Name, district?.Name, "Total");
            var chartData = ResolveConfiguredChart(chartConfig, dataRows, state, district, null) ?? TryBuildInfrastructureLightingChartData(state, district) ?? new List<ChartData>
            {
                new("Percentage", "#5b9bd5", new[]
                {
                    MetricValue.Parse(RowValue(totalDistrict, "Electricity", "Electricity (%)")).Percent ?? 0m,
                    MetricValue.Parse(RowValue(totalDistrict, "Kerosene", "Kerosene (%)")).Percent ?? 0m,
                    MetricValue.Parse(RowValue(totalDistrict, "Solar_Energy", "Solar Energy (%)", "Solar")).Percent ?? 0m,
                    MetricValue.Parse(RowValue(totalDistrict, "Other_Oil", "Other Oil (%)")).Percent ?? 0m,
                    MetricValue.Parse(RowValue(totalDistrict, "Any_Other", "Any Other (%)")).Percent ?? 0m,
                    MetricValue.Parse(RowValue(totalDistrict, "No_Lighting", "No Lighting (%)")).Percent ?? 0m
                })
            };
            var chartLabels = ResolveChartLabels(chartConfig, dataRows, state, district, new[] { "Electricity", "Kerosene", "Solar", "Other Oil", "Any Other", "No Lighting" });
            sb.AppendLine(RenderSvgGroupedBarChart(
                chartConfig?.ChartTitle ?? "Percentage of Households having Main Source of Lighting",
                chartLabels,
                chartData,
                175));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructureGroupedRows(StringBuilder sb, List<JObject> dataRows, States? state, District? district, string residence, MetricSpec[] metrics)
        {
            var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, residence);
            var stateRow = FindGeoRow(dataRows, state?.Name, null, residence);
            var indiaRow = FindGeoRow(dataRows, "India", null, residence);

            sb.AppendLine($"<tr><td rowspan='5' style='vertical-align:top;'><b>{Html(residence)}</b></td><td>{Html(district?.Name ?? "District")}</td>");
            foreach (var metric in metrics) sb.AppendLine($"<td>{Html(metric.Render(districtRow))}</td>");
            sb.AppendLine("</tr>");

            sb.AppendLine($"<tr><td>{Html(state?.Name ?? "State")}</td>");
            foreach (var metric in metrics) sb.AppendLine($"<td>{Html(metric.Render(stateRow))}</td>");
            sb.AppendLine("</tr>");

            sb.AppendLine("<tr><td>India</td>");
            foreach (var metric in metrics) sb.AppendLine($"<td>{Html(metric.Render(indiaRow))}</td>");
            sb.AppendLine("</tr>");

            sb.AppendLine("<tr><td>Rank of District in State</td>");
            foreach (var metric in metrics) sb.AppendLine($"<td>{GetRank(dataRows, residence, state?.Name, district?.Name, metric, true)}</td>");
            sb.AppendLine("</tr>");

            sb.AppendLine("<tr><td>Rank of District in India</td>");
            foreach (var metric in metrics) sb.AppendLine($"<td>{GetRank(dataRows, residence, state?.Name, district?.Name, metric, false)}</td>");
            sb.AppendLine("</tr>");
        }

        private void AppendInfrastructureLightingRows(StringBuilder sb, List<JObject> dataRows, States? state, District? district, string residence)
        {
            var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, residence);
            var stateRow = FindGeoRow(dataRows, state?.Name, null, residence);
            var indiaRow = FindGeoRow(dataRows, "India", null, residence);

            AppendInfrastructureLightingValueRow(sb, residence, district?.Name ?? "District", districtRow, true);
            AppendInfrastructureLightingValueRow(sb, null, state?.Name ?? "State", stateRow, false);
            AppendInfrastructureLightingValueRow(sb, null, "India", indiaRow, false);
            AppendInfrastructureLightingRankRow(sb, dataRows, residence, state?.Name, district?.Name, true);
            AppendInfrastructureLightingRankRow(sb, dataRows, residence, state?.Name, district?.Name, false);
        }

        private void AppendInfrastructureElectricityAvailabilityPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            if (rows.Count == 0) return;
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");
            sb.AppendLine("<h2>Estimated Percentage Distribution of Population by Availability of Electricity</h2>");
            sb.AppendLine("<table class='pdf-table'><thead>");
            sb.AppendLine("<tr><th rowspan='2'>Residence</th><th rowspan='2'>District</th><th colspan='2' style='text-align:center;'>Electricity</th></tr>");
            sb.AppendLine("<tr><th>Yes</th><th>No</th></tr>");
            sb.AppendLine("</thead><tbody>");

            foreach (var residence in new[] { "Total", "Rural", "Urban" })
            {
                var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, residence);
                var stateRow = FindGeoRow(dataRows, state?.Name, null, residence);
                var indiaRow = FindGeoRow(dataRows, "India", null, residence);

                AppendInfrastructureElectricityValueRow(sb, residence, district?.Name ?? "District", districtRow, true);
                AppendInfrastructureElectricityValueRow(sb, null, state?.Name ?? "State", stateRow, false);
                AppendInfrastructureElectricityValueRow(sb, null, "India", indiaRow, false);
            }

            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructureElectricityValueRow(StringBuilder sb, string? residence, string label, JObject? row, bool addResidence)
        {
            sb.AppendLine("<tr>");
            if (addResidence)
                sb.AppendLine($"<td rowspan='3' style='vertical-align:top;'><b>{Html(residence)}</b></td>");

            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td>{Html(GetElectricityAvailabilityValue(row, true))}</td>");
            sb.AppendLine($"<td>{Html(GetElectricityAvailabilityValue(row, false))}</td>");
            sb.AppendLine("</tr>");
        }

        private void AppendInfrastructureLightingValueRow(StringBuilder sb, string? residence, string label, JObject? row, bool addResidence)
        {
            sb.AppendLine("<tr>");
            if (addResidence)
                sb.AppendLine($"<td rowspan='5' style='vertical-align:top;'><b>{Html(residence)}</b></td>");

            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td>{Html(RowValue(row, "Total_Households", "Total Number of Households") ?? "-")}</td>");
            sb.AppendLine($"<td>{Html(GetLightingPercent(row, "Electricity", "Main Source of Lighting - Electricity (%)"))}</td>");
            sb.AppendLine($"<td>{Html(GetLightingPercent(row, "Kerosene", "Main Source of Lighting - Kerosene (%)"))}</td>");
            sb.AppendLine($"<td>{Html(GetLightingPercent(row, "Solar", "Solar_Energy", "Main Source of Lighting - Solar Energy (%)"))}</td>");
            sb.AppendLine($"<td>{Html(GetLightingPercent(row, "Other_Oil", "Main Source of Lighting - Other Oil (%)"))}</td>");
            sb.AppendLine($"<td>{Html(GetLightingPercent(row, "Any_Other", "Main Source of Lighting - Any Other (%)"))}</td>");
            sb.AppendLine($"<td>{Html(GetLightingPercent(row, "No_Lighting", "Main Source of Lighting - No Lighting (%)"))}</td>");
            sb.AppendLine("</tr>");
        }

        private void AppendInfrastructureLightingRankRow(StringBuilder sb, List<JObject> rows, string residence, string? stateName, string? districtName, bool withinState)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>Rank of District in {(withinState ? "State" : "India")}</td>");
            sb.AppendLine("<td>-</td>");
            sb.AppendLine($"<td>{GetLightingRankText(rows, residence, stateName, districtName, "Electricity", withinState)}</td>");
            sb.AppendLine($"<td>{GetLightingRankText(rows, residence, stateName, districtName, "Kerosene", withinState)}</td>");
            sb.AppendLine($"<td>{GetLightingRankText(rows, residence, stateName, districtName, "Solar", withinState)}</td>");
            sb.AppendLine($"<td>{GetLightingRankText(rows, residence, stateName, districtName, "Other_Oil", withinState)}</td>");
            sb.AppendLine($"<td>{GetLightingRankText(rows, residence, stateName, districtName, "Any_Other", withinState)}</td>");
            sb.AppendLine($"<td>{GetLightingRankText(rows, residence, stateName, districtName, "No_Lighting", withinState)}</td>");
            sb.AppendLine("</tr>");
        }

        private void AppendInfrastructureGroupedComparisonPage(
            StringBuilder sb,
            States? state,
            District? district,
            string title,
            List<JObject> rows,
            MetricSpec[] metrics,
            bool includeRanks,
            string[] residences,
            string? chartTitle,
            Func<JObject, decimal?>? chartMetric)
        {
            if (rows.Count == 0) return;
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine("<table class='pdf-table'><thead><tr><th>Residence</th><th>District</th>");
            foreach (var metric in metrics) sb.AppendLine($"<th>{Html(metric.Title)}</th>");
            sb.AppendLine("</tr></thead><tbody>");

            foreach (var residence in residences)
            {
                var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, residence);
                var stateRow = FindGeoRow(dataRows, state?.Name, null, residence);
                var indiaRow = FindGeoRow(dataRows, "India", null, residence);
                var districtName = district?.Name ?? "District";
                var stateName = state?.Name ?? "State";

                AppendGroupedGeoRow(sb, residence, districtName, districtRow, metrics, true);
                AppendGroupedGeoRow(sb, null, stateName, stateRow, metrics, false);
                AppendGroupedGeoRow(sb, null, "India", indiaRow, metrics, false);

                if (includeRanks)
                {
                    sb.AppendLine("<tr><td></td><td>Rank of District in State</td>");
                    foreach (var metric in metrics)
                    {
                        var rank = GetRank(dataRows, residence, state?.Name, district?.Name, metric, true);
                        sb.AppendLine($"<td>{RankText(rank)}</td>");
                    }
                    sb.AppendLine("</tr>");

                    sb.AppendLine("<tr><td></td><td>Rank of District in India</td>");
                    foreach (var metric in metrics)
                    {
                        var rank = GetRank(dataRows, residence, state?.Name, district?.Name, metric, false);
                        sb.AppendLine($"<td>{RankText(rank)}</td>");
                    }
                    sb.AppendLine("</tr>");
                }
            }

            sb.AppendLine("</tbody></table>");
            if (!string.IsNullOrWhiteSpace(chartTitle) && chartMetric != null)
            {
                var labels = new[] { district?.Name ?? "District", state?.Name ?? "State", "India" };
                var seriesData = residences.Select(res =>
                {
                    var color = res == "Total" ? "#e6b8b7" : res == "Rural" ? "#c6e0b4" : "#ffe699";
                    var values = new[]
                    {
                        chartMetric(FindGeoRow(dataRows, state?.Name, district?.Name, res) ?? new JObject()) ?? 0m,
                        chartMetric(FindGeoRow(dataRows, state?.Name, null, res) ?? new JObject()) ?? 0m,
                        chartMetric(FindGeoRow(dataRows, "India", null, res) ?? new JObject()) ?? 0m
                    };
                    return new ChartData(res, color, values);
                }).ToList();
                sb.AppendLine(RenderSvgGroupedBarChart(chartTitle, labels, seriesData));
            }
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructureSimpleResidencePage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, MetricSpec[] metrics, PdfChartConfig? chartConfig = null)
        {
            if (rows.Count == 0) return;
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine("<table class='pdf-table'><thead><tr><th>Residence</th><th>District</th>");
            foreach (var metric in metrics) sb.AppendLine($"<th>{Html(metric.Title)}</th>");
            sb.AppendLine("</tr></thead><tbody>");

            foreach (var residence in new[] { "Total", "Rural", "Urban" })
            {
                AppendSimpleGeoLine(sb, residence, district?.Name ?? "District", FindGeoRow(dataRows, state?.Name, district?.Name, residence), metrics);
                AppendSimpleGeoLine(sb, residence, state?.Name ?? "State", FindGeoRow(dataRows, state?.Name, null, residence), metrics);
                AppendSimpleGeoLine(sb, residence, "India", FindGeoRow(dataRows, "India", null, residence), metrics);
            }

            sb.AppendLine("</tbody></table>");
            var configuredChart = BuildSimpleResidenceChart(title, dataRows, state, district) ?? RenderConfiguredChart(chartConfig, dataRows, state, district);
            if (!string.IsNullOrWhiteSpace(configuredChart))
                sb.AppendLine(configuredChart);
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructureMetricComparisonPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, MetricSpec[] metrics, ChartSeries[]? chartSeries = null, PdfChartConfig? chartConfig = null)
        {
            if (rows.Count == 0) return;
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, null);
            var stateRow = FindGeoRow(dataRows, state?.Name, null, null);
            var indiaRow = FindGeoRow(dataRows, "India", null, null);

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine("<table class='pdf-table'><thead><tr><th>Particulars</th><th>");
            sb.AppendLine($"{Html(district?.Name ?? "District")}</th><th>{Html(state?.Name ?? "State")}</th><th>India</th><th>Rank of District in State</th><th>Rank of District in India</th></tr></thead><tbody>");

            foreach (var metric in metrics)
            {
                var districtValue = metric.Render(districtRow);
                var stateValue = metric.Render(stateRow);
                var indiaValue = metric.Render(indiaRow);
                var rankState = GetRank(dataRows, null, state?.Name, district?.Name, metric, true);
                var rankIndia = GetRank(dataRows, null, state?.Name, district?.Name, metric, false);
                sb.AppendLine($"<tr><td>{Html(metric.Title)}</td><td>{Html(districtValue)}</td><td>{Html(stateValue)}</td><td>{Html(indiaValue)}</td><td>{RankText(rankState)}</td><td>{RankText(rankIndia)}</td></tr>");
            }

            sb.AppendLine("</tbody></table>");
            var configuredChart = BuildMetricComparisonChart(title, dataRows, state, district) ?? RenderConfiguredChart(chartConfig, dataRows, state, district);
            if (!string.IsNullOrWhiteSpace(configuredChart))
                sb.AppendLine(configuredChart);
            else if (chartSeries != null && chartSeries.Length > 0)
                sb.AppendLine(RenderGeoBarChart(title, state, district, dataRows, chartSeries));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructureSanitationPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            if (rows.Count == 0) return;
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, null);
            var stateRow = FindGeoRow(dataRows, state?.Name, null, null);
            var indiaRow = FindGeoRow(dataRows, "India", null, null);

            var metrics = new (string Title, string?[] Paths)[]
            {
                ("Improved, not shared facility", new[] { "Improved_Not_Shared.Total.Percentage", "Improved_Not_Shared.Percentage", "Improved_Not_Shared" }),
                ("Flush/pour flush to piped sewer system, septic tank, or pit latrine", new[] { "Improved_Not_Shared.Flush_to_Sewer_Septic_Pit.Percentage", "Improved_Not_Shared.Flush_to_Sewer_Septic_Pit", "Flush_Sewer_Septic_Pit" }),
                ("Flush/pour flush, don't know where Pit latrine with slab", new[] { "Improved_Not_Shared.Flush_Unknown_Pit_With_Slab.Percentage", "Improved_Not_Shared.Flush_Unknown_Pit_With_Slab", "Flush_Unknown_Slab" }),
                ("Flush/pour flush, don't know", new[] { "Improved_Not_Shared.Flush_Unknown.Percentage", "Improved_Not_Shared.Flush_Unknown", "Flush_Unknown" }),
                ("Shared Facility", new[] { "Shared_Facility.Total.Percentage", "Shared_Facility.Percentage", "Shared Facility" }),
                ("Flush/Pour Flush to Piped Sewer System, Septic Tank, or pit Latrine", new[] { "Shared_Facility.Flush_to_Sewer_Septic_Pit.Percentage", "Shared_Facility.Flush_to_Sewer_Septic_Pit", "Shared_Flush" }),
                ("Flush/Pour Flush, don't know where", new[] { "Shared_Facility.Flush_Unknown.Percentage", "Shared_Facility.Flush_Unknown", "Shared_Unknown" }),
                ("Pit Latrine with Slab", new[] { "Shared_Facility.Pit_Latrine_With_Slab.Percentage", "Shared_Facility.Pit_Latrine_With_Slab", "Shared_Pit_Slab" }),
                ("Unimproved", new[] { "Unimproved.Total.Percentage", "Unimproved.Percentage", "Unimproved" }),
                ("Flush/Pour Flush not to Piped Sewer System, septic tank, or pit latrine", new[] { "Unimproved.Flush_Not_to_Sewer_Septic_Pit.Percentage", "Unimproved.Flush_Not_to_Sewer_Septic_Pit", "Unimproved_Flush_Not_Piped" }),
                ("Pit Latrine without Slab/Open Pit", new[] { "Unimproved.Pit_Latrine_Without_Slab_Open_Pit.Percentage", "Unimproved.Pit_Latrine_Without_Slab_Open_Pit", "Pit_Without_Slab" }),
                ("Dry Toilet", new[] { "Unimproved.Dry_Toilet.Percentage", "Unimproved.Dry_Toilet", "Dry_Toilet" }),
                ("Other", new[] { "Other.Percentage", "Other" }),
                ("No Facility/Uses Open Spaces/Field", new[] { "No_Facility_Open_Spaces_Field.Percentage", "No_Facility_Open_Spaces_Field", "No_Facility" })
            };

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine("<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>(2019-2021)</div>");
            sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>Particulars</th><th>");
            sb.AppendLine($"{Html(district?.Name ?? "District")}</th><th>{Html(state?.Name ?? "State")}</th><th>India</th><th>Rank of District in State</th><th>Rank of District in India</th></tr></thead><tbody>");

            foreach (var metric in metrics)
            {
                var districtValue = GetSanitationValue(districtRow, metric.Paths);
                var stateValue = GetSanitationValue(stateRow, metric.Paths);
                var indiaValue = GetSanitationValue(indiaRow, metric.Paths);
                sb.AppendLine($"<tr><td>{Html(metric.Title)}</td><td>{Html(districtValue)}</td><td>{Html(stateValue)}</td><td>{Html(indiaValue)}</td><td>-</td><td>-</td></tr>");
            }

            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructureDrinkingWaterPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, PdfChartConfig? chartConfig = null)
        {
            if (rows.Count == 0) return;
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, null);
            var stateRow = FindGeoRow(dataRows, state?.Name, null, null);
            var indiaRow = FindGeoRow(dataRows, "India", null, null);

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine("<table class='pdf-table drinking-water-table'><thead><tr><th>Particulars</th>");
            sb.AppendLine($"<th>{Html(district?.Name ?? "District")}</th><th>{Html(state?.Name ?? "State")}</th><th>India</th><th>Rank of District in State</th><th>Rank of District in India</th></tr></thead><tbody>");

            AppendDrinkingWaterValueRow(sb, "Total Households", districtRow, stateRow, indiaRow, false, isPercent: false, key: "Total_Households");
            AppendDrinkingWaterSectionRow(sb, "Tap Water");
            AppendDrinkingWaterValueRow(sb, "Treated (%)", districtRow, stateRow, indiaRow, false, true, "Tap_Treated");
            AppendDrinkingWaterValueRow(sb, "Untreated (%)", districtRow, stateRow, indiaRow, false, true, "Tap_Untreated");
            AppendDrinkingWaterValueRow(sb, "Total (%)", districtRow, stateRow, indiaRow, true, true, "Tap_Total");
            AppendDrinkingWaterSectionRow(sb, "Well");
            AppendDrinkingWaterValueRow(sb, "Covered (%)", districtRow, stateRow, indiaRow, false, true, "Well_Covered");
            AppendDrinkingWaterValueRow(sb, "Uncovered (%)", districtRow, stateRow, indiaRow, false, true, "Well_Uncovered");
            AppendDrinkingWaterValueRow(sb, "Total (%)", districtRow, stateRow, indiaRow, true, true, "Well_Total");
            AppendDrinkingWaterValueRow(sb, "Handpump (%)", districtRow, stateRow, indiaRow, false, true, "Handpump");
            AppendDrinkingWaterValueRow(sb, "Tubewell/Borehole (%)", districtRow, stateRow, indiaRow, false, true, "Tubewell_Borehole");
            AppendDrinkingWaterValueRow(sb, "Spring (%)", districtRow, stateRow, indiaRow, false, true, "Spring");
            AppendDrinkingWaterValueRow(sb, "River/Canal (%)", districtRow, stateRow, indiaRow, false, true, "River_Canal");
            AppendDrinkingWaterValueRow(sb, "Tank/Pond/Lake (%)", districtRow, stateRow, indiaRow, false, true, "Tank_Pond_Lake");
            AppendDrinkingWaterValueRow(sb, "Other Sources (%)", districtRow, stateRow, indiaRow, false, true, "Other");

            sb.AppendLine("</tbody></table>");
            var chart = BuildDrinkingWaterChart(title, district, state, dataRows);
            if (!string.IsNullOrWhiteSpace(chart))
                sb.AppendLine(chart);
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendDrinkingWaterSectionRow(StringBuilder sb, string title)
        {
            sb.AppendLine($"<tr class='group-row'><td colspan='6'><strong>{Html(title)}</strong></td></tr>");
        }

        private void AppendDrinkingWaterValueRow(StringBuilder sb, string label, JObject? districtRow, JObject? stateRow, JObject? indiaRow, bool bold, bool isPercent, string key)
        {
            var districtValue = GetWaterSourceValue(districtRow, key, isPercent);
            var stateValue = GetWaterSourceValue(stateRow, key, isPercent);
            var indiaValue = GetWaterSourceValue(indiaRow, key, isPercent);
            var rankState = GetWaterSourceRank(districtRow, stateRow, indiaRow, key, isPercent);
            var rankIndia = GetWaterSourceRank(districtRow, stateRow, indiaRow, key, isPercent);
            var openTag = bold ? "<strong>" : "";
            var closeTag = bold ? "</strong>" : "";
            sb.AppendLine($"<tr><td>{openTag}{Html(label)}{closeTag}</td><td>{openTag}{Html(districtValue)}{closeTag}</td><td>{openTag}{Html(stateValue)}{closeTag}</td><td>{openTag}{Html(indiaValue)}{closeTag}</td><td>{RankText(rankState)}</td><td>{RankText(rankIndia)}</td></tr>");
        }

        private void AppendInfrastructureAnnexurePage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            if (rows.Count == 0) return;
            var dataRows = FilterDataRows(rows).Where(x => Matches(RowValue(x, "Districts", "District"), district?.Name)).ToList();
            if (dataRows.Count == 0) return;

            foreach (var chunk in dataRows.Chunk(34))
            {
                sb.AppendLine("<section class='page'>");
                sb.AppendLine(RenderHeader("Infrastructure", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Infrastructure</div>");
                sb.AppendLine($"<h2>{Html(title)} - {Html(district?.Name)} District ({Html(state?.Name)})</h2>");
                sb.AppendLine("<table class='pdf-table'><thead><tr><th>Region</th><th>Taluk</th><th>Office Name</th><th>PIN Code</th></tr></thead><tbody>");
                foreach (var row in chunk)
                {
                    sb.AppendLine($"<tr><td>{Html(RowValue(row, "Regions", "Region"))}</td><td>{Html(RowValue(row, "Taluk"))}</td><td>{Html(RowValue(row, "Office Name", "Office_Name"))}</td><td>{Html(RowValue(row, "PIN Code", "PIN_Code"))}</td></tr>");
                }
                sb.AppendLine("</tbody></table>");
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private void AppendInfrastructureCommunicationPinPage(StringBuilder sb, States? state, District? district, string communicationTitle, List<JObject> communicationRows, string pinTitle, List<JObject> pinRows)
        {
            var communicationRow = FilterDataRows(communicationRows).FirstOrDefault(x => Matches(RowValue(x, "District", "Districts"), district?.Name));
            var pinChunk = FilterDataRows(pinRows)
                .Where(x => Matches(RowValue(x, "Districts", "District"), district?.Name))
                .Take(6)
                .ToList();

            if (communicationRow == null && pinChunk.Count == 0) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");

            if (communicationRow != null)
            {
                sb.AppendLine($"<h2>{Html(communicationTitle)}</h2>");
                sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>Particulars</th><th>");
                sb.AppendLine($"{Html(district?.Name ?? "District")}</th></tr></thead><tbody>");
                AppendSingleMetricRow(sb, "Post Offices", communicationRow, "Communication_Infrastructure.Post_Offices");
                AppendSingleMetricRow(sb, "Public Call Offices (PCO)", communicationRow, "Communication_Infrastructure.Public_Call_Offices_PCO");
                AppendSingleMetricRow(sb, "Telephones", communicationRow, "Communication_Infrastructure.Telephones");
                sb.AppendLine("</tbody></table>");
            }

            if (pinChunk.Count > 0)
            {
                sb.AppendLine($"<h2 class='subsection-title'>{Html(pinTitle)} - {Html(district?.Name)} District ({Html(state?.Name)})</h2>");
                sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>Taluk</th><th>Office Name</th><th>PIN Code</th></tr></thead><tbody>");
                foreach (var row in pinChunk)
                {
                    sb.AppendLine($"<tr><td>{Html(RowValue(row, "Taluk"))}</td><td>{Html(RowValue(row, "Office Name", "Office_Name"))}</td><td>{Html(RowValue(row, "PIN Code", "PIN_Code"))}</td></tr>");
                }
                sb.AppendLine("</tbody></table>");
            }

            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructureTourismPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            if (rows.Count == 0) return;
            var row = FilterDataRows(rows).FirstOrDefault(x => Matches(RowValue(x, "Districts", "District"), district?.Name));
            if (row == null) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            var touristPlaces = ExtractStringList(row["Major_Tourist_Places"]);
            if (touristPlaces.Count > 0)
            {
                sb.AppendLine($"<div class='note-box'>{Html(string.Join(", ", touristPlaces))}</div>");
            }
            else
            {
                sb.AppendLine($"<div class='note-box'>{Html(RowValue(row, "Major Tourist Places", "Major_Tourist_Places"))}</div>");
            }
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructureTouristVisitsPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            if (rows.Count == 0) return;
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, null);
            var stateRow = FindGeoRow(dataRows, state?.Name, null, null);
            if (districtRow == null && stateRow == null) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine("<table class='pdf-table'><thead><tr><th>District</th><th>Domestic</th><th>Foreign</th><th>Total</th></tr></thead><tbody>");
            AppendTouristVisitsLine(sb, district?.Name ?? "District", districtRow);
            AppendTouristVisitsLine(sb, state?.Name ?? "State", stateRow);
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructureTourismVisitsPage(StringBuilder sb, States? state, District? district, string tourismTitle, List<JObject> tourismRows, string visitsTitle, List<JObject> visitRows)
        {
            var tourismRow = FilterDataRows(tourismRows).FirstOrDefault(x => Matches(RowValue(x, "Districts", "District"), district?.Name));
            var visitDataRows = FilterDataRows(visitRows);
            var districtVisitRow = FindGeoRow(visitDataRows, state?.Name, district?.Name, null);
            var stateVisitRow = FindGeoRow(visitDataRows, state?.Name, null, null);
            if (tourismRow == null && districtVisitRow == null && stateVisitRow == null) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");
            sb.AppendLine($"<h2>{Html(tourismTitle)}</h2>");
            if (tourismRow != null)
            {
                var touristPlaces = ExtractStringList(tourismRow["Major_Tourist_Places"]);
                var text = touristPlaces.Count > 0
                    ? string.Join(", ", touristPlaces)
                    : (RowValue(tourismRow, "Major Tourist Places", "Major_Tourist_Places") ?? "-");
                sb.AppendLine($"<div class='note-box compact-note'>{Html(text)}</div>");
            }

            if (districtVisitRow != null || stateVisitRow != null)
            {
                sb.AppendLine($"<h2 class='subsection-title'>{Html(visitsTitle)}</h2>");
                sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>District</th><th>Domestic</th><th>Foreign</th><th>Total</th></tr></thead><tbody>");
                AppendTouristVisitsLine(sb, district?.Name ?? "District", districtVisitRow);
                AppendTouristVisitsLine(sb, state?.Name ?? "State", stateVisitRow);
                sb.AppendLine("</tbody></table>");
            }

            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructureDrainageRoadPage(StringBuilder sb, States? state, District? district, string drainageTitle, List<JObject> drainageRows, string roadTitle, List<JObject> roadRows)
        {
            var drainageDataRows = FilterDataRows(drainageRows);
            var roadDataRows = FilterDataRows(roadRows);
            if (drainageDataRows.Count == 0 && roadDataRows.Count == 0) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");

            if (drainageDataRows.Count > 0)
            {
                var metrics = new[]
                {
                    MetricSpec.Number("Total Number of Households", new[] { "Total Number of Households", "Total_Households" }),
                    MetricSpec.Compound("Closed Drainage (%)", new[] { "Closed Drainage (%)", "Closed_Drainage" }),
                    MetricSpec.Compound("Open Drainage (%)", new[] { "Open Drainage (%)", "Open_Drainage" }),
                    MetricSpec.Compound("No Drainage (%)", new[] { "No Drainage (%)", "No_Drainage" })
                };
                sb.AppendLine($"<h2>{Html(drainageTitle)}</h2>");
                sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>Residence</th><th>District</th>");
                foreach (var metric in metrics) sb.AppendLine($"<th>{Html(metric.Title)}</th>");
                sb.AppendLine("</tr></thead><tbody>");
                foreach (var residence in new[] { "Total", "Rural", "Urban" })
                {
                    AppendSimpleGeoLine(sb, residence, district?.Name ?? "District", FindGeoRow(drainageDataRows, state?.Name, district?.Name, residence), metrics);
                    AppendSimpleGeoLine(sb, residence, state?.Name ?? "State", FindGeoRow(drainageDataRows, state?.Name, null, residence), metrics);
                    AppendSimpleGeoLine(sb, residence, "India", FindGeoRow(drainageDataRows, "India", null, residence), metrics);
                }
                sb.AppendLine("</tbody></table>");
                var chart = BuildSimpleResidenceChart(drainageTitle, drainageDataRows, state, district, 285);
                if (!string.IsNullOrWhiteSpace(chart))
                    sb.AppendLine(chart);
            }

            if (roadDataRows.Count > 0)
            {
                var districtRow = FindGeoRow(roadDataRows, state?.Name, district?.Name, null);
                var stateRow = FindGeoRow(roadDataRows, state?.Name, null, null);
                sb.AppendLine($"<h2 class='subsection-title'>{Html(roadTitle)}</h2>");
                sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>District</th><th>National Highway</th><th>State Highway</th><th>Main District Roads</th><th>Other District Rural Roads</th><th>Total PWD Roads</th><th>District Panchayat</th><th>Municipal Bodies</th><th>Total Local Bodies</th></tr></thead><tbody>");
                AppendPathTableRow(sb, district?.Name ?? "District", districtRow, new[]
                {
                    "Road_Infrastructure.PWD.National_Highway|Under PWD - National Highway",
                    "Road_Infrastructure.PWD.State_Highway|Under PWD - State Highway",
                    "Road_Infrastructure.PWD.Main_District_Roads|Under PWD - Main District Roads",
                    "Road_Infrastructure.PWD.Other_District_Rural_Roads|Under PWD - Other District and Rural Roads",
                    "Road_Infrastructure.PWD.Total|Under PWD - Total",
                    "Road_Infrastructure.Local_Bodies.District_Panchayat|Under Local Bodies - District Panchayat",
                    "Road_Infrastructure.Local_Bodies.Municipal_Bodies|Under Local Bodies - Municipal Corporation/NPPP /Municipal Panchayat/Cantt.",
                    "Road_Infrastructure.Local_Bodies.Total|Under Local Bodies - Total"
                });
                if (stateRow != null)
                {
                    AppendPathTableRow(sb, state?.Name ?? "State", stateRow, new[]
                    {
                        "Road_Infrastructure.PWD.National_Highway|Under PWD - National Highway",
                        "Road_Infrastructure.PWD.State_Highway|Under PWD - State Highway",
                        "Road_Infrastructure.PWD.Main_District_Roads|Under PWD - Main District Roads",
                        "Road_Infrastructure.PWD.Other_District_Rural_Roads|Under PWD - Other District and Rural Roads",
                        "Road_Infrastructure.PWD.Total|Under PWD - Total",
                        "Road_Infrastructure.Local_Bodies.District_Panchayat|Under Local Bodies - District Panchayat",
                        "Road_Infrastructure.Local_Bodies.Municipal_Bodies|Under Local Bodies - Municipal Corporation/NPPP /Municipal Panchayat/Cantt.",
                        "Road_Infrastructure.Local_Bodies.Total|Under Local Bodies - Total"
                    });
                }
                sb.AppendLine("</tbody></table>");
            }

            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructureElectricityConsumptionVillagesPage(StringBuilder sb, States? state, District? district, List<JObject> electricityRows, List<JObject> villageRows)
        {
            var electricityDataRows = FilterDataRows(electricityRows);
            var villageDataRows = FilterDataRows(villageRows);
            if (electricityDataRows.Count == 0 && villageDataRows.Count == 0) return;

            var districtElectricityRow = FindGeoRow(electricityDataRows, state?.Name, district?.Name, null)
                ?? electricityDataRows.FirstOrDefault(x => Matches(RowValue(x, "District", "Districts"), district?.Name));
            var stateElectricityRow = FindGeoRow(electricityDataRows, state?.Name, null, null)
                ?? electricityDataRows.FirstOrDefault(x => Matches(RowValue(x, "State", "States"), state?.Name) && string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")));
            var districtVillageRow = FindGeoRow(villageDataRows, state?.Name, district?.Name, null)
                ?? villageDataRows.FirstOrDefault(x => Matches(RowValue(x, "District", "Districts"), district?.Name));
            var stateVillageRow = FindGeoRow(villageDataRows, state?.Name, null, null)
                ?? villageDataRows.FirstOrDefault(x => Matches(RowValue(x, "State", "States"), state?.Name) && string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")));

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");

            if (districtElectricityRow != null || stateElectricityRow != null)
            {
                sb.AppendLine("<h2>Consumption of Electricity by Consumer Categories</h2>");
                sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>Categories</th><th>" + Html(district?.Name ?? "District") + "</th><th>" + Html(state?.Name ?? "State") + "</th></tr></thead><tbody>");
                foreach (var metric in InfrastructureElectricityMetrics())
                    sb.AppendLine($"<tr><td>{Html(metric.Label)}</td><td>{Html(PathText(districtElectricityRow, metric.Path))}</td><td>{Html(PathText(stateElectricityRow, metric.Path))}</td></tr>");
                sb.AppendLine("</tbody></table>");
            }

            if (districtVillageRow != null || stateVillageRow != null)
            {
                sb.AppendLine("<h2 class='subsection-title'>Number of Electrified Villages</h2>");
                sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>District</th><th>Inhabited Villages<br>(2011)</th><th>Electrified Villages</th></tr></thead><tbody>");
                sb.AppendLine($"<tr><td>{Html(district?.Name ?? "District")}</td><td>{Html(PathText(districtVillageRow, "Inhabited_Villages|Inhabited Villages"))}</td><td>{Html(PathText(districtVillageRow, "Electrified_Villages|Electrified Villages"))}</td></tr>");
                if (stateVillageRow != null)
                    sb.AppendLine($"<tr><td>{Html(state?.Name ?? "State")}</td><td>{Html(PathText(stateVillageRow, "Inhabited_Villages|Inhabited Villages"))}</td><td>{Html(PathText(stateVillageRow, "Electrified_Villages|Electrified Villages"))}</td></tr>");
                sb.AppendLine($"<tr><td>Rank of District in State</td><td>{RankText(GetInfrastructureScalarRank(villageDataRows, district?.Name, state?.Name, "Inhabited_Villages", true))}</td><td>{RankText(GetInfrastructureScalarRank(villageDataRows, district?.Name, state?.Name, "Electrified_Villages", true))}</td></tr>");
                sb.AppendLine("</tbody></table>");
            }

            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructureRestHousesPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, null)
                ?? dataRows.FirstOrDefault(x => Matches(RowValue(x, "District"), district?.Name));
            var stateRow = FindGeoRow(dataRows, state?.Name, null, null)
                ?? dataRows.FirstOrDefault(x => Matches(RowValue(x, "State"), state?.Name) && string.IsNullOrWhiteSpace(RowValue(x, "District")));
            if (districtRow == null && stateRow == null) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");
            sb.AppendLine("<h2>Number of Rest Houses and Dak Bungalows by Departments</h2>");
            sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>Particulars</th><th>" + Html(district?.Name ?? "District") + "</th><th>" + Html(state?.Name ?? "State") + "</th></tr></thead><tbody>");
            foreach (var metric in InfrastructureRestHouseMetrics())
                sb.AppendLine($"<tr><td>{Html(metric.Label)}</td><td>{Html(PathText(districtRow, metric.Path))}</td><td>{Html(PathText(stateRow, metric.Path))}</td></tr>");
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static void AppendTouristVisitsLine(StringBuilder sb, string label, JObject? row)
        {
            if (row == null) return;
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td>{Html(FormatNumberValue(ResolvePathDecimal(row, "Tourism_Visits.Domestic")).ToString())}</td>");
            sb.AppendLine($"<td>{Html(FormatNumberValue(ResolvePathDecimal(row, "Tourism_Visits.Foreign")).ToString())}</td>");
            sb.AppendLine($"<td>{Html(FormatNumberValue(ResolvePathDecimal(row, "Tourism_Visits.Total")).ToString())}</td>");
            sb.AppendLine("</tr>");
        }

        private static string RenderTouristVisitsChart(string districtLabel, string stateLabel, JObject? districtRow, JObject? stateRow, int height = 390)
        {
            var labels = new[] { districtLabel, stateLabel };
            var chartData = new List<ChartData>
            {
                new("Domestic", "#5b9bd5", new[]
                {
                    ResolvePathDecimal(districtRow, "Tourism_Visits.Domestic"),
                    ResolvePathDecimal(stateRow, "Tourism_Visits.Domestic")
                }),
                new("Foreign", "#ed7d31", new[]
                {
                    ResolvePathDecimal(districtRow, "Tourism_Visits.Foreign"),
                    ResolvePathDecimal(stateRow, "Tourism_Visits.Foreign")
                })
            };

            return RenderSvgGroupedBarChart("Number of Domestic and Foreign Tourist Visits", labels, chartData, height);
        }

        private void AppendInfrastructureRoadPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;
            var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, null);
            var stateRow = FindGeoRow(dataRows, state?.Name, null, null);
            if (districtRow == null && stateRow == null) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine("<table class='pdf-table'><thead><tr><th>District</th><th>National Highway</th><th>State Highway</th><th>Main District Roads</th><th>Other District Rural Roads</th><th>Total PWD Roads</th><th>District Panchayat</th><th>Municipal Bodies</th><th>Total Local Bodies</th></tr></thead><tbody>");
            AppendPathTableRow(sb, district?.Name ?? "District", districtRow, new[]
            {
                "Road_Infrastructure.PWD.National_Highway|Under PWD - National Highway",
                "Road_Infrastructure.PWD.State_Highway|Under PWD - State Highway",
                "Road_Infrastructure.PWD.Main_District_Roads|Under PWD - Main District Roads",
                "Road_Infrastructure.PWD.Other_District_Rural_Roads|Under PWD - Other District and Rural Roads",
                "Road_Infrastructure.PWD.Total|Under PWD - Total",
                "Road_Infrastructure.Local_Bodies.District_Panchayat|Under Local Bodies - District Panchayat",
                "Road_Infrastructure.Local_Bodies.Municipal_Bodies|Under Local Bodies - Municipal Corporation/NPPP /Municipal Panchayat/Cantt.",
                "Road_Infrastructure.Local_Bodies.Total|Under Local Bodies - Total"
            });
            if (stateRow != null)
            {
                AppendPathTableRow(sb, state?.Name ?? "State", stateRow, new[]
                {
                    "Road_Infrastructure.PWD.National_Highway|Under PWD - National Highway",
                    "Road_Infrastructure.PWD.State_Highway|Under PWD - State Highway",
                    "Road_Infrastructure.PWD.Main_District_Roads|Under PWD - Main District Roads",
                    "Road_Infrastructure.PWD.Other_District_Rural_Roads|Under PWD - Other District and Rural Roads",
                    "Road_Infrastructure.PWD.Total|Under PWD - Total",
                    "Road_Infrastructure.Local_Bodies.District_Panchayat|Under Local Bodies - District Panchayat",
                    "Road_Infrastructure.Local_Bodies.Municipal_Bodies|Under Local Bodies - Municipal Corporation/NPPP /Municipal Panchayat/Cantt.",
                    "Road_Infrastructure.Local_Bodies.Total|Under Local Bodies - Total"
                });
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructureVehiclePage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;
            var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, null);
            var stateRow = FindGeoRow(dataRows, state?.Name, null, null);
            if (districtRow == null && stateRow == null) return;

            var metrics = new[]
            {
                ("Motor Cycle", "Vehicles.Non_Transport.Motorcycle_Scooter|Non-transport - M-Cycle/Scooter"),
                ("Motor Car", "Vehicles.Non_Transport.Motor_Car|Non-transport - Motor Car"),
                ("Passenger Bus", "Vehicles.Transport.Bus|Transport - Bus"),
                ("Mini Bus", "Vehicles.Transport.Omni_Bus|Transport - Omni Bus"),
                ("Truck", "Vehicles.Transport.Goods_Carrier|Transport - Goods Carrier"),
                ("Three Wheeler Delivery Van", "Vehicles.Transport.ThreeWheeler_Goods|Transport - Three Wheeler (Goods)"),
                ("Tractor", "Vehicles.Non_Transport.Agricultural_Tractor|Non-transport - Agricultural Tractor"),
                ("Tempo/Auto Rickshaw", "Vehicles.Transport.ThreeWheeler_Passenger|Transport - Three Wheeler (Passenger)")
            };

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine("<table class='pdf-table'><thead><tr><th>Categories</th><th>");
            sb.AppendLine($"{Html(district?.Name ?? "District")}</th><th>{Html(state?.Name ?? "State")}</th><th>Rank of District in State</th></tr></thead><tbody>");
            foreach (var metric in metrics)
            {
                var districtValue = ResolvePathDecimal(districtRow, metric.Item2);
                var stateValue = ResolvePathDecimal(stateRow, metric.Item2);
                sb.AppendLine($"<tr><td>{Html(metric.Item1)}</td><td>{Html(FormatNumberValue(districtValue))}</td><td>{Html(FormatNumberValue(stateValue))}</td><td>-</td></tr>");
            }
            var districtTotal = metrics.Sum(x => ResolvePathDecimal(districtRow, x.Item2));
            var stateTotal = metrics.Sum(x => ResolvePathDecimal(stateRow, x.Item2));
            sb.AppendLine($"<tr><td><strong>Total</strong></td><td><strong>{Html(FormatNumberValue(districtTotal))}</strong></td><td><strong>{Html(FormatNumberValue(stateTotal))}</strong></td><td>-</td></tr>");
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructureCommunicationPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            var row = FilterDataRows(rows).FirstOrDefault(x => Matches(RowValue(x, "District", "Districts"), district?.Name));
            if (row == null) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine("<table class='pdf-table'><thead><tr><th>Particulars</th><th>");
            sb.AppendLine($"{Html(district?.Name ?? "District")}</th></tr></thead><tbody>");
            AppendSingleMetricRow(sb, "Post Offices", row, "Communication_Infrastructure.Post_Offices");
            AppendSingleMetricRow(sb, "Public Call Offices (PCO)", row, "Communication_Infrastructure.Public_Call_Offices_PCO");
            AppendSingleMetricRow(sb, "Telephones", row, "Communication_Infrastructure.Telephones");
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructureSmallMetricPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, string[] metricTitles)
        {
            if (rows.Count == 0) return;
            var row = FilterDataRows(rows).FirstOrDefault(x => Matches(RowValue(x, "Districts", "District"), district?.Name));
            if (row == null) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine("<table class='pdf-table'><tbody>");
            foreach (var metric in metricTitles)
                sb.AppendLine($"<tr><td>{Html(metric)}</td><td>{Html(RowValue(row, metric, metric.Replace(" ", "_")))}</td></tr>");
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructureLpgPmuyPage(StringBuilder sb, States? state, District? district, string lpgTitle, List<JObject> lpgRows, string pmuyTitle, List<JObject> pmuyRows)
        {
            var lpgRow = FilterDataRows(lpgRows).FirstOrDefault(x => Matches(RowValue(x, "Districts", "District"), district?.Name));
            var pmuyDataRows = FilterDataRows(pmuyRows);
            var districtRow = FindGeoRow(pmuyDataRows, state?.Name, district?.Name, null);
            var stateRow = FindGeoRow(pmuyDataRows, state?.Name, null, null);
            var indiaRow = FindGeoRow(pmuyDataRows, "India", null, null);
            if (lpgRow == null && districtRow == null && stateRow == null && indiaRow == null) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");

            if (lpgRow != null)
            {
                sb.AppendLine($"<h2>{Html(lpgTitle)}</h2>");
                sb.AppendLine("<table class='pdf-table compact-table'><tbody>");
                foreach (var metric in new[] { "Indane Gas", "Bharat Gas", "HP Gas" })
                    sb.AppendLine($"<tr><td>{Html(metric)}</td><td>{Html(RowValue(lpgRow, metric, metric.Replace(" ", "_")))}</td></tr>");
                sb.AppendLine("</tbody></table>");
            }

            if (districtRow != null || stateRow != null || indiaRow != null)
            {
                sb.AppendLine($"<h2 class='subsection-title'>{Html(pmuyTitle)}</h2>");
                sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>District</th><th>PMUY 1</th><th>PMUY 2</th><th>Total</th><th>Rank of District in State</th><th>Rank of District in India</th></tr></thead><tbody>");
                AppendPathMetricsLine(sb, district?.Name ?? "District", districtRow, new[] { ("PMUY 1", "PMUY_LPG_Connections.PMUY_1|Connections Released under Earlier PMUY Scheme"), ("PMUY 2", "PMUY_LPG_Connections.PMUY_2|Connections Released under Ujjwala 2.0"), ("Total", "PMUY_LPG_Connections.Total|Total Connections Released under PMUY") });
                AppendPathMetricsLine(sb, state?.Name ?? "State", stateRow, new[] { ("PMUY 1", "PMUY_LPG_Connections.PMUY_1|Connections Released under Earlier PMUY Scheme"), ("PMUY 2", "PMUY_LPG_Connections.PMUY_2|Connections Released under Ujjwala 2.0"), ("Total", "PMUY_LPG_Connections.Total|Total Connections Released under PMUY") });
                AppendPathMetricsLine(sb, "India", indiaRow, new[] { ("PMUY 1", "PMUY_LPG_Connections.PMUY_1|Connections Released under Earlier PMUY Scheme"), ("PMUY 2", "PMUY_LPG_Connections.PMUY_2|Connections Released under Ujjwala 2.0"), ("Total", "PMUY_LPG_Connections.Total|Total Connections Released under PMUY") });
                sb.AppendLine("<tr><td>Rank of District in State</td><td>-</td><td>-</td><td>-</td><td>-</td><td>-</td></tr>");
                sb.AppendLine("<tr><td>Rank of District in India</td><td>-</td><td>-</td><td>-</td><td>-</td><td>-</td></tr>");
                sb.AppendLine("</tbody></table>");
            }

            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructurePmuyPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            AppendInfrastructureGeoPathPage(
                sb, state, district, title, rows,
                new[]
                {
                    ("PMUY 1", "PMUY_LPG_Connections.PMUY_1|Connections Released under Earlier PMUY Scheme"),
                    ("PMUY 2", "PMUY_LPG_Connections.PMUY_2|Connections Released under Ujjwala 2.0"),
                    ("Total", "PMUY_LPG_Connections.Total|Total Connections Released under PMUY")
                },
                includeIndia: true);
        }

        private void AppendInfrastructureSaubhagyaPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            AppendInfrastructureGeoPathPage(
                sb, state, district, title, rows,
                new[]
                {
                    ("Electrified Households", "Electrification.Electrified_Households|Electrified Households"),
                    ("Balance Unelectrified Households", "Electrification.Unelectrified_Households|Balance Unelectrified Households"),
                    ("Household Electrification (%)", "Electrification.Electrification_Percentage|Household Electrification (%age)|Household Electrification (%)")
                },
                includeIndia: true);
        }

        private void AppendInfrastructureUjalaPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, List<JObject>? chartRows)
        {
            if (rows.Count == 0) return;
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;
            var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, null);
            var stateRow = FindGeoRow(dataRows, state?.Name, null, null);
            var indiaRow = FindGeoRow(dataRows, "India", null, null);

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine("<table class='pdf-table'><thead><tr><th>District</th><th>LEDs Bulbs</th><th>Tubelights</th><th>Fans</th><th>Rank of District in State</th><th>Rank of District in India</th></tr></thead><tbody>");
            AppendUjalaRow(sb, district?.Name ?? "District", districtRow);
            AppendUjalaRow(sb, state?.Name ?? "State", stateRow);
            AppendUjalaRow(sb, "India", indiaRow);
            sb.AppendLine("<tr><td>Rank of District in State</td><td>-</td><td>-</td><td>-</td><td>-</td><td>-</td></tr>");
            sb.AppendLine("<tr><td>Rank of District in India</td><td>-</td><td>-</td><td>-</td><td>-</td><td>-</td></tr>");
            sb.AppendLine("</tbody></table>");

            var chartData = TryBuildInfrastructureUjalaChartData(state, district) ?? new List<ChartData>
            {
                new("LEDs Bulbs", "#5b9bd5", new[] { ResolvePathDecimal(districtRow, "Energy_Efficient_Devices.LED_Bulbs|LEDs Bulbs") }),
                new("Tubelights", "#ed7d31", new[] { ResolvePathDecimal(districtRow, "Energy_Efficient_Devices.Tube_Lights|Tubelights") }),
                new("Fans", "#a5a5a5", new[] { ResolvePathDecimal(districtRow, "Energy_Efficient_Devices.Fans|Fans") })
            };
            sb.AppendLine(RenderSvgGroupedBarChart("Percentage Distribution of LED Bulbs, Tubelights and Fans (UJALA)", new[] { "LEDs Bulbs", "Tubelights", "Fans" }, chartData));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructureGeoPathPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, (string Label, string Path)[] metrics, bool includeIndia)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;
            var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, null);
            var stateRow = FindGeoRow(dataRows, state?.Name, null, null);
            var indiaRow = includeIndia ? FindGeoRow(dataRows, "India", null, null) : null;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine("<table class='pdf-table'><thead><tr><th>District</th>");
            foreach (var metric in metrics) sb.AppendLine($"<th>{Html(metric.Label)}</th>");
            sb.AppendLine("<th>Rank of District in State</th><th>Rank of District in India</th></tr></thead><tbody>");
            AppendPathMetricsLine(sb, district?.Name ?? "District", districtRow, metrics);
            AppendPathMetricsLine(sb, state?.Name ?? "State", stateRow, metrics);
            if (includeIndia)
                AppendPathMetricsLine(sb, "India", indiaRow, metrics);
            sb.AppendLine($"<tr><td>Rank of District in State</td>{string.Concat(metrics.Select(_ => "<td>-</td>"))}<td>-</td><td>-</td></tr>");
            sb.AppendLine($"<tr><td>Rank of District in India</td>{string.Concat(metrics.Select(_ => "<td>-</td>"))}<td>-</td><td>-</td></tr>");
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructureDistrictStateIndiaPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, string[] metricTitles, List<JObject>? chartRows = null)
        {
            if (rows.Count == 0) return;
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;
            var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, null);
            var stateRow = FindGeoRow(dataRows, state?.Name, null, null);
            var indiaRow = FindGeoRow(dataRows, "India", null, null);

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine("<table class='pdf-table'><thead><tr><th>District</th>");
            foreach (var metric in metricTitles) sb.AppendLine($"<th>{Html(metric)}</th>");
            sb.AppendLine("</tr></thead><tbody>");
            AppendGeoMetricLine(sb, district?.Name ?? "District", districtRow, metricTitles);
            AppendGeoMetricLine(sb, state?.Name ?? "State", stateRow, metricTitles);
            AppendGeoMetricLine(sb, "India", indiaRow, metricTitles);
            sb.AppendLine("</tbody></table>");

            if (chartRows != null && chartRows.Count > 0)
            {
                var row = FilterDataRows(chartRows).FirstOrDefault(x => Matches(RowValue(x, "Districts", "District"), district?.Name));
                if (row != null)
                {
                    var chartData = new List<ChartData>
                    {
                        new(metricTitles[0], "#5b9bd5", new[] { MetricValue.Parse(RowValue(row, metricTitles[0], metricTitles[0].Replace(" ", "_"))).Best ?? 0m }),
                        new(metricTitles[1], "#ed7d31", new[] { MetricValue.Parse(RowValue(row, metricTitles[1], metricTitles[1].Replace(" ", "_"))).Best ?? 0m }),
                        new(metricTitles[2], "#a5a5a5", new[] { MetricValue.Parse(RowValue(row, metricTitles[2], metricTitles[2].Replace(" ", "_"))).Best ?? 0m })
                    };
                    sb.AppendLine(RenderSvgGroupedBarChart(title, new[] { "" }, chartData));
                }
            }

            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendInfrastructureDistrictStateIndiaRankedPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, string[] metricTitles, List<JObject>? chartRows = null)
        {
            if (rows.Count == 0) return;
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;
            var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, null);
            var stateRow = FindGeoRow(dataRows, state?.Name, null, null);
            var indiaRow = FindGeoRow(dataRows, "India", null, null);

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Infrastructure", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Infrastructure</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine("<table class='pdf-table'><thead><tr><th>District</th>");
            foreach (var metric in metricTitles) sb.AppendLine($"<th>{Html(metric)}</th>");
            sb.AppendLine("</tr></thead><tbody>");
            AppendGeoMetricLine(sb, district?.Name ?? "District", districtRow, metricTitles);
            AppendGeoMetricLine(sb, state?.Name ?? "State", stateRow, metricTitles);
            AppendGeoMetricLine(sb, "India", indiaRow, metricTitles);

            sb.AppendLine("<tr><td>Rank of District in State</td>");
            foreach (var metric in metricTitles)
                sb.AppendLine($"<td>{GetMetricTitleRank(dataRows, state?.Name, district?.Name, metric, true)}</td>");
            sb.AppendLine("</tr>");

            sb.AppendLine("<tr><td>Rank of District in India</td>");
            foreach (var metric in metricTitles)
                sb.AppendLine($"<td>{GetMetricTitleRank(dataRows, state?.Name, district?.Name, metric, false)}</td>");
            sb.AppendLine("</tr>");
            sb.AppendLine("</tbody></table>");

            if (chartRows != null && chartRows.Count > 0)
            {
                var row = FilterDataRows(chartRows).FirstOrDefault(x => Matches(RowValue(x, "Districts", "District"), district?.Name));
                if (row != null)
                {
                    var chartData = TryBuildInfrastructureUjalaChartData(state, district) ?? new List<ChartData>
                    {
                        new(metricTitles[0], "#5b9bd5", new[] { MetricValue.Parse(RowValue(row, metricTitles[0], metricTitles[0].Replace(" ", "_"))).Best ?? 0m }),
                        new(metricTitles[1], "#ed7d31", new[] { MetricValue.Parse(RowValue(row, metricTitles[1], metricTitles[1].Replace(" ", "_"))).Best ?? 0m }),
                        new(metricTitles[2], "#a5a5a5", new[] { MetricValue.Parse(RowValue(row, metricTitles[2], metricTitles[2].Replace(" ", "_"))).Best ?? 0m })
                    };
                    sb.AppendLine(RenderSvgGroupedBarChart("Percentage Distribution of LED Bulbs, Tubelights and Fans (UJALA)", new[] { "LEDs Bulbs", "Tubelights", "Fans" }, chartData));
                }
            }

            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static List<JObject> FilterDataRows(List<JObject> rows)
        {
            return rows.Where(x =>
                !string.IsNullOrWhiteSpace(RowValue(x, "State", "States")) ||
                !string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts"))).ToList();
        }

        private static JObject? FindGeoRow(List<JObject> rows, string? stateName, string? districtName, string? residence)
        {
            return rows.FirstOrDefault(x =>
                (string.IsNullOrWhiteSpace(stateName) || Matches(RowValue(x, "State", "States"), stateName)) &&
                (districtName == null ? string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")) : Matches(RowValue(x, "District", "Districts"), districtName)) &&
                (string.IsNullOrWhiteSpace(residence) || Matches(RowValue(x, "Residence"), residence)));
        }

        private static int? GetMetricTitleRank(List<JObject> rows, string? stateName, string? districtName, string metricTitle, bool withinState)
        {
            var districtRow = FindGeoRow(rows, stateName, districtName, null);
            if (districtRow == null) return null;

            decimal Selected(JObject row)
            {
                return MetricValue.Parse(RowValue(row, metricTitle, metricTitle.Replace(" ", "_"))).Best ?? 0m;
            }

            var target = Selected(districtRow);
            if (target <= 0) return null;
            var filtered = rows.Where(x => !string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")));
            if (withinState && !string.IsNullOrWhiteSpace(stateName))
                filtered = filtered.Where(x => Matches(RowValue(x, "State", "States"), stateName));

            var ranked = filtered.Select(Selected).Where(v => v > 0).ToList();
            if (ranked.Count < 2) return null;
            return ranked.Count(v => v > target) + 1;
        }

        private static string GetLightingPercent(JObject? row, params string[] keys)
        {
            if (row == null) return "-";

            foreach (var key in keys)
            {
                var direct = MetricValue.Parse(RowValue(row, key, $"{key} (%)")).Percent;
                if (direct.HasValue) return direct.Value.ToString("0.##");

                var lighting = FindNestedObject(row, "Lighting");
                if (lighting != null)
                {
                    var metric = FindNestedObject(lighting, key);
                    if (metric != null)
                    {
                        var nestedPercent = FirstJsonValue(metric, "Percentage", "Percent");
                        if (!string.IsNullOrWhiteSpace(nestedPercent))
                            return nestedPercent;
                    }
                }
            }

            return "-";
        }

        private static string GetElectricityAvailabilityValue(JObject? row, bool yes)
        {
            if (row == null) return "-";

            var direct = RowValue(row, yes ? "Yes" : "No", yes ? "Electricity_Yes" : "Electricity_No", yes ? "Electricity" : "Electricity_2");
            if (!string.IsNullOrWhiteSpace(direct))
                return direct!;

            var electricity = FindNestedObject(row, "Electricity");
            if (electricity != null)
            {
                var value = RowValue(electricity, yes ? "Yes" : "No", yes ? "Yes_Percentage" : "No_Percentage");
                if (!string.IsNullOrWhiteSpace(value))
                    return value!;
            }

            return "-";
        }

        private static string GetWaterSourceValue(JObject? row, string key, bool isPercent)
        {
            if (row == null) return "-";
            if (string.Equals(key, "Total_Households", StringComparison.OrdinalIgnoreCase))
                return RowValue(row, "Total_Households", "Total Number of Households") ?? "-";

            var waterSource = FindNestedObject(row, "Water_Source", "WaterSource");
            var metric = FindNestedObject(waterSource, key);
            if (metric == null)
            {
                var direct = RowValue(row, GetWaterSourceAliases(key));
                if (string.IsNullOrWhiteSpace(direct))
                    return "-";

                var parsed = MetricValue.Parse(direct);
                if (isPercent && parsed.Percent.HasValue)
                    return parsed.Percent.Value.ToString("0.##");

                return isPercent
                    ? (parsed.Best?.ToString("0.##") ?? direct)
                    : (parsed.Number?.ToString("0.##") ?? parsed.Best?.ToString("0.##") ?? direct);
            }

            var raw = FirstJsonValue(metric, isPercent ? "Percentage" : "Number");
            return string.IsNullOrWhiteSpace(raw) ? "-" : raw!;
        }

        private static string[] GetWaterSourceAliases(string key)
        {
            return NormalizeKey(key) switch
            {
                "taptreated" => new[] { key, "Tap Water from Treated Source (%)" },
                "tapuntreated" => new[] { key, "Tap water from Untreated Source (%)" },
                "taptotal" => new[] { key, "Total Tap (%)" },
                "wellcovered" => new[] { key, "Covered Well (%)" },
                "welluncovered" => new[] { key, "Un-covered Well (%)", "Uncovered Well (%)" },
                "welltotal" => new[] { key, "Total Well (%)" },
                "handpump" => new[] { key, "Handpump (%)" },
                "tubewellborehole" => new[] { key, "Tubewell/Borehole (%)" },
                "spring" => new[] { key, "Spring (%)" },
                "rivercanal" => new[] { key, "River/Canal (%)" },
                "tankpondlake" => new[] { key, "Tank/ Pond/ Lake (%)", "Tank/Pond/Lake (%)" },
                "other" => new[] { key, "Other Sources (%)" },
                _ => new[] { key }
            };
        }

        private static int? GetWaterSourceRank(JObject? districtRow, JObject? stateRow, JObject? indiaRow, string key, bool isPercent)
        {
            return null;
        }

        private string? BuildDrinkingWaterChart(string title, District? district, States? state, List<JObject> rows)
        {
            decimal[] GeoValues(string? residence, string key)
            {
                return new[]
                {
                    GetWaterSourcePercent(FindGeoRow(rows, state?.Name, district?.Name, residence), key),
                    GetWaterSourcePercent(FindGeoRow(rows, state?.Name, null, residence), key),
                    GetWaterSourcePercent(FindGeoRow(rows, "India", null, residence), key)
                };
            }

            var labels = new[] { district?.Name ?? "District", state?.Name ?? "State", "India" };

            if (title.Contains("Total", StringComparison.OrdinalIgnoreCase))
            {
                return RenderSvgGroupedBarChart(
                    "Percentage of Households using Tap as Main Source of Drinking Water",
                    labels,
                    new List<ChartData>
                    {
                        new("Percentage", "#d89a94", new[]
                        {
                            GetWaterSourcePercent(FindGeoRow(rows, state?.Name, district?.Name, null), "Tap_Total"),
                            GetWaterSourcePercent(FindGeoRow(rows, state?.Name, null, null), "Tap_Total"),
                            GetWaterSourcePercent(FindGeoRow(rows, "India", null, null), "Tap_Total")
                        })
                    },
                    240);
            }

            if (title.Contains("Rural", StringComparison.OrdinalIgnoreCase))
            {
                return RenderSvgGroupedBarChart(
                    "Percentage of Households by Main Source of Drinking Water - Rural",
                    labels,
                    new List<ChartData>
                    {
                        new("Handpump", "#5b9bd5", new[]
                        {
                            GetWaterSourcePercent(FindGeoRow(rows, state?.Name, district?.Name, null), "Handpump"),
                            GetWaterSourcePercent(FindGeoRow(rows, state?.Name, null, null), "Handpump"),
                            GetWaterSourcePercent(FindGeoRow(rows, "India", null, null), "Handpump")
                        }),
                        new("Tubewell/Borehole", "#ed7d31", new[]
                        {
                            GetWaterSourcePercent(FindGeoRow(rows, state?.Name, district?.Name, null), "Tubewell_Borehole"),
                            GetWaterSourcePercent(FindGeoRow(rows, state?.Name, null, null), "Tubewell_Borehole"),
                            GetWaterSourcePercent(FindGeoRow(rows, "India", null, null), "Tubewell_Borehole")
                        })
                    },
                    230);
            }

            if (title.Contains("Urban", StringComparison.OrdinalIgnoreCase))
            {
                return RenderSvgGroupedBarChart(
                    "Percentage of Households by Main Source of Drinking Water - Urban",
                    labels,
                    new List<ChartData>
                    {
                        new("Spring", "#5b9bd5", new[]
                        {
                            GetWaterSourcePercent(FindGeoRow(rows, state?.Name, district?.Name, null), "Spring"),
                            GetWaterSourcePercent(FindGeoRow(rows, state?.Name, null, null), "Spring"),
                            GetWaterSourcePercent(FindGeoRow(rows, "India", null, null), "Spring")
                        }),
                        new("River/Canal", "#ed7d31", new[]
                        {
                            GetWaterSourcePercent(FindGeoRow(rows, state?.Name, district?.Name, null), "River_Canal"),
                            GetWaterSourcePercent(FindGeoRow(rows, state?.Name, null, null), "River_Canal"),
                            GetWaterSourcePercent(FindGeoRow(rows, "India", null, null), "River_Canal")
                        }),
                        new("Tank/Pond/Lake", "#a5a5a5", new[]
                        {
                            GetWaterSourcePercent(FindGeoRow(rows, state?.Name, district?.Name, null), "Tank_Pond_Lake"),
                            GetWaterSourcePercent(FindGeoRow(rows, state?.Name, null, null), "Tank_Pond_Lake"),
                            GetWaterSourcePercent(FindGeoRow(rows, "India", null, null), "Tank_Pond_Lake")
                        })
                    },
                    230);
            }

            return null;
        }

        private static decimal GetWaterSourcePercent(JObject? row, string key)
        {
            if (row == null) return 0m;
            var waterSource = FindNestedObject(row, "Water_Source", "WaterSource");
            var metric = FindNestedObject(waterSource, key);
            if (metric == null)
            {
                var direct = RowValue(row, GetWaterSourceAliases(key));
                var parsedDirect = MetricValue.Parse(direct);
                return parsedDirect.Percent ?? parsedDirect.Best ?? 0m;
            }
            var raw = FirstJsonValue(metric, "Percentage");
            return decimal.TryParse(raw, out var parsed) ? parsed : 0m;
        }

        private static string GetLightingRankText(List<JObject> rows, string residence, string? stateName, string? districtName, string key, bool withinState)
        {
            return "-";
        }

        private static decimal? GetLightingNumericValue(JObject? row, string key)
        {
            if (row == null) return null;

            var direct = MetricValue.Parse(RowValue(row, key, $"{key} (%)")).Percent;
            if (direct.HasValue) return direct.Value;

            var lighting = FindNestedObject(row, "Lighting");
            if (lighting == null) return null;

            var metric = FindNestedObject(lighting, key);
            if (metric == null) return null;

            var nestedPercent = FirstJsonValue(metric, "Percentage", "Percent");
            if (decimal.TryParse(nestedPercent, out var parsed))
                return parsed;

            return null;
        }

        private static bool Matches(string? actual, string? expected)
        {
            return string.Equals(NormalizeCompare(actual), NormalizeCompare(expected), StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeCompare(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            var normalized = value.Replace("\r", " ").Replace("\n", " ").Replace("_", " ").Trim();
            normalized = System.Text.RegularExpressions.Regex.Replace(normalized, @"\s+", " ");
            return normalized;
        }

        private string? ResolveDataExcelPath(string fileName)
        {
            var candidates = new[]
            {
                Path.Combine(_environment.ContentRootPath, "Data", "excel", fileName),
                Path.Combine(_environment.ContentRootPath, "..", "Data", "excel", fileName),
                Path.Combine(Directory.GetCurrentDirectory(), "Data", "excel", fileName),
                Path.Combine(Directory.GetCurrentDirectory(), "..", "Data", "excel", fileName)
            };

            return candidates
                .Select(Path.GetFullPath)
                .FirstOrDefault(File.Exists);
        }

        private string? ResolveWorkbookJsonPath(string fileName)
        {
            var candidates = new[]
            {
                Path.Combine(_environment.ContentRootPath, "Data", fileName),
                Path.Combine(_environment.ContentRootPath, "..", "Data", fileName),
                Path.Combine(Directory.GetCurrentDirectory(), "Data", fileName),
                Path.Combine(Directory.GetCurrentDirectory(), "..", "Data", fileName)
            };

            return candidates
                .Select(Path.GetFullPath)
                .FirstOrDefault(File.Exists);
        }

        private List<ChartData>? TryBuildInfrastructureShopsChartData(States? state, District? district)
        {
            var path = ResolveDataExcelPath("07. Infrastructure.xlsx");
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            using var workbook = new XLWorkbook(path);
            var ws = workbook.Worksheet("01");
            var result = new Dictionary<string, decimal[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["Total"] = new decimal[3],
                ["Rural"] = new decimal[3],
                ["Urban"] = new decimal[3]
            };

            for (var row = 3; row <= ws.LastRowUsed().RowNumber(); row++)
            {
                var stateVal = ws.Cell(row, 1).GetString().Trim();
                var districtVal = ws.Cell(row, 2).GetString().Trim();
                var residence = ws.Cell(row, 5).GetString().Trim();
                if (!result.ContainsKey(residence)) continue;

                var parsed = MetricValue.Parse(ws.Cell(row, 9).GetString()).Percent ?? 0m;
                if (Matches(districtVal, district?.Name))
                    result[residence][0] = parsed;
                else if (string.IsNullOrWhiteSpace(districtVal) && Matches(stateVal, state?.Name))
                    result[residence][1] = parsed;
                else if (string.IsNullOrWhiteSpace(districtVal) && Matches(stateVal, "India"))
                    result[residence][2] = parsed;
            }

            return new List<ChartData>
            {
                new("Total", "#e6b8b7", result["Total"]),
                new("Rural", "#c6e0b4", result["Rural"]),
                new("Urban", "#ffe699", result["Urban"])
            };
        }

        private string[]? TryBuildGeoLabelsFromWorkbook(States? state, District? district, string sheetName, int stateCol, int districtCol, int residenceCol, string residenceValue)
        {
            var path = ResolveDataExcelPath("07. Infrastructure.xlsx");
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            using var workbook = new XLWorkbook(path);
            var ws = workbook.Worksheet(sheetName);

            string? districtLabel = null;
            string? stateLabel = null;
            string indiaLabel = "India";

            for (var row = 1; row <= ws.LastRowUsed().RowNumber(); row++)
            {
                var stateVal = ws.Cell(row, stateCol).GetString().Trim();
                var districtVal = ws.Cell(row, districtCol).GetString().Trim();
                var residence = ws.Cell(row, residenceCol).GetString().Trim();

                if (!Matches(residence, residenceValue))
                    continue;

                if (Matches(districtVal, district?.Name))
                {
                    districtLabel = districtVal;
                    stateLabel ??= stateVal;
                }
                else if (string.IsNullOrWhiteSpace(districtVal) && Matches(stateVal, state?.Name))
                {
                    stateLabel = stateVal;
                }
                else if (string.IsNullOrWhiteSpace(districtVal) && Matches(stateVal, "India"))
                {
                    indiaLabel = stateVal;
                }
            }

            if (string.IsNullOrWhiteSpace(districtLabel) && string.IsNullOrWhiteSpace(stateLabel))
                return null;

            return new[]
            {
                districtLabel ?? district?.Name ?? "District",
                stateLabel ?? state?.Name ?? "State",
                indiaLabel
            };
        }

        private List<ChartData>? TryBuildInfrastructureLightingChartData(States? state, District? district)
        {
            var path = ResolveDataExcelPath("07. Infrastructure.xlsx");
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            using var workbook = new XLWorkbook(path);
            var ws = workbook.Worksheet("02");

            for (var row = 5; row <= ws.LastRowUsed().RowNumber(); row++)
            {
                if (!Matches(ws.Cell(row, 2).GetString(), district?.Name) || !Matches(ws.Cell(row, 5).GetString(), "Total"))
                    continue;

                return new List<ChartData>
                {
                    new("Percentage", "#5b9bd5", new[]
                    {
                        MetricValue.Parse(ws.Cell(row, 7).GetString()).Percent ?? 0m,
                        MetricValue.Parse(ws.Cell(row, 8).GetString()).Percent ?? 0m,
                        MetricValue.Parse(ws.Cell(row, 9).GetString()).Percent ?? 0m,
                        MetricValue.Parse(ws.Cell(row, 10).GetString()).Percent ?? 0m,
                        MetricValue.Parse(ws.Cell(row, 11).GetString()).Percent ?? 0m,
                        MetricValue.Parse(ws.Cell(row, 12).GetString()).Percent ?? 0m
                    })
                };
            }

            return null;
        }

        private List<ChartData>? TryBuildInfrastructureUjalaChartData(States? state, District? district)
        {
            var path = ResolveDataExcelPath("07. Infrastructure.xlsx");
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            using var workbook = new XLWorkbook(path);
            var ws = workbook.Worksheet("18_Graph");

            for (var row = 3; row <= ws.LastRowUsed().RowNumber(); row++)
            {
                if (!Matches(ws.Cell(row, 2).GetString(), district?.Name))
                    continue;

                return new List<ChartData>
                {
                    new("LEDs Bulbs", "#5b9bd5", new[] { MetricValue.Parse(ws.Cell(row, 5).GetString()).Best ?? 0m }),
                    new("Tubelights", "#ed7d31", new[] { MetricValue.Parse(ws.Cell(row, 6).GetString()).Best ?? 0m }),
                    new("Fans", "#a5a5a5", new[] { MetricValue.Parse(ws.Cell(row, 7).GetString()).Best ?? 0m })
                };
            }

            return null;
        }

        private static string? RowValue(JObject? row, params string[] aliases)
        {
            if (row == null) return null;
            foreach (var alias in aliases)
            {
                var normalizedAlias = NormalizeKey(alias);
                if (normalizedAlias == "district" || normalizedAlias == "districts")
                {
                    var districtTypo = row.Properties().FirstOrDefault(prop => NormalizeKey(prop.Name) == "districs");
                    if (districtTypo != null)
                        return districtTypo.Value?.ToString();
                }

                foreach (var prop in row.Properties())
                {
                    if (NormalizeKey(prop.Name) == normalizedAlias)
                    {
                        if (prop.Value is JObject objValue)
                        {
                            var number = FirstJsonValue(objValue, "Number", "Nos", "Count", "Value");
                            var percent = FirstJsonValue(objValue, "Percentage", "Percent");
                            if (!string.IsNullOrWhiteSpace(number) && !string.IsNullOrWhiteSpace(percent))
                                return $"{number} ({percent})";
                            if (!string.IsNullOrWhiteSpace(number))
                                return number;
                            if (!string.IsNullOrWhiteSpace(percent))
                                return percent;
                        }
                        return prop.Value?.ToString();
                    }
                }

                if (IsSafeFuzzyAlias(normalizedAlias))
                {
                    var fuzzy = row.Properties().FirstOrDefault(prop =>
                    {
                        var normalizedProperty = NormalizeKey(prop.Name);
                        return normalizedProperty.EndsWith(normalizedAlias, StringComparison.OrdinalIgnoreCase) ||
                               normalizedProperty.Contains(normalizedAlias, StringComparison.OrdinalIgnoreCase);
                    });

                    if (fuzzy != null)
                        return fuzzy.Value?.ToString();
                }

                var recursive = FindValueRecursive(row, normalizedAlias);
                if (!string.IsNullOrWhiteSpace(recursive))
                    return recursive;
            }
            return null;
        }

        private static JObject? FindNestedObject(JObject? obj, params string[] aliases)
        {
            if (obj == null) return null;
            foreach (var alias in aliases)
            {
                var normalizedAlias = NormalizeKey(alias);
                foreach (var prop in obj.Properties())
                {
                    if (NormalizeKey(prop.Name) == normalizedAlias && prop.Value is JObject nested)
                        return nested;
                }
            }

            return null;
        }

        private static string? FirstJsonValue(JObject obj, params string[] names)
        {
            foreach (var name in names)
            {
                var normalized = NormalizeKey(name);
                foreach (var prop in obj.Properties())
                {
                    if (NormalizeKey(prop.Name) == normalized)
                        return prop.Value?.ToString();
                }
            }

            return null;
        }

        private static List<string> ExtractStringList(JToken? token)
        {
            if (token is JArray arr)
                return arr.Select(x => x?.ToString())
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x!)
                    .ToList();

            return new List<string>();
        }

        private static string? FindValueRecursive(JToken? token, string normalizedAlias)
        {
            if (token is not JObject obj) return null;

            foreach (var prop in obj.Properties())
            {
                if (NormalizeKey(prop.Name) == normalizedAlias)
                {
                    if (prop.Value is JObject nestedObj)
                    {
                        var number = FirstJsonValue(nestedObj, "Number", "Nos", "Count", "Value");
                        var percent = FirstJsonValue(nestedObj, "Percentage", "Percent", "Yes_Percentage", "No_Percentage");
                        if (!string.IsNullOrWhiteSpace(number) && !string.IsNullOrWhiteSpace(percent))
                            return $"{number} ({percent})";
                        if (!string.IsNullOrWhiteSpace(number))
                            return number;
                        if (!string.IsNullOrWhiteSpace(percent))
                            return percent;
                    }

                    return prop.Value?.ToString();
                }

                if (prop.Value is JObject childObj)
                {
                    var nested = FindValueRecursive(childObj, normalizedAlias);
                    if (!string.IsNullOrWhiteSpace(nested))
                        return nested;
                }
                else if (prop.Value is JArray arr)
                {
                    foreach (var item in arr)
                    {
                        var nested = FindValueRecursive(item, normalizedAlias);
                        if (!string.IsNullOrWhiteSpace(nested))
                            return nested;
                    }
                }
            }

            return null;
        }

        private static bool IsSafeFuzzyAlias(string normalizedAlias)
        {
            if (normalizedAlias.Length < 6)
                return false;

            return normalizedAlias is not ("district" or "districts" or "state" or "states" or "year" or "unit" or "total" or "other" or "footnote");
        }

        private static string RankText(int? rank) => rank.HasValue ? rank.Value.ToString() : "-";

        private string? BuildSimpleResidenceChart(string title, List<JObject> rows, States? state, District? district, int height = 390)
        {
            if (title.Contains("Fuel used for Cooking", StringComparison.OrdinalIgnoreCase))
            {
                return RenderSvgGroupedBarChart(
                    "Percentage of Households using Firewood, Crop Residue and Cowdung Cake as Fuel for Cooking",
                    new[] { "Fire Wood", "Crop Residue", "Cowdung Cake" },
                    new List<ChartData>
                    {
                        new("Total", "#d89a94", GetPathSeries(rows, "India", null, "Total", "Cooking_Fuel.Firewood.Percentage", "Cooking_Fuel.Crop_Residue.Percentage", "Cooking_Fuel.Cowdung_Cake.Percentage")),
                        new("Rural", "#9fbc7b", GetPathSeries(rows, "India", null, "Rural", "Cooking_Fuel.Firewood.Percentage", "Cooking_Fuel.Crop_Residue.Percentage", "Cooking_Fuel.Cowdung_Cake.Percentage")),
                        new("Urban", "#e5c97a", GetPathSeries(rows, "India", null, "Urban", "Cooking_Fuel.Firewood.Percentage", "Cooking_Fuel.Crop_Residue.Percentage", "Cooking_Fuel.Cowdung_Cake.Percentage"))
                    });
            }

            if (title.Contains("Availability of Bathing Facility", StringComparison.OrdinalIgnoreCase))
            {
                var districtRow = FindGeoRow(rows, state?.Name, district?.Name, "Total");
                return RenderSvgGroupedBarChart(
                    "Percentage of Households by Availability of Bathing Facility within the Premises",
                    new[] { "Bathroom", "Enclosure without Roof", "Total", "No" },
                    new List<ChartData>
                    {
                        new(district?.Name ?? "District", "#5b9bd5", new[]
                        {
                            ResolvePathDecimal(districtRow, "Bathing_Facility.Within_Premises.Bathroom", "Percentage"),
                            ResolvePathDecimal(districtRow, "Bathing_Facility.Within_Premises.Enclosure_Without_Roof", "Percentage"),
                            ResolvePathDecimal(districtRow, "Bathing_Facility.Within_Premises.Total", "Percentage"),
                            ResolvePathDecimal(districtRow, "Bathing_Facility.No_Facility", "Percentage")
                        })
                    });
            }

            if (title.Contains("Drainage Connectivity", StringComparison.OrdinalIgnoreCase))
            {
                return RenderSvgGroupedBarChart(
                    "Percentage of Households by Type of Drainage Connectivity for Waste Water Outlet",
                    new[] { "Closed Drainage", "Open Drainage", "No Drainage" },
                    new List<ChartData>
                    {
                        new(district?.Name ?? "District", "#cfd8df", GetPathSeries(rows, state?.Name, district?.Name, "Total", "Waste_Water_Outlet.Closed_Drainage.Percentage", "Waste_Water_Outlet.Open_Drainage.Percentage", "Waste_Water_Outlet.No_Drainage.Percentage")),
                        new(state?.Name ?? "State", "#aebdc8", GetPathSeries(rows, state?.Name, null, "Total", "Waste_Water_Outlet.Closed_Drainage.Percentage", "Waste_Water_Outlet.Open_Drainage.Percentage", "Waste_Water_Outlet.No_Drainage.Percentage")),
                        new("India", "#d3cbc7", GetPathSeries(rows, "India", null, "Total", "Waste_Water_Outlet.Closed_Drainage.Percentage", "Waste_Water_Outlet.Open_Drainage.Percentage", "Waste_Water_Outlet.No_Drainage.Percentage"))
                    },
                    height);
            }

            return null;
        }

        private string? BuildMetricComparisonChart(string title, List<JObject> rows, States? state, District? district)
        {
            if (title.Contains("Latrine Facility", StringComparison.OrdinalIgnoreCase))
            {
                var districtRow = FindGeoRow(rows, state?.Name, district?.Name, null);
                return RenderSvgGroupedBarChart(
                    "Percentage of Households having Latrine Facility within the Premises",
                    new[] { "Piped Sewer", "Septic Tank", "Other System", "Pit with Slab", "Pit Open", "Open Drain" },
                    new List<ChartData>
                    {
                        new(district?.Name ?? "District", "#5b9bd5", new[]
                        {
                            ResolvePathDecimal(districtRow, "Latrine_Facility.Within_Premises.Flush_Pour_Flush.Piped_Sewer_System", "Percentage"),
                            ResolvePathDecimal(districtRow, "Latrine_Facility.Within_Premises.Flush_Pour_Flush.Septic_Tank", "Percentage"),
                            ResolvePathDecimal(districtRow, "Latrine_Facility.Within_Premises.Flush_Pour_Flush.Other_System", "Percentage"),
                            ResolvePathDecimal(districtRow, "Latrine_Facility.Within_Premises.Pit_Latrine.With_Slab", "Percentage"),
                            ResolvePathDecimal(districtRow, "Latrine_Facility.Within_Premises.Pit_Latrine.Without_Slab_Open_Pit", "Percentage"),
                            ResolvePathDecimal(districtRow, "Latrine_Facility.Within_Premises.Other_Types.Night_Soil_Open_Drain", "Percentage")
                        })
                    });
            }

            return null;
        }

        private static decimal[] GetPathSeries(List<JObject> rows, string? stateName, string? districtName, string? residence, params string[] paths)
        {
            var row = FindGeoRow(rows, stateName, districtName, residence);
            return paths.Select(path => ResolvePathDecimal(row, path, "Percentage")).ToArray();
        }

        private static decimal? TryGetDerivedPercent(JObject? row, string title)
        {
            if (row == null) return null;

            if (title.Contains("Total Tap", StringComparison.OrdinalIgnoreCase))
            {
                var treated = MetricValue.Parse(RowValue(row, "Tap Water from Treated Source (%)", "Tap_Treated")).Percent;
                var untreated = MetricValue.Parse(RowValue(row, "Tap water from Untreated Source (%)", "Tap_Untreated")).Percent;
                if (treated.HasValue || untreated.HasValue)
                    return (treated ?? 0m) + (untreated ?? 0m);
            }

            if (title.Contains("Total Well", StringComparison.OrdinalIgnoreCase))
            {
                var covered = MetricValue.Parse(RowValue(row, "Covered Well (%)", "Covered_Well")).Percent;
                var uncovered = MetricValue.Parse(RowValue(row, "Un-covered Well (%)", "Uncovered_Well")).Percent;
                if (covered.HasValue || uncovered.HasValue)
                    return (covered ?? 0m) + (uncovered ?? 0m);
            }

            return null;
        }

        private static string NormalizeKey(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            var chars = value.Where(char.IsLetterOrDigit).ToArray();
            return new string(chars).ToLowerInvariant();
        }

        private static string FormatNumberValue(decimal value)
        {
            return value % 1 == 0 ? value.ToString("0") : value.ToString("0.##");
        }

        private static (string Label, string Path)[] InfrastructureElectricityMetrics()
        {
            return new[]
            {
                ("Domestic Heat Small Power Lights and Fans", "Electricity_Consumption.Domestic"),
                ("Commercial Heat", "Electricity_Consumption.Commercial"),
                ("Industrial Power", "Electricity_Consumption.Industries"),
                ("Public Lighting", "Electricity_Consumption.Public_Lighting"),
                ("Rail", "Electricity_Consumption.Traction_Railways"),
                ("Agricultural", "Electricity_Consumption.Agriculture"),
                ("Public Water Works and Sewerage Pumping", "Electricity_Consumption.Public_Water_Works"),
                ("Miscellaneous", "Electricity_Consumption.Miscellaneous"),
                ("Total Consumption", "Electricity_Consumption.Total"),
                ("Number of Consumers", "Electricity_Consumption.Number_of_Consumers")
            };
        }

        private static (string Label, string Path)[] InfrastructureRestHouseMetrics()
        {
            return new[]
            {
                ("Rest Houses", "Rest_Houses.Total"),
                ("- Public Works Department", "Rest_Houses.Public_Works_Department"),
                ("- Irrigation Department", "Rest_Houses.Irrigation_Department"),
                ("- Forest Department", "Rest_Houses.Forest_Department"),
                ("- Zila Parishad", "Rest_Houses.Zila_Parishad"),
                ("- Others", "Rest_Houses.Others"),
                ("- Total", "Rest_Houses.Total"),
                ("Dak Bunglows", "Dak_Bungalows.Total"),
                ("- Public Works Department", "Dak_Bungalows.Public_Works_Department"),
                ("- Irrigation Department", "Dak_Bungalows.Irrigation_Department"),
                ("- Forest Department", "Dak_Bungalows.Forest_Department"),
                ("- Zila Parishad", "Dak_Bungalows.Zila_Parishad"),
                ("- Others", "Dak_Bungalows.Others"),
                ("- Total", "Dak_Bungalows.Total")
            };
        }

        private static string PathText(JObject? row, string path)
        {
            var value = GetPathScalarText(row, path);
            if (string.IsNullOrWhiteSpace(value) || value == "0" && path.Contains("Inhabited", StringComparison.OrdinalIgnoreCase))
                return "-";
            return value;
        }

        private static int? GetInfrastructureScalarRank(List<JObject> rows, string? districtName, string? stateName, string path, bool stateOnly)
        {
            if (string.IsNullOrWhiteSpace(districtName))
                return null;

            var filtered = rows.Where(x => !string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")));
            if (stateOnly && !string.IsNullOrWhiteSpace(stateName))
                filtered = filtered.Where(x => Matches(RowValue(x, "State", "States"), stateName));

            var ranked = filtered
                .Select(x => new { District = RowValue(x, "District", "Districts"), Value = ResolvePathDecimal(x, path) })
                .Where(x => !string.IsNullOrWhiteSpace(x.District) && x.Value > 0)
                .OrderByDescending(x => x.Value)
                .ToList();
            if (ranked.Count < 2)
                return null;

            var index = ranked.FindIndex(x => Matches(x.District, districtName));
            return index >= 0 ? index + 1 : null;
        }

        private static void AppendGroupedGeoRow(StringBuilder sb, string? residence, string label, JObject? row, MetricSpec[] metrics, bool addResidence)
        {
            sb.AppendLine("<tr>");
            if (addResidence)
                sb.AppendLine($"<td rowspan='5'><b>{Html(residence)}</b></td>");
            else
                sb.AppendLine("<td></td>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            foreach (var metric in metrics)
                sb.AppendLine($"<td>{Html(metric.Render(row))}</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendSimpleGeoLine(StringBuilder sb, string residence, string label, JObject? row, MetricSpec[] metrics)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(residence)}</td><td>{Html(label)}</td>");
            foreach (var metric in metrics)
                sb.AppendLine($"<td>{Html(metric.Render(row))}</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendGeoMetricLine(StringBuilder sb, string label, JObject? row, string[] metricTitles)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            foreach (var metric in metricTitles)
                sb.AppendLine($"<td>{Html(RowValue(row, metric, metric.Replace(" ", "_")) ?? "-")}</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendPathTableRow(StringBuilder sb, string label, JObject? row, string[] paths)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            foreach (var path in paths)
                sb.AppendLine($"<td>{Html(GetPathScalarText(row, path))}</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendSingleMetricRow(StringBuilder sb, string label, JObject? row, string path)
        {
            sb.AppendLine($"<tr><td>{Html(label)}</td><td>{Html(GetPathScalarText(row, path))}</td></tr>");
        }

        private static void AppendPathMetricsLine(StringBuilder sb, string label, JObject? row, (string Label, string Path)[] metrics)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            foreach (var metric in metrics)
                sb.AppendLine($"<td>{Html(GetPathScalarText(row, metric.Path))}</td>");
            sb.AppendLine("<td>-</td><td>-</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendUjalaRow(StringBuilder sb, string label, JObject? row)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "Energy_Efficient_Devices.LED_Bulbs|LEDs Bulbs"))}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "Energy_Efficient_Devices.Tube_Lights|Tubelights"))}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "Energy_Efficient_Devices.Fans|Fans"))}</td>");
            sb.AppendLine("<td>-</td><td>-</td>");
            sb.AppendLine("</tr>");
        }

        private static string GetPathScalarText(JObject? row, string path)
        {
            if (row == null) return "-";
            foreach (var pathOption in SplitPathOptions(path))
            {
                var token = ResolvePathToken(row, RemapChartPath(row, pathOption));
                if (token == null)
                {
                    var fallback = RowValue(row, pathOption, pathOption.Split('.').LastOrDefault() ?? pathOption);
                    if (!string.IsNullOrWhiteSpace(fallback))
                        return fallback;
                    continue;
                }

                return FormatPathToken(token);
            }

            return "-";
        }

        private static string FormatPathToken(JToken token)
        {
            if (token == null) return "-";
            if (token.Type == JTokenType.Integer || token.Type == JTokenType.Float)
            {
                var value = token.Value<decimal>();
                return FormatNumberValue(value);
            }

            if (token is JObject obj)
            {
                var number = FirstJsonValue(obj, "Number", "Value", "Nos", "Count");
                var percent = FirstJsonValue(obj, "Percentage", "Percent");
                if (!string.IsNullOrWhiteSpace(number) && !string.IsNullOrWhiteSpace(percent))
                    return $"{number} ({percent})";
                return number ?? percent ?? "-";
            }

            return token.ToString();
        }

        private static int? GetRank(List<JObject> rows, string? residence, string? stateName, string? districtName, MetricSpec metric, bool withinState)
        {
            var target = rows.FirstOrDefault(x =>
                Matches(RowValue(x, "District", "Districts"), districtName) &&
                (string.IsNullOrWhiteSpace(residence) || Matches(RowValue(x, "Residence"), residence)));
            if (target == null) return null;
            var targetValue = metric.NumericValue(target);
            if (targetValue <= 0) return null;
            var ranked = rows
                .Where(x => !string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")))
                .Where(x => string.IsNullOrWhiteSpace(residence) || Matches(RowValue(x, "Residence"), residence))
                .Where(x => !withinState || Matches(RowValue(x, "State", "States"), stateName))
                .Select(x => new { District = RowValue(x, "District", "Districts"), Value = metric.NumericValue(x) })
                .Where(x => x.Value > 0)
                .OrderByDescending(x => x.Value)
                .ToList();
            if (ranked.Count < 2) return null;
            var index = ranked.FindIndex(x => Matches(x.District, districtName) && x.Value == targetValue);
            return index >= 0 ? index + 1 : null;
        }

        private string? RenderConfiguredChart(PdfChartConfig? chartConfig, List<JObject> rows, States? state, District? district, string[]? fallbackLabels = null)
        {
            var chartData = ResolveConfiguredChart(chartConfig, rows, state, district, fallbackLabels);
            if (chartConfig == null || chartData == null || chartData.Count == 0)
                return null;

            var labels = ResolveChartLabels(chartConfig, rows, state, district, fallbackLabels);
            return RenderSvgGroupedBarChart(chartConfig.ChartTitle ?? "Chart", labels, chartData);
        }

        private List<ChartData>? ResolveConfiguredChart(PdfChartConfig? chartConfig, List<JObject> rows, States? state, District? district, string[]? fallbackLabels)
        {
            if (chartConfig == null || string.IsNullOrWhiteSpace(chartConfig.SeriesJson))
                return null;

            try
            {
                var seriesArray = JArray.Parse(chartConfig.SeriesJson);
                if (seriesArray.Count == 0)
                    return null;

                var labels = ResolveChartLabels(chartConfig, rows, state, district, fallbackLabels);
                var result = new List<ChartData>();

                foreach (var item in seriesArray.OfType<JObject>())
                {
                    var name = item["name"]?.ToString();
                    if (string.IsNullOrWhiteSpace(name))
                        continue;

                    var color = item["color"]?.ToString() ?? "#5b9bd5";
                    var values = ResolveConfiguredSeriesValues(item, rows, state, district, labels, chartConfig.ChartTitle);
                    if (values.Length == 0)
                        continue;

                    result.Add(new ChartData(name!, color, values));
                }

                return result.Count == 0 ? null : result;
            }
            catch
            {
                return null;
            }
        }

        private string[] ResolveChartLabels(PdfChartConfig? chartConfig, List<JObject> rows, States? state, District? district, string[]? fallbackLabels)
        {
            var configured = ParseStringArray(chartConfig?.FixedLabelsJson);
            if (configured.Length > 0)
            {
                return configured
                    .Select(label =>
                    {
                        if (Matches(label, "District"))
                            return district?.Name ?? "District";
                        if (Matches(label, "State"))
                            return state?.Name ?? "State";
                        return label;
                    })
                    .ToArray();
            }

            return fallbackLabels
                ?? new[] { district?.Name ?? "District", state?.Name ?? "State", "India" };
        }

        private decimal[] ResolveConfiguredSeriesValues(JObject series, List<JObject> rows, States? state, District? district, string[] labels, string? chartTitle)
        {
            var path = series["path"]?.ToString();
            if (!string.IsNullOrWhiteSpace(path))
            {
                return labels.Select(label =>
                {
                    var row = ResolveGeoLabelRow(rows, state, district, label);
                    return ResolvePathDecimal(row, path!, chartTitle);
                }).ToArray();
            }

            var filter = series["filter"]?.ToString();
            var rowForSeries = ResolveFilteredRow(rows, filter, state, district);
            if (rowForSeries == null)
                return Array.Empty<decimal>();

            if (series["paths"] is JArray paths)
            {
                return paths
                    .Select(x => ResolvePathDecimal(rowForSeries, x?.ToString() ?? "", chartTitle))
                    .ToArray();
            }

            return Array.Empty<decimal>();
        }

        private static string[] ParseStringArray(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return Array.Empty<string>();

            try
            {
                return JsonConvert.DeserializeObject<string[]>(json) ?? Array.Empty<string>();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        private JObject? ResolveGeoLabelRow(List<JObject> rows, States? state, District? district, string label)
        {
            if (Matches(label, "District"))
                return FindGeoRow(rows, state?.Name, district?.Name, null);

            if (Matches(label, "State"))
                return FindGeoRow(rows, state?.Name, null, null);

            if (Matches(label, "India"))
                return FindGeoRow(rows, "India", null, null)
                    ?? rows.FirstOrDefault(x => Matches(RowValue(x, "State", "States"), "India"));

            var districtMatch = rows.FirstOrDefault(x => Matches(RowValue(x, "District", "Districts"), label));
            if (districtMatch != null)
                return districtMatch;

            var stateMatch = rows.FirstOrDefault(x =>
                string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")) &&
                Matches(RowValue(x, "State", "States"), label));
            if (stateMatch != null)
                return stateMatch;

            if (Matches(label, district?.Name))
                return FindGeoRow(rows, state?.Name, district?.Name, null);

            if (Matches(label, state?.Name))
                return FindGeoRow(rows, state?.Name, null, null);

            return null;
        }

        private JObject? ResolveFilteredRow(List<JObject> rows, string? filter, States? state, District? district)
        {
            if (string.IsNullOrWhiteSpace(filter))
                return FindGeoRow(rows, state?.Name, district?.Name, null)
                    ?? rows.FirstOrDefault();

            var conditions = filter.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(x => x.Split('=', 2, StringSplitOptions.TrimEntries))
                .Where(x => x.Length == 2)
                .ToDictionary(x => x[0], x => x[1], StringComparer.OrdinalIgnoreCase);

            return rows.FirstOrDefault(row => conditions.All(condition =>
            {
                var actual = RowValue(row, condition.Key, condition.Key.Replace(" ", "_"));
                return Matches(actual, condition.Value);
            }));
        }

        private static decimal ResolvePathDecimal(JObject? row, string path, string? chartTitle = null)
        {
            if (row == null || string.IsNullOrWhiteSpace(path))
                return 0m;

            foreach (var pathOption in SplitPathOptions(path))
            {
                var resolved = ResolvePathDecimalCore(row, pathOption, chartTitle);
                if (resolved != 0m)
                    return resolved;
            }

            return 0m;
        }

        private static decimal ResolvePathDecimalCore(JObject row, string path, string? chartTitle)
        {
            path = RemapChartPath(row, path);
            var token = ResolvePathToken(row, path);
            decimal value;
            var explicitPercentagePath = path.Contains("percentage", StringComparison.OrdinalIgnoreCase) ||
                                         path.EndsWith(".percent", StringComparison.OrdinalIgnoreCase);
            var usedNestedPercent = false;
            if (token == null)
            {
                var fallback = RowValue(row, path, path.Split('.').LastOrDefault() ?? path);
                var parsedFallback = MetricValue.Parse(fallback);
                value = parsedFallback.Percent ?? parsedFallback.Best ?? 0m;
            }
            else if (token is JObject obj)
            {
                var rawPercent = FirstJsonValue(obj, "Percentage", "Percent");
                if (decimal.TryParse(rawPercent, out var parsedPercent))
                {
                    value = parsedPercent;
                    usedNestedPercent = true;
                }
                else
                {
                    var rawOther = FirstJsonValue(obj, "Number", "Value", "Nos", "Count");
                    value = decimal.TryParse(rawOther, out var parsedNested) ? parsedNested : 0m;
                }
            }
            else
            {
                var parsed = MetricValue.Parse(token.ToString());
                value = parsed.Percent ?? parsed.Best ?? 0m;
            }

            if (!string.IsNullOrWhiteSpace(chartTitle) &&
                chartTitle.Contains("Percentage", StringComparison.OrdinalIgnoreCase) &&
                !explicitPercentagePath &&
                !usedNestedPercent &&
                value > 1m)
            {
                var totalRaw = RowValue(row, "Total_Households", "Total Number of Households");
                if (decimal.TryParse(totalRaw, out var totalHouseholds) && totalHouseholds > 0)
                {
                    var computedPercent = Math.Round((value / totalHouseholds) * 100m, 2);
                    if (computedPercent <= 100m)
                        return computedPercent;
                }
            }

            return value;
        }

        private static string[] SplitPathOptions(string path)
        {
            return path.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        private static string RemapChartPath(JObject row, string path)
        {
            var normalized = NormalizeKey(path);

            if (FindNestedObject(row, "Water_Access") != null)
            {
                return normalized switch
                {
                    "pipeddwelling" => "Water_Access.Piped_Dwelling_Yard_Plot",
                    "publictap" => "Water_Access.Public_Tap_Standpipe",
                    "pipedneighbour" => "Water_Access.Piped_to_Neighbour",
                    "tubewell" => "Water_Access.Tubewell_Borehole",
                    _ => path
                };
            }

            if (FindNestedObject(row, "Latrine_Facility") != null)
            {
                return normalized switch
                {
                    "pitwithslab" => "Latrine_Facility.Within_Premises.Pit_Latrine.With_Slab",
                    "pitopen" => "Latrine_Facility.Within_Premises.Pit_Latrine.Without_Slab_Open_Pit",
                    "pipedsewersystem" => "Latrine_Facility.Within_Premises.Flush_Pour_Flush.Piped_Sewer_System",
                    "septictank" => "Latrine_Facility.Within_Premises.Flush_Pour_Flush.Septic_Tank",
                    "othersystem" => "Latrine_Facility.Within_Premises.Flush_Pour_Flush.Other_System",
                    "nightsoilopendrain" => "Latrine_Facility.Within_Premises.Other_Types.Night_Soil_Open_Drain",
                    _ => path
                };
            }

            return path;
        }

        private static string GetSanitationValue(JObject? row, IEnumerable<string?> paths)
        {
            if (row == null) return "-";

            foreach (var path in paths)
            {
                if (string.IsNullOrWhiteSpace(path)) continue;

                var token = ResolvePathToken(row, path);
                if (token == null)
                {
                    var direct = RowValue(row, path);
                    if (!string.IsNullOrWhiteSpace(direct) && direct != "-")
                        return direct;
                    continue;
                }

                if (token.Type == JTokenType.Object && token is JObject obj)
                {
                    var nestedPercent = FirstJsonValue(obj, "Percentage", "Percent");
                    if (!string.IsNullOrWhiteSpace(nestedPercent) &&
                        (decimal.TryParse(nestedPercent, NumberStyles.Any, CultureInfo.InvariantCulture, out var percentParsed) ||
                         decimal.TryParse(nestedPercent, NumberStyles.Any, CultureInfo.CurrentCulture, out percentParsed)))
                        return percentParsed.ToString("0.##", CultureInfo.InvariantCulture);

                    var totalToken = ResolvePathToken(obj, "Total.Percentage");
                    if (totalToken != null)
                    {
                        var totalText = totalToken.Type switch
                        {
                            JTokenType.Float or JTokenType.Integer => totalToken.Value<decimal>().ToString("0.##", CultureInfo.InvariantCulture),
                            _ => totalToken.ToString()
                        };
                        if (!string.IsNullOrWhiteSpace(totalText) && totalText != "{}" && totalText != "-")
                            return totalText;
                    }

                    continue;
                }

                var text = token.Type switch
                {
                    JTokenType.Float or JTokenType.Integer => token.Value<decimal>().ToString("0.##", CultureInfo.InvariantCulture),
                    _ => token.ToString()
                };

                if (!string.IsNullOrWhiteSpace(text) && text != "{}" && text != "-")
                    return text;
            }

            return "-";
        }

        private static JToken? ResolvePathToken(JToken? token, string path)
        {
            var current = token;
            foreach (var part in path.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (current is not JObject obj)
                    return null;

                var normalized = NormalizeKey(part);
                current = obj.Properties().FirstOrDefault(x => NormalizeKey(x.Name) == normalized)?.Value;
                if (current == null)
                    return null;
            }

            return current;
        }

        private static string RenderGeoBarChart(string title, States? state, District? district, List<JObject> rows, ChartSeries[] series)
        {
            var labels = new[] { district?.Name ?? "District", state?.Name ?? "State", "India" };
            var geoRows = new[]
            {
                FindGeoRow(rows, state?.Name, district?.Name, null),
                FindGeoRow(rows, state?.Name, null, null),
                FindGeoRow(rows, "India", null, null)
            };
            var data = series.Select(s => new
            {
                Series = new ChartData(
                    s.Name,
                    s.Color,
                    geoRows.Select(r => s.Selector(r ?? new JObject()) ?? 0m).ToArray())
            })
            .Select(x => x.Series)
            .ToList();
            return RenderSvgGroupedBarChart(title, labels, data);
        }
        private static string RenderSvgGroupedBarChart(string title, string[] labels, List<ChartData> series, int height = 390)
        {
            const int width = 700;
            const int right = 20;
            var max = series.SelectMany(x => x.Values).DefaultIfEmpty(0).Max();
            if (max <= 0) max = 1;
            var roundedMax = RoundAxisMax(max);
            var tickValues = BuildTickValues(roundedMax);
            var yTickMaxText = tickValues.Count == 0 ? roundedMax.ToString("0.##") : tickValues.Max(x => x).ToString("0.##");
            var left = Math.Max(70, 18 + (yTickMaxText.Length * 8));
            var wrappedLabels = labels.Select(x => WrapChartLabel(x, 18)).ToList();
            var maxLabelLines = Math.Max(1, wrappedLabels.Max(x => x.Length));
            var visibleLegendSeries = series.Where(x => !string.IsNullOrWhiteSpace(x.Name)).ToList();
            var legendHeight = visibleLegendSeries.Count == 0 ? 0 : 26;
            var top = 58 + legendHeight;
            var bottom = 34 + (maxLabelLines * 16);
            var plotWidth = width - left - right;
            var plotHeight = height - top - bottom;
            var groupWidth = plotWidth / Math.Max(labels.Length, 1);
            var barWidth = labels.Length == 1
                ? Math.Max(42, (groupWidth - 30) / Math.Max(series.Count, 1))
                : Math.Max(series.Count == 1 ? 52 : 24, (groupWidth - (series.Count == 1 ? 40 : 24)) / Math.Max(series.Count, 1));

            var sb = new StringBuilder();
            sb.AppendLine($"<div class='chart-wrap'><div class='chart-title'>{Html(title)}</div><svg width='{width}' height='{height}' viewBox='0 0 {width} {height}' class='svg-chart'>");
            if (visibleLegendSeries.Count > 0)
            {
                var legendItemWidth = 86;
                var legendStartX = Math.Max(12, (width - (visibleLegendSeries.Count * legendItemWidth)) / 2);
                for (var i = 0; i < visibleLegendSeries.Count; i++)
                {
                    var legendX = legendStartX + (i * legendItemWidth);
                    sb.AppendLine($"<rect x='{legendX}' y='14' width='16' height='16' fill='{visibleLegendSeries[i].Color}' stroke='{visibleLegendSeries[i].Color}' />");
                    sb.AppendLine($"<text x='{legendX + 22}' y='27' font-size='12' fill='#333'>{Html(visibleLegendSeries[i].Name)}</text>");
                }
            }

            foreach (var value in tickValues)
            {
                var y = top + plotHeight - ((double)value / (double)roundedMax) * plotHeight;
                sb.AppendLine($"<line x1='{left}' y1='{y:0.##}' x2='{width - right}' y2='{y:0.##}' stroke='#e5e7eb' stroke-width='1' />");
                sb.AppendLine($"<line x1='{left - 5}' y1='{y:0.##}' x2='{left}' y2='{y:0.##}' stroke='#666' stroke-width='1' />");
                sb.AppendLine($"<text x='{left - 12}' y='{y + 3:0.##}' text-anchor='end' font-size='9' fill='#333'>{value:0.##}</text>");
            }

            sb.AppendLine($"<line x1='{left}' y1='{top}' x2='{left}' y2='{height - bottom}' stroke='#666' stroke-width='1' />");
            sb.AppendLine($"<line x1='{left}' y1='{height - bottom}' x2='{width - right}' y2='{height - bottom}' stroke='#666' stroke-width='1' />");

            for (var gi = 0; gi < labels.Length; gi++)
            {
                var baseX = left + gi * groupWidth + (series.Count == 1 ? 18 : 10);
                for (var si = 0; si < series.Count; si++)
                {
                    decimal value = series[si].Values[Math.Min(gi, series[si].Values.Length - 1)];
                    var barHeight = (double)(value / roundedMax) * plotHeight;
                    var x = baseX + si * barWidth;
                    var y = top + plotHeight - barHeight;
                    sb.AppendLine($"<rect x='{x}' y='{y:0.##}' width='{barWidth - 6}' height='{barHeight:0.##}' fill='{series[si].Color}' />");
                    if (value > 0)
                    {
                        var labelText = FormatChartValue(value);
                        var labelCenterX = x + (barWidth - 6) / 2;
                        var labelY = Math.Max(y - 6, 12);
                        var rotateLabel = labelText.Length > 8 || barWidth < 36 || (barHeight < 18 && series.Count > 1);
                        if (rotateLabel)
                        {
                            sb.AppendLine($"<text x='{labelCenterX:0.##}' y='{labelY:0.##}' text-anchor='start' font-size='9' font-weight='700' transform='rotate(-55 {labelCenterX:0.##} {labelY:0.##})'>{labelText}</text>");
                        }
                        else
                        {
                            sb.AppendLine($"<text x='{labelCenterX:0.##}' y='{labelY:0.##}' text-anchor='middle' font-size='10' font-weight='700'>{labelText}</text>");
                        }
                    }
                }
                var labelX = baseX + (series.Count * barWidth) / 2;
                var labelStartY = height - bottom + 18;
                sb.AppendLine($"<text x='{labelX:0.##}' y='{labelStartY}' text-anchor='middle' font-size='12'>");
                for (var li = 0; li < wrappedLabels[gi].Length; li++)
                {
                    var dy = li == 0 ? 0 : 14;
                    sb.AppendLine($"<tspan x='{labelX:0.##}' dy='{dy}'>{Html(wrappedLabels[gi][li])}</tspan>");
                }
                sb.AppendLine("</text>");
            }

            sb.AppendLine("</svg></div>");
            return sb.ToString();
        }

        private static string RenderSvg3DBarChart(string title, string[] labels, decimal[] values, int height = 360)
        {
            const int width = 700;
            const int left = 70;
            const int right = 24;
            const int top = 42;
            const int bottom = 68;
            var max = values.DefaultIfEmpty(0).Max();
            if (max <= 0) max = 1;
            var roundedMax = RoundAxisMax(max);
            var tickValues = BuildTickValues(roundedMax);
            var plotWidth = width - left - right;
            var plotHeight = height - top - bottom;
            var slotWidth = plotWidth / Math.Max(labels.Length, 1);
            var barWidth = Math.Min(70, Math.Max(34, slotWidth - 36));
            var depthX = 20;
            var depthY = 12;
            var wrappedLabels = labels.Select(x => WrapChartLabel(x, 13)).ToList();

            var sb = new StringBuilder();
            sb.AppendLine($"<div class='chart-wrap admin-secondary-chart'><div class='chart-title'>{Html(title)}</div><svg width='{width}' height='{height}' viewBox='0 0 {width} {height}' class='svg-chart'>");

            foreach (var value in tickValues)
            {
                var y = top + plotHeight - ((double)value / (double)roundedMax) * plotHeight;
                sb.AppendLine($"<line x1='{left}' y1='{y:0.##}' x2='{width - right}' y2='{y:0.##}' stroke='#eef2f7' stroke-width='1' />");
                sb.AppendLine($"<text x='{left - 12}' y='{y + 4:0.##}' text-anchor='end' font-size='10'>{value:0}</text>");
            }

            sb.AppendLine($"<line x1='{left}' y1='{top}' x2='{left}' y2='{top + plotHeight}' stroke='#333' stroke-width='1' />");
            sb.AppendLine($"<line x1='{left}' y1='{top + plotHeight}' x2='{width - right}' y2='{top + plotHeight}' stroke='#333' stroke-width='1' />");

            for (var i = 0; i < labels.Length; i++)
            {
                var value = values[Math.Min(i, values.Length - 1)];
                var barHeight = (double)(value / roundedMax) * plotHeight;
                var x = left + (i * slotWidth) + ((slotWidth - barWidth) / 2);
                var y = top + plotHeight - barHeight;
                var x2 = x + barWidth;
                var y2 = top + plotHeight;
                var front = $"M{x:0.##},{y:0.##} L{x2:0.##},{y:0.##} L{x2:0.##},{y2:0.##} L{x:0.##},{y2:0.##} Z";
                var side = $"M{x2:0.##},{y:0.##} L{x2 + depthX:0.##},{y - depthY:0.##} L{x2 + depthX:0.##},{y2 - depthY:0.##} L{x2:0.##},{y2:0.##} Z";
                var topFace = $"M{x:0.##},{y:0.##} L{x2:0.##},{y:0.##} L{x2 + depthX:0.##},{y - depthY:0.##} L{x + depthX:0.##},{y - depthY:0.##} Z";
                sb.AppendLine($"<path d='{side}' fill='#7f946f' />");
                sb.AppendLine($"<path d='{topFace}' fill='#aec59b' />");
                sb.AppendLine($"<path d='{front}' fill='#94aa82' />");
                sb.AppendLine($"<text x='{x + (barWidth / 2):0.##}' y='{Math.Max(y - 5, 18):0.##}' text-anchor='middle' font-size='10' font-weight='700' transform='rotate(-90 {x + (barWidth / 2):0.##} {Math.Max(y - 5, 18):0.##})'>{Html(FormatChartValue(value))}</text>");

                var labelX = x + (barWidth / 2);
                var labelY = top + plotHeight + 20;
                sb.AppendLine($"<text x='{labelX:0.##}' y='{labelY}' text-anchor='end' font-size='10' transform='rotate(-45 {labelX:0.##} {labelY})'>");
                for (var li = 0; li < wrappedLabels[i].Length; li++)
                {
                    var dy = li == 0 ? 0 : 12;
                    sb.AppendLine($"<tspan x='{labelX:0.##}' dy='{dy}'>{Html(wrappedLabels[i][li])}</tspan>");
                }
                sb.AppendLine("</text>");
            }

            sb.AppendLine("</svg></div>");
            return sb.ToString();
        }

        private static string FormatChartValue(decimal value)
        {
            if (value == Math.Truncate(value))
                return value.ToString("0", CultureInfo.InvariantCulture);
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static string[] WrapChartLabel(string label, int maxCharsPerLine)
        {
            if (string.IsNullOrWhiteSpace(label))
                return new[] { "" };

            if (label.Length <= maxCharsPerLine)
                return new[] { label };

            var words = label.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 1)
                return new[] { label };

            var lines = new List<string>();
            var current = new StringBuilder();
            foreach (var word in words)
            {
                if (current.Length == 0)
                {
                    current.Append(word);
                    continue;
                }

                if (current.Length + 1 + word.Length <= maxCharsPerLine)
                {
                    current.Append(' ').Append(word);
                }
                else
                {
                    lines.Add(current.ToString());
                    current.Clear();
                    current.Append(word);
                }
            }

            if (current.Length > 0)
                lines.Add(current.ToString());

            return lines.ToArray();
        }

        private static List<decimal> BuildTickValues(decimal roundedMax)
        {
            var ticks = new List<decimal>();
            decimal step;

            if (roundedMax <= 0.5m)
                step = 0.05m;
            else if (roundedMax <= 1m)
                step = 0.1m;
            else if (roundedMax <= 2m)
                step = 0.2m;
            else if (roundedMax <= 5m)
                step = 0.5m;
            else if (roundedMax <= 14m)
                step = 2m;
            else if (roundedMax <= 28m)
                step = 4m;
            else if (roundedMax <= 70m)
                step = 10m;
            else if (roundedMax <= 100m)
                step = 20m;
            else
                step = Math.Ceiling(roundedMax / 5m);

            for (var value = step; value <= roundedMax; value += step)
                ticks.Add(value);

            if (ticks.Count == 0 || ticks[^1] != roundedMax)
                ticks.Add(roundedMax);

            return ticks;
        }

        private static decimal RoundAxisMax(decimal max)
        {
            if (max <= 0.5m) return Math.Ceiling(max / 0.05m) * 0.05m;
            if (max <= 1m) return Math.Ceiling(max / 0.1m) * 0.1m;
            if (max <= 2m) return Math.Ceiling(max / 0.2m) * 0.2m;
            if (max <= 5m) return Math.Ceiling(max / 0.5m) * 0.5m;
            if (max <= 14m) return 14m;
            if (max <= 25m) return (decimal)Math.Ceiling((double)max / 5d) * 5m;
            if (max <= 60m) return (decimal)Math.Ceiling((double)max / 10d) * 10m;
            return (decimal)Math.Ceiling((double)max / 20d) * 20m;
        }

        private string BuildErrorHtml(string title, string message, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml(title, theme, pageNumberStart);
            sb.AppendLine(RenderErrorPage(title, message, state, district));
            return EndHtml(sb);
        }

        private static List<WorkbookSheetData> ExtractWorksheets(string? rawJson)
        {
            var result = new List<WorkbookSheetData>();
            if (string.IsNullOrWhiteSpace(rawJson)) return result;

            try
            {
                var token = JToken.Parse(rawJson);
                if (token.Type == JTokenType.String)
                    token = JToken.Parse(token.ToString());

                if (token is JObject obj && obj["worksheets"] is JArray worksheets)
                {
                    foreach (var ws in worksheets.OfType<JObject>())
                    {
                        var name = ws["name"]?.ToString() ?? "Sheet";
                        var rows = ExtractRows(ws["data"]);
                        if (rows.Count == 0)
                        {
                            foreach (var prop in ws.Properties())
                            {
                                if (prop.Value is JArray arr)
                                    rows.AddRange(arr.OfType<JObject>());
                            }
                        }
                        ApplyWorksheetScalarMetadata(ws, rows);
                        result.Add(new WorkbookSheetData(name, rows));
                    }
                }
                else if (token is JArray arr)
                {
                    var sheetObjects = arr.OfType<JObject>()
                        .Where(x => x["name"] != null && x["data"] is JArray)
                        .Select(x => new WorkbookSheetData(x["name"]?.ToString() ?? "Sheet", ExtractRows(x["data"])))
                        .Where(x => x.Rows.Count > 0)
                        .ToList();

                    if (sheetObjects.Count > 0)
                        result.AddRange(sheetObjects);
                    else
                        result.Add(new WorkbookSheetData("Data", arr.OfType<JObject>().ToList()));
                }
                else if (token is JObject single)
                {
                    var sheetArrays = single.Properties()
                        .Where(x => x.Value is JArray)
                        .Select(x => new WorkbookSheetData(x.Name, ExtractRows(x.Value)))
                        .Where(x => x.Rows.Count > 0)
                        .ToList();

                    if (sheetArrays.Count > 0)
                        result.AddRange(sheetArrays);
                    else
                        result.Add(new WorkbookSheetData("Data", new List<JObject> { single }));
                }
            }
            catch
            {
                return result;
            }

            return result;
        }

        private static void ApplyWorksheetScalarMetadata(JObject worksheet, List<JObject> rows)
        {
            if (rows.Count == 0) return;

            foreach (var prop in worksheet.Properties())
            {
                if (prop.Name.Equals("name", StringComparison.OrdinalIgnoreCase) ||
                    prop.Name.Equals("type", StringComparison.OrdinalIgnoreCase) ||
                    prop.Name.Equals("columns", StringComparison.OrdinalIgnoreCase) ||
                    prop.Name.Equals("description", StringComparison.OrdinalIgnoreCase) ||
                    prop.Name.Equals("data", StringComparison.OrdinalIgnoreCase) ||
                    prop.Value is JArray or JObject)
                    continue;

                foreach (var row in rows)
                {
                    if (row[prop.Name] == null || row[prop.Name]?.Type is JTokenType.Null or JTokenType.Undefined)
                        row[prop.Name] = prop.Value.DeepClone();
                }
            }
        }

        private static List<WorkbookSheetData> MergeMissingWorkbookSheets(List<WorkbookSheetData> primary, List<WorkbookSheetData> fallback)
        {
            if (fallback.Count == 0) return primary;

            var result = primary.ToList();
            foreach (var sheet in fallback)
            {
                var existingIndex = result.FindIndex(x => x.Name.Equals(sheet.Name, StringComparison.OrdinalIgnoreCase));
                if (existingIndex < 0)
                {
                    result.Add(sheet);
                }
                else if (result[existingIndex].Rows.Count == 0 && sheet.Rows.Count > 0)
                {
                    result[existingIndex] = sheet;
                }
            }

            return result;
        }

        private static List<JObject> ExtractRows(JToken? token)
        {
            if (token is JArray arr)
                return arr.OfType<JObject>().ToList();

            if (token is JObject obj)
                return new List<JObject> { obj };

            return new List<JObject>();
        }

        private static Dictionary<string, List<JObject>> ExtractFlatSections(string? rawJson)
        {
            var result = new Dictionary<string, List<JObject>>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(rawJson)) return result;

            try
            {
                var token = JToken.Parse(rawJson);
                if (token.Type == JTokenType.String)
                    token = JToken.Parse(token.ToString());

                if (token is not JArray arr)
                    return result;

                foreach (var row in arr.OfType<JObject>())
                {
                    var firstProp = row.Properties().FirstOrDefault();
                    if (firstProp == null) continue;
                    var section = firstProp.Name.Trim();
                    if (string.IsNullOrWhiteSpace(section)) continue;

                    if (!result.TryGetValue(section, out var list))
                    {
                        list = new List<JObject>();
                        result[section] = list;
                    }

                    list.Add(row);
                }
            }
            catch
            {
                return result;
            }

            return result;
        }

        private static Dictionary<string, List<JObject>> ExtractFlatWorksheetSections(string? rawJson)
        {
            var result = new Dictionary<string, List<JObject>>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(rawJson)) return result;

            try
            {
                var json = rawJson.Trim();
                if (json.StartsWith("\"", StringComparison.Ordinal))
                    json = JToken.Parse(json).ToString();

                using var stringReader = new StringReader(json);
                using var reader = new JsonTextReader(stringReader)
                {
                    DateParseHandling = DateParseHandling.None
                };

                while (reader.Read())
                {
                    if (reader.TokenType != JsonToken.StartObject)
                        continue;

                    var sectionName = "";
                    var values = new List<string>();

                    while (reader.Read() && reader.TokenType != JsonToken.EndObject)
                    {
                        if (reader.TokenType != JsonToken.PropertyName)
                            continue;

                        var propertyName = reader.Value?.ToString() ?? "";
                        if (values.Count == 0)
                            sectionName = propertyName.Trim();

                        if (!reader.Read())
                            break;

                        values.Add(ReadFlatWorksheetCellValue(reader));
                    }

                    if (string.IsNullOrWhiteSpace(sectionName) || values.Count == 0)
                        continue;

                    if (!result.TryGetValue(sectionName, out var sectionRows))
                    {
                        sectionRows = new List<JObject>();
                        result[sectionName] = sectionRows;
                    }

                    var normalized = new JObject();
                    for (var i = 0; i < values.Count; i++)
                        normalized[$"C{i + 1}"] = values[i];

                    sectionRows.Add(normalized);
                }
            }
            catch
            {
                return result;
            }

            return result;
        }

        private static string ReadFlatWorksheetCellValue(JsonTextReader reader)
        {
            if (reader.TokenType == JsonToken.Null || reader.TokenType == JsonToken.Undefined)
                return "";

            if (reader.TokenType is JsonToken.StartObject or JsonToken.StartArray)
                return JToken.ReadFrom(reader).ToString(Formatting.None);

            return reader.Value?.ToString() ?? "";
        }

        private static List<JObject> GetFlatSectionRows(Dictionary<string, List<JObject>> sections, string sectionName)
        {
            if (!sections.TryGetValue(sectionName, out var rows) || rows.Count == 0)
                return new List<JObject>();

            var result = new List<JObject>();
            foreach (var row in rows)
            {
                var firstProp = row.Properties().FirstOrDefault();
                var secondProp = row.Properties().Skip(1).FirstOrDefault();
                if (firstProp == null) continue;

                var label = firstProp.Value?.ToString()?.Trim();
                if (string.IsNullOrWhiteSpace(label) ||
                    label.Equals("States", StringComparison.OrdinalIgnoreCase) ||
                    label.Equals("Districts", StringComparison.OrdinalIgnoreCase) ||
                    label.Equals("Footnote", StringComparison.OrdinalIgnoreCase))
                    continue;

                var mapped = new JObject
                {
                    ["States"] = label.Equals("India", StringComparison.OrdinalIgnoreCase) ? "India" : "Uttarakhand",
                    ["Districts"] = label.Equals("India", StringComparison.OrdinalIgnoreCase) ? "" : label.Equals("Uttarakhand", StringComparison.OrdinalIgnoreCase) ? "" : label,
                    ["Value"] = secondProp?.Value?.ToString() ?? ""
                };
                result.Add(mapped);
            }

            return result;
        }

        private static List<string> BuildHeaders(IEnumerable<JObject> rows)
        {
            var headers = new List<string>();
            foreach (var row in rows)
            {
                foreach (var prop in row.Properties())
                {
                    if (!headers.Contains(prop.Name))
                        headers.Add(prop.Name);

                    if (headers.Count >= 18)
                        return headers;
                }
            }
            return headers;
        }

        private static string RenderTable(List<string> headers, IEnumerable<JObject> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<table class='pdf-table'><thead><tr>");
            foreach (var header in headers)
                sb.AppendLine($"<th>{Html(HeaderText(header))}</th>");
            sb.AppendLine("</tr></thead><tbody>");

            foreach (var row in rows)
            {
                sb.AppendLine("<tr>");
                foreach (var header in headers)
                    sb.AppendLine($"<td>{Html(ScalarToString(row[header]))}</td>");
                sb.AppendLine("</tr>");
            }

            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static string ScalarToString(JToken? token)
        {
            if (token == null) return "";
            if (token.Type == JTokenType.Object)
                return string.Join("; ", ((JObject)token).Properties().Select(x => $"{HeaderText(x.Name)}: {ScalarToString(x.Value)}"));
            if (token.Type == JTokenType.Array)
                return string.Join(", ", token.Select(ScalarToString));

            var value = token.ToString();
            return value.Length > 500 ? value[..500] + "..." : value;
        }

        private static string HeaderText(string value)
        {
            return value.Replace("_", " ").Replace(".", " ").Trim();
        }

        private static StringBuilder BeginHtml(string title, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<!doctype html><html><head><meta charset='utf-8'>");
            sb.AppendLine($"<title>{Html(title)}</title>");
            sb.AppendLine("<script src='/factbook/js/chart.umd.min.js'></script>");
            sb.AppendLine("<script src='/factbook/js/chartjs-plugin-datalabels.min.js'></script>");
            sb.AppendLine("<style>");
            sb.AppendLine("@page{size:A4;margin:0}body{margin:0;background:#f6f6f6;font-family:var(--font-family);color:#242424}.page{position:relative;box-sizing:border-box;width:794px;height:1123px;margin:0 auto;background:var(--page-background-color);page-break-after:always;break-after:page;overflow:hidden;padding-bottom:128px}.page:last-child{page-break-after:auto;break-after:auto}.header{display:flex;align-items:flex-end;justify-content:space-between;padding:20px 26px 14px;background:var(--light-background-color);color:var(--heading-color)}.header strong{font-size:18px}.header span{font-size:13px}main{padding:18px 18px 142px;display:flex;flex-direction:column}main>*{break-inside:avoid}main h2+h2,main .subsection-title{margin-top:12px}.pdf-table,.chart-wrap,.note-box,.error-box{break-inside:avoid-page;page-break-inside:avoid}h1,h2,h3{margin:0;color:var(--heading-color)}h2{font-size:20px;margin-bottom:12px}.subsection-title{font-size:16px;margin-bottom:10px}.section-label{display:block;width:100%;box-sizing:border-box;background:#d9d9d9;padding:9px 8px;font-family:'Courier New',monospace;font-size:18px;line-height:1.15;font-weight:700;margin:0 0 12px;color:#111}.book-footer{position:absolute;left:0;right:0;bottom:20px;display:flex;align-items:flex-end;justify-content:space-between;padding:0;z-index:5;background:var(--page-background-color)}.half-width{width:50%}.book-footer .footer-logo{max-width:250px;max-height:35px}.book-footer .shape{position:relative}.book-footer .shape svg{display:block;width:100%;height:auto}.page-number{position:absolute;right:20px;top:6px;font-size:16px;color:var(--page-number-color)}.pdf-table{width:100%;border-collapse:collapse;table-layout:fixed;margin-top:4px;margin-bottom:18px}.pdf-table th,.pdf-table td{border:1px solid var(--table-border);padding:8px 7px;font-size:10.5px;vertical-align:top;word-break:break-word;line-height:1.35}.pdf-table th{background:var(--table-header-background-color);color:var(--table-header-color);font-weight:700}.pdf-table tr:nth-child(even) td{background:var(--table-alt)}.pdf-table.compact-table th,.pdf-table.compact-table td{padding:7px 6px;font-size:10px;line-height:1.3}.pdf-table.drinking-water-table td:first-child{font-size:11px}.pdf-table .group-row td{background:#f2f2f2 !important;font-weight:700}.agriculture-table .nowrap-cell{white-space:nowrap;word-break:normal;overflow-wrap:normal;font-size:9.5px}.education-generic-table{margin-bottom:10px}.education-generic-table th,.education-generic-table td{padding:5px 5px;font-size:9.2px;line-height:1.18}.education-merged-table th,.education-merged-table td{padding:4px 5px;font-size:8.8px;line-height:1.12}.education-sample-page main{padding:12px 14px 116px}.education-sample-page-one main{transform:scale(.72);transform-origin:top left;width:139%;padding-bottom:0}.education-sample-page-two main{transform:scale(.82);transform-origin:top left;width:122%;padding-bottom:0}.education-sample-page .section-label{margin-bottom:8px;padding:7px 8px;font-size:16px}.education-sample-page h2{font-size:15px;margin-bottom:5px}.education-sample-page .subsection-title{margin-bottom:5px}.education-sample-table,.education-estimated-literacy-table,.education-population-level-table,.education-stage-table,.education-medium-table,.education-dropout-table,.education-mother-table,.education-census-table,.education-universities-table{margin-bottom:7px}.education-sample-table th,.education-sample-table td,.education-estimated-literacy-table th,.education-estimated-literacy-table td,.education-population-level-table th,.education-population-level-table td,.education-stage-table th,.education-stage-table td,.education-medium-table th,.education-medium-table td,.education-dropout-table th,.education-dropout-table td,.education-mother-table th,.education-mother-table td,.education-census-table th,.education-census-table td,.education-universities-table th,.education-universities-table td{padding:2px 3px;font-size:8.1px;line-height:1.12}.contents-table th,.contents-table td{font-size:14px;padding:10px}.contents-page main{padding:18px 22px 145px}.contents-json-table{margin-top:2px}.contents-json-table th,.contents-json-table td{padding:5px 6px;font-size:9.8px;line-height:1.22;word-break:normal;overflow-wrap:anywhere}.contents-json-table th{text-align:left}.contents-json-table td:first-child,.contents-json-table th:first-child,.contents-json-table td:last-child,.contents-json-table th:last-child{text-align:center}.contents-json-table td:first-child{font-weight:700}.contents-json-table td:nth-child(2) strong{display:block;margin-bottom:2px}.contents-json-table td:nth-child(2) span{font-weight:400}.cover-page{position:relative;text-align:center;background:var(--cover-background-color);overflow:hidden;padding-bottom:0}.cover-front-image{position:absolute;inset:0;width:100%;height:100%;object-fit:cover;display:block}.cover-main{height:100%;display:flex;flex-direction:column;align-items:center;justify-content:center;padding:70px 40px 110px;text-align:center}.cover-band{position:absolute;left:0;top:0;width:100%;height:150px;background:var(--primary-color)}.cover-page h1{font-size:46px;z-index:1}.cover-page h2{font-size:54px;margin:22px 0 8px;z-index:1}.cover-page h3{font-size:32px;z-index:1}.cover-page .month{font-size:18px;margin-top:20px;z-index:1}.cover-map-wrap{display:flex;justify-content:center;align-items:center;min-height:460px;margin-top:24px;width:100%;z-index:1}.cover-map{max-width:460px;max-height:460px;object-fit:contain}.cover-meta{margin-top:20px;max-width:620px;z-index:1}.cover-meta p{margin:5px 0;font-size:12px;color:var(--paragraph-color)}.error-box{border:1px solid #d97706;background:#fff7ed;padding:18px;border-radius:4px;color:#7c2d12}.chart-wrap{margin-top:8px;padding:0}.chart-title{font-size:13px;font-weight:700;margin-bottom:6px;text-align:center;color:var(--heading-color);line-height:1.2;white-space:normal;overflow-wrap:break-word}.svg-chart text{fill:#333}.note-box{background:#e5e5e5;padding:10px;font-size:12px;line-height:1.4}.compact-note{padding:8px;font-size:11px}");
            sb.AppendLine(".contents-sample-page{padding-bottom:0;background:#fff}.contents-sample-page main{padding:22px 14px 0;display:block}.contents-title-band{box-sizing:border-box;width:100%;background:#8c8c8c;color:#000;font-size:14px;font-weight:700;padding:6px 8px;margin:0 0 14px}.contents-sample-page .contents-json-table{width:100%;table-layout:fixed;border-collapse:collapse;margin:0}.contents-sample-page .contents-json-table th,.contents-sample-page .contents-json-table td{border:0;padding:3px 5px;font-size:7.35px;line-height:1.05;color:#000;vertical-align:top;word-break:normal;overflow-wrap:anywhere}.contents-sample-page .contents-json-table th{background:#bfbfbf;font-weight:700;text-align:left}.contents-sample-page .contents-json-table th:first-child,.contents-sample-page .contents-json-table td:first-child{text-align:left;width:5%}.contents-sample-page .contents-json-table th:last-child,.contents-sample-page .contents-json-table td:last-child{text-align:right;width:9%}.contents-sample-page .contents-json-table tbody tr:nth-child(odd) td{background:#d9d9d9}.contents-sample-page .contents-json-table tbody tr:nth-child(even) td{background:#9b9b9b}.contents-sample-page .contents-json-table td:nth-child(2) strong{display:block;font-weight:700;margin-bottom:1px}.contents-sample-page .contents-json-table td:nth-child(2) span{display:block;font-weight:400}.contents-serial,.contents-page-range{font-weight:700}");
            sb.AppendLine(".housing-page main{box-sizing:border-box;width:100%;padding:12px 14px 106px;overflow:hidden}.housing-page .section-label{font-size:11px;padding:4px 8px;margin-bottom:8px}.housing-page h2{font-size:16px;line-height:1.18;margin-bottom:5px}.housing-page .unit-label{font-size:11px;margin-bottom:3px}.housing-page .pdf-table{margin-top:2px;margin-bottom:8px;table-layout:fixed}.housing-page .pdf-table th,.housing-page .pdf-table td{box-sizing:border-box;padding:4px 4px;font-size:8.1px;line-height:1.12;word-break:normal;overflow-wrap:anywhere}.housing-page .pdf-table th{text-align:center;vertical-align:middle}.housing-page .pdf-table td{text-align:left;vertical-align:top}.housing-page .pdf-table td:nth-child(n+3){text-align:right}.housing-split-table th,.housing-split-table td{padding:3px 3px!important;font-size:7.5px!important;line-height:1.08!important}.housing-split-table{margin-bottom:6px!important}.housing-split-table.split-follow-table{margin-top:4px!important}.housing-split-table td:first-child,.housing-split-table td:nth-child(2),.housing-split-table th:first-child,.housing-split-table th:nth-child(2){text-align:left}.housing-split-table td[rowspan]{font-weight:500}");
            sb.AppendLine(".agriculture-fertiliser-page main{padding:14px 14px 132px}.agriculture-title-highlight{display:inline-block;background:#93b638;padding:1px 5px;color:#000}.agriculture-unit-label{font-size:12px;text-align:right;margin-top:-6px;margin-bottom:2px}.agriculture-fertiliser-table{margin-top:0;margin-bottom:0}.agriculture-fertiliser-table th,.agriculture-fertiliser-table td{border:0;padding:2px 5px;font-size:8.8px;line-height:1.08;vertical-align:top;word-break:normal}.agriculture-fertiliser-table th{background:#d9d9d9;color:#111}.agriculture-fertiliser-table tr:nth-child(even) td{background:#d9d9d9}.agriculture-fertiliser-table td:first-child,.agriculture-fertiliser-table td:nth-child(2){text-align:left}.agriculture-fertiliser-table td:nth-child(n+3),.agriculture-fertiliser-table th:nth-child(n+3){text-align:right}");
            sb.AppendLine(".education-sample-page main{box-sizing:border-box;width:100%;padding:22px 26px 160px;overflow:hidden}.education-sample-page-one main,.education-sample-page-two main{transform:none;width:100%;padding-bottom:160px}.education-sample-page .pdf-table{box-sizing:border-box;width:100%;max-width:100%;table-layout:fixed}.education-sample-page .chart-wrap{box-sizing:border-box;width:100%;max-width:100%;overflow:hidden}.education-sample-page .svg-chart{max-width:100%;height:auto}.education-sample-page .section-label{margin-bottom:12px;padding:5px 10px;font-size:13px}.education-sample-page h2{font-size:20px;margin-bottom:12px}.education-sample-page .subsection-title{font-size:16px;margin-bottom:10px}.education-generic-table th,.education-generic-table td,.education-merged-table th,.education-merged-table td,.education-sample-table th,.education-sample-table td,.education-estimated-literacy-table th,.education-estimated-literacy-table td,.education-population-level-table th,.education-population-level-table td,.education-stage-table th,.education-stage-table td,.education-medium-table th,.education-medium-table td,.education-dropout-table th,.education-dropout-table td,.education-mother-table th,.education-mother-table td,.education-census-table th,.education-census-table td,.education-universities-table th,.education-universities-table td{box-sizing:border-box;padding:7px 6px;font-size:10px;line-height:1.3;overflow-wrap:anywhere;word-break:break-word}");
            sb.AppendLine(".health-page main{box-sizing:border-box;width:100%;padding:22px 26px 188px;overflow:hidden}.health-page .section-label{display:inline-block;background:var(--light-background-color);padding:5px 10px;font-size:13px;font-weight:700;margin-bottom:12px;color:var(--table-header-color)}.health-page h2{display:block;background:transparent;color:var(--heading-color);font-size:20px;font-weight:700;padding:0;margin-bottom:12px}.health-page .pdf-table{box-sizing:border-box;width:100%;max-width:100%;table-layout:fixed;border-collapse:collapse;margin-top:0;margin-bottom:14px}.health-table th,.health-table td{box-sizing:border-box;border:1px solid var(--table-border);padding:6px 7px;font-size:10px;line-height:1.25;overflow-wrap:break-word;word-break:normal}.health-table th{background:var(--table-header-background-color);color:var(--table-header-color);font-weight:700}.health-table tr:nth-child(even) td{background:var(--table-alt)}.health-table td:nth-child(n+3),.health-table th:nth-child(n+3){text-align:right}.health-table td:first-child,.health-table td:nth-child(2),.health-table th:first-child,.health-table th:nth-child(2){text-align:left}.health-sample-table-page .chart-wrap{margin-top:20px}.health-chart-only-page main{padding:22px 26px 170px}.health-chart-only-page .chart-wrap{margin-top:18px}.health-chart-only-page .svg-chart{width:100%;max-width:100%;height:auto}.health-opening-page main{padding:18px 18px 170px}.health-opening-page .section-label{font-size:13px;margin-bottom:10px}.health-opening-page h2{font-size:16px;margin-bottom:8px}.health-opening-page .subsection-title{font-size:11px;margin-bottom:4px}.health-opening-page .health-table{margin-bottom:14px}.health-opening-page .health-table th,.health-opening-page .health-table td{padding:4px 5px;font-size:8.6px;line-height:1.12}.health-unit-label{text-align:right;margin-top:-3px}.health-data-issue ul{margin:12px 0 0;padding-left:18px;font-size:12px;line-height:1.45}");
            sb.AppendLine(".envpoll-page main{box-sizing:border-box;width:100%;padding:22px 26px 178px;overflow:hidden}.envpoll-page h2{font-size:20px;margin-bottom:12px}.envpoll-page .subsection-title{font-size:13px;margin-bottom:5px}.envpoll-page .unit-label{text-align:right;margin-top:-6px}.envpoll-table{box-sizing:border-box;width:100%;max-width:100%;table-layout:fixed;border-collapse:collapse;margin-top:0;margin-bottom:14px}.envpoll-table th,.envpoll-table td{box-sizing:border-box;border:1px solid var(--table-border);padding:5px 6px;font-size:9.4px;line-height:1.18;overflow-wrap:break-word;word-break:normal}.envpoll-table th{background:var(--table-header-background-color);color:var(--table-header-color);font-weight:700}.envpoll-table tr:nth-child(even) td{background:var(--table-alt)}.envpoll-table td:nth-child(n+2),.envpoll-table th:nth-child(n+2){text-align:right}.envpoll-table td:first-child,.envpoll-table td:nth-child(2),.envpoll-table th:first-child,.envpoll-table th:nth-child(2){text-align:left}.envpoll-wide-table th,.envpoll-wide-table td{font-size:8.4px;padding:4px 4px;line-height:1.1}.envpoll-transposed-table td:first-child,.envpoll-transposed-table th:first-child{width:30%;text-align:left}.envpoll-data-issue ul{margin:12px 0 0;padding-left:18px;font-size:12px;line-height:1.45}");
            sb.AppendLine(".crime-page main{box-sizing:border-box;width:100%;padding:18px 22px 150px;overflow:hidden}.crime-page h2{font-size:18px;line-height:1.18;margin:0 0 8px}.crime-page h2:not(:first-of-type){margin-top:18px}.crime-page .section-label{margin-bottom:10px}.crime-page .unit-label{font-size:11px;text-align:right;margin-top:-5px;margin-bottom:4px}.crime-page .pdf-table{box-sizing:border-box;width:100%;max-width:100%;table-layout:fixed;margin-top:0;margin-bottom:12px}.crime-page .pdf-table th,.crime-page .pdf-table td{padding:5px 5px;font-size:9px;line-height:1.16;overflow-wrap:anywhere;word-break:normal}.crime-page .pdf-table td:nth-child(n+2),.crime-page .pdf-table th:nth-child(n+2){text-align:right}.crime-page .pdf-table td:first-child,.crime-page .pdf-table th:first-child{text-align:left}.crime-page .chart-wrap{margin-top:10px}.crime-page .svg-chart{max-width:100%;height:auto}");
            sb.AppendLine(".social-welfare-page main{box-sizing:border-box;width:100%;padding:18px 22px 150px;overflow:hidden}.social-welfare-page h2{font-size:18px;line-height:1.18;margin:0 0 8px}.social-welfare-page .section-label{margin-bottom:10px}.social-welfare-page .unit-label{font-size:11px;text-align:right;margin-top:-5px;margin-bottom:4px}.social-welfare-page .pdf-table{box-sizing:border-box;width:100%;max-width:100%;table-layout:fixed;margin-top:0;margin-bottom:12px}.social-welfare-page .pdf-table th,.social-welfare-page .pdf-table td{padding:5px 5px;font-size:9px;line-height:1.16;overflow-wrap:anywhere;word-break:normal}.social-welfare-page .pdf-table td:nth-child(n+3),.social-welfare-page .pdf-table th:nth-child(n+3){text-align:right}.social-welfare-page .pdf-table td:first-child,.social-welfare-page .pdf-table td:nth-child(2),.social-welfare-page .pdf-table th:first-child,.social-welfare-page .pdf-table th:nth-child(2){text-align:left}.social-welfare-page .chart-wrap{margin-top:10px}.social-welfare-page .svg-chart{max-width:100%;height:auto}");
            sb.AppendLine(".electoral-page main{box-sizing:border-box;width:100%;padding:18px 22px 150px;overflow:hidden}.electoral-page h2{font-size:18px;line-height:1.18;margin:0 0 8px}.electoral-page .section-label{margin-bottom:10px}.electoral-page .pdf-table{box-sizing:border-box;width:100%;max-width:100%;table-layout:fixed;margin-top:0;margin-bottom:12px}.electoral-page .pdf-table th,.electoral-page .pdf-table td{padding:5px 5px;font-size:9px;line-height:1.16;overflow-wrap:anywhere;word-break:normal}.electoral-page .pdf-table td:nth-child(n+6),.electoral-page .pdf-table th:nth-child(n+6){text-align:right}.electoral-page .pdf-table td:first-child,.electoral-page .pdf-table td:nth-child(2),.electoral-page .pdf-table td:nth-child(3),.electoral-page .pdf-table th:first-child,.electoral-page .pdf-table th:nth-child(2),.electoral-page .pdf-table th:nth-child(3){text-align:left}.electoral-page .chart-wrap{margin-top:10px}.electoral-page .svg-chart{max-width:100%;height:auto}");
            sb.AppendLine(".annexure-i-page main{box-sizing:border-box;width:100%;padding:18px 20px 150px;overflow:hidden}.annexure-i-page h2{font-size:18px;line-height:1.18;margin:0 0 8px}.annexure-i-page .section-label{margin-bottom:10px}.annexure-i-page .pdf-table{box-sizing:border-box;width:100%;max-width:100%;table-layout:fixed;margin-top:0;margin-bottom:12px}.annexure-i-page .pdf-table th,.annexure-i-page .pdf-table td{padding:4px 4px;font-size:8.4px;line-height:1.12;overflow-wrap:anywhere;word-break:normal}.annexure-i-page .pdf-table th{text-align:center;vertical-align:middle}.annexure-i-page .pdf-table td{text-align:left;vertical-align:top}");
            sb.AppendLine(".introduction-page main{box-sizing:border-box;width:100%;padding:24px 30px 154px;overflow:hidden}.introduction-page h1{font-size:20px;line-height:1.15;margin:0 0 18px;color:var(--heading-color)}.introduction-page h2{font-size:17px;line-height:1.2;margin:0 0 14px;color:var(--heading-color)}.introduction-page .about-district-title{text-align:center;margin:18px 0 18px}.intro-text p{font-size:12.6px;line-height:1.5;text-align:justify;margin:0 0 10px;color:#242424}.introduction-stats-page main{padding:20px 30px 190px}.introduction-stats-page h2{font-size:18px;line-height:1.18;margin-bottom:8px}.district-glance-title{white-space:nowrap}.intro-stats-table{margin-top:0;margin-bottom:0}.intro-stats-table td{padding:3px 6px;font-size:8.9px;line-height:1.1;border-left:0;border-right:0}.intro-stats-table td:first-child{width:38%;font-weight:700}.intro-stats-table td:nth-child(2){width:62%}.intro-stats-table tr:nth-child(even) td{background:#eeeeee}");
            sb.AppendLine(".administrative-page main{box-sizing:border-box;width:100%;padding:18px 22px 150px;overflow:hidden}.administrative-page h2{font-size:18px;line-height:1.18;margin:0 0 10px}.administrative-page h3{font-size:11px;line-height:1.18;margin:6px 0 4px}.administrative-chart-page .chart-wrap{margin-top:16px}.administrative-chart-page .svg-chart{max-width:100%;height:auto}.admin-map-image-wrap{height:720px;width:100%;display:flex;align-items:center;justify-content:center;overflow:hidden}.admin-map-image{max-width:100%;max-height:100%;object-fit:contain;display:block}.admin-map-placeholder{height:690px;border:1px solid #bfbfbf;background:linear-gradient(135deg,#f5f5f5,#e9e9e9);display:flex;flex-direction:column;align-items:center;justify-content:center;text-align:center;color:#666}.admin-map-placeholder strong{font-size:24px;color:#333;margin-bottom:8px}.admin-map-placeholder span{font-size:16px}.administrative-unit-page main{padding:18px 20px 142px}.administrative-unit-page h2{font-size:15px;margin-bottom:7px}.administrative-unit-page h3{font-size:9px;margin:4px 0 3px}.admin-unit-table{margin:0 0 6px!important}.admin-unit-table th,.admin-unit-table td{font-size:8px!important;padding:3px 4px!important;line-height:1.05!important}.admin-unit-table td:nth-child(n+2),.admin-unit-table th:nth-child(n+2){text-align:right}.admin-division{font-size:8.5px;margin:2px 0 6px}.admin-inline-title{background:#d9d9d9;font-size:8.4px;line-height:1.1;font-weight:700;padding:3px 4px;margin:3px 0 1px}.admin-inline-table{width:100%;border-collapse:collapse;table-layout:fixed;margin:0 0 5px}.admin-inline-table td{font-size:7.2px;line-height:1.08;padding:1px 4px;border:0;vertical-align:top;white-space:nowrap;overflow:hidden;text-overflow:clip}.admin-inline-table strong{font-weight:700}.admin-unit-chart{margin-top:8px}.admin-unit-chart .chart-title{font-size:10px;margin-bottom:2px}.admin-unit-chart .svg-chart{display:block;margin:0 auto}.administrative-subdist-page main{padding:15px 14px 138px}.administrative-subdist-page h2{font-size:11.5px;margin:0 0 4px}.admin-subdist-table{table-layout:fixed;margin-top:0!important}.admin-subdist-table th,.admin-subdist-table td{font-size:6.5px!important;line-height:1.03!important;padding:2px 4px!important;vertical-align:top;word-break:normal;overflow-wrap:anywhere}.admin-subdist-table th{text-align:center}.admin-subdist-table td{width:20%}.admin-subdist-group{font-weight:700}.admin-name-grid{display:grid;grid-template-columns:repeat(4,1fr);gap:2px 8px;font-size:7.6px;line-height:1.12;margin-bottom:5px}.administrative-list-page main{padding:12px 14px 138px}.administrative-list-page h2{font-size:11px;margin:0 0 4px}.administrative-list-page h3{font-size:9px;margin:4px 0 2px}.admin-panchayat-table{table-layout:fixed;margin-top:0!important}.admin-panchayat-table th,.admin-panchayat-table td{font-size:6.8px!important;line-height:1.05!important;padding:2px 4px!important;vertical-align:top;word-break:normal;overflow-wrap:anywhere}.admin-panchayat-table th{background:#d9d9d9!important;color:#111!important;text-align:center}.admin-panchayat-table tr:nth-child(even) td{background:#eeeeee}.admin-note{font-size:8.5px;line-height:1.25;margin:5px 0 0}.administrative-pop-size-page main{padding:14px 16px 138px}.administrative-pop-size-page h2{font-size:11.5px;margin:6px 0 4px}.admin-pop-year{font-size:7.4px;text-align:right;margin-top:-4px;margin-bottom:1px}.admin-pop-size-table{table-layout:fixed;margin-top:0!important;margin-bottom:24px!important}.admin-pop-size-table th,.admin-pop-size-table td{padding:2px 3px!important;font-size:7.1px!important;line-height:1.08!important;word-break:normal;overflow-wrap:anywhere}.admin-pop-size-table th{background:#d9d9d9!important;color:#111!important;text-align:center}.admin-pop-size-table thead tr:first-child th{font-weight:700}.admin-pop-size-table tr:nth-child(even) td{background:#eeeeee}.admin-pop-size-table td:nth-child(n+3){text-align:right}.admin-pop-size-table td:first-child,.admin-pop-size-table td:nth-child(2){text-align:left}");
            sb.AppendLine(".demographics-page main{box-sizing:border-box;width:100%;padding:18px 20px 150px;overflow:hidden}.demographics-page .section-label{font-size:12px;padding:4px 8px;margin-bottom:8px}.demographics-page h2{font-size:16px;line-height:1.16;margin:0 0 6px}.demographics-page h2:not(:first-of-type){margin-top:8px}.demographics-page h3{font-size:10px;line-height:1.15;margin:4px 0 2px}.demographics-page .unit-label{font-size:10px;text-align:right;margin-top:-4px;margin-bottom:3px}.demographics-table{margin-top:0!important;margin-bottom:8px!important;table-layout:fixed}.demographics-table th,.demographics-table td{padding:4px 4px!important;font-size:8.2px!important;line-height:1.1!important;word-break:normal;overflow-wrap:anywhere}.demographics-table td:nth-child(n+3),.demographics-table th:nth-child(n+3){text-align:right}.demographics-table td:first-child,.demographics-table td:nth-child(2),.demographics-table th:first-child,.demographics-table th:nth-child(2){text-align:left}.demographics-page .chart-wrap{margin-top:8px}.demographics-page .svg-chart{max-width:100%;height:auto}.demographics-wide-page main{padding:14px 16px 138px}.demographics-wide-page h2{font-size:14px;margin-bottom:5px}.demographics-wide-page .demographics-table th,.demographics-wide-page .demographics-table td{padding:3px 3px!important;font-size:7.4px!important;line-height:1.08!important}.demographics-age-page .demographics-table th,.demographics-age-page .demographics-table td{font-size:8px!important}.demographics-single-age-page .demographics-table th,.demographics-single-age-page .demographics-table td{font-size:7.6px!important}.demographics-mini-table{display:inline-table;width:32%;margin-right:1%;vertical-align:top}");
            sb.AppendLine(".demographics-religion-age-page main{padding:14px 12px 138px}.demographics-religion-age-page h2{font-size:12px;margin:0 0 4px}.demographics-religion-age-table{table-layout:fixed;margin-top:0!important}.demographics-religion-age-table th,.demographics-religion-age-table td{font-size:6.8px!important;line-height:1.05!important;padding:2px 3px!important;text-align:right!important;word-break:normal;overflow-wrap:anywhere}.demographics-religion-age-table th{background:#d9d9d9!important;color:#111!important;text-align:center!important}.demographics-religion-age-table td:first-child,.demographics-religion-age-table th:first-child{text-align:left!important;width:11%}.demographics-religion-age-table tr:nth-child(even) td{background:#eeeeee}");
            sb.AppendLine(".economy-page main{box-sizing:border-box;width:100%;padding:16px 18px 145px;overflow:hidden}.economy-page .section-label{font-size:12px;padding:4px 8px;margin-bottom:8px}.economy-page h2{font-size:14px;line-height:1.14;margin:0 0 5px}.economy-page h2:not(:first-of-type){margin-top:8px}.economy-page .unit-label{font-size:9.5px;text-align:right;margin-top:-4px;margin-bottom:2px}.economy-table{margin-top:0!important;margin-bottom:7px!important;table-layout:fixed}.economy-table th,.economy-table td{padding:3px 4px!important;font-size:7.8px!important;line-height:1.08!important;word-break:normal;overflow-wrap:anywhere}.economy-table td:nth-child(n+3),.economy-table th:nth-child(n+3){text-align:right}.economy-table td:first-child,.economy-table td:nth-child(2),.economy-table th:first-child,.economy-table th:nth-child(2){text-align:left}.economy-note{font-size:8px;line-height:1.2;margin:0 0 4px}.economy-page .chart-wrap{margin-top:6px}.economy-page .svg-chart{max-width:100%;height:auto}.economy-wide-page main{padding:13px 15px 138px}.economy-wide-page h2{font-size:12.5px;margin-bottom:4px}.economy-wide-page .economy-table th,.economy-wide-page .economy-table td{padding:2px 3px!important;font-size:6.8px!important;line-height:1.05!important}.economy-sector-table th{text-align:center}.economy-coop-page main{padding:12px 14px 132px}.economy-coop-page .economy-table th,.economy-coop-page .economy-table td{font-size:6.4px!important;padding:2px 3px!important;line-height:1.03!important}.economy-lead-bank-page main{padding:70px 42px 150px}.economy-lead-bank-page h2{font-size:18px}.economy-lead-table td{font-size:11px!important;padding:7px!important}.economy-lead-table td:first-child{width:26%;font-weight:700}");
            sb.AppendLine(".market-size-page main{box-sizing:border-box;width:100%;padding:14px 17px 138px;overflow:hidden}.market-size-page .section-label{font-size:12px;padding:4px 8px;margin-bottom:8px}.market-size-page h2{font-size:14px;line-height:1.15;margin:0 0 5px}.market-size-page .unit-label{font-size:9.5px;text-align:right;margin-top:-4px;margin-bottom:2px}.market-size-table{margin-top:0!important;margin-bottom:6px!important;table-layout:fixed}.market-size-table th,.market-size-table td{padding:2px 4px!important;font-size:7.25px!important;line-height:1.04!important;word-break:normal;overflow-wrap:anywhere}.market-size-table th:first-child,.market-size-table td:first-child{width:43%;text-align:left}.market-size-table td:nth-child(n+2),.market-size-table th:nth-child(n+2){text-align:right}");
            sb.AppendLine(".life-style-page main{box-sizing:border-box;width:100%;padding:16px 18px 145px;overflow:hidden}.life-style-page .section-label{font-size:12px;padding:4px 8px;margin-bottom:8px}.life-style-page h2{font-size:14px;line-height:1.15;margin:0 0 5px}.life-style-page h2:not(:first-of-type){margin-top:8px}.life-style-page .unit-label{font-size:9.5px;text-align:right;margin-top:-4px;margin-bottom:2px}.life-style-table{margin-top:0!important;margin-bottom:7px!important;table-layout:fixed}.life-style-table th,.life-style-table td{padding:3px 4px!important;font-size:7.7px!important;line-height:1.08!important;word-break:normal;overflow-wrap:anywhere}.life-style-table td:nth-child(n+3),.life-style-table th:nth-child(n+3){text-align:right}.life-style-table td:first-child,.life-style-table td:nth-child(2),.life-style-table th:first-child,.life-style-table th:nth-child(2){text-align:left}.life-style-page .chart-wrap{margin-top:7px}.life-style-page .svg-chart{max-width:100%;height:auto}.life-style-wide-page main{padding:13px 15px 138px}.life-style-wide-page h2{font-size:12.5px;margin-bottom:4px}.life-style-wide-page .life-style-table th,.life-style-wide-page .life-style-table td{padding:2px 3px!important;font-size:6.9px!important;line-height:1.05!important}.life-style-media-page main{padding:13px 15px 138px}.life-style-media-page h2{font-size:12px;margin-bottom:4px}.life-style-media-page .life-style-table th,.life-style-media-page .life-style-table td{font-size:6.6px!important;padding:2px 3px!important;line-height:1.04!important}.life-style-media-table td:nth-child(2),.life-style-media-table th:nth-child(2){text-align:left}");
            sb.AppendLine(".page:not(.cover-page):not(.contents-sample-page) main{font-size:10px!important;line-height:1.28!important}.page:not(.cover-page):not(.contents-sample-page) h2{font-size:16px!important;line-height:1.18!important;margin-bottom:8px!important}.page:not(.cover-page):not(.contents-sample-page) h3,.page:not(.cover-page):not(.contents-sample-page) .subsection-title,.page:not(.cover-page):not(.contents-sample-page) .unit-label{font-size:11px!important;line-height:1.18!important}.page:not(.cover-page):not(.contents-sample-page) .pdf-table th,.page:not(.cover-page):not(.contents-sample-page) .pdf-table td,.page:not(.cover-page):not(.contents-sample-page) .health-table th,.page:not(.cover-page):not(.contents-sample-page) .health-table td,.page:not(.cover-page):not(.contents-sample-page) .envpoll-table th,.page:not(.cover-page):not(.contents-sample-page) .envpoll-table td{font-size:9.5px!important;line-height:1.22!important;padding:4px 5px!important}.page:not(.cover-page):not(.contents-sample-page) .admin-inline-table td,.page:not(.cover-page):not(.contents-sample-page) .admin-name-grid,.page:not(.cover-page):not(.contents-sample-page) .admin-note,.page:not(.cover-page):not(.contents-sample-page) .economy-note{font-size:8.8px!important;line-height:1.18!important}.page:not(.cover-page):not(.contents-sample-page) .chart-title,.page:not(.cover-page):not(.contents-sample-page) .note-box,.page:not(.cover-page):not(.contents-sample-page) .error-box{font-size:11px!important;line-height:1.28!important}");
            sb.AppendLine(".introduction-stats-page main{padding:18px 30px 190px!important}.introduction-stats-page h1{font-size:18px!important;margin-bottom:8px!important}.introduction-stats-page h2{font-size:17px!important;margin-bottom:6px!important}.introduction-stats-page .intro-stats-table td{font-size:8px!important;line-height:1.02!important;padding:2px 5px!important}.introduction-stats-page .book-footer{bottom:12px!important}");
            sb.AppendLine(".page main>.section-label{display:block!important;width:100%!important;box-sizing:border-box!important;background:#d9d9d9!important;color:#111!important;font-family:'Courier New',monospace!important;font-size:18px!important;line-height:1.15!important;font-weight:700!important;padding:9px 8px!important;margin:0 0 12px!important;border-radius:0!important}.page main>.section-label.chapter-label{display:flex!important;align-items:center!important;justify-content:space-between!important}.chapter-label span+span{font-size:10px!important;font-family:Arial,sans-serif!important}");
            sb.AppendLine(".page:not(.cover-page) main{font-size:14px!important;line-height:1.35!important}.page:not(.cover-page) main p,.page:not(.cover-page) main li,.page:not(.cover-page) main .note-box,.page:not(.cover-page) main .error-box,.page:not(.cover-page) main .unit-label,.page:not(.cover-page) main .admin-note,.page:not(.cover-page) main .economy-note{font-size:14px!important;line-height:1.35!important}.page:not(.cover-page) main table th,.page:not(.cover-page) main table td,.page:not(.cover-page) main .pdf-table th,.page:not(.cover-page) main .pdf-table td,.page:not(.cover-page) main .health-table th,.page:not(.cover-page) main .health-table td,.page:not(.cover-page) main .envpoll-table th,.page:not(.cover-page) main .envpoll-table td{font-size:14px!important;line-height:1.35!important}");
            sb.AppendLine($":root{{--logo-color1:#0098CA;--logo-color2:#2C2B2A;--primary-color:#0098CA;--secondary-color:#2C2B2A;--paragraph-color:#4d4d4d;--heading-color:#111;--background-color:#0098CA;--page-background-color:#fff;--cover-background-color:#bbbbbb;--light-background-color:#eeeeee;--table-header-color:#023f53;--table-header-background-color:#67d9ff;--page-number-color:#fff;--primary:{theme.PrimaryColor};--heading:{theme.HeadingColor};--header-bg:{theme.HeaderBackgroundColor};--header-text:{theme.HeaderTextColor};--page-bg:{theme.PageBackgroundColor};--cover-bg:{theme.CoverBackgroundColor};--table-header-bg:{theme.TableHeaderBackgroundColor};--table-alt:{theme.TableRowAlternateColor};--table-border:{theme.TableBorderColor};--footer-bg:{theme.FooterShapeColor};--footer-text:{theme.FooterTextColor};--font-family:{theme.FontFamily};}}");
            sb.AppendLine("</style></head><body>");
            sb.AppendLine($"<script>window.__pageStart={pageNumberStart};</script>");
            return sb;
        }

        private static string EndHtml(StringBuilder sb)
        {
            sb.AppendLine("""
<script>
function factbookCanPackPage(page) {
    if (!page || page.classList.contains('cover-page')) return false;
    if (page.classList.contains('contents-page')) return false;
    if (page.classList.contains('administrative-page')) return false;
    if (page.querySelector('.error-box')) return false;
    return !!page.querySelector('main');
}
function factbookPageSignature(page) {
    const header = page.querySelector('.header');
    const label = page.querySelector('.section-label');
    const chapter = header ? (header.getAttribute('data-chapter') || header.innerText).replace(/\s+/g, ' ').trim() : '';
    const section = label ? label.innerText.replace(/\s+/g, ' ').trim() : '';
    return chapter + '|' + section;
}
function factbookNormalizeTitle(value) {
    return (value || '').replace(/\s+/g, ' ').replace(/\s+Contd\.?$/i, '').trim().toLowerCase();
}
function factbookEnsureChapterLabels() {
    document.querySelectorAll('.page').forEach(page => {
        if (page.classList.contains('cover-page')) return;
        const header = page.querySelector('.header');
        const main = page.querySelector('main');
        if (!header || !main) return;
        const chapter = (header.getAttribute('data-chapter') || '').replace(/\s+/g, ' ').trim();
        if (!chapter || chapter === 'Contents') return;

        let label = main.querySelector(':scope > .section-label');
        if (!label) {
            label = document.createElement('div');
            label.className = 'section-label';
            label.textContent = chapter;
            main.insertBefore(label, main.firstChild);
        } else if (label !== main.firstElementChild) {
            main.insertBefore(label, main.firstChild);
        }

        let next = label.nextElementSibling;
        while (next && next.nodeType === 1 && next.textContent.trim() === '') {
            next = next.nextElementSibling;
        }
        if (next && /^(H1|H2)$/i.test(next.tagName) &&
            factbookNormalizeTitle(next.textContent) === factbookNormalizeTitle(chapter)) {
            next.remove();
        }
    });
}
function factbookFits(page) {
    const main = page.querySelector('main');
    if (!main) return false;
    const pageBox = page.getBoundingClientRect();
    const footer = page.querySelector('.book-footer');
    const footerTop = footer ? footer.getBoundingClientRect().top - pageBox.top : page.clientHeight;
    const mainBox = main.getBoundingClientRect();
    const bottomLimit = Math.min(footerTop - 18, page.clientHeight - 24);
    return main.scrollHeight <= main.clientHeight + 2 && (mainBox.top - pageBox.top + main.scrollHeight) <= bottomLimit;
}
function factbookPackPages() {
    let changed = true;
    let pass = 0;
    while (changed && pass < 4) {
        changed = false;
        pass++;
        const pages = Array.from(document.querySelectorAll('.page'));
        for (let i = 0; i < pages.length - 1; i++) {
            const current = pages[i];
            const next = pages[i + 1];
            if (!factbookCanPackPage(current) || !factbookCanPackPage(next)) continue;
            if (factbookPageSignature(current) !== factbookPageSignature(next)) continue;

            const currentMain = current.querySelector('main');
            const nextMain = next.querySelector('main');
            if (!currentMain || !nextMain) continue;

            const movable = Array.from(nextMain.children).filter(el => {
                if (el.classList && el.classList.contains('section-label')) return false;
                return true;
            });
            if (movable.length === 0) continue;

            const moved = [];
            for (const node of movable) {
                currentMain.appendChild(node);
                moved.push(node);
            }

            if (factbookFits(current)) {
                next.remove();
                changed = true;
            } else {
                const nextLabel = nextMain.querySelector(':scope > .section-label');
                for (const node of moved.reverse()) {
                    if (nextLabel && nextLabel.nextSibling) {
                        nextMain.insertBefore(node, nextLabel.nextSibling);
                    } else if (nextLabel) {
                        nextMain.appendChild(node);
                    } else {
                        nextMain.insertBefore(node, nextMain.firstChild);
                    }
                }
            }
        }
    }
}
requestAnimationFrame(async () => {
    if (document.fonts && document.fonts.ready) {
        await document.fonts.ready.catch(() => {});
    }
    await Promise.all(Array.from(document.images).map(img => {
        if (img.complete && img.naturalWidth > 0) return Promise.resolve();
        if (img.decode) return img.decode().catch(() => {});
        return new Promise(resolve => {
            img.onload = resolve;
            img.onerror = resolve;
        });
    }));
    if (window.Chart && Chart.instances) {
        await new Promise(resolve => setTimeout(resolve, 350));
    }
    factbookEnsureChapterLabels();
    factbookPackPages();
    factbookEnsureChapterLabels();
    await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
    document.querySelectorAll('.page-number').forEach((el,i)=>el.textContent=String((window.__pageStart||1)+i));
    window.pdfReady=true;
});
</script>
""");
            sb.AppendLine("</body></html>");
            return sb.ToString();
        }

        private static string RenderHeader(string chapter, States? state, District? district)
        {
            return $"<header class='header' data-chapter='{Html(chapter)}'><div><strong>{Html(district?.Name ?? "District")} District</strong></div><div><span>{Html(state?.Name ?? "State")}</span><br><strong>District Factbook</strong></div></header>";
        }

        private static string RenderFooter()
        {
            return """
<div class='book-footer'>
    <div class='half-width' style='padding:0 20px;text-align:start;'>
        <svg class='footer-logo' viewBox='0 0 500 71' fill='none' xmlns='http://www.w3.org/2000/svg'>
            <path style='color: var(--logo-color2);' fill-rule='evenodd' clip-rule='evenodd' d='M55.5384 55.3969C50.3609 60.5835 43.5087 63.551 36.2781 63.8403V60.4927C36.2781 59.8985 35.7932 59.4126 35.201 59.4126H35.0476C34.4548 59.4126 33.9708 59.8985 33.9708 60.4927V63.8409C26.7299 63.5578 19.8662 60.5905 14.6815 55.3969C9.5656 50.2721 6.57261 43.4614 6.26381 36.2063H9.39247C9.98529 36.2063 10.4699 35.7202 10.4699 35.1259V34.9725C10.4699 34.3782 9.98529 33.893 9.39247 33.893H6.25968C6.52689 26.5711 9.52431 19.6915 14.6815 14.5257C19.8674 9.33083 26.7331 6.36269 33.9758 6.08107V8.608C33.9758 9.20228 34.4601 9.68751 35.0529 9.68751H35.206C35.7988 9.68751 36.2828 9.20228 36.2828 8.608V6.08166C43.5122 6.37245 50.3621 9.33999 55.5384 14.5257C60.696 19.6918 63.6934 26.5711 63.9606 33.893H60.378C59.7849 33.893 59.3003 34.3782 59.3003 34.9725V35.1259C59.3003 35.7202 59.7849 36.2063 60.378 36.2063H63.9565C63.6483 43.4614 60.6547 50.2721 55.5384 55.3969ZM68.6928 33.893H66.6106C66.3425 25.8485 63.0569 18.2852 57.3933 12.6113C51.7214 6.92978 44.2088 3.68328 36.2828 3.39013V1.07892C36.2828 0.485233 35.7988 0 35.206 0H35.0529C34.4601 0 33.9758 0.485233 33.9758 1.07892V3.38895C26.0365 3.67323 18.5086 6.92092 12.8267 12.6113C7.16336 18.2852 3.87779 25.8485 3.6097 33.893H1.07769C0.484577 33.893 0 34.3782 0 34.9725V35.1259C0 35.7202 0.484577 36.2063 1.07769 36.2063H3.61353C3.92439 44.1848 7.20465 51.6788 12.8267 57.3103C18.5068 63.0008 26.0329 66.2476 33.9708 66.5327V68.8271C33.9708 69.4208 34.4548 69.9066 35.0476 69.9066H35.201C35.7932 69.9066 36.2781 69.4208 36.2781 68.8271V66.5318C44.2047 66.2402 51.7202 62.9931 57.3933 57.3103C63.0156 51.6788 66.2959 44.1848 66.6061 36.2063H68.6928C69.285 36.2063 69.7696 35.7202 69.7696 35.1259V34.9725C69.7696 34.3782 69.285 33.893 68.6928 33.893Z' fill='currentColor' />
            <path style='color: var(--logo-color1);' d='M96.6682 16.7869C95.5298 16.7869 94.5455 16.3676 93.7413 15.541C92.9411 14.7163 92.5353 13.7207 92.5353 12.5835C92.5353 11.4461 92.9411 10.4505 93.7413 9.62575C94.5455 8.7992 95.5298 8.38016 96.6682 8.38016C97.8459 8.38016 98.8501 8.78768 99.6544 9.59236C100.456 10.3953 100.863 11.4024 100.863 12.5835C100.863 13.723 100.446 14.7186 99.622 15.5443C98.7991 16.3688 97.8043 16.7869 96.6682 16.7869ZM105.5 56.9619H88.3059V50.6264H93.4437V29.7806H88.3059V23.4141H100.488V50.6264H105.5V56.9619Z' fill='currentColor' />
            <path style='color: var(--logo-color1);' d='M147.827 56.9619H135.269V34.8995C135.269 32.8927 134.984 31.4447 134.423 30.5968C133.878 29.7735 132.996 29.3731 131.727 29.3731C128.951 29.3731 125.779 30.7606 122.296 33.4973V50.6267H127.966V56.9619H109.551V50.6267H115.346V29.7806H109.551V23.4141H122.296V27.1349C126.194 24.3733 129.924 22.9741 133.388 22.9741C136.409 22.9741 138.681 23.9292 140.14 25.814C141.583 27.676 142.313 30.596 142.313 34.4908V50.6267H147.827V56.9619Z' fill='currentColor' />
            <path style='color: var(--logo-color1);' d='M168.73 29.0587C166.812 29.0587 165.079 29.5758 163.577 30.5963C162.069 31.6202 160.861 32.9994 159.988 34.6977C159.115 36.3969 158.672 38.2391 158.672 40.1718C158.672 42.2495 159.124 44.1488 160.017 45.8149C160.907 47.4786 162.139 48.8058 163.677 49.7576C165.211 50.7095 166.952 51.1912 168.856 51.1912C170.794 51.1912 172.565 50.6687 174.119 49.6368C175.68 48.6016 176.923 47.2003 177.816 45.473C178.71 43.7425 179.163 41.8639 179.163 39.8904C179.163 37.8969 178.711 36.0517 177.818 34.4057C176.927 32.7627 175.676 31.447 174.098 30.4943C172.521 29.5413 170.715 29.0587 168.73 29.0587ZM167.633 57.5273C164.421 57.5273 161.542 56.7569 159.076 55.2412C156.612 53.7264 154.67 51.6362 153.305 49.0277C151.943 46.4248 151.252 43.5078 151.252 40.3606C151.252 37.1496 151.985 34.1483 153.431 31.4396C154.878 28.7325 156.908 26.5471 159.466 24.9481C162.026 23.3467 164.837 22.5347 167.82 22.5347C169.98 22.5347 172.058 22.9756 173.997 23.8473C175.76 24.6384 177.495 25.8583 179.163 27.4762V15.3747H172.804V9.10092H186.144V50.6261H192.096V56.9622H179.163V52.5493C175.92 55.8532 172.044 57.5273 167.633 57.5273Z' fill='currentColor' />
            <path style='color: var(--logo-color1);' d='M203.884 16.7869C202.745 16.7869 201.761 16.3676 200.957 15.541C200.156 14.7163 199.75 13.7219 199.75 12.5835C199.75 11.4461 200.156 10.4505 200.957 9.62575C201.761 8.7992 202.745 8.38016 203.884 8.38016C205.061 8.38016 206.065 8.78768 206.869 9.59236C207.672 10.3962 208.079 11.4033 208.079 12.5835C208.079 13.7219 207.661 14.7174 206.837 15.5443C206.014 16.3688 205.02 16.7869 203.884 16.7869ZM212.715 56.9619H195.521V50.6264H200.659V29.7806H195.521V23.4141H207.702V50.6264H212.715V56.9619Z' fill='currentColor' />
            <path style='color: var(--logo-color1);' d='M231.11 41.3937C229.476 41.3937 228.046 41.9147 226.861 42.9416C225.672 43.9738 225.094 45.2342 225.094 46.7948C225.094 48.2981 225.599 49.5106 226.636 50.4988C227.663 51.4799 229.01 51.976 230.641 51.976C233.693 51.976 236.602 50.6885 239.289 48.1491V44.5471C236.568 42.4549 233.818 41.3937 231.11 41.3937ZM229.764 57.5273C227.699 57.5273 225.782 57.0394 224.066 56.0784C222.353 55.1182 220.96 53.8141 219.926 52.2033C218.889 50.5854 218.364 48.7662 218.364 46.7948C218.364 44.6742 218.944 42.7581 220.089 41.0955C221.23 39.4389 222.791 38.1463 224.728 37.2497C226.658 36.3582 228.626 35.9049 230.579 35.9049C233.668 35.9049 236.596 36.7754 239.289 38.4912V35.4648C239.289 32.9796 238.768 31.1876 237.74 30.1355C236.713 29.088 234.978 28.5572 232.584 28.5572C230.883 28.5572 229.448 28.8669 228.314 29.4798C227.184 30.0918 226.234 31.0333 225.493 32.281L225.388 32.4595L218.634 30.7851L218.804 30.4671C220.223 27.8149 222.169 25.8072 224.588 24.4998C226.999 23.1957 229.9 22.5347 233.21 22.5347C237.67 22.5347 240.988 23.576 243.069 25.629C245.151 27.6837 246.207 30.9488 246.207 35.3378V50.6261H251.721V56.9622H239.947V53.2843C236.893 56.1002 233.471 57.5273 229.764 57.5273Z' fill='currentColor' />
            <path style='color: var(--logo-color1);' d='M271.151 57.527C269.585 57.527 268.024 57.2956 266.512 56.8399C265.206 56.4469 264.07 55.9631 263.13 55.4002V56.9619H256.806V45.1024H263.13V46.5129C263.42 47.965 264.27 49.1932 265.651 50.1075C267.048 51.0342 268.698 51.5056 270.555 51.5056C272.602 51.5056 274.228 51.1436 275.391 50.4317C276.523 49.7372 277.073 48.7313 277.073 47.3595C277.073 46.3941 276.65 45.6893 275.777 45.2035C274.846 44.6875 272.925 44.1423 270.064 43.5855L266.707 42.863C263.347 42.1854 260.842 40.9971 259.263 39.329C257.675 37.6525 256.868 35.4852 256.868 32.8906C256.868 30.7845 257.463 28.9582 258.635 27.46C259.798 25.9744 261.307 24.8414 263.119 24.095C264.918 23.3515 266.799 22.9741 268.707 22.9741C271.695 22.9741 274.274 23.5329 276.384 24.634V23.4141H282.582V34.9276H276.384V32.7278C274.573 30.1686 272.075 28.8705 268.958 28.8705C267.312 28.8705 265.953 29.2333 264.919 29.9506C263.905 30.6554 263.411 31.5342 263.411 32.6391C263.411 33.6214 263.778 34.3688 264.534 34.9235C265.319 35.5021 267.148 36.0234 269.973 36.4746L274.336 37.3233C280.95 38.5379 284.305 41.8518 284.305 47.1707C284.305 50.2827 283.083 52.8171 280.673 54.7048C278.285 56.5772 275.081 57.527 271.151 57.527Z' fill='currentColor' />
            <path style='color: var(--logo-color1);' d='M302.138 57.527C299.351 57.527 297.309 56.8035 296.068 55.3753C294.839 53.9583 294.214 51.5254 294.214 48.1444V29.7806H289.923V23.4141H294.214V18.5801L301.258 12.1364V23.4141H307.273V29.7806H301.258V46.7945C301.258 48.9503 301.544 49.799 301.784 50.1294C302.118 50.5913 302.694 50.8153 303.546 50.8153C304.659 50.8153 305.787 50.6193 306.902 50.2337L307.273 50.1054V56.5784L307.072 56.6366C305.049 57.2279 303.389 57.527 302.138 57.527Z' fill='currentColor' />
            <path style='color: var(--logo-color1);' d='M326.264 41.3937C324.63 41.3937 323.2 41.9147 322.015 42.9416C320.826 43.9738 320.247 45.2342 320.247 46.7948C320.247 48.2783 320.766 49.5242 321.789 50.4988C322.817 51.4799 324.164 51.976 325.794 51.976C328.847 51.976 331.755 50.6885 334.442 48.1491V44.5471C331.722 42.4549 328.972 41.3937 326.264 41.3937ZM324.918 57.5273C322.853 57.5273 320.935 57.0394 319.22 56.0784C317.507 55.1182 316.113 53.815 315.08 52.2033C314.043 50.5854 313.518 48.7662 313.518 46.7948C313.518 44.6742 314.098 42.7572 315.243 41.0955C316.384 39.4389 317.945 38.1463 319.882 37.2497C321.811 36.3582 323.78 35.9049 325.731 35.9049C328.822 35.9049 331.75 36.7754 334.442 38.4912V35.4648C334.442 32.9796 333.921 31.1876 332.894 30.1355C331.867 29.088 330.132 28.5572 327.736 28.5572C326.037 28.5572 324.602 28.8669 323.468 29.4798C322.339 30.0918 321.39 31.0333 320.647 32.281L320.541 32.4595L313.788 30.7851L313.958 30.4671C315.376 27.8149 317.321 25.8072 319.74 24.4998C322.152 23.1957 325.053 22.5347 328.363 22.5347C332.824 22.5347 336.142 23.576 338.223 25.629C340.305 27.6837 341.36 30.9488 341.36 35.3378V50.6261H346.874V56.9622H335.1V53.2843C332.047 56.1002 328.625 57.5273 324.918 57.5273Z' fill='currentColor' />
            <path style='color: var(--logo-color1);' d='M363.485 57.527C360.698 57.527 358.656 56.8035 357.417 55.3753C356.186 53.9583 355.563 51.5254 355.563 48.1444V29.7806H351.271V23.4141H355.563V18.5801L362.606 12.1364V23.4141H368.62V29.7806H362.606V46.7945C362.606 48.9503 362.893 49.799 363.132 50.1294C363.465 50.5913 364.041 50.8153 364.895 50.8153C366.007 50.8153 367.136 50.6193 368.249 50.2337L368.62 50.1054V56.5784L368.418 56.6366C366.397 57.2279 364.736 57.527 363.485 57.527Z' fill='currentColor' />
            <path style='color: var(--logo-color1);' fill-rule='evenodd' clip-rule='evenodd' d='M55.5391 55.3891C60.947 49.9718 63.9878 42.672 63.9878 34.9532C63.9878 27.2341 60.947 19.9349 55.5391 14.5176C50.0834 9.05177 42.769 6.04492 35.1108 6.04492C27.4525 6.04492 20.1382 9.05236 14.6822 14.5176C9.27426 19.9343 6.23438 27.2341 6.23438 34.9532C6.23438 42.672 9.27426 49.9718 14.6822 55.3891C20.1382 60.8543 27.4525 63.8612 35.1108 63.8612C42.769 63.8612 50.0834 60.8543 55.5391 55.3891Z' fill='currentColor' />
            <path style='color: var(--logo-color2);' d='M381.102 43.0887C381.102 37.9027 382.208 33.7236 384.41 30.5412C386.623 27.3686 389.708 25.7722 393.676 25.7722C395.553 25.7722 397.238 26.128 398.699 26.8295C400.17 27.5414 401.419 28.5683 402.444 29.9209L402.921 26.3721H407.975V66.384L412.826 67.2176V71.0002H397.268V67.2176L402.119 66.384V55.565C401.084 56.7748 399.866 57.69 398.445 58.3103C397.035 58.9205 395.421 59.2255 393.615 59.2355C389.687 59.2255 386.623 57.802 384.41 54.9547C382.208 52.1077 381.102 48.3556 381.102 43.709V43.0887ZM386.958 43.709C386.958 46.9626 387.617 49.6062 388.947 51.6196C390.276 53.6329 392.326 54.6397 395.107 54.6397C396.73 54.6397 398.11 54.2836 399.247 53.572C400.394 52.8601 401.348 51.8433 402.119 50.5318V34.3542C401.348 33.1441 400.384 32.178 399.237 31.4664C398.09 30.7546 396.73 30.3988 395.157 30.3988C392.367 30.3988 390.296 31.5781 388.967 33.9576C387.628 36.3267 386.958 39.367 386.958 43.0887V43.709Z' fill='currentColor' />
            <path style='color: var(--logo-color2);' d='M438.873 53.8362C437.868 55.565 436.559 56.8968 434.966 57.8324C433.373 58.768 431.536 59.2255 429.456 59.2355C425.965 59.2255 423.235 58.107 421.276 55.8599C419.318 53.6228 418.333 50.1249 418.333 45.3765V30.9886L414.649 30.1547V26.3721H424.189V45.4374C424.189 48.8742 424.696 51.2333 425.701 52.5247C426.715 53.8161 428.289 54.4668 430.43 54.4668C432.51 54.4668 434.235 54.0398 435.595 53.1958C436.945 52.3518 437.97 51.1621 438.67 49.6062V30.9886L434.357 30.1547V26.3721H444.526V54.0194L448.21 54.8531V58.6052H439.259L438.873 53.8362Z' fill='currentColor' />
            <path style='color: var(--logo-color2);' d='M453.311 54.8531L458.152 54.0194V30.9886L453.311 30.1547V26.3721H464.007V54.0194L468.858 54.8531V58.6052H453.311V54.8531ZM464.007 18.1258H458.152V12.1366H464.007V18.1258Z' fill='currentColor' />
            <path style='color: var(--logo-color2);' d='M481.419 54.0194H494.561L495.028 49.0471H500.001V58.6052H474.458V54.4973L491.852 31.019H480.08L479.633 35.9606H474.64V26.3721H499.016V30.3683L481.419 54.0194Z' fill='currentColor' />
            <path style='color: var(--logo-color2);' d='M44.0294 56.9687H26.8359V50.6314H31.974V29.7791H26.8359V23.4108H39.017V50.6314H44.0294V56.9687Z' fill='#FEFEFE' />
            <path style='color: var(--logo-color2);' d='M35.1979 20.5399C34.0598 20.5399 33.075 20.12 32.2719 19.2928C31.4714 18.4683 31.065 17.4728 31.065 16.3347C31.065 15.1967 31.4714 14.2014 32.2719 13.3764C33.0756 12.5492 34.0601 12.1299 35.1979 12.1299C36.3759 12.1299 37.3804 12.5377 38.1835 13.3424C38.9863 14.1462 39.3933 15.1536 39.3933 16.3347C39.3933 17.4739 38.9754 18.4698 38.1523 19.2955C37.3285 20.1212 36.3346 20.5399 35.1979 20.5399Z' fill='#FEFEFE' />
        </svg>
    </div>
    <div class='half-width shape position-relative'>
        <div class='page-number' style='position:absolute;right:20px;top:6px;font-size:16px;color:var(--page-number-color);'></div>
        <svg style='color: var(--background-color);' viewBox='0 0 616 50' fill='none' xmlns='http://www.w3.org/2000/svg'>
            <path d='M616 50L616 2.71064e-05L2.18557e-06 1.80143e-07L39 25L0 50L616 50Z' fill='currentColor' />
        </svg>
    </div>
</div>
""";
        }

        private static string RenderErrorPage(string title, string message, States? state, District? district)
        {
            return $"<section class='page'>{RenderHeader(title, state, district)}<main><h2>{Html(title)}</h2><div class='error-box'><strong>This section could not be rendered.</strong><p>{Html(message)}</p></div></main>{RenderFooter()}</section>";
        }

        private async Task RenderPdfAsync(IBrowser browser, string html, string outputPath, CancellationToken cancellationToken)
        {
            var page = await browser.NewPageAsync();
            try
            {
                await page.SetContentAsync(html, new PageSetContentOptions { WaitUntil = WaitUntilState.Load });
                await page.WaitForFunctionAsync("() => window.pdfReady === true", null, new() { Timeout = 15000 });
                await page.WaitForTimeoutAsync(250);
                await page.PdfAsync(new PagePdfOptions
                {
                    Path = outputPath,
                    Format = "A4",
                    PrintBackground = true,
                    PreferCSSPageSize = true
                });
            }
            finally
            {
                await page.CloseAsync();
            }
        }

        private static int CountPages(string pdfPath)
        {
            using var doc = PdfReader.Open(pdfPath, PdfDocumentOpenMode.Import);
            return doc.PageCount;
        }

        private static void MergePdfs(List<string> pdfPaths, string outputPath)
        {
            using var output = new PdfDocument();
            foreach (var path in pdfPaths.Where(File.Exists))
            {
                using var input = PdfReader.Open(path, PdfDocumentOpenMode.Import);
                for (var i = 0; i < input.PageCount; i++)
                    output.AddPage(input.Pages[i]);
            }
            output.Save(outputPath);
        }

        private async Task UpdateJobAsync(BookGenerationJob job, string status, string step, int progress, CancellationToken cancellationToken)
        {
            job.Status = status;
            job.CurrentStep = step;
            job.ProgressPercent = progress;
            job.StartedAt ??= DateTime.Now;
            await _context.SaveChangesAsync(cancellationToken);
        }

        private async Task AddLogAsync(int jobId, string level, string? chapter, string? blockCode, string message, Exception? ex, CancellationToken cancellationToken)
        {
            _context.BookGenerationLogs.Add(new BookGenerationLog
            {
                JobId = jobId,
                Level = level,
                Chapter = chapter,
                BlockCode = blockCode,
                Message = message,
                ExceptionDetail = ex?.ToString(),
                CreatedAt = DateTime.Now
            });
            await _context.SaveChangesAsync(cancellationToken);
        }

        private static string Html(string? value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return System.Net.WebUtility.HtmlEncode(value);
        }

        private sealed class MetricSpec
        {
            public string Title { get; }
            private string[] Aliases { get; }
            private bool UseBest { get; }
            private bool UsePercent { get; }

            private MetricSpec(string title, string[] aliases, bool useBest, bool usePercent)
            {
                Title = title;
                Aliases = aliases;
                UseBest = useBest;
                UsePercent = usePercent;
            }

            public static MetricSpec Number(string title, string[] aliases) => new(title, aliases, true, false);
            public static MetricSpec Compound(string title, string[] aliases) => new(title, aliases, false, false);
            public static MetricSpec Percent(string title, string[] aliases) => new(title, aliases, false, true);

            public string Render(JObject? row)
            {
                var parsed = MetricValue.Parse(RowValue(row, Aliases));
                if (UsePercent && parsed.Percent.HasValue) return parsed.Percent.Value.ToString("0.##");
                if (!UseBest && parsed.Number.HasValue && parsed.Percent.HasValue) return $"{parsed.Number.Value:0} ({parsed.Percent.Value:0.##})";
                if (parsed.Best.HasValue) return parsed.Best.Value.ToString("0.##");
                var derived = TryGetDerivedPercent(row, Title);
                if (derived.HasValue) return derived.Value.ToString("0.##");
                var raw = RowValue(row, Aliases);
                return string.IsNullOrWhiteSpace(raw) ? "-" : raw;
            }

            public decimal NumericValue(JObject? row)
            {
                var parsed = MetricValue.Parse(RowValue(row, Aliases));
                if (UsePercent && parsed.Percent.HasValue) return parsed.Percent.Value;
                if (!UseBest && parsed.Percent.HasValue) return parsed.Percent.Value;
                var derived = TryGetDerivedPercent(row, Title);
                if (derived.HasValue) return derived.Value;
                return parsed.Best ?? 0;
            }
        }

        private readonly record struct MetricValue(decimal? Number, decimal? Percent)
        {
            public decimal? Best => Percent ?? Number;

            public static MetricValue Parse(string? value)
            {
                if (string.IsNullOrWhiteSpace(value)) return new MetricValue(null, null);
                value = value.Trim();
                if (decimal.TryParse(value, out var direct))
                    return new MetricValue(direct, null);

                decimal? number = null;
                decimal? percent = null;
                var open = value.IndexOf('(');
                var close = value.IndexOf(')');
                if (open > 0)
                {
                    var left = value[..open].Replace(",", "").Trim();
                    if (decimal.TryParse(left, out var leftValue))
                        number = leftValue;
                    if (close > open + 1)
                    {
                        var inside = value.Substring(open + 1, close - open - 1).Replace("%", "").Trim();
                        if (decimal.TryParse(inside, out var insideValue))
                            percent = insideValue;
                    }
                }
                else
                {
                    var cleaned = value.Replace(",", "").Replace("%", "").Trim();
                    if (decimal.TryParse(cleaned, out var cleanedValue))
                        number = cleanedValue;
                }

                return new MetricValue(number, percent);
            }
        }

        private sealed record ChartSeries(string Name, string Color, Func<JObject, decimal?> Selector);
        private sealed record ChartData(string Name, string Color, decimal[] Values);

        private record ChapterRenderRequest(string FileCode, string Title, CreateFactBookDetails? Detail, CreateFactBookDetails? SecondaryDetail = null);
        private record ChapterPageRange(string Title, int PageCount);
        private record AdministrativeNameEntry(string Text, bool IsGroup);
        private record WorkbookSheetData(string Name, List<JObject> Rows);
        private record ContentsEntry(string Section, string Heading);
        private record ContentsSection(string Section, List<string> Headings);
        private record CrimeMetricRow(string Particulars, string DistrictValue, string StateValue, string IndiaValue);
        private record IndustryBroadActivitySection(string Category, string Activity, JObject? DistrictRow, JObject? StateRow, JObject? IndiaRow);
    }
}

