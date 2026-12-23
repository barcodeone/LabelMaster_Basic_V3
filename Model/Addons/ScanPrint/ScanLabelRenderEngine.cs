using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using BarcodePrint.Services;
using ZXing;
using ZXing.Common;

namespace BarcodePrint.Model.Addons.ScanPrint
{
    public static class ScanLabelRenderEngine
    {
        public static Bitmap RenderCopyLabel(string scannedCode, ScanPrintConfig cfg, int dpi = 203)
        {
            string code = BuildEffectiveCode(scannedCode, cfg);
            double wMm = cfg?.PaperWidthMm > 0 ? cfg.PaperWidthMm : 50.0;
            double hMm = cfg?.PaperHeightMm > 0 ? cfg.PaperHeightMm : 30.0;
            double dpmm = Math.Max(203, dpi) / 25.4;

            int outW = Math.Max(140, (int)Math.Round(wMm * dpmm));
            int outH = Math.Max(100, (int)Math.Round(hMm * dpmm));

            var bmp = new Bitmap(outW, outH, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                float padX = outW * 0.06f;
                float padY = outH * 0.06f;
                float availW = outW - padX * 2f;
                float curY = padY;
                string fontName = LocalizationService.Instance.DefaultUiFontName;

                if (!string.IsNullOrWhiteSpace(cfg?.HeaderText))
                {
                    float hFontPx = Math.Max(12f, outH * 0.14f);
                    float maxHeaderH = Math.Max(18f, outH * 0.24f);
                    var hRect = new RectangleF(padX, curY, availW, maxHeaderH);
                    float usedH = DrawAutoFitText(g, cfg.HeaderText, fontName, hFontPx, FontStyle.Bold, Brushes.Black, hRect, StringAlignment.Center, StringAlignment.Near, singleLine: true);
                    curY += usedH + Math.Max(4f, outH * 0.03f);
                }

                float availH = Math.Max(24f, outH - curY - padY);
                DrawBarcodeInRect(g, code, cfg?.BarcodeType, cfg?.ShowHumanReadableText ?? true, new RectangleF(padX, curY, availW, availH), fontName, cfg?.BarcodeWidthPercent ?? 85, cfg?.BarcodeHeightPercent ?? 65, cfg?.BarcodeTextSizePt ?? 10.0, dpi);
            }

            return bmp;
        }

        public static Bitmap RenderLookupLabel(string scannedCode, Dictionary<string, string> row, ScanPrintConfig cfg, int dpi = 203)
        {
            return RenderLookupLabel(scannedCode, row, null, cfg, dpi);
        }

        public static Bitmap RenderLookupLabel(string scannedCode, Dictionary<string, string> row, IReadOnlyList<string> headers, ScanPrintConfig cfg, int dpi = 203)
        {
            if (cfg != null && cfg.UseCustomLbmTemplate)
            {
                string lbmPath = !string.IsNullOrWhiteSpace(cfg.CustomLbmTemplatePath)
                    ? cfg.CustomLbmTemplatePath
                    : ScanPrintConfig.DefaultCustomTemplatePath;
                if (!string.IsNullOrWhiteSpace(lbmPath) && File.Exists(lbmPath))
                {
                    var customBmp = RenderFromLbmTemplate(lbmPath, scannedCode, row, headers, cfg, dpi);
                    if (customBmp != null) return customBmp;
                }
            }

            if (row == null)
            {
                return RenderCopyLabel(scannedCode, cfg, dpi);
            }

            string preset = (cfg?.LookupLayoutPreset ?? "Standard").Trim();
            if (string.Equals(preset, "Compact", StringComparison.OrdinalIgnoreCase))
            {
                return RenderLookupCompact(scannedCode, row, cfg, dpi);
            }
            if (string.Equals(preset, "QrDetail", StringComparison.OrdinalIgnoreCase))
            {
                return RenderLookupQrDetail(scannedCode, row, cfg, dpi);
            }
            return RenderLookupStandard(scannedCode, row, cfg, dpi);
        }

