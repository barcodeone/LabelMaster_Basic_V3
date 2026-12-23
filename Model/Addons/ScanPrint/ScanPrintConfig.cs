using System;
using System.Collections.Generic;
using System.IO;
using BarcodePrint.Model;
using Argon;

namespace BarcodePrint.Model.Addons.ScanPrint
{
    public enum ScanPrintMode
    {
        CopyBarcode = 0,
        ExcelLookup = 1
    }

    public sealed class ScanPaperPreset
    {
        public string Name { get; set; } = "";
        public double WidthMm { get; set; } = 50.0;
        public double HeightMm { get; set; } = 30.0;
    }

    public sealed class ScanPrintConfig
    {
        public ScanPrintMode Mode { get; set; } = ScanPrintMode.CopyBarcode;
        public string SelectedPrinterName { get; set; } = "";
        public double PaperWidthMm { get; set; } = 50.0;
        public double PaperHeightMm { get; set; } = 30.0;
        public List<ScanPaperPreset> PaperPresets { get; set; } = new List<ScanPaperPreset>();
        public string BarcodeType { get; set; } = "CODE128";
        public int BarcodeScalePercent { get; set; } = 85;
        public int BarcodeWidthPercent { get; set; } = 85;
        public int BarcodeHeightPercent { get; set; } = 65;
        public double BarcodeTextSizePt { get; set; } = 10.0;
        public int Copies { get; set; } = 1;
        public string HeaderText { get; set; } = "";
        public bool ShowHumanReadableText { get; set; } = true;

        public string LookupLayoutPreset { get; set; } = "Standard";
        public bool UseCustomLbmTemplate { get; set; } = false;
        public string CustomLbmTemplatePath { get; set; } = "";
        public List<string> SavedLbmTemplatePaths { get; set; } = new List<string>();

        public bool AutoPrintOnScan { get; set; } = true;
        public bool AutoFocusLock { get; set; } = true;
        public bool WarnOnDuplicate { get; set; } = true;
        public bool PlaySound { get; set; } = true;

        public string ExcelFilePath { get; set; } = "";
        public string MatchColumnName { get; set; } = "";
        public string TitleColumnName { get; set; } = "";
        public string SubColumnName { get; set; } = "";
        public string PriceColumnName { get; set; } = "";
        public bool FallbackCopyWhenNotFound { get; set; } = false;

        public string LastStatsDate { get; set; } = "";
        public int TodayPrintCount { get; set; } = 0;

        private static string ConfigPath => Path.Combine(AppDataPathHelper.WritableInfoDirectory, "scan_print_config.json");
        public static string DefaultCustomTemplatePath => Path.Combine(AppDataPathHelper.WritableInfoDirectory, "ScanPrintTemplates", "scan_lookup_template.lbm");

        public static ScanPrintConfig Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    string json = File.ReadAllText(ConfigPath);
                    var cfg = JsonConvert.DeserializeObject<ScanPrintConfig>(json);
                    if (cfg != null)
                    {
                        cfg.Sanitize();
                        return cfg;
                    }
                }
            }
            catch { }

            var def = new ScanPrintConfig();
            def.Sanitize();
            return def;
        }

        public void Save()
        {
            try
            {
                Sanitize();
                Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath));
                File.WriteAllText(ConfigPath, JsonConvert.SerializeObject(this, Formatting.Indented));
            }
            catch { }
        }

        private void Sanitize()
        {
            if (PaperWidthMm < 10 || PaperWidthMm > 300) PaperWidthMm = 50.0;
            if (PaperHeightMm < 10 || PaperHeightMm > 500) PaperHeightMm = 30.0;
            if (BarcodeScalePercent <= 0) BarcodeScalePercent = 85;
            BarcodeScalePercent = Math.Max(40, Math.Min(100, BarcodeScalePercent));
            if (BarcodeWidthPercent <= 0) BarcodeWidthPercent = BarcodeScalePercent > 0 ? BarcodeScalePercent : 85;
            BarcodeWidthPercent = Math.Max(30, Math.Min(100, BarcodeWidthPercent));
            if (BarcodeHeightPercent <= 0) BarcodeHeightPercent = 65;
            BarcodeHeightPercent = Math.Max(20, Math.Min(100, BarcodeHeightPercent));
            if (BarcodeTextSizePt <= 0) BarcodeTextSizePt = 10.0;
            BarcodeTextSizePt = Math.Max(6.0, Math.Min(28.0, BarcodeTextSizePt));
            if (PaperPresets == null || PaperPresets.Count == 0)
            {
                PaperPresets = new List<ScanPaperPreset>
                {
                    new ScanPaperPreset { Name = "50×30", WidthMm = 50, HeightMm = 30 },
                    new ScanPaperPreset { Name = "60×40", WidthMm = 60, HeightMm = 40 },
                    new ScanPaperPreset { Name = "80×50", WidthMm = 80, HeightMm = 50 },
                    new ScanPaperPreset { Name = "100×100", WidthMm = 100, HeightMm = 100 }
                };
            }
            if (Copies < 1 || Copies > 999) Copies = 1;
            if (string.IsNullOrWhiteSpace(BarcodeType)) BarcodeType = "CODE128";
            if (!string.Equals(LookupLayoutPreset, "Standard", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(LookupLayoutPreset, "Compact", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(LookupLayoutPreset, "QrDetail", StringComparison.OrdinalIgnoreCase))
            {
                LookupLayoutPreset = "Standard";
            }
            if (SavedLbmTemplatePaths == null)
            {
                SavedLbmTemplatePaths = new List<string>();
            }
            else
            {
                var dedup = new List<string>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in SavedLbmTemplatePaths)
                {
                    if (!string.IsNullOrWhiteSpace(p) && seen.Add(p.Trim()))
                    {
                        dedup.Add(p.Trim());
                    }
                }
                SavedLbmTemplatePaths = dedup;
            }
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            if (!string.Equals(LastStatsDate, today, StringComparison.Ordinal))
            {
                LastStatsDate = today;
                TodayPrintCount = 0;
            }
        }
    }

    public sealed class ScanHistoryItem
    {
        public string TimeText { get; set; } = "";
        public string ScannedCode { get; set; } = "";
        public string MatchedTitle { get; set; } = "";
        public int Copies { get; set; } = 1;
        public string StatusText { get; set; } = "";
        public bool IsSuccess { get; set; } = true;
        public bool IsDuplicate { get; set; } = false;
        public Dictionary<string, string> RowData { get; set; }
    }
}
