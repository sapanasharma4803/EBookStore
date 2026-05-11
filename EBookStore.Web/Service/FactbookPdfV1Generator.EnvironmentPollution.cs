using System.Text;
using EBookStore.Web.Models;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json.Linq;

namespace EBookStore.Web.Service
{
    public partial class FactbookPdfV1Generator
    {
        private string BuildEnvironmentPollutionHtml(CreateFactBookDetails? detail, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml("Environment and Pollution", theme, pageNumberStart);
            var sheets = NormalizeEnvironmentPollutionSheets(ExtractWorksheets(detail?.UploadExcelData));

            if (detail == null || sheets.Count == 0)
            {
                sb.AppendLine(RenderErrorPage("Environment and Pollution", "No uploaded JSON data was found for Environment and Pollution.", state, district));
                return EndHtml(sb);
            }

            if (!HasEnvironmentPollutionValueColumns(sheets))
            {
                sb.AppendLine(RenderEnvironmentPollutionDataIssuePage(state, district, sheets));
                return EndHtml(sb);
            }

            var byName = sheets
                .GroupBy(x => GetEnvironmentPollutionDisplayName(x.Name), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(x => x.Key, x => x.First().Rows, StringComparer.OrdinalIgnoreCase);
            var chartConfigs = _context.PdfChartConfigs.AsNoTracking()
                .Where(x => x.BlockCode.StartsWith("V1_ENVPOLL_"))
                .ToDictionary(x => x.BlockCode, StringComparer.OrdinalIgnoreCase);
            EnsureEnvironmentPollutionDefaultChartConfigs(chartConfigs);

            AppendEnvironmentPollutionOpeningPage(sb, state, district, byName, chartConfigs);
            AppendEnvironmentPollutionMetricPages(sb, state, district, "Wastelands by Category", GetRows(byName, "Wastelands by Category"), 24, chartConfigs.GetValueOrDefault("V1_ENVPOLL_WASTELANDS_DISTRICT_CHART"));
            AppendEnvironmentPollutionForestRainfallPage(sb, state, district, byName, chartConfigs);
            AppendEnvironmentPollutionWeatherLocationPage(sb, state, district, byName, chartConfigs);
            AppendEnvironmentPollutionMetricPages(sb, state, district, "Ground Water Resources Availability, Utilization and Stage of Development", GetRows(byName, "Ground Water Resources Availability, Utilization and Stage of Development"), 15, chartConfigs.GetValueOrDefault("V1_ENVPOLL_GROUND_WATER_EXTRACTION_CHART"), "Particulars");
            AppendEnvironmentPollutionWaterLevelPages(sb, state, district, byName, chartConfigs);

            return EndHtml(sb);
        }

        private static readonly string[] EnvironmentPollutionOrder =
        {
            "Geographical Area",
            "Wastelands by Category",
            "Forest Cover by Type",
            "Rainfall",
            "Month-wise Actual Rainfall",
            "Maximum and Minimum Temperature",
            "Latitude, Longitude and Altitude",
            "Ground Water Resources Availability, Utilization and Stage of Development",
            "Fluctuation and Their Frequency of Depth to Water Level",
            "Well Frequency for Different Ranges of Depth to Water Level"
        };

        private static List<WorkbookSheetData> NormalizeEnvironmentPollutionSheets(List<WorkbookSheetData> sheets)
        {
            if (sheets.Count != 1 || !Matches(sheets[0].Name, "Data"))
                return sheets.Where(x => x.Rows.Count > 0).ToList();

            var grouped = new List<WorkbookSheetData>();
            var currentName = "";
            var currentRows = new List<JObject>();

            foreach (var row in sheets[0].Rows)
            {
                var rowGroupName = GetEnvironmentPollutionFlatRowGroupName(row);
                if (!string.IsNullOrWhiteSpace(rowGroupName) && !Matches(rowGroupName, currentName))
                {
                    if (currentRows.Count > 0)
                        grouped.Add(new WorkbookSheetData(currentName, currentRows));

                    currentName = rowGroupName;
                    currentRows = new List<JObject>();
                }

                currentRows.Add(row);
            }

            if (currentRows.Count > 0)
                grouped.Add(new WorkbookSheetData(string.IsNullOrWhiteSpace(currentName) ? "Environment and Pollution" : currentName, currentRows));

            return grouped.Where(x => x.Rows.Count > 0).ToList();
        }

        private static string GetEnvironmentPollutionFlatRowGroupName(JObject row)
        {
            var prop = row.Properties()
                .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.Name) && !IsEnvironmentPollutionFootnoteColumn(x.Name));
            return prop?.Name?.Trim() ?? "";
        }