        private static Bitmap RenderLookupStandard(string scannedCode, Dictionary<string, string> row, ScanPrintConfig cfg, int dpi)
        {
            string code = BuildEffectiveCode(scannedCode, cfg);
            double wMm = cfg?.PaperWidthMm > 0 ? cfg.PaperWidthMm : 50.0;
            double hMm = cfg?.PaperHeightMm > 0 ? cfg.PaperHeightMm : 30.0;
            double dpmm = Math.Max(203, dpi) / 25.4;

            int outW = Math.Max(140, (int)Math.Round(wMm * dpmm));
            int outH = Math.Max(100, (int)Math.Round(hMm * dpmm));

            string title = ResolveColumnValue(row, cfg?.TitleColumnName);
            string sub = ResolveColumnValue(row, cfg?.SubColumnName);
            string rawPrice = ResolveColumnValue(row, cfg?.PriceColumnName);
            string price = !string.IsNullOrWhiteSpace(rawPrice) ? PriceFormatHelper.FormatPrice(rawPrice, true) : "";

            var bmp = new Bitmap(outW, outH, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                float padX = outW * 0.055f;
                float padY = outH * 0.055f;
                float availW = outW - padX * 2f;
                float curY = padY;
                string fontName = LocalizationService.Instance.DefaultUiFontName;

                if (!string.IsNullOrWhiteSpace(cfg?.HeaderText))
                {
                    float hPx = Math.Max(11f, outH * 0.10f);
                    float usedH = DrawAutoFitText(g, cfg.HeaderText, fontName, hPx, FontStyle.Bold, Brushes.Black, new RectangleF(padX, curY, availW, outH * 0.16f), StringAlignment.Near, StringAlignment.Near, singleLine: true);
                    curY += usedH + 3f;
                }

                if (!string.IsNullOrWhiteSpace(title))
                {
                    curY += DrawFittedTitle(g, title, fontName, padX, curY, availW, outH * 0.28f, outH * 0.16f) + 3f;
                }

                if (!string.IsNullOrWhiteSpace(sub) || !string.IsNullOrWhiteSpace(price))
                {
                    float metaH = Math.Max(18f, outH * 0.17f);
                    float pricePx = Math.Max(13f, outH * 0.145f);
                    float subPx = Math.Max(11f, outH * 0.105f);

                    float reservedPriceW = 0f;
                    if (!string.IsNullOrWhiteSpace(price))
                    {
                        using (var pf = new Font(fontName, pricePx, FontStyle.Bold, GraphicsUnit.Pixel))
                        {
                            var pSz = g.MeasureString(price, pf);
                            reservedPriceW = Math.Min(availW * 0.55f, pSz.Width + 8f);
                        }
                        DrawAutoFitText(g, price, fontName, pricePx, FontStyle.Bold, Brushes.Black, new RectangleF(padX + availW - reservedPriceW, curY, reservedPriceW, metaH), StringAlignment.Far, StringAlignment.Center, singleLine: true);
                    }

                    if (!string.IsNullOrWhiteSpace(sub))
                    {
                        float subW = Math.Max(20f, availW - reservedPriceW - (reservedPriceW > 0 ? 6f : 0f));
                        DrawAutoFitText(g, sub, fontName, subPx, FontStyle.Regular, Brushes.Black, new RectangleF(padX, curY, subW, metaH), StringAlignment.Near, StringAlignment.Center, singleLine: false);
                    }

                    curY += metaH + 4f;
                }

                using (var pen = new Pen(Color.Black, Math.Max(1f, outH * 0.005f)))
                {
                    g.DrawLine(pen, padX, curY, outW - padX, curY);
                }
                curY += 5f;

                float availBcH = Math.Max(26f, outH - curY - padY);
                DrawBarcodeInRect(g, code, cfg?.BarcodeType, cfg?.ShowHumanReadableText ?? true, new RectangleF(padX, curY, availW, availBcH), fontName, cfg?.BarcodeWidthPercent ?? 85, cfg?.BarcodeHeightPercent ?? 65, cfg?.BarcodeTextSizePt ?? 10.0, dpi);
            }

            return bmp;
        }

        private static Bitmap RenderLookupCompact(string scannedCode, Dictionary<string, string> row, ScanPrintConfig cfg, int dpi)
        {
            string code = BuildEffectiveCode(scannedCode, cfg);
            double wMm = cfg?.PaperWidthMm > 0 ? cfg.PaperWidthMm : 50.0;
            double hMm = cfg?.PaperHeightMm > 0 ? cfg.PaperHeightMm : 30.0;
            double dpmm = Math.Max(203, dpi) / 25.4;

            int outW = Math.Max(140, (int)Math.Round(wMm * dpmm));
            int outH = Math.Max(100, (int)Math.Round(hMm * dpmm));
            string title = ResolveColumnValue(row, cfg?.TitleColumnName);

            var bmp = new Bitmap(outW, outH, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                float padX = outW * 0.055f;
                float padY = outH * 0.055f;
                float availW = outW - padX * 2f;
                float curY = padY;
                string fontName = LocalizationService.Instance.DefaultUiFontName;

                if (!string.IsNullOrWhiteSpace(title))
                {
                    curY += DrawFittedTitle(g, title, fontName, padX, curY, availW, outH * 0.34f, outH * 0.18f, center: true) + 4f;
                }

                float availBcH = Math.Max(28f, outH - curY - padY);
                DrawBarcodeInRect(g, code, cfg?.BarcodeType, cfg?.ShowHumanReadableText ?? true, new RectangleF(padX, curY, availW, availBcH), fontName, cfg?.BarcodeWidthPercent ?? 85, cfg?.BarcodeHeightPercent ?? 65, cfg?.BarcodeTextSizePt ?? 10.0, dpi);
            }
            return bmp;
        }

