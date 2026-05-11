using System.Text;
using System.Globalization;
using EBookStore.Web.Models;
using Newtonsoft.Json.Linq;

namespace EBookStore.Web.Service
{
    public partial class FactbookPdfV1Generator
    {
        private string BuildLabourAndWorkforceHtml(CreateFactBookDetails? detail, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml("Labour and Workforce", theme, pageNumberStart);
            var sheets = ExtractWorksheets(detail?.UploadExcelData);
            if (detail == null || sheets.Count == 0)
            {
                sb.AppendLine(RenderErrorPage("Labour and Workforce", "No uploaded JSON data was found for Labour and Workforce.", state, district));
                return EndHtml(sb);
            }

            var byName = sheets.ToDictionary(x => x.Name, x => x.Rows, StringComparer.OrdinalIgnoreCase);
            var totalWorkers = GetRows(byName, "TotalWorkers");
            AppendLabourTotalWorkersPage(sb, state, district, totalWorkers);
            AppendLabourMainWorkersPage(sb, state, district, GetRows(byName, "MainWorkers"));
            AppendLabourMarginalWorkersPage(sb, state, district, GetRows(byName, "MarginalWorkers"));
            AppendLabourNonWorkersPage(sb, state, district, GetRows(byName, "NonWorkers"), totalWorkers);
            AppendLabourEmploymentIndicatorsPage(sb, state, district, GetRows(byName, "Employment_Indicators"));
            AppendLabourWorkParticipationRatePage(sb, state, district, GetRows(byName, "Work_Participation_Rate"));
            AppendLabourAverageWagesPage(sb, state, district, GetRows(byName, "AWEDReceived"));
            AppendLabourWageRatesPage(sb, state, district, GetRows(byName, "WageRateUnskilledManualWorkers"), GetRows(byName, "DAWRCenter"));
            AppendLabourGenericSheetPages(sb, state, district, "Average Time Spent in Various Activities", GetRows(byName, "ATSin_VariousActivities"), 12);
            AppendLabourGenericSheetPages(sb, state, district, "Average Time Spent in Unpaid Activities", GetRows(byName, "ATSin_UnpaidActivities"), 18);
            AppendLabourGenericSheetPages(sb, state, district, "Percentage Distribution of Households by Labour Status", GetRows(byName, "PDHLabour"), 18);
            AppendLabourGenericSheetPages(sb, state, district, "Employees Availing Social Security Benefits", GetRows(byName, "EASSBEmployees"), 18);
            AppendLabourGenericSheetPages(sb, state, district, "Number of Job Seekers Registered and Vacancies Notified", GetRows(byName, "NJSRVNotified"), 12);
            AppendLabourGenericSheetPages(sb, state, district, "Employees in Government Departments", GetRows(byName, "UK_12"), 18);
            return EndHtml(sb);
        }

        private void AppendLabourTotalWorkersPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Labour and Workforce", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Labour and Workforce</div>");
            sb.AppendLine("<h2>Total Workers</h2>");
            var year = GetFirstNonEmpty(dataRows, "Year");
            sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>{Html(year is string y && !string.IsNullOrWhiteSpace(y) ? $"({y})" : "(2011)")}</div>");
            sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>Residence</th><th>District</th><th>Persons</th><th>Males</th><th>Females</th></tr></thead><tbody>");
            foreach (var residence in new[] { "Total", "Rural", "Urban" })
            {
                var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, residence);
                var stateRow = FindGeoRow(dataRows, state?.Name, null, residence);
                var indiaRow = FindGeoRow(dataRows, "India", null, residence);
                AppendLabourTotalWorkersValueRow(sb, residence, district?.Name ?? "District", districtRow, true);
                AppendLabourTotalWorkersValueRow(sb, null, state?.Name ?? "State", stateRow, false);
                AppendLabourTotalWorkersValueRow(sb, null, "India", indiaRow, false);
                AppendLabourTotalWorkersRankRow(sb, "Rank of District in State", dataRows, state?.Name, district?.Name, residence, true);
                AppendLabourTotalWorkersRankRow(sb, "Rank of District in India", dataRows, state?.Name, district?.Name, residence, false);
            }
            sb.AppendLine("</tbody></table>");

            var totalDistrict = FindGeoRow(dataRows, state?.Name, district?.Name, "Total");
            var ruralDistrict = FindGeoRow(dataRows, state?.Name, district?.Name, "Rural");
            var urbanDistrict = FindGeoRow(dataRows, state?.Name, district?.Name, "Urban");
            sb.AppendLine("<div class='tight-chart'>");
            sb.AppendLine(RenderSvgGroupedBarChart(
                "Percentage of Total Workers to Total Population",
                new[] { "Persons", "Male", "Female" },
                new List<ChartData>
                {
                    new("Total", "#d89a94", new[] { ComputeWorkersPercent(totalDistrict, "Persons"), ComputeWorkersPercent(totalDistrict, "Male"), ComputeWorkersPercent(totalDistrict, "Female") }),
                    new("Rural", "#a8c686", new[] { ComputeWorkersPercent(ruralDistrict, "Persons"), ComputeWorkersPercent(ruralDistrict, "Male"), ComputeWorkersPercent(ruralDistrict, "Female") }),
                    new("Urban", "#e5c97a", new[] { ComputeWorkersPercent(urbanDistrict, "Persons"), ComputeWorkersPercent(urbanDistrict, "Male"), ComputeWorkersPercent(urbanDistrict, "Female") })
                },
                205));
            sb.AppendLine("</div>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendLabourMainWorkersPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            var categoriesPage1 = new[]
            {
                new WorkerCategory("Total Main Workers", "TotalMainWorkers"),
                new WorkerCategory("Cultivators", "Cultivators"),
                new WorkerCategory("Agricultural Labourers", "AgriculturalLabourers")
            };
            var categoriesPage2 = new[]
            {
                new WorkerCategory("Household Industries", "HouseholdIndustries"),
                new WorkerCategory("Other Workers", "OtherWorkers")
            };

            AppendLabourNestedWorkerPage(sb, state, district, dataRows, "Main Workers", categoriesPage1, "(2011)");
            AppendLabourNestedWorkerPage(sb, state, district, dataRows, "Main Workers", categoriesPage2, "(2011)");
        }

        private void AppendLabourMarginalWorkersPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            var categoriesPage1 = new[]
            {
                new WorkerCategory("Total Marginal Workers", "TotalMarginalWorkers"),
                new WorkerCategory("Cultivators", "Cultivators"),
                new WorkerCategory("Agricultural Labourers", "AgriculturalLabourers")
            };
            var categoriesPage2 = new[]
            {
                new WorkerCategory("Household Industries", "HouseholdIndustries"),
                new WorkerCategory("Other Workers", "OtherWorkers")
            };

            AppendLabourNestedWorkerPage(sb, state, district, dataRows, "Marginal Workers", categoriesPage1, "(2011)");
            AppendLabourNestedWorkerPage(sb, state, district, dataRows, "Marginal Workers", categoriesPage2, "(2011)");
        }

        private void AppendLabourNestedWorkerPage(StringBuilder sb, States? state, District? district, List<JObject> dataRows, string title, WorkerCategory[] categories, string defaultYear)
        {
            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Labour and Workforce", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Labour and Workforce</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            var year = GetFirstNonEmpty(dataRows, "Year");
            sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>{Html(year is string y && !string.IsNullOrWhiteSpace(y) ? $"({y})" : defaultYear)}</div>");
            sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>Residence</th><th>Workers</th><th>Gender</th><th>" + Html(district?.Name ?? "District") + "</th><th>" + Html(state?.Name ?? "State") + "</th><th>India</th><th>Rank of<br>District<br>in State</th><th>Rank of<br>District<br>in India</th></tr></thead><tbody>");
            AppendLabourNestedWorkerTableBody(sb, dataRows, state, district, categories);
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendLabourNonWorkersPage(StringBuilder sb, States? state, District? district, List<JObject> nonWorkerRows, List<JObject> totalWorkerRows)
        {
            var dataRows = FilterDataRows(nonWorkerRows);
            var workerRows = FilterDataRows(totalWorkerRows);
            if (dataRows.Count == 0) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Labour and Workforce", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Labour and Workforce</div>");
            sb.AppendLine("<h2>Non-Workers</h2>");
            var year = GetFirstNonEmpty(dataRows, "Year");
            sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>{Html(year is string y && !string.IsNullOrWhiteSpace(y) ? $"({y})" : "(2011)")}</div>");
            sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>Residence</th><th>District</th><th>Persons</th><th>Males</th><th>Females</th></tr></thead><tbody>");
            foreach (var residence in new[] { "Total", "Rural", "Urban" })
            {
                var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, residence);
                var stateRow = FindGeoRow(dataRows, state?.Name, null, residence);
                var indiaRow = FindGeoRow(dataRows, "India", null, residence);
                AppendLabourTotalWorkersValueRow(sb, residence, district?.Name ?? "District", districtRow, true);
                AppendLabourTotalWorkersValueRow(sb, null, state?.Name ?? "State", stateRow, false);
                AppendLabourTotalWorkersValueRow(sb, null, "India", indiaRow, false);
                AppendLabourTotalWorkersRankRow(sb, "Rank of District in State", dataRows, state?.Name, district?.Name, residence, true);
                AppendLabourTotalWorkersRankRow(sb, "Rank of District in India", dataRows, state?.Name, district?.Name, residence, false);
            }
            sb.AppendLine("</tbody></table>");
            var labels = new[] { district?.Name ?? "District", state?.Name ?? "State", "India" };
            sb.AppendLine(RenderSvgGroupedBarChart(
                "Percentage of Non-Workers to Total Population",
                labels,
                new List<ChartData>
                {
                    new("Total", "#bf2d93", new[] { ComputeNonWorkersPercent(dataRows, workerRows, state?.Name, district?.Name, "Total"), ComputeNonWorkersPercent(dataRows, workerRows, state?.Name, null, "Total"), ComputeNonWorkersPercent(dataRows, workerRows, "India", null, "Total") }),
                    new("Rural", "#de6f9f", new[] { ComputeNonWorkersPercent(dataRows, workerRows, state?.Name, district?.Name, "Rural"), ComputeNonWorkersPercent(dataRows, workerRows, state?.Name, null, "Rural"), ComputeNonWorkersPercent(dataRows, workerRows, "India", null, "Rural") }),
                    new("Urban", "#f1d6dc", new[] { ComputeNonWorkersPercent(dataRows, workerRows, state?.Name, district?.Name, "Urban"), ComputeNonWorkersPercent(dataRows, workerRows, state?.Name, null, "Urban"), ComputeNonWorkersPercent(dataRows, workerRows, "India", null, "Urban") })
                },
                300));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendLabourEmploymentIndicatorsPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;
            var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, null);
            var stateRow = FindGeoRow(dataRows, state?.Name, null, null);
            var indiaRow = FindGeoRow(dataRows, "India", null, null);

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Labour and Workforce", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Labour and Workforce</div>");
            sb.AppendLine("<h2>Employment Indicators</h2>");
            var year = GetFirstNonEmpty(dataRows, "Year");
            sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>{Html(year is string y && !string.IsNullOrWhiteSpace(y) ? $"({y})" : "(2023-2024)")}</div>");
            sb.AppendLine("<table class='pdf-table compact-table labour-reference-table'><thead><tr><th>Employment Indicators</th><th>District</th><th>Total</th><th>Rural</th><th>Urban</th></tr></thead><tbody>");
            AppendEmploymentIndicatorRows(sb, "Labour Force Participation Rate (%)", "LabourForceParticipationRate", districtRow, stateRow, indiaRow, dataRows, district?.Name, state?.Name);
            AppendEmploymentIndicatorRows(sb, "Worker Population Ratio (%)", "WorkerPopulationRatio", districtRow, stateRow, indiaRow, dataRows, district?.Name, state?.Name);
            AppendEmploymentIndicatorRows(sb, "Unemployment Rate (%)", "UnemploymentRate", districtRow, stateRow, indiaRow, dataRows, district?.Name, state?.Name);
            sb.AppendLine("</tbody></table>");
            sb.AppendLine(RenderSvgGroupedBarChart(
                "Worker Population Ratio",
                new[] { district?.Name ?? "District", state?.Name ?? "State", "India" },
                new List<ChartData>
                {
                    new("Total", "#d89a94", new[] { ResolvePathDecimal(districtRow, LabourIndicatorPath("WorkerPopulationRatio", "Total")), ResolvePathDecimal(stateRow, LabourIndicatorPath("WorkerPopulationRatio", "Total")), ResolvePathDecimal(indiaRow, LabourIndicatorPath("WorkerPopulationRatio", "Total")) }),
                    new("Rural", "#a8c686", new[] { ResolvePathDecimal(districtRow, LabourIndicatorPath("WorkerPopulationRatio", "Rural")), ResolvePathDecimal(stateRow, LabourIndicatorPath("WorkerPopulationRatio", "Rural")), ResolvePathDecimal(indiaRow, LabourIndicatorPath("WorkerPopulationRatio", "Rural")) }),
                    new("Urban", "#e5c97a", new[] { ResolvePathDecimal(districtRow, LabourIndicatorPath("WorkerPopulationRatio", "Urban")), ResolvePathDecimal(stateRow, LabourIndicatorPath("WorkerPopulationRatio", "Urban")), ResolvePathDecimal(indiaRow, LabourIndicatorPath("WorkerPopulationRatio", "Urban")) })
                },
                320));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendLabourAverageWagesPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            var particulars = dataRows.Select(x => RowValue(x, "Particulars")).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (particulars.Count == 0) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Labour and Workforce", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Labour and Workforce</div>");
            sb.AppendLine("<h2>Estimated Average Number of Hours Actually Worked in a Week by Workers in Different Status in Employment</h2>");
            var year = GetFirstNonEmpty(dataRows, "Year");
            sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>{Html(year is string y && !string.IsNullOrWhiteSpace(y) ? $"({y})" : "(2023-2024)")}</div>");
            sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>Particulars</th><th>District</th><th>Total</th><th>Rural</th><th>Urban</th></tr></thead><tbody>");

            foreach (var particular in particulars)
            {
                var districtRow = FindLabourParticularRow(dataRows, state?.Name, district?.Name, particular);
                var stateRow = FindLabourParticularRow(dataRows, state?.Name, null, particular);
                var indiaRow = FindLabourParticularRow(dataRows, "India", null, particular);
                AppendLabourMetricValueRow(sb, particular, district?.Name ?? "District", districtRow, true);
                AppendLabourMetricValueRow(sb, null, state?.Name ?? "State", stateRow, false);
                AppendLabourMetricValueRow(sb, null, "India", indiaRow, false);
                AppendLabourMetricRankRow(sb, null, "Rank of District in State", dataRows, district?.Name, state?.Name, "Particulars", particular!, true, "Total", "Rural", "Urban");
                AppendLabourMetricRankRow(sb, null, "Rank of District in India", dataRows, district?.Name, state?.Name, "Particulars", particular!, false, "Total", "Rural", "Urban");
            }

            sb.AppendLine("</tbody></table>");
            var districtValues = particulars.Select(x => ParseDecimal(RowValue(FindLabourParticularRow(dataRows, state?.Name, district?.Name, x), "Total"))).ToArray();
            sb.AppendLine(RenderSvgGroupedBarChart(
                "Estimated Average Number of Hours Actually Worked in a Week by Workers",
                particulars.Select(x => ShortLabourParticular(x!)).ToArray(),
                new List<ChartData> { new("", "#d9782c", districtValues) },
                205));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendLabourWageRatesPage(StringBuilder sb, States? state, District? district, List<JObject> wageRows, List<JObject> dailyRows)
        {
            var wages = FilterDataRows(wageRows);
            var daily = FilterDataRows(dailyRows);
            if (wages.Count == 0 && daily.Count == 0) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Labour and Workforce", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Labour and Workforce</div>");

            if (wages.Count > 0)
            {
                var row = wages.FirstOrDefault(x => Matches(RowValue(x, "State", "States"), state?.Name)) ?? wages.FirstOrDefault();
                sb.AppendLine("<h2>Wage Rate for Unskilled Manual Workers under Mahatma Gandhi National Rural Employment Guarantee Act</h2>");
                sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>State</th><th>Wage Rate Per Day</th><th>Rank in India</th></tr></thead><tbody>");
                sb.AppendLine($"<tr><td>{Html(RowValue(row, "State", "States") ?? state?.Name ?? "State")}</td><td>{Html(RowValue(row, "WageRatePerDay", "Wage Rate (In Rs./Day)"))}</td><td>{Html(RowValue(row, "RankInIndia", "Rank of the State in India"))}</td></tr>");
                sb.AppendLine("</tbody></table>");
            }

            if (daily.Count > 0)
            {
                sb.AppendLine("<h2 class='subsection-title'>Daily Agricultural Wages Rate at Center</h2>");
                var year = GetFirstNonEmpty(daily, "Year");
                var unit = GetFirstNonEmpty(daily, "Unit");
                sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>{Html($"{unit ?? "In Rs."} {year ?? ""}".Trim())}</div>");
                sb.AppendLine("<table class='pdf-table compact-table labour-small-table'><thead><tr><th>Labour Category</th><th>Labour Type</th><th>Center</th><th>Gender</th><th>Wage Rate</th></tr></thead><tbody>");
                foreach (var row in daily.Take(22))
                    sb.AppendLine($"<tr><td>{Html(RowValue(row, "LabourCategory", "Labour Category"))}</td><td>{Html(RowValue(row, "LabourType", "Labour Type"))}</td><td>{Html(RowValue(row, "Centre"))}</td><td>{Html(RowValue(row, "Sex"))}</td><td>{Html(RowValue(row, "WageRate", "Wages Rate"))}</td></tr>");
                sb.AppendLine("</tbody></table>");
            }

            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendLabourWorkParticipationRatePage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Labour and Workforce", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Labour and Workforce</div>");
            sb.AppendLine("<h2>Work Participation Rate</h2>");
            var year = GetFirstNonEmpty(dataRows, "Year");
            sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>{Html(year is string y && !string.IsNullOrWhiteSpace(y) ? $"({y})" : "(2011)")}</div>");
            sb.AppendLine("<table class='pdf-table compact-table labour-reference-table'><thead><tr><th>Residence</th><th>District</th><th>Persons</th><th>Male</th><th>Female</th></tr></thead><tbody>");
            foreach (var residence in new[] { "Total", "Rural", "Urban" })
            {
                var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, null);
                var stateRow = FindGeoRow(dataRows, state?.Name, null, null);
                var indiaRow = FindGeoRow(dataRows, "India", null, null);
                AppendLabourMetricValueRow(sb, residence, district?.Name ?? "District", districtRow, true, WorkParticipationPath(residence, "Persons"), WorkParticipationPath(residence, "Male"), WorkParticipationPath(residence, "Female"));
                AppendLabourMetricValueRow(sb, null, state?.Name ?? "State", stateRow, false, WorkParticipationPath(residence, "Persons"), WorkParticipationPath(residence, "Male"), WorkParticipationPath(residence, "Female"));
                AppendLabourMetricValueRow(sb, null, "India", indiaRow, false, WorkParticipationPath(residence, "Persons"), WorkParticipationPath(residence, "Male"), WorkParticipationPath(residence, "Female"));
                AppendLabourMetricRankRow(sb, null, "Rank of District in State", dataRows, district?.Name, state?.Name, null, null, true, WorkParticipationPath(residence, "Persons"), WorkParticipationPath(residence, "Male"), WorkParticipationPath(residence, "Female"));
                AppendLabourMetricRankRow(sb, null, "Rank of District in India", dataRows, district?.Name, state?.Name, null, null, false, WorkParticipationPath(residence, "Persons"), WorkParticipationPath(residence, "Male"), WorkParticipationPath(residence, "Female"));
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendLabourGenericSheetPages(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, int rowsPerPage)
        {
            var dataRows = FilterLabourGenericRows(rows, state, district);
            if (dataRows.Count == 0) return;

            var flatRows = dataRows.Select(FlattenJsonObject).ToList();
            var headers = flatRows
                .SelectMany(x => x.Keys)
                .Where(x => !NormalizeKey(x).StartsWith("footnote", StringComparison.Ordinal))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(12)
                .ToList();

            if (headers.Count == 0) return;

            var chunks = flatRows.Chunk(rowsPerPage).ToList();
            for (var i = 0; i < chunks.Count; i++)
            {
                sb.AppendLine("<section class='page'>");
                sb.AppendLine(RenderHeader("Labour and Workforce", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Labour and Workforce</div>");
                sb.AppendLine($"<h2>{Html(title)}{(chunks.Count > 1 ? Html($" (page {i + 1}/{chunks.Count})") : "")}</h2>");
                var year = GetFirstNonEmpty(dataRows, "Year");
                var unit = GetFirstNonEmpty(dataRows, "Unit");
                if (year != null || unit != null)
                    sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>{Html($"{unit ?? ""} {year ?? ""}".Trim())}</div>");
                sb.AppendLine(RenderFlatLabourTable(headers, chunks[i]));
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private void AppendLabourNestedWorkerTableBody(StringBuilder sb, List<JObject> dataRows, States? state, District? district, WorkerCategory[] categories)
        {
            var residences = new[] { "Total", "Rural", "Urban" };
            var genders = new[] { "Persons", "Male", "Female" };
            foreach (var residence in residences)
            {
                var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, residence);
                var stateRow = FindGeoRow(dataRows, state?.Name, null, residence);
                var indiaRow = FindGeoRow(dataRows, "India", null, residence);
                var firstResidence = true;
                foreach (var category in categories)
                {
                    var firstCategory = true;
                    foreach (var gender in genders)
                    {
                        sb.AppendLine("<tr>");
                        if (firstResidence)
                        {
                            sb.AppendLine($"<td rowspan='{categories.Length * genders.Length}' style='vertical-align:top;'><b>{Html(residence)}</b></td>");
                            firstResidence = false;
                        }
                        if (firstCategory)
                        {
                            sb.AppendLine($"<td rowspan='{genders.Length}' style='vertical-align:top;'><b>{Html(category.Name)}</b></td>");
                            firstCategory = false;
                        }
                        sb.AppendLine($"<td>{Html(gender)}</td>");
                        sb.AppendLine($"<td>{Html(GetPathScalarText(districtRow, LabourWorkerPath(category, gender)))}</td>");
                        sb.AppendLine($"<td>{Html(GetPathScalarText(stateRow, LabourWorkerPath(category, gender)))}</td>");
                        sb.AppendLine($"<td>{Html(GetPathScalarText(indiaRow, LabourWorkerPath(category, gender)))}</td>");
                        sb.AppendLine($"<td>{RankText(GetLabourNestedRank(dataRows, state?.Name, district?.Name, residence, category.Field, gender, true))}</td>");
                        sb.AppendLine($"<td>{RankText(GetLabourNestedRank(dataRows, state?.Name, district?.Name, residence, category.Field, gender, false))}</td>");
                        sb.AppendLine("</tr>");
                    }
                }
            }
        }

        private sealed record WorkerCategory(string Name, string Field);

        private static void AppendEmploymentIndicatorRows(StringBuilder sb, string label, string path, JObject? districtRow, JObject? stateRow, JObject? indiaRow, List<JObject> rows, string? districtName, string? stateName)
        {
            AppendLabourMetricValueRow(sb, label, districtName ?? "District", districtRow, true, LabourIndicatorPath(path, "Total"), LabourIndicatorPath(path, "Rural"), LabourIndicatorPath(path, "Urban"));
            AppendLabourMetricValueRow(sb, null, stateName ?? "State", stateRow, false, LabourIndicatorPath(path, "Total"), LabourIndicatorPath(path, "Rural"), LabourIndicatorPath(path, "Urban"));
            AppendLabourMetricValueRow(sb, null, "India", indiaRow, false, LabourIndicatorPath(path, "Total"), LabourIndicatorPath(path, "Rural"), LabourIndicatorPath(path, "Urban"));
            AppendLabourMetricRankRow(sb, null, "Rank of District in State", rows, districtName, stateName, null, null, true, LabourIndicatorPath(path, "Total"), LabourIndicatorPath(path, "Rural"), LabourIndicatorPath(path, "Urban"));
            AppendLabourMetricRankRow(sb, null, "Rank of District in India", rows, districtName, stateName, null, null, false, LabourIndicatorPath(path, "Total"), LabourIndicatorPath(path, "Rural"), LabourIndicatorPath(path, "Urban"));
        }

        private static string LabourWorkerPath(WorkerCategory category, string gender)
        {
            return $"{category.Field}.{gender}|{category.Name} - {gender}";
        }

        private static string LabourIndicatorPath(string path, string residence)
        {
            var title = path switch
            {
                "LabourForceParticipationRate" => "Labour Force Participation Rate (%)",
                "WorkerPopulationRatio" => "Worker Population Ratio (%)",
                "UnemploymentRate" => "Unemployment Rate (%)",
                _ => path
            };

            return $"{path}.{residence}|{title} - {residence}";
        }

        private static string WorkParticipationPath(string residence, string gender)
        {
            return $"{residence}.{gender}|{residence} - {gender}";
        }

        private static void AppendLabourMetricValueRow(StringBuilder sb, string? group, string label, JObject? row, bool firstRow, params string[] paths)
        {
            sb.AppendLine("<tr>");
            if (firstRow)
                sb.AppendLine($"<td rowspan='5'><strong>{Html(group)}</strong></td>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            foreach (var path in paths.Length == 0 ? new[] { "Total", "Rural", "Urban" } : paths)
                sb.AppendLine($"<td>{Html(FormatDecimalText(ResolvePathDecimal(row, path)))}</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendLabourMetricRankRow(StringBuilder sb, string? group, string label, List<JObject> rows, string? districtName, string? stateName, string? matchField, string? matchValue, bool stateOnly, params string[] paths)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td><strong>{Html(label)}</strong></td>");
            foreach (var path in paths.Length == 0 ? new[] { "Total", "Rural", "Urban" } : paths)
                sb.AppendLine($"<td>{RankText(GetLabourPathRank(rows, districtName, stateName, path, matchField, matchValue, stateOnly))}</td>");
            sb.AppendLine("</tr>");
        }

        private static int? GetLabourPathRank(List<JObject> rows, string? districtName, string? stateName, string path, string? matchField, string? matchValue, bool stateOnly)
        {
            if (string.IsNullOrWhiteSpace(districtName))
                return null;

            var filtered = rows.Where(x => !string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")));
            if (stateOnly && !string.IsNullOrWhiteSpace(stateName))
                filtered = filtered.Where(x => Matches(RowValue(x, "State", "States"), stateName));
            if (!string.IsNullOrWhiteSpace(matchField) && !string.IsNullOrWhiteSpace(matchValue))
                filtered = filtered.Where(x => Matches(RowValue(x, matchField), matchValue));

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

        private static JObject? FindLabourParticularRow(List<JObject> rows, string? stateName, string? districtName, string? particular)
        {
            return rows.FirstOrDefault(x =>
                (string.IsNullOrWhiteSpace(stateName) || Matches(RowValue(x, "State", "States"), stateName)) &&
                (districtName == null ? string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")) : Matches(RowValue(x, "District", "Districts"), districtName)) &&
                Matches(RowValue(x, "Particulars"), particular));
        }

        private static string ShortLabourParticular(string value)
        {
            return value.Replace("Regular Wage/Salaried Employees", "Regular Wage")
                .Replace("Casual Labourer", "Casual Labour");
        }

        private static List<JObject> FilterLabourGenericRows(List<JObject> rows, States? state, District? district)
        {
            var dataRows = FilterDataRows(rows);
            var filtered = dataRows.Where(x =>
                Matches(RowValue(x, "State", "States"), "India") ||
                Matches(RowValue(x, "State", "States"), state?.Name) ||
                Matches(RowValue(x, "District", "Districts"), district?.Name)).ToList();
            return filtered.Count > 0 ? filtered : dataRows;
        }

        private static Dictionary<string, string> FlattenJsonObject(JObject row)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            FlattenJsonToken(result, "", row);
            return result;
        }

        private static void FlattenJsonToken(Dictionary<string, string> result, string prefix, JToken? token)
        {
            if (token is JObject obj)
            {
                foreach (var prop in obj.Properties())
                    FlattenJsonToken(result, string.IsNullOrWhiteSpace(prefix) ? prop.Name : $"{prefix}.{prop.Name}", prop.Value);
                return;
            }

            if (token is JArray arr)
            {
                result[prefix] = string.Join(", ", arr.Select(ScalarToString));
                return;
            }

            if (!string.IsNullOrWhiteSpace(prefix))
                result[prefix] = ScalarToString(token);
        }

        private static string RenderFlatLabourTable(List<string> headers, IEnumerable<Dictionary<string, string>> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<table class='pdf-table compact-table labour-small-table'><thead><tr>");
            foreach (var header in headers)
                sb.AppendLine($"<th>{Html(HeaderText(header))}</th>");
            sb.AppendLine("</tr></thead><tbody>");
            foreach (var row in rows)
            {
                sb.AppendLine("<tr>");
                foreach (var header in headers)
                    sb.AppendLine($"<td>{Html(row.TryGetValue(header, out var value) ? value : "")}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static string FormatDecimalText(decimal value)
        {
            return value == 0m ? "-" : value.ToString("0.##");
        }

        private static decimal ComputeNonWorkersPercent(List<JObject> nonRows, List<JObject> workerRows, string? stateName, string? districtName, string residence)
        {
            var non = FindGeoRow(nonRows, stateName, districtName, residence);
            var worker = FindGeoRow(workerRows, stateName, districtName, residence);
            var nonVal = ParseDecimal(RowValue(non, "Persons"));
            var workerVal = ParseDecimal(RowValue(worker, "Persons"));
            var total = nonVal + workerVal;
            if (total <= 0) return 0m;
            return Math.Round((nonVal / total) * 100m, 2);
        }

        private static void AppendLabourTotalWorkersValueRow(StringBuilder sb, string? residence, string label, JObject? row, bool addResidence)
        {
            sb.AppendLine("<tr>");
            if (addResidence)
                sb.AppendLine($"<td rowspan='5'><b>{Html(residence)}</b></td>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td>{Html(RowValue(row, "Persons"))}</td>");
            sb.AppendLine($"<td>{Html(RowValue(row, "Male"))}</td>");
            sb.AppendLine($"<td>{Html(RowValue(row, "Female"))}</td>");
            sb.AppendLine("</tr>");
        }

        private void AppendLabourTotalWorkersRankRow(StringBuilder sb, string label, List<JObject> rows, string? stateName, string? districtName, string residence, bool stateOnly)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td><b>{Html(label)}</b></td>");
            sb.AppendLine($"<td>{RankText(GetLabourScalarRank(rows, stateName, districtName, residence, "Persons", stateOnly))}</td>");
            sb.AppendLine($"<td>{RankText(GetLabourScalarRank(rows, stateName, districtName, residence, "Male", stateOnly))}</td>");
            sb.AppendLine($"<td>{RankText(GetLabourScalarRank(rows, stateName, districtName, residence, "Female", stateOnly))}</td>");
            sb.AppendLine("</tr>");
        }

        private static int? GetLabourScalarRank(List<JObject> rows, string? stateName, string? districtName, string residence, string field, bool stateOnly)
        {
            var districtRow = FindGeoRow(rows, stateName, districtName, residence);
            var target = ParseDecimal(RowValue(districtRow, field));
            if (target <= 0) return null;
            var filtered = rows.Where(x => !string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")) && Matches(RowValue(x, "Residence"), residence));
            if (stateOnly && !string.IsNullOrWhiteSpace(stateName))
                filtered = filtered.Where(x => Matches(RowValue(x, "State", "States"), stateName));
            var ranked = filtered.Select(x => ParseDecimal(RowValue(x, field))).Where(v => v > 0).ToList();
            if (ranked.Count < 2) return null;
            return ranked.Count(v => v > target) + 1;
        }

        private static int? GetLabourNestedRank(List<JObject> rows, string? stateName, string? districtName, string residence, string field, string gender, bool stateOnly)
        {
            var districtRow = FindGeoRow(rows, stateName, districtName, residence);
            var category = new WorkerCategory(FieldToLabourWorkerTitle(field), field);
            var path = LabourWorkerPath(category, gender);
            var target = ResolvePathDecimal(districtRow, path);
            if (target <= 0) return null;
            var filtered = rows.Where(x => !string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")) && Matches(RowValue(x, "Residence"), residence));
            if (stateOnly && !string.IsNullOrWhiteSpace(stateName))
                filtered = filtered.Where(x => Matches(RowValue(x, "State", "States"), stateName));
            var ranked = filtered.Select(x => ResolvePathDecimal(x, path)).Where(v => v > 0).ToList();
            if (ranked.Count < 2) return null;
            return ranked.Count(v => v > target) + 1;
        }

        private static string FieldToLabourWorkerTitle(string field)
        {
            return NormalizeKey(field) switch
            {
                "totalmainworkers" => "Total Main Workers",
                "totalmarginalworkers" => "Total Marginal Workers",
                "agriculturallabourers" => "Agricultural Labourers",
                "householdindustries" => "Household Industries",
                "otherworkers" => "Other Workers",
                _ => field
            };
        }

        private static decimal ComputeWorkersPercent(JObject? row, string field)
        {
            var numerator = ParseDecimal(RowValue(row, field));
            var denominator = ParseDecimal(RowValue(row, "Persons"));
            if (denominator <= 0) return 0m;
            return Math.Round((numerator / denominator) * 100m, 2);
        }

        private string BuildGeneratedContentsHtml(List<ChapterPageRange> ranges, CreateFactBookDetails? detail, List<BookContentMatrix>? contentMatrix, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml("Contents", theme, pageNumberStart);
            var entries = ExtractContentsEntries(detail, contentMatrix);
            var pageMap = BuildContentsPageMap(ranges);

            if (entries.Count > 0)
            {
                AppendJsonContentsPages(sb, entries, pageMap, state, district);
                return EndHtml(sb);
            }

            sb.AppendLine("<section class='page contents-page contents-sample-page'>");
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='contents-title-band'>Contents</div>");
            sb.AppendLine("<table class='pdf-table contents-json-table'><thead><tr><th style='width:7%;'>No.</th><th>Particulars</th><th style='width:10%;'>Page No.</th></tr></thead><tbody>");
            var page = 1;
            for (var i = 0; i < ranges.Count; i++)
            {
                var start = page;
                var end = page + Math.Max(ranges[i].PageCount, 1) - 1;
                sb.AppendLine($"<tr><td class='contents-serial'>{i + 1}</td><td><strong>{Html(ranges[i].Title)}</strong></td><td class='contents-page-range'>{start} - {end}</td></tr>");
                page = end + 1;
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine("</section>");
            return EndHtml(sb);
        }

        private void AppendJsonContentsPages(StringBuilder sb, List<ContentsEntry> entries, Dictionary<string, string> pageMap, States? state, District? district)
        {
            const int maxContentUnitsPerPage = 86;
            var contentUnitsOnPage = 0;
            var serial = 1;
            var sections = entries
                .GroupBy(x => x.Section, StringComparer.OrdinalIgnoreCase)
                .Select(x => new ContentsSection(
                    x.Key,
                    x.Select(y => y.Heading)
                        .Where(y => !string.IsNullOrWhiteSpace(y))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList()))
                .Where(x => x.Headings.Count > 0)
                .ToList();

            void StartPage()
            {
                sb.AppendLine("<section class='page contents-page contents-sample-page'>");
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='contents-title-band'>Contents</div>");
                sb.AppendLine("<table class='pdf-table contents-json-table'><thead><tr><th style='width:7%;'>No.</th><th>Particulars</th><th style='width:10%;'>Page No.</th></tr></thead><tbody>");
                contentUnitsOnPage = 0;
            }

            void EndPage()
            {
                sb.AppendLine("</tbody></table>");
                sb.AppendLine("</main>");
                sb.AppendLine("</section>");
            }

            StartPage();
            foreach (var section in sections)
            {
                var headingsText = string.Join(" | ", section.Headings);
                var contentUnits = Math.Max(2, 1 + (int)Math.Ceiling((section.Section.Length + headingsText.Length) / 155d));
                if (contentUnitsOnPage > 0 && contentUnitsOnPage + contentUnits > maxContentUnitsPerPage)
                {
                    EndPage();
                    StartPage();
                }

                var pageRange = ResolveContentSectionPageRange(pageMap, section.Section);
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td class='contents-serial'>{serial}</td>");
                sb.AppendLine($"<td><strong>{Html(section.Section)}</strong><br/><span>{Html(headingsText)}</span></td>");
                sb.AppendLine($"<td class='contents-page-range'>{Html(pageRange)}</td>");
                sb.AppendLine("</tr>");

                serial++;
                contentUnitsOnPage += contentUnits;
            }

            EndPage();
        }

        private List<ContentsEntry> ExtractContentsEntries(CreateFactBookDetails? detail, List<BookContentMatrix>? contentMatrix)
        {
            var uploadedEntries = ExtractContentsJsonEntries(detail?.UploadExcelData);
            var fallbackEntries = ExtractContentsJsonEntries(ReadJsonDataFile("Contents.txt"));
            var entries = fallbackEntries.Count > uploadedEntries.Count
                ? fallbackEntries
                : uploadedEntries;

            if (entries.Count > 0)
                return entries;

            return ExtractContentMatrixEntries(contentMatrix);
        }

        private static List<ContentsEntry> ExtractContentsJsonEntries(string? rawJson)
        {
            var rows = ExtractWorksheets(rawJson)
                .SelectMany(x => x.Rows)
                .ToList();

            var entries = new List<ContentsEntry>();
            foreach (var row in rows)
            {
                var section = CleanContentsValue(RowValue(row, "Section"));
                var heading = CleanContentsValue(RowValue(row, "List of Data Table Heading", "Data Table Heading", "Heading", "Title"));
                if (string.IsNullOrWhiteSpace(section) || IsFrontMatterContentsRange(section))
                    continue;

                if (string.IsNullOrWhiteSpace(heading))
                    heading = section;

                entries.Add(new ContentsEntry(CanonicalChapterTitle(section), heading));
            }

            return entries;
        }

        private static List<ContentsEntry> ExtractContentMatrixEntries(List<BookContentMatrix>? contentMatrix)
        {
            if (contentMatrix == null || contentMatrix.Count == 0)
                return new List<ContentsEntry>();

            var entries = new List<ContentsEntry>();
            foreach (var row in contentMatrix.OrderBy(x => x.DisplayOrder).ThenBy(x => x.Id))
            {
                var section = CanonicalChapterTitle(row.Chapter);
                if (string.IsNullOrWhiteSpace(section) || IsFrontMatterContentsRange(section))
                    continue;

                var heading = CleanContentsValue(FirstNonEmpty(row.Details, row.Sub_Content, row.Table, row.Graph, row.Text, row.Content_Type));
                if (string.IsNullOrWhiteSpace(heading))
                    heading = section;

                entries.Add(new ContentsEntry(section, heading));
            }

            return entries;
        }

        private static string FirstNonEmpty(params string?[] values)
        {
            return values.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "";
        }

        private static Dictionary<string, string> BuildContentsPageMap(List<ChapterPageRange> ranges)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var page = 1;
            foreach (var range in ranges)
            {
                if (IsFrontMatterContentsRange(range.Title))
                    continue;

                var start = page;
                var end = page + Math.Max(range.PageCount, 1) - 1;
                var title = NormalizeContentsSection(range.Title);
                if (!result.ContainsKey(title))
                    result[title] = start == end
                        ? start.ToString(CultureInfo.InvariantCulture)
                        : $"{start} - {end}";

                page = end + 1;
            }

            return result;
        }

        private static bool IsFrontMatterContentsRange(string title)
        {
            return Matches(title, "Cover") ||
                   Matches(title, "B&W Cover Page") ||
                   Matches(title, "Contents");
        }

        private static string ResolveContentSectionPageRange(Dictionary<string, string> pageMap, string section)
        {
            var key = NormalizeContentsSection(section);
            if (pageMap.TryGetValue(key, out var pageRange))
                return pageRange;

            return "";
        }

        private static string NormalizeContentsSection(string? value)
        {
            var normalized = NormalizeKey(value ?? "");
            return normalized switch
            {
                "crimeandlaw" => "crimelaw",
                "crimelaw" => "crimelaw",
                "socialandwelfarescheme" => "socialwelfarescheme",
                "socialandwelfareschemes" => "socialwelfarescheme",
                "socialwelfareschemes" => "socialwelfarescheme",
                "annexureitov" => "annexurei",
                "annexurei" => "annexurei",
                _ => normalized
            };
        }

        private static string CleanContentsValue(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "";

            return value
                .Replace("Â", "")
                .Trim()
                .Trim('|')
                .Trim();
        }

        private void AppendIndustriesBroadActivitiesPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            var districtName = district?.Name;
            var stateName = state?.Name;
            var sections = new List<IndustryBroadActivitySection>();
            var seenCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in dataRows)
            {
                var activity = RowValue(row, "Activity", "Broad Activity");
                if (string.IsNullOrWhiteSpace(activity) || IsIndustryBroadActivityHeader(activity))
                    continue;

                var category = RowValue(row, "Category") ?? InferIndustryBroadActivityCategory(activity);
                var key = $"{category}||{activity}";
                if (!seenCategories.Add(key))
                    continue;

                sections.Add(new IndustryBroadActivitySection(
                    category!,
                    NormalizeIndustryActivityLabel(activity!),
                    FindRowByActivity(dataRows, stateName, districtName, activity!),
                    FindRowByActivity(dataRows, stateName, null, activity!),
                    FindRowByActivity(dataRows, "India", null, activity!)));
            }

            if (sections.Count == 0) return;

            const int maxSectionsPerPage = 4;
            IndustryBroadActivitySection? previous = null;
            foreach (var chunk in sections.Chunk(maxSectionsPerPage))
            {
                sb.AppendLine("<section class='page'>");
                sb.AppendLine(RenderHeader("Industries", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Industries</div>");
                sb.AppendLine("<h2>Estimated Number of Establishment and Person Employed by Broad Activities</h2>");
                sb.AppendLine("<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>In Nos. (2013)</div>");
                sb.AppendLine("<table class='pdf-table compact-table'><thead>");
                sb.AppendLine("<tr><th rowspan='2'>Broad Activities</th><th rowspan='2'>District</th><th colspan='3'>Establishment</th><th colspan='3'>Person Employed</th></tr>");
                sb.AppendLine("<tr><th>Rural</th><th>Urban</th><th>Total</th><th>Rural</th><th>Urban</th><th>Total</th></tr>");
                sb.AppendLine("</thead><tbody>");

                foreach (var section in chunk)
                {
                    var showCategory = previous == null || !Matches(previous.Category, section.Category);
                    if (showCategory)
                        sb.AppendLine($"<tr class='group-row'><td colspan='8'><strong>{Html(section.Category)}</strong></td></tr>");

                    AppendIndustryBroadActivitySection(sb, section, dataRows, districtName, stateName);
                    previous = section;
                }

                sb.AppendLine("</tbody></table>");
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }

            sb.AppendLine(BuildIndustriesBroadActivitiesChart(sections, state, district));
        }

        private void AppendIndustryBroadActivitySection(StringBuilder sb, IndustryBroadActivitySection section, List<JObject> rows, string? districtName, string? stateName)
        {
            AppendIndustryBroadActivityValueRow(sb, section.Activity, districtName ?? "District", section.DistrictRow, true);
            AppendIndustryBroadActivityValueRow(sb, null, stateName ?? "State", section.StateRow, false);
            AppendIndustryBroadActivityValueRow(sb, null, "India", section.IndiaRow, false);
            AppendIndustryBroadActivityRankRow(sb, null, "Rank of District in State", rows, districtName, stateName, section.Activity, true);
            AppendIndustryBroadActivityRankRow(sb, null, "Rank of District in India", rows, districtName, stateName, section.Activity, false);
        }

        private void AppendIndustryBroadActivityValueRow(StringBuilder sb, string? activityLabel, string label, JObject? row, bool firstRow)
        {
            sb.AppendLine("<tr>");
            if (firstRow)
                sb.AppendLine($"<td rowspan='5'><strong>{Html(activityLabel)}</strong></td>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "Establishment.Rural|Establishment - Rural"))}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "Establishment.Urban|Establishment - Urban"))}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "Establishment.Total|Establishment - Total"))}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "Employment.Rural|Person Employed - Rural"))}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "Employment.Urban|Person Employed - Urban"))}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "Employment.Total|Person Employed - Total"))}</td>");
            sb.AppendLine("</tr>");
        }

        private void AppendIndustryBroadActivityRankRow(StringBuilder sb, string? activityLabel, string label, List<JObject> rows, string? districtName, string? stateName, string activity, bool stateOnly)
        {
            var districtRows = rows
                .Where(x => Matches(RowValue(x, "Activity", "Broad Activity"), activity) && !string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")))
                .Where(x => !stateOnly || Matches(RowValue(x, "State", "States"), stateName))
                .ToList();

            sb.AppendLine("<tr>");
            sb.AppendLine($"<td><strong>{Html(label)}</strong></td>");
            foreach (var metricPath in new[]
            {
                "Establishment.Rural|Establishment - Rural",
                "Establishment.Urban|Establishment - Urban",
                "Establishment.Total|Establishment - Total",
                "Employment.Rural|Person Employed - Rural",
                "Employment.Urban|Person Employed - Urban",
                "Employment.Total|Person Employed - Total"
            })
            {
                var rank = GetIndustryActivityRank(districtRows, districtName, metricPath);
                sb.AppendLine($"<td>{RankText(rank)}</td>");
            }
            sb.AppendLine("</tr>");
        }

        private static int? GetIndustryActivityRank(List<JObject> rows, string? districtName, string path)
        {
            if (string.IsNullOrWhiteSpace(districtName) || rows.Count == 0)
                return null;

            var ranked = rows
                .Select(x => new
                {
                    District = RowValue(x, "District", "Districts"),
                    Value = ResolvePathDecimal(x, path)
                })
                .Where(x => !string.IsNullOrWhiteSpace(x.District))
                .OrderByDescending(x => x.Value)
                .ToList();

            var index = ranked.FindIndex(x => Matches(x.District, districtName));
            return index >= 0 ? index + 1 : null;
        }

        private void AppendIndustriesManufacturingAndScbPage(StringBuilder sb, States? state, District? district, List<JObject> mfgRows, List<JObject> scbRows)
        {
            var mfgData = FilterDataRows(mfgRows);
            var scbData = FilterDataRows(scbRows);
            if (mfgData.Count == 0 && scbData.Count == 0) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Industries", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Industries</div>");
            sb.AppendLine("<h2>Manufacturing Industries Share in GDP</h2>");
            sb.AppendLine("<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>Rs. in Lakh (2021-2022)</div>");

            var mfgDistrict = FindGeoRow(mfgData, state?.Name, district?.Name, null);
            var mfgState = FindGeoRow(mfgData, state?.Name, null, null);
            var mfgIndia = FindGeoRow(mfgData, "India", null, null);
            sb.AppendLine("<table class='pdf-table compact-table'><thead>");
            sb.AppendLine("<tr><th rowspan='2'>District</th><th colspan='3'>At Current Prices</th><th colspan='3'>At Constant Prices (2011-2012)</th></tr>");
            sb.AppendLine("<tr><th>Manufacturing</th><th>Registered</th><th>Un-registered</th><th>Manufacturing</th><th>Registered</th><th>Un-registered</th></tr>");
            sb.AppendLine("</thead><tbody>");
            AppendManufacturingGdpRow(sb, district?.Name ?? "District", mfgDistrict);
            AppendManufacturingGdpRow(sb, state?.Name ?? "State", mfgState);
            AppendManufacturingGdpRow(sb, "India", mfgIndia);
            sb.AppendLine($"<tr><td>Rank of District in State</td><td>{RankText(GetGeoMetricRank(mfgData, district?.Name, state?.Name, "At_Current_Prices.Manufacturing|At Current Prices - Manufacturing", true))}</td><td>{RankText(GetGeoMetricRank(mfgData, district?.Name, state?.Name, "At_Current_Prices.Registered|At Current Prices - Registered", true))}</td><td>{RankText(GetGeoMetricRank(mfgData, district?.Name, state?.Name, "At_Current_Prices.Unregistered|At Current Prices - Un-registered", true))}</td><td>{RankText(GetGeoMetricRank(mfgData, district?.Name, state?.Name, "At_Constant_Prices_2011_2012.Manufacturing|At Constant Prices (2011-2012) - Manufacturing", true))}</td><td>{RankText(GetGeoMetricRank(mfgData, district?.Name, state?.Name, "At_Constant_Prices_2011_2012.Registered|At Constant Prices (2011-2012) - Registered", true))}</td><td>{RankText(GetGeoMetricRank(mfgData, district?.Name, state?.Name, "At_Constant_Prices_2011_2012.Unregistered|At Constant Prices (2011-2012) - Un-registered", true))}</td></tr>");
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("<div class='compact-note'>Note : Figures are Provisional.</div>");

            if (scbData.Count > 0)
            {
                AppendIndustriesScbContent(sb, state, district, scbData);
            }

            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendIndustriesScbContent(StringBuilder sb, States? state, District? district, List<JObject> dataRows)
        {
            var districtRows = dataRows.Where(x => Matches(RowValue(x, "District", "Districts"), district?.Name)).ToList();
            var stateRows = dataRows.Where(x => Matches(RowValue(x, "State", "States"), state?.Name) && string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts"))).ToList();
            var indiaRows = dataRows.Where(x => Matches(RowValue(x, "State", "States"), "India") && string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts"))).ToList();
            var occupations = dataRows.Select(GetIndustryOccupationName).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (occupations.Count == 0) return;

            sb.AppendLine("<h2 class='subsection-title'>Outstanding Credit of Scheduled Commercial Banks (SCBs) according to Industrial Occupation</h2>");
            sb.AppendLine("<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>Rs. in Thousand (As on March, 2024)</div>");

            sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>Particulars</th><th>Classification of Occupation</th><th>District</th><th>State</th><th>India</th><th>Rank of District in State</th><th>Rank of District in India</th></tr></thead><tbody>");
            foreach (var occupation in occupations)
            {
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{(occupation == occupations.First() ? "Number of Accounts" : "")}</td>");
                sb.AppendLine($"<td>{Html(occupation)}</td>");
                sb.AppendLine($"<td>{Html(GetOccupationMetric(districtRows, occupation!, "Number_of_Accounts|Number of Accounts"))}</td>");
                sb.AppendLine($"<td>{Html(GetOccupationMetric(stateRows, occupation!, "Number_of_Accounts|Number of Accounts"))}</td>");
                sb.AppendLine($"<td>{Html(GetOccupationMetric(indiaRows, occupation!, "Number_of_Accounts|Number of Accounts"))}</td>");
                sb.AppendLine($"<td>{RankText(GetIndustryOccupationRank(dataRows, district?.Name, state?.Name, occupation!, "Number_of_Accounts|Number of Accounts", true))}</td>");
                sb.AppendLine($"<td>{RankText(GetIndustryOccupationRank(dataRows, district?.Name, state?.Name, occupation!, "Number_of_Accounts|Number of Accounts", false))}</td>");
                sb.AppendLine("</tr>");
            }
            foreach (var occupation in occupations)
            {
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{(occupation == occupations.First() ? "Amount Outstanding" : "")}</td>");
                sb.AppendLine($"<td>{Html(occupation)}</td>");
                sb.AppendLine($"<td>{Html(GetOccupationMetric(districtRows, occupation!, "Amount_Outstanding|Amount Outstanding"))}</td>");
                sb.AppendLine($"<td>{Html(GetOccupationMetric(stateRows, occupation!, "Amount_Outstanding|Amount Outstanding"))}</td>");
                sb.AppendLine($"<td>{Html(GetOccupationMetric(indiaRows, occupation!, "Amount_Outstanding|Amount Outstanding"))}</td>");
                sb.AppendLine($"<td>{RankText(GetIndustryOccupationRank(dataRows, district?.Name, state?.Name, occupation!, "Amount_Outstanding|Amount Outstanding", true))}</td>");
                sb.AppendLine($"<td>{RankText(GetIndustryOccupationRank(dataRows, district?.Name, state?.Name, occupation!, "Amount_Outstanding|Amount Outstanding", false))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");

            var chartOccupations = occupations.Where(x => !Matches(x, "Total")).Take(4).ToArray();
            var chartData = new List<ChartData>
            {
                new("", "#c7bc8a", chartOccupations.Select(x => ParseDecimal(GetOccupationMetric(districtRows, x!, "Amount_Outstanding|Amount Outstanding"))).ToArray())
            };
            sb.AppendLine(RenderSvgGroupedBarChart("Amount Outstanding Credit by Industry Occupation", chartOccupations!, chartData, 190));
        }

        private void AppendIndustriesMainWorkersAndMsmePage(StringBuilder sb, States? state, District? district, List<JObject> mainWorkerRows, List<JObject> udyamRows, List<JObject> udyogRows)
        {
            var rows = FilterDataRows(mainWorkerRows);
            var districtRow = FindGeoRow(rows, state?.Name, district?.Name, null)
                ?? rows.FirstOrDefault(x => Matches(RowValue(x, "District", "Districts"), district?.Name));
            var stateRow = FindGeoRow(rows, state?.Name, null, null)
                ?? rows.FirstOrDefault(x => Matches(RowValue(x, "District", "Districts"), state?.Name))
                ?? rows.FirstOrDefault(x => Matches(RowValue(x, "State", "States"), state?.Name) && Matches(RowValue(x, "Name", "Label"), state?.Name));
            var indiaRow = FindGeoRow(rows, "India", null, null)
                ?? rows.FirstOrDefault(x => Matches(RowValue(x, "District", "Districts"), "India"))
                ?? rows.FirstOrDefault(x => Matches(RowValue(x, "State", "States"), "India"));

            var udyamData = FilterDataRows(udyamRows);
            var udyamDistrict = FindGeoRow(udyamData, state?.Name, district?.Name, null);
            var udyamState = FindGeoRow(udyamData, state?.Name, null, null);
            var udyamIndia = FindGeoRow(udyamData, "India", null, null);

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Industries", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Industries</div>");
            sb.AppendLine("<h2>Main Workers</h2>");
            sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>{Html(GetFirstNonEmpty(rows, "Year") is string yearValue && !string.IsNullOrWhiteSpace(yearValue) ? $"({yearValue})" : "(2011)")}</div>");
            sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>Gender</th><th>District</th><th>Total</th><th>Rural</th><th>Urban</th></tr></thead><tbody>");
            AppendMainWorkersGroup(sb, "Persons", district?.Name ?? "District", state?.Name ?? "State", rows, districtRow, stateRow, indiaRow);
            AppendMainWorkersGroup(sb, "Male", district?.Name ?? "District", state?.Name ?? "State", rows, districtRow, stateRow, indiaRow);
            sb.AppendLine("</tbody></table>");
            sb.AppendLine(BuildMainWorkersChart(rows, state, district));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Industries", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Industries</div>");
            sb.AppendLine("<h2>Main Workers</h2>");
            sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>{Html(GetFirstNonEmpty(rows, "Year") is string y && !string.IsNullOrWhiteSpace(y) ? $"({y})" : "(2011)")}</div>");
            sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>Gender</th><th>District</th><th>Total</th><th>Rural</th><th>Urban</th></tr></thead><tbody>");
            AppendMainWorkersGroup(sb, "Female", district?.Name ?? "District", state?.Name ?? "State", rows, districtRow, stateRow, indiaRow);
            sb.AppendLine("</tbody></table>");

            sb.AppendLine("<h2 class='subsection-title'>Number of Registered Udyam under Micro, Small and Medium Enterprises</h2>");
            sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>{Html(FormatAsOnDate(GetFirstNonEmpty(udyamData, "Date"), "(As on 31.10.2024)"))}</div>");
            sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>District</th><th>Micro</th><th>Small</th><th>Medium</th><th>Total Udyam</th></tr></thead><tbody>");
            AppendMsmeSimpleRow(sb, district?.Name ?? "District", udyamDistrict);
            AppendMsmeSimpleRow(sb, state?.Name ?? "State", udyamState);
            AppendMsmeSimpleRow(sb, "India", udyamIndia);
            AppendMsmeRankRow(sb, "Rank of District in State", udyamData, district?.Name, state?.Name);
            AppendMsmeRankRow(sb, "Rank of District in India", udyamData, district?.Name, state?.Name, false);
            sb.AppendLine("</tbody></table>");
            sb.AppendLine(BuildMsmeChart("Registered Udyam Enterprises", udyamDistrict, district));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");

            var udyogData = FilterDataRows(udyogRows);
            var udyogDistrict = FindGeoRow(udyogData, state?.Name, district?.Name, null);
            var udyogState = FindGeoRow(udyogData, state?.Name, null, null);
            var udyogIndia = FindGeoRow(udyogData, "India", null, null);

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Industries", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Industries</div>");
            sb.AppendLine("<h2>Number of Registered Udyog Aadhaar under Micro, Small and Medium Enterprises</h2>");
            sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>{Html(FormatAsOnDate(GetFirstNonEmpty(udyogData, "Date"), "(As on 31.12.2025)"))}</div>");
            sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>District</th><th>Micro</th><th>Small</th><th>Medium</th><th>Total Udyog Aadhaar</th></tr></thead><tbody>");
            AppendMsmeSimpleRow(sb, district?.Name ?? "District", udyogDistrict);
            AppendMsmeSimpleRow(sb, state?.Name ?? "State", udyogState);
            AppendMsmeSimpleRow(sb, "India", udyogIndia);
            AppendMsmeRankRow(sb, "Rank of District in State", udyogData, district?.Name, state?.Name);
            AppendMsmeRankRow(sb, "Rank of District in India", udyogData, district?.Name, state?.Name, false);
            sb.AppendLine("</tbody></table>");
            sb.AppendLine(BuildMsmeChart("Registered Udyog Aadhaar Enterprises", udyogDistrict, district));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static string BuildIndustriesBroadActivitiesChart(List<IndustryBroadActivitySection> sections, States? state, District? district)
        {
            var items = sections
                .Select(x => new
                {
                    Label = x.Activity,
                    Value = ResolvePathDecimal(x.DistrictRow ?? new JObject(), "Employment.Total|Person Employed - Total")
                })
                .Where(x => x.Value > 0)
                .Take(6)
                .ToList();
            if (items.Count < 2) return "";

            var sb = new StringBuilder();
            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Industries", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Industries</div>");
            sb.AppendLine(RenderSvgGroupedBarChart(
                "Person Employed by Broad Activities",
                items.Select(x => ShortIndustryChartLabel(x.Label)).ToArray(),
                new List<ChartData> { new(district?.Name ?? "District", "#5b9bd5", items.Select(x => x.Value).ToArray()) },
                420));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
            return sb.ToString();
        }

        private static string BuildMainWorkersChart(List<JObject> rows, States? state, District? district)
        {
            var row = FindGeoRow(rows, state?.Name, district?.Name, null)
                ?? rows.FirstOrDefault(x => Matches(RowValue(x, "District", "Districts"), district?.Name));
            if (row == null) return "";
            var labels = new[] { "Total", "Rural", "Urban" };
            var values = labels.Select(x =>
            {
                var nested = ResolvePathDecimal(row, $"Persons.{x}");
                return nested > 0 ? nested : MetricValue.Parse(RowValue(row, $"Persons_{x}", $"Persons - {x}", x)).Best ?? 0m;
            }).ToArray();
            if (values.All(x => x <= 0)) return "";

            return RenderSvgGroupedBarChart(
                "Main Workers by Residence",
                labels,
                new List<ChartData> { new(district?.Name ?? "District", "#70ad47", values) },
                185);
        }

        private static string BuildMsmeChart(string title, JObject? districtRow, District? district)
        {
            if (districtRow == null) return "";
            var labels = new[] { "Micro", "Small", "Medium" };
            var values = labels.Select(x => MetricValue.Parse(RowValue(districtRow, x)).Best ?? 0m).ToArray();
            if (values.All(x => x <= 0)) return "";

            return RenderSvgGroupedBarChart(
                title,
                labels,
                new List<ChartData> { new("", "#ed7d31", values) },
                420);
        }

        private static string ShortIndustryChartLabel(string value)
        {
            return value
                .Replace("Manufacturing", "Mfg.", StringComparison.OrdinalIgnoreCase)
                .Replace("Wholesale and Retail Trade", "Trade", StringComparison.OrdinalIgnoreCase)
                .Replace("Repair of Motor Vehicles and Motorcycles", "Vehicle Repair", StringComparison.OrdinalIgnoreCase)
                .Replace("Accommodation and Food Service Activities", "Food Service", StringComparison.OrdinalIgnoreCase);
        }

        private static void AppendManufacturingGdpRow(StringBuilder sb, string label, JObject? row)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "At_Current_Prices.Manufacturing|At Current Prices - Manufacturing"))}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "At_Current_Prices.Registered|At Current Prices - Registered"))}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "At_Current_Prices.Unregistered|At Current Prices - Un-registered"))}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "At_Constant_Prices_2011_2012.Manufacturing|At Constant Prices (2011-2012) - Manufacturing"))}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "At_Constant_Prices_2011_2012.Registered|At Constant Prices (2011-2012) - Registered"))}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "At_Constant_Prices_2011_2012.Unregistered|At Constant Prices (2011-2012) - Un-registered"))}</td>");
            sb.AppendLine("</tr>");
        }

        private static int? GetGeoMetricRank(List<JObject> rows, string? districtName, string? stateName, string path, bool stateOnly)
        {
            var filtered = rows
                .Where(x => !string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")))
                .Where(x => !stateOnly || Matches(RowValue(x, "State", "States"), stateName))
                .ToList();
            if (filtered.Count == 0 || string.IsNullOrWhiteSpace(districtName))
                return null;
            var ranked = filtered.Select(x => new { District = RowValue(x, "District", "Districts"), Value = ResolvePathDecimal(x, path) })
                .OrderByDescending(x => x.Value).ToList();
            var index = ranked.FindIndex(x => Matches(x.District, districtName));
            return index >= 0 ? index + 1 : null;
        }

        private static int? GetIndustryOccupationRank(List<JObject> rows, string? districtName, string? stateName, string occupation, string field, bool stateOnly)
        {
            var filtered = rows
                .Where(x => Matches(GetIndustryOccupationName(x), occupation))
                .Where(x => !string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")))
                .Where(x => !stateOnly || Matches(RowValue(x, "State", "States"), stateName))
                .ToList();
            if (filtered.Count == 0 || string.IsNullOrWhiteSpace(districtName))
                return null;
            var ranked = filtered.Select(x => new { District = RowValue(x, "District", "Districts"), Value = ParseDecimal(GetPathScalarText(x, field)) })
                .OrderByDescending(x => x.Value).ToList();
            var index = ranked.FindIndex(x => Matches(x.District, districtName));
            return index >= 0 ? index + 1 : null;
        }

        private void AppendMainWorkersGroup(StringBuilder sb, string gender, string districtLabel, string stateLabel, List<JObject> sourceRows, JObject? districtRow, JObject? stateRow, JObject? indiaRow)
        {
            AppendMainWorkersValueRow(sb, gender, districtLabel, districtRow, true);
            AppendMainWorkersValueRow(sb, gender, stateLabel, stateRow, false);
            AppendMainWorkersValueRow(sb, gender, "India", indiaRow, false);
            AppendMainWorkersRankRow(sb, "Rank of District in State", sourceRows, districtLabel, stateLabel, gender, true);
            AppendMainWorkersRankRow(sb, "Rank of District in India", sourceRows, districtLabel, stateLabel, gender, false);
        }

        private void AppendMainWorkersValueRow(StringBuilder sb, string? gender, string label, JObject? row, bool firstRow)
        {
            sb.AppendLine("<tr>");
            if (firstRow)
                sb.AppendLine($"<td rowspan='5'><strong>{Html(gender)}</strong></td>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, $"{gender ?? string.Empty}.Total|{gender} - Total").Trim())}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, $"{gender ?? string.Empty}.Rural|{gender} - Rural").Trim())}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, $"{gender ?? string.Empty}.Urban|{gender} - Urban").Trim())}</td>");
            sb.AppendLine("</tr>");
        }

        private void AppendMainWorkersRankRow(StringBuilder sb, string label, List<JObject> sourceRows, string districtLabel, string stateLabel, string gender, bool stateOnly)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td><strong>{Html(label)}</strong></td>");
            foreach (var metricPath in new[] { $"{gender}.Total|{gender} - Total", $"{gender}.Rural|{gender} - Rural", $"{gender}.Urban|{gender} - Urban" })
            {
                sb.AppendLine($"<td>{RankText(GetGeoMetricRank(sourceRows, districtLabel, stateLabel, metricPath, stateOnly))}</td>");
            }
            sb.AppendLine("</tr>");
        }

        private void AppendMsmeSimpleRow(StringBuilder sb, string label, JObject? row)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "MSME.Micro|Micro"))}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "MSME.Small|Small"))}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "MSME.Medium|Medium"))}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "MSME.Total|Total Udyam|Total Udyog Aadhaar|Total"))}</td>");
            sb.AppendLine("</tr>");
        }

        private void AppendMsmeRankRow(StringBuilder sb, string label, List<JObject> sourceRows, string? districtName, string? stateName, bool stateOnly = true)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td><strong>{Html(label)}</strong></td>");
            foreach (var metricPath in new[] { "MSME.Micro|Micro", "MSME.Small|Small", "MSME.Medium|Medium", "MSME.Total|Total Udyam|Total Udyog Aadhaar|Total" })
            {
                sb.AppendLine($"<td>{RankText(GetGeoMetricRank(sourceRows, districtName, stateName, metricPath, stateOnly))}</td>");
            }
            sb.AppendLine("</tr>");
        }

        private void AppendIndustriesProjectsPages(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows)
                .Where(x => Matches(RowValue(x, "district", "District"), district?.Name))
                .ToList();
            if (dataRows.Count == 0) return;

            foreach (var chunk in dataRows.Chunk(18))
            {
                sb.AppendLine("<section class='page'>");
                sb.AppendLine(RenderHeader("Industries", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Industries</div>");
                sb.AppendLine("<h2>List of Ongoing Projects</h2>");
                sb.AppendLine("<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>Rs. in Crore (As on 31st March, 2024)</div>");
                sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>Company Name</th><th>Project Name</th><th>Cost</th><th>Industry</th><th>Implementation Stage</th></tr></thead><tbody>");
                foreach (var row in chunk)
                {
                    sb.AppendLine("<tr>");
                    sb.AppendLine($"<td>{Html(RowValue(row, "company_name", "Company_Name"))}</td>");
                    sb.AppendLine($"<td>{Html(RowValue(row, "project_name", "Project_Name"))}</td>");
                    sb.AppendLine($"<td>{Html(GetPathScalarText(row, "cost"))}</td>");
                    sb.AppendLine($"<td>{Html(RowValue(row, "industry", "Industry"))}</td>");
                    sb.AppendLine($"<td>{Html(RowValue(row, "implementation_stage", "Implementation_Stage"))}</td>");
                    sb.AppendLine("</tr>");
                }
                sb.AppendLine("</tbody></table>");
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private void AppendIndustriesFdiPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, null);
            var stateRow = FindGeoRow(dataRows, state?.Name, null, null);
            var indiaRow = FindGeoRow(dataRows, "India", null, null);
            if (districtRow == null && stateRow == null && indiaRow == null) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Industries", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Industries</div>");
            sb.AppendLine("<h2>FDI Equity Inflows</h2>");
            sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>{Html(GetFirstNonEmpty(dataRows, "Year") ?? "2023-2024")}</div>");
            sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>District</th><th>Rs. in Crore</th><th>USD Million</th><th>%age with Inflow</th><th>Rank of District in State</th><th>Rank of District in India</th></tr></thead><tbody>");
            AppendIndustriesFdiRow(sb, district?.Name ?? "District", districtRow);
            AppendIndustriesFdiRow(sb, state?.Name ?? "State", stateRow);
            AppendIndustriesFdiRow(sb, "India", indiaRow);
            sb.AppendLine($"<tr><td>Rank of District in State</td><td>{RankText(GetGeoMetricRank(dataRows, district?.Name, state?.Name, "FDI_Equity_Inflows.Rs_Crore|Amount of FDI Equity Inflow - (Rs. in Crore)", true))}</td><td>{RankText(GetGeoMetricRank(dataRows, district?.Name, state?.Name, "FDI_Equity_Inflows.USD_Million|Amount of FDI Equity Inflow - (In USD Million)", true))}</td><td>{RankText(GetGeoMetricRank(dataRows, district?.Name, state?.Name, "FDI_Equity_Inflows.Percent_With_Inflow|%age with Inflow", true))}</td><td>-</td><td>-</td></tr>");
            sb.AppendLine($"<tr><td>Rank of District in India</td><td>{RankText(GetGeoMetricRank(dataRows, district?.Name, state?.Name, "FDI_Equity_Inflows.Rs_Crore|Amount of FDI Equity Inflow - (Rs. in Crore)", false))}</td><td>{RankText(GetGeoMetricRank(dataRows, district?.Name, state?.Name, "FDI_Equity_Inflows.USD_Million|Amount of FDI Equity Inflow - (In USD Million)", false))}</td><td>{RankText(GetGeoMetricRank(dataRows, district?.Name, state?.Name, "FDI_Equity_Inflows.Percent_With_Inflow|%age with Inflow", false))}</td><td>-</td><td>-</td></tr>");
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static void AppendIndustriesFdiRow(StringBuilder sb, string label, JObject? row)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "FDI_Equity_Inflows.Rs_Crore|Amount of FDI Equity Inflow - (Rs. in Crore)"))}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "FDI_Equity_Inflows.USD_Million|Amount of FDI Equity Inflow - (In USD Million)"))}</td>");
            sb.AppendLine($"<td>{Html(GetPathScalarText(row, "FDI_Equity_Inflows.Percent_With_Inflow|%age with Inflow"))}</td>");
            sb.AppendLine("<td>-</td><td>-</td>");
            sb.AppendLine("</tr>");
        }

        private void AppendIndustriesStateDistrictMetricPage(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, (string Label, string Path)[] metrics, bool includeIndia)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, null);
            var stateRow = FindGeoRow(dataRows, state?.Name, null, null);
            var indiaRow = includeIndia ? FindGeoRow(dataRows, "India", null, null) : null;
            if (districtRow == null && stateRow == null && indiaRow == null) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Industries", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Industries</div>");
            sb.AppendLine($"<h2>{Html(title)}</h2>");
            sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>{Html(GetFirstNonEmpty(dataRows, "Year") ?? "")}</div>");
            sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>District</th>");
            foreach (var metric in metrics)
                sb.AppendLine($"<th>{Html(metric.Label)}</th>");
            sb.AppendLine("<th>Rank of District in State</th></tr></thead><tbody>");
            AppendIndustriesStateDistrictMetricRow(sb, district?.Name ?? "District", districtRow, metrics);
            AppendIndustriesStateDistrictMetricRow(sb, state?.Name ?? "State", stateRow, metrics);
            if (includeIndia)
                AppendIndustriesStateDistrictMetricRow(sb, "India", indiaRow, metrics);
            sb.AppendLine("<tr><td>Rank of District in State</td>");
            foreach (var metric in metrics)
                sb.AppendLine($"<td>{RankText(GetGeoMetricRank(dataRows, district?.Name, state?.Name, metric.Path, true))}</td>");
            sb.AppendLine("<td>-</td></tr>");
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static void AppendIndustriesStateDistrictMetricRow(StringBuilder sb, string label, JObject? row, (string Label, string Path)[] metrics)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            foreach (var metric in metrics)
                sb.AppendLine($"<td>{Html(GetPathScalarText(row, metric.Path))}</td>");
            sb.AppendLine("<td>-</td>");
            sb.AppendLine("</tr>");
        }

        private static string NormalizeIndustryActivityLabel(string activity)
        {
            if (Matches(activity, "Total_A") || Matches(activity, "Total_B"))
                return "Total";
            return activity;
        }

        private static bool IsIndustryBroadActivityHeader(string activity)
        {
            return Matches(activity, "A. Agriculture Activities") ||
                   Matches(activity, "B. Non-Agriculture Activities");
        }

        private static string InferIndustryBroadActivityCategory(string activity)
        {
            if (Matches(activity, "Activities Relating to Agriculture other than Crop Production and Plantation") ||
                Matches(activity, "Livestock") ||
                Matches(activity, "Forestry and Logging") ||
                Matches(activity, "Fishing and Aqua Culture") ||
                Matches(activity, "Total_A"))
                return "A. Agriculture Activities";

            if (Matches(activity, "Grand Total (A+B)"))
                return "Grand Total";

            return "B. Non-Agriculture Activities";
        }

        private static string? GetFirstNonEmpty(List<JObject> rows, params string[] keys)
        {
            foreach (var row in rows)
            {
                foreach (var key in keys)
                {
                    var value = RowValue(row, key);
                    if (!string.IsNullOrWhiteSpace(value))
                        return value;
                }
            }
            return null;
        }

        private static string FormatAsOnDate(string? rawDate, string fallback)
        {
            if (string.IsNullOrWhiteSpace(rawDate))
                return fallback;
            return $"({rawDate})";
        }

        private static JObject? FindRowByActivity(List<JObject> rows, string? stateName, string? districtName, string activity)
        {
            return rows.FirstOrDefault(x =>
                Matches(RowValue(x, "Activity", "Broad Activity"), activity) &&
                Matches(RowValue(x, "State", "States"), stateName) &&
                Matches(RowValue(x, "District", "Districts"), districtName));
        }

        private void AppendChapterMetricComparisonPage(
            StringBuilder sb,
            string chapterTitle,
            States? state,
            District? district,
            string pageTitle,
            List<JObject> rows,
            MetricSpec[] metrics)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, null);
            var stateRow = FindGeoRow(dataRows, state?.Name, null, null);
            var indiaRow = FindGeoRow(dataRows, "India", null, null);

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader(chapterTitle, state, district));
            sb.AppendLine("<main>");
            sb.AppendLine($"<div class='section-label'>{Html(chapterTitle)}</div>");
            sb.AppendLine($"<h2>{Html(pageTitle)}</h2>");
            sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>Particulars</th><th>District</th><th>State</th><th>India</th></tr></thead><tbody>");
            foreach (var metric in metrics)
            {
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{metric.Title}</td>");
                sb.AppendLine($"<td>{Html(metric.Render(districtRow))}</td>");
                sb.AppendLine($"<td>{Html(metric.Render(stateRow))}</td>");
                sb.AppendLine($"<td>{Html(metric.Render(indiaRow))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendChapterGeoPathPage(
            StringBuilder sb,
            string chapterTitle,
            States? state,
            District? district,
            string pageTitle,
            List<JObject> rows,
            (string Label, string Path)[] metrics,
            bool includeIndia)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            var districtRow = FindGeoRow(dataRows, state?.Name, district?.Name, null);
            var stateRow = FindGeoRow(dataRows, state?.Name, null, null);
            var indiaRow = includeIndia ? FindGeoRow(dataRows, "India", null, null) : null;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader(chapterTitle, state, district));
            sb.AppendLine("<main>");
            sb.AppendLine($"<div class='section-label'>{Html(chapterTitle)}</div>");
            sb.AppendLine($"<h2>{Html(pageTitle)}</h2>");
            sb.AppendLine("<table class='pdf-table compact-table'><thead><tr><th>Particulars</th><th>District</th><th>State</th>");
            if (includeIndia)
                sb.AppendLine("<th>India</th>");
            sb.AppendLine("</tr></thead><tbody>");
            foreach (var metric in metrics)
            {
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{Html(metric.Label)}</td>");
                sb.AppendLine($"<td>{Html(GetPathScalarText(districtRow, metric.Path))}</td>");
                sb.AppendLine($"<td>{Html(GetPathScalarText(stateRow, metric.Path))}</td>");
                if (includeIndia)
                    sb.AppendLine($"<td>{Html(GetPathScalarText(indiaRow, metric.Path))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static string GetOccupationMetric(List<JObject> rows, string occupation, string field)
        {
            var row = rows.FirstOrDefault(x => Matches(GetIndustryOccupationName(x), occupation));
            return GetPathScalarText(row, field);
        }

        private static string? GetIndustryOccupationName(JObject row)
        {
            return RowValue(row, "Occupation", "Classification of Occupation");
        }

        private static decimal ParseDecimal(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return 0m;

            var metric = MetricValue.Parse(value);
            if (metric.Best.HasValue)
                return metric.Best.Value;

            return decimal.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : 0m;
        }

        private static JObject? ExtractSingleRow(List<JObject> rows)
        {
            return FilterDataRows(rows).FirstOrDefault() ?? rows.FirstOrDefault();
        }

        private static List<JObject> GetRows(Dictionary<string, List<JObject>> byName, params string[] names)
        {
            foreach (var name in names)
            {
                if (byName.TryGetValue(name, out var rows) && rows.Count > 0)
                    return rows;
            }
            return new List<JObject>();
        }

    }
}
