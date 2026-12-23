using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using BarcodePrint.Model;
using BarcodePrint.Services;
using Microsoft.Win32;

namespace BarcodePrint.WpfView
{
    public partial class PdfPrintDialog : Window
    {
        private string _pdfFilePath;
        private int _totalPages = 0;
        private int _currentPageIndex = 0;
        private int _rotationAngle = 0; // 0, 90, 180, 270
        private string _cachedPageKey = null;
        private int _previewRequestId = 0;

        private double _paperWidthMm = 100.0;
        private double _paperHeightMm = 100.0;
        private int _copies = 1;

        private readonly Action<string, double, double> _importToCanvasCallback;
        private Bitmap _cachedPageBitmap = null;

        private List<PdfPaperPresetItem> _paperPresets = new List<PdfPaperPresetItem>();
        private bool _isUpdatingRangeText = false;
        private bool _isSyncingPdfPrintOptions = true;

        public PdfPrintDialog(string pdfFilePath, double defaultWidth = 100.0, double defaultHeight = 100.0, Action<string, double, double> importCallback = null)
        {
            _isSyncingPdfPrintOptions = true;
            InitializeComponentSafely();

            _pdfFilePath = pdfFilePath;
            var savedSettings = AppSettings.Default;
            double savedW = savedSettings?.PdfLastPaperWidthMm ?? 0;
            double savedH = savedSettings?.PdfLastPaperHeightMm ?? 0;
            _paperWidthMm = savedW >= 10 ? savedW : (defaultWidth > 0 ? defaultWidth : 100.0);
            _paperHeightMm = savedH >= 10 ? savedH : (defaultHeight > 0 ? defaultHeight : 100.0);
            _importToCanvasCallback = importCallback;

            TxtPaperWidth.Text = _paperWidthMm.ToString("0.#");
            TxtPaperHeight.Text = _paperHeightMm.ToString("0.#");

            LoadPaperPresets();
            LoadInstalledPrinters();
            LoadGlobalPrintOptions();
            LoadPdfDocument();
            UpdateRangeUiState();
        }

        private void InitializeComponentSafely()
        {
            try
            {
                var resourceLocater = new Uri("/LabelMaster;component/wpfview/pdfprintdialog.xaml", UriKind.Relative);
                System.Windows.Application.LoadComponent(this, resourceLocater);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"PdfPrintDialog LoadComponent Error: {ex.Message}");
            }
        }

        private void LoadInstalledPrinters()
        {
            try
            {
                CboPrinters.Items.Clear();
                foreach (string printer in PrinterSettings.InstalledPrinters)
                {
                    CboPrinters.Items.Add(printer);
                }

                // 마지막 선택 프린터 최우선 → Xprinter → Windows 기본 프린터 순으로 선택
                string lastSavedPrinter = AppSettings.Default?.LastSelectedPrinterName ?? "";
                var settings = new PrinterSettings();
                string defaultPrinter = settings.PrinterName;
                int selectedIdx = -1;

                if (!string.IsNullOrWhiteSpace(lastSavedPrinter))
                {
                    for (int i = 0; i < CboPrinters.Items.Count; i++)
                    {
                        if (string.Equals(CboPrinters.Items[i].ToString(), lastSavedPrinter, StringComparison.OrdinalIgnoreCase))
                        {
                            selectedIdx = i;
                            break;
                        }
                    }
                }

                if (selectedIdx < 0)
                {
                    selectedIdx = 0;
                    for (int i = 0; i < CboPrinters.Items.Count; i++)
                    {
                        string p = CboPrinters.Items[i].ToString();
                        if (p.IndexOf("XP", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            p.IndexOf("4B", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            p.IndexOf("Label", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            p.IndexOf("Xprinter", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            selectedIdx = i;
                            break;
                        }
                        if (p.Equals(defaultPrinter, StringComparison.OrdinalIgnoreCase))
                        {
                            selectedIdx = i;
                        }
                    }
                }

                if (CboPrinters.Items.Count > 0)
                {
                    CboPrinters.SelectedIndex = selectedIdx;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"LoadPrinters Error: {ex.Message}");
            }
        }

        private void LoadPdfDocument()
        {
            if (string.IsNullOrEmpty(_pdfFilePath) || !File.Exists(_pdfFilePath))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_3979f470"], BarcodePrint.Services.LocalizationService.Instance["Loc_485dd01b"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var loc = BarcodePrint.Services.LocalizationService.Instance;
            TxtPdfFileName.Text = string.Format(loc["PdfFileNameFmt"], Path.GetFileName(_pdfFilePath));

            _totalPages = PdfRenderHelper.GetPdfPageCount(_pdfFilePath);
            if (_totalPages <= 0) _totalPages = 1;

            TxtTotalPagesBadge.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["PdfTotalPagesFmt"], _totalPages);
            _currentPageIndex = 0;

            if (TxtStartPage != null) TxtStartPage.Text = "1";
            if (TxtEndPage != null) TxtEndPage.Text = _totalPages.ToString();
            if (TxtCustomRange != null) TxtCustomRange.Text = _totalPages > 1 ? $"1~{_totalPages}" : "1";
            UpdateRangeSummary();

            UpdatePreview();
        }

        private async void UpdatePreview()
        {
            if (_totalPages <= 0) return;

            BtnPrevPage.IsEnabled = _currentPageIndex > 0;
            BtnNextPage.IsEnabled = _currentPageIndex < _totalPages - 1;
            TxtPageIndicator.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["PdfPageIndicatorFmt"], _currentPageIndex + 1, _totalPages);

            int targetPage = _currentPageIndex;
            string pdfPath = _pdfFilePath;
            string pageKey = $"{pdfPath}|{targetPage}";
            int reqId = ++_previewRequestId;

            try
            {
                if (_cachedPageBitmap == null || _cachedPageKey != pageKey)
                {
                    PanelLoading.Visibility = Visibility.Visible;
                    ImgPdfPreview.Opacity = 0.3;

                    Bitmap renderedBmp = await Task.Run(() => PdfRenderHelper.RenderPageToBitmap(pdfPath, targetPage, 203));
                    if (reqId != _previewRequestId)
                    {
                        renderedBmp?.Dispose();
                        return;
                    }

                    _cachedPageBitmap?.Dispose();
                    _cachedPageBitmap = renderedBmp;
                    _cachedPageKey = renderedBmp != null ? pageKey : null;
                }

                if (_cachedPageBitmap != null)
                {
                    RenderCachedPreviewToImage();
                }

                TxtBottomStatus.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["PdfPreviewLoadedFmt"], _currentPageIndex + 1, _paperWidthMm, _paperHeightMm);
            }
            catch (Exception ex)
            {
                TxtBottomStatus.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["PdfPreviewErrorFmt"], ex.Message);
            }
            finally
            {
                if (reqId == _previewRequestId)
                {
                    PanelLoading.Visibility = Visibility.Collapsed;
                    ImgPdfPreview.Opacity = 1.0;
                }
            }
        }

