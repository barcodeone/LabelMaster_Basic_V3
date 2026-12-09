using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using Argon;

namespace BarcodePrint.Model.Addons.Splitter
{
    public enum TextOverlayMode
    {
        None = 0,
        ExpiryDate = 1,
        SerialNumber = 2,
        CustomText = 3
    }

    public enum TextOverlayPosition
    {
        TopCenter = 0,
        BottomCenter = 1,
        BottomLeft = 2
    }

    public sealed class TextOverlayConfig
    {
        public bool IsEnabled { get; set; } = false;
        public string TemplateText { get; set; } = "";
        public TextOverlayMode Mode { get; set; } = TextOverlayMode.None;
        public bool IncludeItemIndex { get; set; } = false;
        public string FontFamilyName { get; set; } = BarcodePrint.Services.LocalizationService.Instance.DefaultUiFontName;
        public double FontSize { get; set; } = 12.0;
        public TextOverlayPosition Position { get; set; } = TextOverlayPosition.BottomCenter;
        public double OffsetXMm { get; set; } = 0.0;
        public double OffsetYMm { get; set; } = 1.5;

        public string ResolveText(int index, int total)
        {
            if (!IsEnabled) return "";
            string result = (TemplateText ?? "").Trim();

            if (Mode == TextOverlayMode.SerialNumber && string.IsNullOrEmpty(result))
            {
                return $"{index + 1}/{total}";
            }

            if (IncludeItemIndex)
            {
                string numStr = $"{index + 1}/{total}";
                return string.IsNullOrEmpty(result) ? numStr : $"{result}  ({numStr})";
            }

            return result;
        }
    }

    /// <summary>
    /// PDF 다중 바코드 그리드 분할 및 여백 설정 모델 (Mac Barcode_Split GridSplitConfig 1:1 호환)
    /// </summary>
    public sealed class GridSplitConfig
    {
        private int _columns = 4;
        private int _rows = 10;

        public string PresetName { get; set; } = "40칸 (4×10)";

        public int Columns
        {
            get => _columns;
            set
            {
                int safe = Math.Max(1, Math.Min(12, value));
                if (_columns != safe)
                {
                    _columns = safe;
                    ResetUniformColumnSplits();
                }
            }
        }

        public int Rows
        {
            get => _rows;
            set
            {
                int safe = Math.Max(1, Math.Min(20, value));
                if (_rows != safe)
                {
                    _rows = safe;
                    ResetUniformRowSplits();
                }
            }
        }

        public double TopMarginRatio { get; set; } = 0.035;
        public double BottomMarginRatio { get; set; } = 0.035;
        public double LeftMarginRatio { get; set; } = 0.025;
        public double RightMarginRatio { get; set; } = 0.025;

        public List<double> ColSplits { get; set; } = new List<double>();
        public List<double> RowSplits { get; set; } = new List<double>();

        /// <summary>
        /// 개별 셀(row_col)의 정규화 영역 (0.0~1.0)
        /// </summary>
        public Dictionary<string, RectangleF> CustomCellRects { get; set; } = new Dictionary<string, RectangleF>();

        public double CellPaddingRatio { get; set; } = 0.002;
        public bool SkipBlankCells { get; set; } = true;
        public bool AutoTrimLabelWhitespace { get; set; } = true;
        public bool SmartCenterText { get; set; } = true;

        public int PrintCopies { get; set; } = 1;
        public double OutputPaperWidthMm { get; set; } = 50.0;
        public double OutputPaperHeightMm { get; set; } = 30.0;
        public double BarcodeZoomScale { get; set; } = 1.0;
        public double LabelContentOffsetX { get; set; } = 0.0;
        public double LabelContentOffsetY { get; set; } = 0.0;

        public TextOverlayConfig TextOverlay { get; set; } = new TextOverlayConfig();

        public GridSplitConfig()
        {
            ResetUniformColumnSplits();
            ResetUniformRowSplits();
        }

        public void ResetUniformColumnSplits()
        {
            ColSplits = new List<double>();
            for (int c = 1; c < _columns; c++)
            {
                ColSplits.Add((double)c / _columns);
            }
            CustomCellRects.Clear();
        }

        public void ResetUniformRowSplits()
        {
            RowSplits = new List<double>();
            for (int r = 1; r < _rows; r++)
            {
                RowSplits.Add((double)r / _rows);
            }
            CustomCellRects.Clear();
        }

        public void ResetAllCustomAdjustments()
        {
            ResetUniformColumnSplits();
            ResetUniformRowSplits();
            CustomCellRects.Clear();
        }

