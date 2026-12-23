using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ClosedXML.Excel;
using BarcodePrint.Services;

namespace BarcodePrint.Model.Addons.ScanPrint
{
    public sealed class ScanLookupEngine
    {
        private readonly List<string> _headers = new List<string>();
        private readonly List<Dictionary<string, string>> _rows = new List<Dictionary<string, string>>();
        private readonly Dictionary<string, Dictionary<string, string>> _lookupIndex =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _printedCodesToday = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private string _lastPrintedCode = "";

        public IReadOnlyList<string> Headers => _headers;
        public int RowCount => _rows.Count;
        public bool IsLoaded => _headers.Count > 0;
        public string ActiveMatchColumn { get; private set; } = "";

        public bool LoadFile(string filePath, out string errorMessage)
        {
            errorMessage = "";
            _headers.Clear();
            _rows.Clear();
            _lookupIndex.Clear();

            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                errorMessage = "File not found.";
                return false;
            }

            try
            {
                string ext = Path.GetExtension(filePath)?.ToLowerInvariant() ?? "";
                if (ext == ".csv")
                {
                    LoadCsv(filePath);
                }
                else
                {
                    LoadXlsx(filePath);
                }

                if (_headers.Count == 0)
                {
                    errorMessage = "No column headers found in Row 1.";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        private void LoadXlsx(string filePath)
        {
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var wb = new XLWorkbook(fs))
            {
                var ws = wb.Worksheets.FirstOrDefault();
                if (ws == null) return;

                var range = ws.RangeUsed();
                if (range == null) return;

                int firstRow = range.FirstRow().RowNumber();
                int lastRow = range.LastRow().RowNumber();
                int firstCol = range.FirstColumn().ColumnNumber();
                int lastCol = range.LastColumn().ColumnNumber();

                var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int c = firstCol; c <= lastCol; c++)
                {
                    string h = ws.Cell(firstRow, c).GetFormattedString()?.Trim() ?? "";
                    if (string.IsNullOrWhiteSpace(h)) h = $"Column{c - firstCol + 1}";
                    string uniqueH = h;
                    int dup = 2;
                    while (usedNames.Contains(uniqueH))
                    {
                        uniqueH = $"{h}_{dup++}";
                    }
                    usedNames.Add(uniqueH);
                    _headers.Add(uniqueH);
                }

                for (int r = firstRow + 1; r <= lastRow; r++)
                {
                    var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    bool anyNonEmpty = false;
                    for (int c = firstCol; c <= lastCol; c++)
                    {
                        string val = ws.Cell(r, c).GetFormattedString()?.Trim() ?? "";
                        if (!string.IsNullOrEmpty(val)) anyNonEmpty = true;
                        dict[_headers[c - firstCol]] = val;
                    }
                    if (anyNonEmpty)
                    {
                        _rows.Add(dict);
                    }
                }
            }
        }

        private void LoadCsv(string filePath)
        {
            byte[] bytes = File.ReadAllBytes(filePath);
            string text;
            try
            {
                text = new UTF8Encoding(false, true).GetString(bytes);
            }
            catch
            {
                text = Encoding.Default.GetString(bytes);
            }

            var lines = text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0) return;

            var hdrs = ParseCsvLine(lines[0]);
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < hdrs.Count; i++)
            {
                string h = string.IsNullOrWhiteSpace(hdrs[i]) ? $"Column{i + 1}" : hdrs[i].Trim();
                string uniqueH = h;
                int dup = 2;
                while (usedNames.Contains(uniqueH)) uniqueH = $"{h}_{dup++}";
                usedNames.Add(uniqueH);
                _headers.Add(uniqueH);
            }

