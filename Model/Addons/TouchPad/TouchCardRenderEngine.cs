using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BarcodePrint.Model;
using BarcodePrint.Services;
using ZXing;
using ZXing.Common;

namespace BarcodePrint.Model.Addons.TouchPad
{
    /// <summary>
    /// 원클릭 터치 카드의 실시간 매크로 치환 및 인쇄용 고해상도 Bitmap 생성 엔진
    /// </summary>
    public static class TouchCardRenderEngine
    {
        public static string ResolveMacros(string input, int dailySerial, TouchPadData boardOptions = null)
        {
            if (string.IsNullOrEmpty(input)) return "";

            string dateFmt = !string.IsNullOrWhiteSpace(boardOptions?.DateFormat) ? boardOptions.DateFormat : "yyyy-MM-dd";
            string timeFmt = !string.IsNullOrWhiteSpace(boardOptions?.TimeFormat) ? boardOptions.TimeFormat : "HH:mm";
            int digits = (boardOptions != null && boardOptions.SerialDigits >= 1 && boardOptions.SerialDigits <= 6) ? boardOptions.SerialDigits : 3;

            DateTime now = DateTime.Now;
            string[] korDays = { "일", "월", "화", "수", "목", "금", "토" };
            string dayKor = korDays[(int)now.DayOfWeek] + "요일";
            string lang = (BarcodePrint.Services.LocalizationService.Instance.CurrentLanguageCode ?? "ko").ToLowerInvariant();
            string dayLocalized = lang.StartsWith("ko")
                ? dayKor
                : now.ToString("dddd", CultureInfo.CurrentUICulture);

            string result = input
                .Replace("{{오늘}}", now.ToString(dateFmt))
                .Replace("{{현재시간}}", now.ToString(timeFmt))
                .Replace("{{요일}}", dayKor)
                .Replace("{{일련번호}}", dailySerial.ToString($"D{digits}"))
                .Replace("{{+1일}}", now.AddDays(1).ToString(dateFmt))
                .Replace("{{+2일}}", now.AddDays(2).ToString(dateFmt))
                .Replace("{{+3일}}", now.AddDays(3).ToString(dateFmt))
                .Replace("{{+7일}}", now.AddDays(7).ToString(dateFmt))
                .Replace("{{+1개월}}", now.AddMonths(1).ToString(dateFmt))
                .Replace("{{+6개월}}", now.AddMonths(6).ToString(dateFmt))
                .Replace("{{+1년}}", now.AddYears(1).ToString(dateFmt));

            // 다국어 공용 영문 매크로 토큰 지원 (대소문자 무관)
            result = Regex.Replace(result, @"\{\{(TODAY|DATE)\}\}", now.ToString(dateFmt), RegexOptions.IgnoreCase);
            result = Regex.Replace(result, @"\{\{(TIME|NOW)\}\}", now.ToString(timeFmt), RegexOptions.IgnoreCase);
            result = Regex.Replace(result, @"\{\{(WEEKDAY|DAY)\}\}", dayLocalized, RegexOptions.IgnoreCase);
            result = Regex.Replace(result, @"\{\{(SERIAL|COUNT)\}\}", dailySerial.ToString($"D{digits}"), RegexOptions.IgnoreCase);
            result = Regex.Replace(result, @"\{\{\+1M\}\}", now.AddMonths(1).ToString(dateFmt), RegexOptions.IgnoreCase);
            result = Regex.Replace(result, @"\{\{\+6M\}\}", now.AddMonths(6).ToString(dateFmt), RegexOptions.IgnoreCase);
            result = Regex.Replace(result, @"\{\{\+1Y\}\}", now.AddYears(1).ToString(dateFmt), RegexOptions.IgnoreCase);

            // 일반화된 {{+N일}} / {{+ND}} 패턴 지원
            result = Regex.Replace(result, @"\{\{\+(\d+)(?:일|D)\}\}", m =>
            {
                int days = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                return now.AddDays(days).ToString(dateFmt);
            }, RegexOptions.IgnoreCase);

            return result;
        }