        private static string GetEnvironmentPollutionDisplayName(string sheetName)
        {
            var normalized = sheetName.Replace("_", " ").Trim();
            return normalized switch
            {
                var x when x.Contains("Geographical Area", StringComparison.OrdinalIgnoreCase) => "Geographical Area",
                var x when x.Contains("Wastelands", StringComparison.OrdinalIgnoreCase) => "Wastelands by Category",
                var x when x.Contains("Forest Cover", StringComparison.OrdinalIgnoreCase) => "Forest Cover by Type",
                var x when Matches(x, "Rainfall") => "Rainfall",
                var x when x.Contains("MonthlyRainfal", StringComparison.OrdinalIgnoreCase) || x.Contains("Month wise Actual Rainfall", StringComparison.OrdinalIgnoreCase) => "Month-wise Actual Rainfall",
                var x when x.Contains("MMTemperature", StringComparison.OrdinalIgnoreCase) || x.Contains("Maximum and Minimum Temperature", StringComparison.OrdinalIgnoreCase) => "Maximum and Minimum Temperature",
                var x when x.Contains("Latitude Longitude Altitude", StringComparison.OrdinalIgnoreCase) => "Latitude, Longitude and Altitude",
                var x when x.Contains("GWRAU", StringComparison.OrdinalIgnoreCase) || x.Contains("Ground Water Resources", StringComparison.OrdinalIgnoreCase) => "Ground Water Resources Availability, Utilization and Stage of Development",
                var x when x.Contains("FTFD", StringComparison.OrdinalIgnoreCase) || x.Contains("Well Frequency", StringComparison.OrdinalIgnoreCase) => "Well Frequency for Different Ranges of Depth to Water Level",
                var x when x.Contains("WFDRD", StringComparison.OrdinalIgnoreCase) || x.Contains("Fluctuation and Their Frequency", StringComparison.OrdinalIgnoreCase) => "Fluctuation and Their Frequency of Depth to Water Level",
                _ => sheetName
            };
        }

        private static bool HasEnvironmentPollutionValueColumns(List<WorkbookSheetData> sheets)
        {
            return sheets.Any(sheet =>
            {
                var headers = BuildEnvironmentPollutionHeaders(sheet.Rows);
                return headers.Any(IsEnvironmentPollutionIdentityColumn)
                    && headers.Any(x => !IsEnvironmentPollutionIdentityColumn(x))
                    && sheet.Rows.Any(row => headers.Count(header => !string.IsNullOrWhiteSpace(ScalarToString(row[header]))) > 1);
            });
        }

