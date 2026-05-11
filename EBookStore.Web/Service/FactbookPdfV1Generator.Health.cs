using System.Text;
using EBookStore.Web.Models;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json.Linq;

namespace EBookStore.Web.Service
{
    public partial class FactbookPdfV1Generator
    {
        private string BuildHealthHtml(CreateFactBookDetails? detail, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml("Health", theme, pageNumberStart);
            var sheets = NormalizeHealthSheets(ExtractWorksheets(detail?.UploadExcelData));
            var chartConfigs = _context.PdfChartConfigs.AsNoTracking()
                .Where(x => x.BlockCode.StartsWith("V1_HEALTH_"))
                .ToList()
                .ToDictionary(x => x.BlockCode, StringComparer.OrdinalIgnoreCase);

            if (detail == null || sheets.Count == 0)
            {
                sb.AppendLine(RenderErrorPage("Health", "No uploaded JSON data was found for Health.", state, district));
                return EndHtml(sb);
            }

            if (!HasHealthRenderableColumns(sheets))
            {
                sb.AppendLine(RenderHealthDataIssuePage(state, district, sheets));
                return EndHtml(sb);
            }

            var rendered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AppendHealthOpeningPage(sb, state, district, sheets, rendered);

            foreach (var sheet in OrderHealthSheets(sheets).Where(x => BuildHealthHeaders(x).Count > 1 && !rendered.Contains(x.Name)))
                AppendHealthSheetPages(sb, state, district, sheet, chartConfigs);

            return EndHtml(sb);
        }

        private static readonly string[] HealthSampleOrder =
        {
            "Number of Health Institutions",
            "Number of Hospitals/Dispensaries",
            "Number of Tuberculosis (TB) Cases Notified",
            "Number of Family Welfare Clinics/Centre",
            "Number of Medical (Allopathic) Institutions by Categories",
            "Live Births Registered",
            "Still Births Registered",
            "Deaths Registered",
            "Infant Deaths Registered",
            "Disabled Population by Type of Disability - Total",
            "Percentage of Disabled Population by Type of Disability - Total",
            "Disabled Population by Type of Disability - Rural",
            "Percentage of Disabled Population by Type of Disability - Rural",
            "Disabled Population by Type of Disability - Urban",
            "Estimated Percentage of Household Population having Disability by Type of Disability",
            "Houses used for Hospital/Dispensary",
            "Households by Married Couples per Household and Dwelling Rooms",
            "Progress of Family Welfare Programme",
            "National Family Health Survey (NFHS-5)"
        };

        private static List<WorkbookSheetData> OrderHealthSheets(List<WorkbookSheetData> sheets)
        {
            return sheets
                .OrderBy(x =>
                {
                    var index = Array.FindIndex(HealthSampleOrder, item => Matches(item, x.Name));
                    return index < 0 ? int.MaxValue : index;
                })
                .ThenBy(x => x.Name)
                .ToList();
        }

        private static List<WorkbookSheetData> NormalizeHealthSheets(List<WorkbookSheetData> sheets)
        {
            if (sheets.Count != 1 || !Matches(sheets[0].Name, "Data"))
                return sheets
                    .Where(x => x.Rows.Count > 0)
                    .Select(x => new WorkbookSheetData(NormalizeHealthSheetName(x.Name), x.Rows))
                    .ToList();

            var grouped = new List<WorkbookSheetData>();
            var currentName = "";
            var currentRows = new List<JObject>();

            foreach (var row in sheets[0].Rows)
            {
                var rowGroupName = GetHealthFlatRowGroupName(row);
                if (!string.IsNullOrWhiteSpace(rowGroupName) && !Matches(rowGroupName, currentName))
                {
                    if (currentRows.Count > 0)
                        grouped.Add(new WorkbookSheetData(NormalizeHealthSheetName(currentName), currentRows));

                    currentName = NormalizeHealthSheetName(rowGroupName);
                    currentRows = new List<JObject>();
                }

                currentRows.Add(row);
            }

            if (currentRows.Count > 0)
                grouped.Add(new WorkbookSheetData(string.IsNullOrWhiteSpace(currentName) ? "Health" : NormalizeHealthSheetName(currentName), currentRows));

            return grouped.Where(x => x.Rows.Count > 0).ToList();
        }

        private static string NormalizeHealthSheetName(string? sheetName)
        {
            var name = sheetName?.Trim() ?? "";
            return NormalizeKey(name) switch
            {
                "numberhealthinstitutions" => "Number of Health Institutions",
                "uk15" => "Number of Hospitals/Dispensaries",
                "tuberculosistb" => "Number of Tuberculosis (TB) Cases Notified",
                "livebirthsregistered" => "Live Births Registered",
                "stillbirthsregistered" => "Still Births Registered",
                "deathsregistered" => "Deaths Registered",
                "infantdeathsregistered" => "Infant Deaths Registered",
                "dpdtotal" => "Disabled Population by Type of Disability - Total",
                "dpdtotalgraph" => "Percentage of Disabled Population by Type of Disability - Total",
                "dpdrural" => "Disabled Population by Type of Disability - Rural",
                "dpdruralgraph" => "Percentage of Disabled Population by Type of Disability - Rural",
                "dpdurban" => "Disabled Population by Type of Disability - Urban",
                "dpdurbangraph" => "Percentage of Disabled Population by Type of Disability - Urban",
                "phphtypedisability" => "Estimated Percentage of Household Population having Disability by Type of Disability",
                "hhdispensary" => "Houses used for Hospital/Dispensary",
                "hmchdrooms" => "Households by Married Couples per Household and Dwelling Rooms",
                "pfwprogramme" => "Progress of Family Welfare Programme",
                "nfhsurvey" => "National Family Health Survey (NFHS-5)",
                _ => name
            };
        }

