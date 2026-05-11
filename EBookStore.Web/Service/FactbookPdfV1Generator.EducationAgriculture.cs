using System.Text;
using EBookStore.Web.Models;
using Newtonsoft.Json.Linq;

namespace EBookStore.Web.Service
{
    public partial class FactbookPdfV1Generator
    {
        private string BuildAgricultureHtml(CreateFactBookDetails? detail, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml("Agriculture", theme, pageNumberStart);
            var sheets = NormalizeAgricultureSheets(ExtractWorksheets(detail?.UploadExcelData));
            if (detail == null || sheets.Count == 0)
            {
                sb.AppendLine(RenderErrorPage("Agriculture", "No uploaded JSON data was found for Agriculture.", state, district));
                return EndHtml(sb);
            }

            foreach (var sheet in sheets.Where(IsAgricultureRenderableSheet))
                AppendAgricultureSheetPages(sb, state, district, sheet);

            return EndHtml(sb);
        }

        private string BuildEducationHtml(CreateFactBookDetails? detail, States? state, District? district, PdfThemeConfig theme, int pageNumberStart)
        {
            var sb = BeginHtml("Education", theme, pageNumberStart);
            var sheets = NormalizeEducationSheets(ExtractWorksheets(detail?.UploadExcelData));
            if (detail == null || sheets.Count == 0)
            {
                sb.AppendLine(RenderErrorPage("Education", "No uploaded JSON data was found for Education.", state, district));
                return EndHtml(sb);
            }

            if (!HasEducationValueColumns(sheets))
            {
                sb.AppendLine(RenderEducationDataIssuePage(state, district));
                return EndHtml(sb);
            }

            var byName = sheets.ToDictionary(x => x.Name, x => x.Rows, StringComparer.OrdinalIgnoreCase);
            AppendEducationSamplePageOne(sb, state, district, byName);
            AppendEducationSampleEstimatedLiteracyPage(sb, state, district, byName);
            AppendEducationSamplePageTwo(sb, state, district, byName);
            AppendEducationSampleGraduatePage(sb, state, district, byName);
            AppendEducationSamplePageThree(sb, state, district, byName);
            AppendEducationSampleSchoolsPage(sb, state, district, byName);
            AppendEducationSampleEnrolmentStagesPage(sb, state, district, byName);
            AppendEducationSamplePageFour(sb, state, district, byName);
            AppendEducationSampleDropOutPage(sb, state, district, byName);
            AppendEducationSamplePageFive(sb, state, district, byName);
            AppendEducationSamplePageSix(sb, state, district, byName);
            AppendEducationSampleMotherTongueChartPage(sb, state, district, byName);

            return EndHtml(sb);
        }

        private static List<WorkbookSheetData> NormalizeEducationSheets(List<WorkbookSheetData> sheets)
        {
            if (sheets.Count != 1 || !Matches(sheets[0].Name, "Data"))
                return sheets
                    .Where(x => x.Rows.Count > 0)
                    .Select(x =>
                    {
                        var displayName = GetEducationDisplayName(x.Name);
                        return new WorkbookSheetData(displayName, NormalizeEducationRows(displayName, x.Rows));
                    })
                    .Where(x => x.Rows.Count > 0)
                    .ToList();

            var grouped = new List<WorkbookSheetData>();
            var currentName = "";
            var currentRows = new List<JObject>();

            foreach (var row in sheets[0].Rows)
            {
                var rowGroupName = GetEducationFlatRowGroupName(row);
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
                grouped.Add(new WorkbookSheetData(string.IsNullOrWhiteSpace(currentName) ? "Education" : currentName, currentRows));

            return grouped
                .Where(x => x.Rows.Count > 0)
                .Select(x =>
                {
                    var displayName = GetEducationDisplayName(x.Name);
                    return new WorkbookSheetData(displayName, NormalizeEducationRows(displayName, x.Rows));
                })
                .Where(x => x.Rows.Count > 0)
                .ToList();
        }

        private static string GetEducationDisplayName(string sheetName)
        {
            if (Matches(sheetName, "Literacy_Rate")) return "Literacy Rate";
            if (Matches(sheetName, "Literacy_Rate_2022")) return "Estimated Literacy Rate";
            if (Matches(sheetName, "Population_Educational_Level")) return "Population by Educational Level";
            if (Matches(sheetName, "PEGAbove")) return "Population by Educational Level (Graduate and Above)";
            if (Matches(sheetName, "CHUSchoolCollege")) return "Census Houses Used as School/College etc.";
            if (Matches(sheetName, "Number_Schools_Stages")) return "Number of Schools by Stages";
            if (Matches(sheetName, "Enrolment_by_Stages")) return "Enrolment by Stages";
            if (Matches(sheetName, "Enrolment_Medium_Instruction")) return "Enrolment by Medium of Instruction";
            if (Matches(sheetName, "Drop_out_Rate")) return "Drop-out Rate";
            if (Matches(sheetName, "Number_Teachers_Stages")) return "Number of Teachers by Stages";
            if (Matches(sheetName, "Population_Mother_Tongue")) return "Population by Mother Tongue";
            return sheetName;
        }

        private static readonly string[] EducationStageCategories =
        {
            "Primary Only (I-V)",
            "Primary with Upper Primary (I-VIII)",
            "Primary with Upper Primary Secondary and Higher Secondary (I-XII)",
            "Upper Primary Only (VI-VIII)",
            "Upper Primary with Secondary and Higher Secondary (VI-XII)",
            "Primary with Upper Primary and Secondary (I-X)",
            "Upper Primary with Secondary (VI-X)",
            "Secondary Only (IX-X)",
            "Secondary with Higher Secondary (IX-XII)",
            "Higher Secondary Only/Junior College (XI-XII)",
            "Total"
        };

        private static List<JObject> NormalizeEducationRows(string sheetName, List<JObject> rows)
        {
            if (Matches(sheetName, "Literacy Rate") && rows.Any(x => HasEducationColumn(x, "Total - Persons")))
                return ExpandEducationLiteracyRows(rows);

            if (Matches(sheetName, "Estimated Literacy Rate") && rows.Any(x => HasEducationColumn(x, "Age 5 Years and Above - Total")))
                return ExpandEducationEstimatedLiteracyRows(rows);

            if (Matches(sheetName, "Population by Educational Level") && rows.Any(x => HasEducationColumn(x, "Illiterate")))
                return ExpandEducationCategoryRows(rows, "Educational Level", "Persons", EducationLevelCategories);

            if (Matches(sheetName, "Population by Educational Level (Graduate and Above)") && rows.Any(x => HasEducationColumn(x, "Graduate and Above")))
                return ExpandEducationCategoryRows(rows, "Educational Level", "Persons", EducationGraduateLevelCategories);

            if (Matches(sheetName, "Census Houses Used as School/College etc.") && rows.Any(x => HasEducationColumn(x, "Total - Total Number of Census Houses")))
                return ExpandEducationCensusRows(rows);

            if ((Matches(sheetName, "Number of Schools by Stages") || Matches(sheetName, "Number of Teachers by Stages")) &&
                rows.Any(x => HasEducationColumn(x, "Primary Only (I-V)")))
                return ExpandEducationCategoryRows(rows, "Particulars", "Total", EducationStageCategories);

            if (Matches(sheetName, "Enrolment by Stages") && rows.Any(x => HasEducationColumn(x, "Primary Schools (I-V)")))
                return ExpandEducationCategoryRows(rows, "Particulars", "Total", new[]
                {
                    "Primary Schools (I-V)",
                    "Middle Schools (VI-VIII)",
                    "Secondary Schools (IX-X)",
                    "Higher Secondary Schools (XI-XII)"
                });

            if (Matches(sheetName, "Drop-out Rate") && rows.Any(x => HasEducationColumn(x, "Primary - Boys")))
                return ExpandEducationDropOutRows(rows);

            return rows;
        }

        private static bool HasEducationColumn(JObject row, string column)
        {
            var normalizedColumn = NormalizeKey(column);
            return row.Properties().Any(x => NormalizeKey(x.Name) == normalizedColumn);
        }

        private static List<JObject> ExpandEducationLiteracyRows(List<JObject> rows)
        {
            var expanded = new List<JObject>();
            foreach (var row in rows)
            {
                foreach (var residence in new[] { "Total", "Rural", "Urban" })
                {
                    expanded.Add(CreateEducationRow(row,
                        ("Residence", residence),
                        ("Persons", EducationCellText(row, $"{residence} - Persons", $"{residence} Persons")),
                        ("Male", EducationCellText(row, $"{residence} - Male", $"{residence} Male")),
                        ("Female", EducationCellText(row, $"{residence} - Female", $"{residence} Female"))));
                }
            }

            return expanded;
        }

        private static List<JObject> ExpandEducationEstimatedLiteracyRows(List<JObject> rows)
        {
            var expanded = new List<JObject>();
            foreach (var row in rows)
            {
                foreach (var ageGroup in new[] { "Age 5 Years and Above", "Age 7 Years and Above" })
                {
                    foreach (var residence in new[] { "Total", "Rural", "Urban" })
                    {
                        expanded.Add(CreateEducationRow(row,
                            ("Age Group", ageGroup),
                            ("Residence", residence),
                            ("Literacy Rate", EducationCellText(row, $"{ageGroup} - {residence}", $"{ageGroup} {residence}"))));
                    }
                }
            }

            return expanded;
        }

        private static List<JObject> ExpandEducationCategoryRows(List<JObject> rows, string categoryField, string valueField, IReadOnlyList<string> categories)
        {
            var expanded = new List<JObject>();
            foreach (var row in rows)
            {
                foreach (var category in categories)
                {
                    var value = EducationSourceCellText(row, category);
                    if (value == "-" && !HasEducationSourceColumn(row, category))
                        continue;

                    expanded.Add(CreateEducationRow(row,
                        (categoryField, category),
                        (valueField, value)));
                }
            }

            return expanded.Count > 0 ? expanded : rows;
        }

        private static string EducationSourceCellText(JObject row, string category)
        {
            if (category.StartsWith("- ", StringComparison.Ordinal))
            {
                var graduatePrefix = "Technical Degree or Diploma Equal to Degree or Post Graduate Degree";
                return EducationCellText(row, category, $"{graduatePrefix} {category}");
            }

            return EducationCellText(row, category);
        }

        private static bool HasEducationSourceColumn(JObject row, string category)
        {
            if (HasEducationColumn(row, category))
                return true;

            if (category.StartsWith("- ", StringComparison.Ordinal))
                return HasEducationColumn(row, $"Technical Degree or Diploma Equal to Degree or Post Graduate Degree {category}");

            return false;
        }

        private static List<JObject> ExpandEducationCensusRows(List<JObject> rows)
        {
            var expanded = new List<JObject>();
            foreach (var row in rows)
            {
                foreach (var residence in new[] { "Total", "Rural", "Urban" })
                {
                    expanded.Add(CreateEducationRow(row,
                        ("Residence", residence),
                        ("Total Number of Census Houses", EducationCellText(row, $"{residence} - Total Number of Census Houses")),
                        ("School/College etc.", EducationCellText(row, $"{residence} - School/ College etc.", $"{residence} - School/College etc."))));
                }
            }

            return expanded;
        }

        private static List<JObject> ExpandEducationDropOutRows(List<JObject> rows)
        {
            var expanded = new List<JObject>();
            foreach (var row in rows)
            {
                foreach (var stage in new[] { "Primary", "Upper Primary", "Secondary" })
                {
                    expanded.Add(CreateEducationRow(row,
                        ("Stage", stage),
                        ("Boys", EducationCellText(row, $"{stage} - Boys")),
                        ("Girls", EducationCellText(row, $"{stage} - Girls")),
                        ("Overall", EducationCellText(row, $"{stage} - Overall"))));
                }
            }

            return expanded;
        }

        private static JObject CreateEducationRow(JObject source, params (string Name, string Value)[] values)
        {
            var row = new JObject
            {
                ["State"] = RowValue(source, "State", "States") ?? "",
                ["District"] = RowValue(source, "District", "Districts") ?? "",
                ["Year"] = RowValue(source, "Year") ?? "",
                ["Unit"] = RowValue(source, "Unit") ?? ""
            };

            foreach (var value in values)
                row[value.Name] = string.IsNullOrWhiteSpace(value.Value) ? "-" : value.Value;

            return row;
        }

        private static string GetEducationFlatRowGroupName(JObject row)
        {
            var prop = row.Properties()
                .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.Name) && !Matches(x.Name, "Footnote"));
            return prop?.Name?.Trim() ?? "";
        }

        private static bool HasEducationValueColumns(List<WorkbookSheetData> sheets)
        {
            return sheets.Any(sheet =>
            {
                var headers = BuildEducationHeaders(sheet.Rows)
                    .Where(x => !Matches(x, sheet.Name))
                    .ToList();
                var hasGeo = headers.Any(IsEducationIdentityColumn);
                var hasMetric = headers.Any(x => !IsEducationIdentityColumn(x) && !IsEducationCategoryColumn(x));
                return hasGeo && hasMetric;
            });
        }

        private static string RenderEducationDataIssuePage(States? state, District? district)
        {
            return $"<section class='page'>{RenderHeader("Education", state, district)}<main><div class='section-label'>Education</div><h2>Education</h2><div class='error-box'><strong>Education JSON data is incomplete.</strong><p>The uploaded Education JSON contains sheet names and footnote placeholders, but it does not contain the numeric table columns needed to render the chapter. Update <strong>educationjson.txt</strong> or the DB UploadExcelData with the full Excel-to-JSON output, then generate the PDF again.</p></div></main>{RenderFooter()}</section>";
        }