        private static string RenderEnvironmentPollutionDataIssuePage(States? state, District? district, List<WorkbookSheetData> sheets)
        {
            var sectionNames = sheets
                .Select(x => GetEnvironmentPollutionDisplayName(x.Name))
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(18)
                .ToList();

            var sb = new StringBuilder();
            sb.AppendLine("<section class='page envpoll-page'>");
            sb.AppendLine(RenderHeader("Environment and Pollution", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Environment and Pollution</div>");
            sb.AppendLine("<h2>Environment and Pollution</h2>");
            sb.AppendLine("<div class='error-box envpoll-data-issue'>");
            sb.AppendLine("<strong>Environment and Pollution JSON data is incomplete.</strong>");
            sb.AppendLine("<p>The uploaded JSON contains section names/placeholders, but it does not contain enough numeric table columns to render the chapter. Update <strong>envpolljson.txt</strong> or the DB UploadExcelData with the full Excel-to-JSON output, then generate the PDF again.</p>");
            if (sectionNames.Count > 0)
            {
                sb.AppendLine("<p>Detected sections:</p><ul>");
                foreach (var sectionName in sectionNames)
                    sb.AppendLine($"<li>{Html(sectionName)}</li>");
                sb.AppendLine("</ul>");
            }
            sb.AppendLine("</div>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
            return sb.ToString();
        }

        private void AppendEnvironmentPollutionOpeningPage(StringBuilder sb, States? state, District? district, Dictionary<string, List<JObject>> byName, Dictionary<string, PdfChartConfig> chartConfigs)
        {
            sb.AppendLine("<section class='page envpoll-page'>");
            sb.AppendLine(RenderHeader("Environment and Pollution", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Environment and Pollution</div>");
            AppendEnvironmentPollutionGeoTable(sb, state, district, "Geographical Area", GetRows(byName, "Geographical Area"));
            AppendEnvironmentPollutionChart(sb, chartConfigs.GetValueOrDefault("V1_ENVPOLL_GEO_AREA_CHART"), GetRows(byName, "Geographical Area"), state, district);
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEnvironmentPollutionForestRainfallPage(StringBuilder sb, States? state, District? district, Dictionary<string, List<JObject>> byName, Dictionary<string, PdfChartConfig> chartConfigs)
        {
            sb.AppendLine("<section class='page envpoll-page'>");
            sb.AppendLine(RenderHeader("Environment and Pollution", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Environment and Pollution</div>");
            var forestRows = GetRows(byName, "Forest Cover by Type");
            AppendEnvironmentPollutionGeoTable(sb, state, district, "Forest Cover by Type", forestRows);
            AppendEnvironmentPollutionForestPercentageChart(sb, state, district, forestRows, chartConfigs.GetValueOrDefault("V1_ENVPOLL_FOREST_COVER_TYPE_CHART"));
            AppendEnvironmentPollutionRainfallTable(sb, state, district, GetRows(byName, "Rainfall"));
            AppendEnvironmentPollutionChart(sb, chartConfigs.GetValueOrDefault("V1_ENVPOLL_RAINFALL_ANNUAL_CHART"), GetRows(byName, "Rainfall"), state, district);
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEnvironmentPollutionWeatherLocationPage(StringBuilder sb, States? state, District? district, Dictionary<string, List<JObject>> byName, Dictionary<string, PdfChartConfig> chartConfigs)
        {
            sb.AppendLine("<section class='page envpoll-page'>");
            sb.AppendLine(RenderHeader("Environment and Pollution", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Environment and Pollution</div>");
            AppendEnvironmentPollutionMonthlyRainfallTable(sb, district, GetRows(byName, "Month-wise Actual Rainfall"));
            AppendEnvironmentPollutionChart(sb, chartConfigs.GetValueOrDefault("V1_ENVPOLL_MONTHLY_RAINFALL_CHART"), GetRows(byName, "Month-wise Actual Rainfall"), state, district);
            AppendEnvironmentPollutionLatitudeTable(sb, state, district, GetRows(byName, "Latitude, Longitude and Altitude"));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEnvironmentPollutionMetricPages(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, int metricsPerPage, PdfChartConfig? chartConfig = null, string firstHeader = "Category")
        {
            var headers = BuildEnvironmentPollutionHeaders(rows);
            var metricHeaders = headers.Where(x => !IsEnvironmentPollutionIdentityColumn(x)).ToList();
            if (rows.Count == 0 || metricHeaders.Count == 0) return;

            var pageCount = (int)Math.Ceiling(metricHeaders.Count / (double)metricsPerPage);
            for (var pageIndex = 0; pageIndex < pageCount; pageIndex++)
            {
                var pageMetrics = metricHeaders.Skip(pageIndex * metricsPerPage).Take(metricsPerPage).ToList();
                sb.AppendLine("<section class='page envpoll-page'>");
                sb.AppendLine(RenderHeader("Environment and Pollution", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Environment and Pollution</div>");
                sb.AppendLine($"<h2>{Html(title)}</h2>");
                if (pageIndex > 0)
                    sb.AppendLine("<div class='subsection-title'>Contd...</div>");
                AppendEnvironmentPollutionUnit(sb, rows);
                sb.AppendLine(RenderEnvironmentPollutionMetricTable(state, district, firstHeader, pageMetrics, rows));
                if (pageIndex == 0)
                    AppendEnvironmentPollutionChart(sb, chartConfig, rows, state, district);
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private void AppendEnvironmentPollutionWaterLevelPages(StringBuilder sb, States? state, District? district, Dictionary<string, List<JObject>> byName, Dictionary<string, PdfChartConfig> chartConfigs)
        {
            var fluctuationRows = GetRows(byName, "Fluctuation and Their Frequency of Depth to Water Level");
            var fluctuationHeaders = BuildEnvironmentPollutionHeaders(fluctuationRows);
            if (fluctuationRows.Count > 0 && fluctuationHeaders.Count > 1)
            {
                var displayHeaders = BuildEnvironmentPollutionWaterLevelHeaders(fluctuationHeaders);
                AppendEnvironmentPollutionWaterLevelPage(sb, state, district, "Fluctuation and Their Frequency of Depth to Water Level", fluctuationRows, displayHeaders.Take(14).ToList(), false, chartConfigs.GetValueOrDefault("V1_ENVPOLL_DEPTH_WATER_LEVEL_CHART"));
                AppendEnvironmentPollutionWaterLevelPage(sb, state, district, "Fluctuation and Their Frequency of Depth to Water Level", fluctuationRows, displayHeaders.Take(1).Concat(displayHeaders.Skip(14)).Distinct().ToList(), true);
            }

            var wellRows = GetRows(byName, "Well Frequency for Different Ranges of Depth to Water Level");
            var wellHeaders = BuildEnvironmentPollutionHeaders(wellRows);
            if (wellRows.Count > 0 && wellHeaders.Count > 1)
            {
                var displayHeaders = BuildEnvironmentPollutionWaterLevelHeaders(wellHeaders);
                AppendEnvironmentPollutionWaterLevelPage(sb, state, district, "Well Frequency for Different Ranges of Depth to Water Level", wellRows, displayHeaders.Take(14).ToList(), false, chartConfigs.GetValueOrDefault("V1_ENVPOLL_WATER_LEVEL_FLUCTUATION_CHART"));
                AppendEnvironmentPollutionWaterLevelPage(sb, state, district, "Well Frequency for Different Ranges of Depth to Water Level", wellRows, displayHeaders.Take(1).Concat(displayHeaders.Skip(14)).Distinct().ToList(), true);
            }
        }

        private void AppendEnvironmentPollutionWaterLevelPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, List<string> headers, bool continued, PdfChartConfig? chartConfig = null)
        {
            if (headers.Count <= 1) return;
            sb.AppendLine("<section class='page envpoll-page'>");
            sb.AppendLine(RenderHeader("Environment and Pollution", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Environment and Pollution</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            if (continued)
                sb.AppendLine("<div class='subsection-title'>Contd...</div>");
            AppendEnvironmentPollutionUnit(sb, rows);
            sb.AppendLine(RenderEnvironmentPollutionTable(headers, rows, "envpoll-wide-table"));
            AppendEnvironmentPollutionChart(sb, chartConfig, rows, state, district);
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEnvironmentPollutionChart(StringBuilder sb, PdfChartConfig? chartConfig, List<JObject> rows, States? state, District? district)
        {
            var chart = RenderConfiguredChart(chartConfig, FilterEnvironmentPollutionDataRows(rows, BuildEnvironmentPollutionHeaders(rows)), state, district);
            if (!string.IsNullOrWhiteSpace(chart))
                sb.AppendLine(chart);
        }

        private static void EnsureEnvironmentPollutionDefaultChartConfigs(Dictionary<string, PdfChartConfig> chartConfigs)
        {
            void Add(string code, string title, string labels, string series, int height = 280)
            {
                if (chartConfigs.ContainsKey(code)) return;
                chartConfigs[code] = new PdfChartConfig
                {
                    BlockCode = code,
                    ChartTitle = title,
                    ChartType = "bar",
                    FixedLabelsJson = labels,
                    SeriesJson = series,
                    HeightPx = height
                };
            }

            Add("V1_ENVPOLL_GEO_AREA_CHART", "Geographical Area", "[\"District\",\"State\",\"India\"]",
                "[{\"name\":\"Total\",\"color\":\"#5b9bd5\",\"path\":\"Total\"},{\"name\":\"Rural\",\"color\":\"#70ad47\",\"path\":\"Rural\"},{\"name\":\"Urban\",\"color\":\"#ed7d31\",\"path\":\"Urban\"}]", 260);
            Add("V1_ENVPOLL_WASTELANDS_DISTRICT_CHART", "Wastelands by Category",
                "[\"Land with Dense Scrub\",\"Land with Open Scrub\",\"Land Affected by Salinity/Alkalinity (Medium)\",\"Land Affected by Salinity/Alkalinity (Strong)\",\"Industrial wastelands\",\"Total\"]",
                "[{\"name\":\"District\",\"color\":\"#5b9bd5\",\"paths\":[\"Land with Dense Scrub\",\"Land with Open Scrub\",\"Land Affected by Salinity/Alkalinity (Medium)\",\"Land Affected by Salinity/Alkalinity (Strong)\",\"Industrial wastelands\",\"Total\"]}]", 260);
            Add("V1_ENVPOLL_RAINFALL_ANNUAL_CHART", "Annual Rainfall", "[\"District\",\"State\",\"India\"]",
                "[{\"name\":\"Actual\",\"color\":\"#5b9bd5\",\"path\":\"Annual - Actual\"},{\"name\":\"Normal\",\"color\":\"#ed7d31\",\"path\":\"Annual - Normal\"}]", 260);
            Add("V1_ENVPOLL_MONTHLY_RAINFALL_CHART", "Month-wise Actual Rainfall",
                "[\"Jan.\",\"Feb.\",\"Mar.\",\"Apr.\",\"May\",\"June\",\"July\",\"Aug.\",\"Sep.\",\"Oct.\",\"Nov.\",\"Dec.\"]",
                "[{\"name\":\"Rainfall\",\"color\":\"#5b9bd5\",\"paths\":[\"Jan.\",\"Feb.\",\"Mar.\",\"Apr.\",\"May\",\"June\",\"July\",\"Aug.\",\"Sep.\",\"Oct.\",\"Nov.\",\"Dec.\"]}]", 260);
            Add("V1_ENVPOLL_GROUND_WATER_EXTRACTION_CHART", "Ground Water Extraction",
                "[\"Irrigation\",\"Industrial\",\"Domestic\",\"Total\"]",
                "[{\"name\":\"District\",\"color\":\"#5b9bd5\",\"paths\":[\"II. Current Annual Ground Water Extraction - Irrigation\",\"II. Current Annual Ground Water Extraction - Industrial\",\"II. Current Annual Ground Water Extraction - Domestic\",\"II. Current Annual Ground Water Extraction - Total\"]}]", 260);
            Add("V1_ENVPOLL_DEPTH_WATER_LEVEL_CHART", "Wells by Depth to Water Level",
                "[\"0-5\",\"5-10\",\"10-15\",\">15\"]",
                "[{\"name\":\"Wells\",\"color\":\"#5b9bd5\",\"paths\":[\"Number and Percentage of Wells Showing Depth to Water Level (Mbgl) in Range of - 0-5\",\"Number and Percentage of Wells Showing Depth to Water Level (Mbgl) in Range of - 5-10\",\"Number and Percentage of Wells Showing Depth to Water Level (Mbgl) in Range of - 10-15\",\"Number and Percentage of Wells Showing Depth to Water Level (Mbgl) in Range of - >15\"]},{\"name\":\"Percentage\",\"color\":\"#ed7d31\",\"paths\":[\"Number and Percentage of Wells Showing Depth to Water Level (Mbgl) in Range of - %_4\",\"Number and Percentage of Wells Showing Depth to Water Level (Mbgl) in Range of - %_5\",\"Number and Percentage of Wells Showing Depth to Water Level (Mbgl) in Range of - %_6\",\"Number and Percentage of Wells Showing Depth to Water Level (Mbgl) in Range of - %_7\"]}]", 260);
            Add("V1_ENVPOLL_WATER_LEVEL_FLUCTUATION_CHART", "Water Level Fluctuation",
                "[\"Rise 0-2\",\"Rise 2-4\",\"Rise >4\",\"Fall 0-2\",\"Fall 2-4\",\"Fall >4\"]",
                "[{\"name\":\"Percentage\",\"color\":\"#5b9bd5\",\"paths\":[\"Number and Percentage of Wells Showing Fluctuation\",\"Number and Percentage of Wells Showing Fluctuation_2\",\"Number and Percentage of Wells Showing Fluctuation_3\",\"Number and Percentage of Wells Showing Fluctuation_4\",\"Number and Percentage of Wells Showing Fluctuation_5\",\"Number and Percentage of Wells Showing Fluctuation_6\"]}]", 260);
        }

        private void AppendEnvironmentPollutionForestPercentageChart(StringBuilder sb, States? state, District? district, List<JObject> rows, PdfChartConfig? fallbackConfig)
        {
            sb.AppendLine("<h2>Percentage of Forest Cover</h2>");
            var labels = new[] { "Very Dense Forest", "Moderate Dense Forest", "Open Forest" };
            decimal Percent(JObject? row, string key)
            {
                var total = ToDecimal(EnvironmentPollutionValueOrDash(row, "Total"));
                var value = ToDecimal(EnvironmentPollutionValueOrDash(row, key));
                return total > 0 ? Math.Round(value / total * 100m, 2) : 0m;
            }

            var districtRow = FindEnvironmentPollutionGeoRow(rows, state?.Name, district?.Name);
            var stateRow = FindEnvironmentPollutionGeoRow(rows, state?.Name, null);
            var indiaRow = FindEnvironmentPollutionGeoRow(rows, "India", null);
            var series = new List<ChartData>
            {
                new(district?.Name ?? "District", "#5b9bd5", labels.Select(x => Percent(districtRow, x)).ToArray()),
                new(state?.Name ?? "State", "#70ad47", labels.Select(x => Percent(stateRow, x)).ToArray()),
                new("India", "#ed7d31", labels.Select(x => Percent(indiaRow, x)).ToArray())
            };
            if (series.SelectMany(x => x.Values).Any(x => x > 0))
                sb.AppendLine(RenderSvgGroupedBarChart(fallbackConfig?.ChartTitle ?? "Percentage of Forest Cover", labels, series, fallbackConfig?.HeightPx ?? 280));
        }

        private void AppendEnvironmentPollutionMonthlyRainfallTable(StringBuilder sb, District? district, List<JObject> rows)
        {
            var row = rows.FirstOrDefault(x => !string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts"))) ?? rows.FirstOrDefault();
            if (row == null) return;

            var months = new[] { "Jan.", "Feb.", "Mar.", "Apr.", "May", "June", "July", "Aug.", "Sep.", "Oct.", "Nov.", "Dec.", "Annual" };
            sb.AppendLine("<h2>Month-wise Actual Rainfall</h2>");
            AppendEnvironmentPollutionUnit(sb, rows);
            sb.AppendLine("<table class='pdf-table compact-table envpoll-table envpoll-wide-table'><thead><tr><th>District</th>");
            foreach (var month in months)
                sb.AppendLine($"<th>{Html(month)}</th>");
            sb.AppendLine("</tr></thead><tbody><tr>");
            sb.AppendLine($"<td>{Html(district?.Name ?? EnvironmentPollutionValueOrDash(row, "District", "Districts"))}</td>");
            foreach (var month in months)
                sb.AppendLine($"<td>{Html(EnvironmentPollutionValueOrDash(row, month))}</td>");
            sb.AppendLine("</tr></tbody></table>");
        }

        private void AppendEnvironmentPollutionLatitudeTable(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var row = FindEnvironmentPollutionGeoRow(rows, state?.Name, district?.Name)
                ?? rows.FirstOrDefault(x => !string.IsNullOrWhiteSpace(RowValue(x, "Latitude", "Longitude", "Altitude")))
                ?? rows.FirstOrDefault();
            if (row == null) return;

            var headers = new[] { "Latitude", "Longitude", "Altitude" };
            sb.AppendLine("<h2>Latitude, Longitude and Altitude</h2>");
            sb.AppendLine("<table class='pdf-table compact-table envpoll-table'><thead><tr>");
            foreach (var header in headers)
                sb.AppendLine($"<th>{Html(header)}</th>");
            sb.AppendLine("</tr></thead><tbody><tr>");
            foreach (var header in headers)
                sb.AppendLine($"<td>{Html(EnvironmentPollutionValueOrDash(row, header))}</td>");
            sb.AppendLine("</tr></tbody></table>");
        }

        private void AppendEnvironmentPollutionGeoTable(StringBuilder sb, States? state, District? district, string title, List<JObject> rows)
        {
            var headers = BuildEnvironmentPollutionHeaders(rows);
            var metrics = headers.Where(x => !IsEnvironmentPollutionIdentityColumn(x)).ToList();
            if (rows.Count == 0 || metrics.Count == 0) return;

            sb.AppendLine($"<h2>{Html(title)}</h2>");
            AppendEnvironmentPollutionUnit(sb, rows);
            sb.AppendLine(RenderEnvironmentPollutionGeoTable(state, district, rows, metrics));
        }

        private void AppendEnvironmentPollutionPercentageForestTable(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var districtRow = FindEnvironmentPollutionGeoRow(rows, state?.Name, district?.Name);
            var stateRow = FindEnvironmentPollutionGeoRow(rows, state?.Name, null);
            var indiaRow = FindEnvironmentPollutionGeoRow(rows, "India", null);

            sb.AppendLine("<h2>Percentage of Forest Cover</h2>");
            sb.AppendLine("<table class='pdf-table compact-table envpoll-table'><thead><tr><th>District</th><th>Percentage of Forest Cover</th></tr></thead><tbody>");
            AppendEnvironmentPollutionPercentageRow(sb, district?.Name ?? "District", districtRow);
            AppendEnvironmentPollutionPercentageRow(sb, state?.Name ?? "State", stateRow);
            AppendEnvironmentPollutionPercentageRow(sb, "India", indiaRow);
            AppendEnvironmentPollutionDashRow(sb, "Rank of District in State", 1);
            AppendEnvironmentPollutionDashRow(sb, "Rank of District in India", 1);
            sb.AppendLine("</tbody></table>");
        }

        private static void AppendEnvironmentPollutionPercentageRow(StringBuilder sb, string label, JObject? row)
        {
            if (row == null) return;
            var forest = ToDecimal(EnvironmentPollutionValueOrDash(row, "Total"));
            var area = ToDecimal(EnvironmentPollutionValueOrDash(row, "Calculated Area by SoI"));
            var value = area > 0 ? (forest / area * 100m).ToString("0.00") : "-";
            sb.AppendLine($"<tr><td>{Html(label)}</td><td>{Html(value)}</td></tr>");
        }

        private void AppendEnvironmentPollutionRainfallTable(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            if (rows.Count == 0) return;
            var seasons = new[]
            {
                ("Pre-Monsoon Period", "Pre-Monsoon Period"),
                ("South-West Monsoon Period", "South-West Monsoon Period"),
                ("Post Monsoon Period", "Post Monsoon Period"),
                ("Winter Season", "Winter Season"),
                ("Annual", "Annual")
            };
            var measures = new[] { "Actual", "Normal", "%age Deviation" };

            sb.AppendLine("<h2>Rainfall</h2>");
            AppendEnvironmentPollutionUnit(sb, rows);
            sb.AppendLine("<table class='pdf-table compact-table envpoll-table'><colgroup><col style='width:24%' /><col style='width:18%' /><col style='width:17%' /><col style='width:17%' /><col style='width:12%' /><col style='width:12%' /></colgroup>");
            sb.AppendLine("<thead><tr><th>Season</th><th>Rainfall</th>");
            sb.AppendLine($"<th>{Html(district?.Name ?? "District")}</th><th>{Html(state?.Name ?? "State")}</th><th>Rank of District in State</th><th>Rank of District in India</th></tr></thead><tbody>");

            foreach (var (seasonLabel, keyPrefix) in seasons)
            {
                foreach (var measure in measures)
                {
                    if (keyPrefix == "Annual" && measure == "%age Deviation") continue;
                    sb.AppendLine("<tr>");
                    sb.AppendLine($"<td>{Html(seasonLabel)}</td><td>{Html(measure)}</td>");
                    sb.AppendLine($"<td>{Html(EnvironmentPollutionMetricValue(rows, state?.Name, district?.Name, keyPrefix, measure))}</td>");
                    sb.AppendLine($"<td>{Html(EnvironmentPollutionMetricValue(rows, state?.Name, null, keyPrefix, measure))}</td>");
                    sb.AppendLine("<td>-</td><td>-</td>");
                    sb.AppendLine("</tr>");
                }
            }

            sb.AppendLine("</tbody></table>");
        }

        private void AppendEnvironmentPollutionGenericTable(StringBuilder sb, string title, List<JObject> rows, int maxColumns)
        {
            var headers = BuildEnvironmentPollutionHeaders(rows).Take(maxColumns).ToList();
            if (rows.Count == 0 || headers.Count == 0) return;

            sb.AppendLine($"<h2>{Html(title)}</h2>");
            AppendEnvironmentPollutionUnit(sb, rows);
            sb.AppendLine(RenderEnvironmentPollutionTable(headers, FilterEnvironmentPollutionDataRows(rows, headers), headers.Count > 8 ? "envpoll-wide-table" : ""));
        }

        private static string RenderEnvironmentPollutionGeoTable(States? state, District? district, List<JObject> rows, List<string> metrics)
        {
            var districtRow = FindEnvironmentPollutionGeoRow(rows, state?.Name, district?.Name);
            var stateRow = FindEnvironmentPollutionGeoRow(rows, state?.Name, null);
            var indiaRow = FindEnvironmentPollutionGeoRow(rows, "India", null);

            var sb = new StringBuilder();
            sb.AppendLine("<table class='pdf-table compact-table envpoll-table'><thead><tr><th>District</th>");
            foreach (var metric in metrics)
                sb.AppendLine($"<th>{Html(EnvironmentPollutionHeaderText(metric))}</th>");
            sb.AppendLine("</tr></thead><tbody>");
            AppendEnvironmentPollutionGeoRow(sb, district?.Name ?? "District", districtRow, metrics);
            AppendEnvironmentPollutionGeoRow(sb, state?.Name ?? "State", stateRow, metrics);
            AppendEnvironmentPollutionGeoRow(sb, "India", indiaRow, metrics);
            AppendEnvironmentPollutionDashRow(sb, "Rank of District in State", metrics.Count);
            AppendEnvironmentPollutionDashRow(sb, "Rank of District in India", metrics.Count);
            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static string RenderEnvironmentPollutionMetricTable(States? state, District? district, string firstHeader, List<string> metrics, List<JObject> rows)
        {
            var districtRow = FindEnvironmentPollutionGeoRow(rows, state?.Name, district?.Name);
            var stateRow = FindEnvironmentPollutionGeoRow(rows, state?.Name, null);
            var indiaRow = FindEnvironmentPollutionGeoRow(rows, "India", null);
            var sb = new StringBuilder();
            sb.AppendLine("<table class='pdf-table compact-table envpoll-table envpoll-transposed-table'><thead><tr>");
            sb.AppendLine($"<th>{Html(firstHeader)}</th><th>{Html(district?.Name ?? "District")}</th><th>{Html(state?.Name ?? "State")}</th><th>India</th><th>Rank of District in State</th><th>Rank of District in India</th></tr></thead><tbody>");
            foreach (var metric in metrics)
            {
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{Html(EnvironmentPollutionHeaderText(metric))}</td>");
                sb.AppendLine($"<td>{Html(EnvironmentPollutionValueOrDash(districtRow, metric))}</td>");
                sb.AppendLine($"<td>{Html(EnvironmentPollutionValueOrDash(stateRow, metric))}</td>");
                sb.AppendLine($"<td>{Html(EnvironmentPollutionValueOrDash(indiaRow, metric))}</td>");
                sb.AppendLine("<td>-</td><td>-</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static string RenderEnvironmentPollutionTable(List<string> headers, IEnumerable<JObject> rows, string extraClass)
        {
            var className = string.IsNullOrWhiteSpace(extraClass)
                ? "pdf-table compact-table envpoll-table"
                : $"pdf-table compact-table envpoll-table {extraClass}";
            var sb = new StringBuilder();
            sb.AppendLine($"<table class='{className}'><thead><tr>");
            foreach (var header in headers)
                sb.AppendLine($"<th>{Html(EnvironmentPollutionHeaderText(header))}</th>");
            sb.AppendLine("</tr></thead><tbody>");
            foreach (var row in rows)
            {
                sb.AppendLine("<tr>");
                foreach (var header in headers)
                    sb.AppendLine($"<td>{Html(EnvironmentPollutionValueOrDash(row, header))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static void AppendEnvironmentPollutionGeoRow(StringBuilder sb, string label, JObject? row, List<string> metrics)
        {
            if (row == null) return;
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            foreach (var metric in metrics)
                sb.AppendLine($"<td>{Html(EnvironmentPollutionValueOrDash(row, metric))}</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendEnvironmentPollutionDashRow(StringBuilder sb, string label, int valueCount)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            for (var i = 0; i < valueCount; i++)
                sb.AppendLine("<td>-</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendEnvironmentPollutionUnit(StringBuilder sb, List<JObject> rows)
        {
            var year = rows.Select(x => EnvironmentPollutionValueOrDash(x, "Year")).FirstOrDefault(x => x != "-");
            var unit = rows.Select(x => EnvironmentPollutionValueOrDash(x, "Unit")).FirstOrDefault(x => x != "-");
            var parts = new[] { unit, year }.Where(x => !string.IsNullOrWhiteSpace(x) && x != "-").ToList();
            if (parts.Count > 0)
                sb.AppendLine($"<div class='subsection-title unit-label'>{Html(string.Join(" ", parts.Select(x => x.StartsWith("(") ? x : $"({x})")))}</div>");
        }

        private static List<string> BuildEnvironmentPollutionHeaders(List<JObject> rows)
        {
            var headers = new List<string>();
            foreach (var row in rows)
            {
                foreach (var prop in row.Properties())
                {
                    if (!headers.Contains(prop.Name, StringComparer.OrdinalIgnoreCase))
                        headers.Add(prop.Name);
                }
            }

            return headers
                .Where(x => !IsEnvironmentPollutionFootnoteColumn(x))
                .Where(x => !EnvironmentPollutionOrder.Any(name => Matches(name, x)))
                .ToList();
        }

        private static List<JObject> FilterEnvironmentPollutionDataRows(List<JObject> rows, List<string> headers)
        {
            return rows
                .Where(row => headers.Any(header => !string.IsNullOrWhiteSpace(ScalarToString(row[header]))))
                .ToList();
        }

        private static List<string> BuildEnvironmentPollutionWaterLevelHeaders(List<string> headers)
        {
            var result = new List<string>();
            var districtHeader = headers.FirstOrDefault(x => Matches(x, "District") || Matches(x, "Districts")) ?? "Districts";
            result.Add(districtHeader);
            result.AddRange(headers.Where(x =>
                !Matches(x, "State") &&
                !Matches(x, "States") &&
                !Matches(x, "District") &&
                !Matches(x, "Districts") &&
                !Matches(x, "Year") &&
                !Matches(x, "Unit")));
            return result.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static JObject? FindEnvironmentPollutionGeoRow(List<JObject> rows, string? stateName, string? districtName)
        {
            return rows.FirstOrDefault(row =>
                (string.IsNullOrWhiteSpace(stateName) || Matches(RowValue(row, "State", "States"), stateName)) &&
                (districtName == null ? string.IsNullOrWhiteSpace(RowValue(row, "District", "Districts")) : Matches(RowValue(row, "District", "Districts"), districtName)));
        }

        private static string EnvironmentPollutionMetricValue(List<JObject> rows, string? stateName, string? districtName, string keyPrefix, string measure)
        {
            var row = FindEnvironmentPollutionGeoRow(rows, stateName, districtName);
            if (row == null) return "-";
            var prop = row.Properties().FirstOrDefault(x =>
                x.Name.Contains(keyPrefix, StringComparison.OrdinalIgnoreCase) &&
                x.Name.Contains(measure, StringComparison.OrdinalIgnoreCase));
            return string.IsNullOrWhiteSpace(prop?.Value?.ToString()) ? "-" : prop.Value.ToString();
        }

        private static string EnvironmentPollutionValueOrDash(JObject? row, params string[] aliases)
        {
            var value = RowValue(row, aliases);
            return string.IsNullOrWhiteSpace(value) ? "-" : value;
        }

        private static string EnvironmentPollutionHeaderText(string header)
        {
            return HeaderText(header)
                .Replace("Rechagre", "Recharge", StringComparison.OrdinalIgnoreCase)
                .Replace("Distirct", "District", StringComparison.OrdinalIgnoreCase)
                .Replace("Mbgl", "Mbgl", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsEnvironmentPollutionIdentityColumn(string header)
        {
            return Matches(header, "State")
                || Matches(header, "States")
                || Matches(header, "District")
                || Matches(header, "Districts")
                || Matches(header, "Year")
                || Matches(header, "Unit");
        }

        private static bool IsEnvironmentPollutionFootnoteColumn(string header)
        {
            return string.IsNullOrWhiteSpace(header)
                || header.Contains("Footnote", StringComparison.OrdinalIgnoreCase)
                || header.Contains("Note", StringComparison.OrdinalIgnoreCase)
                || header.StartsWith("Column", StringComparison.OrdinalIgnoreCase);
        }

        private static decimal ToDecimal(string value)
        {
            return decimal.TryParse(value, out var parsed) ? parsed : 0m;
        }
    }
}
