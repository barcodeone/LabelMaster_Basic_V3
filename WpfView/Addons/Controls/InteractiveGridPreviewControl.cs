using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BarcodePrint.Model.Addons.Splitter;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Brushes = System.Windows.Media.Brushes;
using Brush = System.Windows.Media.Brush;

namespace BarcodePrint.WpfView.Addons.Controls
{
    /// <summary>
    /// Mac InteractiveGridPreviewView를 WPF 커스텀 FrameworkElement로 1:1 포팅한 인터랙티브 그리드 분할 편집 컨트롤
    /// </summary>
    public class InteractiveGridPreviewControl : FrameworkElement
    {
        private enum DragTargetKind
        {
            None,
            OuterTop, OuterBottom, OuterLeft, OuterRight,
            ColDivider, RowDivider,
            CellTop, CellBottom, CellLeft, CellRight
        }

        private DragTargetKind _activeTarget = DragTargetKind.None;
        private int _activeDividerIndex = -1;
        private int _activeCellRow = -1;
        private int _activeCellCol = -1;
        private const double HitThreshold = 10.0;

        private BitmapSource _pageImageSource;
        private GridSplitConfig _config = new GridSplitConfig();
        private HashSet<string> _blankCells = new HashSet<string>();
        private (int row, int col)? _highlightedCell = (0, 0);
        private bool _isGridDrawn = true;

        public event EventHandler<GridSplitConfig> ConfigChangedByUser;
        public event EventHandler<(int row, int col)> CellSelected;
        public event EventHandler<(int row, int col)> CellDoubleClicked;

        public GridSplitConfig Config
        {
            get => _config;
            set
            {
                _config = value ?? new GridSplitConfig();
                InvalidateVisual();
            }
        }

        public HashSet<string> BlankCells
        {
            get => _blankCells;
            set
            {
                _blankCells = value ?? new HashSet<string>();
                InvalidateVisual();
            }
        }

        public (int row, int col)? HighlightedCell
        {
            get => _highlightedCell;
            set
            {
                _highlightedCell = value;
                InvalidateVisual();
            }
        }

        public bool IsGridDrawn
        {
            get => _isGridDrawn;
            set
            {
                _isGridDrawn = value;
                InvalidateVisual();
            }
        }

        public void SetPageBitmap(Bitmap bmp)
        {
            if (bmp == null)
            {
                _pageImageSource = null;
            }
            else
            {
                using (var ms = new MemoryStream())
                {
                    bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                    ms.Position = 0;
                    var bi = new BitmapImage();
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.StreamSource = ms;
                    bi.EndInit();
                    bi.Freeze();
                    _pageImageSource = bi;
                }
            }
            InvalidateVisual();
        }

        private Rect GetPaperRect()
        {
            Rect avail = new Rect(16, 16, Math.Max(40, ActualWidth - 32), Math.Max(40, ActualHeight - 32));
            if (_pageImageSource == null || _pageImageSource.PixelWidth <= 0 || _pageImageSource.PixelHeight <= 0)
            {
                return avail;
            }

            double scale = Math.Min(avail.Width / _pageImageSource.PixelWidth, avail.Height / _pageImageSource.PixelHeight);
            double w = Math.Round(_pageImageSource.PixelWidth * scale);
            double h = Math.Round(_pageImageSource.PixelHeight * scale);
            double x = avail.Left + Math.Round((avail.Width - w) / 2.0);
            double y = avail.Top + Math.Round((avail.Height - h) / 2.0);
            return new Rect(x, y, w, h);
        }

        private Rect RectFromNorm(RectangleF norm, Rect paperRect)
        {
            return new Rect(
                paperRect.Left + norm.Left * paperRect.Width,
                paperRect.Top + norm.Top * paperRect.Height,
                norm.Width * paperRect.Width,
                norm.Height * paperRect.Height);
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);