        public List<double> ResolvedColBoundaries
        {
            get
            {
                var list = new List<double> { 0.0 };
                if (ColSplits != null && ColSplits.Count == _columns - 1)
                {
                    list.AddRange(ColSplits);
                }
                else
                {
                    for (int c = 1; c < _columns; c++) list.Add((double)c / _columns);
                }
                list.Add(1.0);
                return list;
            }
        }

        public List<double> ResolvedRowBoundaries
        {
            get
            {
                var list = new List<double> { 0.0 };
                if (RowSplits != null && RowSplits.Count == _rows - 1)
                {
                    list.AddRange(RowSplits);
                }
                else
                {
                    for (int r = 1; r < _rows; r++) list.Add((double)r / _rows);
                }
                list.Add(1.0);
                return list;
            }
        }

        public RectangleF NormalizedContentRect
        {
            get
            {
                double l = Math.Max(0.0, Math.Min(0.45, LeftMarginRatio));
                double r = Math.Max(0.0, Math.Min(0.45, RightMarginRatio));
                double t = Math.Max(0.0, Math.Min(0.45, TopMarginRatio));
                double b = Math.Max(0.0, Math.Min(0.45, BottomMarginRatio));
                double w = Math.Max(0.1, 1.0 - l - r);
                double h = Math.Max(0.1, 1.0 - t - b);
                return new RectangleF((float)l, (float)t, (float)w, (float)h);
            }
        }

        public RectangleF DefaultGridCellRect(int row, int col)
        {
            var total = NormalizedContentRect;
            var cBounds = ResolvedColBoundaries;
            var rBounds = ResolvedRowBoundaries;

            int safeCol = Math.Max(0, Math.Min(cBounds.Count - 2, col));
            int safeRow = Math.Max(0, Math.Min(rBounds.Count - 2, row));

            double x0 = cBounds[safeCol];
            double x1 = cBounds[safeCol + 1];
            double y0 = rBounds[safeRow];
            double y1 = rBounds[safeRow + 1];

            double rawX = total.Left + x0 * total.Width;
            double rawY = total.Top + y0 * total.Height;
            double cellW = Math.Max(0.01, (x1 - x0) * total.Width);
            double cellH = Math.Max(0.01, (y1 - y0) * total.Height);

            double padX = cellW * CellPaddingRatio;
            double padY = cellH * CellPaddingRatio;

            return new RectangleF(
                (float)Math.Max(0.0, rawX + padX),
                (float)Math.Max(0.0, rawY + padY),
                (float)Math.Max(0.01, cellW - padX * 2.0),
                (float)Math.Max(0.01, cellH - padY * 2.0));
        }

        public RectangleF NormalizedCellRect(int row, int col)
        {
            string key = $"{row}_{col}";
            if (CustomCellRects.TryGetValue(key, out RectangleF custom))
            {
                return custom;
            }
            return DefaultGridCellRect(row, col);
        }
    }

    public sealed class CroppedBarcodeItem
    {
        public int GlobalIndex { get; set; }
        public string SourcePdfPath { get; set; }
        public int SourcePageIndex { get; set; }
        public int RowIndex { get; set; }
        public int ColIndex { get; set; }
        public RectangleF NormalizedRect { get; set; }
        public bool IsBlank { get; set; }
        public bool IsSelected { get; set; } = true;
        public Bitmap CustomImage { get; set; }
        public string CustomTitle { get; set; }
        public string BarcodeValue { get; set; }