        private static Bitmap RenderLookupQrDetail(string scannedCode, Dictionary<string, string> row, ScanPrintConfig cfg, int dpi)
        {
            string code = BuildEffectiveCode(scannedCode, cfg);
            double wMm = cfg?.PaperWidthMm > 0 ? cfg.PaperWidthMm : 50.0;
            double hMm = cfg?.PaperHeightMm > 0 ? cfg.PaperHeightMm : 30.0;
            double dpmm = Math.Max(203, dpi) / 25.4;

            int outW = Math.Max(140, (int)Math.Round(wMm * dpmm));
            int outH = Math.Max(100, (int)Math.Round(hMm * dpmm));

            string title = ResolveColumnValue(row, cfg?.TitleColumnName);
            string sub = ResolveColumnValue(row, cfg?.SubColumnName);
            string rawPrice = ResolveColumnValue(row, cfg?.PriceColumnName);
            string price = !string.IsNullOrWhiteSpace(rawPrice) ? PriceFormatHelper.FormatPrice(rawPrice, true) : "";

            var bmp = new Bitmap(outW, outH, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                float padX = outW * 0.05f;
                float padY = outH * 0.06f;
                float availH = outH - padY * 2f;
                float qrBoxW = Math.Min(outW * 0.42f, availH);
                string fontName = LocalizationService.Instance.DefaultUiFontName;

                DrawBarcodeInRect(g, code, "QR_CODE", cfg?.ShowHumanReadableText ?? true, new RectangleF(padX, padY, qrBoxW, availH), fontName, cfg?.BarcodeWidthPercent ?? 85, cfg?.BarcodeHeightPercent ?? 65, cfg?.BarcodeTextSizePt ?? 10.0, dpi);

                float textX = padX + qrBoxW + outW * 0.04f;
                float textW = Math.Max(40f, outW - textX - padX);
                float curY = padY;

                if (!string.IsNullOrWhiteSpace(cfg?.HeaderText))
                {
                    float hPx = Math.Max(10f, outH * 0.095f);
                    float usedH = DrawAutoFitText(g, cfg.HeaderText, fontName, hPx, FontStyle.Bold, Brushes.Black, new RectangleF(textX, curY, textW, outH * 0.15f), StringAlignment.Near, StringAlignment.Near, singleLine: true);
                    curY += usedH + 3f;
                }

                if (!string.IsNullOrWhiteSpace(title))
                {
                    curY += DrawFittedTitle(g, title, fontName, textX, curY, textW, outH * 0.36f, outH * 0.15f) + 4f;
                }

                if (!string.IsNullOrWhiteSpace(sub))
                {
                    float subPx = Math.Max(10f, outH * 0.105f);
                    float subMaxH = Math.Max(16f, outH - curY - padY - (string.IsNullOrWhiteSpace(price) ? 0f : outH * 0.18f));
                    float usedH = DrawAutoFitText(g, sub, fontName, subPx, FontStyle.Regular, Brushes.Black, new RectangleF(textX, curY, textW, subMaxH), StringAlignment.Near, StringAlignment.Near, singleLine: false);
                    curY += usedH + 4f;
                }

                if (!string.IsNullOrWhiteSpace(price))
                {
                    float pricePx = Math.Max(13f, outH * 0.155f);
                    DrawAutoFitText(g, price, fontName, pricePx, FontStyle.Bold, Brushes.Black, new RectangleF(textX, curY, textW, Math.Max(18f, outH - curY - padY)), StringAlignment.Near, StringAlignment.Far, singleLine: true);
                }
            }
            return bmp;
        }

        private static float DrawFittedTitle(Graphics g, string title, string fontName, float x, float y, float availW, float maxH, float startFontPx, bool center = false)
        {
            return DrawAutoFitText(
                g,
                title,
                fontName,
                Math.Max(12f, startFontPx),
                FontStyle.Bold,
                Brushes.Black,
                new RectangleF(x, y, availW, maxH),
                center ? StringAlignment.Center : StringAlignment.Near,
                StringAlignment.Near,
                singleLine: false);
        }

        private static float DrawAutoFitText(Graphics g, string text, string fontName, float startFontPx, FontStyle style, Brush brush, RectangleF rect, StringAlignment hAlign, StringAlignment vAlign, bool singleLine = false)
        {
            if (string.IsNullOrWhiteSpace(text) || rect.Width <= 2f || rect.Height <= 2f) return 0f;

            float fontPx = Math.Max(8f, startFontPx);
            using (var sf = new StringFormat
            {
                Alignment = hAlign,
                LineAlignment = vAlign,
                Trimming = StringTrimming.None
            })
            {
                if (singleLine)
                {
                    sf.FormatFlags = StringFormatFlags.NoWrap;
                }

                while (fontPx > 8f)
                {
                    using (var tf = new Font(fontName, fontPx, style, GraphicsUnit.Pixel))
                    {
                        SizeF measured = singleLine
                            ? g.MeasureString(text, tf, int.MaxValue, sf)
                            : g.MeasureString(text, tf, (int)Math.Max(1f, Math.Floor(rect.Width)), sf);

                        bool fitsW = !singleLine || measured.Width <= rect.Width + 1f;
                        bool fitsH = measured.Height <= rect.Height + 1f;
                        if (fitsW && fitsH)
                        {
                            g.DrawString(text, tf, brush, rect, sf);
                            return Math.Min(rect.Height, measured.Height + 1f);
                        }
                    }
                    fontPx -= Math.Max(1f, fontPx * 0.08f);
                }

                using (var minFont = new Font(fontName, 8f, style, GraphicsUnit.Pixel))
                {
                    SizeF minMeasured = singleLine
                        ? g.MeasureString(text, minFont, int.MaxValue, sf)
                        : g.MeasureString(text, minFont, (int)Math.Max(1f, Math.Floor(rect.Width)), sf);
                    g.DrawString(text, minFont, brush, rect, sf);
                    return Math.Min(rect.Height, minMeasured.Height + 1f);
                }
            }
        }

