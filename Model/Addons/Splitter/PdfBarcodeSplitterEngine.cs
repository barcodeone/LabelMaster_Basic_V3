using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using ZXing;
using ZXing.Common;

namespace BarcodePrint.Model.Addons.Splitter
{
    public sealed class AutoDetectGridResult
    {
        public double Top { get; set; }
        public double Bottom { get; set; }
        public double Left { get; set; }
        public double Right { get; set; }
        public int SuggestedCols { get; set; }
        public int SuggestedRows { get; set; }
        public int? EstimatedFullSheetRows { get; set; }
    }

    public sealed class AlignedGridResult
    {
        public double TopMarginRatio { get; set; }
        public double BottomMarginRatio { get; set; }
        public double LeftMarginRatio { get; set; }
        public double RightMarginRatio { get; set; }
        public List<double> RowSplits { get; set; } = new List<double>();
        public List<double> ColSplits { get; set; } = new List<double>();
    }

    public sealed class GridClippingCheckResult
    {
        public bool IsClipped { get; set; }
        public int DetectedRows { get; set; }
        public int CuttingLinesCount { get; set; }
    }

    /// <summary>
    /// Mac Barcode_Split의 PdfBarcodeSplitterEngine을 C# GDI+ unsafe LockBits 고속 처리로 이식한 분할·보정·합성 엔진
    /// </summary>
    public static class PdfBarcodeSplitterEngine
    {
        public static AutoDetectGridResult AutoDetectMarginsAndGrid(Bitmap preview)
        {
            if (preview == null || preview.Width <= 20 || preview.Height <= 20) return null;

            int w = preview.Width;
            int h = preview.Height;
            int[] colInk = new int[w];
            int[] rowInk = new int[h];
            int minX = w, maxX = 0, minY = h, maxY = 0;

            BitmapData bd = preview.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                unsafe
                {
                    byte* ptr = (byte*)bd.Scan0;
                    int stride = bd.Stride;
                    int edgeMargin = 4;
                    for (int y = edgeMargin; y < h - edgeMargin; y++)
                    {
                        byte* row = ptr + y * stride;
                        for (int x = edgeMargin; x < w - edgeMargin; x++)
                        {
                            int idx = x * 4;
                            byte b = row[idx];
                            byte g = row[idx + 1];
                            byte r = row[idx + 2];
                            if (r < 230 || g < 230 || b < 230)
                            {
                                if (x < minX) minX = x;
                                if (x > maxX) maxX = x;
                                if (y < minY) minY = y;
                                if (y > maxY) maxY = y;
                                colInk[x]++;
                                rowInk[y]++;
                            }
                        }
                    }
                }
            }
            finally
            {
                preview.UnlockBits(bd);
            }

            if (minX >= maxX || minY >= maxY) return null;

            int detectedCols = CountInkClusters(colInk, minX, maxX, Math.Max(8, w / 55), w / 12);
            int detectedRows = CountInkClusters(rowInk, minY, maxY, Math.Max(12, h / 55), h / 35);

            double padRatio = 0.008;
            double leftRatio = Math.Max(0.025, Math.Min(0.35, (double)minX / w - padRatio));
            double rightRatio = Math.Max(0.025, Math.Min(0.35, (double)(w - 1 - maxX) / w - padRatio));
            double topRatio = Math.Max(0.020, Math.Min(0.35, (double)minY / h - padRatio));
            double bottomRatio = Math.Max(0.020, Math.Min(0.45, (double)(h - 1 - maxY) / h - padRatio));

            int? estimatedFullSheetRows = null;
            if (detectedRows >= 2)
            {
                double rowSpan = (double)(maxY - minY) / h;
                double pitch = rowSpan / (detectedRows - 1);
                if (pitch > 0.05 && pitch < 0.25)
                {
                    int fullRows = (int)Math.Round(0.92 / pitch);
                    if (fullRows >= detectedRows && fullRows <= 16)
                    {
                        estimatedFullSheetRows = fullRows;
                    }
                }
            }

