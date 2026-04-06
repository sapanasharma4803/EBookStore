using ClosedXML.Excel;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace EBookStore.Web.Service
{
    public enum FactbookTemplate
    {
        Classic = 1,
        Compact = 2
    }

    public static class FactbookHtmlBuilder
    {
        // =====================================================
        // CONFIG
        // =====================================================
        private const string DefaultSvgPath = "/upload/state/uttarakhand.svg";

        private static readonly Dictionary<string, string> HeaderAliases =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["village"] = "Village",
                ["village name"] = "Village",
                ["district"] = "District",
                ["state"] = "State",
                ["population"] = "Population",
                ["electors"] = "Electors 2024",
                ["literacy"] = "Literacy Rate"
            };

        // =====================================================
        // ENTRY POINT
        // =====================================================
        public static async Task<string> GenerateHtmlAsync(
            string imageUrl,
            string excelUrlsCsv,
            string outputRoot,
            FactbookTemplate template
        )
        {
            var data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var raw in excelUrlsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var path = ResolveExcelPath(raw);
                ReadExcel(path, data);
            }

            // Village margins
            CalcVillageMargin(data, "2022");
            CalcVillageMargin(data, "2024");

            // PS analytics + swing + battleground
            ComputeAllPsAnalytics(data, "2022", "2024");

            // AC aggregation
            AggregatePsToAc(data, "2022");
            AggregatePsToAc(data, "2024");

            // SVGs
            var svgPath = data.TryGetValue("MapSvgPath", out var s) && !string.IsNullOrWhiteSpace(s)
                ? s
                : DefaultSvgPath;

            var svgHeatmap2024 = BuildSvgPsHeatmapExact(svgPath, data, "2024");
            var svgWinner2024 = BuildSvgPsWinnerColoringExact(svgPath, data, "2024");
            var svgBattleground2024 = BuildSvgBattlegroundOutlineExact(svgPath, data, "2024");

            string V(string k) => data.TryGetValue(k, out var v) && !string.IsNullOrWhiteSpace(v) ? v : "0";
            string S(string k) => data.TryGetValue(k, out var v) ? v ?? "" : "";

            // Image
            var imgPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", imageUrl.TrimStart('/'));
            var imgSrc = $"data:image/jpeg;base64,{Convert.ToBase64String(await File.ReadAllBytesAsync(imgPath))}";

            // Output
            var jobId = Guid.NewGuid().ToString("N");
            var outDir = Path.Combine(outputRoot, jobId);
            Directory.CreateDirectory(outDir);

            var html = template == FactbookTemplate.Compact
                ? BuildCompactHtml(imgSrc, V, S)
                : BuildClassicHtml(imgSrc, V, S, data, svgHeatmap2024, svgWinner2024, svgBattleground2024);

            await File.WriteAllTextAsync(Path.Combine(outDir, "index.html"), html, Encoding.UTF8);

            return $"/upload/factbook/html/{jobId}/index.html";
        }

        // =====================================================
        // PATH + EXCEL
        // =====================================================
        private static string ResolveExcelPath(string input)
        {
            input = Uri.UnescapeDataString(input.Trim().Trim('"', '\''));

            if (Path.IsPathRooted(input) && File.Exists(input))
                return input;

            if (Uri.TryCreate(input, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                throw new InvalidOperationException("Remote Excel URLs not supported.");

            var full = Path.Combine(
                Directory.GetCurrentDirectory(),
                "wwwroot",
                input.TrimStart('/').Replace('\\', '/')
            );

            if (!File.Exists(full))
                throw new FileNotFoundException($"Excel not found: {full}");

            return full;
        }

        private static void ReadExcel(string path, Dictionary<string, string> dict)
        {
            using var wb = new XLWorkbook(path);
            var ws = wb.Worksheet(1);

            bool isKv = true;
            for (int r = 1; r <= 10; r++)
                if (!string.IsNullOrWhiteSpace(ws.Cell(r, 3).GetString()))
                    isKv = false;

            if (isKv) ReadKeyValue(ws, dict);
            else ReadWide(ws, dict);
        }

        private static void ReadKeyValue(IXLWorksheet ws, Dictionary<string, string> dict)
        {
            foreach (var r in ws.RowsUsed())
            {
                var k = NormalizeKey(r.Cell(1).GetString());
                var v = r.Cell(2).GetString().Trim();
                if (!dict.ContainsKey(k) && !string.IsNullOrWhiteSpace(v))
                    dict[k] = v;
            }
        }

        private static void ReadWide(IXLWorksheet ws, Dictionary<string, string> dict)
        {
            var headers = ws.Row(1).CellsUsed().Select(c => c.GetString()).ToList();
            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            for (int c = 0; c < headers.Count; c++)
                row[headers[c]] = ws.Cell(2, c + 1).GetString().Trim();

            ExtractVillageElection(row, dict);
            ExtractPsElection(row, dict, "2022");
            ExtractPsElection(row, dict, "2024");
        }

        // =====================================================
        // VILLAGE
        // =====================================================
        private static void ExtractVillageElection(Dictionary<string, string> r, Dictionary<string, string> d)
        {
            foreach (var y in new[] { "2022", "2024" })
            {
                d[$"Election.{y}.Winner.Party"] = r.GetValueOrDefault($"Winner_Party_{y}", "");
                d[$"Election.{y}.Winner.Votes"] = r.GetValueOrDefault($"Winner_Votes_{y}", "0");
                d[$"Election.{y}.Winner.Percent"] = r.GetValueOrDefault($"Winner_Votes_pr_{y}", "0");

                d[$"Election.{y}.Runner.Party"] = r.GetValueOrDefault($"Runner_Party_{y}", "");
                d[$"Election.{y}.Runner.Votes"] = r.GetValueOrDefault($"Runner_Votes_{y}", "0");
                d[$"Election.{y}.Runner.Percent"] = r.GetValueOrDefault($"Runner_Votes_pr_{y}", "0");
            }
        }

        private static void CalcVillageMargin(Dictionary<string, string> d, string y)
        {
            d[$"Election.{y}.Margin.Votes"] =
                (ToInt(d, $"Election.{y}.Winner.Votes") - ToInt(d, $"Election.{y}.Runner.Votes")).ToString();

            d[$"Election.{y}.Margin.Percent"] =
                (ToDecimal(d, $"Election.{y}.Winner.Percent") - ToDecimal(d, $"Election.{y}.Runner.Percent"))
                .ToString("0.00");
        }

        // =====================================================
        // PS EXTRACTION + ANALYTICS
        // =====================================================
        private static void ExtractPsElection(Dictionary<string, string> r, Dictionary<string, string> d, string year)
        {
            var psList = r.Keys
                .Where(k => k.StartsWith("PS-", StringComparison.OrdinalIgnoreCase))
                .Select(k => k[..k.IndexOf('_')])
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x)
                .ToList();

            if (psList.Count == 0) return;

            d[$"PS.List.{year}"] = string.Join("|", psList);

            foreach (var ps in psList)
            {
                var parties = r.Keys
                    .Where(k => k.StartsWith(ps + "_", StringComparison.OrdinalIgnoreCase) &&
                                k.EndsWith("_" + year, StringComparison.OrdinalIgnoreCase))
                    .Select(k => k.Substring(ps.Length + 1).Split('_')[0])
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                d[$"PS.{year}.{ps}.Parties"] = string.Join("|", parties);

                foreach (var p in parties)
                {
                    d[$"PS.{year}.{ps}.Party.{p}.Votes"] = r.GetValueOrDefault($"{ps}_{p}_Votes_{year}", "0");
                    d[$"PS.{year}.{ps}.Party.{p}.Percent"] = r.GetValueOrDefault($"{ps}_{p}_Votes_pr_{year}", "0");
                }

                RankPs(d, year, ps, parties);
                ComputePsTotalVotes(d, year, ps);
            }
        }

        private static void RankPs(Dictionary<string, string> d, string year, string ps, IEnumerable<string> parties)
        {
            var ranked = parties.Select(p => new
            {
                Party = p,
                Votes = ToInt(d, $"PS.{year}.{ps}.Party.{p}.Votes"),
                Percent = ToDecimal(d, $"PS.{year}.{ps}.Party.{p}.Percent")
            }).OrderByDescending(x => x.Votes).ToList();

            if (ranked.Count < 2) return;

            d[$"PS.{year}.{ps}.Winner.Party"] = ranked[0].Party;
            d[$"PS.{year}.{ps}.Runner.Party"] = ranked[1].Party;
            d[$"PS.{year}.{ps}.Margin.Votes"] = (ranked[0].Votes - ranked[1].Votes).ToString();
            d[$"PS.{year}.{ps}.Margin.Percent"] = (ranked[0].Percent - ranked[1].Percent).ToString("0.00");
        }

        private static void ComputePsTotalVotes(Dictionary<string, string> d, string year, string ps)
        {
            var total = Get(d, $"PS.{year}.{ps}.Parties")
                .Split('|', StringSplitOptions.RemoveEmptyEntries)
                .Sum(p => ToInt(d, $"PS.{year}.{ps}.Party.{p}.Votes"));

            d[$"PS.{year}.{ps}.TotalVotes"] = total.ToString();
        }

        private static void ComputeAllPsAnalytics(Dictionary<string, string> d, string fromYear, string toYear)
        {
            if (!d.TryGetValue($"PS.List.{toYear}", out var raw)) return;

            foreach (var ps in raw.Split('|'))
            {
                var parties = Get(d, $"PS.{toYear}.{ps}.Parties").Split('|');

                foreach (var p in parties)
                {
                    var swing = ToDecimal(d, $"PS.{toYear}.{ps}.Party.{p}.Percent")
                              - ToDecimal(d, $"PS.{fromYear}.{ps}.Party.{p}.Percent");

                    d[$"PS.Swing.{ps}.{p}"] = swing.ToString("0.00");
                }

                var margin = ToDecimal(d, $"PS.{toYear}.{ps}.Margin.Percent");
                var winner = Get(d, $"PS.{toYear}.{ps}.Winner.Party");
                var winSwing = ToDecimal(d, $"PS.Swing.{ps}.{winner}");

                bool bg = margin <= 5 || Math.Abs(winSwing) >= 3;
                d[$"PS.{toYear}.{ps}.Tag"] = bg ? "Battleground" : "Safe";
            }
        }

        // =====================================================
        // AC AGGREGATION
        // =====================================================
        private static void AggregatePsToAc(Dictionary<string, string> d, string year)
        {
            if (!d.TryGetValue($"PS.List.{year}", out var raw)) return;

            var psList = raw.Split('|');
            var partySet = new HashSet<string>();

            foreach (var ps in psList)
                foreach (var p in Get(d, $"PS.{year}.{ps}.Parties").Split('|'))
                    partySet.Add(p);

            int totalVotes = 0;
            foreach (var p in partySet)
            {
                int sum = psList.Sum(ps => ToInt(d, $"PS.{year}.{ps}.Party.{p}.Votes"));
                d[$"AC.{year}.Party.{p}.Votes"] = sum.ToString();
                totalVotes += sum;
            }

            foreach (var p in partySet)
            {
                var pct = totalVotes > 0
                    ? ToInt(d, $"AC.{year}.Party.{p}.Votes") * 100m / totalVotes
                    : 0m;
                d[$"AC.{year}.Party.{p}.Percent"] = pct.ToString("0.00");
            }

            d[$"AC.{year}.TotalVotes"] = totalVotes.ToString();
        }

        // =====================================================
        // SVG (HEATMAP + WINNER + BATTLEGROUND)
        // =====================================================
        private static string BuildSvgPsHeatmapExact(
    string path,
    Dictionary<string, string> d,
    string y
)
        {
            var full = Path.Combine(
                Directory.GetCurrentDirectory(),
                "wwwroot",
                path.TrimStart('/')
            );

            if (!File.Exists(full))
                return "";

            var doc = XDocument.Load(full);

            if (!d.TryGetValue($"PS.List.{y}", out var psRaw) || string.IsNullOrWhiteSpace(psRaw))
                return doc.ToString();

            var psList = psRaw
                .Split('|', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim())
                .ToList();

            // Ensure totals exist
            foreach (var ps in psList)
            {
                if (!d.ContainsKey($"PS.{y}.{ps}.TotalVotes"))
                    return doc.ToString(); // fail safe
            }

            var totals = psList
                .Select(ps => ToInt(d, $"PS.{y}.{ps}.TotalVotes"))
                .ToList();

            if (totals.Count == 0)
                return doc.ToString();

            int min = totals.Min();
            int max = totals.Max();
            if (max == min) max = min + 1;

            // 🔥 NAMESPACE-AGNOSTIC SEARCH
            var allGroups = doc
                .Descendants()
                .Where(e => e.Name.LocalName == "g");

            foreach (var ps in psList)
            {
                // Exact id match ONLY
                var g = allGroups.FirstOrDefault(e =>
                    string.Equals(
                        (string?)e.Attribute("id")?.Value?.Trim(),
                        ps,
                        StringComparison.OrdinalIgnoreCase
                    ));

                if (g == null)
                    continue;

                // Find FIRST path anywhere inside this PS group
                var pathEl = g
                    .Descendants()
                    .FirstOrDefault(e => e.Name.LocalName == "path");

                if (pathEl == null)
                    continue;

                double t =
                    (ToInt(d, $"PS.{y}.{ps}.TotalVotes") - min) /
                    (double)(max - min);

                SetSvgFill(pathEl, HeatColor(t));
            }

            return doc.ToString();
        }

        private static string BuildSvgPsWinnerColoringExact(
    string path,
    Dictionary<string, string> d,
    string y
)
        {
            var full = Path.Combine(
                Directory.GetCurrentDirectory(),
                "wwwroot",
                path.TrimStart('/')
            );

            if (!File.Exists(full))
                return "";

            var doc = XDocument.Load(full);

            if (!d.TryGetValue($"PS.List.{y}", out var psRaw) || string.IsNullOrWhiteSpace(psRaw))
                return doc.ToString();

            var psList = psRaw
                .Split('|', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim())
                .ToList();

            // 🔥 Namespace-agnostic <g> lookup
            var allGroups = doc
                .Descendants()
                .Where(e => e.Name.LocalName == "g");

            foreach (var ps in psList)
            {
                var winner = Get(d, $"PS.{y}.{ps}.Winner.Party");
                if (string.IsNullOrWhiteSpace(winner))
                    continue;

                // EXACT ID MATCH ONLY
                var g = allGroups.FirstOrDefault(e =>
                    string.Equals(
                        (string?)e.Attribute("id")?.Value?.Trim(),
                        ps,
                        StringComparison.OrdinalIgnoreCase
                    ));

                if (g == null)
                    continue;

                // First path anywhere inside the PS group
                var pathEl = g
                    .Descendants()
                    .FirstOrDefault(e => e.Name.LocalName == "path");

                if (pathEl == null)
                    continue;

                SetSvgFill(pathEl, GetPartyColor(winner));
            }

            return doc.ToString();
        }

        private static string BuildSvgBattlegroundOutlineExact(
    string path,
    Dictionary<string, string> d,
    string y
)
        {
            var full = Path.Combine(
                Directory.GetCurrentDirectory(),
                "wwwroot",
                path.TrimStart('/')
            );

            if (!File.Exists(full))
                return "";

            var doc = XDocument.Load(full);

            if (!d.TryGetValue($"PS.List.{y}", out var psRaw) || string.IsNullOrWhiteSpace(psRaw))
                return doc.ToString();

            var psList = psRaw
                .Split('|', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim())
                .ToList();

            // Namespace-agnostic group search
            var allGroups = doc.Descendants().Where(e => e.Name.LocalName == "g");

            foreach (var ps in psList)
            {
                if (!string.Equals(Get(d, $"PS.{y}.{ps}.Tag"), "Battleground", StringComparison.OrdinalIgnoreCase))
                    continue;

                // Exact ID match ONLY
                var g = allGroups.FirstOrDefault(e =>
                    string.Equals(
                        (string?)e.Attribute("id")?.Value?.Trim(),
                        ps,
                        StringComparison.OrdinalIgnoreCase
                    ));

                if (g == null)
                    continue;

                // First path anywhere inside this group
                var pathEl = g.Descendants().FirstOrDefault(e => e.Name.LocalName == "path");
                if (pathEl == null)
                    continue;

                SetSvgStroke(pathEl, "#000000", 4);
            }

            return doc.ToString();
        }

        // =====================================================
        // SVG HELPERS
        // =====================================================
        private static void SetSvgFill(XElement el, string fill)
        {
            var style = el.Attribute("style")?.Value ?? "";

            // Remove any existing fill
            style = Regex.Replace(
                style,
                @"fill\s*:\s*[^;]+;?",
                "",
                RegexOptions.IgnoreCase
            );

            style = style.Trim().TrimEnd(';');
            if (!string.IsNullOrWhiteSpace(style))
                style += ";";

            style += $"fill:{fill};";

            el.SetAttributeValue("style", style);
        }

        private static void SetSvgStroke(XElement el, string strokeHex, int width)
        {
            var style = el.Attribute("style")?.Value ?? "";

            // Remove any existing stroke and stroke-width
            style = Regex.Replace(style, @"stroke\s*:\s*[^;]+;?", "", RegexOptions.IgnoreCase);
            style = Regex.Replace(style, @"stroke-width\s*:\s*[^;]+;?", "", RegexOptions.IgnoreCase);

            style = style.Trim().TrimEnd(';');
            if (!string.IsNullOrWhiteSpace(style))
                style += ";";

            style += $"stroke:{strokeHex};stroke-width:{width};";

            el.SetAttributeValue("style", style);

            // Also set explicit attributes (some SVGs prefer attrs over style)
            el.SetAttributeValue("stroke", strokeHex);
            el.SetAttributeValue("stroke-width", width.ToString(CultureInfo.InvariantCulture));
        }


        private static string HeatColor(double x)
        {
            int r = 255;
            int g = (int)(240 - 160 * x);
            int b = (int)(240 - 160 * x);
            return $"#{r:X2}{g:X2}{b:X2}";
        }

        // =====================================================
        // HTML
        // =====================================================
        private static string BuildClassicHtml(
            string img,
            Func<string, string> V,
            Func<string, string> S,
            Dictionary<string, string> d,
            string svgHeat,
            string svgWinner,
            string svgBg
        )
        {
            var sb = new StringBuilder();

            sb.AppendLine("<!DOCTYPE html><html><head>");
            sb.AppendLine("<script src='https://cdn.jsdelivr.net/npm/chart.js'></script>");
            sb.AppendLine("<style>");
            sb.AppendLine("body{font-family:Arial;font-size:11px}");
            sb.AppendLine(".section{border:1px solid #000;margin-bottom:8px}");
            sb.AppendLine(".section-title{background:#0b84c6;color:#fff;padding:6px;font-weight:bold}");
            sb.AppendLine("</style></head><body>");

            sb.AppendLine($"<img src='{img}' style='max-height:120px'><h2>{S("Village")}</h2>");

            sb.AppendLine("<div class='section-title'>Maps</div>");
            sb.AppendLine(svgHeat);
            sb.AppendLine(svgWinner);
            sb.AppendLine(svgBg);

            sb.AppendLine("</body></html>");
            return sb.ToString();
        }

        private static string BuildCompactHtml(string img, Func<string, string> V, Func<string, string> S) =>
            $"<html><body><img src='{img}'/><b>{S("Village")}</b></body></html>";

        // =====================================================
        // HELPERS
        // =====================================================
        private static int ToInt(Dictionary<string, string> d, string k) =>
            d.TryGetValue(k, out var v) && int.TryParse(v, out var n) ? n : 0;

        private static decimal ToDecimal(Dictionary<string, string> d, string k) =>
            d.TryGetValue(k, out var v) && decimal.TryParse(v, out var n) ? n : 0;

        private static string Get(Dictionary<string, string> d, string k) =>
            d.TryGetValue(k, out var v) ? v ?? "" : "";

        private static string NormalizeKey(string raw)
        {
            raw = raw.Trim().ToLowerInvariant();
            return HeaderAliases.TryGetValue(raw, out var a)
                ? a
                : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(raw);
        }

        private static string GetPartyColor(string p) => p.ToUpper() switch
        {
            "BJP" => "#ff9933",
            "INC" => "#1e90ff",
            "BSP" => "#0055aa",
            "AAP" => "#2ecc71",
            "NOTA" => "#999999",
            _ => "#888888"
        };
    }
}