        public static bool CreateStarterLbmTemplate(ScanPrintConfig cfg, IReadOnlyList<string> headers, string targetLbmPath)
        {
            if (string.IsNullOrWhiteSpace(targetLbmPath)) return false;
            try
            {
                double w = cfg?.PaperWidthMm > 0 ? cfg.PaperWidthMm : 50.0;
                double h = cfg?.PaperHeightMm > 0 ? cfg.PaperHeightMm : 30.0;
                double marginX = Math.Round(Math.Max(2.0, w * 0.05), 1);
                double marginY = Math.Round(Math.Max(1.5, h * 0.05), 1);
                double innerW = Math.Max(10.0, w - marginX * 2.0);
                double innerH = Math.Max(10.0, h - marginY * 2.0);

                var model = new LabelTemplateModel
                {
                    TemplateName = "QuickScanLookup",
                    WidthMm = w,
                    HeightMm = h,
                    Dpi = 203,
                    PaperType = "GAP",
                    GapHeightMm = 2.0,
                    ExcelFilePath = null,
                    ExcelFileName = null
                };

                string titleCol = ResolveOneBasedColIndex(headers, cfg?.TitleColumnName);
                string subCol = ResolveOneBasedColIndex(headers, cfg?.SubColumnName);
                string priceCol = ResolveOneBasedColIndex(headers, cfg?.PriceColumnName);
                string matchCol = ResolveOneBasedColIndex(headers, cfg?.MatchColumnName);

                var titleElem = new TemplateElement
                {
                    Type = ElementType.TEXT,
                    X = marginX,
                    Y = marginY,
                    Width = innerW,
                    Height = Math.Round(innerH * 0.25, 1),
                    FontName = LocalizationService.Instance.DefaultUiFontName,
                    FontSize = Math.Round(Math.Max(8.0, innerH * 0.36), 1),
                    IsBold = true,
                    Alignment = "LEFT",
                    IsVariable = true,
                    InputOrder = 1,
                    HeaderName = !string.IsNullOrWhiteSpace(cfg?.TitleColumnName) ? cfg.TitleColumnName : "Title",
                    DataSourceColumn = titleCol,
                    Content = !string.IsNullOrWhiteSpace(cfg?.TitleColumnName) ? cfg.TitleColumnName : "Sample Product"
                };

                model.Elements.Add(titleElem);

                bool hasSub = !string.IsNullOrWhiteSpace(subCol);
                bool hasPrice = !string.IsNullOrWhiteSpace(priceCol);
                int order = 2;

                if (hasSub)
                {
                    model.Elements.Add(new TemplateElement
                    {
                        Type = ElementType.TEXT,
                        X = marginX,
                        Y = Math.Round(marginY + innerH * 0.27, 1),
                        Width = Math.Round(hasPrice ? innerW * 0.56 : innerW, 1),
                        Height = Math.Round(innerH * 0.18, 1),
                        FontName = LocalizationService.Instance.DefaultUiFontName,
                        FontSize = Math.Round(Math.Max(7.0, innerH * 0.26), 1),
                        IsBold = false,
                        Alignment = "LEFT",
                        IsVariable = true,
                        InputOrder = order++,
                        HeaderName = cfg.SubColumnName,
                        DataSourceColumn = subCol,
                        Content = cfg.SubColumnName
                    });
                }

                if (hasPrice)
                {
                    model.Elements.Add(new TemplateElement
                    {
                        Type = ElementType.TEXT,
                        X = Math.Round(hasSub ? marginX + innerW * 0.58 : marginX, 1),
                        Y = Math.Round(marginY + innerH * 0.26, 1),
                        Width = Math.Round(hasSub ? innerW * 0.42 : innerW, 1),
                        Height = Math.Round(innerH * 0.20, 1),
                        FontName = LocalizationService.Instance.DefaultUiFontName,
                        FontSize = Math.Round(Math.Max(8.0, innerH * 0.32), 1),
                        IsBold = true,
                        IsPriceFormat = true,
                        Alignment = hasSub ? "RIGHT" : "LEFT",
                        IsVariable = true,
                        InputOrder = order++,
                        HeaderName = cfg.PriceColumnName,
                        DataSourceColumn = priceCol,
                        Content = cfg.PriceColumnName
                    });
                }

                bool hasMetaRow = hasSub || hasPrice;
                bool isQr = string.Equals(cfg?.BarcodeType, "QR_CODE", StringComparison.OrdinalIgnoreCase);
                var bcElem = new TemplateElement
                {
                    Type = isQr ? ElementType.QR_CODE : ElementType.BARCODE,
                    X = marginX,
                    Y = Math.Round(marginY + innerH * (hasMetaRow ? 0.49 : 0.34), 1),
                    Width = innerW,
                    Height = Math.Round(innerH * (hasMetaRow ? 0.48 : 0.62), 1),
                    BarcodeType = NormalizeModelBarcodeType(cfg?.BarcodeType),
                    ShowBarcodeText = cfg?.ShowHumanReadableText ?? true,
                    IsVariable = true,
                    InputOrder = order,
                    HeaderName = !string.IsNullOrWhiteSpace(cfg?.MatchColumnName) ? cfg.MatchColumnName : "Barcode",
                    DataSourceColumn = matchCol,
                    Content = "{{SCAN}}"
                };

                model.Elements.Add(bcElem);

                string dir = Path.GetDirectoryName(targetLbmPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                return new TemplateService().ExportTemplateModel(model, targetLbmPath, out _);
            }
            catch
            {
                return false;
            }
        }

        private static string ResolveOneBasedColIndex(IReadOnlyList<string> headers, string colName)
        {
            if (headers == null || string.IsNullOrWhiteSpace(colName)) return null;
            for (int i = 0; i < headers.Count; i++)
            {
                if (string.Equals(headers[i], colName, StringComparison.OrdinalIgnoreCase))
                {
                    return (i + 1).ToString();
                }
            }
            return null;
        }

        private static string NormalizeModelBarcodeType(string rawType)
        {
            string t = (rawType ?? "CODE128").ToUpperInvariant();
            if (t == "EAN13" || t == "EAN_13") return "EAN_13";
            if (t == "CODE39" || t == "CODE_39") return "CODE_39";
            if (t == "QR" || t == "QR_CODE") return "QR_CODE";
            return "CODE128";
        }

        public static Bitmap RenderFromLbmTemplate(string lbmPath, string scannedCode, Dictionary<string, string> row, IReadOnlyList<string> headers, ScanPrintConfig cfg, int dpi = 203)
        {
            try
            {
                var svc = new TemplateService();
                var model = svc.ImportTemplateModel(lbmPath, out _);
                if (model == null) return null;

                double srcW = model.WidthMm > 0 ? model.WidthMm : (cfg?.PaperWidthMm > 0 ? cfg.PaperWidthMm : 50.0);
                double srcH = model.HeightMm > 0 ? model.HeightMm : (cfg?.PaperHeightMm > 0 ? cfg.PaperHeightMm : 30.0);
                double dstW = cfg?.PaperWidthMm > 0 ? cfg.PaperWidthMm : srcW;
                double dstH = cfg?.PaperHeightMm > 0 ? cfg.PaperHeightMm : srcH;

                double dpmm = Math.Max(203, dpi) / 25.4;
                int outW = Math.Max(80, (int)Math.Round(srcW * dpmm));
                int outH = Math.Max(60, (int)Math.Round(srcH * dpmm));

                var bmp = new Bitmap(outW, outH, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.White);
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                    if (model.Elements != null)
                    {
                        foreach (var el in model.Elements)
                        {
                            float ex = (float)(el.X * dpmm);
                            float ey = (float)(el.Y * dpmm);
                            float ew = (float)Math.Max(6, el.Width * dpmm);
                            float eh = (float)Math.Max(6, el.Height * dpmm);

                            string val = ResolveTemplateElementValue(el, scannedCode, row, headers);

                            var state = g.Save();
                            try
                            {
                                if (Math.Abs(el.Rotation) > 0.01)
                                {
                                    float cx = ex + ew / 2f;
                                    float cy = ey + eh / 2f;
                                    g.TranslateTransform(cx, cy);
                                    g.RotateTransform((float)el.Rotation);
                                    g.TranslateTransform(-cx, -cy);
                                }

                                if (el.Type == ElementType.TEXT || el.Type == ElementType.DATE_TIME)
                                {
                                    double scale96 = dpmm / (96.0 / 25.4);
                                    float fPx = (float)Math.Max(10, (el.FontSize > 0 ? el.FontSize : 10) * 1.35 * scale96);
                                    FontStyle fs = FontStyle.Regular;
                                    if (el.IsBold) fs |= FontStyle.Bold;
                                    if (el.IsItalic) fs |= FontStyle.Italic;
                                    if (el.IsUnderline) fs |= FontStyle.Underline;

                                    string fName = string.IsNullOrEmpty(el.FontName) ? LocalizationService.Instance.DefaultUiFontName : el.FontName;
                                    float drawW = el.Width > 0.5 ? ew : Math.Max(40f, outW - ex);
                                    float drawH = el.Height > 0.5 ? eh : Math.Max(fPx * 1.6f, outH - ey);
                                    var rect = new RectangleF(ex, ey, drawW, drawH);

                                    if (el.IsInverse)
                                    {
                                        g.FillRectangle(Brushes.Black, rect);
                                    }

                                    if (!string.IsNullOrWhiteSpace(val))
                                    {
                                        StringAlignment hAlign = StringAlignment.Near;
                                        if (string.Equals(el.Alignment, "CENTER", StringComparison.OrdinalIgnoreCase)) hAlign = StringAlignment.Center;
                                        else if (string.Equals(el.Alignment, "RIGHT", StringComparison.OrdinalIgnoreCase)) hAlign = StringAlignment.Far;

                                        DrawAutoFitText(g, val, fName, fPx, fs, el.IsInverse ? Brushes.White : Brushes.Black, rect, hAlign, StringAlignment.Near, singleLine: false);
                                    }
                                }
                                else if (el.Type == ElementType.IMAGE && !string.IsNullOrWhiteSpace(el.Content) && File.Exists(el.Content))
                                {
                                    var wpfBmp = ImageFormatHelper.LoadBitmapSource(el.Content, (int)Math.Max(600, Math.Max(ew, eh) * 1.5));
                                    if (wpfBmp != null && wpfBmp.PixelWidth > 0 && wpfBmp.PixelHeight > 0)
                                    {
                                        using (var ms = new MemoryStream())
                                        {
                                            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                                            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(wpfBmp));
                                            encoder.Save(ms);
                                            ms.Position = 0;
                                            using (var gdiImg = Image.FromStream(ms))
                                            {
                                                g.DrawImage(gdiImg, ex, ey, ew, eh);
                                            }
                                        }
                                    }
                                }
                                else if (el.Type == ElementType.BARCODE || el.Type == ElementType.QR_CODE)
                                {
                                    string bcVal = !string.IsNullOrWhiteSpace(val) ? val : (scannedCode ?? "").Trim();
                                    if (!string.IsNullOrWhiteSpace(bcVal))
                                    {
                                        string bcType = el.Type == ElementType.QR_CODE ? "QR_CODE" : el.BarcodeType;
                                        DrawBarcodeInRect(g, bcVal, bcType, el.ShowBarcodeText, new RectangleF(ex, ey, ew, eh),
                                            string.IsNullOrEmpty(el.FontName) ? LocalizationService.Instance.DefaultUiFontName : el.FontName,
                                            100, 100, cfg?.BarcodeTextSizePt ?? 10.0, dpi);
                                    }
                                }
                                else if (el.Type == ElementType.LINE)
                                {
                                    using (var p = new Pen(Color.Black, Math.Max(1f, (float)(el.LineWidth * dpmm))))
                                    {
                                        g.DrawLine(p, ex, ey + eh / 2f, ex + ew, ey + eh / 2f);
                                    }
                                }
                                else if (el.Type == ElementType.SHAPE)
                                {
                                    float lw = Math.Max(1f, (float)(el.LineWidth * dpmm));
                                    bool isCircle = string.Equals(el.ShapeType, "CIRCLE", StringComparison.OrdinalIgnoreCase) ||
                                                    string.Equals(el.ShapeType, "ELLIPSE", StringComparison.OrdinalIgnoreCase);
                                    if (el.IsFilled)
                                    {
                                        if (isCircle) g.FillEllipse(Brushes.Black, ex, ey, ew, eh);
                                        else g.FillRectangle(Brushes.Black, ex, ey, ew, eh);
                                    }
                                    else
                                    {
                                        using (var p = new Pen(Color.Black, lw))
                                        {
                                            if (isCircle) g.DrawEllipse(p, ex, ey, ew, eh);
                                            else g.DrawRectangle(p, ex, ey, ew, eh);
                                        }
                                    }
                                }
                                else if (el.Type == ElementType.TABLE)
                                {
                                    RenderTemplateTable(g, el, ex, ey, ew, eh, scannedCode, row, headers, dpmm);
                                }
                            }
                            finally
                            {
                                g.Restore(state);
                            }
                        }
                    }
                }

                if (Math.Abs(srcW - dstW) > 0.5 || Math.Abs(srcH - dstH) > 0.5)
                {
                    int dstOutW = Math.Max(80, (int)Math.Round(dstW * dpmm));
                    int dstOutH = Math.Max(60, (int)Math.Round(dstH * dpmm));
                    var scaledBmp = new Bitmap(dstOutW, dstOutH, PixelFormat.Format32bppArgb);
                    using (var sg = Graphics.FromImage(scaledBmp))
                    {
                        sg.Clear(Color.White);
                        sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        sg.SmoothingMode = SmoothingMode.HighQuality;
                        double scale = Math.Min((double)dstOutW / outW, (double)dstOutH / outH);
                        int drawW = Math.Max(1, (int)Math.Round(outW * scale));
                        int drawH = Math.Max(1, (int)Math.Round(outH * scale));
                        int drawX = (dstOutW - drawW) / 2;
                        int drawY = (dstOutH - drawH) / 2;
                        sg.DrawImage(bmp, new Rectangle(drawX, drawY, drawW, drawH));
                    }
                    bmp.Dispose();
                    return scaledBmp;
                }

                return bmp;
            }
            catch
            {
                return null;
            }
        }

