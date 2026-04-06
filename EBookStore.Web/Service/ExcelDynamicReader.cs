using ClosedXML.Excel;

namespace EBookStore.Web.Service
{
    public static class ExcelDynamicReader
    {
        /// <summary>
        /// Reads any Excel into dynamic rows (Dictionary per row) using the first non-empty row as header.
        /// Works with unknown formats. Returns sheetName, headers and rows.
        /// </summary>
        public static object ReadExcelToDynamic(string filePath, string? sheetName = null, int? headerRowIndex = null)
        {
            using var wb = new XLWorkbook(filePath);
            var ws = !string.IsNullOrWhiteSpace(sheetName)
                ? wb.Worksheet(sheetName)
                : wb.Worksheets.First();

            // Find used range safely
            var used = ws.RangeUsed();
            if (used == null)
                return new { sheet = ws.Name, headers = Array.Empty<string>(), rows = Array.Empty<Dictionary<string, object?>>() };

            int firstRow = used.FirstRow().RowNumber();
            int lastRow = used.LastRow().RowNumber();
            int firstCol = used.FirstColumn().ColumnNumber();
            int lastCol = used.LastColumn().ColumnNumber();

            // Decide header row
            int headerRow = headerRowIndex ?? FindHeaderRow(ws, firstRow, lastRow, firstCol, lastCol);

            // Build headers
            var headers = new List<string>();
            var headerMap = new Dictionary<int, string>(); // col -> header

            for (int c = firstCol; c <= lastCol; c++)
            {
                var raw = ws.Cell(headerRow, c).GetString().Trim();

                // If empty header, generate fallback
                var header = string.IsNullOrWhiteSpace(raw) ? $"Column{c - firstCol + 1}" : raw;

                // Ensure unique headers
                header = MakeUnique(headers, header);

                headers.Add(header);
                headerMap[c] = header;
            }

            // Build rows
            var rows = new List<Dictionary<string, object?>>();
            for (int r = headerRow + 1; r <= lastRow; r++)
            {
                var rowDict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                bool anyValue = false;

                for (int c = firstCol; c <= lastCol; c++)
                {
                    var key = headerMap[c];
                    var cell = ws.Cell(r, c);

                    object? value = GetCellValue(cell);
                    if (value != null && value.ToString() != "")
                        anyValue = true;

                    rowDict[key] = value;
                }

                // Skip fully empty rows
                if (anyValue)
                    rows.Add(rowDict);
            }

            return new
            {
                sheet = ws.Name,
                headers,
                rows,
                meta = new
                {
                    headerRow,
                    rowCount = rows.Count,
                    colCount = headers.Count
                }
            };
        }

        private static int FindHeaderRow(IXLWorksheet ws, int firstRow, int lastRow, int firstCol, int lastCol)
        {
            // Heuristic: pick the first row that has >=2 non-empty cells
            for (int r = firstRow; r <= Math.Min(lastRow, firstRow + 30); r++)
            {
                int nonEmpty = 0;
                for (int c = firstCol; c <= lastCol; c++)
                {
                    if (!ws.Cell(r, c).IsEmpty())
                        nonEmpty++;
                }
                if (nonEmpty >= 2) return r;
            }
            return firstRow;
        }

        private static string MakeUnique(List<string> existing, string name)
        {
            if (!existing.Contains(name, StringComparer.OrdinalIgnoreCase))
                return name;

            int i = 2;
            while (existing.Contains($"{name}_{i}", StringComparer.OrdinalIgnoreCase))
                i++;

            return $"{name}_{i}";
        }

        private static object? GetCellValue(IXLCell cell)
        {
            if (cell.IsEmpty()) return null;

            // Prefer typed values
            if (cell.DataType == XLDataType.Number)
            {
                // If it's actually an integer, return long
                var d = cell.GetDouble();
                if (Math.Abs(d - Math.Round(d)) < 0.0000001) return (long)Math.Round(d);
                return d;
            }
            if (cell.DataType == XLDataType.Boolean) return cell.GetBoolean();
            if (cell.DataType == XLDataType.DateTime) return cell.GetDateTime().ToString("yyyy-MM-dd HH:mm:ss");
            if (cell.DataType == XLDataType.TimeSpan) return cell.GetTimeSpan().ToString();

            // fallback
            var s = cell.GetFormattedString()?.Trim();
            return string.IsNullOrWhiteSpace(s) ? null : s;
        }
    }
}