        public string DisplayTitle
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(CustomTitle)) return CustomTitle;
                if (SourcePageIndex < 0) return $"#{GlobalIndex + 1}";
                return string.Format(
                    BarcodePrint.Services.LocalizationService.Instance["SplitCellPosFmt"],
                    SourcePageIndex + 1, RowIndex + 1, ColIndex + 1);
            }
        }
    }

    public sealed class UserGridPreset
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "";
        public int Cols { get; set; } = 4;
        public int Rows { get; set; } = 10;
        public double PaperWidthMm { get; set; } = 50.0;
        public double PaperHeightMm { get; set; } = 30.0;
        public double TopMargin { get; set; } = 0.035;
        public double BottomMargin { get; set; } = 0.035;
        public double LeftMargin { get; set; } = 0.025;
        public double RightMargin { get; set; } = 0.025;
        public bool IsDefault { get; set; } = false;

        public override string ToString() => Name;

        private static string PresetsFilePath =>
            Path.Combine(AppDataPathHelper.WritableInfoDirectory, "splitter_grid_presets.json");

        public static List<UserGridPreset> DefaultPresets
        {
            get
            {
                var loc = BarcodePrint.Services.LocalizationService.Instance;
                string u = loc["SplitPresetUnit"];
                string sSmall = loc["SplitTagSmall"];
                string sMed = loc["SplitTagMedium"];
                string sGlobalStd = loc["SplitTagGlobalStd"];
                string sLogi = loc["SplitTagLogistics"];
                string sDist = loc["SplitTagDist"];
                string sGlobal = loc["SplitTagGlobal"];

                return new List<UserGridPreset>
                {
                    new UserGridPreset { Id = "p65", Name = $"65{u} (5×13 · {sSmall})", Cols = 5, Rows = 13, PaperWidthMm = 38.1, PaperHeightMm = 21.2, TopMargin = 0.030, BottomMargin = 0.030, LeftMargin = 0.020, RightMargin = 0.020, IsDefault = true },
                    new UserGridPreset { Id = "p44", Name = $"44{u} (4×11 · Amazon FBA)", Cols = 4, Rows = 11, PaperWidthMm = 48.5, PaperHeightMm = 25.4, TopMargin = 0.035, BottomMargin = 0.035, LeftMargin = 0.025, RightMargin = 0.025, IsDefault = true },
                    new UserGridPreset { Id = "p40", Name = $"40{u} (4×10 · Coupang/{sDist})", Cols = 4, Rows = 10, PaperWidthMm = 40.0, PaperHeightMm = 20.0, TopMargin = 0.045, BottomMargin = 0.055, LeftMargin = 0.025, RightMargin = 0.025, IsDefault = true },
                    new UserGridPreset { Id = "p30", Name = $"30{u} (3×10 · Amazon FBA)", Cols = 3, Rows = 10, PaperWidthMm = 63.5, PaperHeightMm = 25.4, TopMargin = 0.035, BottomMargin = 0.035, LeftMargin = 0.025, RightMargin = 0.025, IsDefault = true },
                    new UserGridPreset { Id = "p27", Name = $"27{u} (3×9 · Coupang/{sGlobal})", Cols = 3, Rows = 9, PaperWidthMm = 63.5, PaperHeightMm = 29.6, TopMargin = 0.035, BottomMargin = 0.035, LeftMargin = 0.030, RightMargin = 0.030, IsDefault = true },
                    new UserGridPreset { Id = "p24_4x6", Name = $"24{u} (4×6 · Walmart/{sLogi})", Cols = 4, Rows = 6, PaperWidthMm = 60.0, PaperHeightMm = 40.0, TopMargin = 0.035, BottomMargin = 0.035, LeftMargin = 0.030, RightMargin = 0.030, IsDefault = true },
                    new UserGridPreset { Id = "p24_3x8", Name = $"24{u} (3×8 · Coupang/eBay)", Cols = 3, Rows = 8, PaperWidthMm = 70.0, PaperHeightMm = 37.0, TopMargin = 0.035, BottomMargin = 0.035, LeftMargin = 0.030, RightMargin = 0.030, IsDefault = true },
                    new UserGridPreset { Id = "p21", Name = $"21{u} (3×7 · {sGlobalStd})", Cols = 3, Rows = 7, PaperWidthMm = 63.5, PaperHeightMm = 38.1, TopMargin = 0.022, BottomMargin = 0.022, LeftMargin = 0.025, RightMargin = 0.025, IsDefault = true },
                    new UserGridPreset { Id = "p20", Name = $"20{u} (4×5 · {sMed})", Cols = 4, Rows = 5, PaperWidthMm = 50.0, PaperHeightMm = 30.0, TopMargin = 0.035, BottomMargin = 0.035, LeftMargin = 0.030, RightMargin = 0.030, IsDefault = true },
                    new UserGridPreset { Id = "p18", Name = $"18{u} (3×6 · Coupang 18)", Cols = 3, Rows = 6, PaperWidthMm = 50.0, PaperHeightMm = 30.0, TopMargin = 0.035, BottomMargin = 0.035, LeftMargin = 0.030, RightMargin = 0.030, IsDefault = true }
                };
            }
        }

        public static List<UserGridPreset> LoadPresets()
        {
            try
            {
                if (File.Exists(PresetsFilePath))
                {
                    string json = File.ReadAllText(PresetsFilePath);
                    var list = JsonConvert.DeserializeObject<List<UserGridPreset>>(json);
                    if (list != null && list.Count > 0)
                    {
                        return SortPresets(list);
                    }
                }
            }
            catch { }

            return SortPresets(DefaultPresets);
        }

        public static void SavePresets(List<UserGridPreset> list)
        {
            try
            {
                var sorted = SortPresets(list ?? DefaultPresets);
                string dir = Path.GetDirectoryName(PresetsFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(PresetsFilePath, JsonConvert.SerializeObject(sorted, Formatting.Indented));
            }
            catch { }
        }

        private static List<UserGridPreset> SortPresets(List<UserGridPreset> list)
        {
            return list.OrderByDescending(p => p.Cols * p.Rows).ThenByDescending(p => p.Cols).ToList();
        }
    }
}