        public static Bitmap RenderCardToBitmap(TouchCardItem card, int dailySerial, int dpi = 203, TouchPadData boardOptions = null)
        {
            // 연결된 .lbm 템플릿 파일이 존재하면 템플릿 기반 렌더링 시도
            if (!string.IsNullOrWhiteSpace(card.LinkedLbmPath) && File.Exists(card.LinkedLbmPath))
            {
                var lbmBmp = TryRenderLinkedLbm(card.LinkedLbmPath, card.PaperWidthMm, card.PaperHeightMm, dailySerial, dpi, boardOptions);
                if (lbmBmp != null) return lbmBmp;
            }

            double dpmm = Math.Max(203, dpi) / 25.4;
            int outW = Math.Max(140, (int)Math.Round(card.PaperWidthMm * dpmm));
            int outH = Math.Max(100, (int)Math.Round(card.PaperHeightMm * dpmm));

            string header = ResolveMacros(card.PrintHeader, dailySerial, boardOptions);
            string body = ResolveMacros(card.PrintBody, dailySerial, boardOptions);
            string footer = ResolveMacros(card.PrintFooter, dailySerial, boardOptions);
            string barcode = ResolveMacros(card.BarcodeValue, dailySerial, boardOptions);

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

                // 외곽 얇은 테두리
                using (var borderPen = new Pen(Color.Black, Math.Max(1.5f, outW * 0.005f)))
                {
                    g.DrawRectangle(borderPen, padX * 0.4f, padY * 0.4f, outW - padX * 0.8f, outH - padY * 0.8f);
                }

                // 상단 헤더
                if (!string.IsNullOrWhiteSpace(header))
                {
                    float hFontPx = Math.Max(13f, outH * 0.145f);
                    using (var hf = new Font(BarcodePrint.Services.LocalizationService.Instance.DefaultUiFontName, hFontPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                    {
                        var hSize = g.MeasureString(header, hf, (int)availW);
                        g.DrawString(header, hf, Brushes.Black, new RectangleF(padX, curY, availW, hSize.Height + 4), sf);
                        curY += hSize.Height + 6;
                    }

                    using (var linePen = new Pen(Color.Black, 1.5f))
                    {
                        g.DrawLine(linePen, padX, curY, outW - padX, curY);
                    }
                    curY += 6;
                }

                // 하단 푸터 예약 높이
                float footerH = 0;
                if (!string.IsNullOrWhiteSpace(footer))
                {
                    footerH = Math.Max(16f, outH * 0.14f);
                }

                float midAvailH = Math.Max(20f, outH - curY - padY - footerH);

                // 바코드 / QR이 있으면 본문과 공간 분할
                if (!string.IsNullOrWhiteSpace(barcode))
                {
                    float bcH = string.IsNullOrWhiteSpace(body) ? midAvailH * 0.85f : midAvailH * 0.55f;
                    float textH = midAvailH - bcH;

                    if (!string.IsNullOrWhiteSpace(body) && textH > 14)
                    {
                        DrawFittedBodyText(g, body, padX, curY, availW, textH);
                        curY += textH;
                    }

                    bool isQr;
                    if (string.Equals(card.BarcodeFormatType, "QR", StringComparison.OrdinalIgnoreCase))
                        isQr = true;
                    else if (string.Equals(card.BarcodeFormatType, "BARCODE", StringComparison.OrdinalIgnoreCase))
                        isQr = false;
                    else
                        isQr = barcode.Length > 24 || barcode.Contains(":") || barcode.Contains("http");
                    var writer = new BarcodeWriter
                    {
                        Format = isQr ? BarcodeFormat.QR_CODE : BarcodeFormat.CODE_128,
                        Options = new EncodingOptions
                        {
                            Width = isQr ? (int)bcH : (int)(availW * 0.9),
                            Height = (int)bcH,
                            Margin = 1,
                            PureBarcode = false
                        }
                    };
                    using (Bitmap bcBmp = writer.Write(barcode))
                    {
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        if (isQr)
                        {
                            int side = (int)Math.Min(availW * 0.9f, bcH);
                            g.DrawImage(bcBmp, (outW - side) / 2f, curY + (bcH - side) / 2f, side, side);
                        }
                        else
                        {
                            g.DrawImage(bcBmp, padX + availW * 0.05f, curY, availW * 0.9f, bcH);
                        }
                    }
                }
                else if (!string.IsNullOrWhiteSpace(body))
                {
                    DrawFittedBodyText(g, body, padX, curY, availW, midAvailH);
                }

                if (!string.IsNullOrWhiteSpace(footer))
                {
                    float fFontPx = Math.Max(10f, outH * 0.095f);
                    using (var ff = new Font(BarcodePrint.Services.LocalizationService.Instance.DefaultUiFontName, fFontPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    {
                        g.DrawString(footer, ff, Brushes.Black, new RectangleF(padX, outH - padY - footerH, availW, footerH), sf);
                    }
                }
            }

            return bmp;
        }

        private static void DrawFittedBodyText(Graphics g, string text, float x, float y, float w, float h)
        {
            float fontPx = Math.Max(11f, h * 0.28f);
            for (int attempt = 0; attempt < 8; attempt++)
            {
                using (var f = new Font(BarcodePrint.Services.LocalizationService.Instance.DefaultUiFontName, fontPx, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    var measured = g.MeasureString(text, f, (int)w);
                    if (measured.Height <= h || fontPx <= 10f)
                    {
                        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        {
                            g.DrawString(text, f, Brushes.Black, new RectangleF(x, y, w, h), sf);
                        }
                        return;
                    }
                }
                fontPx *= 0.85f;
            }
        }

        private static Bitmap TryRenderLinkedLbm(string lbmPath, double fallbackW, double fallbackH, int dailySerial, int dpi, TouchPadData boardOptions = null)
        {
            try
            {
                var svc = new TemplateService();
                var model = svc.ImportTemplateModel(lbmPath, out _);
                if (model == null) return null;

                double srcW = model.WidthMm > 0 ? model.WidthMm : fallbackW;
                double srcH = model.HeightMm > 0 ? model.HeightMm : fallbackH;
                double dstW = fallbackW > 0 ? fallbackW : srcW;
                double dstH = fallbackH > 0 ? fallbackH : srcH;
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

                            string rawVal = el.Content ?? "";
                            if (el.Type == ElementType.DATE_TIME && el.AutoUpdateDate && !string.IsNullOrWhiteSpace(el.DateTimeFormat))
                            {
                                try { rawVal = DateTime.Now.ToString(el.DateTimeFormat); } catch { }
                            }
                            string val = ResolveMacros(rawVal, dailySerial, boardOptions);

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

                                    using (var f = new Font(string.IsNullOrEmpty(el.FontName) ? "맑은 고딕" : el.FontName, fPx, fs, GraphicsUnit.Pixel))
                                    using (var sf = new StringFormat())
                                    {
                                        if (string.Equals(el.Alignment, "CENTER", StringComparison.OrdinalIgnoreCase)) sf.Alignment = StringAlignment.Center;
                                        else if (string.Equals(el.Alignment, "RIGHT", StringComparison.OrdinalIgnoreCase)) sf.Alignment = StringAlignment.Far;
                                        else sf.Alignment = StringAlignment.Near;
                                        sf.LineAlignment = StringAlignment.Near;

                                        float drawW = el.Width > 0.5 ? ew : Math.Max(40f, outW - ex);
                                        float drawH = el.Height > 0.5 ? eh : Math.Max(fPx * 1.6f, outH - ey);
                                        var rect = new RectangleF(ex, ey, drawW, drawH);

                                        if (el.IsInverse)
                                        {
                                            g.FillRectangle(Brushes.Black, rect);
                                        }

                                        g.DrawString(val, f, el.IsInverse ? Brushes.White : Brushes.Black, rect, sf);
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
                                else if ((el.Type == ElementType.BARCODE || el.Type == ElementType.QR_CODE) && !string.IsNullOrWhiteSpace(val))
                                {
                                    BarcodeFormat fmt = BarcodeFormat.CODE_128;
                                    if (el.Type == ElementType.QR_CODE || string.Equals(el.BarcodeType, "QR_CODE", StringComparison.OrdinalIgnoreCase)) fmt = BarcodeFormat.QR_CODE;
                                    else if (string.Equals(el.BarcodeType, "EAN_13", StringComparison.OrdinalIgnoreCase)) fmt = BarcodeFormat.EAN_13;
                                    else if (string.Equals(el.BarcodeType, "CODE_39", StringComparison.OrdinalIgnoreCase)) fmt = BarcodeFormat.CODE_39;
                                    else if (string.Equals(el.BarcodeType, "DATA_MATRIX", StringComparison.OrdinalIgnoreCase)) fmt = BarcodeFormat.DATA_MATRIX;

                                    var writer = new BarcodeWriter
                                    {
                                        Format = fmt,
                                        Options = new EncodingOptions
                                        {
                                            Width = Math.Max(20, (int)ew),
                                            Height = Math.Max(20, (int)eh),
                                            Margin = 0,
                                            PureBarcode = (fmt == BarcodeFormat.QR_CODE || !el.ShowBarcodeText)
                                        }
                                    };
                                    using (var bc = writer.Write(val))
                                    {
                                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                                        if (fmt == BarcodeFormat.QR_CODE || fmt == BarcodeFormat.DATA_MATRIX)
                                        {
                                            float side = Math.Min(ew, eh);
                                            g.DrawImage(bc, ex + (ew - side) / 2f, ey + (eh - side) / 2f, side, side);
                                        }
                                        else
                                        {
                                            g.DrawImage(bc, ex, ey, ew, eh);
                                        }
                                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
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
                                    RenderLinkedTable(g, el, ex, ey, ew, eh, dailySerial, dpmm, boardOptions);
                                }
                            }
                            finally
                            {
                                g.Restore(state);
                            }
                        }
                    }
                }

                // 카드의 목표 용지 규격(dstW×dstH)이 원본 .lbm 규격(srcW×srcH)과 다르면 원본 비율을 유지해 중앙 정렬 맞춤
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

        private static void RenderLinkedTable(Graphics g, TemplateElement el, float x, float y, float w, float h, int dailySerial, double dpmm, TouchPadData boardOptions = null)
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

            if (el.IsFilled)
            {
                using (var shade = new SolidBrush(Color.FromArgb(230, 230, 230)))
                {
                    g.FillRectangle(shade, x, y, w, rowH);
                }
            }

            using (var pen = new Pen(Color.Black, Math.Max(1f, (float)(el.LineWidth * dpmm))))
            {
                g.DrawRectangle(pen, x, y, w, h);
                for (int r = 1; r < rows; r++) g.DrawLine(pen, x, y + rowH * r, x + w, y + rowH * r);
                for (int c = 1; c < cols; c++) g.DrawLine(pen, colX[c], y, colX[c], y + h);
            }

            if (el.TableData == null) return;
            for (int r = 0; r < rows && r < el.TableData.Length; r++)
            {
                if (el.TableData[r] == null) continue;
                for (int c = 0; c < cols && c < el.TableData[r].Length; c++)
                {
                    string txt = ResolveMacros(el.TableData[r][c] ?? "", dailySerial, boardOptions);
                    if (string.IsNullOrWhiteSpace(txt)) continue;

                    var cellStyle = el.GetCellResolvedStyle(r, c);
                    float fPx = (float)Math.Max(9, (cellStyle.FontSize > 0 ? cellStyle.FontSize : 9) * dpmm * 0.352778 * 1.1);
                    FontStyle fs = cellStyle.IsBold ? FontStyle.Bold : FontStyle.Regular;
                    string fName = !string.IsNullOrEmpty(cellStyle.FontName) ? cellStyle.FontName : (string.IsNullOrEmpty(el.FontName) ? "맑은 고딕" : el.FontName);
                    using (var f = new Font(fName, fPx, fs, GraphicsUnit.Pixel))
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                    {
                        if (string.Equals(cellStyle.Alignment, "LEFT", StringComparison.OrdinalIgnoreCase)) sf.Alignment = StringAlignment.Near;
                        else if (string.Equals(cellStyle.Alignment, "RIGHT", StringComparison.OrdinalIgnoreCase)) sf.Alignment = StringAlignment.Far;

                        var cellRect = new RectangleF(colX[c] + 2, y + rowH * r + 1, Math.Max(4, colX[c + 1] - colX[c] - 4), Math.Max(4, rowH - 2));
                        g.DrawString(txt, f, Brushes.Black, cellRect, sf);
                    }
                }
            }
        }
    }
}
