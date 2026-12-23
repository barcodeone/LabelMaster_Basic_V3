using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BarcodePrint.Model;
using BarcodePrint.Model.Addons;
using BarcodePrint.Model.Addons.Splitter;
using BarcodePrint.Services;
using Microsoft.Win32;
using ZXing;
using Color = System.Windows.Media.Color;

namespace BarcodePrint.WpfView.Addons
{
    public partial class BarcodeSplitterWindow : Window
    {
        public event Action BackToDashboardRequested;

        private void OnBackToDashboardClick(object sender, RoutedEventArgs e)
        {
            if (BackToDashboardRequested != null) BackToDashboardRequested.Invoke();
            else Close();
        }
        private sealed class LocalPdfEntry
        {
            public string FileName { get; set; }
            public string FullPath { get; set; }
            public string FolderHint { get; set; }
        }

        private sealed class ExtractedThumbVm : System.ComponentModel.INotifyPropertyChanged
        {
            public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
            public CroppedBarcodeItem Item { get; set; }
            public Bitmap TrimmedBitmap { get; set; }
            public string Title => $"#{Item.GlobalIndex + 1} ({Item.DisplayTitle})";
            public bool IsSelected
            {
                get => Item.IsSelected;
                set
                {
                    if (Item.IsSelected != value)
                    {
                        Item.IsSelected = value;
                        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsSelected)));
                    }
                }
            }
            private BitmapSource _previewSource;
            public BitmapSource PreviewSource
            {
                get => _previewSource;
                set
                {
                    _previewSource = value;
                    PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(PreviewSource)));
                }
            }
        }

        private readonly IStoreLicenseService _licenseService = StoreLicenseService.Instance;
        private readonly List<string> _loadedPdfPaths = new List<string>();
        private readonly Dictionary<string, int> _pdfPageCounts = new Dictionary<string, int>();
        private readonly GridSplitConfig _config = new GridSplitConfig();
        private readonly List<UserGridPreset> _presets = UserGridPreset.LoadPresets();
        private readonly ObservableCollection<ExtractedThumbVm> _resultItems = new ObservableCollection<ExtractedThumbVm>();

        private int _currentPageGlobalIndex = 0;
        private int _totalPagesAllDocs = 0;
        private Bitmap _currentPageBitmap;
        private bool _isInitializingUi = true;

        public BarcodeSplitterWindow()
        {
            InitializeComponent();
            _licenseService.LicenseChanged += OnLicenseChanged;

            LoadPrinters();
            LoadLocalPdfs();
            LoadPresetCombo();

            GridPreviewCtrl.Config = _config;
            GridPreviewCtrl.ConfigChangedByUser += (s, cfg) => UpdateWizardAnalysisOverlays();
            GridPreviewCtrl.CellSelected += (s, cell) =>
            {
                if (TxtSelectedCellStatus != null)
                    TxtSelectedCellStatus.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["SplitSelectedCellFmt"], cell.row + 1, cell.col + 1);
                UpdateSingleCellPreview();
            };
            GridPreviewCtrl.CellDoubleClicked += (s, cell) =>
            {
                RbViewSingleLabel.IsChecked = true;
            };

            ItemsExtracted.ItemsSource = _resultItems;
            if (TxtGenTitle != null) TxtGenTitle.Text = BarcodePrint.Services.LocalizationService.Instance["UI_d350cc82"];
            if (TxtGenSub != null) TxtGenSub.Text = BarcodePrint.Services.LocalizationService.Instance["UI_a44c6912"];
            _isInitializingUi = false;
            RefreshLicenseBanner();
            UpdateGenPreview();
        }

        protected override void OnClosed(EventArgs e)
        {
            _licenseService.LicenseChanged -= OnLicenseChanged;
            _currentPageBitmap?.Dispose();
            base.OnClosed(e);
        }

        private void OnLicenseChanged(object sender, AddonModuleType module)
        {
            if (module == AddonModuleType.BarcodeSplitter)
            {
                Dispatcher.BeginInvoke(new Action(RefreshLicenseBanner));
            }
        }

        private void RefreshLicenseBanner()
        {
            var state = _licenseService.GetModuleState(AddonModuleType.BarcodeSplitter);
            TxtLicenseBanner.Text = state.HeaderBannerText;
            BtnUpgradeNow.Visibility = state.IsPurchased ? Visibility.Collapsed : Visibility.Visible;

            if (state.IsPurchased)
            {
                LicenseBadgeBorder.Background = new SolidColorBrush(Color.FromRgb(6, 78, 59));
                LicenseBadgeBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(16, 185, 129));
                TxtLicenseBanner.Foreground = new SolidColorBrush(Color.FromRgb(167, 243, 208));
            }
            else if (state.Status == AddonLicenseStatus.DailyTicketExhausted)
            {
                LicenseBadgeBorder.Background = new SolidColorBrush(Color.FromRgb(120, 53, 15));
                LicenseBadgeBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(245, 158, 11));
                TxtLicenseBanner.Foreground = new SolidColorBrush(Color.FromRgb(253, 230, 138));
            }
            else
            {
                LicenseBadgeBorder.Background = new SolidColorBrush(Color.FromArgb(140, 30, 58, 138));
                LicenseBadgeBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(96, 165, 250));
                TxtLicenseBanner.Foreground = new SolidColorBrush(Color.FromRgb(219, 234, 254));
            }
        }

        private Window ResolveOwnerWindow()
        {
            return this.IsLoaded && this.IsVisible ? this : Application.Current?.MainWindow;
        }

        private void OnUpgradeClick(object sender, RoutedEventArgs e)
        {
            var dlg = new AddonPurchaseDialog(AddonModuleType.BarcodeSplitter) { Owner = ResolveOwnerWindow() };
            dlg.ShowDialog();
            RefreshLicenseBanner();
        }

        private bool EnsureCanExecuteOrShowPurchase()
        {
            if (_licenseService.GetModuleState(AddonModuleType.BarcodeSplitter).CanExecuteAction)
            {
                return true;
            }

            var dlg = new AddonPurchaseDialog(AddonModuleType.BarcodeSplitter) { Owner = ResolveOwnerWindow() };
            dlg.ShowDialog();
            RefreshLicenseBanner();
            return _licenseService.GetModuleState(AddonModuleType.BarcodeSplitter).CanExecuteAction;
        }

        private bool _isLoadingPrinters = false;

        private async void LoadPrinters()
        {
            _isLoadingPrinters = true;
            try
            {
                var printers = await Task.Run(() => AddonPrintHelper.GetAvailablePrinters());
                CboPrinters.ItemsSource = printers;
                string pref = AddonPrintHelper.ResolvePreferredPrinter(printers);
                if (!string.IsNullOrEmpty(pref)) CboPrinters.SelectedItem = pref;
            }
            catch { }
            finally
            {
                _isLoadingPrinters = false;
            }
        }

        private void OnPrinterSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializingUi || _isLoadingPrinters) return;
            AddonPrintHelper.SavePreferredPrinter(CboPrinters.SelectedItem?.ToString());
        }

        private void OnOpenPrinterSettingsClick(object sender, RoutedEventArgs e)
        {
            string updated = AddonPrintHelper.OpenPrinterSettingsDialog(CboPrinters, CboPrinters.SelectedItem?.ToString());
            if (!string.IsNullOrWhiteSpace(updated))
            {
                AddonPrintHelper.SavePreferredPrinter(updated);
            }
            LoadPrinters();
        }

        private void OnPrinterComboDropDownOpened(object sender, EventArgs e)
        {
            if (!(sender is ComboBox combo)) return;
            var popup = (combo.Template?.FindName("Popup", combo) ?? combo.Template?.FindName("PART_Popup", combo))
                as System.Windows.Controls.Primitives.Popup;
            if (popup == null) return;

            if (popup.Child is FrameworkElement fe)
            {
                fe.MaxWidth = 340;
            }

            popup.Placement = System.Windows.Controls.Primitives.PlacementMode.Custom;
            popup.CustomPopupPlacementCallback = (popupSize, targetSize, offset) =>
            {
                double x = targetSize.Width - popupSize.Width;
                if (x > 0) x = 0;
                return new[]
                {
                    new System.Windows.Controls.Primitives.CustomPopupPlacement(
                        new System.Windows.Point(x, targetSize.Height),
                        System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal)
                };
            };

            // 이미 열린 상태에서도 즉시 위치 재계산
            double curOffset = popup.HorizontalOffset;
            popup.HorizontalOffset = curOffset + 0.1;
            popup.HorizontalOffset = curOffset;
        }

        private void LoadPresetCombo()
        {
            CboGridPresets.ItemsSource = _presets;
            var def = _presets.FirstOrDefault(p => p.Cols == 4 && p.Rows == 10) ?? _presets.FirstOrDefault();
            if (def != null)
            {
                CboGridPresets.SelectedItem = def;
                ApplyPresetToConfig(def);
            }
        }

        private void LoadLocalPdfs()
        {
            var list = new List<LocalPdfEntry>();
            string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

            if (Directory.Exists(downloads))
            {
                try
                {
                    var files = new DirectoryInfo(downloads).GetFiles("*.pdf")
                        .OrderByDescending(f => f.LastWriteTime)
                        .Take(5);
                    foreach (var f in files)
                    {
                        list.Add(new LocalPdfEntry
                        {
                            FileName = f.Name,
                            FullPath = f.FullName,
                            FolderHint = $"Downloads · {f.LastWriteTime:yyyy-MM-dd HH:mm}"
                        });
                    }
                }
                catch { }
            }

            LstLocalPdfs.ItemsSource = list;
        }

        private void OnRefreshLocalPdfsClick(object sender, RoutedEventArgs e) => LoadLocalPdfs();

        private void OnQuickOpenLocalPdfClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string path && File.Exists(path))
            {
                OpenPdfFiles(new[] { path });
            }
        }

        private void OnLocalPdfDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (LstLocalPdfs.SelectedItem is LocalPdfEntry entry && File.Exists(entry.FullPath))
            {
                OpenPdfFiles(new[] { entry.FullPath });
            }
        }

        private void OnWindowDragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private void OnWindowDrop(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                var files = (string[])e.Data.GetData(DataFormats.FileDrop);
                var pdfs = files?.Where(f => f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)).ToArray();
                if (pdfs != null && pdfs.Length > 0)
                {
                    OpenPdfFiles(pdfs);
                }
            }
        }

        private void OnOpenPdfClick(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "PDF 문서 (*.pdf)|*.pdf", Multiselect = true };
            if (dlg.ShowDialog() == true && dlg.FileNames.Length > 0)
            {
                OpenPdfFiles(dlg.FileNames);
            }
        }

        private void OpenPdfFiles(string[] paths)
        {
            _loadedPdfPaths.Clear();
            _pdfPageCounts.Clear();
            _totalPagesAllDocs = 0;

            foreach (string p in paths)
            {
                if (!File.Exists(p)) continue;
                int count = PdfRenderHelper.GetPdfPageCount(p);
                if (count > 0)
                {
                    _loadedPdfPaths.Add(p);
                    _pdfPageCounts[p] = count;
                    _totalPagesAllDocs += count;
                }
            }

            if (_totalPagesAllDocs <= 0)
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_f8e38de9"], BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            _currentPageGlobalIndex = 0;
            TxtWizardFileLabel.Text = _loadedPdfPaths.Count == 1
                ? Path.GetFileName(_loadedPdfPaths[0])
                : $"{Path.GetFileName(_loadedPdfPaths[0])} 외 {_loadedPdfPaths.Count - 1}개";

            SwitchStage(2);
            LoadCurrentWizardPage();
        }

        private (string pdfPath, int localPageIndex) ResolveGlobalPage(int globalPageIndex)
        {
            int offset = 0;
            foreach (string path in _loadedPdfPaths)
            {
                int count = _pdfPageCounts[path];
                if (globalPageIndex < offset + count)
                {
                    return (path, globalPageIndex - offset);
                }
                offset += count;
            }
            return (_loadedPdfPaths.FirstOrDefault(), 0);
        }

        private void LoadCurrentWizardPage()
        {
            if (_totalPagesAllDocs <= 0) return;
            var (path, localIdx) = ResolveGlobalPage(_currentPageGlobalIndex);

            _currentPageBitmap?.Dispose();
            _currentPageBitmap = PdfRenderHelper.RenderFullPageForSplit(path, localIdx, 2480);
            GridPreviewCtrl.SetPageBitmap(_currentPageBitmap);
            TxtPdfPageStatus.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["SplitPageFmt"], _currentPageGlobalIndex + 1, _totalPagesAllDocs);

            UpdateWizardAnalysisOverlays();
            UpdateSingleCellPreview();
        }

        private void UpdateWizardAnalysisOverlays()
        {
            if (_currentPageBitmap == null) return;

            var blanks = PdfBarcodeSplitterEngine.DetectBlankCellsOnPage(_currentPageBitmap, _config);
            GridPreviewCtrl.BlankCells = blanks;

            var clip = PdfBarcodeSplitterEngine.CheckGridBoundaryClipping(_currentPageBitmap, _config);
            ClippingWarningBanner.Visibility = clip.IsClipped ? Visibility.Visible : Visibility.Collapsed;
            if (clip.IsClipped)
            {
                TxtClippingWarning.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_72dc2818"], clip.CuttingLinesCount, clip.DetectedRows);
            }
        }

        private void UpdateSingleCellPreview()
        {
            if (_currentPageBitmap == null || RbViewSingleLabel.IsChecked != true) return;

            var cell = GridPreviewCtrl.HighlightedCell ?? (0, 0);
            var item = new CroppedBarcodeItem
            {
                SourcePageIndex = _currentPageGlobalIndex,
                RowIndex = cell.row,
                ColIndex = cell.col,
                NormalizedRect = _config.NormalizedCellRect(cell.row, cell.col)
            };

            using (var trimmed = PdfBarcodeSplitterEngine.ExtractTrimmedCellContent(_currentPageBitmap, item, _config.AutoTrimLabelWhitespace, _config.SmartCenterText))
            using (var finalBmp = PdfBarcodeSplitterEngine.RenderTrimmedCellToFinalLabel(
                trimmed,
                _config.OutputPaperWidthMm,
                _config.OutputPaperHeightMm,
                400,
                _config.BarcodeZoomScale,
                _config.LabelContentOffsetX,
                _config.LabelContentOffsetY,
                _config.TextOverlay,
                0,
                1))
            {
                ImgSingleCellPreview.Source = ToBitmapSource(finalBmp);
            }
        }

        private void SwitchStage(int stage)
        {
            StageHomeGrid.Visibility = stage == 1 ? Visibility.Visible : Visibility.Collapsed;
            StageWizardGrid.Visibility = stage == 2 ? Visibility.Visible : Visibility.Collapsed;
            StageResultsGrid.Visibility = stage == 3 ? Visibility.Visible : Visibility.Collapsed;
            StageGeneratorGrid.Visibility = stage == 4 ? Visibility.Visible : Visibility.Collapsed;
            if (BarcodePrint.Services.ThemeService.Instance.IsDarkTheme)
            {
                DependencyObject targetStage = stage == 1 ? (DependencyObject)StageHomeGrid
                    : stage == 2 ? StageWizardGrid
                    : stage == 3 ? StageResultsGrid
                    : StageGeneratorGrid;
                Dispatcher.BeginInvoke((Action)(() => BarcodePrint.Services.ThemeService.Instance.RefreshElementTheme(targetStage)),
                    System.Windows.Threading.DispatcherPriority.Loaded);
            }
            BtnBackHome.Visibility = stage > 1 ? Visibility.Visible : Visibility.Collapsed;
            if (BtnOpenGenerator != null)
            {
                BtnOpenGenerator.Visibility = stage == 4 ? Visibility.Collapsed : Visibility.Visible;
            }
            if (stage == 4) UpdateGenPreview();
        }

        private void OnOpenGeneratorClick(object sender, RoutedEventArgs e) => SwitchStage(4);
        private void OnBackToHomeClick(object sender, RoutedEventArgs e) => SwitchStage(1);
        private void OnBackToWizardClick(object sender, RoutedEventArgs e) => SwitchStage(2);

        private void OnWizardViewModeChanged(object sender, RoutedEventArgs e)
        {
            if (_isInitializingUi) return;
            bool isSingle = RbViewSingleLabel.IsChecked == true;
            GridPreviewCtrl.Visibility = isSingle ? Visibility.Collapsed : Visibility.Visible;
            SingleLabelPreviewBox.Visibility = isSingle ? Visibility.Visible : Visibility.Collapsed;
            if (isSingle) UpdateSingleCellPreview();
        }

        private void OnPrevPdfPageClick(object sender, RoutedEventArgs e)
        {
            if (_currentPageGlobalIndex > 0)
            {
                _currentPageGlobalIndex--;
                LoadCurrentWizardPage();
            }
        }

        private void OnNextPdfPageClick(object sender, RoutedEventArgs e)
        {
            if (_currentPageGlobalIndex < _totalPagesAllDocs - 1)
            {
                _currentPageGlobalIndex++;
                LoadCurrentWizardPage();
            }
        }

        private void OnResetGridSplitsClick(object sender, RoutedEventArgs e)
        {
            _config.ResetAllCustomAdjustments();
            GridPreviewCtrl.InvalidateVisual();
            UpdateWizardAnalysisOverlays();
        }

        private void OnSaveCustomGridPresetClick(object sender, RoutedEventArgs e)
        {
            OnGridDimLostFocus(null, null);
            OnOutputSpecChanged(null, null);
            string name = $"사용자 {_config.Columns}×{_config.Rows} ({_config.OutputPaperWidthMm:0}×{_config.OutputPaperHeightMm:0}mm)";
            var item = new UserGridPreset
            {
                Name = name,
                Cols = _config.Columns,
                Rows = _config.Rows,
                TopMargin = _config.TopMarginRatio,
                BottomMargin = _config.BottomMarginRatio,
                LeftMargin = _config.LeftMarginRatio,
                RightMargin = _config.RightMarginRatio,
                PaperWidthMm = _config.OutputPaperWidthMm,
                PaperHeightMm = _config.OutputPaperHeightMm
            };
            _presets.Insert(0, item);
            UserGridPreset.SavePresets(_presets);
            CboGridPresets.ItemsSource = null;
            CboGridPresets.ItemsSource = _presets;
            CboGridPresets.SelectedItem = item;
            MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_489abfec"], name), BarcodePrint.Services.LocalizationService.Instance["Loc_dbe0a5e5"], MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void OnDeleteCustomGridPresetClick(object sender, RoutedEventArgs e)
        {
            if (_presets.Count <= 1)
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_a10551be"], BarcodePrint.Services.LocalizationService.Instance["Loc_0481cfe6"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (CboGridPresets.SelectedItem is UserGridPreset target)
            {
                if (MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_56c3c658"], target.Name), BarcodePrint.Services.LocalizationService.Instance["Loc_f34c0dec"], MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;
                _presets.Remove(target);
                UserGridPreset.SavePresets(_presets);
                CboGridPresets.ItemsSource = null;
                CboGridPresets.ItemsSource = _presets;
                CboGridPresets.SelectedIndex = 0;
            }
        }

        private void OnGridPresetChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializingUi) return;
            if (CboGridPresets.SelectedItem is UserGridPreset preset)
            {
                ApplyPresetToConfig(preset);
                GridPreviewCtrl.InvalidateVisual();
                UpdateWizardAnalysisOverlays();
                UpdateSingleCellPreview();
            }
        }

        private void ApplyPresetToConfig(UserGridPreset preset)
        {
            _isInitializingUi = true;
            _config.PresetName = preset.Name;
            _config.Columns = preset.Cols;
            _config.Rows = preset.Rows;
            _config.TopMarginRatio = preset.TopMargin;
            _config.BottomMarginRatio = preset.BottomMargin;
            _config.LeftMarginRatio = preset.LeftMargin;
            _config.RightMarginRatio = preset.RightMargin;
            _config.OutputPaperWidthMm = preset.PaperWidthMm;
            _config.OutputPaperHeightMm = preset.PaperHeightMm;

            TxtCols.Text = preset.Cols.ToString();
            TxtRows.Text = preset.Rows.ToString();
            TxtOutWidth.Text = preset.PaperWidthMm.ToString("0.#");
            TxtOutHeight.Text = preset.PaperHeightMm.ToString("0.#");
            _isInitializingUi = false;
        }

        private void OnGridDimLostFocus(object sender, RoutedEventArgs e)
        {
            if (int.TryParse(TxtCols.Text, out int c)) _config.Columns = c;
            if (int.TryParse(TxtRows.Text, out int r)) _config.Rows = r;
            GridPreviewCtrl.InvalidateVisual();
            UpdateWizardAnalysisOverlays();
        }

        private void OnOptionChanged(object sender, RoutedEventArgs e)
        {
            if (_isInitializingUi) return;
            _config.SkipBlankCells = true;
            _config.AutoTrimLabelWhitespace = true;
            _config.SmartCenterText = true;
            _config.TextOverlay.IsEnabled = ChkOverlayEnabled.IsChecked == true;
            _config.TextOverlay.IncludeItemIndex = ChkOverlayIndex.IsChecked == true;
            _config.TextOverlay.TemplateText = TxtOverlayText.Text;

            GridPreviewCtrl.InvalidateVisual();
            UpdateSingleCellPreview();
            RefreshResultPreviewsIfInStage3();
        }

        private void OnOverlayStyleChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializingUi) return;
            OnOutputSpecChanged(sender, new RoutedEventArgs());
        }

        private void OnOutputSpecChanged(object sender, RoutedEventArgs e)
        {
            if (double.TryParse(TxtOutWidth.Text, out double w) && w >= 10) _config.OutputPaperWidthMm = w;
            if (double.TryParse(TxtOutHeight.Text, out double h) && h >= 10) _config.OutputPaperHeightMm = h;
            if (double.TryParse(TxtZoomPct.Text, out double zp)) _config.BarcodeZoomScale = Math.Max(0.3, Math.Min(3.0, zp / 100.0));
            if (TxtContentOffsetX != null && double.TryParse(TxtContentOffsetX.Text, out double ox)) _config.LabelContentOffsetX = Math.Max(-30, Math.Min(30, ox));
            if (TxtContentOffsetY != null && double.TryParse(TxtContentOffsetY.Text, out double oy)) _config.LabelContentOffsetY = Math.Max(-30, Math.Min(30, oy));
            _config.TextOverlay.TemplateText = TxtOverlayText.Text;

            if (CboOverlayPos?.SelectedItem is ComboBoxItem posItem && posItem.Tag is string posTag)
            {
                if (posTag == "TopCenter") _config.TextOverlay.Position = TextOverlayPosition.TopCenter;
                else if (posTag == "BottomLeft") _config.TextOverlay.Position = TextOverlayPosition.BottomLeft;
                else _config.TextOverlay.Position = TextOverlayPosition.BottomCenter;
            }
            if (CboOverlayFont?.SelectedItem is ComboBoxItem fontItem && fontItem.Content is string fn && !string.IsNullOrWhiteSpace(fn))
            {
                _config.TextOverlay.FontFamilyName = fn;
            }
            if (TxtOverlayFontSize != null && double.TryParse(TxtOverlayFontSize.Text, out double ofs))
            {
                _config.TextOverlay.FontSize = Math.Max(6, Math.Min(28, ofs));
            }
            if (TxtOverlayOffsetX != null && double.TryParse(TxtOverlayOffsetX.Text, out double oox))
            {
                _config.TextOverlay.OffsetXMm = Math.Max(-25, Math.Min(25, oox));
            }
            if (TxtOverlayOffsetY != null && double.TryParse(TxtOverlayOffsetY.Text, out double ooy))
            {
                _config.TextOverlay.OffsetYMm = Math.Max(-25, Math.Min(25, ooy));
            }

            UpdateSingleCellPreview();
            RefreshResultPreviewsIfInStage3();
        }

        private void RefreshResultPreviewsIfInStage3()
        {
            if (StageResultsGrid == null || StageResultsGrid.Visibility != Visibility.Visible || _resultItems.Count == 0)
                return;

            int totalCount = _resultItems.Count;
            foreach (var vm in _resultItems)
            {
                if (vm.TrimmedBitmap == null) continue;
                using (var finalBmp = PdfBarcodeSplitterEngine.RenderTrimmedCellToFinalLabel(
                    vm.TrimmedBitmap,
                    _config.OutputPaperWidthMm,
                    _config.OutputPaperHeightMm,
                    203,
                    _config.BarcodeZoomScale,
                    _config.LabelContentOffsetX,
                    _config.LabelContentOffsetY,
                    _config.TextOverlay,
                    vm.Item.GlobalIndex,
                    totalCount))
                {
                    if (finalBmp != null)
                    {
                        vm.PreviewSource = ToBitmapSource(finalBmp);
                    }
                }
            }
        }

        private void OnQuickExpiryClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && int.TryParse(btn.Tag?.ToString(), out int months))
            {
                DateTime exp = DateTime.Now.AddMonths(months);
                ChkOverlayEnabled.IsChecked = true;
                TxtOverlayText.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_60731c97"], exp);
                _config.TextOverlay.IsEnabled = true;
                _config.TextOverlay.Mode = TextOverlayMode.ExpiryDate;
                _config.TextOverlay.TemplateText = TxtOverlayText.Text;
                UpdateSingleCellPreview();
                RefreshResultPreviewsIfInStage3();
            }
        }

        private void OnAutoDetectAndAlignClick(object sender, RoutedEventArgs e)
        {
            if (_currentPageBitmap == null) return;
            var detected = PdfBarcodeSplitterEngine.AutoDetectMarginsAndGrid(_currentPageBitmap);
            if (detected != null)
            {
                int targetRows = detected.EstimatedFullSheetRows ?? detected.SuggestedRows;
                _config.Columns = detected.SuggestedCols;
                _config.Rows = targetRows;
                _config.TopMarginRatio = detected.Top;
                _config.BottomMarginRatio = detected.Bottom;
                _config.LeftMarginRatio = detected.Left;
                _config.RightMarginRatio = detected.Right;

                TxtCols.Text = _config.Columns.ToString();
                TxtRows.Text = _config.Rows.ToString();
            }

            var aligned = PdfBarcodeSplitterEngine.AutoAlignGridToBarcodes(_currentPageBitmap, _config.Rows, _config.Columns);
            if (aligned != null)
            {
                _config.TopMarginRatio = aligned.TopMarginRatio;
                _config.BottomMarginRatio = aligned.BottomMarginRatio;
                _config.LeftMarginRatio = aligned.LeftMarginRatio;
                _config.RightMarginRatio = aligned.RightMarginRatio;
                _config.RowSplits = aligned.RowSplits;
                _config.ColSplits = aligned.ColSplits;
            }

            GridPreviewCtrl.InvalidateVisual();
            UpdateWizardAnalysisOverlays();
            UpdateSingleCellPreview();
        }

        private void OnWizardInputPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                if (sender == TxtCols || sender == TxtRows) OnGridDimLostFocus(sender, e);
                else OnOutputSpecChanged(sender, e);
                Keyboard.ClearFocus();
                e.Handled = true;
            }
        }

        private async void OnProceedToResultsClick(object sender, RoutedEventArgs e)
        {
            OnOutputSpecChanged(null, null);
            foreach (var oldVm in _resultItems) oldVm.TrimmedBitmap?.Dispose();
            _resultItems.Clear();

            var pdfPaths = _loadedPdfPaths.ToList();
            var pageCounts = new Dictionary<string, int>(_pdfPageCounts);
            int rows = _config.Rows;
            int cols = _config.Columns;
            _config.SkipBlankCells = true;
            _config.AutoTrimLabelWhitespace = true;
            _config.SmartCenterText = true;
            bool skipBlank = true;
            bool autoTrim = true;
            bool smartCenter = true;
            double outW = _config.OutputPaperWidthMm;
            double outH = _config.OutputPaperHeightMm;
            double zoom = _config.BarcodeZoomScale;
            double offX = _config.LabelContentOffsetX;
            double offY = _config.LabelContentOffsetY;
            var overlay = _config.TextOverlay;

            BtnProceedToResults.IsEnabled = false;
            BtnProceedToResults.Content = BarcodePrint.Services.LocalizationService.Instance["Loc_ceabf283"];

            try
            {
                var extracted = await Task.Run(() =>
                {
                    var list = new List<(CroppedBarcodeItem item, Bitmap trimmed, Bitmap thumb)>();
                    int globalItemIdx = 0;
                    int totalPages = pageCounts.Values.Sum();
                    int processedPages = 0;
                    foreach (string pdfPath in pdfPaths)
                    {
                        int pages = pageCounts[pdfPath];
                        for (int p = 0; p < pages; p++)
                        {
                            processedPages++;
                            int curPageNum = processedPages;
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                BtnProceedToResults.Content = string.Format(BarcodePrint.Services.LocalizationService.Instance["SplitProceedingFmt"], curPageNum, totalPages);
                            }));
                            using (Bitmap pageBmp = PdfRenderHelper.RenderFullPageForSplit(pdfPath, p, 1400))
                            {
                                if (pageBmp == null) continue;
                                for (int r = 0; r < rows; r++)
                                {
                                    for (int c = 0; c < cols; c++)
                                    {
                                        var norm = _config.NormalizedCellRect(r, c);
                                        bool isBlank = PdfBarcodeSplitterEngine.IsNormalizedCellBlank(pageBmp, norm);
                                        if (skipBlank && isBlank) continue;

                                        var item = new CroppedBarcodeItem
                                        {
                                            GlobalIndex = globalItemIdx++,
                                            SourcePdfPath = pdfPath,
                                            SourcePageIndex = p,
                                            RowIndex = r,
                                            ColIndex = c,
                                            NormalizedRect = norm,
                                            IsBlank = isBlank,
                                            IsSelected = true
                                        };

                                        var trimmed = PdfBarcodeSplitterEngine.ExtractTrimmedCellContent(pageBmp, item, autoTrim, smartCenter);
                                        var thumb = PdfBarcodeSplitterEngine.RenderTrimmedCellToFinalLabel(
                                            trimmed, outW, outH, 203, zoom, offX, offY, overlay, item.GlobalIndex, 1);
                                        list.Add((item, trimmed, thumb));
                                    }
                                }
                            }
                        }
                    }
                    return list;
                });

                foreach (var entry in extracted)
                {
                    using (entry.thumb)
                    {
                        _resultItems.Add(new ExtractedThumbVm
                        {
                            Item = entry.item,
                            TrimmedBitmap = entry.trimmed,
                            PreviewSource = ToBitmapSource(entry.thumb)
                        });
                    }
                }

                _isInitializingUi = true;
                TxtRangeStart.Text = "1";
                TxtRangeEnd.Text = Math.Max(1, _resultItems.Count).ToString();
                _isInitializingUi = false;
                UpdateResultsSummaryText();
                SwitchStage(3);
            }
            finally
            {
                BtnProceedToResults.IsEnabled = true;
                BtnProceedToResults.Content = BarcodePrint.Services.LocalizationService.Instance["UI_62a3883e"];
            }
        }

        private void UpdateResultsSummaryText()
        {
            int total = _resultItems.Count;
            int selected = _resultItems.Count(x => x.IsSelected);
            TxtResultsSummary.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["SplitResultSummaryFmt"], total, selected);
        }

        private void OnResultCardMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is System.Windows.Controls.Primitives.ToggleButton) return;
            if (sender is FrameworkElement fe && fe.DataContext is ExtractedThumbVm vm)
            {
                vm.IsSelected = !vm.IsSelected;
                if (RbOutSelected != null) RbOutSelected.IsChecked = true;
                UpdateResultsSummaryText();
            }
        }

        private void OnResultItemCheckChanged(object sender, RoutedEventArgs e)
        {
            if (RbOutSelected != null) RbOutSelected.IsChecked = true;
            UpdateResultsSummaryText();
        }

        private void OnRangeTextChanged(object sender, TextChangedEventArgs e)
        {
            if (_isInitializingUi) return;
            if (RbOutRange != null) RbOutRange.IsChecked = true;
        }

        private void OnSelectAllItemsClick(object sender, RoutedEventArgs e)
        {
            foreach (var x in _resultItems) x.IsSelected = true;
            UpdateResultsSummaryText();
        }

        private void OnDeselectAllItemsClick(object sender, RoutedEventArgs e)
        {
            foreach (var x in _resultItems) x.IsSelected = false;
            UpdateResultsSummaryText();
        }

        private List<CroppedBarcodeItem> ResolveTargetItems()
        {
            if (RbOutSelected.IsChecked == true)
            {
                return _resultItems.Where(x => x.IsSelected).Select(x => x.Item).ToList();
            }
            if (RbOutRange.IsChecked == true)
            {
                int.TryParse(TxtRangeStart.Text, out int s);
                int.TryParse(TxtRangeEnd.Text, out int e);
                int min = Math.Max(1, Math.Min(s, e));
                int max = Math.Min(_resultItems.Count, Math.Max(s, e));
                return _resultItems.Where((x, idx) => idx + 1 >= min && idx + 1 <= max).Select(x => x.Item).ToList();
            }
            return _resultItems.Select(x => x.Item).ToList();
        }

        private async void OnStartPrintSplitLabelsClick(object sender, RoutedEventArgs e)
        {
            var targets = ResolveTargetItems();
            if (targets.Count == 0)
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_6a0dda9a"], BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string printer = CboPrinters.SelectedItem?.ToString();
            if (string.IsNullOrWhiteSpace(printer))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_9cd53d09"], BarcodePrint.Services.LocalizationService.Instance["TouchMsgSelectPrinterTitle"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!EnsureCanExecuteOrShowPurchase()) return;

            int copies = int.TryParse(TxtPrintCopies.Text, out int c) ? Math.Max(1, c) : 1;
            int dpi = AddonPrintHelper.GetTargetPrinterDpi(printer);

            IsEnabled = false;
            TxtPrintProgress.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_0b4154de"], targets.Count);

            try
            {
                int total = targets.Count;
                string err = "";
                bool ok = await Task.Run(() =>
                {
                    var pageCache = new Dictionary<string, Bitmap>();
                    try
                    {
                        for (int i = 0; i < targets.Count; i++)
                        {
                            int curIdx = i + 1;
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                TxtPrintProgress.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_b6e18b12"], curIdx, total);
                            }));
                            var item = targets[i];
                            string cacheKey = $"{item.SourcePdfPath}|{item.SourcePageIndex}";
                            if (!pageCache.TryGetValue(cacheKey, out Bitmap pageBmp))
                            {
                                pageBmp = PdfRenderHelper.RenderFullPageForSplit(item.SourcePdfPath, item.SourcePageIndex, 2000);
                                pageCache[cacheKey] = pageBmp;
                            }

                            using (var trimmed = PdfBarcodeSplitterEngine.ExtractTrimmedCellContent(pageBmp, item, _config.AutoTrimLabelWhitespace, _config.SmartCenterText))
                            using (var finalBmp = PdfBarcodeSplitterEngine.RenderTrimmedCellToFinalLabel(
                                trimmed, _config.OutputPaperWidthMm, _config.OutputPaperHeightMm, dpi,
                                _config.BarcodeZoomScale, _config.LabelContentOffsetX, _config.LabelContentOffsetY,
                                _config.TextOverlay, i, total))
                            {
                                if (!AddonPrintHelper.PrintLabelBitmap(
                                    printer, finalBmp, _config.OutputPaperWidthMm, _config.OutputPaperHeightMm,
                                    copies, isContinuous: false, useRibbon: null, useCutter: null, preferTsplDirect: true, out err))
                                {
                                    return false;
                                }
                            }
                        }
                        return true;
                    }
                    finally
                    {
                        foreach (var b in pageCache.Values) b?.Dispose();
                    }
                });

                if (ok)
                {
                    _licenseService.TryConsumeTicket(AddonModuleType.BarcodeSplitter, out _);
                    RefreshLicenseBanner();
                    TxtPrintProgress.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_8f068c85"], targets.Count, copies);
                }
                else
                {
                    TxtPrintProgress.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_91f7aedd"], err);
                    MessageBox.Show(err, BarcodePrint.Services.LocalizationService.Instance["Loc_e876303f"], MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            finally
            {
                IsEnabled = true;
            }
        }

        private async void OnExportSplitPdfClick(object sender, RoutedEventArgs e)
        {
            var targets = ResolveTargetItems();
            if (targets.Count == 0)
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_f4c1c911"], BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var sfd = new SaveFileDialog
            {
                Filter = "PDF 파일 (*.pdf)|*.pdf",
                FileName = $"분할바코드_{targets.Count}건_{DateTime.Now:yyyyMMdd_HHmm}.pdf"
            };
            if (sfd.ShowDialog() != true) return;

            if (!EnsureCanExecuteOrShowPurchase()) return;

            IsEnabled = false;
            TxtPrintProgress.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["SplitPdfGeneratingFmt"], targets.Count);
            try
            {
                string outFile = sfd.FileName;
                bool autoTrim = _config.AutoTrimLabelWhitespace;
                bool smartCenter = _config.SmartCenterText;
                double outW = _config.OutputPaperWidthMm;
                double outH = _config.OutputPaperHeightMm;
                double zoom = _config.BarcodeZoomScale;
                double offX = _config.LabelContentOffsetX;
                double offY = _config.LabelContentOffsetY;
                var overlay = _config.TextOverlay;

                int savedCount = await Task.Run(() =>
                {
                    var bitmaps = new List<Bitmap>();
                    var pageCache = new Dictionary<string, Bitmap>();
                    try
                    {
                        int pdfTotal = targets.Count;
                        for (int i = 0; i < pdfTotal; i++)
                        {
                            int curIdx = i + 1;
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                TxtPrintProgress.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_19d4f04e"], curIdx, pdfTotal);
                            }));
                            var item = targets[i];
                            string key = $"{item.SourcePdfPath}|{item.SourcePageIndex}";
                            if (!pageCache.TryGetValue(key, out Bitmap pageBmp))
                            {
                                pageBmp = PdfRenderHelper.RenderFullPageForSplit(item.SourcePdfPath, item.SourcePageIndex, 2000);
                                pageCache[key] = pageBmp;
                            }

                            using (var trimmed = PdfBarcodeSplitterEngine.ExtractTrimmedCellContent(pageBmp, item, autoTrim, smartCenter))
                            {
                                bitmaps.Add(PdfBarcodeSplitterEngine.RenderTrimmedCellToFinalLabel(
                                    trimmed, outW, outH, 203, zoom, offX, offY, overlay, i, targets.Count));
                            }
                        }

                        SimpleMultiPagePdfWriter.SaveImagesAsMultiPagePdf(outFile, bitmaps, outW, outH);
                        return bitmaps.Count;
                    }
                    finally
                    {
                        foreach (var b in bitmaps) b?.Dispose();
                        foreach (var b in pageCache.Values) b?.Dispose();
                    }
                });

                _licenseService.TryConsumeTicket(AddonModuleType.BarcodeSplitter, out _);
                RefreshLicenseBanner();
                TxtPrintProgress.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_d69f65da"], Path.GetFileName(outFile));
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["SplitPdfSavedFmt"], savedCount), BarcodePrint.Services.LocalizationService.Instance["BtnSave"], MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                TxtPrintProgress.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_ab6ae165"], ex.Message);
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_05990fc4"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                IsEnabled = true;
            }
        }

        private void OnNumericStepClick(object sender, RoutedEventArgs e)
        {
            if (!(sender is FrameworkElement fe) || !(fe.Tag is string tag)) return;
            var parts = tag.Split(',');
            if (parts.Length < 5) return;

            string ctrlName = parts[0].Trim();
            if (!double.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double delta)) return;
            if (!double.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double minVal)) return;
            if (!double.TryParse(parts[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double maxVal)) return;
            bool isDecimal = parts[4].Trim() == "1";

            TextBox target = null;
            switch (ctrlName)
            {
                case "TxtCols": target = TxtCols; break;
                case "TxtRows": target = TxtRows; break;
                case "TxtOutWidth": target = TxtOutWidth; break;
                case "TxtOutHeight": target = TxtOutHeight; break;
                case "TxtZoomPct": target = TxtZoomPct; break;
                case "TxtContentOffsetX": target = TxtContentOffsetX; break;
                case "TxtContentOffsetY": target = TxtContentOffsetY; break;
                case "TxtOverlayFontSize": target = TxtOverlayFontSize; break;
                case "TxtOverlayOffsetY": target = TxtOverlayOffsetY; break;
                case "TxtGenWidth": target = TxtGenWidth; break;
                case "TxtGenHeight": target = TxtGenHeight; break;
                case "TxtGenCopies": target = TxtGenCopies; break;
            }
            if (target == null) return;

            double cur = double.TryParse(target.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : 0;
            double next = Math.Max(minVal, Math.Min(maxVal, Math.Round(cur + delta, 2)));
            target.Text = isDecimal
                ? next.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)
                : ((int)Math.Round(next)).ToString(System.Globalization.CultureInfo.InvariantCulture);

            if (ctrlName == "TxtCols" || ctrlName == "TxtRows")
            {
                OnGridDimLostFocus(target, new RoutedEventArgs());
            }
            else if (ctrlName == "TxtOutWidth" || ctrlName == "TxtOutHeight" || ctrlName == "TxtZoomPct" ||
                     ctrlName == "TxtContentOffsetX" || ctrlName == "TxtContentOffsetY" ||
                     ctrlName == "TxtOverlayFontSize" || ctrlName == "TxtOverlayOffsetX" || ctrlName == "TxtOverlayOffsetY")
            {
                OnOutputSpecChanged(target, new RoutedEventArgs());
            }
            else if (ctrlName == "TxtGenWidth" || ctrlName == "TxtGenHeight")
            {
                OnGenInputChanged(target, EventArgs.Empty);
            }
        }

        private void OnGenInputChanged(object sender, EventArgs e)
        {
            if (_isInitializingUi) return;
            UpdateGenPreview();
        }

        private void UpdateGenPreview()
        {
            if (ImgGenPreview == null || TxtGenPreviewError == null) return;
            string code = TxtGenCode?.Text?.Trim() ?? "";
            if (string.IsNullOrEmpty(code))
            {
                ImgGenPreview.Source = null;
                TxtGenPreviewError.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_aa43af90"];
                TxtGenPreviewError.Visibility = Visibility.Visible;
                return;
            }

            BarcodeFormat fmt = BarcodeFormat.CODE_128;
            if (CboGenFormat?.SelectedItem is ComboBoxItem ci && ci.Tag is string tag)
            {
                if (tag == "QR_CODE") fmt = BarcodeFormat.QR_CODE;
                else if (tag == "EAN_13") fmt = BarcodeFormat.EAN_13;
                else if (tag == "CODE_39") fmt = BarcodeFormat.CODE_39;
            }

            if (fmt == BarcodeFormat.EAN_13 && (!System.Text.RegularExpressions.Regex.IsMatch(code, @"^\d{12,13}$")))
            {
                ImgGenPreview.Source = null;
                TxtGenPreviewError.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_dc462836"];
                TxtGenPreviewError.Visibility = Visibility.Visible;
                return;
            }

            double w = double.TryParse(TxtGenWidth?.Text, out double pw) ? Math.Max(20, pw) : 50;
            double h = double.TryParse(TxtGenHeight?.Text, out double ph) ? Math.Max(15, ph) : 30;
            try
            {
                using (var bmp = PdfBarcodeSplitterEngine.GenerateBarcodeLabelBitmap(code, fmt, TxtGenTitle?.Text, TxtGenSub?.Text, w, h, 203))
                {
                    ImgGenPreview.Source = ToBitmapSource(bmp);
                    TxtGenPreviewError.Visibility = Visibility.Collapsed;
                }
            }
            catch (Exception ex)
            {
                ImgGenPreview.Source = null;
                TxtGenPreviewError.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_27d3a3f8"], ex.Message);
                TxtGenPreviewError.Visibility = Visibility.Visible;
            }
        }

        private void OnPrintGeneratedBarcodeClick(object sender, RoutedEventArgs e)
        {
            string code = TxtGenCode.Text?.Trim();
            if (string.IsNullOrEmpty(code))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_aa43af90"], BarcodePrint.Services.LocalizationService.Instance["Loc_d6c530f0"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string printer = CboPrinters.SelectedItem?.ToString();
            if (string.IsNullOrWhiteSpace(printer))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_e7138cfd"], BarcodePrint.Services.LocalizationService.Instance["TouchMsgSelectPrinterTitle"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!EnsureCanExecuteOrShowPurchase()) return;

            BarcodeFormat fmt = BarcodeFormat.CODE_128;
            if (CboGenFormat.SelectedItem is ComboBoxItem ci && ci.Tag is string tag)
            {
                if (tag == "QR_CODE") fmt = BarcodeFormat.QR_CODE;
                else if (tag == "EAN_13") fmt = BarcodeFormat.EAN_13;
                else if (tag == "CODE_39") fmt = BarcodeFormat.CODE_39;
            }

            double w = double.TryParse(TxtGenWidth.Text, out double pw) ? Math.Max(20, pw) : 50;
            double h = double.TryParse(TxtGenHeight.Text, out double ph) ? Math.Max(15, ph) : 30;
            int copies = int.TryParse(TxtGenCopies.Text, out int pc) ? Math.Max(1, pc) : 1;
            int dpi = AddonPrintHelper.GetTargetPrinterDpi(printer);

            try
            {
                using (var bmp = PdfBarcodeSplitterEngine.GenerateBarcodeLabelBitmap(code, fmt, TxtGenTitle.Text, TxtGenSub.Text, w, h, dpi))
                {
                    if (AddonPrintHelper.PrintLabelBitmap(printer, bmp, w, h, copies, false, null, null, true, out string err))
                    {
                        _licenseService.TryConsumeTicket(AddonModuleType.BarcodeSplitter, out _);
                        RefreshLicenseBanner();
                        MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_7231988a"], copies), BarcodePrint.Services.LocalizationService.Instance["Loc_d9868d85"], MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    else
                    {
                        MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_97edc4d7"], err), BarcodePrint.Services.LocalizationService.Instance["Loc_e876303f"], MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_37dd4fea"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static BitmapSource ToBitmapSource(Bitmap bmp)
        {
            if (bmp == null) return null;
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
                return bi;
            }
        }
    }
}