            return new AutoDetectGridResult
            {
                Top = Math.Round(topRatio, 3),
                Bottom = Math.Round(bottomRatio, 3),
                Left = Math.Round(leftRatio, 3),
                Right = Math.Round(rightRatio, 3),
                SuggestedCols = Math.Max(1, Math.Min(8, detectedCols)),
                SuggestedRows = Math.Max(1, detectedRows),
                EstimatedFullSheetRows = estimatedFullSheetRows
            };
        }

        public static AlignedGridResult AutoAlignGridToBarcodes(Bitmap pageImage, int rows, int cols)
        {
            if (pageImage == null || pageImage.Width <= 50 || pageImage.Height <= 50 || rows < 1 || cols < 1)
                return null;

            int w = pageImage.Width;
            int h = pageImage.Height;
            int[] rowInks = new int[h];
            int[] colInks = new int[w];

            BitmapData bd = pageImage.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                unsafe
                {
                    byte* ptr = (byte*)bd.Scan0;
                    int stride = bd.Stride;
                    for (int y = 4; y < h - 4; y++)
                    {
                        byte* row = ptr + y * stride;
                        for (int x = 4; x < w - 4; x++)
                        {
                            int idx = x * 4;
                            int lum = (row[idx + 2] * 299 + row[idx + 1] * 587 + row[idx] * 114) / 1000;
                            if (lum < 210)
                            {
                                rowInks[y]++;
                                colInks[x]++;
                            }
                        }
                    }
                }
            }
            finally
            {
                pageImage.UnlockBits(bd);
            }

            // 1. 행 클러스터 감지
            var rawRowClusters = new List<(int start, int end)>();
            bool inCluster = false;
            int startY = 0;
            int rowThreshold = Math.Max(15, w / 50);
            for (int y = 0; y < h; y++)
            {
                if (rowInks[y] > rowThreshold)
                {
                    if (!inCluster) { inCluster = true; startY = y; }
                }
                else if (inCluster)
                {
                    inCluster = false;
                    if (y - startY > 8) rawRowClusters.Add((startY, y));
                }
            }
            if (inCluster && h - startY > 8) rawRowClusters.Add((startY, h));

            var mergedRowClusters = new List<(int start, int end)>();
            int maxGapMerge = (int)(h * 0.04);
            foreach (var c in rawRowClusters)
            {
                if (mergedRowClusters.Count > 0 && c.start - mergedRowClusters[mergedRowClusters.Count - 1].end < maxGapMerge)
                {
                    var last = mergedRowClusters[mergedRowClusters.Count - 1];
                    mergedRowClusters[mergedRowClusters.Count - 1] = (last.start, c.end);
                }
                else
                {
                    mergedRowClusters.Add(c);
                }
            }

            if (mergedRowClusters.Count == 0 || mergedRowClusters.Count > rows || mergedRowClusters.Count < Math.Max(2, Math.Min(rows, 3)))
                return null;

            var rowCenters = mergedRowClusters.Select(c => (c.start + c.end) / (2.0 * h)).ToList();
            if (rowCenters.Count >= 2 && rowCenters.Count != rows)
            {
                double pitch = (rowCenters.Last() - rowCenters.First()) / (rowCenters.Count - 1);
                double projectedLast = rowCenters.First() + (rows - 1) * pitch;
                if (projectedLast > 0.985) return null;
                rowCenters = Enumerable.Range(0, rows).Select(i => rowCenters.First() + i * pitch).ToList();
            }
            else if (rowCenters.Count == 1 && rows > 1)
            {
                return null;
            }

            var rowMidpoints = new List<double>();
            if (rows > 1 && rowCenters.Count >= rows)
            {
                for (int i = 0; i < rows - 1; i++)
                    rowMidpoints.Add((rowCenters[i] + rowCenters[i + 1]) / 2.0);
            }
            else if (rows > 1)
            {
                for (int i = 1; i < rows; i++)
                    rowMidpoints.Add((double)i / rows);
            }