            for (int li = 1; li < lines.Length; li++)
            {
                var fields = ParseCsvLine(lines[li]);
                var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                bool any = false;
                for (int c = 0; c < _headers.Count; c++)
                {
                    string val = c < fields.Count ? (fields[c]?.Trim() ?? "") : "";
                    if (!string.IsNullOrEmpty(val)) any = true;
                    dict[_headers[c]] = val;
                }
                if (any) _rows.Add(dict);
            }
        }

        private static List<string> ParseCsvLine(string line)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(line)) return result;
            var sb = new StringBuilder();
            bool inQuotes = false;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                if (ch == '"')
                {
                    if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                    {
                        sb.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = !inQuotes;
                    }
                }
                else if (ch == ',' && !inQuotes)
                {
                    result.Add(sb.ToString());
                    sb.Clear();
                }
                else
                {
                    sb.Append(ch);
                }
            }
            result.Add(sb.ToString());
            return result;
        }

        public void ClearFile()
        {
            _headers.Clear();
            _rows.Clear();
            _lookupIndex.Clear();
            ActiveMatchColumn = "";
        }

        public void RebuildIndex(string matchColumnName)
        {
            _lookupIndex.Clear();
            ActiveMatchColumn = matchColumnName ?? "";
            if (string.IsNullOrWhiteSpace(matchColumnName)) return;

            foreach (var row in _rows)
            {
                if (row.TryGetValue(matchColumnName, out string keyVal) && !string.IsNullOrWhiteSpace(keyVal))
                {
                    string normKey = NormalizeCode(keyVal);
                    if (!_lookupIndex.ContainsKey(normKey))
                    {
                        _lookupIndex[normKey] = row;
                    }
                }
            }
        }

        public Dictionary<string, string> Lookup(string scannedCode)
        {
            if (string.IsNullOrWhiteSpace(scannedCode)) return null;
            string key = NormalizeCode(scannedCode);
            return _lookupIndex.TryGetValue(key, out var row) ? row : null;
        }

        public Dictionary<string, string> GetFirstSampleRow()
        {
            return _rows.FirstOrDefault();
        }

        public bool IsDuplicate(string scannedCode)
        {
            if (string.IsNullOrWhiteSpace(scannedCode)) return false;
            string norm = NormalizeCode(scannedCode);
            return string.Equals(_lastPrintedCode, norm, StringComparison.OrdinalIgnoreCase) ||
                   _printedCodesToday.Contains(norm);
        }

        public void MarkPrinted(string scannedCode)
        {
            if (string.IsNullOrWhiteSpace(scannedCode)) return;
            string norm = NormalizeCode(scannedCode);
            _lastPrintedCode = norm;
            _printedCodesToday.Add(norm);
        }

        public void ClearDuplicateTracker()
        {
            _lastPrintedCode = "";
            _printedCodesToday.Clear();
        }

        public static string NormalizeCode(string code)
        {
            return (code ?? "").Trim();
        }

        public static void AutoPickColumns(ScanPrintConfig cfg, IReadOnlyList<string> headers)
        {
            if (cfg == null || headers == null || headers.Count == 0) return;

            string FindByKeywords(params string[] keywords)
            {
                foreach (var kw in keywords)
                {
                    var match = headers.FirstOrDefault(h =>
                        !string.IsNullOrEmpty(h) &&
                        h.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (!string.IsNullOrEmpty(match)) return match;
                }
                return null;
            }

            if (string.IsNullOrWhiteSpace(cfg.MatchColumnName) || !headers.Contains(cfg.MatchColumnName))
            {
                cfg.MatchColumnName = FindByKeywords("바코드", "barcode", "품목코드", "상품코드", "제품코드", "sku", "code")
                    ?? headers[0];
            }

            if (string.IsNullOrWhiteSpace(cfg.TitleColumnName) || !headers.Contains(cfg.TitleColumnName))
            {
                cfg.TitleColumnName = FindByKeywords("품목명", "상품명", "제품명", "품명", "product", "itemname", "name")
                    ?? (headers.Count > 1 ? headers[1] : headers[0]);
            }

            if (string.IsNullOrWhiteSpace(cfg.SubColumnName) || !headers.Contains(cfg.SubColumnName))
            {
                cfg.SubColumnName = FindByKeywords("규격명", "규격", "spec", "적요", "비고", "note", "desc")
                    ?? "";
            }

            if (string.IsNullOrWhiteSpace(cfg.PriceColumnName) || !headers.Contains(cfg.PriceColumnName))
            {
                cfg.PriceColumnName = FindByKeywords("판매가", "소비자가", "단가", "공급가액", "가격", "price", "amount")
                    ?? "";
            }
        }

        public static bool ExportHistoryToExcel(string filePath, IEnumerable<ScanHistoryItem> items, out string errorMessage)
        {
            errorMessage = "";
            try
            {
                var loc = LocalizationService.Instance;
                using (var wb = new XLWorkbook())
                {
                    var ws = wb.Worksheets.Add("ScanPrintHistory");
                    ws.Cell(1, 1).Value = loc["ScanPrintColTime"];
                    ws.Cell(1, 2).Value = loc["ScanPrintColCode"];
                    ws.Cell(1, 3).Value = loc["ScanPrintColProduct"];
                    ws.Cell(1, 4).Value = loc["ScanPrintColCopies"];
                    ws.Cell(1, 5).Value = loc["ScanPrintColStatus"];

                    var hdr = ws.Range(1, 1, 1, 5);
                    hdr.Style.Font.Bold = true;
                    hdr.Style.Fill.BackgroundColor = XLColor.FromHtml("#5B21B6");
                    hdr.Style.Font.FontColor = XLColor.White;

                    int r = 2;
                    foreach (var item in items)
                    {
                        ws.Cell(r, 1).Value = item.TimeText ?? "";
                        ws.Cell(r, 2).Value = item.ScannedCode ?? "";
                        ws.Cell(r, 3).Value = item.MatchedTitle ?? "";
                        ws.Cell(r, 4).Value = item.Copies;
                        ws.Cell(r, 5).Value = item.StatusText ?? "";
                        r++;
                    }

                    ws.Columns().AdjustToContents();
                    wb.SaveAs(filePath);
                }
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }
    }
}