        private static Bitmap ComposeLabelPreviewBitmap(Bitmap sourcePageBmp, double paperWMm, double paperHMm)
        {
            double safeW = paperWMm > 0 ? paperWMm : 100.0;
            double safeH = paperHMm > 0 ? paperHMm : 100.0;
            const int maxEdge = 800;
            int canvasW, canvasH;
            if (safeW >= safeH)
            {
                canvasW = maxEdge;
                canvasH = Math.Max(40, (int)Math.Round(maxEdge * (safeH / safeW)));
            }
            else
            {
                canvasH = maxEdge;
                canvasW = Math.Max(40, (int)Math.Round(maxEdge * (safeW / safeH)));
            }

            var previewBmp = new Bitmap(canvasW, canvasH, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(previewBmp))
            {
                g.Clear(Color.White);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.DrawImage(sourcePageBmp, 0, 0, canvasW, canvasH);
                using (var borderPen = new Pen(Color.FromArgb(203, 213, 225), 1f))
                {
                    g.DrawRectangle(borderPen, 0, 0, canvasW - 1, canvasH - 1);
                }
            }
            return previewBmp;
        }

        private void RenderCachedPreviewToImage()
        {
            if (TxtPreviewPaperBadge != null)
            {
                TxtPreviewPaperBadge.Text = $"{_paperWidthMm:0.#} × {_paperHeightMm:0.#} mm";
            }
            if (_cachedPageBitmap == null) return;

            using (Bitmap rotatedBmp = (Bitmap)_cachedPageBitmap.Clone())
            {
                if (_rotationAngle != 0)
                {
                    switch (_rotationAngle)
                    {
                        case 90: rotatedBmp.RotateFlip(RotateFlipType.Rotate90FlipNone); break;
                        case 180: rotatedBmp.RotateFlip(RotateFlipType.Rotate180FlipNone); break;
                        case 270: rotatedBmp.RotateFlip(RotateFlipType.Rotate270FlipNone); break;
                    }
                }

                using (Bitmap composedBmp = ComposeLabelPreviewBitmap(rotatedBmp, _paperWidthMm, _paperHeightMm))
                {
                    ImgPdfPreview.Source = ConvertBitmapToBitmapSource(composedBmp);
                }
            }
        }

        private BitmapSource ConvertBitmapToBitmapSource(Bitmap bitmap)
        {
            if (bitmap == null) return null;
            IntPtr hBitmap = bitmap.GetHbitmap();
            try
            {
                return System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap,
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
            }
            finally
            {
                DeleteObject(hBitmap);
            }
        }

        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        #region UI Event Handlers

        private void OnPrevPageClick(object sender, RoutedEventArgs e)
        {
            if (_currentPageIndex > 0)
            {
                _currentPageIndex--;
                UpdatePreview();
            }
        }

        private void OnNextPageClick(object sender, RoutedEventArgs e)
        {
            if (_currentPageIndex < _totalPages - 1)
            {
                _currentPageIndex++;
                UpdatePreview();
            }
        }

