using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace BarcodePrint.Model.Addons.Ribbon
{
    /// <summary>
    /// 화환·근조 리본 전용 정통 세로쓰기(Auto-Fit & 문장부호 보정) 비트맵 렌더링 엔진
    /// </summary>
    public static class RibbonRenderEngine
    {
        private static readonly Dictionary<char, char> VerticalGlyphMap = new Dictionary<char, char>
        {
            ['('] = '︵',
            [')'] = '︶',
            ['['] = '︹',
            [']'] = '︺',
            ['{'] = '︷',
            ['}'] = '︸',
            ['<'] = '︿',
            ['>'] = '﹀',
            ['-'] = '│',
            ['~'] = '│'
        };

        /// <summary>
        /// 리본 1줄(좌측 또는 우측)을 지정된 DPI (미리보기는 낮은 DPI, 인쇄는 203/300DPI)로 렌더링
        /// </summary>
        public static Bitmap RenderSingleRibbon(
            RibbonProjectModel model,
            bool isRightPhraseSide,
            double pixelsPerMm,
            bool drawMarginGuides = false)
        {
            int wPx = Math.Max(40, (int)Math.Round(model.RibbonWidthMm * pixelsPerMm));
            int hPx = Math.Max(200, (int)Math.Round(model.RibbonLengthMm * pixelsPerMm));

            var bmp = new Bitmap(wPx, hPx, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                double topPx = Math.Max(0, model.GetEffectiveTopMargin(isRightPhraseSide) * pixelsPerMm);
                double botPx = Math.Max(0, model.BottomMarginMm * pixelsPerMm);
                // 좌우 여백은 리본 폭의 최대 5% (기본 2.5mm) 이내로 제한해 인쇄 가능 폭을 최대한 넓게 확보
                double effectiveSideMm = Math.Min(Math.Max(1.5, model.SideMarginMm), model.RibbonWidthMm * 0.05);
                double sidePx = Math.Max(2, effectiveSideMm * pixelsPerMm);

                if (topPx + botPx >= hPx - 40)
                {
                    topPx = hPx * 0.1;
                    botPx = hPx * 0.1;
                }

                double availW = Math.Max(20, wPx - sidePx * 2);
                double availH = Math.Max(40, hPx - topPx - botPx);

                if (drawMarginGuides)
                {
                    using (var guidePen = new Pen(Color.FromArgb(140, 59, 130, 246), 1f) { DashStyle = DashStyle.Dash })
                    {
                        g.DrawLine(guidePen, 0, (float)topPx, wPx, (float)topPx);
                        g.DrawLine(guidePen, 0, (float)(hPx - botPx), wPx, (float)(hPx - botPx));
                    }
                }

                if (isRightPhraseSide)
                {
                    DrawVerticalTextColumn(
                        g,
                        model.RightPhrase,
                        model.FontFamilyName,
                        model.IsBold,
                        model.GetEffectiveFontScale(true),
                        model.GetEffectiveStretch(true),
                        model.GetEffectiveSpacing(true),
                        (float)sidePx,
                        (float)topPx,
                        (float)availW,
                        (float)availH);
                }
                else
                {
                    double leftScale = model.GetEffectiveFontScale(false);
                    double leftStretch = model.GetEffectiveStretch(false);
                    double leftSpacing = model.GetEffectiveSpacing(false);

                    if (model.UseTwoColumnSender && !string.IsNullOrWhiteSpace(model.LeftSenderSub))
                    {
                        // 정통 화환 리본 2열 병렬 (우→좌 세로쓰기):
                        // - 우측 열: 소속/회사명 (LeftSenderMain) — 상단부터 시작
                        // - 좌측 열: 직함/성명 (LeftSenderSub) — 우측 열보다 살짝 아래(12%)부터 하단까지 배치
                        float outerSide = (float)Math.Max(2.0, wPx * 0.03);
                        float innerW = Math.Max(20f, wPx - outerSide * 2f);
                        float colGap = Math.Max(4f, innerW * 0.08f);
                        float colW = (innerW - colGap) * 0.5f;

                        // 우측 열: 소속/단체명 (상단~하단 90% 영역)
                        DrawVerticalTextColumn(
                            g,
                            model.LeftSenderMain,
                            model.FontFamilyName,
                            model.IsBold,
                            leftScale,
                            leftStretch,
                            leftSpacing,
                            outerSide + colW + colGap,
                            (float)topPx,
                            colW,
                            (float)(availH * 0.90));

                        // 좌측 열: 직함/성명 (약간 내려서 시작 ~ 하단 끝)
                        float subTopOffset = (float)(availH * 0.12);
                        DrawVerticalTextColumn(
                            g,
                            model.LeftSenderSub,
                            model.FontFamilyName,
                            model.IsBold,
                            leftScale,
                            leftStretch,
                            leftSpacing,
                            outerSide,
                            (float)topPx + subTopOffset,
                            colW,
                            (float)(availH - subTopOffset));
                    }
                    else
                    {
                        DrawVerticalTextColumn(
                            g,
                            model.LeftSenderMain,
                            model.FontFamilyName,
                            model.IsBold,
                            leftScale,
                            leftStretch,
                            leftSpacing,
                            (float)sidePx,
                            (float)topPx,
                            (float)availW,
                            (float)availH);
                    }
                }
            }

            return bmp;
        }

        private static void DrawVerticalTextColumn(
            Graphics g,
            string rawText,
            string fontFamilyName,
            bool isBold,
            double fontScaleRatio,
            double stretchRatio,
            double letterSpacingRatio,
            float areaX,
            float areaY,
            float areaW,
            float areaH)
        {
            string clean = (rawText ?? "").Replace("\r", "").Replace("\n", "").Trim();
            if (clean.Length == 0) return;

            var tokens = new List<char>(clean.Length);
            foreach (char ch in clean)
            {
                if (ch == ' ') continue;
                tokens.Add(VerticalGlyphMap.TryGetValue(ch, out char mapped) ? mapped : ch);
            }
            if (tokens.Count == 0) return;

            int n = tokens.Count;
            double safeStretch = Math.Max(0.3, Math.Min(3.0, stretchRatio > 0 ? stretchRatio : 1.0));
            // 폰트 크기는 상한선 제한 없이 사용자 지정 배율 그대로 적용 (최소 10%만 방어)
            double safeFontScale = Math.Max(0.1, fontScaleRatio > 0 ? fontScaleRatio : 1.0);
            double safeSpacing = Math.Max(0.2, Math.Min(1.5, letterSpacingRatio > 0 ? letterSpacingRatio : 1.0));

            // 1. 가로 폭 및 세로 높이 기준 Auto-Fit 후 사용자 배율(상한 무제한) 적용
            float maxFontByW = areaW * 0.94f;
            float maxFontByH = (areaH / n) * 0.88f / (float)safeStretch;
            float baseFontPx = Math.Min(maxFontByW, maxFontByH);
            float fontSizePx = Math.Max(8f, baseFontPx * (float)safeFontScale);

            FontStyle style = isBold ? FontStyle.Bold : FontStyle.Regular;

            using (var font = CreateSafeFont(fontFamilyName, fontSizePx, style))
            using (var sf = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags |= StringFormatFlags.NoClip | StringFormatFlags.MeasureTrailingSpaces;

                // 실제 글자 높이 측정으로 상/하 여백 경계(하단 여백 0mm 포함) 밖 이탈 방지
                float maxMeasuredH = fontSizePx;
                for (int i = 0; i < n; i++)
                {
                    var m = g.MeasureString(tokens[i].ToString(), font, PointF.Empty, sf);
                    if (m.Height > maxMeasuredH) maxMeasuredH = m.Height;
                }

                float effectiveGlyphH = maxMeasuredH * (float)safeStretch;
                float halfGlyphH = Math.Min(areaH * 0.48f, effectiveGlyphH * 0.52f);
                float minCenterY = areaY + halfGlyphH;
                float maxCenterY = areaY + areaH - halfGlyphH;
                if (maxCenterY < minCenterY)
                {
                    minCenterY = areaY + areaH / 2f;
                    maxCenterY = minCenterY;
                }

                // 글자 간격(자간) 비율 적용: 100% = 여백 구간 균등 분배, <100% = 중앙 기준 촘촘하게, >100% = 넓게
                float fullSpan = maxCenterY - minCenterY;
                float effectiveSpan = fullSpan * (float)safeSpacing;
                float midY = (minCenterY + maxCenterY) / 2f;
                float firstCenterY = midY - effectiveSpan / 2f;
                float stepY = n > 1 ? effectiveSpan / (n - 1) : 0f;

                float maxAllowedW = areaW * 0.96f;
                float centerX = areaX + areaW / 2f;

                for (int i = 0; i < n; i++)
                {
                    char ch = tokens[i];
                    string s = ch.ToString();
                    float centerY = n == 1 ? midY : (firstCenterY + stepY * i);
                    SizeF measured = g.MeasureString(s, font, PointF.Empty, sf);

                    var state = g.Save();
                    g.TranslateTransform(centerX, centerY);

                    bool isAscii = ch <= 0x7F && char.IsLetterOrDigit(ch);
                    if (isAscii)
                    {
                        float fitScale = (measured.Height > maxAllowedW && measured.Height > 1f)
                            ? (maxAllowedW / measured.Height)
                            : 1f;
                        if (fitScale < 1f)
                        {
                            g.ScaleTransform(fitScale, fitScale);
                        }
                        g.RotateTransform(90f);
                    }
                    else
                    {
                        // 가로 폭이 열/리본 폭을 초과해 우측이 잘리거나 옆 열과 겹치지 않도록 X축만 정밀 클램핑
                        float scaleX = (measured.Width > maxAllowedW && measured.Width > 1f)
                            ? (maxAllowedW / measured.Width)
                            : 1f;
                        float scaleY = (float)safeStretch;
                        if (Math.Abs(scaleX - 1f) > 0.005f || Math.Abs(scaleY - 1f) > 0.005f)
                        {
                            g.ScaleTransform(scaleX, scaleY);
                        }
                    }

                    g.DrawString(s, font, Brushes.Black, 0, 0, sf);
                    g.Restore(state);
                }
            }
        }

        private static Font CreateSafeFont(string familyName, float sizePx, FontStyle style)
        {
            var loc = BarcodePrint.Services.LocalizationService.Instance;
            try
            {
                return new Font(string.IsNullOrWhiteSpace(familyName) ? loc.DefaultRibbonFontName : familyName, sizePx, style, GraphicsUnit.Pixel);
            }
            catch
            {
                return new Font(loc.DefaultUiFontName, sizePx, style, GraphicsUnit.Pixel);
            }
        }
    }
}