            // 다크 슬레이트 배경
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(25, 33, 46)), null, new Rect(0, 0, ActualWidth, ActualHeight));

            Rect paperRect = GetPaperRect();
            dc.DrawRectangle(Brushes.White, new Pen(new SolidColorBrush(Color.FromRgb(56, 71, 97)), 2), paperRect);

            if (_pageImageSource == null)
            {
                DrawCenteredText(dc, "PDF 파일을 불러오면 여기에 A4 미리보기와 분할 격자가 표시됩니다.", paperRect, 14, Brushes.Gray);
                return;
            }

            dc.DrawImage(_pageImageSource, paperRect);

            // 외곽 여백 마스크 (반투명)
            var normGrid = _config.NormalizedContentRect;
            Rect gridRect = RectFromNorm(normGrid, paperRect);

            var outerGeom = new CombinedGeometry(
                GeometryCombineMode.Exclude,
                new RectangleGeometry(paperRect),
                new RectangleGeometry(gridRect));
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(115, 10, 18, 33)), null, outerGeom);

            // 파란색 외곽 여백 가이드라인
            var marginPen = new Pen(new SolidColorBrush(Color.FromRgb(59, 130, 246)), 1.6)
            {
                DashStyle = DashStyles.Dash
            };
            dc.DrawRectangle(null, marginPen, gridRect);

            if (!_isGridDrawn) return;

            int cols = Math.Max(1, _config.Columns);
            int rows = Math.Max(1, _config.Rows);
            var colBounds = _config.ResolvedColBoundaries;
            var rowBounds = _config.ResolvedRowBoundaries;

            // 빨간색 내부 구분선 + 드래그 핸들
            var divPen = new Pen(new SolidColorBrush(Color.FromArgb(215, 239, 68, 68)), 1.3)
            {
                DashStyle = new DashStyle(new double[] { 5, 3 }, 0)
            };

            for (int c = 1; c < cols; c++)
            {
                double x = gridRect.Left + colBounds[c] * gridRect.Width;
                dc.DrawLine(divPen, new Point(x, gridRect.Top), new Point(x, gridRect.Bottom));
                dc.DrawRoundedRectangle(Brushes.Red, new Pen(Brushes.White, 1), new Rect(x - 4, gridRect.Top + 6, 8, 16), 3, 3);
            }

            for (int r = 1; r < rows; r++)
            {
                double y = gridRect.Top + rowBounds[r] * gridRect.Height;
                dc.DrawLine(divPen, new Point(gridRect.Left, y), new Point(gridRect.Right, y));
                dc.DrawRoundedRectangle(Brushes.Red, new Pen(Brushes.White, 1), new Rect(gridRect.Left + 6, y - 4, 16, 8), 3, 3);
            }

            // 셀 상태 / 선택 하이라이트 / 순번 배지
            int validOrder = 1;
            var typeface = new Typeface("Malgun Gothic");
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    string key = $"{r}_{c}";
                    Rect cRect = RectFromNorm(_config.NormalizedCellRect(r, c), paperRect);
                    bool isBlank = _blankCells.Contains(key);
                    bool isSelected = _highlightedCell.HasValue && _highlightedCell.Value.row == r && _highlightedCell.Value.col == c;

                    if (isBlank && _config.SkipBlankCells)
                    {
                        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(75, 148, 163, 184)), null, cRect);
                        DrawCenteredText(dc, "빈칸", cRect, 10, new SolidColorBrush(Color.FromRgb(100, 116, 139)));
                    }
                    else
                    {
                        if (_config.CustomCellRects.ContainsKey(key))
                        {
                            dc.DrawRectangle(null, new Pen(Brushes.Orange, 1.4), cRect);
                        }

                        // 순번 배지
                        string numText = $"#{validOrder++}";
                        var ft = new FormattedText(numText, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 9.5, Brushes.White, 1.0);
                        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(180, 37, 99, 235)), null,
                            new Rect(cRect.Left + 2, cRect.Top + 2, ft.Width + 6, ft.Height + 2), 3, 3);
                        dc.DrawText(ft, new Point(cRect.Left + 5, cRect.Top + 3));
                    }

                    if (isSelected)
                    {
                        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(30, 37, 99, 235)),
                            new Pen(new SolidColorBrush(Color.FromRgb(37, 99, 235)), 2.2), cRect);
                    }
                }
            }
        }

        private void DrawCenteredText(DrawingContext dc, string text, Rect rect, double fontSize, Brush brush)
        {
            if (rect.Width < 20 || rect.Height < 14) return;
            var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Malgun Gothic"), fontSize, brush, 1.0)
            {
                MaxTextWidth = Math.Max(10, rect.Width - 8),
                TextAlignment = TextAlignment.Center
            };
            dc.DrawText(ft, new Point(rect.Left + 4, rect.Top + (rect.Height - ft.Height) / 2.0));
        }

        private (DragTargetKind kind, int divIdx, int cellR, int cellC) HitTest(Point pt, Rect paperRect)
        {
            if (_pageImageSource == null || !_isGridDrawn) return (DragTargetKind.None, -1, -1, -1);

            Rect gridRect = RectFromNorm(_config.NormalizedContentRect, paperRect);

            // 1. 내부 구분선 우선 체크
            var colBounds = _config.ResolvedColBoundaries;
            for (int c = 1; c < _config.Columns; c++)
            {
                double x = gridRect.Left + colBounds[c] * gridRect.Width;
                if (Math.Abs(pt.X - x) <= HitThreshold && pt.Y >= gridRect.Top && pt.Y <= gridRect.Bottom)
                    return (DragTargetKind.ColDivider, c - 1, -1, -1);
            }

            var rowBounds = _config.ResolvedRowBoundaries;
            for (int r = 1; r < _config.Rows; r++)
            {
                double y = gridRect.Top + rowBounds[r] * gridRect.Height;
                if (Math.Abs(pt.Y - y) <= HitThreshold && pt.X >= gridRect.Left && pt.X <= gridRect.Right)
                    return (DragTargetKind.RowDivider, r - 1, -1, -1);
            }

            // 2. 선택된 셀 경계 체크
            if (_highlightedCell.HasValue)
            {
                var (sr, sc) = _highlightedCell.Value;
                Rect cRect = RectFromNorm(_config.NormalizedCellRect(sr, sc), paperRect);
                if (Math.Abs(pt.X - cRect.Left) <= 7 && pt.Y >= cRect.Top && pt.Y <= cRect.Bottom) return (DragTargetKind.CellLeft, -1, sr, sc);
                if (Math.Abs(pt.X - cRect.Right) <= 7 && pt.Y >= cRect.Top && pt.Y <= cRect.Bottom) return (DragTargetKind.CellRight, -1, sr, sc);
                if (Math.Abs(pt.Y - cRect.Top) <= 7 && pt.X >= cRect.Left && pt.X <= cRect.Right) return (DragTargetKind.CellTop, -1, sr, sc);
                if (Math.Abs(pt.Y - cRect.Bottom) <= 7 && pt.X >= cRect.Left && pt.X <= cRect.Right) return (DragTargetKind.CellBottom, -1, sr, sc);
            }

            // 3. 외곽 여백선 체크
            if (Math.Abs(pt.Y - gridRect.Top) <= HitThreshold) return (DragTargetKind.OuterTop, -1, -1, -1);
            if (Math.Abs(pt.Y - gridRect.Bottom) <= HitThreshold) return (DragTargetKind.OuterBottom, -1, -1, -1);
            if (Math.Abs(pt.X - gridRect.Left) <= HitThreshold) return (DragTargetKind.OuterLeft, -1, -1, -1);
            if (Math.Abs(pt.X - gridRect.Right) <= HitThreshold) return (DragTargetKind.OuterRight, -1, -1, -1);

            return (DragTargetKind.None, -1, -1, -1);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (_pageImageSource == null) return;

            Point pt = e.GetPosition(this);
            Rect paperRect = GetPaperRect();
            var hit = HitTest(pt, paperRect);

            if (hit.kind != DragTargetKind.None)
            {
                _activeTarget = hit.kind;
                _activeDividerIndex = hit.divIdx;
                _activeCellRow = hit.cellR;
                _activeCellCol = hit.cellC;
                CaptureMouse();
                return;
            }

            // 셀 클릭 선택
            for (int r = 0; r < _config.Rows; r++)
            {
                for (int c = 0; c < _config.Columns; c++)
                {
                    Rect cRect = RectFromNorm(_config.NormalizedCellRect(r, c), paperRect);
                    if (cRect.Contains(pt))
                    {
                        _highlightedCell = (r, c);
                        InvalidateVisual();
                        CellSelected?.Invoke(this, (r, c));
                        if (e.ClickCount >= 2)
                        {
                            CellDoubleClicked?.Invoke(this, (r, c));
                        }
                        return;
                    }
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_pageImageSource == null) return;

            Point pt = e.GetPosition(this);
            Rect paperRect = GetPaperRect();
            if (paperRect.Width <= 10 || paperRect.Height <= 10) return;

            if (_activeTarget == DragTargetKind.None)
            {
                var hit = HitTest(pt, paperRect);
                switch (hit.kind)
                {
                    case DragTargetKind.OuterLeft:
                    case DragTargetKind.OuterRight:
                    case DragTargetKind.ColDivider:
                    case DragTargetKind.CellLeft:
                    case DragTargetKind.CellRight:
                        Cursor = Cursors.SizeWE;
                        break;
                    case DragTargetKind.OuterTop:
                    case DragTargetKind.OuterBottom:
                    case DragTargetKind.RowDivider:
                    case DragTargetKind.CellTop:
                    case DragTargetKind.CellBottom:
                        Cursor = Cursors.SizeNS;
                        break;
                    default:
                        Cursor = Cursors.Arrow;
                        break;
                }
                return;
            }

            double nx = Math.Max(0.0, Math.Min(1.0, (pt.X - paperRect.Left) / paperRect.Width));
            double ny = Math.Max(0.0, Math.Min(1.0, (pt.Y - paperRect.Top) / paperRect.Height));
            Rect gridRect = RectFromNorm(_config.NormalizedContentRect, paperRect);

            switch (_activeTarget)
            {
                case DragTargetKind.OuterTop:
                    _config.TopMarginRatio = Math.Round(Math.Max(0.005, Math.Min(0.45, Math.Min(ny, 1.0 - _config.BottomMarginRatio - 0.1))), 3);
                    break;
                case DragTargetKind.OuterBottom:
                    _config.BottomMarginRatio = Math.Round(Math.Max(0.005, Math.Min(0.45, Math.Min(1.0 - ny, 1.0 - _config.TopMarginRatio - 0.1))), 3);
                    break;
                case DragTargetKind.OuterLeft:
                    _config.LeftMarginRatio = Math.Round(Math.Max(0.005, Math.Min(0.45, Math.Min(nx, 1.0 - _config.RightMarginRatio - 0.1))), 3);
                    break;
                case DragTargetKind.OuterRight:
                    _config.RightMarginRatio = Math.Round(Math.Max(0.005, Math.Min(0.45, Math.Min(1.0 - nx, 1.0 - _config.LeftMarginRatio - 0.1))), 3);
                    break;
                case DragTargetKind.ColDivider:
                    if (_activeDividerIndex >= 0 && _activeDividerIndex < _config.ColSplits.Count)
                    {
                        double relX = Math.Max(0.02, Math.Min(0.98, (pt.X - gridRect.Left) / Math.Max(1, gridRect.Width)));
                        double minB = _activeDividerIndex == 0 ? 0.02 : _config.ColSplits[_activeDividerIndex - 1] + 0.02;
                        double maxB = _activeDividerIndex == _config.ColSplits.Count - 1 ? 0.98 : _config.ColSplits[_activeDividerIndex + 1] - 0.02;
                        _config.ColSplits[_activeDividerIndex] = Math.Max(minB, Math.Min(maxB, relX));
                    }
                    break;
                case DragTargetKind.RowDivider:
                    if (_activeDividerIndex >= 0 && _activeDividerIndex < _config.RowSplits.Count)
                    {
                        double relY = Math.Max(0.02, Math.Min(0.98, (pt.Y - gridRect.Top) / Math.Max(1, gridRect.Height)));
                        double minB = _activeDividerIndex == 0 ? 0.02 : _config.RowSplits[_activeDividerIndex - 1] + 0.02;
                        double maxB = _activeDividerIndex == _config.RowSplits.Count - 1 ? 0.98 : _config.RowSplits[_activeDividerIndex + 1] - 0.02;
                        _config.RowSplits[_activeDividerIndex] = Math.Max(minB, Math.Min(maxB, relY));
                    }
                    break;
                case DragTargetKind.CellLeft:
                case DragTargetKind.CellRight:
                case DragTargetKind.CellTop:
                case DragTargetKind.CellBottom:
                    {
                        string key = $"{_activeCellRow}_{_activeCellCol}";
                        RectangleF cur = _config.NormalizedCellRect(_activeCellRow, _activeCellCol);
                        double l = cur.Left, t = cur.Top, r = cur.Right, b = cur.Bottom;
                        if (_activeTarget == DragTargetKind.CellLeft) l = Math.Min(nx, r - 0.03);
                        if (_activeTarget == DragTargetKind.CellRight) r = Math.Max(nx, l + 0.03);
                        if (_activeTarget == DragTargetKind.CellTop) t = Math.Min(ny, b - 0.03);
                        if (_activeTarget == DragTargetKind.CellBottom) b = Math.Max(ny, t + 0.03);
                        _config.CustomCellRects[key] = new RectangleF((float)l, (float)t, (float)(r - l), (float)(b - t));
                    }
                    break;
            }

            InvalidateVisual();
            ConfigChangedByUser?.Invoke(this, _config);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (_activeTarget != DragTargetKind.None)
            {
                _activeTarget = DragTargetKind.None;
                ReleaseMouseCapture();
            }
        }
    }
}
