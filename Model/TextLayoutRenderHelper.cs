using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace BarcodePrint.Model
{
    public sealed class SpacedTextLine
    {
        public List<FormattedText> CharFts { get; } = new List<FormattedText>();
        public List<double> CharXPositions { get; } = new List<double>();
        public double WidthPx { get; set; }
    }

    public sealed class SpacedTextLayout
    {
        public List<SpacedTextLine> Lines { get; } = new List<SpacedTextLine>();
        public double MaxLineWidthPx { get; set; }
        public double LineHeightPx { get; set; }
        public double NaturalLineHeightPx { get; set; }
        public double TotalHeightPx { get; set; }
        public bool IsWrapped { get; set; }
    }

    /// <summary>
    /// 미리보기(96 DPI)와 실제 인쇄(203/300 DPI)가 동일한 자간(LetterSpacing) 계산 및
    /// 줄바꿈/정렬 규칙을 공유하도록 통합한 텍스트 레이아웃/렌더링 헬퍼.
    /// </summary>
    public static class TextLayoutRenderHelper
    {
        public const double ScreenDpi = 96.0;
        public const double ScreenDotsPerMm = 96.0 / 25.4;

        public static double GetCharAdvance(double charWidth, double extraSpacingPx)
        {
            if (extraSpacingPx >= 0)
            {
                return charWidth + extraSpacingPx;
            }
            return Math.Max(charWidth * 0.15, charWidth + extraSpacingPx);
        }

        public static SpacedTextLayout ComputeLayout(
            string text,
            Typeface typeface,
            double targetPxSize,
            double scale,
            double effLineSpacing,
            double letterSpacing,
            double maxContentWPx,
            Brush brush,
            bool isUnderline)
        {
            var layout = new SpacedTextLayout();
            Brush safeBrush = brush ?? Brushes.Black;
            double safeScale = Math.Max(0.1, scale);
            double safePxSize = Math.Max(1.0 * safeScale, targetPxSize);

            var ftMetric = new FormattedText(
                "Ag",
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                typeface,
                safePxSize,
                safeBrush,
                1.0);

            double naturalLineHeightPx = ftMetric.Height;
            double lineHeightPx = (effLineSpacing > 0 && Math.Abs(effLineSpacing - 1.0) > 0.001)
                ? (safePxSize * effLineSpacing)
                : naturalLineHeightPx;

            layout.NaturalLineHeightPx = naturalLineHeightPx;
            layout.LineHeightPx = lineHeightPx;

            double extraCharSpacingPx = safePxSize * letterSpacing;
            double wrapTolPx = 2.0 * safeScale;

            string[] rawLines = (text ?? string.Empty).Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
            foreach (string rawLine in rawLines)
            {
                if (string.IsNullOrEmpty(rawLine))
                {
                    layout.Lines.Add(new SpacedTextLine { WidthPx = 0.0 });
                    continue;
                }

                var curLine = new SpacedTextLine();
                double curWidth = 0.0;
                double nextX = 0.0;

                for (int ci = 0; ci < rawLine.Length; ci++)
                {
                    var ftChar = new FormattedText(
                        rawLine[ci].ToString(),
                        CultureInfo.CurrentCulture,
                        FlowDirection.LeftToRight,
                        typeface,
                        safePxSize,
                        safeBrush,
                        1.0);

                    if (isUnderline)
                    {
                        ftChar.SetTextDecorations(TextDecorations.Underline);
                    }

                    // 공백(' ')의 너비가 0으로 계산되지 않도록 WidthIncludingTrailingWhitespace 사용
                    double charW = ftChar.WidthIncludingTrailingWhitespace;
                    double charX = (curLine.CharFts.Count == 0) ? 0.0 : nextX;
                    double tentativeWidth = Math.Max(curWidth, charX + charW);

                    if (curLine.CharFts.Count > 0 && maxContentWPx > 0 && tentativeWidth > maxContentWPx + wrapTolPx)
                    {
                        curLine.WidthPx = curWidth;
                        layout.Lines.Add(curLine);

                        curLine = new SpacedTextLine();
                        charX = 0.0;
                        curWidth = charW;
                        nextX = GetCharAdvance(charW, extraCharSpacingPx);
                    }
                    else
                    {
                        curWidth = tentativeWidth;
                        nextX = charX + GetCharAdvance(charW, extraCharSpacingPx);
                    }

                    curLine.CharFts.Add(ftChar);
                    curLine.CharXPositions.Add(charX);
                }

                curLine.WidthPx = curWidth;
                layout.Lines.Add(curLine);
            }

            double maxLineW = 0.0;
            foreach (var line in layout.Lines)
            {
                if (line.WidthPx > maxLineW)
                {
                    maxLineW = line.WidthPx;
                }
            }

            layout.MaxLineWidthPx = maxLineW;
            layout.TotalHeightPx = Math.Max(1, layout.Lines.Count) * lineHeightPx;
            layout.IsWrapped = layout.Lines.Count > 1;
            return layout;
        }

        public static void MeasureSpacedText(
            string text,
            Typeface typeface,
            double fontSizePx,
            double scaleX,
            double lineSpacing,
            double letterSpacing,
            double requestedWidthMm,
            double mmToPx,
            out double finalWidthPx,
            out double finalHeightPx,
            out bool isWrapped)
        {
            double effScaleX = (scaleX > 0) ? scaleX : 1.0;
            double effLineSpacing = (lineSpacing > 0) ? lineSpacing : 1.0;
            double baseFontPx = Math.Max(1.0, fontSizePx);
            double minCharWPx = (baseFontPx * 1.1) * effScaleX;

            if (requestedWidthMm > 0)
            {
                double reqWPx = Math.Max(minCharWPx, requestedWidthMm * mmToPx);
                double maxContentWPx = Math.Max(1.0, reqWPx / effScaleX);
                var layout = ComputeLayout(text, typeface, baseFontPx, 1.0, effLineSpacing, letterSpacing, maxContentWPx, Brushes.Black, false);
                finalWidthPx = reqWPx;
                finalHeightPx = layout.TotalHeightPx;
                isWrapped = layout.IsWrapped;
            }
            else
            {
                var layout = ComputeLayout(text, typeface, baseFontPx, 1.0, effLineSpacing, letterSpacing, 0.0, Brushes.Black, false);
                finalWidthPx = Math.Max(4.0, layout.MaxLineWidthPx * effScaleX);
                finalHeightPx = layout.TotalHeightPx;
                isWrapped = layout.IsWrapped;
            }
        }

        public static void DrawSpacedText(
            DrawingContext dc,
            string text,
            double fontSizePt,
            double leftPx,
            double topPx,
            double dotsPerMm,
            Brush brush,
            string fontName = "맑은 고딕",
            bool isBold = true,
            bool isItalic = false,
            double cellWidthMm = 0,
            string align = "CENTER",
            double cellHeightMm = 0,
            double cellPaddingMm = 0,
            bool isUnderline = false,
            double fontScaleX = 1.0,
            double lineSpacing = 1.0,
            double letterSpacing = 0.0,
            bool isMirrored = false,
            bool isInverse = false)
        {
            if (string.IsNullOrEmpty(text) || dc == null) return;

            double scale = dotsPerMm / ScreenDotsPerMm;
            double baseFontPx = Math.Max(1.0, (fontSizePt > 0 ? fontSizePt : 10.0) * 1.35);
            double targetPxSize = baseFontPx * scale;
            double effScaleX = (fontScaleX > 0) ? fontScaleX : 1.0;
            double effLineSpacing = (lineSpacing > 0) ? lineSpacing : 1.0;

            string familyName = string.IsNullOrWhiteSpace(fontName) ? "맑은 고딕" : fontName;
            var style = isItalic ? FontStyles.Italic : FontStyles.Normal;
            var weight = isBold ? FontWeights.Bold : FontWeights.Normal;
            var typeface = new Typeface(new FontFamily(familyName), style, weight, FontStretches.Normal);
            Brush effectiveBrush = isInverse ? Brushes.White : (brush ?? Brushes.Black);

            double boxWidthPx = cellWidthMm > 0 ? (cellWidthMm * dotsPerMm) : 0.0;
            double boxHeightPx = cellHeightMm > 0 ? (cellHeightMm * dotsPerMm) : 0.0;
            double padPx = cellPaddingMm > 0 ? (cellPaddingMm * dotsPerMm) : 0.0;
            double maxContentWPx = boxWidthPx > 0 ? Math.Max(1.0, (boxWidthPx - padPx * 2.0) / effScaleX) : 0.0;

            var layout = ComputeLayout(
                text,
                typeface,
                targetPxSize,
                scale,
                effLineSpacing,
                letterSpacing,
                maxContentWPx,
                effectiveBrush,
                isUnderline);

            double visualBoxW = boxWidthPx > 0 ? boxWidthPx : (layout.MaxLineWidthPx * effScaleX);
            double visualBoxH = boxHeightPx > 0 ? boxHeightPx : layout.TotalHeightPx;

            bool pushedMirror = false;
            bool pushedScale = false;
            try
            {
                if (isMirrored)
                {
                    dc.PushTransform(new ScaleTransform(-1.0, 1.0, leftPx + (visualBoxW / 2.0), topPx));
                    pushedMirror = true;
                }

                if (isInverse)
                {
                    dc.DrawRectangle(Brushes.Black, null, new Rect(leftPx, topPx, visualBoxW, visualBoxH));
                }

                if (Math.Abs(effScaleX - 1.0) > 0.001)
                {
                    dc.PushTransform(new ScaleTransform(effScaleX, 1.0, leftPx, topPx));
                    pushedScale = true;
                }

                double contentLeft = leftPx + (boxWidthPx > 0 ? (padPx / effScaleX) : 0.0);
                double alignSpan = boxWidthPx > 0 ? maxContentWPx : layout.MaxLineWidthPx;
                double currentY = boxHeightPx > 0
                    ? (topPx + Math.Max(0.0, (boxHeightPx - layout.TotalHeightPx) / 2.0))
                    : topPx;
                double lineYOffset = (layout.LineHeightPx - layout.NaturalLineHeightPx) / 2.0;

                string normAlign = (align ?? "LEFT").ToUpperInvariant();
                foreach (var line in layout.Lines)
                {
                    if (line.CharFts.Count > 0)
                    {
                        double lineStartX = contentLeft;
                        if (normAlign == "CENTER")
                        {
                            lineStartX = contentLeft + (alignSpan - line.WidthPx) / 2.0;
                        }
                        else if (normAlign == "RIGHT")
                        {
                            lineStartX = contentLeft + (alignSpan - line.WidthPx);
                        }

                        for (int i = 0; i < line.CharFts.Count; i++)
                        {
                            dc.DrawText(line.CharFts[i], new Point(lineStartX + line.CharXPositions[i], currentY + lineYOffset));
                        }
                    }

                    currentY += layout.LineHeightPx;
                }
            }
            finally
            {
                if (pushedScale)
                {
                    dc.Pop();
                }
                if (pushedMirror)
                {
                    dc.Pop();
                }
            }
        }
    }

    /// <summary>
    /// 캔버스 미리보기에서 자간이 적용된 텍스트를 인쇄 엔진(DrawSpacedText)과 1:1 동일하게 렌더링하는 WPF 요소.
    /// </summary>
    public sealed class SpacedTextElement : FrameworkElement
    {
        public string Text { get; set; } = string.Empty;
        public string FontName { get; set; } = "맑은 고딕";
        public double FontSizePt { get; set; } = 10.0;
        public bool IsBold { get; set; }
        public bool IsItalic { get; set; }
        public bool IsUnderline { get; set; }
        public Brush Foreground { get; set; } = Brushes.Black;
        public string Alignment { get; set; } = "LEFT";
        public double FontScaleX { get; set; } = 1.0;
        public double LineSpacing { get; set; } = 1.0;
        public double LetterSpacing { get; set; } = 0.0;
        public double CellPaddingMm { get; set; } = 0.0;
        public double FixedWidthMm { get; set; } = 0.0;
        public bool UseActualWidthAsFixed { get; set; } = false;

        public SpacedTextElement()
        {
            IsHitTestVisible = false;
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            if (string.IsNullOrEmpty(Text)) return;

            double cellWidthMm = UseActualWidthAsFixed
                ? (ActualWidth / TextLayoutRenderHelper.ScreenDotsPerMm)
                : (FixedWidthMm > 0 ? FixedWidthMm : 0.0);
            double cellHeightMm = ActualHeight > 0
                ? (ActualHeight / TextLayoutRenderHelper.ScreenDotsPerMm)
                : 0.0;

            TextLayoutRenderHelper.DrawSpacedText(
                drawingContext,
                Text,
                FontSizePt,
                0.0,
                0.0,
                TextLayoutRenderHelper.ScreenDotsPerMm,
                Foreground,
                FontName,
                IsBold,
                IsItalic,
                cellWidthMm,
                Alignment,
                cellHeightMm,
                CellPaddingMm,
                IsUnderline,
                FontScaleX,
                LineSpacing,
                LetterSpacing,
                isMirrored: false,
                isInverse: false);
        }
    }
}