            double halfH0 = (rows > 1 && rowMidpoints.Count > 0) ? (rowMidpoints[0] - rowCenters[0]) : 0.045;
            double topAbs = Math.Max(0.005, Math.Min(0.35, rowCenters[0] - halfH0));
            double halfHLast = (rows > 1 && rowMidpoints.Count >= rows - 1) ? (rowCenters[rows - 1] - rowMidpoints[rows - 2]) : 0.045;
            double btmAbs = Math.Min(0.995, Math.Max(topAbs + 0.1, rowCenters[Math.Min(rows - 1, rowCenters.Count - 1)] + halfHLast));
            double bottomAbsMargin = Math.Max(0.005, Math.Min(0.35, 1.0 - btmAbs));

            double gridH = Math.Max(0.05, 1.0 - topAbs - bottomAbsMargin);
            var rowSplits = rowMidpoints.Select(m => Math.Round(Math.Min(0.999, Math.Max(0.001, (m - topAbs) / gridH)), 4)).ToList();

            // 2. 열 클러스터 감지
            var rawColClusters = new List<(int start, int end)>();
            bool inColCluster = false;
            int startX = 0;
            int colThreshold = Math.Max(15, h / 60);
            for (int x = 0; x < w; x++)
            {
                if (colInks[x] > colThreshold)
                {
                    if (!inColCluster) { inColCluster = true; startX = x; }
                }
                else if (inColCluster)
                {
                    inColCluster = false;
                    if (x - startX > 8) rawColClusters.Add((startX, x));
                }
            }
            if (inColCluster && w - startX > 8) rawColClusters.Add((startX, w));

            var mergedColClusters = new List<(int start, int end)>();
            int maxColGapMerge = (int)(w * 0.065);
            foreach (var c in rawColClusters)
            {
                if (mergedColClusters.Count > 0 && c.start - mergedColClusters[mergedColClusters.Count - 1].end < maxColGapMerge)
                {
                    var last = mergedColClusters[mergedColClusters.Count - 1];
                    mergedColClusters[mergedColClusters.Count - 1] = (last.start, c.end);
                }
                else
                {
                    mergedColClusters.Add(c);
                }
            }

            if (mergedColClusters.Count != cols) return null;

            var colCenters = mergedColClusters.Select(c => (c.start + c.end) / (2.0 * w)).ToList();
            double leftAbs, rightAbsMargin;
            var colSplits = new List<double>();

            if (cols > 1 && colCenters.Count >= 2)
            {
                double colPitch = (colCenters.Last() - colCenters.First()) / (cols - 1);
                double totalGridW = cols * colPitch;
                double colMid = (colCenters.First() + colCenters.Last()) / 2.0;
                double symmetricMargin = Math.Max(0.025, Math.Min(0.35, (1.0 - totalGridW) / 2.0));

                if (Math.Abs(colMid - 0.50) < 0.035)
                {
                    leftAbs = symmetricMargin;
                    rightAbsMargin = symmetricMargin;
                }
                else
                {
                    leftAbs = Math.Max(0.025, Math.Min(0.35, colMid - totalGridW / 2.0));
                    rightAbsMargin = Math.Max(0.025, Math.Min(0.35, 1.0 - (colMid + totalGridW / 2.0)));
                }
                for (int i = 1; i < cols; i++) colSplits.Add(Math.Round((double)i / cols, 4));
            }
            else
            {
                leftAbs = 0.030;
                rightAbsMargin = 0.030;
                for (int i = 1; i < cols; i++) colSplits.Add(Math.Round((double)i / cols, 4));
            }