        private static string GetHealthFlatRowGroupName(JObject row)
        {
            var prop = row.Properties()
                .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.Name) && !IsHealthFootnoteColumn(x.Name));
            return prop?.Name?.Trim() ?? "";
        }

        private static bool HasHealthRenderableColumns(List<WorkbookSheetData> sheets)
        {
            return sheets.Any(sheet =>
            {
                var headers = BuildHealthHeaders(sheet);
                return headers.Count > 1 && sheet.Rows.Any(row => headers.Count(header => !string.IsNullOrWhiteSpace(ScalarToString(row[header]))) > 1);
            });
        }

        private static string RenderHealthDataIssuePage(States? state, District? district, List<WorkbookSheetData> sheets)
        {
            var sectionNames = sheets
                .Select(x => x.Name)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(18)
                .ToList();

            var sb = new StringBuilder();
            sb.AppendLine("<section class='page health-page'>");
            sb.AppendLine(RenderHeader("Health", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Health</div>");
            sb.AppendLine("<h2>Health</h2>");
            sb.AppendLine("<div class='error-box health-data-issue'>");
            sb.AppendLine("<strong>Health JSON data is incomplete.</strong>");
            sb.AppendLine("<p>The uploaded Health JSON contains section names and footnote/place-holder rows, but it does not contain enough table value columns to render the chapter. Update <strong>healthjson.txt</strong> or the DB UploadExcelData with the full Excel-to-JSON output, then generate the PDF again.</p>");
            if (sectionNames.Count > 0)
            {
                sb.AppendLine("<p>Detected Health sections:</p><ul>");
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

        private void AppendHealthSheetPages(StringBuilder sb, States? state, District? district, WorkbookSheetData sheet, Dictionary<string, PdfChartConfig> chartConfigs)
        {
            var headers = BuildHealthHeaders(sheet);
            var dataRows = FilterHealthDataRows(sheet.Rows, headers);
            if (headers.Count <= 1 || dataRows.Count == 0) return;

            if (Matches(sheet.Name, "Households by Married Couples per Household and Dwelling Rooms"))
            {
                AppendHealthMarriedCouplesSamplePages(sb, state, district, sheet, dataRows);
                return;
            }

            if (IsHealthResidenceGenderSheet(sheet.Name))
            {
                AppendHealthResidenceGenderPages(sb, state, district, sheet, dataRows, chartConfigs);
                return;
            }

            if (sheet.Name.Contains("Disabled Population by Type of Disability", StringComparison.OrdinalIgnoreCase))
            {
                if (sheet.Name.Contains("Percentage", StringComparison.OrdinalIgnoreCase))
                {
                    AppendHealthChartOnlyPage(sb, state, district, sheet, dataRows, chartConfigs);
                    return;
                }

                AppendHealthDisabilityPages(sb, state, district, sheet, dataRows, chartConfigs);
                return;
            }

            if (Matches(sheet.Name, "Houses used for Hospital/Dispensary"))
            {
                AppendHealthHousesPages(sb, state, district, sheet, dataRows, chartConfigs);
                return;
            }

            if (Matches(sheet.Name, "Estimated Percentage of Household Population having Disability by Type of Disability"))
            {
                AppendHealthEstimatedDisabilityPages(sb, state, district, sheet, headers, dataRows);
                return;
            }

            if (Matches(sheet.Name, "Progress of Family Welfare Programme"))
            {
                AppendHealthParticularsPages(sb, state, district, sheet, headers, dataRows, 28);
                return;
            }

            if (Matches(sheet.Name, "National Family Health Survey (NFHS-5)"))
            {
                AppendHealthNfhsPages(sb, state, district, sheet, dataRows);
                return;
            }

            if (Matches(sheet.Name, "Number of Tuberculosis (TB) Cases Notified"))
            {
                AppendHealthGeoMetricPage(sb, state, district, sheet, headers, dataRows);
                return;
            }

            var rowsPerPage = GetHealthRowsPerPage(sheet.Name, headers.Count);
            var pageCount = (int)Math.Ceiling(dataRows.Count / (double)rowsPerPage);

            for (var pageIndex = 0; pageIndex < pageCount; pageIndex++)
            {
                var pageRows = dataRows.Skip(pageIndex * rowsPerPage).Take(rowsPerPage).ToList();
                sb.AppendLine("<section class='page health-page'>");
                sb.AppendLine(RenderHeader("Health", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Health</div>");
                sb.AppendLine($"<h2>{Html(sheet.Name)}</h2>");
                if (pageCount > 1)
                    sb.AppendLine($"<div class='subsection-title'>{(pageIndex + 1 < pageCount ? "Contd..." : "")}</div>");
                sb.AppendLine(RenderHealthTable(headers, pageRows));
                if (pageIndex == 0)
                    sb.AppendLine(BuildHealthChart(sheet.Name, dataRows, state, district, chartConfigs));
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private void AppendHealthOpeningPage(StringBuilder sb, States? state, District? district, List<WorkbookSheetData> sheets, HashSet<string> rendered)
        {
            var openingNames = new[]
            {
                "Number of Health Institutions",
                "Number of Hospitals/Dispensaries"
            };
            var openingSheets = openingNames
                .Select(name => sheets.FirstOrDefault(sheet => Matches(sheet.Name, name)))
                .Where(sheet => sheet != null && BuildHealthHeaders(sheet).Count > 1)
                .Cast<WorkbookSheetData>()
                .ToList();
            if (openingSheets.Count == 0) return;

            sb.AppendLine("<section class='page health-page health-opening-page'>");
            sb.AppendLine(RenderHeader("Health", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Health</div>");
            foreach (var sheet in openingSheets)
            {
                var headers = BuildHealthHeaders(sheet);
                var rows = FilterHealthDataRows(sheet.Rows, headers);
                if (headers.Count <= 1 || rows.Count == 0) continue;
                sb.AppendLine($"<h2>{Html(sheet.Name)}</h2>");
                sb.AppendLine(RenderHealthGeoMetricTable(state, district, headers, rows));
                rendered.Add(sheet.Name);
                if (Matches(sheet.Name, "Number of Health Institutions"))
                    AppendHealthSupplementalOpeningTables(sb, state, district, sheets);
            }
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendHealthResidenceGenderPages(StringBuilder sb, States? state, District? district, WorkbookSheetData sheet, List<JObject> rows, Dictionary<string, PdfChartConfig> chartConfigs)
        {
            sb.AppendLine("<section class='page health-page health-sample-table-page'>");
            sb.AppendLine(RenderHeader("Health", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Health</div>");
            sb.AppendLine($"<h2>{Html(sheet.Name)}</h2>");
            sb.AppendLine(RenderHealthResidenceGenderTable(state, district, rows));
            sb.AppendLine(BuildHealthChart(sheet.Name, rows, state, district, chartConfigs));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendHealthGeoMetricPage(StringBuilder sb, States? state, District? district, WorkbookSheetData sheet, List<string> headers, List<JObject> rows)
        {
            sb.AppendLine("<section class='page health-page health-sample-table-page'>");
            sb.AppendLine(RenderHeader("Health", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Health</div>");
            sb.AppendLine($"<h2>{Html(sheet.Name)}</h2>");
            sb.AppendLine(RenderHealthGeoMetricTable(state, district, headers, rows));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static string RenderHealthGeoMetricTable(States? state, District? district, List<string> headers, List<JObject> rows)
        {
            var metricHeaders = headers
                .Where(x => !IsHealthIdentityColumn(x))
                .ToList();
            var displayRows = new[]
            {
                (Label: district?.Name ?? "District", Row: FindHealthGeoRow(rows, state?.Name, district?.Name, null)),
                (Label: state?.Name ?? "State", Row: FindHealthGeoRow(rows, state?.Name, null, null)),
                (Label: "India", Row: FindHealthGeoRow(rows, "India", null, null))
            };
            var year = displayRows.Select(x => HealthValueOrDash(x.Row, "Year")).FirstOrDefault(x => x != "-");

            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(year) && year != "-")
                sb.AppendLine($"<div class='subsection-title health-unit-label'>({Html(year)})</div>");
            sb.AppendLine("<table class='pdf-table compact-table health-table health-sample-table'><thead><tr><th>District</th>");
            foreach (var header in metricHeaders)
                sb.AppendLine($"<th>{Html(HeaderText(header))}</th>");
            sb.AppendLine("</tr></thead><tbody>");
            foreach (var display in displayRows.Where(x => x.Row != null))
            {
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{Html(display.Label)}</td>");
                foreach (var header in metricHeaders)
                    sb.AppendLine($"<td>{Html(HealthValueOrDash(display.Row, header))}</td>");
                sb.AppendLine("</tr>");
            }
            AppendHealthDashRow(sb, "Rank of District in State", metricHeaders.Count);
            AppendHealthDashRow(sb, "Rank of District in India", metricHeaders.Count);
            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static string RenderHealthResidenceGenderTable(States? state, District? district, List<JObject> rows)
        {
            var districtRow = FindHealthGeoRow(rows, state?.Name, district?.Name, null);
            var stateRow = FindHealthGeoRow(rows, state?.Name, null, null);
            var indiaRow = FindHealthGeoRow(rows, "India", null, null);
            var year = HealthValueOrDash(districtRow, "Year");
            if (year == "-") year = HealthValueOrDash(stateRow, "Year");
            if (year == "-") year = HealthValueOrDash(indiaRow, "Year");

            var sb = new StringBuilder();
            if (year != "-")
                sb.AppendLine($"<div class='subsection-title health-unit-label'>({Html(year)})</div>");
            sb.AppendLine("<table class='pdf-table compact-table health-table health-sample-table health-residence-gender-table'>");
            sb.AppendLine("<colgroup><col style='width:20%' /><col style='width:28%' /><col style='width:17.33%' /><col style='width:17.33%' /><col style='width:17.34%' /></colgroup>");
            sb.AppendLine("<thead><tr><th>Residence</th><th>District</th><th>Person</th><th>Male</th><th>Female</th></tr></thead><tbody>");

            foreach (var residence in new[] { "Total", "Rural", "Urban" })
            {
                AppendHealthResidenceGenderRow(sb, residence, district?.Name ?? "District", districtRow, true);
                AppendHealthResidenceGenderRow(sb, residence, state?.Name ?? "State", stateRow, false);
                AppendHealthResidenceGenderRow(sb, residence, "India", indiaRow, false);
                AppendHealthResidenceRankRow(sb, residence, districtRow, "Rank of District in State");
                AppendHealthResidenceRankRow(sb, residence, districtRow, "Rank of District in India");
            }

            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private void AppendHealthDisabilityPages(StringBuilder sb, States? state, District? district, WorkbookSheetData sheet, List<JObject> rows, Dictionary<string, PdfChartConfig> chartConfigs)
        {
            sb.AppendLine("<section class='page health-page health-sample-table-page'>");
            sb.AppendLine(RenderHeader("Health", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Health</div>");
            sb.AppendLine($"<h2>{Html(HealthDisabilityTitle(sheet.Name))}</h2>");
            sb.AppendLine(RenderHealthDisabilityTable(state, district, rows, sheet.Name.Contains("Percentage", StringComparison.OrdinalIgnoreCase)));
            sb.AppendLine(BuildHealthChart(sheet.Name, rows, state, district, chartConfigs));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendHealthChartOnlyPage(StringBuilder sb, States? state, District? district, WorkbookSheetData sheet, List<JObject> rows, Dictionary<string, PdfChartConfig> chartConfigs)
        {
            sb.AppendLine("<section class='page health-page health-chart-only-page'>");
            sb.AppendLine(RenderHeader("Health", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Health</div>");
            sb.AppendLine(BuildHealthChart(sheet.Name, rows, state, district, chartConfigs));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static string RenderHealthDisabilityTable(States? state, District? district, List<JObject> rows, bool percentageOnly)
        {
            var districtRow = FindHealthGeoRow(rows, state?.Name, district?.Name, null) ?? rows.FirstOrDefault();
            var stateRow = FindHealthGeoRow(rows, state?.Name, null, null);
            var indiaRow = FindHealthGeoRow(rows, "India", null, null);
            var year = HealthValueOrDash(districtRow, "Year");
            if (year == "-") year = HealthValueOrDash(stateRow, "Year");
            if (year == "-") year = HealthValueOrDash(indiaRow, "Year");
            var districtName = district?.Name ?? "District";
            var stateName = state?.Name ?? "State";

            var categories = new[]
            {
                "Total Number of Disabled Persons",
                "In Seeing",
                "In Hearing",
                "In Speech",
                "In Movement",
                "Mental Retardation",
                "Mental Illness",
                "Any Other",
                "Multiple Disability"
            };
            if (percentageOnly)
                categories = categories.Skip(1).ToArray();

            var sb = new StringBuilder();
            if (year != "-")
                sb.AppendLine($"<div class='subsection-title health-unit-label'>({Html(year)})</div>");
            sb.AppendLine("<table class='pdf-table compact-table health-table health-sample-table health-disability-table'>");
            sb.AppendLine("<colgroup><col style='width:30%' /><col style='width:11%' /><col style='width:14%' /><col style='width:14%' /><col style='width:14%' /><col style='width:8.5%' /><col style='width:8.5%' /></colgroup>");
            sb.AppendLine("<thead><tr><th>Type of Disability</th><th>Gender</th>");
            sb.AppendLine($"<th>{Html(districtName)}</th><th>{Html(stateName)}</th><th>India</th><th>Rank of<br>District in<br>State</th><th>Rank of<br>District in<br>India</th></tr></thead><tbody>");
            foreach (var category in categories)
            {
                foreach (var gender in new[] { "Persons", "Male", "Female" })
                {
                    sb.AppendLine("<tr>");
                    sb.AppendLine($"<td>{(gender == "Persons" ? Html(category) : "")}</td>");
                    sb.AppendLine($"<td>{Html(gender)}</td>");
                    sb.AppendLine($"<td>{Html(HealthDisabilityValue(districtRow, category, gender))}</td>");
                    sb.AppendLine($"<td>{Html(HealthDisabilityValue(stateRow, category, gender))}</td>");
                    sb.AppendLine($"<td>{Html(HealthDisabilityValue(indiaRow, category, gender))}</td>");
                    sb.AppendLine("<td>-</td><td>-</td>");
                    sb.AppendLine("</tr>");
                }
            }
            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static string HealthDisabilityValue(JObject? row, string category, string gender)
        {
            if (category == "Total Number of Disabled Persons")
            {
                return gender switch
                {
                    "Persons" => HealthValueOrDash(row, "Total Number of Disabled Persons Persons", "Total Number of Disabled Persons"),
                    "Male" => HealthValueOrDash(row, "Male", "Total Number of Disabled Persons Male"),
                    "Female" => HealthValueOrDash(row, "Female", "Total Number of Disabled Persons Female"),
                    _ => "-"
                };
            }
            return HealthValueOrDash(row, $"{category} {gender}", gender == "Persons" ? $"{category} Person" : $"{category} {gender}");
        }

        private static string HealthDisabilityTitle(string sheetName)
        {
            return sheetName
                .Replace(" - ", "-", StringComparison.Ordinal)
                .Replace("Type of Disability -", "Type of Disability-", StringComparison.Ordinal);
        }

        private void AppendHealthHousesPages(StringBuilder sb, States? state, District? district, WorkbookSheetData sheet, List<JObject> rows, Dictionary<string, PdfChartConfig> chartConfigs)
        {
            sb.AppendLine("<section class='page health-page health-sample-table-page'>");
            sb.AppendLine(RenderHeader("Health", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Health</div>");
            sb.AppendLine($"<h2>{Html(sheet.Name)}</h2>");
            sb.AppendLine(RenderHealthHousesTable(state, district, rows));
            sb.AppendLine(BuildHealthChart(sheet.Name, rows, state, district, chartConfigs));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static string RenderHealthHousesTable(States? state, District? district, List<JObject> rows)
        {
            var year = rows.Select(x => HealthValueOrDash(x, "Year")).FirstOrDefault(x => x != "-");
            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(year) && year != "-")
                sb.AppendLine($"<div class='subsection-title health-unit-label'>({Html(year)})</div>");
            sb.AppendLine("<table class='pdf-table compact-table health-table health-sample-table'><colgroup><col style='width:20%' /><col style='width:28%' /><col style='width:26%' /><col style='width:26%' /></colgroup>");
            sb.AppendLine("<thead><tr><th>Residence</th><th>District</th><th>Total Number of Census<br>Houses</th><th>Hospital/ Dispensary<br>etc.</th></tr></thead><tbody>");
            foreach (var residence in new[] { "Total", "Rural", "Urban" })
            {
                AppendHealthHousesRow(sb, residence, district?.Name ?? "District", FindHealthGeoRow(rows, state?.Name, district?.Name, residence), true);
                AppendHealthHousesRow(sb, residence, state?.Name ?? "State", FindHealthGeoRow(rows, state?.Name, null, residence), false);
                AppendHealthHousesRow(sb, residence, "India", FindHealthGeoRow(rows, "India", null, residence), false);
                AppendHealthTwoIdentityDashRow(sb, "Rank of District in State", 2);
                AppendHealthTwoIdentityDashRow(sb, "Rank of District in India", 2);
            }
            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static void AppendHealthHousesRow(StringBuilder sb, string residence, string label, JObject? row, bool showResidence)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{(showResidence ? Html(residence) : "")}</td>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td>{Html(HealthValueOrDash(row, "Total Number of Census Houses"))}</td>");
            sb.AppendLine($"<td>{Html(HealthValueOrDash(row, "Hospital/ Dispensary etc.", "Hospital/ Dispensary etc"))}</td>");
            sb.AppendLine("</tr>");
        }

        private void AppendHealthEstimatedDisabilityPages(StringBuilder sb, States? state, District? district, WorkbookSheetData sheet, List<string> headers, List<JObject> rows)
        {
            sb.AppendLine("<section class='page health-page health-sample-table-page'>");
            sb.AppendLine(RenderHeader("Health", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Health</div>");
            sb.AppendLine($"<h2>{Html(sheet.Name)}</h2>");
            sb.AppendLine(RenderHealthEstimatedDisabilityTable(state, district, headers, rows));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static string RenderHealthEstimatedDisabilityTable(States? state, District? district, List<string> headers, List<JObject> rows)
        {
            var metrics = headers.Where(x => !IsHealthIdentityColumn(x)).ToList();
            var year = rows.Select(x => HealthValueOrDash(x, "Year")).FirstOrDefault(x => x != "-");
            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(year) && year != "-")
                sb.AppendLine($"<div class='subsection-title health-unit-label'>({Html(year)})</div>");
            sb.AppendLine("<table class='pdf-table compact-table health-table health-sample-table health-estimated-disability-table'>");
            sb.AppendLine("<thead><tr><th>Residence</th><th>District</th>");
            foreach (var metric in metrics)
                sb.AppendLine($"<th>{Html(HeaderText(metric))}</th>");
            sb.AppendLine("</tr></thead><tbody>");
            foreach (var residence in new[] { "Total", "Rural", "Urban" })
            {
                AppendHealthEstimatedDisabilityRow(sb, residence, district?.Name ?? "District", FindHealthGeoRow(rows, state?.Name, district?.Name, residence), metrics, true);
                AppendHealthEstimatedDisabilityRow(sb, residence, state?.Name ?? "State", FindHealthGeoRow(rows, state?.Name, null, residence), metrics, false);
                AppendHealthEstimatedDisabilityRow(sb, residence, "India", FindHealthGeoRow(rows, "India", null, residence), metrics, false);
            }
            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static void AppendHealthEstimatedDisabilityRow(StringBuilder sb, string residence, string label, JObject? row, List<string> metrics, bool showResidence)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{(showResidence ? Html(residence) : "")}</td>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            foreach (var metric in metrics)
                sb.AppendLine($"<td>{Html(HealthValueOrDash(row, metric))}</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendHealthResidenceGenderRow(StringBuilder sb, string residence, string label, JObject? row, bool showResidence)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{(showResidence ? Html(residence) : "")}</td>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td>{Html(HealthResidenceGenderValue(row, residence, "Persons"))}</td>");
            sb.AppendLine($"<td>{Html(HealthResidenceGenderValue(row, residence, "Male"))}</td>");
            sb.AppendLine($"<td>{Html(HealthResidenceGenderValue(row, residence, "Female"))}</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendHealthResidenceRankRow(StringBuilder sb, string residence, JObject? row, string label)
        {
            var person = HealthResidenceGenderRankValue(row, residence, "Persons", label);
            var male = HealthResidenceGenderRankValue(row, residence, "Male", label);
            var female = HealthResidenceGenderRankValue(row, residence, "Female", label);
            if (person == "-" && male == "-" && female == "-") return;

            sb.AppendLine("<tr>");
            sb.AppendLine("<td></td>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td>{Html(person)}</td>");
            sb.AppendLine($"<td>{Html(male)}</td>");
            sb.AppendLine($"<td>{Html(female)}</td>");
            sb.AppendLine("</tr>");
        }

        private static string HealthResidenceGenderValue(JObject? row, string residence, string gender)
        {
            var genderAlias = gender == "Persons" ? "Person" : gender;
            return residence switch
            {
                "Total" => HealthValueOrDash(row, gender, genderAlias, $"Total {gender}", $"Total {genderAlias}"),
                "Rural" => HealthValueOrDash(row, $"Rural {gender}", $"Rural {genderAlias}", gender == "Male" ? "Male 2" : gender == "Female" ? "Female 2" : "Rural Persons"),
                "Urban" => HealthValueOrDash(row, $"Urban {gender}", $"Urban {genderAlias}", gender == "Male" ? "Male 3" : gender == "Female" ? "Female 3" : "Urban Persons"),
                _ => "-"
            };
        }

        private static string HealthResidenceGenderRankValue(JObject? row, string residence, string gender, string label)
        {
            var rankScope = label.Contains("India", StringComparison.OrdinalIgnoreCase) ? "India" : "State";
            var genderAlias = gender == "Persons" ? "Person" : gender;
            return HealthValueOrDash(
                row,
                $"{residence} {gender} Rank of District in {rankScope}",
                $"{residence} {genderAlias} Rank of District in {rankScope}",
                $"{residence} Rank of District in {rankScope}",
                $"Rank of District in {rankScope} {residence} {gender}",
                $"Rank of District in {rankScope} {residence} {genderAlias}");
        }

        private static void AppendHealthSupplementalOpeningTables(StringBuilder sb, States? state, District? district, List<WorkbookSheetData> sheets)
        {
            var hospitalRows = sheets
                .FirstOrDefault(x => Matches(x.Name, "Number of Hospitals/Dispensaries"))
                ?.Rows ?? new List<JObject>();

            var districtHospitalRow = FindHealthGeoRow(hospitalRows, state?.Name, district?.Name, null);
            var stateHospitalRow = FindHealthGeoRow(hospitalRows, state?.Name, null, null);

            AppendHealthMedicalAllopathicTable(sb, state, district, districtHospitalRow, stateHospitalRow);
            AppendHealthHomeopathicTable(sb, state, district, districtHospitalRow, stateHospitalRow);
            AppendHealthFamilyWelfareClinicsTable(sb, state, district);
        }

        private static void AppendHealthMedicalAllopathicTable(StringBuilder sb, States? state, District? district, JObject? districtRow, JObject? stateRow)
        {
            var headers = new[]
            {
                "District",
                "State Government Public",
                "Special",
                "Local Bodies and Municipal Board",
                "Private Aided",
                "Private Unaided",
                "Medical College Government",
                "Medical College Private",
                "Oxygen Plant",
                "Total"
            };
            sb.AppendLine("<h2>Number of Medical (Allopathic) Institutions by Categories</h2>");
            sb.AppendLine("<div class='subsection-title health-unit-label'>(As on 1st January, 2023)</div>");
            sb.AppendLine("<table class='pdf-table compact-table health-table health-supplement-table'><thead><tr>");
            foreach (var header in headers) sb.AppendLine($"<th>{Html(header)}</th>");
            sb.AppendLine("</tr></thead><tbody>");
            AppendHealthMedicalAllopathicRow(sb, district?.Name ?? "District", districtRow);
            AppendHealthMedicalAllopathicRow(sb, state?.Name ?? "State", stateRow);
            AppendHealthDashRow(sb, "Rank of District in State", headers.Length - 1);
            sb.AppendLine("</tbody></table>");
        }

        private static void AppendHealthMedicalAllopathicRow(StringBuilder sb, string label, JObject? row)
        {
            var allopathic = HealthValueOrDash(row, "Allopathic");
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td>{Html(allopathic)}</td>");
            sb.AppendLine("<td>-</td><td>-</td><td>-</td><td>-</td><td>-</td><td>-</td><td>-</td>");
            sb.AppendLine($"<td>{Html(allopathic)}</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendHealthHomeopathicTable(StringBuilder sb, States? state, District? district, JObject? districtRow, JObject? stateRow)
        {
            sb.AppendLine("<h2>Number of Homeopathic Government Hospitals/Dispensaries, Beds and Doctors</h2>");
            sb.AppendLine("<div class='subsection-title health-unit-label'>(2022-2023)</div>");
            sb.AppendLine("<table class='pdf-table compact-table health-table health-supplement-table'><thead><tr><th>District</th><th>Hospitals and Dispensaries</th><th>Beds</th><th>Doctors</th></tr></thead><tbody>");
            AppendHealthHomeopathicRow(sb, district?.Name ?? "District", districtRow);
            AppendHealthHomeopathicRow(sb, state?.Name ?? "State", stateRow);
            AppendHealthDashRow(sb, "Rank of District in State", 3);
            sb.AppendLine("</tbody></table>");
        }

        private static void AppendHealthHomeopathicRow(StringBuilder sb, string label, JObject? row)
        {
            sb.AppendLine($"<tr><td>{Html(label)}</td><td>{Html(HealthValueOrDash(row, "Homeopathic"))}</td><td>-</td><td>-</td></tr>");
        }

        private static void AppendHealthFamilyWelfareClinicsTable(StringBuilder sb, States? state, District? district)
        {
            sb.AppendLine("<h2>Number of Family Welfare Clinics/Centre</h2>");
            sb.AppendLine("<div class='subsection-title health-unit-label'>(2021-2022)</div>");
            sb.AppendLine("<table class='pdf-table compact-table health-table health-supplement-table'><thead><tr><th>District</th><th>Rural</th><th>Urban</th><th>Other</th><th>Total</th></tr></thead><tbody>");
            AppendHealthDashRow(sb, district?.Name ?? "District", 4);
            AppendHealthDashRow(sb, state?.Name ?? "State", 4);
            AppendHealthDashRow(sb, "Rank of District in State", 4);
            sb.AppendLine("</tbody></table>");
        }

        private static void AppendHealthDashRow(StringBuilder sb, string label, int valueCount)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            for (var i = 0; i < valueCount; i++)
                sb.AppendLine("<td>-</td>");
            sb.AppendLine("</tr>");
        }

        private static string HealthValueOrDash(JObject? row, params string[] aliases)
        {
            var value = RowValue(row, aliases.SelectMany(HealthValueAliases).ToArray());
            return string.IsNullOrWhiteSpace(value) ? "-" : value;
        }

        private static IEnumerable<string> HealthValueAliases(string alias)
        {
            yield return alias;

            if (alias.StartsWith("Type of Disability - ", StringComparison.OrdinalIgnoreCase))
                yield return alias["Type of Disability - ".Length..];
            else
                yield return $"Type of Disability - {alias}";

            if (alias.StartsWith("Number of Dwelling Rooms - ", StringComparison.OrdinalIgnoreCase))
                yield return alias["Number of Dwelling Rooms - ".Length..];
            else if (alias.Contains("Room", StringComparison.OrdinalIgnoreCase))
                yield return $"Number of Dwelling Rooms - {alias}";

            if (alias.Contains(" - ", StringComparison.Ordinal))
                yield return alias.Replace(" - ", " ", StringComparison.Ordinal);
            else
                yield return alias.Replace(" ", " - ", StringComparison.Ordinal);
        }

        private void AppendHealthMarriedCouplesPages(StringBuilder sb, States? state, District? district, WorkbookSheetData sheet, List<string> headers, List<JObject> dataRows)
        {
            var identityHeaders = headers.Where(IsHealthMarriedCouplesIdentityHeader).ToList();
            var firstHeaders = identityHeaders.Concat(headers.Where(x => IsHealthMarriedCouplesFirstPageHeader(x))).Distinct().ToList();
            var secondHeaders = identityHeaders.Concat(headers.Where(x => IsHealthMarriedCouplesSecondPageHeader(x))).Distinct().ToList();
            if (firstHeaders.Count <= identityHeaders.Count || secondHeaders.Count <= identityHeaders.Count)
            {
                AppendHealthSplitTablePages(sb, state, district, sheet.Name, headers, dataRows, GetHealthRowsPerPage(sheet.Name, headers.Count), false);
                return;
            }

            AppendHealthSplitTablePages(sb, state, district, sheet.Name, firstHeaders, dataRows, 31, true);
            AppendHealthSplitTablePages(sb, state, district, sheet.Name, secondHeaders, dataRows, 35, false);
        }

        private void AppendHealthMarriedCouplesSamplePages(StringBuilder sb, States? state, District? district, WorkbookSheetData sheet, List<JObject> rows)
        {
            var firstMetrics = new[] { "Total Number of Households", "No Exclusive Room", "One Room", "Two Rooms" };
            var secondMetrics = new[] { "Three Rooms", "Four Rooms", "Five Rooms", "Six Rooms and Above" };
            AppendHealthMarriedCouplesSamplePage(sb, state, district, sheet.Name, rows, firstMetrics, true);
            AppendHealthMarriedCouplesSamplePage(sb, state, district, "Number of Dwelling Rooms", rows, secondMetrics, false);
        }

        private void AppendHealthMarriedCouplesSamplePage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, string[] metrics, bool includeYear)
        {
            var couples = new[] { "1", "2", "3", "4", "5+", "None", "Total" };
            const int groupsPerPage = 2;
            var pageCount = (int)Math.Ceiling(couples.Length / (double)groupsPerPage);
            for (var pageIndex = 0; pageIndex < pageCount; pageIndex++)
            {
                var pageCouples = couples.Skip(pageIndex * groupsPerPage).Take(groupsPerPage).ToArray();
                sb.AppendLine("<section class='page health-page health-sample-table-page'>");
                sb.AppendLine(RenderHeader("Health", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Health</div>");
                sb.AppendLine($"<h2>{Html(title)}</h2>");
                if (pageIndex > 0)
                    sb.AppendLine("<div class='subsection-title'>Contd...</div>");
                sb.AppendLine(RenderHealthMarriedCouplesTable(state, district, rows, metrics, includeYear && pageIndex == 0, pageCouples));
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private static string RenderHealthMarriedCouplesTable(States? state, District? district, List<JObject> rows, string[] metrics, bool includeYear, string[] couples)
        {
            var year = rows.Select(x => HealthValueOrDash(x, "Year")).FirstOrDefault(x => x != "-");
            var sb = new StringBuilder();
            if (includeYear && !string.IsNullOrWhiteSpace(year) && year != "-")
                sb.AppendLine($"<div class='subsection-title health-unit-label'>({Html(year)})</div>");
            sb.AppendLine("<table class='pdf-table compact-table health-table health-sample-table health-married-table'><thead><tr>");
            sb.AppendLine("<th>District</th><th>Number of<br>Married Couples<br>in a Households</th>");
            foreach (var metric in metrics)
                sb.AppendLine($"<th>{Html(HeaderText(metric))}</th>");
            sb.AppendLine("</tr></thead><tbody>");
            foreach (var couple in couples)
            {
                AppendHealthMarriedCoupleRow(sb, district?.Name ?? "District", FindHealthMarriedCoupleRow(rows, state?.Name, district?.Name, couple), metrics, couple);
                AppendHealthMarriedCoupleRow(sb, state?.Name ?? "State", FindHealthMarriedCoupleRow(rows, state?.Name, null, couple), metrics, couple);
                AppendHealthMarriedCoupleRow(sb, "India", FindHealthMarriedCoupleRow(rows, "India", null, couple), metrics, couple);
                AppendHealthTwoIdentityDashRow(sb, "Rank of District in State", metrics.Length);
                AppendHealthTwoIdentityDashRow(sb, "Rank of District in India", metrics.Length);
            }
            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static void AppendHealthMarriedCoupleRow(StringBuilder sb, string label, JObject? row, string[] metrics, string couple)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td>{Html(couple)}</td>");
            foreach (var metric in metrics)
                sb.AppendLine($"<td>{Html(HealthValueOrDash(row, metric))}</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendHealthTwoIdentityDashRow(StringBuilder sb, string label, int valueCount)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine("<td></td>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            for (var i = 0; i < valueCount; i++)
                sb.AppendLine("<td>-</td>");
            sb.AppendLine("</tr>");
        }

        private static JObject? FindHealthMarriedCoupleRow(List<JObject> rows, string? stateName, string? districtName, string couple)
        {
            return rows.FirstOrDefault(x =>
                Matches(RowValue(x, "Number of Married Couples in a Households"), couple) &&
                Matches(GetHealthGeoLabel(x), districtName ?? stateName));
        }

        private void AppendHealthParticularsPages(StringBuilder sb, States? state, District? district, WorkbookSheetData sheet, List<string> headers, List<JObject> rows, int rowsPerPage)
        {
            var particulars = headers.Where(x => !IsHealthIdentityColumn(x)).ToList();
            var pageCount = (int)Math.Ceiling(particulars.Count / (double)rowsPerPage);
            for (var pageIndex = 0; pageIndex < pageCount; pageIndex++)
            {
                var pageParticulars = particulars.Skip(pageIndex * rowsPerPage).Take(rowsPerPage).ToList();
                sb.AppendLine("<section class='page health-page health-sample-table-page'>");
                sb.AppendLine(RenderHeader("Health", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Health</div>");
                if (pageIndex == 0)
                {
                    sb.AppendLine($"<h2>{Html(sheet.Name)}</h2>");
                    var year = rows.Select(x => HealthValueOrDash(x, "Year")).FirstOrDefault(x => x != "-");
                    if (!string.IsNullOrWhiteSpace(year) && year != "-")
                        sb.AppendLine($"<div class='subsection-title health-unit-label'>({Html(year)})</div>");
                }
                sb.AppendLine(RenderHealthParticularsTable(state, district, pageParticulars, rows));
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private static string RenderHealthParticularsTable(States? state, District? district, List<string> particulars, List<JObject> rows)
        {
            var districtRow = FindHealthGeoRow(rows, state?.Name, district?.Name, null);
            var stateRow = FindHealthGeoRow(rows, state?.Name, null, null);
            var indiaRow = FindHealthGeoRow(rows, "India", null, null);
            var sb = new StringBuilder();
            sb.AppendLine("<table class='pdf-table compact-table health-table health-sample-table health-particulars-table'>");
            sb.AppendLine("<colgroup><col style='width:58%' /><col style='width:14%' /><col style='width:14%' /><col style='width:14%' /></colgroup>");
            sb.AppendLine($"<thead><tr><th>Particulars</th><th>{Html(district?.Name ?? "District")}</th><th>{Html(state?.Name ?? "State")}</th><th>India</th></tr></thead><tbody>");
            foreach (var particular in particulars)
            {
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{Html(HeaderText(particular))}</td>");
                sb.AppendLine($"<td>{Html(HealthValueOrDash(districtRow, particular))}</td>");
                sb.AppendLine($"<td>{Html(HealthValueOrDash(stateRow, particular))}</td>");
                sb.AppendLine($"<td>{Html(HealthValueOrDash(indiaRow, particular))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private void AppendHealthNfhsPages(StringBuilder sb, States? state, District? district, WorkbookSheetData sheet, List<JObject> rows)
        {
            var pageRows = rows
                .Where(x => !string.IsNullOrWhiteSpace(RowValue(x, "Key Indicators")))
                .ToList();
            const int rowsPerPage = 18;
            var pageCount = (int)Math.Ceiling(pageRows.Count / (double)rowsPerPage);
            for (var pageIndex = 0; pageIndex < pageCount; pageIndex++)
            {
                var chunk = pageRows.Skip(pageIndex * rowsPerPage).Take(rowsPerPage).ToList();
                sb.AppendLine("<section class='page health-page health-sample-table-page'>");
                sb.AppendLine(RenderHeader("Health", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Health</div>");
                if (pageIndex == 0)
                {
                    sb.AppendLine($"<h2>{Html(sheet.Name)}</h2>");
                    var year = rows.Select(x => HealthValueOrDash(x, "Year")).FirstOrDefault(x => x != "-");
                    if (!string.IsNullOrWhiteSpace(year) && year != "-")
                        sb.AppendLine($"<div class='subsection-title health-unit-label'>({Html(year)})</div>");
                }
                else if (pageIndex + 1 < pageCount)
                {
                    sb.AppendLine($"<h2>{Html(sheet.Name)}</h2>");
                    sb.AppendLine("<div class='subsection-title'>Contd...</div>");
                }
                else
                {
                    sb.AppendLine($"<h2>{Html(sheet.Name)}</h2>");
                }
                sb.AppendLine(RenderHealthNfhsTable(state, district, chunk, rows));
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private static string RenderHealthNfhsTable(States? state, District? district, List<JObject> pageRows, List<JObject> allRows)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<table class='pdf-table compact-table health-table health-sample-table health-nfhs-table'>");
            sb.AppendLine("<colgroup><col style='width:40%' /><col style='width:10%' /><col style='width:10%' /><col style='width:10%' /><col style='width:10%' /><col style='width:10%' /><col style='width:10%' /></colgroup>");
            sb.AppendLine("<thead>");
            sb.AppendLine($"<tr><th rowspan='2'>Key Indicators</th><th colspan='3'>{Html(district?.Name ?? "District")}</th><th colspan='3'>{Html(state?.Name ?? "State")}</th></tr>");
            sb.AppendLine("<tr><th>Total</th><th>Rural</th><th>Urban</th><th>Total</th><th>Rural</th><th>Urban</th></tr>");
            sb.AppendLine("</thead><tbody>");
            foreach (var row in pageRows)
            {
                var indicator = RowValue(row, "Key Indicators") ?? "";
                var districtRow = FindHealthNfhsRow(allRows, state?.Name, district?.Name, indicator);
                var stateRow = FindHealthNfhsRow(allRows, state?.Name, null, indicator);
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{Html(indicator)}</td>");
                foreach (var metric in new[] { "Total", "Rural", "Urban" })
                    sb.AppendLine($"<td>{Html(HealthValueOrDash(districtRow, metric))}</td>");
                foreach (var metric in new[] { "Total", "Rural", "Urban" })
                    sb.AppendLine($"<td>{Html(HealthValueOrDash(stateRow, metric))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static JObject? FindHealthNfhsRow(List<JObject> rows, string? stateName, string? districtName, string indicator)
        {
            return rows.FirstOrDefault(x =>
                Matches(RowValue(x, "Key Indicators"), indicator) &&
                Matches(GetHealthGeoLabel(x), districtName ?? stateName));
        }

        private void AppendHealthSplitTablePages(StringBuilder sb, States? state, District? district, string title, List<string> headers, List<JObject> rows, int rowsPerPage, bool continued)
        {
            var pageCount = (int)Math.Ceiling(rows.Count / (double)rowsPerPage);
            for (var pageIndex = 0; pageIndex < pageCount; pageIndex++)
            {
                var pageRows = rows.Skip(pageIndex * rowsPerPage).Take(rowsPerPage).ToList();
                sb.AppendLine("<section class='page health-page'>");
                sb.AppendLine(RenderHeader("Health", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Health</div>");
                sb.AppendLine($"<h2>{Html(title)}</h2>");
                sb.AppendLine(RenderHealthTable(headers, pageRows));
                if (continued && pageIndex == pageCount - 1)
                    sb.AppendLine("<div class='subsection-title'>Contd...</div>");
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private static List<string> BuildHealthHeaders(WorkbookSheetData sheet)
        {
            var headers = BuildHeaders(sheet.Rows)
                .Where(x => !IsHealthFootnoteColumn(x))
                .ToList();

            if (headers.Count == 1 && Matches(headers[0], sheet.Name))
                return new List<string>();

            return headers;
        }

        private static List<JObject> FilterHealthDataRows(List<JObject> rows, List<string> headers)
        {
            return rows
                .Where(row => headers.Any(header => !string.IsNullOrWhiteSpace(ScalarToString(row[header]))))
                .ToList();
        }

        private static string RenderHealthTable(List<string> headers, IEnumerable<JObject> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<table class='pdf-table compact-table health-table'><colgroup>");
            foreach (var width in BuildHealthColumnWidths(headers.Count))
                sb.AppendLine($"<col style='width:{width}%' />");
            sb.AppendLine("</colgroup><thead><tr>");
            foreach (var header in headers)
                sb.AppendLine($"<th>{Html(HealthHeaderText(header))}</th>");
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

        private static List<decimal> BuildHealthColumnWidths(int count)
        {
            if (count <= 0) return new List<decimal>();
            if (count == 1) return new List<decimal> { 100m };
            if (count == 2) return new List<decimal> { 42m, 58m };

            var first = count > 7 ? 24m : 30m;
            var remaining = Math.Round((100m - first) / (count - 1), 2);
            var widths = new List<decimal> { first };
            for (var i = 1; i < count; i++)
                widths.Add(remaining);
            return widths;
        }

        private static int GetHealthRowsPerPage(string sheetName, int headerCount)
        {
            if (sheetName.Contains("Progress of Family Welfare", StringComparison.OrdinalIgnoreCase)) return 28;
            if (sheetName.Contains("National Family Health Survey", StringComparison.OrdinalIgnoreCase)) return 18;
            if (sheetName.Contains("Disabled Population by Type", StringComparison.OrdinalIgnoreCase)) return 24;
            if (headerCount >= 10) return 12;
            if (headerCount >= 7) return 16;
            return 22;
        }

        private static bool IsHealthResidenceGenderSheet(string sheetName)
        {
            return sheetName.Contains("Live Births Registered", StringComparison.OrdinalIgnoreCase)
                || sheetName.Contains("Still Births Registered", StringComparison.OrdinalIgnoreCase)
                || sheetName.Contains("Deaths Registered", StringComparison.OrdinalIgnoreCase)
                || sheetName.Contains("Infant Deaths Registered", StringComparison.OrdinalIgnoreCase);
        }

        private static string BuildHealthChart(string sheetName, List<JObject> rows, States? state, District? district, Dictionary<string, PdfChartConfig> chartConfigs)
        {
            var config = ResolveHealthChartConfig(sheetName, chartConfigs);
            if (Matches(sheetName, "Live Births Registered") ||
                Matches(sheetName, "Deaths Registered"))
                return BuildHealthResidenceGenderChart(config?.ChartTitle ?? sheetName, rows, state, district, config?.HeightPx ?? 300);

            if (sheetName.Contains("Houses used for Hospital", StringComparison.OrdinalIgnoreCase))
                return BuildHealthHousesChart(config?.ChartTitle ?? "Percentage of Houses used for Hospital/Dispensary", rows, state, district, config?.HeightPx ?? 300);

            if (sheetName.Contains("Percentage of Disabled Population by Type of Disability", StringComparison.OrdinalIgnoreCase))
                return BuildHealthDisabilityChart(config?.ChartTitle ?? sheetName, rows, state, district, config?.HeightPx ?? 300);

            return "";
        }

        private static PdfChartConfig? ResolveHealthChartConfig(string sheetName, Dictionary<string, PdfChartConfig> chartConfigs)
        {
            var blockCode = sheetName switch
            {
                var x when Matches(x, "Live Births Registered") => "V1_HEALTH_LIVE_BIRTHS_CHART",
                var x when Matches(x, "Deaths Registered") => "V1_HEALTH_DEATHS_CHART",
                var x when x.Contains("Percentage of Disabled Population by Type of Disability - Total", StringComparison.OrdinalIgnoreCase) => "V1_HEALTH_DISABLED_TOTAL_CHART",
                var x when x.Contains("Percentage of Disabled Population by Type of Disability - Rural", StringComparison.OrdinalIgnoreCase) => "V1_HEALTH_DISABLED_RURAL_CHART",
                var x when x.Contains("Percentage of Disabled Population by Type of Disability - Urban", StringComparison.OrdinalIgnoreCase) => "V1_HEALTH_DISABLED_URBAN_CHART",
                var x when x.Contains("Houses used for Hospital", StringComparison.OrdinalIgnoreCase) => "V1_HEALTH_HOSPITAL_HOUSES_CHART",
                _ => ""
            };
            return !string.IsNullOrWhiteSpace(blockCode) && chartConfigs.TryGetValue(blockCode, out var config) ? config : null;
        }

        private static string BuildHealthResidenceGenderChart(string title, List<JObject> rows, States? state, District? district, int height)
        {
            var labels = new[] { "Total", "Rural", "Urban" };
            decimal Value(string residence, string gender)
            {
                var row = FindHealthGeoRow(rows, state?.Name, district?.Name, residence);
                var direct = ParseDecimal(RowValue(row, gender, gender == "Persons" ? "Person" : gender));
                if (direct > 0) return direct;

                var wideRow = FindHealthGeoRow(rows, state?.Name, district?.Name, null);
                return ParseDecimal(RowValue(
                    wideRow,
                    $"{residence} {gender}",
                    $"{residence}_{gender}",
                    $"{residence} - {gender}",
                    gender == "Persons" ? $"{residence} Person" : $"{residence} {gender}"));
            }

            var series = new List<ChartData>
            {
                new("Persons", "#5b9bd5", labels.Select(x => Value(x, "Persons")).ToArray()),
                new("Male", "#ed7d31", labels.Select(x => Value(x, "Male")).ToArray()),
                new("Female", "#a5a5a5", labels.Select(x => Value(x, "Female")).ToArray())
            };
            return series.SelectMany(x => x.Values).Any(x => x > 0)
                ? RenderSvgGroupedBarChart(title, labels, series, height)
                : "";
        }

        private static string BuildHealthDisabilityChart(string title, List<JObject> rows, States? state, District? district, int height)
        {
            var categories = new[]
            {
                "In Seeing",
                "In Hearing",
                "In Speech",
                "In Movement",
                "Mental Retardation",
                "Mental Illness",
                "Any Other",
                "Multiple Disability"
            };
            var wideRow = FindHealthGeoRow(rows, state?.Name, district?.Name, null) ?? rows.FirstOrDefault();
            decimal Value(string category, string gender)
            {
                var categoryRow = FindHealthDisabilityRow(rows, state?.Name, district?.Name, category, gender);
                var direct = ParseDecimal(RowValue(categoryRow, "Unnao", district?.Name ?? "District", "Value", "Percentage"));
                if (direct > 0) return direct;

                var genderSuffix = gender == "Male" ? "_2" : gender == "Female" ? "_3" : "";
                return ParseDecimal(RowValue(
                    wideRow,
                    $"{category} {gender}",
                    $"{category}_{gender}",
                    $"{category} - {gender}",
                    $"{category}{genderSuffix}",
                    gender));
            }

            var series = new List<ChartData>
            {
                new("Persons", "#5b9bd5", categories.Select(x => Value(x, "Persons")).ToArray()),
                new("Male", "#ed7d31", categories.Select(x => Value(x, "Male")).ToArray()),
                new("Female", "#a5a5a5", categories.Select(x => Value(x, "Female")).ToArray())
            };
            return series.SelectMany(x => x.Values).Any(x => x > 0)
                ? RenderSvgGroupedBarChart(title, categories, series, height)
                : "";
        }

        private static string BuildHealthHousesChart(string title, List<JObject> rows, States? state, District? district, int height)
        {
            var labels = new[] { district?.Name ?? "District", state?.Name ?? "State", "India" };
            var geoRows = new[]
            {
                new[] { FindHealthGeoRow(rows, state?.Name, district?.Name, "Rural"), FindHealthGeoRow(rows, state?.Name, district?.Name, "Urban") },
                new[] { FindHealthGeoRow(rows, state?.Name, null, "Rural"), FindHealthGeoRow(rows, state?.Name, null, "Urban") },
                new[] { FindHealthGeoRow(rows, "India", null, "Rural"), FindHealthGeoRow(rows, "India", null, "Urban") }
            };
            decimal Percent(JObject? row, JObject? rural, JObject? urban)
            {
                var value = ParseDecimal(RowValue(row, "Hospital/ Dispensary etc.", "Hospital Dispensary etc.", "Hospital_Dispensary_etc"));
                var total = ParseDecimal(RowValue(rural, "Hospital/ Dispensary etc.", "Hospital Dispensary etc.", "Hospital_Dispensary_etc")) +
                            ParseDecimal(RowValue(urban, "Hospital/ Dispensary etc.", "Hospital Dispensary etc.", "Hospital_Dispensary_etc"));
                return total <= 0 ? 0 : Math.Round(value * 100 / total, 2);
            }
            var series = new List<ChartData>
            {
                new("Rural", "#5b9bd5", geoRows.Select(x => Percent(x[0], x[0], x[1])).ToArray()),
                new("Urban", "#ed7d31", geoRows.Select(x => Percent(x[1], x[0], x[1])).ToArray())
            };
            return series.SelectMany(x => x.Values).Any(x => x > 0)
                ? RenderSvgGroupedBarChart(title, labels, series, height)
                : "";
        }

        private static JObject? FindHealthDisabilityRow(List<JObject> rows, string? stateName, string? districtName, string category, string gender)
        {
            return rows.FirstOrDefault(x =>
                Matches(RowValue(x, "Type of Disability", "Type_of_Disability", "Disability"), category) &&
                Matches(RowValue(x, "Gender"), gender) &&
                (districtName == null || Matches(GetHealthGeoLabel(x), districtName) || !string.IsNullOrWhiteSpace(RowValue(x, districtName))));
        }

        private static JObject? FindHealthGeoRow(List<JObject> rows, string? stateName, string? districtName, string? residence)
        {
            return rows.FirstOrDefault(x =>
                (string.IsNullOrWhiteSpace(residence) || Matches(RowValue(x, "Residence"), residence)) &&
                Matches(GetHealthGeoLabel(x), districtName ?? stateName));
        }

        private static string? GetHealthGeoLabel(JObject row)
        {
            foreach (var alias in new[] { "District", "Districts", "State", "States" })
            {
                var direct = RowValue(row, alias);
                if (!string.IsNullOrWhiteSpace(direct))
                    return direct;
            }

            return row.Properties()
                .FirstOrDefault(x => !IsHealthFootnoteColumn(x.Name) && HealthSampleOrder.Any(name => Matches(name, x.Name)))
                ?.Value?.ToString();
        }

        private static string HealthHeaderText(string header)
        {
            return HealthSampleOrder.Any(x => Matches(x, header)) ? "District" : HeaderText(header);
        }

        private static bool IsHealthMarriedCouplesIdentityHeader(string header)
        {
            return header.Contains("Dwelling", StringComparison.OrdinalIgnoreCase)
                || Matches(header, "District")
                || header.Contains("Married Couples", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsHealthMarriedCouplesFirstPageHeader(string header)
        {
            return header.Contains("Total", StringComparison.OrdinalIgnoreCase)
                || header.Contains("No Exclusive", StringComparison.OrdinalIgnoreCase)
                || Matches(header, "One Room")
                || Matches(header, "Two Rooms");
        }

        private static bool IsHealthMarriedCouplesSecondPageHeader(string header)
        {
            return Matches(header, "Three Rooms")
                || Matches(header, "Four Rooms")
                || Matches(header, "Five Rooms")
                || header.Contains("Six Rooms", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsHealthFootnoteColumn(string header)
        {
            return string.IsNullOrWhiteSpace(header)
                || header.Contains("Footnote", StringComparison.OrdinalIgnoreCase)
                || header.Contains("Note", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsHealthIdentityColumn(string header)
        {
            return Matches(header, "State")
                || Matches(header, "States")
                || Matches(header, "District")
                || Matches(header, "Districts")
                || Matches(header, "Year")
                || Matches(header, "Unit")
                || Matches(header, "Residence");
        }
    }
}