        private static string ResolveTemplateElementValue(TemplateElement el, string scannedCode, Dictionary<string, string> row, IReadOnlyList<string> headers)
        {
            if (el == null) return "";

            if (el.Type == ElementType.DATE_TIME && el.AutoUpdateDate && !string.IsNullOrWhiteSpace(el.DateTimeFormat))
            {
                try { return DateTime.Now.ToString(el.DateTimeFormat); } catch { }
            }

            string raw = null;
            if (!string.IsNullOrWhiteSpace(el.DataSourceColumn) && el.DataSourceColumn != "0" && row != null)
            {
                raw = ResolveMappedExcelValue(row, headers, el.DataSourceColumn);
            }
            else
            {
                raw = ReplaceMacros(el.Content ?? "", scannedCode);
            }

            raw = raw ?? "";
            if (el.IsPriceFormat && !string.IsNullOrWhiteSpace(raw))
            {
                raw = PriceFormatHelper.FormatPrice(raw, true);
            }
            return raw;
        }

        private static string ResolveMappedExcelValue(Dictionary<string, string> row, IReadOnlyList<string> headers, string colRef)
        {
            if (row == null || string.IsNullOrWhiteSpace(colRef)) return "";
            string key = colRef.Trim();

            if (row.TryGetValue(key, out string direct)) return direct ?? "";

            if (int.TryParse(key, out int oneBased) && oneBased >= 1 && headers != null && oneBased <= headers.Count)
            {
                string hdr = headers[oneBased - 1];
                if (!string.IsNullOrEmpty(hdr) && row.TryGetValue(hdr, out string byIdx))
                {
                    return byIdx ?? "";
                }
            }

            // Excel column letter fallback ("A" -> 1, "B" -> 2, ...)
            if (headers != null && key.Length <= 2 && key.All(char.IsLetter))
            {
                int colNum = 0;
                foreach (char ch in key.ToUpperInvariant())
                {
                    colNum = colNum * 26 + (ch - 'A' + 1);
                }
                if (colNum >= 1 && colNum <= headers.Count)
                {
                    string hdr = headers[colNum - 1];
                    if (!string.IsNullOrEmpty(hdr) && row.TryGetValue(hdr, out string byLetter))
                    {
                        return byLetter ?? "";
                    }
                }
            }

            return "";
        }