        private void OnRotateClick(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Controls.Button btn && btn.Tag != null)
            {
                if (int.TryParse(btn.Tag.ToString(), out int angle))
                {
                    _rotationAngle = angle;
                    UpdatePreview();
                }
            }
        }

        private void OnOpenOtherPdfClick(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "인쇄할 PDF 송장 또는 문서 선택",
                Filter = "PDF 문서 (*.pdf)|*.pdf|모든 파일 (*.*)|*.*"
            };

            if (dlg.ShowDialog(this) == true)
            {
                _pdfFilePath = dlg.FileName;
                LoadPdfDocument();
            }
        }

        private void OnPaperDimensionChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (double.TryParse(TxtPaperWidth?.Text, out double w) && w > 0) _paperWidthMm = w;
            if (double.TryParse(TxtPaperHeight?.Text, out double h) && h > 0) _paperHeightMm = h;
            if (TxtPreviewPaperBadge != null)
            {
                TxtPreviewPaperBadge.Text = $"{_paperWidthMm:0.#} × {_paperHeightMm:0.#} mm";
            }
            if (_cachedPageBitmap != null)
            {
                RenderCachedPreviewToImage();
            }
        }

        private void OnDecreaseWidthClick(object sender, RoutedEventArgs e)
        {
            _paperWidthMm = Math.Max(10, _paperWidthMm - 5);
            TxtPaperWidth.Text = _paperWidthMm.ToString("0.#");
        }

        private void OnIncreaseWidthClick(object sender, RoutedEventArgs e)
        {
            _paperWidthMm = Math.Min(300, _paperWidthMm + 5);
            TxtPaperWidth.Text = _paperWidthMm.ToString("0.#");
        }

        private void OnDecreaseHeightClick(object sender, RoutedEventArgs e)
        {
            _paperHeightMm = Math.Max(10, _paperHeightMm - 5);
            TxtPaperHeight.Text = _paperHeightMm.ToString("0.#");
        }

        private void OnIncreaseHeightClick(object sender, RoutedEventArgs e)
        {
            _paperHeightMm = Math.Min(500, _paperHeightMm + 5);
            TxtPaperHeight.Text = _paperHeightMm.ToString("0.#");
        }

        #region Paper Preset Management

        private void LoadPaperPresets()
        {
            try
            {
                var settings = AppSettings.Default;
                _paperPresets = (settings.PdfPaperPresets != null && settings.PdfPaperPresets.Count > 0)
                    ? settings.PdfPaperPresets
                    : AppSettings.GetDefaultPdfPaperPresets();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"LoadPaperPresets Error: {ex.Message}");
                _paperPresets = AppSettings.GetDefaultPdfPaperPresets();
            }

            RenderPresetChips();
        }

        private void SavePaperPresets()
        {
            try
            {
                var settings = AppSettings.Default;
                settings.PdfPaperPresets = _paperPresets;
                settings.Save();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"SavePaperPresets Error: {ex.Message}");
            }
        }

        private int _selectedPresetIndex = -1;
        private System.Windows.Point _presetDragStartPoint;

        private void RenderPresetChips()
        {
            if (PanelPresetChips == null) return;
            PanelPresetChips.Children.Clear();

            var btnStyle = this.FindResource("MiniStepBtnStyle") as Style;

            for (int i = 0; i < _paperPresets.Count; i++)
            {
                int idx = i;
                var preset = _paperPresets[i];
                bool isSelected = (idx == _selectedPresetIndex) ||
                                  (_selectedPresetIndex < 0 && Math.Abs(preset.Width - _paperWidthMm) < 0.1 && Math.Abs(preset.Height - _paperHeightMm) < 0.1);
                if (isSelected && _selectedPresetIndex < 0) _selectedPresetIndex = idx;

                var btn = new System.Windows.Controls.Button
                {
                    Content = preset.Name,
                    Tag = idx,
                    Style = btnStyle,
                    Height = 26,
                    Padding = new Thickness(9, 0, 9, 0),
                    FontSize = 11,
                    Margin = new Thickness(0, 0, 5, 5),
                    AllowDrop = true,
                    ToolTip = $"{preset.Name} ({preset.Width} x {preset.Height} mm) - 드래그하여 순서 변경 / 우클릭으로 수정·삭제"
                };

                if (isSelected)
                {
                    bool isDark = ThemeService.Instance.IsDarkTheme;
                    btn.Background = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(isDark ? "#1E3A5F" : "#EFF6FF"));
                    btn.BorderBrush = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(isDark ? "#3B82F6" : "#2563EB"));
                    btn.Foreground = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(isDark ? "#93C5FD" : "#1D4ED8"));
                }
                else
                {
                    ThemeService.Instance.RefreshElementTheme(btn);
                }

                btn.Click += (s, e) =>
                {
                    _selectedPresetIndex = idx;
                    _paperWidthMm = preset.Width;
                    _paperHeightMm = preset.Height;
                    TxtPaperWidth.Text = preset.Width.ToString("0.#");
                    TxtPaperHeight.Text = preset.Height.ToString("0.#");
                    TxtBottomStatus.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_3def090f"], preset.Width, preset.Height);
                    RenderPresetChips();
                };

                btn.PreviewMouseLeftButtonDown += (s, e) => { _presetDragStartPoint = e.GetPosition(null); };
                btn.MouseMove += (s, e) =>
                {
                    if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed)
                    {
                        System.Windows.Point cur = e.GetPosition(null);
                        if (Math.Abs(cur.X - _presetDragStartPoint.X) > SystemParameters.MinimumHorizontalDragDistance ||
                            Math.Abs(cur.Y - _presetDragStartPoint.Y) > SystemParameters.MinimumVerticalDragDistance)
                        {
                            DragDrop.DoDragDrop(btn, idx, DragDropEffects.Move);
                        }
                    }
                };
                btn.DragOver += (s, e) =>
                {
                    if (e.Data.GetDataPresent(typeof(int))) e.Effects = DragDropEffects.Move;
                    else e.Effects = DragDropEffects.None;
                    e.Handled = true;
                };
                btn.Drop += (s, e) =>
                {
                    if (e.Data.GetDataPresent(typeof(int)))
                    {
                        int fromIdx = (int)e.Data.GetData(typeof(int));
                        int toIdx = idx;
                        if (fromIdx != toIdx && fromIdx >= 0 && fromIdx < _paperPresets.Count && toIdx >= 0 && toIdx < _paperPresets.Count)
                        {
                            var moved = _paperPresets[fromIdx];
                            _paperPresets.RemoveAt(fromIdx);
                            _paperPresets.Insert(toIdx, moved);
                            _selectedPresetIndex = toIdx;
                            SavePaperPresets();
                            RenderPresetChips();
                        }
                    }
                };

                // 우클릭 컨텍스트 메뉴
                var cm = new System.Windows.Controls.ContextMenu();
                var miEdit = new System.Windows.Controls.MenuItem { Header = $"✏️ '{preset.Name}' 수정" };
                miEdit.Click += (s, e) => EditSinglePreset(preset);

                var miDelete = new System.Windows.Controls.MenuItem { Header = $"🗑️ '{preset.Name}' 삭제" };
                miDelete.Click += (s, e) => DeleteSinglePreset(preset);

                cm.Items.Add(miEdit);
                cm.Items.Add(miDelete);
                btn.ContextMenu = cm;

                PanelPresetChips.Children.Add(btn);
            }
        }

        private void OnUpdateSelectedPresetClick(object sender, RoutedEventArgs e)
        {
            if (_selectedPresetIndex < 0 || _selectedPresetIndex >= _paperPresets.Count)
            {
                OnAddCurrentPresetClick(sender, e);
                return;
            }
            string name = $"{_paperWidthMm:0.#}x{_paperHeightMm:0.#}";
            _paperPresets[_selectedPresetIndex] = new PdfPaperPresetItem(name, _paperWidthMm, _paperHeightMm);
            SavePaperPresets();
            RenderPresetChips();
            TxtBottomStatus.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_a0da506d"], name, _paperWidthMm, _paperHeightMm);
        }

        private void OnDeleteSelectedPresetClick(object sender, RoutedEventArgs e)
        {
            if (_selectedPresetIndex < 0 || _selectedPresetIndex >= _paperPresets.Count)
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_3c7c8a14"], BarcodePrint.Services.LocalizationService.Instance["Loc_9750ba73"], MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (_paperPresets.Count <= 1)
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_a0a4766e"], BarcodePrint.Services.LocalizationService.Instance["Loc_0481cfe6"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var target = _paperPresets[_selectedPresetIndex];
            _paperPresets.RemoveAt(_selectedPresetIndex);
            _selectedPresetIndex = Math.Min(_selectedPresetIndex, _paperPresets.Count - 1);
            SavePaperPresets();
            RenderPresetChips();
            TxtBottomStatus.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_681c86be"], target.Name);
        }

        private void OnAddCurrentPresetClick(object sender, RoutedEventArgs e)
        {
            string name = $"{_paperWidthMm:0.#}x{_paperHeightMm:0.#}";
            
            // 중복 확인
            var existing = _paperPresets.FirstOrDefault(p => Math.Abs(p.Width - _paperWidthMm) < 0.1 && Math.Abs(p.Height - _paperHeightMm) < 0.1);
            if (existing != null)
            {
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_a2175f8f"], existing.Name, existing.Width, existing.Height), BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            _paperPresets.Add(new PdfPaperPresetItem(name, _paperWidthMm, _paperHeightMm));
            SavePaperPresets();
            RenderPresetChips();

            TxtBottomStatus.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_4eb54d39"], name, _paperWidthMm, _paperHeightMm);
        }

        private void OnManagePresetsClick(object sender, RoutedEventArgs e)
        {
            var dlg = new PdfPaperPresetManagerDialog(_paperPresets, _paperWidthMm, _paperHeightMm)
            {
                Owner = this
            };

            if (dlg.ShowDialog() == true && dlg.ResultPresets != null)
            {
                _paperPresets = dlg.ResultPresets;
                SavePaperPresets();
                RenderPresetChips();
                TxtBottomStatus.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_1725bbc3"];
            }
        }

        private void EditSinglePreset(PdfPaperPresetItem item)
        {
            var dlg = new PdfPaperPresetManagerDialog(_paperPresets, item.Width, item.Height)
            {
                Owner = this
            };

            if (dlg.ShowDialog() == true && dlg.ResultPresets != null)
            {
                _paperPresets = dlg.ResultPresets;
                SavePaperPresets();
                RenderPresetChips();
            }
        }

        private void DeleteSinglePreset(PdfPaperPresetItem item)
        {
            if (_paperPresets.Count <= 1)
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_a0a4766e"], BarcodePrint.Services.LocalizationService.Instance["Loc_0481cfe6"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_7601480e"], item.Name, item.Width, item.Height), BarcodePrint.Services.LocalizationService.Instance["Loc_f34c0dec"], MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                _paperPresets.Remove(item);
                SavePaperPresets();
                RenderPresetChips();
            }
        }

        private void OnPresetSizeClick(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Controls.Button btn && btn.Tag != null)
            {
                var parts = btn.Tag.ToString().Split(',');
                if (parts.Length == 2 && double.TryParse(parts[0], out double w) && double.TryParse(parts[1], out double h))
                {
                    _paperWidthMm = w;
                    _paperHeightMm = h;
                    TxtPaperWidth.Text = w.ToString("0.#");
                    TxtPaperHeight.Text = h.ToString("0.#");
                    TxtBottomStatus.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_3def090f"], w, h);
                }
            }
        }

        #endregion

        #region Page Range Selection & Input Handlers

        private void OnPrintRangeRadioChanged(object sender, RoutedEventArgs e)
        {
            UpdateRangeUiState();
        }

        private void UpdateRangeUiState()
        {
            if (BorderCustomRange == null) return;
            bool isCustom = RbCustomPages?.IsChecked == true;
            BorderCustomRange.Visibility = isCustom ? Visibility.Visible : Visibility.Collapsed;
            BorderCustomRange.IsEnabled = isCustom;
            BorderCustomRange.Opacity = 1.0;
        }

        private void OnDecreaseStartPageClick(object sender, RoutedEventArgs e)
        {
            if (int.TryParse(TxtStartPage?.Text, out int cur))
            {
                cur = Math.Max(1, cur - 1);
                TxtStartPage.Text = cur.ToString();
            }
        }

        private void OnIncreaseStartPageClick(object sender, RoutedEventArgs e)
        {
            if (int.TryParse(TxtStartPage?.Text, out int cur))
            {
                cur = Math.Min(_totalPages > 0 ? _totalPages : 1, cur + 1);
                TxtStartPage.Text = cur.ToString();
            }
        }

        private void OnDecreaseEndPageClick(object sender, RoutedEventArgs e)
        {
            if (int.TryParse(TxtEndPage?.Text, out int cur))
            {
                cur = Math.Max(1, cur - 1);
                TxtEndPage.Text = cur.ToString();
            }
        }

        private void OnIncreaseEndPageClick(object sender, RoutedEventArgs e)
        {
            if (int.TryParse(TxtEndPage?.Text, out int cur))
            {
                cur = Math.Min(_totalPages > 0 ? _totalPages : 1, cur + 1);
                TxtEndPage.Text = cur.ToString();
            }
        }

        private void OnStartEndPageChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (_isUpdatingRangeText) return;

            if (int.TryParse(TxtStartPage?.Text, out int start) && int.TryParse(TxtEndPage?.Text, out int end))
            {
                _isUpdatingRangeText = true;
                try
                {
                    if (TxtCustomRange != null)
                    {
                        TxtCustomRange.Text = start == end ? $"{start}" : $"{start}~{end}";
                    }
                }
                finally
                {
                    _isUpdatingRangeText = false;
                }
            }
            UpdateRangeSummary();
        }

        private void OnCustomRangeTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (_isUpdatingRangeText) return;

            string text = TxtCustomRange?.Text?.Trim() ?? "";
            string unified = text.Replace('~', '-');
            if (unified.Contains("-"))
            {
                var parts = unified.Split('-');
                if (parts.Length == 2 && int.TryParse(parts[0].Trim(), out int s) && int.TryParse(parts[1].Trim(), out int endVal))
                {
                    _isUpdatingRangeText = true;
                    try
                    {
                        if (TxtStartPage != null) TxtStartPage.Text = s.ToString();
                        if (TxtEndPage != null) TxtEndPage.Text = endVal.ToString();
                    }
                    finally
                    {
                        _isUpdatingRangeText = false;
                    }
                }
            }
            else if (int.TryParse(unified, out int single))
            {
                _isUpdatingRangeText = true;
                try
                {
                    if (TxtStartPage != null) TxtStartPage.Text = single.ToString();
                    if (TxtEndPage != null) TxtEndPage.Text = single.ToString();
                }
                finally
                {
                    _isUpdatingRangeText = false;
                }
            }

            UpdateRangeSummary();
        }

        private void UpdateRangeSummary()
        {
            if (TxtRangeSummary == null) return;

            string rangeText = TxtCustomRange?.Text ?? "";
            var pages = ParsePageRanges(rangeText, _totalPages > 0 ? _totalPages : 9999);
            TxtRangeSummary.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["PdfRangeSummaryFmt"], pages.Count);
        }

        #endregion

        private void OnDecreaseCopiesClick(object sender, RoutedEventArgs e)
        {
            _copies = Math.Max(1, _copies - 1);
            TxtCopies.Text = _copies.ToString();
        }

        private void OnIncreaseCopiesClick(object sender, RoutedEventArgs e)
        {
            _copies = Math.Min(10000, _copies + 1);
            TxtCopies.Text = _copies.ToString();
        }

        private void OnCopiesTextChanged(object sender, TextChangedEventArgs e)
        {
            if (TxtCopies == null) return;
            if (int.TryParse(TxtCopies.Text?.Trim(), out int typed))
            {
                int clamped = Math.Max(1, Math.Min(10000, typed));
                _copies = clamped;
                if (typed > 10000)
                {
                    TxtCopies.Text = "10000";
                    TxtCopies.CaretIndex = TxtCopies.Text.Length;
                }
            }
        }

        private void LoadGlobalPrintOptions()
        {
            _isSyncingPdfPrintOptions = true;
            try
            {
                var s = AppSettings.Default;
                if (CboPdfPrintMethod != null)
                {
                    CboPdfPrintMethod.SelectedIndex = s.IsRibbon ? 1 : 0;
                }
                if (CboPdfPaperSensor != null)
                {
                    string pt = s.PaperType ?? "GAP";
                    CboPdfPaperSensor.SelectedIndex = pt == "BLINE" ? 1 : (pt == "CONTINUOUS" ? 2 : 0);
                }
                if (CboPdfPostPrintAction != null)
                {
                    string act = s.PostPrintAction ?? "DEFAULT";
                    int idx = 0;
                    for (int i = 0; i < CboPdfPostPrintAction.Items.Count; i++)
                    {
                        if ((CboPdfPostPrintAction.Items[i] as ComboBoxItem)?.Tag?.ToString() == act)
                        {
                            idx = i;
                            break;
                        }
                    }
                    CboPdfPostPrintAction.SelectedIndex = idx;
                }
                if (CboPdfPrinterDpi != null)
                {
                    CboPdfPrinterDpi.SelectedIndex = s.PrinterDpi == 203 ? 1 : (s.PrinterDpi == 300 ? 2 : 0);
                }
                if (CboPdfPrintSpeed != null)
                {
                    int clampedSpeed = Math.Max(2, Math.Min(8, s.PrintSpeed > 0 ? s.PrintSpeed : 4));
                    CboPdfPrintSpeed.SelectedIndex = clampedSpeed - 2;
                }
                if (CboPdfPrintDarkness != null)
                {
                    int clampedDark = Math.Max(1, Math.Min(15, s.PrintDarkness > 0 ? s.PrintDarkness : 8));
                    CboPdfPrintDarkness.SelectedIndex = clampedDark - 1;
                }
                if (TxtPdfOffsetX != null) TxtPdfOffsetX.Text = s.PrinterOffsetX.ToString();
                if (TxtPdfOffsetY != null) TxtPdfOffsetY.Text = s.PrinterOffsetY.ToString();
            }
            finally
            {
                _isSyncingPdfPrintOptions = false;
            }
        }

        private void SaveGlobalPrintOptions()
        {
            if (_isSyncingPdfPrintOptions) return;

            var s = AppSettings.Default;
            if (CboPdfPrintMethod != null && CboPdfPrintMethod.SelectedIndex >= 0)
            {
                s.IsRibbon = (CboPdfPrintMethod.SelectedIndex == 1);
            }
            if (CboPdfPaperSensor != null && CboPdfPaperSensor.SelectedItem is ComboBoxItem sensorItem && sensorItem.Tag != null)
            {
                s.PaperType = sensorItem.Tag.ToString();
            }
            if (CboPdfPostPrintAction != null && CboPdfPostPrintAction.SelectedItem is ComboBoxItem postItem && postItem.Tag != null)
            {
                s.PostPrintAction = postItem.Tag.ToString();
            }
            if (CboPdfPrinterDpi != null && CboPdfPrinterDpi.SelectedItem is ComboBoxItem dpiItem && int.TryParse(dpiItem.Tag?.ToString(), out int dpiVal))
            {
                s.PrinterDpi = (dpiVal == 203 || dpiVal == 300) ? dpiVal : 0;
            }
            if (CboPdfPrintSpeed != null && CboPdfPrintSpeed.SelectedItem is ComboBoxItem speedItem && int.TryParse(speedItem.Tag?.ToString(), out int speedVal))
            {
                s.PrintSpeed = Math.Max(2, Math.Min(8, speedVal));
            }
            if (CboPdfPrintDarkness != null && CboPdfPrintDarkness.SelectedItem is ComboBoxItem darkItem && int.TryParse(darkItem.Tag?.ToString(), out int darkVal))
            {
                s.PrintDarkness = Math.Max(1, Math.Min(15, darkVal));
            }
            if (TxtPdfOffsetX != null)
            {
                if (int.TryParse(TxtPdfOffsetX.Text?.Trim(), out int offX))
                {
                    s.PrinterOffsetX = Math.Max(-50, Math.Min(50, offX));
                }
                TxtPdfOffsetX.Text = s.PrinterOffsetX.ToString();
            }
            if (TxtPdfOffsetY != null)
            {
                if (int.TryParse(TxtPdfOffsetY.Text?.Trim(), out int offY))
                {
                    s.PrinterOffsetY = Math.Max(-50, Math.Min(50, offY));
                }
                TxtPdfOffsetY.Text = s.PrinterOffsetY.ToString();
            }

            if (_paperWidthMm >= 10 && _paperWidthMm <= 300)
                s.PdfLastPaperWidthMm = _paperWidthMm;
            if (_paperHeightMm >= 10 && _paperHeightMm <= 500)
                s.PdfLastPaperHeightMm = _paperHeightMm;
            if (CboPrinters?.SelectedItem != null)
            {
                string selPrinter = CboPrinters.SelectedItem.ToString();
                if (!string.IsNullOrWhiteSpace(selPrinter))
                    s.LastSelectedPrinterName = selPrinter;
            }

            s.Save();

            if (s.PrinterDpi == 203 || s.PrinterDpi == 300)
            {
                PRINT_INFO_CLASS.PrinterInfo.printer_DPI = s.PrinterDpi;
            }
            else if (CboPrinters?.SelectedItem != null)
            {
                PrinterService.SyncGlobalPrinterDpi(CboPrinters.SelectedItem.ToString());
            }
        }

        private void OnPdfPrintOptionChanged(object sender, SelectionChangedEventArgs e)
        {
            SaveGlobalPrintOptions();
        }

        private void OnPdfOffsetLostFocus(object sender, RoutedEventArgs e)
        {
            SaveGlobalPrintOptions();
        }

        private void OnCloseClick(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        #endregion

        #region Actions: Print & Canvas Import

        private void OnImportToCanvasClick(object sender, RoutedEventArgs e)
        {
            var loc = BarcodePrint.Services.LocalizationService.Instance;
            int targetDpi = PRINT_INFO_CLASS.PrinterInfo.printer_DPI > 0 ? (int)PRINT_INFO_CLASS.PrinterInfo.printer_DPI : 203;
            string tempPng = PdfRenderHelper.SavePageToTempPng(_pdfFilePath, _currentPageIndex, targetDpi);
            if (string.IsNullOrEmpty(tempPng) || !File.Exists(tempPng))
            {
                MessageBox.Show(loc["PdfExtractImageFailed"], loc["MsgNoticeTitle"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (_importToCanvasCallback != null)
            {
                _importToCanvasCallback.Invoke(tempPng, _paperWidthMm, _paperHeightMm);
                this.DialogResult = true;
                this.Close();
            }
            else
            {
                MessageBox.Show(string.Format(loc["PdfImageSavedFmt"], tempPng), loc["MsgNoticeTitle"], MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private async void OnDirectPrintClick(object sender, RoutedEventArgs e)
        {
            var loc = BarcodePrint.Services.LocalizationService.Instance;
            string printerName = CboPrinters.SelectedItem?.ToString();
            if (string.IsNullOrEmpty(printerName))
            {
                MessageBox.Show(loc["PdfSelectPrinterMsg"], loc["MsgNoticeTitle"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 인쇄 대상 페이지 목록 파싱
            List<int> targetPages = new List<int>();
            if (RbAllPages.IsChecked == true)
            {
                for (int i = 0; i < _totalPages; i++) targetPages.Add(i);
            }
            else if (RbCurrentPage.IsChecked == true)
            {
                targetPages.Add(_currentPageIndex);
            }
            else
            {
                targetPages = ParsePageRanges(TxtCustomRange?.Text ?? "", _totalPages);
                if (targetPages.Count == 0)
                {
                    MessageBox.Show(string.Format(loc["PdfInvalidRangeFmt"], _totalPages), loc["MsgNoticeTitle"], MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            if (targetPages.Count == 0)
            {
                MessageBox.Show(loc["PdfNoTargetPages"], loc["MsgNoticeTitle"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            SaveGlobalPrintOptions();
            if (TxtCopies != null) TxtCopies.Text = _copies.ToString();
            var locPrint = BarcodePrint.Services.LocalizationService.Instance;
            TxtBottomStatus.Text = string.Format(locPrint["PdfPrintingStatusFmt"], targetPages.Count, printerName);
            this.IsEnabled = false;

            try
            {
                int copies = _copies;
                int rotation = _rotationAngle;
                double paperW = _paperWidthMm;
                double paperH = _paperHeightMm;
                string pdfPath = _pdfFilePath;

                await Task.Run(() =>
                {
                    ExecuteDirectPrint(printerName, pdfPath, targetPages, copies, rotation, paperW, paperH);
                });

                TxtBottomStatus.Text = string.Format(locPrint["PdfPrintDoneStatusFmt"], targetPages.Count, copies);
                MessageBox.Show(string.Format(locPrint["PdfPrintDoneMsgFmt"], targetPages.Count, _copies), locPrint["MsgPrintCompleteTitle"], MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                TxtBottomStatus.Text = string.Format(locPrint["PdfPrintFailedStatusFmt"], ex.Message);
                TroubleshootingGuideWindow.ShowPrintErrorWithGuidePrompt(ex.Message, this);
            }
            finally
            {
                this.IsEnabled = true;
            }
        }

        private void ExecuteDirectPrint(string printerName, string pdfPath, List<int> pages, int copies, int rotation, double paperWMm, double paperHMm)
        {
            var settings = AppSettings.Default;
            int manualDpi = settings.PrinterDpi;
            int targetDpi = (manualDpi == 203 || manualDpi == 300)
                ? manualDpi
                : PrinterService.ResolvePrinterDpi(printerName);
            if (targetDpi <= 0) targetDpi = 203;

            bool useRibbon = settings.IsRibbon;
            string paperType = settings.PaperType ?? "GAP";
            string postAction = settings.PostPrintAction ?? "DEFAULT";
            int offX = settings.PrinterOffsetX;
            int offY = settings.PrinterOffsetY;
            int gapHeight = Math.Max(0, settings.GapHeight);
            int speed = Math.Max(2, Math.Min(8, settings.PrintSpeed));
            int darkness = Math.Max(1, Math.Min(15, settings.PrintDarkness));

            string postCmds = BuildPdfPostPrintCommands(postAction, settings.PostPrintOffset, settings.LimitFeedMm);
            var printerSvc = new PrinterService();
            var cachedPrinters = new List<UsbPrinterInfo>();
            try { cachedPrinters = printerSvc.GetVerifiedPrinters(new List<string>()); } catch { }

            int outerLoops = pages.Count == 1 ? 1 : copies;
            int tsplPageCopies = pages.Count == 1 ? copies : 1;

            for (int copy = 0; copy < outerLoops; copy++)
            {
                foreach (int pageIdx in pages)
                {
                    using (var bmp = PdfRenderHelper.RenderPageToBitmap(pdfPath, pageIdx, targetDpi))
                    {
                        if (bmp == null) continue;

                        if (rotation != 0)
                        {
                            switch (rotation)
                            {
                                case 90: bmp.RotateFlip(RotateFlipType.Rotate90FlipNone); break;
                                case 180: bmp.RotateFlip(RotateFlipType.Rotate180FlipNone); break;
                                case 270: bmp.RotateFlip(RotateFlipType.Rotate270FlipNone); break;
                            }
                        }

                        int dotW = Math.Max(16, (int)Math.Round(paperWMm / 25.4 * targetDpi));
                        int dotH = Math.Max(16, (int)Math.Round(paperHMm / 25.4 * targetDpi));

                        using (var labelBmp = new Bitmap(dotW, dotH, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                        {
                            using (var g = Graphics.FromImage(labelBmp))
                            {
                                g.Clear(Color.White);
                                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                                g.DrawImage(bmp, 0, 0, dotW, dotH);
                            }

                            bool sentTspl = false;
                            int prevPaperWInt = PRINT_INFO_CLASS.PrinterInfo.Paper_Width;
                            int prevPaperHInt = PRINT_INFO_CLASS.PrinterInfo.Paper_Height;
                            double prevW = PRINT_INFO_CLASS.PrinterInfo.Paper_Width_Mm;
                            double prevH = PRINT_INFO_CLASS.PrinterInfo.Paper_Height_Mm;
                            string prevType = PRINT_INFO_CLASS.PrinterInfo.PaperType;
                            bool prevRibbon = PRINT_INFO_CLASS.PrinterInfo.bRibbon;
                            int prevOffX = PRINT_INFO_CLASS.PrinterInfo.offset_X;
                            int prevOffY = PRINT_INFO_CLASS.PrinterInfo.offset_Y;
                            float prevDpi = PRINT_INFO_CLASS.PrinterInfo.printer_DPI;
                            int prevGap = PRINT_INFO_CLASS.PrinterInfo.nGAP;
                            int prevSpeed = PRINT_INFO_CLASS.PrinterInfo.nPrintSpeed;
                            int prevDark = PRINT_INFO_CLASS.PrinterInfo.nDarkness;

                            try
                            {
                                PRINT_INFO_CLASS.PrinterInfo.Paper_Width = (int)Math.Round(paperWMm);
                                PRINT_INFO_CLASS.PrinterInfo.Paper_Height = (int)Math.Round(paperHMm);
                                PRINT_INFO_CLASS.PrinterInfo.Paper_Width_Mm = paperWMm;
                                PRINT_INFO_CLASS.PrinterInfo.Paper_Height_Mm = paperHMm;
                                PRINT_INFO_CLASS.PrinterInfo.PaperType = paperType == "BLINE" ? PAPER_TYPE.BLINE : (paperType == "CONTINUOUS" ? PAPER_TYPE.CONTINEUS : PAPER_TYPE.GAP);
                                PRINT_INFO_CLASS.PrinterInfo.bRibbon = useRibbon;
                                PRINT_INFO_CLASS.PrinterInfo.offset_X = offX;
                                PRINT_INFO_CLASS.PrinterInfo.offset_Y = offY;
                                PRINT_INFO_CLASS.PrinterInfo.printer_DPI = targetDpi;
                                PRINT_INFO_CLASS.PrinterInfo.nGAP = gapHeight;
                                PRINT_INFO_CLASS.PrinterInfo.nPrintSpeed = speed;
                                PRINT_INFO_CLASS.PrinterInfo.nDarkness = darkness;

                                byte[] tsplBytes = PrintManager.ConvertBitmapToTSPL_(labelBmp, tsplPageCopies, postCmds);
                                sentTspl = printerSvc.SendLabelPrintBytes(printerName, tsplBytes, cachedPrinters, out _);
                            }
                            catch
                            {
                                sentTspl = false;
                            }
                            finally
                            {
                                PRINT_INFO_CLASS.PrinterInfo.Paper_Width = prevPaperWInt;
                                PRINT_INFO_CLASS.PrinterInfo.Paper_Height = prevPaperHInt;
                                PRINT_INFO_CLASS.PrinterInfo.Paper_Width_Mm = prevW;
                                PRINT_INFO_CLASS.PrinterInfo.Paper_Height_Mm = prevH;
                                PRINT_INFO_CLASS.PrinterInfo.PaperType = prevType;
                                PRINT_INFO_CLASS.PrinterInfo.bRibbon = prevRibbon;
                                PRINT_INFO_CLASS.PrinterInfo.offset_X = prevOffX;
                                PRINT_INFO_CLASS.PrinterInfo.offset_Y = prevOffY;
                                PRINT_INFO_CLASS.PrinterInfo.printer_DPI = prevDpi;
                                PRINT_INFO_CLASS.PrinterInfo.nGAP = prevGap;
                                PRINT_INFO_CLASS.PrinterInfo.nPrintSpeed = prevSpeed;
                                PRINT_INFO_CLASS.PrinterInfo.nDarkness = prevDark;
                            }

                            if (!sentTspl)
                            {
                                int fallbackCopies = pages.Count == 1 ? copies : 1;
                                // Windows PrintDocument 폴백 (비-TSPL 드라이버 프린터용)
                                using (var printDoc = new PrintDocument())
                                {
                                    printDoc.PrinterSettings.PrinterName = printerName;
                                    printDoc.PrinterSettings.Copies = (short)Math.Max(1, Math.Min(short.MaxValue, fallbackCopies));
                                    printDoc.PrintController = new StandardPrintController();

                                    int widthHundredths = (int)Math.Round(paperWMm / 25.4 * 100);
                                    int heightHundredths = (int)Math.Round(paperHMm / 25.4 * 100);
                                    printDoc.DefaultPageSettings.PaperSize = new PaperSize("CustomLabel", widthHundredths, heightHundredths);
                                    printDoc.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);

                                    printDoc.PrintPage += (s, ev) =>
                                    {
                                        ev.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                                        ev.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                                        ev.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                                        ev.Graphics.DrawImage(bmp, ev.MarginBounds);
                                        ev.HasMorePages = false;
                                    };

                                    printDoc.Print();
                                }
                            }
                        }
                    }
                }
            }
        }

        private static string BuildPdfPostPrintCommands(string postPrintAction, int postPrintOffset, double limitFeedMm)
        {
            var sb = new System.Text.StringBuilder();
            if (postPrintOffset != 0) sb.Append($"OFFSET {postPrintOffset} mm\r\n");
            if (limitFeedMm > 0) sb.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture, "LIMITFEED {0:F1} mm\r\n", limitFeedMm));
            switch (postPrintAction)
            {
                case "CUTTER":
                    sb.Append("SET PEEL OFF\r\nSET TEAR OFF\r\nSET CUTTER 1\r\n");
                    break;
                case "TEAR":
                    sb.Append("SET CUTTER OFF\r\nSET PEEL OFF\r\nSET TEAR ON\r\n");
                    break;
                case "PEEL":
                    sb.Append("SET CUTTER OFF\r\nSET TEAR OFF\r\nSET PEEL ON\r\n");
                    break;
                case "NONE":
                    sb.Append("SET CUTTER OFF\r\nSET TEAR OFF\r\nSET PEEL OFF\r\n");
                    break;
            }
            return sb.Length > 0 ? sb.ToString() : null;
        }

        private List<int> ParsePageRanges(string text, int maxPage)
        {
            var result = new HashSet<int>();
            if (string.IsNullOrWhiteSpace(text)) return result.ToList();

            // 물결(~)과 하이픈(-) 모두 구간 구분자로 통일 처리
            var tokens = text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var token in tokens)
            {
                string t = token.Trim().Replace('~', '-');
                if (t.Contains("-"))
                {
                    var range = t.Split('-');
                    if (range.Length == 2 && int.TryParse(range[0].Trim(), out int start) && int.TryParse(range[1].Trim(), out int end))
                    {
                        int min = Math.Min(start, end);
                        int max = Math.Max(start, end);
                        for (int p = min; p <= max; p++)
                        {
                            if (p >= 1 && p <= maxPage) result.Add(p - 1);
                        }
                    }
                }
                else if (int.TryParse(t, out int singlePage))
                {
                    if (singlePage >= 1 && singlePage <= maxPage) result.Add(singlePage - 1);
                }
            }

            var list = result.ToList();
            list.Sort();
            return list;
        }

        #endregion

        protected override void OnClosed(EventArgs e)
        {
            try
            {
                SaveGlobalPrintOptions();
            }
            catch { }
            base.OnClosed(e);
            _cachedPageBitmap?.Dispose();
            _cachedPageBitmap = null;
        }
    }
}