        private static readonly string[] EducationLevelCategories =
        {
            "Illiterate",
            "Literate",
            "Literate without Educational Level",
            "Below Primary",
            "Primary",
            "Middle",
            "Matric/Secondary",
            "Higher Secondary/Intermediate Pre-University/Senior Secondary",
            "Non-technical Diploma or Certificate not Equal to Degree",
            "Technical Diploma or Certificate not Equal to Degree",
            "Graduate and Above",
            "Unclassified"
        };

        private static readonly string[] EducationGraduateLevelCategories =
        {
            "Graduate and Above",
            "Graduate Degree other than Technical Degree",
            "Post Graduate Degree other than Technical Degree",
            "Technical Degree or Diploma Equal to Degree or Post Graduate Degree",
            "- Engineering and Technology",
            "- Medicine",
            "- Agriculture and Dairying",
            "- Veterinary",
            "- Teaching",
            "- Others"
        };

        private void AppendEducationSamplePageOne(StringBuilder sb, States? state, District? district, Dictionary<string, List<JObject>> byName)
        {
            sb.AppendLine("<section class='page education-sample-page education-sample-page-one'>");
            sb.AppendLine(RenderHeader("Education", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Education</div>");
            AppendEducationLiteracyTable(sb, state, district, GetRows(byName, "Literacy Rate"), true);
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEducationSampleEstimatedLiteracyPage(StringBuilder sb, States? state, District? district, Dictionary<string, List<JObject>> byName)
        {
            sb.AppendLine("<section class='page education-sample-page education-sample-page-two'>");
            sb.AppendLine(RenderHeader("Education", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Education</div>");
            AppendEducationEstimatedLiteracyTable(sb, state, district, GetRows(byName, "Estimated Literacy Rate"));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEducationSamplePageTwo(StringBuilder sb, States? state, District? district, Dictionary<string, List<JObject>> byName)
        {
            sb.AppendLine("<section class='page education-sample-page education-sample-page-two'>");
            sb.AppendLine(RenderHeader("Education", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Education</div>");
            AppendEducationPopulationLevelTable(sb, state, district, GetRows(byName, "Population by Educational Level"));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEducationSampleGraduatePage(StringBuilder sb, States? state, District? district, Dictionary<string, List<JObject>> byName)
        {
            sb.AppendLine("<section class='page education-sample-page education-sample-page-two'>");
            sb.AppendLine(RenderHeader("Education", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Education</div>");
            AppendEducationPivotTable(
                sb, state, district,
                "Population by Educational Level (Graduate and Above)",
                GetRows(byName, "Population by Educational Level (Graduate and Above)", "Graduate and Above"),
                "Educational Level",
                new[] { "Educational Level", "Educational_Level", "Particulars" },
                "Persons",
                "(2011)",
                "education-population-level-table",
                12,
                EducationGraduateLevelCategories);
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEducationSamplePageThree(StringBuilder sb, States? state, District? district, Dictionary<string, List<JObject>> byName)
        {
            sb.AppendLine("<section class='page education-sample-page'>");
            sb.AppendLine(RenderHeader("Education", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Education</div>");
            AppendEducationCensusHousesTable(sb, state, district, FilterDataRows(GetRows(byName, "Census Houses Used as School/College etc.")));
            AppendEducationUniversitiesTable(sb, state, district, FilterDataRows(GetRows(byName, "Number of Universities and Degree Colleges")));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEducationSampleSchoolsPage(StringBuilder sb, States? state, District? district, Dictionary<string, List<JObject>> byName)
        {
            sb.AppendLine("<section class='page education-sample-page'>");
            sb.AppendLine(RenderHeader("Education", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Education</div>");
            var schoolRows = GetRows(byName, "Number of Schools by Stages");
            AppendEducationPivotTable(sb, state, district, "Number of Schools by Stages", schoolRows, "Particulars", new[] { "Particulars", "Stage", "Stages" }, "Total", "(2021-2022)", "education-population-level-table", 11);
            sb.AppendLine(BuildEducationStagePieChart("Percentage of Schools by Stages", schoolRows, state, district));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEducationSampleEnrolmentStagesPage(StringBuilder sb, States? state, District? district, Dictionary<string, List<JObject>> byName)
        {
            sb.AppendLine("<section class='page education-sample-page'>");
            sb.AppendLine(RenderHeader("Education", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Education</div>");
            AppendEducationEnrolmentStagesTable(sb, state, district, GetRows(byName, "Enrolment by Stages"));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEducationSamplePageFour(StringBuilder sb, States? state, District? district, Dictionary<string, List<JObject>> byName)
        {
            sb.AppendLine("<section class='page education-sample-page'>");
            sb.AppendLine(RenderHeader("Education", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Education</div>");
            AppendEducationMediumInstructionTable(sb, state, district, GetRows(byName, "Enrolment by Medium of Instruction"));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEducationSampleDropOutPage(StringBuilder sb, States? state, District? district, Dictionary<string, List<JObject>> byName)
        {
            sb.AppendLine("<section class='page education-sample-page'>");
            sb.AppendLine(RenderHeader("Education", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Education</div>");
            var dropOutRows = GetRows(byName, "Drop-out Rate");
            AppendEducationDropOutTable(sb, state, district, dropOutRows);
            sb.AppendLine(BuildEducationDropOutChart(dropOutRows, state, district));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEducationSamplePageFive(StringBuilder sb, States? state, District? district, Dictionary<string, List<JObject>> byName)
        {
            sb.AppendLine("<section class='page education-sample-page'>");
            sb.AppendLine(RenderHeader("Education", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Education</div>");
            var teacherRows = GetRows(byName, "Number of Teachers by Stages");
            AppendEducationPivotTable(sb, state, district, "Number of Teachers by Stages", teacherRows, "Particulars", new[] { "Particulars", "Stage", "Stages" }, "Total", "(2021-2022)", "education-population-level-table", 11);
            sb.AppendLine(BuildEducationStagePieChart("Percentage of Teachers by Stages", teacherRows, state, district));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEducationSamplePageSix(StringBuilder sb, States? state, District? district, Dictionary<string, List<JObject>> byName)
        {
            sb.AppendLine("<section class='page education-sample-page'>");
            sb.AppendLine(RenderHeader("Education", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Education</div>");
            AppendEducationMotherTongueTable(sb, state, district, GetRows(byName, "Population by Mother Tongue"));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEducationSampleMotherTongueChartPage(StringBuilder sb, States? state, District? district, Dictionary<string, List<JObject>> byName)
        {
            sb.AppendLine("<section class='page education-sample-page'>");
            sb.AppendLine(RenderHeader("Education", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Education</div>");
            sb.AppendLine(BuildEducationMotherTongueChart(GetRows(byName, "Population by Mother Tongue"), state, district));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static void AppendEducationLiteracyTable(StringBuilder sb, States? state, District? district, List<JObject> rows, bool includeTitle)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            if (includeTitle)
            {
                sb.AppendLine("<h2>Literacy Rate</h2>");
                sb.AppendLine("<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>(2011)</div>");
            }
            sb.AppendLine("<table class='pdf-table compact-table education-reference-table education-sample-table'><colgroup><col style='width:18%'><col style='width:34%'><col style='width:16%'><col style='width:16%'><col style='width:16%'></colgroup><thead><tr><th>Residence</th><th>District</th><th>Persons</th><th>Male</th><th>Female</th></tr></thead><tbody>");
            foreach (var residence in new[] { "Total", "Rural", "Urban" })
            {
                AppendEducationGeoMetricRow(sb, residence, district?.Name ?? "District", FindEducationGeoRow(dataRows, state?.Name, district?.Name, residence), new[] { "Persons", "Male", "Female" }, true, 5);
                AppendEducationGeoMetricRow(sb, null, state?.Name ?? "State", FindEducationGeoRow(dataRows, state?.Name, null, residence), new[] { "Persons", "Male", "Female" });
                AppendEducationGeoMetricRow(sb, null, "India", FindEducationGeoRow(dataRows, "India", null, residence), new[] { "Persons", "Male", "Female" });
                AppendEducationRankRow(sb, null, "Rank of District in State", dataRows, district?.Name, state?.Name, true, new[] { "Persons", "Male", "Female" }, "Residence", residence);
                AppendEducationRankRow(sb, null, "Rank of District in India", dataRows, district?.Name, state?.Name, false, new[] { "Persons", "Male", "Female" }, "Residence", residence);
            }
            sb.AppendLine("</tbody></table>");
        }

        private static void AppendEducationEstimatedLiteracyTable(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            var year = dataRows.Select(x => RowValue(x, "Year")).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
            sb.AppendLine("<h2 class='subsection-title'>Estimated Literacy Rate</h2>");
            if (!string.IsNullOrWhiteSpace(year))
                sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>({Html(year)})</div>");
            sb.AppendLine("<table class='pdf-table compact-table education-reference-table education-estimated-literacy-table'><colgroup><col style='width:28%'><col span='6' style='width:12%'></colgroup><thead><tr><th rowspan='2'>District</th><th colspan='3'>Age 5 Years and Above</th><th colspan='3'>Age 7 Years and Above</th></tr><tr><th>Total</th><th>Rural</th><th>Urban</th><th>Total</th><th>Rural</th><th>Urban</th></tr></thead><tbody>");
            AppendEducationEstimatedLiteracyRow(sb, district?.Name ?? "District", dataRows, state?.Name, district?.Name, false);
            AppendEducationEstimatedLiteracyRow(sb, state?.Name ?? "State", dataRows, state?.Name, null, false);
            AppendEducationEstimatedLiteracyRow(sb, "India", dataRows, "India", null, false);
            AppendEducationEstimatedLiteracyRow(sb, "Rank of District in State", dataRows, state?.Name, district?.Name, true);
            AppendEducationEstimatedLiteracyRow(sb, "Rank of District in India", dataRows, state?.Name, district?.Name, true, false);
            sb.AppendLine("</tbody></table>");
        }

        private static void AppendEducationPopulationLevelTable(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            AppendEducationPivotTable(sb, state, district, "Population by Educational Level", rows, "Educational Level", new[] { "Educational Level", "Educational_Level", "Particulars" }, "Persons", "(2011)", "education-population-level-table", 12, EducationLevelCategories);
        }

        private static void AppendEducationPivotTable(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, string firstHeader, string[] categoryAliases, string valueField, string yearText, string className, int maxRows, IReadOnlyList<string>? fixedCategories = null)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;
            var categoryField = FirstExistingHeader(dataRows, categoryAliases);
            if (string.IsNullOrWhiteSpace(categoryField)) return;

            var categories = fixedCategories?.Take(maxRows).ToList()
                ?? dataRows.Select(x => RowValue(x, categoryField))
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Take(maxRows)
                    .ToList();
            if (categories.Count == 0) return;

            sb.AppendLine($"<h2 class='subsection-title'>{Html(title)}</h2>");
            sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>{Html(yearText)}</div>");
            sb.AppendLine($"<table class='pdf-table compact-table education-reference-table {Html(className)}'><colgroup><col style='width:42%'><col style='width:13%'><col style='width:15%'><col style='width:15%'><col style='width:7.5%'><col style='width:7.5%'></colgroup><thead><tr><th>{Html(firstHeader)}</th><th>{Html(district?.Name ?? "District")}</th><th>{Html(state?.Name ?? "State")}</th><th>India</th><th>Rank of<br>District<br>in State</th><th>Rank of<br>District<br>in India</th></tr></thead><tbody>");
            foreach (var category in categories)
            {
                var districtRow = FindEducationCategoryRow(dataRows, state?.Name, district?.Name, categoryField, category);
                var stateRow = FindEducationCategoryRow(dataRows, state?.Name, null, categoryField, category);
                var indiaRow = FindEducationCategoryRow(dataRows, "India", null, categoryField, category);
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{Html(category)}</td>");
                sb.AppendLine($"<td>{Html(EducationCellText(districtRow, valueField, "Persons", "Person", "Total"))}</td>");
                sb.AppendLine($"<td>{Html(EducationCellText(stateRow, valueField, "Persons", "Person", "Total"))}</td>");
                sb.AppendLine($"<td>{Html(EducationCellText(indiaRow, valueField, "Persons", "Person", "Total"))}</td>");
                sb.AppendLine($"<td>{RankText(GetEducationRank(dataRows, district?.Name, state?.Name, valueField, true, categoryField, category))}</td>");
                sb.AppendLine($"<td>{RankText(GetEducationRank(dataRows, district?.Name, state?.Name, valueField, false, categoryField, category))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
        }

        private static void AppendEducationEnrolmentStagesTable(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;
            var metrics = new[] { "Primary Schools (I-V)", "Middle Schools (VI-VIII)", "Secondary Schools (IX-X)", "Higher Secondary Schools (XI-XII)" };

            sb.AppendLine("<h2 class='subsection-title'>Enrolment by Stages</h2>");
            sb.AppendLine("<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>(2021-2022)</div>");
            sb.AppendLine("<table class='pdf-table compact-table education-reference-table education-stage-table'><colgroup><col style='width:28%'><col span='4' style='width:18%'></colgroup><thead><tr><th>District</th><th>Primary Schools<br>(I-V)</th><th>Middle Schools<br>(VI-VIII)</th><th>Secondary Schools<br>(IX-X)</th><th>Higher Secondary<br>Schools (XI-XII)</th></tr></thead><tbody>");
            AppendEducationStageRow(sb, district?.Name ?? "District", dataRows, state?.Name, district?.Name, metrics, false);
            AppendEducationStageRow(sb, state?.Name ?? "State", dataRows, state?.Name, null, metrics, false);
            AppendEducationStageRow(sb, "India", dataRows, "India", null, metrics, false);
            AppendEducationStageRow(sb, "Rank of District in State", dataRows, state?.Name, district?.Name, metrics, true);
            AppendEducationStageRow(sb, "Rank of District in India", dataRows, state?.Name, district?.Name, metrics, true, false);
            sb.AppendLine("</tbody></table>");
        }

        private static void AppendEducationMediumInstructionTable(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;
            var mediumField = FirstExistingHeader(dataRows, "Medium of Instruction", "Medium_of_Instruction", "Medium of Instructions");
            if (string.IsNullOrWhiteSpace(mediumField)) return;
            static List<string> MediumsFor(List<JObject> sourceRows, string field, string? stateName, string? districtName)
                => sourceRows
                    .Where(x => Matches(RowValue(x, "State", "States"), stateName) && Matches(RowValue(x, "District", "Districts"), districtName))
                    .Select(x => RowValue(x, field))
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

            var mediums = MediumsFor(dataRows, mediumField, state?.Name, district?.Name);
            if (mediums.Count == 0)
                mediums = MediumsFor(dataRows, mediumField, state?.Name, null);
            if (mediums.Count == 0)
                mediums = dataRows.Where(x => Matches(RowValue(x, "State", "States"), "India") && string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")))
                    .Select(x => RowValue(x, mediumField))
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Take(4)
                    .ToList();
            if (mediums.Count == 0)
                mediums = dataRows.Select(x => RowValue(x, mediumField))
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var metrics = new[] { "Primary Schools (I-V)", "Middle Schools (VI-VIII)", "Secondary Schools (IX-X)", "Higher Secondary Schools (XI-XII)", "Total" };

            sb.AppendLine("<h2>Enrolment by Medium of Instruction</h2>");
            sb.AppendLine("<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>(2019-2020)</div>");
            sb.AppendLine("<table class='pdf-table compact-table education-reference-table education-medium-table'><colgroup><col style='width:18%'><col style='width:16%'><col span='5' style='width:13.2%'></colgroup><thead><tr><th>District</th><th>Medium of<br>Instruction</th><th>Primary<br>Schools<br>(I-V)</th><th>Middle<br>Schools<br>(VI-VIII)</th><th>Secondary<br>Schools<br>(IX-X)</th><th>Higher<br>Secondary<br>Schools<br>(XI-XII)</th><th>Total</th></tr></thead><tbody>");
            foreach (var label in new[] { district?.Name ?? "District", state?.Name ?? "State", "India", "Rank of District in State", "Rank of District in India" })
            {
                var rankRow = label.StartsWith("Rank of", StringComparison.OrdinalIgnoreCase);
                var stateOnly = !Matches(label, "Rank of District in India");
                for (var mi = 0; mi < mediums.Count; mi++)
                {
                    var medium = mediums[mi];
                    var row = rankRow
                        ? null
                        : FindEducationCategoryRow(dataRows, Matches(label, "India") ? "India" : state?.Name, Matches(label, district?.Name) ? district?.Name : null, mediumField, medium);
                    sb.AppendLine("<tr>");
                    sb.AppendLine($"<td>{Html(mi == 0 ? label : "")}</td><td>{Html(medium)}</td>");
                    foreach (var metric in metrics)
                    {
                        if (rankRow)
                            sb.AppendLine($"<td>{RankText(GetEducationRank(dataRows, district?.Name, state?.Name, metric, stateOnly, mediumField, medium))}</td>");
                        else
                            sb.AppendLine($"<td>{Html(EducationCellText(row, metric))}</td>");
                    }
                    sb.AppendLine("</tr>");
                }
            }
            sb.AppendLine("</tbody></table>");
        }

        private static void AppendEducationDropOutTable(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;
            var stages = new[] { "Primary", "Upper Primary", "Secondary" };
            var genders = new[] { "Boys", "Girls", "Overall" };

            sb.AppendLine("<h2 class='subsection-title'>Drop-Out Rate</h2>");
            sb.AppendLine("<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>(2021-2022)</div>");
            sb.AppendLine("<table class='pdf-table compact-table education-reference-table education-dropout-table'><colgroup><col style='width:19%'><col span='9' style='width:9%'></colgroup><thead><tr><th rowspan='2'>District</th><th colspan='3'>Primary</th><th colspan='3'>Upper Primary</th><th colspan='3'>Secondary</th></tr><tr><th>Boys</th><th>Girls</th><th>Overall</th><th>Boys</th><th>Girls</th><th>Overall</th><th>Boys</th><th>Girls</th><th>Overall</th></tr></thead><tbody>");
            AppendEducationDropOutRow(sb, district?.Name ?? "District", dataRows, state?.Name, district?.Name, stages, genders, false);
            AppendEducationDropOutRow(sb, state?.Name ?? "State", dataRows, state?.Name, null, stages, genders, false);
            AppendEducationDropOutRow(sb, "India", dataRows, "India", null, stages, genders, false);
            AppendEducationDropOutRow(sb, "Rank of District in State", dataRows, state?.Name, district?.Name, stages, genders, true);
            AppendEducationDropOutRow(sb, "Rank of District in India", dataRows, state?.Name, district?.Name, stages, genders, true, false);
            sb.AppendLine("</tbody></table>");
        }

        private static void AppendEducationMotherTongueTable(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows)
                .Where(x => Matches(RowValue(x, "District", "Districts"), district?.Name) || string.IsNullOrWhiteSpace(district?.Name))
                .Take(19)
                .ToList();
            if (dataRows.Count == 0) return;

            sb.AppendLine("<h2>Population by Mother Tongue</h2>");
            sb.AppendLine("<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>(2011)</div>");
            sb.AppendLine("<table class='pdf-table compact-table education-reference-table education-mother-table'><colgroup><col style='width:30%'><col style='width:16%'><col style='width:16%'><col style='width:16%'><col style='width:11%'><col style='width:11%'></colgroup><thead><tr><th>Mother Tongue</th><th>Person</th><th>Male</th><th>Female</th><th>Rank of<br>District<br>in State</th><th>%age to<br>District</th></tr></thead><tbody>");
            foreach (var row in dataRows)
            {
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{Html(EducationCellText(row, "Mother Tongue", "Mother_Tongue", "Language"))}</td>");
                sb.AppendLine($"<td>{Html(EducationCellText(row, "Person", "Persons"))}</td>");
                sb.AppendLine($"<td>{Html(EducationCellText(row, "Male"))}</td>");
                sb.AppendLine($"<td>{Html(EducationCellText(row, "Female"))}</td>");
                sb.AppendLine($"<td>{Html(EducationCellText(row, "Rank of District in State", "Rank_State", "RankInState"))}</td>");
                sb.AppendLine($"<td>{Html(EducationCellText(row, "%age to District", "Percentage_to_District", "Percent_to_District"))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
        }

        private void AppendEducationEstimatedLiteracyPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            var ageGroups = new[] { "Age 5 Years and Above", "Age 7 Years and Above" };
            var residences = new[] { "Total", "Rural", "Urban" };
            var year = dataRows.Select(x => RowValue(x, "Year")).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Education", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Education</div>");
            sb.AppendLine("<h2>Estimated Literacy Rate</h2>");
            if (!string.IsNullOrWhiteSpace(year))
                sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>({Html(year)})</div>");
            sb.AppendLine("<table class='pdf-table compact-table education-reference-table education-estimated-literacy-table'><colgroup><col style='width:32%'><col span='6' style='width:11.33%'></colgroup><thead>");
            sb.AppendLine("<tr><th rowspan='2'>District</th>");
            foreach (var ageGroup in ageGroups)
                sb.AppendLine($"<th colspan='3'>{Html(ageGroup)}</th>");
            sb.AppendLine("</tr><tr>");
            foreach (var _ in ageGroups)
                foreach (var residence in residences)
                    sb.AppendLine($"<th>{Html(residence)}</th>");
            sb.AppendLine("</tr></thead><tbody>");

            AppendEducationEstimatedLiteracyRow(sb, district?.Name ?? "District", dataRows, state?.Name, district?.Name, false);
            AppendEducationEstimatedLiteracyRow(sb, state?.Name ?? "State", dataRows, state?.Name, null, false);
            AppendEducationEstimatedLiteracyRow(sb, "India", dataRows, "India", null, false);
            AppendEducationEstimatedLiteracyRow(sb, "Rank of District in State", dataRows, state?.Name, district?.Name, true);
            AppendEducationEstimatedLiteracyRow(sb, "Rank of District in India", dataRows, state?.Name, district?.Name, true, false);

            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEducationCensusAndUniversitiesPage(StringBuilder sb, States? state, District? district, List<JObject> censusRows, List<JObject> universityRows)
        {
            var censusDataRows = FilterDataRows(censusRows);
            var universityDataRows = FilterDataRows(universityRows);
            if (censusDataRows.Count == 0 && universityDataRows.Count == 0) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Education", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Education</div>");

            if (censusDataRows.Count > 0)
                AppendEducationCensusHousesTable(sb, state, district, censusDataRows);
            if (universityDataRows.Count > 0 || censusDataRows.Count > 0)
                AppendEducationUniversitiesTable(sb, state, district, universityDataRows);

            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static void AppendEducationCensusHousesTable(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var year = rows.Select(x => RowValue(x, "Year")).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
            sb.AppendLine("<h2>Census Houses Used as School/College etc.</h2>");
            if (!string.IsNullOrWhiteSpace(year))
                sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>({Html(year)})</div>");
            sb.AppendLine("<table class='pdf-table compact-table education-reference-table education-census-table'><colgroup><col style='width:24%'><col style='width:28%'><col style='width:24%'><col style='width:24%'></colgroup><thead><tr><th>Residence</th><th>District</th><th>Total Number of<br>Census Houses</th><th>School/<br>College etc.</th></tr></thead><tbody>");

            foreach (var residence in new[] { "Total", "Rural", "Urban" })
            {
                AppendEducationCensusRow(sb, residence, district?.Name ?? "District", FindEducationGeoRow(rows, state?.Name, district?.Name, residence), true, 5);
                AppendEducationCensusRow(sb, null, state?.Name ?? "State", FindEducationGeoRow(rows, state?.Name, null, residence));
                AppendEducationCensusRow(sb, null, "India", FindEducationGeoRow(rows, "India", null, residence));
                AppendEducationCensusRankRow(sb, "Rank of District in State", rows, district?.Name, state?.Name, true, residence);
                AppendEducationCensusRankRow(sb, "Rank of District in India", rows, district?.Name, state?.Name, false, residence);
            }

            sb.AppendLine("</tbody></table>");
        }

        private static void AppendEducationUniversitiesTable(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var year = rows.Select(x => RowValue(x, "Year")).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
            sb.AppendLine("<h2 class='subsection-title'>Number of Universities and Degree Colleges</h2>");
            if (!string.IsNullOrWhiteSpace(year))
                sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>({Html(year)})</div>");
            sb.AppendLine("<table class='pdf-table compact-table education-reference-table education-universities-table'><colgroup><col style='width:44%'><col style='width:28%'><col style='width:28%'></colgroup><thead><tr><th>District</th><th>Universities</th><th>Degree Colleges</th></tr></thead><tbody>");

            AppendEducationUniversitiesRow(sb, district?.Name ?? "District", FindEducationGeoRow(rows, state?.Name, district?.Name, null));
            AppendEducationUniversitiesRow(sb, state?.Name ?? "State", FindEducationGeoRow(rows, state?.Name, null, null));
            AppendEducationUniversitiesRankRow(sb, rows, district?.Name, state?.Name);

            sb.AppendLine("</tbody></table>");
        }

        private void AppendEducationLiteracyPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Education", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Education</div>");
            sb.AppendLine("<h2>Literacy Rate</h2>");
            sb.AppendLine("<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>(2011)</div>");
            sb.AppendLine("<table class='pdf-table compact-table education-reference-table'><thead><tr><th>Residence</th><th>District</th><th>Persons</th><th>Male</th><th>Female</th></tr></thead><tbody>");
            foreach (var residence in new[] { "Total", "Rural", "Urban" })
            {
                AppendEducationGeoMetricRow(sb, residence, district?.Name ?? "District", FindEducationGeoRow(dataRows, state?.Name, district?.Name, residence), new[] { "Persons", "Male", "Female" }, true, 5);
                AppendEducationGeoMetricRow(sb, null, state?.Name ?? "State", FindEducationGeoRow(dataRows, state?.Name, null, residence), new[] { "Persons", "Male", "Female" });
                AppendEducationGeoMetricRow(sb, null, "India", FindEducationGeoRow(dataRows, "India", null, residence), new[] { "Persons", "Male", "Female" });
                AppendEducationRankRow(sb, null, "Rank of District in State", dataRows, district?.Name, state?.Name, true, new[] { "Persons", "Male", "Female" }, "Residence", residence);
                AppendEducationRankRow(sb, null, "Rank of District in India", dataRows, district?.Name, state?.Name, false, new[] { "Persons", "Male", "Female" }, "Residence", residence);
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEducationMetricComparisonPages(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, string[] categoryAliases, string[] metrics, int categoriesPerPage)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            var categoryField = FirstExistingHeader(dataRows, categoryAliases);
            if (string.IsNullOrWhiteSpace(categoryField)) return;

            var metricHeaders = metrics.Select(x => FirstExistingHeader(dataRows, x, x.Replace(" ", "_")) ?? x)
                .Where(x => BuildEducationHeaders(dataRows).Any(h => Matches(h, x)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (metricHeaders.Count == 0) return;

            var categories = dataRows.Select(x => RowValue(x, categoryField))
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (categories.Count == 0) return;

            var chunks = categories.Chunk(categoriesPerPage).ToList();
            for (var i = 0; i < chunks.Count; i++)
            {
                var suffix = chunks.Count > 1 ? $" (page {i + 1}/{chunks.Count})" : "";
                sb.AppendLine("<section class='page'>");
                sb.AppendLine(RenderHeader("Education", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Education</div>");
                sb.AppendLine($"<h2>{Html(title)}{Html(suffix)}</h2>");
                sb.AppendLine("<table class='pdf-table compact-table education-reference-table'><thead><tr>");
                sb.AppendLine($"<th>{Html(HeaderText(categoryField))}</th><th>District</th>");
                foreach (var metric in metricHeaders)
                    sb.AppendLine($"<th>{Html(HeaderText(metric))}</th>");
                sb.AppendLine("</tr></thead><tbody>");

                foreach (var category in chunks[i])
                {
                    AppendEducationGeoMetricRow(sb, category, district?.Name ?? "District", FindEducationCategoryRow(dataRows, state?.Name, district?.Name, categoryField, category), metricHeaders.ToArray(), true, 5);
                    AppendEducationGeoMetricRow(sb, null, state?.Name ?? "State", FindEducationCategoryRow(dataRows, state?.Name, null, categoryField, category), metricHeaders.ToArray());
                    AppendEducationGeoMetricRow(sb, null, "India", FindEducationCategoryRow(dataRows, "India", null, categoryField, category), metricHeaders.ToArray());
                    AppendEducationRankRow(sb, null, "Rank of District in State", dataRows, district?.Name, state?.Name, true, metricHeaders.ToArray(), categoryField, category);
                    AppendEducationRankRow(sb, null, "Rank of District in India", dataRows, district?.Name, state?.Name, false, metricHeaders.ToArray(), categoryField, category);
                }

                sb.AppendLine("</tbody></table>");
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private void AppendEducationMotherTonguePages(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows)
                .Where(x => Matches(RowValue(x, "District", "Districts"), district?.Name) || string.IsNullOrWhiteSpace(district?.Name))
                .ToList();
            if (dataRows.Count == 0) return;

            var chunks = dataRows.Chunk(22).ToList();
            for (var i = 0; i < chunks.Count; i++)
            {
                var suffix = chunks.Count > 1 ? $" (page {i + 1}/{chunks.Count})" : "";
                sb.AppendLine("<section class='page'>");
                sb.AppendLine(RenderHeader("Education", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Education</div>");
                sb.AppendLine($"<h2>Population by Mother Tongue{Html(suffix)}</h2>");
                sb.AppendLine("<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>(2011)</div>");
                sb.AppendLine("<table class='pdf-table compact-table education-reference-table'><thead><tr><th>Mother Tongue</th><th>Person</th><th>Male</th><th>Female</th><th>Rank of District in State</th><th>%age to District</th></tr></thead><tbody>");
                foreach (var row in chunks[i])
                {
                    sb.AppendLine("<tr>");
                    sb.AppendLine($"<td>{Html(EducationCellText(row, "Mother Tongue", "Mother_Tongue", "Language"))}</td>");
                    sb.AppendLine($"<td>{Html(EducationCellText(row, "Person", "Persons"))}</td>");
                    sb.AppendLine($"<td>{Html(EducationCellText(row, "Male"))}</td>");
                    sb.AppendLine($"<td>{Html(EducationCellText(row, "Female"))}</td>");
                    sb.AppendLine($"<td>{Html(EducationCellText(row, "Rank of District in State", "Rank_State", "RankInState"))}</td>");
                    sb.AppendLine($"<td>{Html(EducationCellText(row, "%age to District", "Percentage_to_District", "Percent_to_District"))}</td>");
                    sb.AppendLine("</tr>");
                }
                sb.AppendLine("</tbody></table>");
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private void AppendEducationGenericSheetPages(StringBuilder sb, States? state, District? district, string title, List<JObject> rows, int rowsPerPage = 14)
        {
            var dataRows = rows.Where(HasRenderableValues).ToList();
            var headers = BuildEducationHeaders(dataRows).Take(10).ToList();
            if (dataRows.Count == 0 || headers.Count == 0) return;

            var chunks = dataRows.Chunk(rowsPerPage).ToList();
            for (var i = 0; i < chunks.Count; i++)
            {
                var suffix = chunks.Count > 1 ? $" (page {i + 1}/{chunks.Count})" : "";
                sb.AppendLine("<section class='page'>");
                sb.AppendLine(RenderHeader("Education", state, district));
                sb.AppendLine("<main>");
                sb.AppendLine("<div class='section-label'>Education</div>");
                sb.AppendLine($"<h2>{Html(HeaderText(title))}{Html(suffix)}</h2>");
                sb.AppendLine(RenderEducationGenericTable(headers, chunks[i]));
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private void AppendEducationPopulationLevelPage(StringBuilder sb, States? state, District? district, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            var levelField = FirstExistingHeader(dataRows, "Educational Level", "Educational_Level", "Particulars");
            if (string.IsNullOrWhiteSpace(levelField)) return;

            var levels = dataRows
                .Select(x => RowValue(x, levelField))
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (levels.Count == 0) return;

            var year = dataRows.Select(x => RowValue(x, "Year")).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Education", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Education</div>");
            sb.AppendLine("<h2>Population by Educational Level</h2>");
            if (!string.IsNullOrWhiteSpace(year))
                sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>({Html(year)})</div>");
            sb.AppendLine("<table class='pdf-table compact-table education-reference-table education-population-level-table'><colgroup><col style='width:42%'><col style='width:13%'><col style='width:15%'><col style='width:15%'><col style='width:7.5%'><col style='width:7.5%'></colgroup><thead><tr>");
            sb.AppendLine($"<th>Educational Level</th><th>{Html(district?.Name ?? "District")}</th><th>{Html(state?.Name ?? "State")}</th><th>India</th><th>Rank of<br>District<br>in State</th><th>Rank of<br>District<br>in India</th>");
            sb.AppendLine("</tr></thead><tbody>");

            foreach (var level in levels)
            {
                var districtRow = FindEducationCategoryRow(dataRows, state?.Name, district?.Name, levelField, level);
                var stateRow = FindEducationCategoryRow(dataRows, state?.Name, null, levelField, level);
                var indiaRow = FindEducationCategoryRow(dataRows, "India", null, levelField, level);
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{Html(level)}</td>");
                sb.AppendLine($"<td>{Html(EducationCellText(districtRow, "Persons", "Person"))}</td>");
                sb.AppendLine($"<td>{Html(EducationCellText(stateRow, "Persons", "Person"))}</td>");
                sb.AppendLine($"<td>{Html(EducationCellText(indiaRow, "Persons", "Person"))}</td>");
                sb.AppendLine($"<td>{RankText(GetEducationRank(dataRows, district?.Name, state?.Name, "Persons", true, levelField, level))}</td>");
                sb.AppendLine($"<td>{RankText(GetEducationRank(dataRows, district?.Name, state?.Name, "Persons", false, levelField, level))}</td>");
                sb.AppendLine("</tr>");
            }

            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendEducationMergedGenericPage(StringBuilder sb, States? state, District? district, string firstTitle, List<JObject> firstRows, string secondTitle, List<JObject> secondRows)
        {
            var firstDataRows = firstRows.Where(HasRenderableValues).ToList();
            var secondDataRows = secondRows.Where(HasRenderableValues).ToList();
            var firstHeaders = BuildEducationHeaders(firstDataRows).Take(7).ToList();
            var secondHeaders = BuildEducationHeaders(secondDataRows).Take(7).ToList();
            if ((firstDataRows.Count == 0 || firstHeaders.Count == 0) && (secondDataRows.Count == 0 || secondHeaders.Count == 0))
                return;

            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Education", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Education</div>");

            if (firstDataRows.Count > 0 && firstHeaders.Count > 0)
            {
                sb.AppendLine($"<h2>{Html(HeaderText(firstTitle))}</h2>");
                sb.AppendLine(RenderEducationGenericTable(firstHeaders, firstDataRows.Take(9), "education-merged-table"));
            }

            if (secondDataRows.Count > 0 && secondHeaders.Count > 0)
            {
                sb.AppendLine($"<h2 class='subsection-title'>{Html(HeaderText(secondTitle))}</h2>");
                sb.AppendLine(RenderEducationGenericTable(secondHeaders, secondDataRows.Take(12), "education-merged-table"));
            }

            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static string RenderEducationGenericTable(List<string> headers, IEnumerable<JObject> rows, string extraClass = "")
        {
            var sb = new StringBuilder();
            var className = string.IsNullOrWhiteSpace(extraClass)
                ? "pdf-table compact-table education-generic-table"
                : $"pdf-table compact-table education-generic-table {extraClass}";
            sb.AppendLine($"<table class='{className}'><thead><tr>");
            foreach (var header in headers)
                sb.AppendLine($"<th>{Html(HeaderText(header))}</th>");
            sb.AppendLine("</tr></thead><tbody>");

            foreach (var row in rows)
            {
                sb.AppendLine("<tr>");
                foreach (var header in headers)
                    sb.AppendLine($"<td>{Html(EducationCellText(row, header))}</td>");
                sb.AppendLine("</tr>");
            }

            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static void AppendEducationGeoMetricRow(StringBuilder sb, string? group, string label, JObject? row, string[] metrics, bool firstRow = false, int rowSpan = 1)
        {
            sb.AppendLine("<tr>");
            if (firstRow)
                sb.AppendLine($"<td rowspan='{rowSpan}'><strong>{Html(group)}</strong></td>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            foreach (var metric in metrics)
                sb.AppendLine($"<td>{Html(EducationCellText(row, metric))}</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendEducationEstimatedLiteracyRow(StringBuilder sb, string label, List<JObject> rows, string? stateName, string? districtName, bool rankRow, bool stateOnly = true)
        {
            var ageGroups = new[] { "Age 5 Years and Above", "Age 7 Years and Above" };
            var residences = new[] { "Total", "Rural", "Urban" };

            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            foreach (var ageGroup in ageGroups)
            {
                foreach (var residence in residences)
                {
                    if (rankRow)
                    {
                        var rank = GetEducationRank(rows, districtName, stateName, "Literacy Rate", stateOnly, ("Age Group", ageGroup), ("Residence", residence));
                        sb.AppendLine($"<td>{RankText(rank)}</td>");
                    }
                    else
                    {
                        var row = FindEducationEstimatedLiteracyRow(rows, stateName, districtName, ageGroup, residence);
                        sb.AppendLine($"<td>{Html(EducationCellText(row, "Literacy Rate"))}</td>");
                    }
                }
            }
            sb.AppendLine("</tr>");
        }

        private static void AppendEducationCensusRow(StringBuilder sb, string? group, string label, JObject? row, bool firstRow = false, int rowSpan = 1)
        {
            sb.AppendLine("<tr>");
            if (firstRow)
                sb.AppendLine($"<td rowspan='{rowSpan}'><strong>{Html(group)}</strong></td>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td>{Html(EducationCellText(row, "Total Number of Census Houses", "Total_Number_of_Census_Houses"))}</td>");
            sb.AppendLine($"<td>{Html(EducationCellText(row, "School/College etc.", "School/ College etc.", "School College etc."))}</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendEducationCensusRankRow(StringBuilder sb, string label, List<JObject> rows, string? districtName, string? stateName, bool stateOnly, string? residence)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td><strong>{Html(label)}</strong></td>");
            sb.AppendLine($"<td>{RankText(GetEducationRank(rows, districtName, stateName, "Total Number of Census Houses", stateOnly, "Residence", residence))}</td>");
            sb.AppendLine($"<td>{RankText(GetEducationRank(rows, districtName, stateName, "School/College etc.", stateOnly, "Residence", residence))}</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendEducationUniversitiesRow(StringBuilder sb, string label, JObject? row)
        {
            if (row == null && Matches(label, "India"))
                return;

            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td>{Html(EducationCellText(row, "Universities", "University"))}</td>");
            sb.AppendLine($"<td>{Html(EducationCellText(row, "Degree Colleges", "Degree_Colleges"))}</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendEducationUniversitiesRankRow(StringBuilder sb, List<JObject> rows, string? districtName, string? stateName)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine("<td>Rank of District in State</td>");
            sb.AppendLine($"<td>{RankText(GetEducationRank(rows, districtName, stateName, "Universities", true))}</td>");
            sb.AppendLine($"<td>{RankText(GetEducationRank(rows, districtName, stateName, "Degree Colleges", true))}</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendEducationStageRow(StringBuilder sb, string label, List<JObject> rows, string? stateName, string? districtName, string[] metrics, bool rankRow, bool stateOnly = true)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            foreach (var metric in metrics)
            {
                if (rankRow)
                {
                    sb.AppendLine($"<td>{RankText(GetEducationRank(rows, districtName, stateName, "Total", stateOnly, "Particulars", metric))}</td>");
                }
                else
                {
                    var row = FindEducationCategoryRow(rows, stateName, districtName, "Particulars", metric);
                    sb.AppendLine($"<td>{Html(EducationCellText(row, "Total"))}</td>");
                }
            }
            sb.AppendLine("</tr>");
        }

        private static void AppendEducationDropOutRow(StringBuilder sb, string label, List<JObject> rows, string? stateName, string? districtName, string[] stages, string[] genders, bool rankRow, bool stateOnly = true)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            foreach (var stage in stages)
            {
                foreach (var gender in genders)
                {
                    if (rankRow)
                    {
                        sb.AppendLine($"<td>{RankText(GetEducationRank(rows, districtName, stateName, gender, stateOnly, "Stage", stage))}</td>");
                    }
                    else
                    {
                        var row = FindEducationCategoryRow(rows, stateName, districtName, "Stage", stage);
                        sb.AppendLine($"<td>{Html(EducationCellText(row, gender))}</td>");
                    }
                }
            }
            sb.AppendLine("</tr>");
        }

        private static void AppendEducationRankRow(StringBuilder sb, string? group, string label, List<JObject> rows, string? districtName, string? stateName, bool stateOnly, string[] metrics, string? matchField, string? matchValue)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td><strong>{Html(label)}</strong></td>");
            foreach (var metric in metrics)
                sb.AppendLine($"<td>{RankText(GetEducationRank(rows, districtName, stateName, metric, stateOnly, matchField, matchValue))}</td>");
            sb.AppendLine("</tr>");
        }

        private static JObject? FindEducationGeoRow(List<JObject> rows, string? stateName, string? districtName, string? residence)
        {
            return rows.FirstOrDefault(x =>
                (string.IsNullOrWhiteSpace(stateName) || Matches(RowValue(x, "State", "States"), stateName)) &&
                (districtName == null ? string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")) : Matches(RowValue(x, "District", "Districts"), districtName)) &&
                (string.IsNullOrWhiteSpace(residence) || Matches(RowValue(x, "Residence"), residence)));
        }

        private static JObject? FindEducationEstimatedLiteracyRow(List<JObject> rows, string? stateName, string? districtName, string? ageGroup, string? residence)
        {
            return rows.FirstOrDefault(x =>
                (string.IsNullOrWhiteSpace(stateName) || Matches(RowValue(x, "State", "States"), stateName)) &&
                (districtName == null ? string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")) : Matches(RowValue(x, "District", "Districts"), districtName)) &&
                Matches(RowValue(x, "Age Group", "Age_Group"), ageGroup) &&
                Matches(RowValue(x, "Residence"), residence));
        }

        private static JObject? FindEducationCategoryRow(List<JObject> rows, string? stateName, string? districtName, string categoryField, string? categoryValue)
        {
            return rows.FirstOrDefault(x =>
                (string.IsNullOrWhiteSpace(stateName) || Matches(RowValue(x, "State", "States"), stateName)) &&
                (districtName == null ? string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")) : Matches(RowValue(x, "District", "Districts"), districtName)) &&
                Matches(RowValue(x, categoryField), categoryValue));
        }

        private static int? GetEducationRank(List<JObject> rows, string? districtName, string? stateName, string metric, bool stateOnly, string? matchField = null, string? matchValue = null)
        {
            if (string.IsNullOrWhiteSpace(districtName))
                return null;

            var filtered = rows.Where(x => !string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")));
            if (stateOnly && !string.IsNullOrWhiteSpace(stateName))
                filtered = filtered.Where(x => Matches(RowValue(x, "State", "States"), stateName));
            if (!string.IsNullOrWhiteSpace(matchField) && !string.IsNullOrWhiteSpace(matchValue))
                filtered = filtered.Where(x => Matches(RowValue(x, matchField), matchValue));

            var ranked = filtered
                .Select(x => new { District = RowValue(x, "District", "Districts"), Value = EducationNumericValue(x, metric) })
                .Where(x => !string.IsNullOrWhiteSpace(x.District) && x.Value > 0)
                .OrderByDescending(x => x.Value)
                .ToList();
            if (ranked.Count < 2)
                return null;

            var index = ranked.FindIndex(x => Matches(x.District, districtName));
            return index >= 0 ? index + 1 : null;
        }

        private static int? GetEducationRank(List<JObject> rows, string? districtName, string? stateName, string metric, bool stateOnly, params (string Field, string? Value)[] matches)
        {
            if (string.IsNullOrWhiteSpace(districtName))
                return null;

            var filtered = rows.Where(x => !string.IsNullOrWhiteSpace(RowValue(x, "District", "Districts")));
            if (stateOnly && !string.IsNullOrWhiteSpace(stateName))
                filtered = filtered.Where(x => Matches(RowValue(x, "State", "States"), stateName));
            foreach (var match in matches)
            {
                if (!string.IsNullOrWhiteSpace(match.Field) && !string.IsNullOrWhiteSpace(match.Value))
                    filtered = filtered.Where(x => Matches(RowValue(x, match.Field), match.Value));
            }

            var ranked = filtered
                .Select(x => new { District = RowValue(x, "District", "Districts"), Value = EducationNumericValue(x, metric) })
                .Where(x => !string.IsNullOrWhiteSpace(x.District) && x.Value > 0)
                .OrderByDescending(x => x.Value)
                .ToList();
            if (ranked.Count < 2)
                return null;

            var index = ranked.FindIndex(x => Matches(x.District, districtName));
            return index >= 0 ? index + 1 : null;
        }

        private static string EducationCellText(JObject? row, params string[] aliases)
        {
            var raw = GetPathScalarText(row, string.Join("|", aliases.Where(x => !string.IsNullOrWhiteSpace(x)))).Trim();
            if (string.IsNullOrWhiteSpace(raw) || raw == "-")
                return "-";

            if (decimal.TryParse(raw.Replace(",", ""), out var value))
                return value == decimal.Truncate(value) ? value.ToString("0") : value.ToString("0.##");

            return raw;
        }

        private static decimal EducationNumericValue(JObject? row, params string[] aliases)
        {
            var parsed = MetricValue.Parse(EducationCellText(row, aliases));
            return parsed.Best ?? 0m;
        }

        private static List<string> BuildEducationHeaders(IEnumerable<JObject> rows)
        {
            return BuildHeaders(rows)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Where(x => !NormalizeKey(x).StartsWith("footnote", StringComparison.Ordinal))
                .ToList();
        }

        private static bool IsEducationIdentityColumn(string header)
        {
            var normalized = NormalizeKey(header);
            return normalized is "states" or "state" or "districts" or "district" or "year" or "unit";
        }

        private static bool IsEducationCategoryColumn(string header)
        {
            var normalized = NormalizeKey(header);
            return normalized is "residence" or "educationallevel" or "particulars" or "stage" or "stages" or "mediumofinstruction" or "mothertongue" or "language";
        }

        private static string? FirstExistingHeader(List<JObject> rows, params string[] aliases)
        {
            var headers = BuildEducationHeaders(rows);
            return headers.FirstOrDefault(header => aliases.Any(alias => Matches(header, alias)));
        }

        private static bool IsEducationAdditionalSheet(string sheetName)
        {
            return !Matches(sheetName, "Literacy Rate") &&
                !Matches(sheetName, "Population by Educational Level (Graduate and Above)") &&
                !Matches(sheetName, "Number of Schools by Stages") &&
                !Matches(sheetName, "Enrolment by Medium of Instruction") &&
                !Matches(sheetName, "Number of Teachers by Stages") &&
                !Matches(sheetName, "Population by Mother Tongue");
        }

        private static List<WorkbookSheetData> NormalizeAgricultureSheets(List<WorkbookSheetData> sheets)
        {
            if (sheets.Count != 1 || !Matches(sheets[0].Name, "Data"))
                return sheets.Where(x => x.Rows.Count > 0).ToList();

            var grouped = new List<WorkbookSheetData>();
            var currentName = "";
            var currentRows = new List<JObject>();

            foreach (var row in sheets[0].Rows)
            {
                var rowGroupName = GetAgricultureFlatRowGroupName(row);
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
                grouped.Add(new WorkbookSheetData(string.IsNullOrWhiteSpace(currentName) ? "Agriculture" : currentName, currentRows));

            return grouped;
        }

        private static string GetAgricultureFlatRowGroupName(JObject row)
        {
            var prop = row.Properties()
                .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.Name) && !Matches(x.Name, "Footnote"));
            return prop?.Name?.Trim() ?? "";
        }

        private void AppendAgricultureSheetPages(StringBuilder sb, States? state, District? district, WorkbookSheetData sheet)
        {
            var rows = sheet.Rows.Where(HasRenderableValues).ToList();
            if (rows.Count == 0) return;

            if (TryAppendAgricultureSpecializedPages(sb, state, district, sheet.Name, rows))
                return;

            var headers = BuildAgricultureHeaders(rows);
            if (headers.Count == 0) return;

            var headerGroups = BuildAgricultureHeaderGroups(headers);
            for (var groupIndex = 0; groupIndex < headerGroups.Count; groupIndex++)
            {
                var groupHeaders = headerGroups[groupIndex];
                var maxRows = GetAgricultureRowsPerPage(sheet.Name, groupHeaders.Count);
                var chunks = rows.Chunk(maxRows).ToList();

                for (var i = 0; i < chunks.Count; i++)
                {
                    var suffixParts = new List<string>();
                    if (headerGroups.Count > 1) suffixParts.Add($"columns {groupIndex + 1}/{headerGroups.Count}");
                    if (chunks.Count > 1) suffixParts.Add($"page {i + 1}/{chunks.Count}");
                    var suffix = suffixParts.Count > 0 ? $" ({string.Join(", ", suffixParts)})" : "";

                    sb.AppendLine("<section class='page'>");
                    sb.AppendLine(RenderHeader("Agriculture", state, district));
                    sb.AppendLine("<main>");
                    sb.AppendLine("<div class='section-label'>Agriculture</div>");
                    sb.AppendLine($"<h2>{Html(GetAgricultureTitle(sheet.Name))}{Html(suffix)}</h2>");
                    var unit = GetAgricultureUnit(sheet.Name, rows);
                    if (!string.IsNullOrWhiteSpace(unit))
                        sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>{Html(unit)}</div>");
                    sb.AppendLine(RenderAgricultureTable(groupHeaders, chunks[i]));

                    if (i == 0 && groupIndex == 0)
                    {
                        var chart = BuildAgricultureChart(sheet.Name, rows, state, district);
                        if (!string.IsNullOrWhiteSpace(chart))
                            sb.AppendLine(chart);
                    }

                    sb.AppendLine("</main>");
                    sb.AppendLine(RenderFooter());
                    sb.AppendLine("</section>");
                }
            }
        }

        private bool TryAppendAgricultureSpecializedPages(StringBuilder sb, States? state, District? district, string sheetName, List<JObject> rows)
        {
            if (Matches(sheetName, "LandUtilistation") || Matches(sheetName, "Land Utilistation") || Matches(sheetName, "Land Utilisation"))
            {
                AppendAgricultureLandUtilisationPage(sb, state, district, sheetName, rows);
                return true;
            }

            if (IsAgricultureCropSheet(sheetName))
            {
                AppendAgricultureCategoryComparisonPages(sb, state, district, sheetName, rows, "Crops", new[] { "Area", "Production", "Yield" }, 5);
                return true;
            }

            if (Matches(sheetName, "Consumption_Fertilisers"))
            {
                AppendAgricultureFertiliserPages(sb, state, district, sheetName, rows);
                return true;
            }

            var categoryField = GetAgricultureCategoryField(sheetName, rows);
            if (!string.IsNullOrWhiteSpace(categoryField))
            {
                var measures = BuildAgricultureHeaders(rows)
                    .Where(x => !IsAgricultureIdentityColumn(x) && !Matches(x, categoryField))
                    .ToArray();
                var categoriesPerPage = GetAgricultureCategoriesPerPage(sheetName);
                AppendAgricultureCategoryComparisonPages(sb, state, district, sheetName, rows, categoryField!, measures, categoriesPerPage);
                return true;
            }

            AppendAgricultureMetricMatrixPages(sb, state, district, sheetName, rows);
            return true;
        }

        private static bool IsAgricultureRenderableSheet(WorkbookSheetData sheet)
        {
            return !sheet.Name.Contains("Central_WH_Capacities", StringComparison.OrdinalIgnoreCase);
        }

        private static int GetAgricultureCategoriesPerPage(string sheetName)
        {
            if (Matches(sheetName, "HCCHoldings"))
                return 2;

            if (Matches(sheetName, "ASOHoldings") || Matches(sheetName, "DHALQwned"))
                return 2;

            return 8;
        }

        private void AppendAgricultureMetricMatrixPages(StringBuilder sb, States? state, District? district, string sheetName, List<JObject> rows)
        {
            var headers = BuildAgricultureHeaders(rows)
                .Where(x => !IsAgricultureIdentityColumn(x))
                .ToList();
            if (headers.Count == 0) return;

            var chunks = headers.Chunk(GetAgricultureMetricRowsPerPage(sheetName)).ToList();
            for (var i = 0; i < chunks.Count; i++)
            {
                var renderChartOnSeparatePage = ShouldRenderAgricultureMetricChartOnSeparatePage(sheetName);
                var chart = i == 0 ? BuildAgricultureChart(sheetName, rows, state, district) : null;
                AppendAgriculturePageStart(sb, state, district, GetAgricultureTitle(sheetName), GetAgricultureUnit(sheetName, rows), chunks.Count, i);
                sb.AppendLine(RenderAgricultureMetricMatrix(sheetName, rows, chunks[i].ToList(), state, district));
                if (i == 0 && !renderChartOnSeparatePage)
                    sb.AppendLine(chart);
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");

                if (i == 0 && renderChartOnSeparatePage && !string.IsNullOrWhiteSpace(chart))
                    AppendAgricultureChartOnlyPage(sb, state, district, chart!);
            }
        }

        private static bool ShouldRenderAgricultureMetricChartOnSeparatePage(string sheetName)
        {
            return sheetName.Contains("Farmers", StringComparison.OrdinalIgnoreCase);
        }

        private void AppendAgricultureLandUtilisationPage(StringBuilder sb, States? state, District? district, string sheetName, List<JObject> rows)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return;

            var districtRow = FindAgricultureGeoRow(dataRows, state?.Name, district?.Name);
            var stateRow = FindAgricultureGeoRow(dataRows, state?.Name, null);
            if (districtRow == null && stateRow == null) return;

            AppendAgriculturePageStart(sb, state, district, GetAgricultureTitle(sheetName), GetAgricultureUnit(sheetName, dataRows), 1, 0);
            sb.AppendLine(RenderAgricultureLandUtilisationTable(dataRows, state, district, districtRow, stateRow));
            sb.AppendLine(BuildAgricultureLandUtilisationPieChart(districtRow));
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static string RenderAgricultureLandUtilisationTable(List<JObject> rows, States? state, District? district, JObject? districtRow, JObject? stateRow)
        {
            var metrics = new (string Label, string Path, bool IsGroup)[]
            {
                ("i) Reporting Area For Land Utilisation Statistics", "Reporting Area For Land Utilisation Statistics", false),
                ("Forests", "Forests", false),
                ("ii) Not Available for Cultivation", "", true),
                ("- Area under Non Agricultural Uses", "Not Available for Cultivation - Area under Non Agricultural Uses", false),
                ("- Barren and Un Culturable Land", "Not Available for Cultivation - Barren and Un Culturable Land", false),
                ("- Total", "Not Available for Cultivation - Total", false),
                ("iii) Other Uncultivated Land Excluding Fallow Land", "", true),
                ("- Permanent Pastures and Other Grazing Lands", "Other Uncultivated Land Excluding Fallow Land - Permanent Pastures and Other Grazing Lands", false),
                ("- Land under Misc Tree Crops and Groves Not Included in Net Area", "Other Uncultivated Land Excluding Fallow Land - Land under Misc Tree Crops and Groves Not Included in Net Area", false),
                ("- Culturable Waste Land", "Other Uncultivated Land Excluding Fallow Land - Culturable Waste Land", false),
                ("- Total", "Other Uncultivated Land Excluding Fallow Land - Total", false),
                ("iv) Fallow Land", "", true),
                ("- Fallow Lands Other than Current Fallows", "Fallow Land - Fallow Lands Other than Current Fallows", false),
                ("- Current Fallow", "Fallow Land - Current Fallow", false),
                ("- Total", "Fallow Land - Total", false),
                ("v) Net Area Sown", "Net Area Sown", false),
                ("vi) Total Cropped Area", "Total Cropped Area", false),
                ("vii) Area Sown More than Once", "Area Sown More than Once", false)
            };

            var sb = new StringBuilder();
            sb.AppendLine("<table class='pdf-table compact-table agriculture-reference-table'><colgroup><col style='width:46%'><col style='width:20%'><col style='width:22%'><col style='width:12%'></colgroup><thead><tr>");
            sb.AppendLine($"<th>Particulars</th><th>{Html(district?.Name ?? "District")}</th><th>{Html(state?.Name ?? "State")}</th><th>Rank of<br>District<br>in State</th>");
            sb.AppendLine("</tr></thead><tbody>");

            foreach (var metric in metrics)
            {
                if (metric.IsGroup)
                {
                    sb.AppendLine($"<tr class='group-row'><td colspan='4'>{Html(metric.Label)}</td></tr>");
                    continue;
                }

                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{Html(metric.Label)}</td>");
                sb.AppendLine($"<td>{Html(AgricultureCellText(districtRow, metric.Path))}</td>");
                sb.AppendLine($"<td>{Html(AgricultureCellText(stateRow, metric.Path))}</td>");
                sb.AppendLine($"<td>{RankText(GetAgricultureRank(rows, district?.Name, state?.Name, metric.Path, true))}</td>");
                sb.AppendLine("</tr>");
            }

            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static string BuildAgricultureLandUtilisationPieChart(JObject? districtRow)
        {
            var reportingArea = AgricultureNumericValue(districtRow, "Reporting Area For Land Utilisation Statistics");
            if (reportingArea <= 0) return "";

            var labels = new[] { "Fallow Land", "Net Area Sown", "Not Available for Cultivation", "Other Uncultivated Land Excluding Fallow Land" };
            var paths = new[]
            {
                "Fallow Land - Total",
                "Net Area Sown",
                "Not Available for Cultivation - Total",
                "Other Uncultivated Land Excluding Fallow Land - Total"
            };
            var values = paths
                .Select(path => Math.Round((AgricultureNumericValue(districtRow, path) / reportingArea) * 100m, 2))
                .ToArray();
            if (values.All(x => x <= 0)) return "";

            return RenderEducationPieChart("Percentage of Land Utilisation", labels, values, 300);
        }

        private static void AppendAgricultureChartOnlyPage(StringBuilder sb, States? state, District? district, string chart)
        {
            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Agriculture", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Agriculture</div>");
            sb.AppendLine(chart);
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private void AppendAgricultureCategoryComparisonPages(StringBuilder sb, States? state, District? district, string sheetName, List<JObject> rows, string categoryField, string[] measures, int categoriesPerPage)
        {
            var categories = rows.Select(x => RowValue(x, categoryField))
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (categories.Count == 0 || measures.Length == 0) return;

            var chunks = categories.Chunk(categoriesPerPage).ToList();
            for (var i = 0; i < chunks.Count; i++)
            {
                AppendAgriculturePageStart(sb, state, district, GetAgricultureTitle(sheetName), GetAgricultureUnit(sheetName, rows), chunks.Count, i);
                sb.AppendLine(RenderAgricultureCategoryComparisonTable(rows, chunks[i].ToList(), categoryField, measures, state, district));
                if (i == 0)
                    sb.AppendLine(BuildAgricultureCategoryChart(sheetName, rows, categoryField, measures, state, district));
                sb.AppendLine("</main>");
                sb.AppendLine(RenderFooter());
                sb.AppendLine("</section>");
            }
        }

        private void AppendAgricultureFertiliserPages(StringBuilder sb, States? state, District? district, string sheetName, List<JObject> rows)
        {
            var seasons = new[] { "Kharif", "Rabi", "Total" };
            sb.AppendLine("<section class='page agriculture-fertiliser-page'>");
            sb.AppendLine(RenderHeader("Agriculture", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Agriculture</div>");
            sb.AppendLine($"<h2><span class='agriculture-title-highlight'>{Html(GetAgricultureTitle(sheetName))}</span></h2>");
            sb.AppendLine("<div class='subsection-title agriculture-unit-label'>In Tonne (2023-2024)</div>");
            sb.AppendLine("<table class='pdf-table compact-table agriculture-reference-table agriculture-fertiliser-table'><colgroup><col style='width:12%'><col style='width:28%'><col style='width:15%'><col style='width:15%'><col style='width:15%'><col style='width:15%'></colgroup><thead><tr><th>Season</th><th>District</th><th>N</th><th>P<sub>2</sub>O<sub>5</sub></th><th>K<sub>2</sub>O</th><th>Total</th></tr></thead><tbody>");
            foreach (var season in seasons)
            {
                var prefix = season == "Total" ? "Total" : season;
                AppendAgricultureSeasonRow(sb, rows, season, district?.Name ?? "District", FindAgricultureGeoRow(rows, state?.Name, district?.Name), prefix, true);
                AppendAgricultureSeasonRow(sb, rows, null, state?.Name ?? "State", FindAgricultureGeoRow(rows, state?.Name, null), prefix, false);
                AppendAgricultureSeasonRow(sb, rows, null, "India", FindAgricultureGeoRow(rows, "India", null), prefix, false);
                AppendAgricultureRankRow(sb, null, "Rank of District in State", rows, district?.Name, state?.Name, true, $"{prefix} - N", $"{prefix} - P2O5", $"{prefix} - K2O", prefix == "Total" ? "Total" : $"{prefix} - Total");
                AppendAgricultureRankRow(sb, null, "Rank of District in India", rows, district?.Name, state?.Name, false, $"{prefix} - N", $"{prefix} - P2O5", $"{prefix} - K2O", prefix == "Total" ? "Total" : $"{prefix} - Total");
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</main>");
            sb.AppendLine(RenderFooter());
            sb.AppendLine("</section>");
        }

        private static string RenderAgricultureMetricMatrix(string sheetName, List<JObject> rows, List<string> metrics, States? state, District? district)
        {
            var includeIndia = ShouldAgricultureIncludeIndia(sheetName);
            var districtRow = FindAgricultureGeoRow(rows, state?.Name, district?.Name);
            var stateRow = FindAgricultureGeoRow(rows, state?.Name, null);
            var indiaRow = FindAgricultureGeoRow(rows, "India", null);
            var sb = new StringBuilder();
            sb.AppendLine("<table class='pdf-table compact-table agriculture-reference-table'><thead><tr>");
            sb.AppendLine($"<th>{Html(GetAgricultureMetricHeader(sheetName))}</th><th>{Html(district?.Name ?? "District")}</th><th>{Html(state?.Name ?? "State")}</th>");
            if (includeIndia) sb.AppendLine("<th>India</th>");
            sb.AppendLine("<th>Rank of<br>District<br>in State</th>");
            if (includeIndia) sb.AppendLine("<th>Rank of<br>District<br>in India</th>");
            sb.AppendLine("</tr></thead><tbody>");
            foreach (var metric in metrics)
            {
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td>{Html(CleanAgricultureMetricLabel(metric))}</td>");
                sb.AppendLine($"<td>{Html(AgricultureCellText(districtRow, metric))}</td>");
                sb.AppendLine($"<td>{Html(AgricultureCellText(stateRow, metric))}</td>");
                if (includeIndia) sb.AppendLine($"<td>{Html(AgricultureCellText(indiaRow, metric))}</td>");
                sb.AppendLine($"<td>{RankText(GetAgricultureRank(rows, district?.Name, state?.Name, metric, true))}</td>");
                if (includeIndia) sb.AppendLine($"<td>{RankText(GetAgricultureRank(rows, district?.Name, state?.Name, metric, false))}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static string RenderAgricultureCategoryComparisonTable(List<JObject> rows, List<string> categories, string categoryField, string[] measures, States? state, District? district)
        {
            var includeIndia = rows.Any(x => Matches(RowValue(x, "States", "State"), "India"));
            var sb = new StringBuilder();
            sb.AppendLine("<table class='pdf-table compact-table agriculture-reference-table'><thead><tr>");
            sb.AppendLine($"<th>{Html(HeaderText(categoryField))}</th><th>Year</th><th>District</th>");
            foreach (var measure in measures) sb.AppendLine($"<th>{Html(HeaderText(measure))}</th>");
            sb.AppendLine("</tr></thead><tbody>");

            foreach (var category in categories)
            {
                var districtRow = FindAgricultureCategoryRow(rows, state?.Name, district?.Name, categoryField, category);
                var stateRow = FindAgricultureCategoryRow(rows, state?.Name, null, categoryField, category);
                var indiaRow = FindAgricultureCategoryRow(rows, "India", null, categoryField, category);
                var rowSpan = includeIndia ? 5 : 4;
                AppendAgricultureCategoryValueRow(sb, category, district?.Name ?? "District", districtRow, measures, true, rowSpan);
                AppendAgricultureCategoryValueRow(sb, null, state?.Name ?? "State", stateRow, measures, false, rowSpan);
                if (includeIndia) AppendAgricultureCategoryValueRow(sb, null, "India", indiaRow, measures, false);
                AppendAgricultureRankRow(sb, null, "Rank of District in State", rows, district?.Name, state?.Name, true, measures, categoryField, category);
                AppendAgricultureRankRow(sb, null, "Rank of District in India", rows, district?.Name, state?.Name, false, measures, categoryField, category);
            }

            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static bool HasRenderableValues(JObject row)
        {
            return row.Properties().Any(x => !string.IsNullOrWhiteSpace(x.Value?.ToString()));
        }

        private void AppendAgriculturePageStart(StringBuilder sb, States? state, District? district, string title, string? unit, int pageCount, int pageIndex)
        {
            var suffix = pageCount > 1 ? $" (page {pageIndex + 1}/{pageCount})" : "";
            sb.AppendLine("<section class='page'>");
            sb.AppendLine(RenderHeader("Agriculture", state, district));
            sb.AppendLine("<main>");
            sb.AppendLine("<div class='section-label'>Agriculture</div>");
            sb.AppendLine($"<h2>{Html(title)}{Html(suffix)}</h2>");
            if (!string.IsNullOrWhiteSpace(unit))
                sb.AppendLine($"<div class='subsection-title' style='font-size:12px;text-align:right;margin-top:-6px;'>{Html(unit)}</div>");
        }

        private static void AppendAgricultureCategoryValueRow(StringBuilder sb, string? category, string label, JObject? row, string[] measures, bool firstRow, int rowSpan = 5)
        {
            sb.AppendLine("<tr>");
            if (firstRow)
                sb.AppendLine($"<td rowspan='{rowSpan}'><strong>{Html(category)}</strong></td>");
            sb.AppendLine($"<td>{Html(AgricultureCellText(row, "Year"))}</td>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            foreach (var measure in measures)
                sb.AppendLine($"<td>{Html(AgricultureCellText(row, measure))}</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendAgricultureRankRow(StringBuilder sb, string? group, string label, List<JObject> rows, string? districtName, string? stateName, bool stateOnly, params string[] metrics)
        {
            AppendAgricultureRankRow(sb, group, label, rows, districtName, stateName, stateOnly, metrics, null, null);
        }

        private static void AppendAgricultureRankRow(StringBuilder sb, string? group, string label, List<JObject> rows, string? districtName, string? stateName, bool stateOnly, string[] metrics, string? categoryField, string? categoryValue)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td></td><td><strong>{Html(label)}</strong></td>");
            foreach (var metric in metrics)
                sb.AppendLine($"<td>{RankText(GetAgricultureRank(rows, districtName, stateName, metric, stateOnly, categoryField, categoryValue))}</td>");
            sb.AppendLine("</tr>");
        }

        private static void AppendAgricultureSeasonRow(StringBuilder sb, List<JObject> rows, string? season, string label, JObject? row, string prefix, bool firstRow)
        {
            sb.AppendLine("<tr>");
            if (firstRow)
                sb.AppendLine($"<td rowspan='5'><strong>{Html(season)}</strong></td>");
            sb.AppendLine($"<td>{Html(label)}</td>");
            sb.AppendLine($"<td>{Html(AgricultureCellText(row, $"{prefix} - N"))}</td>");
            sb.AppendLine($"<td>{Html(AgricultureCellText(row, $"{prefix} - P2O5"))}</td>");
            sb.AppendLine($"<td>{Html(AgricultureCellText(row, $"{prefix} - K2O"))}</td>");
            sb.AppendLine($"<td>{Html(AgricultureCellText(row, prefix == "Total" ? "Total" : $"{prefix} - Total"))}</td>");
            sb.AppendLine("</tr>");
        }

        private static List<string> BuildAgricultureHeaders(IEnumerable<JObject> rows)
        {
            var headers = BuildHeaders(rows);
            var blankHeader = headers.FirstOrDefault(string.IsNullOrWhiteSpace);
            if (blankHeader != null)
            {
                headers.Remove(blankHeader);
                headers.Add(blankHeader);
            }

            return headers
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Where(x => !IsAgricultureFootnoteColumn(x))
                .ToList();
        }

        private static bool IsAgricultureIdentityColumn(string header)
        {
            var normalized = NormalizeKey(header);
            return normalized is "states" or "state" or "districts" or "district" or "year" or "unit";
        }

        private static bool IsAgricultureCropSheet(string sheetName)
        {
            return sheetName is "ProductionMajorFoodCrops" or "Production_Commercial_Crops" or "Production_F_V_Crops" or "Production_of_Spices";
        }

        private static string? GetAgricultureCategoryField(string sheetName, List<JObject> rows)
        {
            var headers = BuildAgricultureHeaders(rows);
            foreach (var candidate in new[] { "Size of Holding", "Category of Holdings", "Category of Holding", "Residence" })
            {
                var match = headers.FirstOrDefault(x => Matches(x, candidate));
                if (match != null) return match;
            }

            return null;
        }

        private static JObject? FindAgricultureGeoRow(List<JObject> rows, string? stateName, string? districtName)
        {
            return rows.FirstOrDefault(x =>
                (string.IsNullOrWhiteSpace(stateName) || Matches(RowValue(x, "States", "State"), stateName)) &&
                (districtName == null ? string.IsNullOrWhiteSpace(RowValue(x, "Districts", "District")) : Matches(RowValue(x, "Districts", "District"), districtName)));
        }

        private static JObject? FindAgricultureCategoryRow(List<JObject> rows, string? stateName, string? districtName, string categoryField, string? categoryValue)
        {
            return rows.FirstOrDefault(x =>
                (string.IsNullOrWhiteSpace(stateName) || Matches(RowValue(x, "States", "State"), stateName)) &&
                (districtName == null ? string.IsNullOrWhiteSpace(RowValue(x, "Districts", "District")) : Matches(RowValue(x, "Districts", "District"), districtName)) &&
                Matches(RowValue(x, categoryField), categoryValue));
        }

        private static int? GetAgricultureRank(List<JObject> rows, string? districtName, string? stateName, string metric, bool stateOnly, string? categoryField = null, string? categoryValue = null)
        {
            if (string.IsNullOrWhiteSpace(districtName))
                return null;

            var filtered = rows.Where(x => !string.IsNullOrWhiteSpace(RowValue(x, "Districts", "District")));
            if (stateOnly && !string.IsNullOrWhiteSpace(stateName))
                filtered = filtered.Where(x => Matches(RowValue(x, "States", "State"), stateName));
            if (!string.IsNullOrWhiteSpace(categoryField) && !string.IsNullOrWhiteSpace(categoryValue))
                filtered = filtered.Where(x => Matches(RowValue(x, categoryField), categoryValue));

            var ranked = filtered
                .Select(x => new { District = RowValue(x, "Districts", "District"), Value = AgricultureNumericValue(x, metric) })
                .Where(x => !string.IsNullOrWhiteSpace(x.District) && x.Value > 0)
                .OrderByDescending(x => x.Value)
                .ToList();
            if (ranked.Count < 2)
                return null;

            var index = ranked.FindIndex(x => Matches(x.District, districtName));
            return index >= 0 ? index + 1 : null;
        }

        private static bool ShouldAgricultureIncludeIndia(string sheetName)
        {
            return sheetName.Contains("Livestock", StringComparison.OrdinalIgnoreCase) ||
                sheetName.Contains("Poultry", StringComparison.OrdinalIgnoreCase) ||
                sheetName.Contains("HEOA", StringComparison.OrdinalIgnoreCase) ||
                sheetName.Contains("Stray", StringComparison.OrdinalIgnoreCase) ||
                sheetName.Contains("EUL", StringComparison.OrdinalIgnoreCase) ||
                sheetName.Contains("Farmers", StringComparison.OrdinalIgnoreCase);
        }

        private static string GetAgricultureMetricHeader(string sheetName)
        {
            if (sheetName.Contains("Livestock", StringComparison.OrdinalIgnoreCase)) return "Livestock";
            if (sheetName.Contains("Poultry", StringComparison.OrdinalIgnoreCase)) return "Poultry";
            if (sheetName.Contains("Irrigated", StringComparison.OrdinalIgnoreCase)) return "Irrigation";
            if (sheetName.Contains("Tubewells", StringComparison.OrdinalIgnoreCase) || sheetName.Contains("Power", StringComparison.OrdinalIgnoreCase)) return "According to Horse Power";
            return "Particulars";
        }

        private static string CleanAgricultureMetricLabel(string value)
        {
            return HeaderText(value)
                .Replace("\n", " ")
                .Replace("No. of ", "")
                .Replace("Number of ", "")
                .Trim();
        }

        private static string AgricultureCellText(JObject? row, string key)
        {
            var raw = GetPathScalarText(row, key).Trim();
            if (string.IsNullOrWhiteSpace(raw) || raw == "-")
                return "-";

            if (decimal.TryParse(raw, out var value))
                return value == decimal.Truncate(value) ? value.ToString("0") : value.ToString("0.##");

            return raw;
        }

        private static decimal AgricultureNumericValue(JObject? row, string key)
        {
            var parsed = MetricValue.Parse(AgricultureCellText(row, key));
            return parsed.Best ?? 0m;
        }

        private static int GetAgricultureMetricRowsPerPage(string sheetName)
        {
            if (sheetName.Contains("Livestock", StringComparison.OrdinalIgnoreCase) ||
                sheetName.Contains("Poultry", StringComparison.OrdinalIgnoreCase) ||
                sheetName.Contains("HEOA", StringComparison.OrdinalIgnoreCase))
                return 18;

            return 16;
        }

        private static List<List<string>> BuildAgricultureHeaderGroups(List<string> headers)
        {
            if (headers.Count <= 12)
                return new List<List<string>> { headers };

            var identity = headers.Take(4).ToList();
            var measures = headers.Skip(4).ToList();
            return measures.Chunk(8)
                .Select(chunk => identity.Concat(chunk).ToList())
                .ToList();
        }

    private static bool IsAgricultureFootnoteColumn(string header)
    {
        return NormalizeKey(header).StartsWith("footnote", StringComparison.Ordinal);
    }

        private static string RenderAgricultureTable(List<string> headers, IEnumerable<JObject> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<table class='pdf-table compact-table agriculture-table'><colgroup>");

            foreach (var header in headers)
            {
                var normalized = NormalizeKey(header);
                var width = normalized is "states" or "state"
                    ? "15%"
                    : normalized is "districts" or "district"
                        ? "13%"
                        : null;

                sb.AppendLine(width == null ? "<col />" : $"<col style='width:{width}' />");
            }

            sb.AppendLine("</colgroup><thead><tr>");
            foreach (var header in headers)
            {
                var noWrapClass = IsAgricultureGeoColumn(header) ? " class='nowrap-cell'" : "";
                sb.AppendLine($"<th{noWrapClass}>{Html(HeaderText(header))}</th>");
            }
            sb.AppendLine("</tr></thead><tbody>");

            foreach (var row in rows)
            {
                sb.AppendLine("<tr>");
                foreach (var header in headers)
                {
                    var noWrapClass = IsAgricultureGeoColumn(header) ? " class='nowrap-cell'" : "";
                    sb.AppendLine($"<td{noWrapClass}>{Html(AgricultureCellText(row, header))}</td>");
                }
                sb.AppendLine("</tr>");
            }

            sb.AppendLine("</tbody></table>");
            return sb.ToString();
        }

        private static bool IsAgricultureGeoColumn(string header)
        {
            var normalized = NormalizeKey(header);
            return normalized is "states" or "state" or "districts" or "district";
        }

        private static int GetAgricultureRowsPerPage(string sheetName, int headerCount)
        {
            if (Matches(sheetName, "HCCHoldings"))
                return 10;

            if (sheetName.Contains("Food Crops", StringComparison.OrdinalIgnoreCase) ||
                sheetName.Contains("Fruit and Vegetable", StringComparison.OrdinalIgnoreCase) ||
                sheetName.Contains("Irrigated Area for Food", StringComparison.OrdinalIgnoreCase))
                return 22;

            if (headerCount > 9)
                return 10;

            return 24;
        }

        private static string BuildEducationStagePieChart(string title, List<JObject> rows, States? state, District? district)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return "";
            var categoryField = FirstExistingHeader(dataRows, "Particulars", "Stage", "Stages");
            if (string.IsNullOrWhiteSpace(categoryField)) return "";

            var categories = dataRows
                .Where(x => Matches(RowValue(x, "State", "States"), state?.Name) && Matches(RowValue(x, "District", "Districts"), district?.Name))
                .Select(x => new
                {
                    Label = RowValue(x, categoryField) ?? "",
                    Value = EducationNumericValue(x, "Total")
                })
                .Where(x => !Matches(x.Label, "Total") && x.Value > 0)
                .Take(9)
                .ToList();
            if (categories.Count == 0) return "";

            var total = categories.Sum(x => x.Value);
            if (total <= 0) return "";
            return RenderEducationPieChart(
                title,
                categories.Select(x => ShortEducationStageLabel(x.Label)).ToArray(),
                categories.Select(x => x.Value / total * 100m).ToArray(),
                285);
        }

        private static string BuildEducationDropOutChart(List<JObject> rows, States? state, District? district)
        {
            var dataRows = FilterDataRows(rows);
            if (dataRows.Count == 0) return "";
            var stages = new[] { "Primary", "Upper Primary", "Secondary" };
            var values = stages.Select(stage =>
            {
                var row = FindEducationCategoryRow(dataRows, state?.Name, district?.Name, "Stage", stage);
                return EducationNumericValue(row, "Overall");
            }).ToArray();
            if (values.All(x => x <= 0)) return "";

            return RenderSvgGroupedBarChart(
                "Drop-out Rate",
                stages,
                new List<ChartData> { new("", "#b7b7b7", values) },
                220);
        }

        private static string BuildEducationMotherTongueChart(List<JObject> rows, States? state, District? district)
        {
            var dataRows = FilterDataRows(rows)
                .Where(x => Matches(RowValue(x, "District", "Districts"), district?.Name) || string.IsNullOrWhiteSpace(district?.Name))
                .Select(x => new
                {
                    Label = EducationCellText(x, "Mother Tongue", "Mother_Tongue", "Language"),
                    Value = EducationNumericValue(x, "%age to District", "Percentage_to_District", "Percent_to_District")
                })
                .Where(x => !string.IsNullOrWhiteSpace(x.Label) && x.Value > 0)
                .Take(8)
                .ToList();
            if (dataRows.Count == 0) return "";

            return RenderSvgGroupedBarChart(
                "Percentage of Population by Mother Tongue",
                dataRows.Select(x => x.Label).ToArray(),
                new List<ChartData> { new("", "#9dc3e6", dataRows.Select(x => x.Value).ToArray()) },
                210);
        }

        private static string RenderEducationPieChart(string title, string[] labels, decimal[] values, int height)
        {
            const int width = 700;
            var colors = new[] { "#aaa6a6", "#c6e0b4", "#6aa5a8", "#93b87f", "#ff3333", "#7777f2", "#00a6a6", "#a6a6a6", "#b6d7a8", "#d9d2e9" };
            var total = values.Sum();
            if (total <= 0) return "";

            var sb = new StringBuilder();
            sb.AppendLine($"<div class='chart-wrap education-pie-chart'><div class='chart-title'>{Html(title)}</div><svg width='{width}' height='{height}' viewBox='0 0 {width} {height}' class='svg-chart'>");
            for (var i = 0; i < labels.Length; i++)
            {
                var y = 45 + (i * 20);
                sb.AppendLine($"<rect x='32' y='{y - 10}' width='11' height='11' fill='{colors[i % colors.Length]}' />");
                sb.AppendLine($"<text x='50' y='{y}' font-size='10'>{Html(labels[i])}</text>");
            }

            const double cx = 500;
            var cy = height / 2.0 + 14;
            const double r = 92;
            var start = -90.0;
            for (var i = 0; i < values.Length; i++)
            {
                var sweep = (double)(values[i] / total) * 360.0;
                var end = start + sweep;
                var x1 = cx + r * Math.Cos(Math.PI * start / 180.0);
                var y1 = cy + r * Math.Sin(Math.PI * start / 180.0);
                var x2 = cx + r * Math.Cos(Math.PI * end / 180.0);
                var y2 = cy + r * Math.Sin(Math.PI * end / 180.0);
                var large = sweep > 180 ? 1 : 0;
                sb.AppendLine($"<path d='M {cx:0.##} {cy:0.##} L {x1:0.##} {y1:0.##} A {r} {r} 0 {large} 1 {x2:0.##} {y2:0.##} Z' fill='{colors[i % colors.Length]}' stroke='#fff' stroke-width='1' />");

                if (values[i] >= 0.3m)
                {
                    var mid = start + sweep / 2.0;
                    var lx = cx + (r + 22) * Math.Cos(Math.PI * mid / 180.0);
                    var ly = cy + (r + 22) * Math.Sin(Math.PI * mid / 180.0);
                    var anchor = lx >= cx ? "start" : "end";
                    sb.AppendLine($"<text x='{lx:0.##}' y='{ly:0.##}' text-anchor='{anchor}' font-size='10' font-weight='700'>{FormatChartValue(values[i])}</text>");
                }
                start = end;
            }

            sb.AppendLine("</svg></div>");
            return sb.ToString();
        }

        private static string ShortEducationStageLabel(string value)
        {
            return value
                .Replace(" Only (I-V)", "", StringComparison.OrdinalIgnoreCase)
                .Replace(" (I-VIII)", "", StringComparison.OrdinalIgnoreCase)
                .Replace(" (I-XII)", "", StringComparison.OrdinalIgnoreCase)
                .Replace(" (VI-VIII)", "", StringComparison.OrdinalIgnoreCase)
                .Replace(" (VI-XII)", "", StringComparison.OrdinalIgnoreCase)
                .Replace(" (I-X)", "", StringComparison.OrdinalIgnoreCase)
                .Replace(" (VI-X)", "", StringComparison.OrdinalIgnoreCase)
                .Replace(" Only (IX-X)", "", StringComparison.OrdinalIgnoreCase)
                .Replace(" (IX-XII)", "", StringComparison.OrdinalIgnoreCase)
                .Replace("Higher Secondary Only/Junior College (XI-XII)", "Higher Secondary", StringComparison.OrdinalIgnoreCase);
        }

        private static string GetAgricultureTitle(string sheetName)
        {
            if (Matches(sheetName, "Land Utilistation"))
                return "Land Utilisation";

            return sheetName switch
            {
                "ProductionMajorFoodCrops" => "Production of Major Food Crops",
                "Production_Commercial_Crops" => "Production of Commercial Crops",
                "Production_F_V_Crops" => "Production of Fruit and Vegetable Crops",
                "Production_of_Spices" => "Production of Spices",
                "Consumption_Fertilisers" => "Consumption of Fertilisers",
                "Consumption_F_M" => "Consumption of Fertilisers Materials",
                "Consumption_F_P_U_of_G_C_A" => "Consumption of Fertilisers Per Unit of Gross Cropped Area",
                "UK_13" => "Number of Veterinary Institutions/Centres/Units",
                "UK_14" => "Milk, Egg, Meat and Wool Production",
                "HEOABirds" => "Households Enterprises Owning Animals/Poultry Birds",
                "EULSector" => "Equipments used in Livestock Sector",
                "Irrigated_Area_Source" => "Irrigated Area by Source",
                "IAFNFCROPS" => "Irrigated Area for Food/Non-food Crops",
                "DTAH_Power" => "Deep Tubewells According to Horse Power",
                "STAH_Power" => "Shallow Tubewells According to Horse Power",
                "ASOHoldings" => "Average Size of Operational Holdings",
                "DHALQwned" => "Estimated Distribution of Households and Area of Land Owned by Category of Holdings",
                "HCCHoldings" => "Estimated Household Classification by Category of Holdings",
                _ => HeaderText(sheetName)
            };
        }

        private static string? GetAgricultureUnit(string sheetName, List<JObject> rows)
        {
            var unit = GetFirstNonEmpty(rows, "Unit");
            if (unit is string unitText && !string.IsNullOrWhiteSpace(unitText))
                return unitText;

            if (sheetName.Contains("Land Util", StringComparison.OrdinalIgnoreCase) ||
                sheetName.Contains("Irrigation", StringComparison.OrdinalIgnoreCase) ||
                sheetName.Contains("Tubewells", StringComparison.OrdinalIgnoreCase))
                return "In Hectares";

            if (sheetName.Contains("Crops", StringComparison.OrdinalIgnoreCase) ||
                sheetName.Contains("Spices", StringComparison.OrdinalIgnoreCase))
                return "Area in Hectare; Production in Tonne & Yield in Tonne/Hect.";

            if (sheetName.Contains("Fertiliser", StringComparison.OrdinalIgnoreCase))
                return "In Tonne";

            if (sheetName.Contains("Livestock", StringComparison.OrdinalIgnoreCase) ||
                sheetName.Contains("Poultry", StringComparison.OrdinalIgnoreCase) ||
                sheetName.Contains("Veterinary", StringComparison.OrdinalIgnoreCase) ||
                sheetName.Contains("Regulated Markets", StringComparison.OrdinalIgnoreCase))
                return "In Nos.";

            return null;
        }

        private string? BuildAgricultureChart(string sheetName, List<JObject> rows, States? state, District? district)
        {
            if (!sheetName.Contains("Land Util", StringComparison.OrdinalIgnoreCase) && !sheetName.Contains("LandUtil", StringComparison.OrdinalIgnoreCase))
                return BuildAgricultureMetricChart(sheetName, rows, state, district);

            var districtRow = rows.FirstOrDefault(x => Matches(RowValue(x, "District", "Districts", "State", "States"), district?.Name));
            if (districtRow == null)
                return null;

            var labels = new[] { "Fallow Land", "Net Area Sown", "Not Available", "Other Uncultivated" };
            var values = new[]
            {
                MetricValue.Parse(RowValue(districtRow, "Fallow Land - Total", "Fallow Land", "Fallow_Land")).Best ?? 0m,
                MetricValue.Parse(RowValue(districtRow, "Net Area Sown", "Net_Area_Sown")).Best ?? 0m,
                MetricValue.Parse(RowValue(districtRow, "Not Available for Cultivation - Total", "Not Available for Cultivation", "Not_Available_for_Cultivation")).Best ?? 0m,
                MetricValue.Parse(RowValue(districtRow, "Other Uncultivated Land Excluding Fallow Land - Total", "Other Uncultivated Land Excluding Fallow Land", "Other_Uncultivated_Land")).Best ?? 0m
            };

            if (values.All(x => x <= 0))
                return null;

            return RenderSvgGroupedBarChart(
                "Percentage of Land Utilisation",
                labels,
                new List<ChartData> { new("", "#5b9bd5", values) },
                230);
        }

        private static string? BuildAgricultureMetricChart(string sheetName, List<JObject> rows, States? state, District? district)
        {
            var districtRow = FindAgricultureGeoRow(rows, state?.Name, district?.Name);
            if (districtRow == null) return null;

            var items = BuildAgricultureHeaders(rows)
                .Where(x => !IsAgricultureIdentityColumn(x))
                .Select((x, index) => new
                {
                    Header = x,
                    Value = AgricultureNumericValue(districtRow, x),
                    Index = index
                })
                .Where(x => x.Value > 0)
                .OrderByDescending(x => x.Value)
                .Take(6)
                .OrderBy(x => x.Index)
                .ToList();
            if (items.Count < 2) return null;

            return RenderSvgGroupedBarChart(
                $"{GetAgricultureTitle(sheetName)} - {district?.Name ?? "District"}",
                items.Select(x => ShortAgricultureMetricChartLabel(CleanAgricultureMetricLabel(x.Header))).ToArray(),
                new List<ChartData> { new("", "#5b9bd5", items.Select(x => x.Value).ToArray()) },
                230);
        }

        private static string? BuildAgricultureCategoryChart(string sheetName, List<JObject> rows, string categoryField, string[] measures, States? state, District? district)
        {
            var measure = measures.FirstOrDefault(x => Matches(x, "Total"))
                ?? measures.FirstOrDefault(x => x.Contains("Production", StringComparison.OrdinalIgnoreCase))
                ?? measures.FirstOrDefault(x => x.Contains("Area", StringComparison.OrdinalIgnoreCase))
                ?? measures.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(measure)) return null;

            var items = rows
                .Where(x => Matches(RowValue(x, "States", "State"), state?.Name) && Matches(RowValue(x, "Districts", "District"), district?.Name))
                .Select(x => new
                {
                    Label = RowValue(x, categoryField) ?? "",
                    Value = AgricultureNumericValue(x, measure)
                })
                .Where(x => !string.IsNullOrWhiteSpace(x.Label) && !Matches(x.Label, "Total") && x.Value > 0)
                .Take(8)
                .ToList();
            if (items.Count < 2) return null;

            return RenderSvgGroupedBarChart(
                $"{HeaderText(measure)} by {HeaderText(categoryField)}",
                items.Select(x => ShortAgricultureChartLabel(x.Label)).ToArray(),
                new List<ChartData> { new("", "#70ad47", items.Select(x => x.Value).ToArray()) },
                210);
        }

        private static string? BuildAgricultureFertiliserChart(List<JObject> rows, States? state, District? district)
        {
            var row = FindAgricultureGeoRow(rows, state?.Name, district?.Name);
            if (row == null) return null;
            var labels = new[] { "Kharif", "Rabi", "Total" };
            var values = new[]
            {
                AgricultureNumericValue(row, "Kharif - Total"),
                AgricultureNumericValue(row, "Rabi - Total"),
                AgricultureNumericValue(row, "Total")
            };
            if (values.All(x => x <= 0)) return null;

            return RenderSvgGroupedBarChart(
                "Consumption of Fertilisers",
                labels,
                new List<ChartData> { new("", "#ed7d31", values) },
                200);
        }

        private static string ShortAgricultureChartLabel(string value)
        {
            return value
                .Replace("Operational Holdings", "Holdings", StringComparison.OrdinalIgnoreCase)
                .Replace("Households", "HH", StringComparison.OrdinalIgnoreCase)
                .Replace("Marginal", "Marg.", StringComparison.OrdinalIgnoreCase)
                .Replace("Semi-Medium", "Semi Med.", StringComparison.OrdinalIgnoreCase)
                .Replace("Medium", "Med.", StringComparison.OrdinalIgnoreCase);
        }

        private static string ShortAgricultureMetricChartLabel(string value)
        {
            var label = value
                .Replace("Gross Area Irrigated From - ", "", StringComparison.OrdinalIgnoreCase)
                .Replace("Gross Area Irrigated From ", "", StringComparison.OrdinalIgnoreCase)
                .Replace("Net Area Irrigated From - ", "Net ", StringComparison.OrdinalIgnoreCase)
                .Replace("Net Area Irrigated From ", "Net ", StringComparison.OrdinalIgnoreCase)
                .Replace("Area Irrigated From - ", "", StringComparison.OrdinalIgnoreCase)
                .Replace("Area Irrigated From ", "", StringComparison.OrdinalIgnoreCase)
                .Replace("Irrigated From - ", "", StringComparison.OrdinalIgnoreCase)
                .Replace("Irrigated From ", "", StringComparison.OrdinalIgnoreCase)
                .Replace("Government", "Govt", StringComparison.OrdinalIgnoreCase)
                .Replace("Canals", "Canal", StringComparison.OrdinalIgnoreCase)
                .Replace("Tubewells", "Tube Wells", StringComparison.OrdinalIgnoreCase)
                .Replace("Other Source", "Other Src", StringComparison.OrdinalIgnoreCase)
                .Replace("Other Uncultivated Land Excluding Fallow Land", "Other Uncultivated", StringComparison.OrdinalIgnoreCase)
                .Replace("Not Available for Cultivation", "Not Available", StringComparison.OrdinalIgnoreCase)
                .Trim();

            return label.Length <= 22 ? label : label[..22].Trim();
        }

    }
}