        private static string ReplaceMacros(string text, string scannedCode)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string code = (scannedCode ?? "").Trim();
            string res = text;
            res = res.Replace("{{SCAN}}", code).Replace("{{CODE}}", code);
            res = res.Replace("{{DATE}}", DateTime.Now.ToString("yyyy-MM-dd"));
            res = res.Replace("{{TIME}}", DateTime.Now.ToString("HH:mm:ss"));
            return res;
        }

        private static void RenderTemplateTable(Graphics g, TemplateElement el, float x, float y, float w, float h, string scannedCode, Dictionary<string, string> row, IReadOnlyList<string> headers, double dpmm)
        {
            el.EnsureTableData();
            int rows = Math.Max(1, el.Rows);
            int cols = Math.Max(1, el.Columns);
            float rowH = h / rows;
            float colW = w / cols;

            float[] colX = new float[cols + 1];
            colX[0] = x;
            if (el.ColumnWidths != null && el.ColumnWidths.Length == cols && el.ColumnWidths.Sum() > 0)
            {
                double total = el.ColumnWidths.Sum();
                float acc = x;
                for (int c = 0; c < cols; c++)
                {
                    acc += (float)(w * (el.ColumnWidths[c] / total));
                    colX[c + 1] = acc;
                }
            }
            else
            {
                for (int c = 1; c <= cols; c++) colX[c] = x + colW * c;
            }

            using (var pen = new Pen(Color.Black, Math.Max(1f, (float)(el.LineWidth * dpmm))))
            {
                g.DrawRectangle(pen, x, y, w, h);
                for (int r = 1; r < rows; r++) g.DrawLine(pen, x, y + rowH * r, x + w, y + rowH * r);
                for (int c = 1; c < cols; c++) g.DrawLine(pen, colX[c], y, colX[c], y + h);
            }

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    string mappedCol = el.GetCellMapping(r, c);
                    string txt = (!string.IsNullOrWhiteSpace(mappedCol) && mappedCol != "0" && row != null)
                        ? ResolveMappedExcelValue(row, headers, mappedCol)
                        : ReplaceMacros(el.TableData != null && r < el.TableData.Length && el.TableData[r] != null && c < el.TableData[r].Length ? (el.TableData[r][c] ?? "") : "", scannedCode);

                    if (string.IsNullOrWhiteSpace(txt)) continue;

                    var cellStyle = el.GetCellResolvedStyle(r, c);
                    float fPx = (float)Math.Max(9, (cellStyle.FontSize > 0 ? cellStyle.FontSize : 9) * dpmm * 0.352778 * 1.1);
                    FontStyle fs = cellStyle.IsBold ? FontStyle.Bold : FontStyle.Regular;
                    string fName = !string.IsNullOrEmpty(cellStyle.FontName) ? cellStyle.FontName : (string.IsNullOrEmpty(el.FontName) ? LocalizationService.Instance.DefaultUiFontName : el.FontName);
                    StringAlignment hAlign = StringAlignment.Center;
                    if (string.Equals(cellStyle.Alignment, "LEFT", StringComparison.OrdinalIgnoreCase)) hAlign = StringAlignment.Near;
                    else if (string.Equals(cellStyle.Alignment, "RIGHT", StringComparison.OrdinalIgnoreCase)) hAlign = StringAlignment.Far;

                    var cellRect = new RectangleF(colX[c] + 2, y + rowH * r + 1, Math.Max(4, colX[c + 1] - colX[c] - 4), Math.Max(4, rowH - 2));
                    DrawAutoFitText(g, txt, fName, fPx, fs, Brushes.Black, cellRect, hAlign, StringAlignment.Center, singleLine: false);
                }
            }
        }

        private static string ResolveColumnValue(Dictionary<string, string> row, string colName)
        {
            if (row == null || string.IsNullOrWhiteSpace(colName)) return "";
            return row.TryGetValue(colName, out string val) ? (val ?? "") : "";
        }

        public static string BuildEffectiveCode(string rawCode, ScanPrintConfig cfg)
        {
            return (rawCode ?? "").Trim();
        }

        private static void DrawBarcodeInRect(Graphics g, string code, string barcodeType, bool showText, RectangleF rect, string fontName, int widthPercent = 85, int heightPercent = 65, double textSizePt = 10.0, int dpi = 203)
        {
            if (string.IsNullOrWhiteSpace(code) || rect.Width < 20 || rect.Height < 20) return;

            float scaleW = Math.Max(0.3f, Math.Min(1.0f, widthPercent / 100f));
            float scaleH = Math.Max(0.2f, Math.Min(1.0f, heightPercent / 100f));
            float sw = Math.Max(20f, rect.Width * scaleW);
            float sh = Math.Max(24f, rect.Height * scaleH);
            var scaledRect = new RectangleF(
                rect.X + (rect.Width - sw) / 2f,
                rect.Y + (rect.Height - sh) / 2f,
                sw,
                sh);

            BarcodeFormat fmt = ResolveSafeFormat(code, barcodeType);
            bool isQr = fmt == BarcodeFormat.QR_CODE;

            float fPx = (float)Math.Max(10.0, Math.Max(6.0, Math.Min(28.0, textSizePt)) * (Math.Max(203, dpi) / 72.0));
            float textH = 0f;
            if (showText)
            {
                float maxAllowedTextH = Math.Max(14f, scaledRect.Height * 0.45f);
                using (var probeFont = new Font(fontName, fPx, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    float measuredH = g.MeasureString(code, probeFont).Height + 4f;
                    if (measuredH > maxAllowedTextH)
                    {
                        fPx = Math.Max(10f, fPx * (maxAllowedTextH / measuredH));
                        measuredH = maxAllowedTextH;
                    }
                    textH = measuredH;
                }
            }

            float bcH = Math.Max(16f, scaledRect.Height - textH - (textH > 0 ? 3f : 0f));

            var writer = new BarcodeWriter
            {
                Format = fmt,
                Options = new EncodingOptions
                {
                    Width = isQr ? (int)Math.Round(Math.Min(scaledRect.Width, bcH)) : (int)Math.Round(scaledRect.Width * 0.96f),
                    Height = (int)Math.Round(bcH),
                    Margin = 1,
                    PureBarcode = true
                }
            };

            try
            {
                using (Bitmap bcBmp = writer.Write(code))
                {
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    if (isQr)
                    {
                        float side = Math.Min(scaledRect.Width * 0.94f, bcH);
                        g.DrawImage(bcBmp, scaledRect.X + (scaledRect.Width - side) / 2f, scaledRect.Y + (bcH - side) / 2f, side, side);
                    }
                    else
                    {
                        float drawW = scaledRect.Width * 0.96f;
                        g.DrawImage(bcBmp, scaledRect.X + (scaledRect.Width - drawW) / 2f, scaledRect.Y, drawW, bcH);
                    }
                }
            }
            catch
            {
                var fallbackWriter = new BarcodeWriter
                {
                    Format = BarcodeFormat.CODE_128,
                    Options = new EncodingOptions
                    {
                        Width = (int)Math.Round(scaledRect.Width * 0.96f),
                        Height = (int)Math.Round(bcH),
                        Margin = 1,
                        PureBarcode = true
                    }
                };
                using (Bitmap bcBmp = fallbackWriter.Write(code))
                {
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    float drawW = scaledRect.Width * 0.96f;
                    g.DrawImage(bcBmp, scaledRect.X + (scaledRect.Width - drawW) / 2f, scaledRect.Y, drawW, bcH);
                }
            }

            if (textH > 0)
            {
                DrawAutoFitText(g, code, fontName, fPx, FontStyle.Bold, Brushes.Black, new RectangleF(scaledRect.X, scaledRect.Y + bcH + 3f, scaledRect.Width, textH), StringAlignment.Center, StringAlignment.Center, singleLine: true);
            }
        }

        private static BarcodeFormat ResolveSafeFormat(string code, string barcodeType)
        {
            string t = (barcodeType ?? "CODE128").ToUpperInvariant();
            if (t == "QR" || t == "QR_CODE") return BarcodeFormat.QR_CODE;
            if (t == "EAN13" || t == "EAN_13")
            {
                if ((code.Length == 12 || code.Length == 13) && code.All(char.IsDigit))
                    return BarcodeFormat.EAN_13;
                return BarcodeFormat.CODE_128;
            }
            if (t == "CODE39" || t == "CODE_39") return BarcodeFormat.CODE_39;
            return BarcodeFormat.CODE_128;
        }
    }
}