            return new AlignedGridResult
            {
                TopMarginRatio = Math.Round(topAbs, 3),
                BottomMarginRatio = Math.Round(bottomAbsMargin, 3),
                LeftMarginRatio = Math.Round(leftAbs, 3),
                RightMarginRatio = Math.Round(rightAbsMargin, 3),
                RowSplits = rowSplits,
                ColSplits = colSplits
            };
        }

        public static GridClippingCheckResult CheckGridBoundaryClipping(Bitmap pageImage, GridSplitConfig config)
        {
            if (pageImage == null || pageImage.Width <= 20 || pageImage.Height <= 20)
                return new GridClippingCheckResult { IsClipped = false, DetectedRows = config.Rows, CuttingLinesCount = 0 };

            int w = pageImage.Width;
            int h = pageImage.Height;
            int[] rowInkCount = new int[h];
            int minY = h, maxY = 0;
            int cuttingLines = 0;

            int rows = Math.Max(1, config.Rows);
            var rowBounds = config.ResolvedRowBoundaries;
            double topY = h * config.TopMarginRatio;
            double botY = h * (1.0 - config.BottomMarginRatio);
            double gridH = Math.Max(10.0, botY - topY);

            BitmapData bd = pageImage.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                unsafe
                {
                    byte* ptr = (byte*)bd.Scan0;
                    int stride = bd.Stride;

                    for (int y = 4; y < h - 4; y++)
                    {
                        byte* row = ptr + y * stride;
                        for (int x = 4; x < w - 4; x++)
                        {
                            int idx = x * 4;
                            if (row[idx + 2] < 220 || row[idx + 1] < 220 || row[idx] < 220)
                            {
                                rowInkCount[y]++;
                                if (y < minY) minY = y;
                                if (y > maxY) maxY = y;
                            }
                        }
                    }

                    if (rows > 1)
                    {
                        int xStart = (int)(w * 0.05);
                        int xEnd = (int)(w * 0.95);
                        for (int r = 1; r < rows; r++)
                        {
                            int lineY = (int)Math.Round(topY + rowBounds[r] * gridH);
                            if (lineY < 0 || lineY >= h) continue;
                            byte* row = ptr + lineY * stride;
                            int darkCount = 0;
                            for (int x = xStart; x < xEnd; x++)
                            {
                                int idx = x * 4;
                                if (row[idx + 2] < 200 || row[idx + 1] < 200 || row[idx] < 200)
                                    darkCount++;
                            }
                            if (darkCount > 15) cuttingLines++;
                        }
                    }
                }
            }
            finally
            {
                pageImage.UnlockBits(bd);
            }

            int detectedRows = Math.Max(1, CountInkClusters(rowInkCount, minY, maxY, Math.Max(12, h / 55), h / 35));
            bool isClipped = (cuttingLines >= 1) || (detectedRows != config.Rows && cuttingLines > 0);
            return new GridClippingCheckResult
            {
                IsClipped = isClipped,
                DetectedRows = detectedRows,
                CuttingLinesCount = cuttingLines
            };
        }

        public static HashSet<string> DetectBlankCellsOnPage(Bitmap pageBmp, GridSplitConfig config)
        {
            var blanks = new HashSet<string>();
            if (pageBmp == null) return blanks;

            for (int r = 0; r < config.Rows; r++)
            {
                for (int c = 0; c < config.Columns; c++)
                {
                    var norm = config.NormalizedCellRect(r, c);
                    if (IsNormalizedCellBlank(pageBmp, norm))
                    {
                        blanks.Add($"{r}_{c}");
                    }
                }
            }
            return blanks;
        }

        public static bool IsNormalizedCellBlank(Bitmap pageBmp, RectangleF normRect)
        {
            if (pageBmp == null) return true;
            int w = pageBmp.Width;
            int h = pageBmp.Height;

            int x0 = Math.Max(0, (int)Math.Floor(normRect.Left * w));
            int y0 = Math.Max(0, (int)Math.Floor(normRect.Top * h));
            int cw = Math.Min(w - x0, (int)Math.Ceiling(normRect.Width * w));
            int ch = Math.Min(h - y0, (int)Math.Ceiling(normRect.Height * h));
            if (cw <= 4 || ch <= 4) return true;

            int insetX = Math.Max(1, cw / 20);
            int insetY = Math.Max(1, ch / 20);
            int darkPixels = 0;
            int totalPixels = cw * ch;

            BitmapData bd = pageBmp.LockBits(new Rectangle(x0, y0, cw, ch), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                unsafe
                {
                    byte* ptr = (byte*)bd.Scan0;
                    int stride = bd.Stride;
                    for (int y = insetY; y < ch - insetY; y++)
                    {
                        byte* row = ptr + y * stride;
                        for (int x = insetX; x < cw - insetX; x++)
                        {
                            int idx = x * 4;
                            if (row[idx + 2] < 200 || row[idx + 1] < 200 || row[idx] < 200)
                            {
                                darkPixels++;
                            }
                        }
                    }
                }
            }
            finally
            {
                pageBmp.UnlockBits(bd);
            }

            double ratio = (double)darkPixels / Math.Max(1, totalPixels);
            return ratio < 0.004;
        }

        public static List<CroppedBarcodeItem> AnalyzeDocumentCells(string pdfPath, GridSplitConfig config, IEnumerable<int> pageIndices = null)
        {
            var results = new List<CroppedBarcodeItem>();
            int totalPages = PdfRenderHelper.GetPdfPageCount(pdfPath);
            if (totalPages <= 0) return results;

            var targetPages = pageIndices != null ? pageIndices.ToList() : Enumerable.Range(0, totalPages).ToList();
            int globalIdx = 0;

            foreach (int pIdx in targetPages)
            {
                if (pIdx < 0 || pIdx >= totalPages) continue;
                using (Bitmap pageImg = PdfRenderHelper.RenderFullPageForSplit(pdfPath, pIdx, 1200))
                {
                    for (int r = 0; r < config.Rows; r++)
                    {
                        for (int c = 0; c < config.Columns; c++)
                        {
                            var normRect = config.NormalizedCellRect(r, c);
                            bool blank = pageImg != null && IsNormalizedCellBlank(pageImg, normRect);
                            if (config.SkipBlankCells && blank) continue;

                            results.Add(new CroppedBarcodeItem
                            {
                                GlobalIndex = globalIdx++,
                                SourcePdfPath = pdfPath,
                                SourcePageIndex = pIdx,
                                RowIndex = r,
                                ColIndex = c,
                                NormalizedRect = normRect,
                                IsBlank = blank,
                                IsSelected = !blank
                            });
                        }
                    }
                }
            }
            return results;
        }

        public static Bitmap ExtractTrimmedCellContent(
            Bitmap highResPageBmp,
            CroppedBarcodeItem item,
            bool autoTrimWhitespace = true,
            bool smartCenterText = true)
        {
            if (item.CustomImage != null)
            {
                return (Bitmap)item.CustomImage.Clone();
            }
            if (highResPageBmp == null) return null;

            int pw = highResPageBmp.Width;
            int ph = highResPageBmp.Height;
            var norm = item.NormalizedRect;

            int x = Math.Max(0, Math.Min(pw - 1, (int)Math.Round(norm.Left * pw)));
            int y = Math.Max(0, Math.Min(ph - 1, (int)Math.Round(norm.Top * ph)));
            int w = Math.Max(10, Math.Min(pw - x, (int)Math.Round(norm.Width * pw)));
            int h = Math.Max(10, Math.Min(ph - y, (int)Math.Round(norm.Height * ph)));

            Bitmap cellBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(cellBmp))
            {
                g.Clear(Color.White);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(highResPageBmp, new Rectangle(0, 0, w, h), new Rectangle(x, y, w, h), GraphicsUnit.Pixel);
            }

            if (autoTrimWhitespace)
            {
                var trimmed = TrimOuterWhitespace(cellBmp, 12);
                if (trimmed != null)
                {
                    cellBmp.Dispose();
                    cellBmp = trimmed;
                }
            }

            if (smartCenterText)
            {
                var centered = SmartCenterTextInCroppedCell(cellBmp);
                if (centered != null && !ReferenceEquals(centered, cellBmp))
                {
                    cellBmp.Dispose();
                    cellBmp = centered;
                }
            }

            return cellBmp;
        }

        public static Bitmap TrimOuterWhitespace(Bitmap image, int paddingPx = 8)
        {
            if (image == null || image.Width <= 10 || image.Height <= 10) return null;
            int w = image.Width;
            int h = image.Height;
            int minX = w, maxX = 0, minY = h, maxY = 0;

            BitmapData bd = image.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                unsafe
                {
                    byte* ptr = (byte*)bd.Scan0;
                    int stride = bd.Stride;
                    for (int y = 0; y < h; y++)
                    {
                        byte* row = ptr + y * stride;
                        for (int x = 0; x < w; x++)
                        {
                            int idx = x * 4;
                            if (row[idx + 2] < 235 || row[idx + 1] < 235 || row[idx] < 235)
                            {
                                if (x < minX) minX = x;
                                if (x > maxX) maxX = x;
                                if (y < minY) minY = y;
                                if (y > maxY) maxY = y;
                            }
                        }
                    }
                }
            }
            finally
            {
                image.UnlockBits(bd);
            }

            if (minX >= maxX || minY >= maxY) return null;

            int cropX = Math.Max(0, minX - paddingPx);
            int cropY = Math.Max(0, minY - paddingPx);
            int cropW = Math.Min(w - cropX, (maxX - minX + 1) + paddingPx * 2);
            int cropH = Math.Min(h - cropY, (maxY - minY + 1) + paddingPx * 2);

            var result = new Bitmap(cropW, cropH, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(result))
            {
                g.Clear(Color.White);
                g.DrawImage(image, new Rectangle(0, 0, cropW, cropH), new Rectangle(cropX, cropY, cropW, cropH), GraphicsUnit.Pixel);
            }
            return result;
        }

        public static Bitmap SmartCenterTextInCroppedCell(Bitmap image)
        {
            if (image == null || image.Width <= 30 || image.Height <= 30) return image;
            int w = image.Width;
            int h = image.Height;

            var bands = new List<(int startY, int endY, int minX, int maxX)>();
            BitmapData bd = image.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                unsafe
                {
                    byte* ptr = (byte*)bd.Scan0;
                    int stride = bd.Stride;
                    bool inBand = false;
                    int bandStartY = 0;

                    for (int y = 0; y < h; y++)
                    {
                        byte* row = ptr + y * stride;
                        int count = 0;
                        for (int x = 0; x < w; x++)
                        {
                            int idx = x * 4;
                            if (row[idx + 2] < 210 || row[idx + 1] < 210 || row[idx] < 210)
                            {
                                count++;
                            }
                        }

                        if (count > 0)
                        {
                            if (!inBand) { inBand = true; bandStartY = y; }
                        }
                        else if (inBand)
                        {
                            inBand = false;
                            if (y - bandStartY >= 4)
                            {
                                int bMinX = w, bMaxX = 0;
                                for (int by = bandStartY; by < y; by++)
                                {
                                    byte* bRow = ptr + by * stride;
                                    for (int bx = 0; bx < w; bx++)
                                    {
                                        int bIdx = bx * 4;
                                        if (bRow[bIdx + 2] < 210 || bRow[bIdx + 1] < 210 || bRow[bIdx] < 210)
                                        {
                                            if (bx < bMinX) bMinX = bx;
                                            if (bx > bMaxX) bMaxX = bx;
                                        }
                                    }
                                }
                                if (bMaxX > bMinX) bands.Add((bandStartY, y - 1, bMinX, bMaxX));
                            }
                        }
                    }
                }
            }
            finally
            {
                image.UnlockBits(bd);
            }

            if (bands.Count < 2) return image;
            var barcodeBand = bands.OrderByDescending(b => b.endY - b.startY).First();
            double barcodeCenter = (barcodeBand.minX + barcodeBand.maxX) / 2.0;

            var result = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(result))
            {
                g.Clear(Color.White);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                foreach (var band in bands)
                {
                    int bandH = band.endY - band.startY + 1;
                    double currentCenter = (band.minX + band.maxX) / 2.0;
                    double offset = barcodeCenter - currentCenter;

                    int drawX = 0;
                    if (band.startY != barcodeBand.startY && Math.Abs(offset) > 8.0)
                    {
                        drawX = (int)Math.Round(Math.Max(-band.minX, Math.Min(w - 1 - band.maxX, offset)));
                    }

                    g.DrawImage(
                        image,
                        new Rectangle(drawX, band.startY, w, bandH),
                        new Rectangle(0, band.startY, w, bandH),
                        GraphicsUnit.Pixel);
                }
            }
            return result;
        }

        public static Bitmap RenderTrimmedCellToFinalLabel(
            Bitmap trimmedImage,
            double targetWidthMm,
            double targetHeightMm,
            int dpi = 203,
            double zoomScale = 1.0,
            double offsetX = 0.0,
            double offsetY = 0.0,
            TextOverlayConfig textOverlay = null,
            int itemIndex = 0,
            int totalItems = 1)
        {
            double dpmm = Math.Max(203, dpi) / 25.4;
            int outW = Math.Max(80, (int)Math.Round(targetWidthMm * dpmm));
            int outH = Math.Max(60, (int)Math.Round(targetHeightMm * dpmm));

            double baseMarginRatio = 0.06;
            double safeScale = Math.Max(0.3, Math.Min(3.0, zoomScale));
            double availW = (outW * (1.0 - baseMarginRatio * 2.0)) * safeScale;
            double availH = (outH * (1.0 - baseMarginRatio * 2.0)) * safeScale;

            var finalBmp = new Bitmap(outW, outH, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(finalBmp))
            {
                g.Clear(Color.White);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

                if (trimmedImage != null)
                {
                    double scale = Math.Min(availW / Math.Max(1, trimmedImage.Width), availH / Math.Max(1, trimmedImage.Height));
                    int drawW = (int)Math.Round(trimmedImage.Width * scale);
                    int drawH = (int)Math.Round(trimmedImage.Height * scale);
                    int offPxX = (int)Math.Round(offsetX * dpmm);
                    int offPxY = (int)Math.Round(offsetY * dpmm);
                    int drawX = (int)Math.Round((outW - drawW) / 2.0) + offPxX;
                    int drawY = (int)Math.Round((outH - drawH) / 2.0) + offPxY;

                    g.DrawImage(trimmedImage, new Rectangle(drawX, drawY, drawW, drawH));
                }

                if (textOverlay != null && textOverlay.IsEnabled)
                {
                    string overlayStr = textOverlay.ResolveText(itemIndex, totalItems);
                    if (!string.IsNullOrEmpty(overlayStr))
                    {
                        float fontMm = (float)(Math.Max(6.0, textOverlay.FontSize) * 0.25);
                        float fontPx = Math.Min((float)(fontMm * dpmm), outH * 0.55f);
                        string fontName = string.IsNullOrWhiteSpace(textOverlay.FontFamilyName) ? "맑은 고딕" : textOverlay.FontFamilyName;
                        using (var font = new Font(fontName, Math.Max(8f, fontPx), FontStyle.Bold, GraphicsUnit.Pixel))
                        {
                            var sz = g.MeasureString(overlayStr, font);
                            float offsetXPx = (float)(textOverlay.OffsetXMm * dpmm);
                            float offsetYPx = (float)(textOverlay.OffsetYMm * dpmm);
                            float textX, textY;

                            switch (textOverlay.Position)
                            {
                                case TextOverlayPosition.TopCenter:
                                    textX = (outW - sz.Width) / 2f + offsetXPx;
                                    textY = offsetYPx;
                                    break;
                                case TextOverlayPosition.BottomLeft:
                                    textX = (float)(1.5 * dpmm) + offsetXPx;
                                    textY = outH - sz.Height - offsetYPx;
                                    break;
                                case TextOverlayPosition.BottomCenter:
                                default:
                                    textX = (outW - sz.Width) / 2f + offsetXPx;
                                    textY = outH - sz.Height - offsetYPx;
                                    break;
                            }

                            // 라벨 경계 밖으로 완전히 벗어나지 않도록 최소한의 안전 범위 유지
                            textX = Math.Max(-sz.Width * 0.5f, Math.Min(outW - sz.Width * 0.5f, textX));
                            textY = Math.Max(-sz.Height * 0.3f, Math.Min(outH - sz.Height * 0.7f, textY));

                            float padX = Math.Max(3f, (float)(1.0 * dpmm));
                            float padY = Math.Max(2f, (float)(0.4 * dpmm));
                            using (var bgBrush = new SolidBrush(Color.FromArgb(240, 255, 255, 255)))
                            {
                                g.FillRectangle(bgBrush, textX - padX, textY - padY, sz.Width + padX * 2, sz.Height + padY * 2);
                            }
                            g.DrawString(overlayStr, font, Brushes.Black, textX, textY);
                        }
                    }
                }
            }

            return finalBmp;
        }

        /// <summary>
        /// ZXing.Net 기반 단독 바코드 라벨 생성 (상품명 + 바코드 + 부제목)
        /// </summary>
        public static Bitmap GenerateBarcodeLabelBitmap(
            string codeValue,
            BarcodeFormat format,
            string titleText,
            string subtitleText,
            double widthMm = 50.0,
            double heightMm = 30.0,
            int dpi = 203)
        {
            if (string.IsNullOrWhiteSpace(codeValue)) return null;

            double dpmm = Math.Max(203, dpi) / 25.4;
            int outW = Math.Max(160, (int)Math.Round(widthMm * dpmm));
            int outH = Math.Max(100, (int)Math.Round(heightMm * dpmm));

            var writer = new BarcodeWriter
            {
                Format = format,
                Options = new EncodingOptions
                {
                    Width = (int)(outW * 0.88),
                    Height = (int)(outH * 0.55),
                    Margin = 1,
                    PureBarcode = false
                }
            };

            using (Bitmap bcBmp = writer.Write(codeValue.Trim()))
            {
                var canvas = new Bitmap(outW, outH, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(canvas))
                {
                    g.Clear(Color.White);
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

                    float padX = outW * 0.05f;
                    float currentTop = outH * 0.05f;

                    if (!string.IsNullOrWhiteSpace(titleText))
                    {
                        using (var tf = new Font(BarcodePrint.Services.LocalizationService.Instance.DefaultUiFontName, Math.Max(10f, outH * 0.095f), FontStyle.Bold, GraphicsUnit.Pixel))
                        using (var sf = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                        {
                            var rect = new RectangleF(padX, currentTop, outW - padX * 2, tf.Height * 1.4f);
                            g.DrawString(titleText.Trim(), tf, Brushes.Black, rect, sf);
                            currentTop += rect.Height + 4;
                        }
                    }

                    float availH = outH - currentTop - outH * 0.06f;
                    if (!string.IsNullOrWhiteSpace(subtitleText)) availH -= outH * 0.14f;

                    int drawW = (int)(outW * 0.88);
                    int drawH = Math.Max(24, (int)availH);
                    if (format == BarcodeFormat.QR_CODE || format == BarcodeFormat.AZTEC)
                    {
                        int side = Math.Min(drawW, drawH);
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.DrawImage(bcBmp, (outW - side) / 2f, currentTop + (drawH - side) / 2f, side, side);
                    }
                    else
                    {
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.DrawImage(bcBmp, (outW - drawW) / 2f, currentTop, drawW, drawH);
                    }

                    if (!string.IsNullOrWhiteSpace(subtitleText))
                    {
                        using (var subF = new Font(BarcodePrint.Services.LocalizationService.Instance.DefaultUiFontName, Math.Max(9f, outH * 0.075f), FontStyle.Regular, GraphicsUnit.Pixel))
                        using (var sf = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                        {
                            var rect = new RectangleF(padX, outH - subF.Height - outH * 0.05f, outW - padX * 2, subF.Height * 1.2f);
                            g.DrawString(subtitleText.Trim(), subF, Brushes.DimGray, rect, sf);
                        }
                    }
                }
                return canvas;
            }
        }

        private static int CountInkClusters(int[] profile, int start, int end, int minGapSize, int minClusterSize)
        {
            if (start >= end) return 1;
            int clusters = 0;
            bool inCluster = false;
            int clusterStart = start;
            int gapCounter = 0;

            for (int i = start; i <= end; i++)
            {
                bool hasInk = profile[i] > 2;
                if (hasInk)
                {
                    if (!inCluster) { inCluster = true; clusterStart = i; }
                    gapCounter = 0;
                }
                else if (inCluster)
                {
                    gapCounter++;
                    if (gapCounter >= minGapSize)
                    {
                        int len = (i - gapCounter) - clusterStart;
                        if (len >= minClusterSize) clusters++;
                        inCluster = false;
                        gapCounter = 0;
                    }
                }
            }
            if (inCluster && (end - clusterStart) >= minClusterSize) clusters++;
            return Math.Max(1, clusters);
        }
    }
}
