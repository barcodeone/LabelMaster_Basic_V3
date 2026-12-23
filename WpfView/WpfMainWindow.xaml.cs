using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Documents;
using BarcodePrint.Model;
using BarcodePrint.ViewModel;

namespace BarcodePrint.WpfView
{
    public class TableCellEditInfo
    {
        public TemplateElement Element { get; set; }
        public int Row { get; set; }
        public int Column { get; set; }
    }

    public partial class WpfMainWindow : Window
    {
        private MainViewModel ViewModel => DataContext as MainViewModel;

        private Canvas GlobalCanvas => FindName("GlobalPreviewCanvas") as Canvas;
        private Canvas ExcelCanvas => FindName("ExcelPreviewCanvas") as Canvas;
        private Canvas DragCanvas => FindName("DesignDragCanvas") as Canvas;
        private TextBlock DragInfoBlock => FindName("TxtDragInfo") as TextBlock;
        private TextBlock GlobalDragInfoBlock => FindName("TxtGlobalDragInfo") as TextBlock;

        // 드래그 조작 및 다중 선택 관련 변수들
        private enum TableDragMode
        {
            None,
            MoveItemOrTable,       // 단일/다중 항목 또는 표 전체 위치(TableOffsetX, TableOffsetY) 이동
            MoveTemplateElement,   // 자유 배치 템플릿 요소(텍스트, 바코드, QR, 선, 도형, 이미지) 직접 드래그 이동
            ResizeHeaderCol,       // 세로형 표 제목 열 너비 (TableHeaderWidthMm)
            ResizeHeaderHeight,    // 가로형 표 상단 헤더 행 높이 (TableHeaderHeightMm)
            ResizeRowSeparator,    // 특정 행 사이 가로선 (행 높이 조절)
            ResizeRightBorder,     // 표 전체 너비 (TableWidth)
            ResizeBottomBorder,    // 표 전체 높이 (TableHeight)
            ResizeItemWidth,       // 자유 배치 개별 항목 너비 (Col1Width ~ Col8Width)
            RotateElement,         // 텍스트/바코드/도형/선/이미지 마우스 드래그 회전 조절
            ResizeElementNW,       // 요소 좌상단 크기 조절
            ResizeElementN,        // 요소 상단 크기 조절
            ResizeElementNE,       // 요소 우상단 크기 조절
            ResizeElementE,        // 요소 우측 크기 조절 (너비)
            ResizeElementSE,       // 요소 우하단 크기 조절 (너비+높이, 텍스트 사이즈 비례)
            ResizeElementS,        // 요소 하단 크기 조절 (높이)
            ResizeElementSW,       // 요소 좌하단 크기 조절
            ResizeElementW,        // 요소 좌측 크기 조절
            ResizeLineStart,       // 선 시작점 조절
            ResizeLineEnd,         // 선 끝점 조절 (길이 및 회전)
            ResizeTableElementColumn, // 자유 배치 표(ElementType.TABLE) 내부 세로선(열 너비 간격) 조절
            ResizeTableElementRow,    // 자유 배치 표(ElementType.TABLE) 내부 가로선(행 높이 간격) 조절
            RubberBandSelect       // 빈 공간 마우스 드래그 영역 다중 선택 (Marquee)
        }

        private TableDragMode _currentDragMode = TableDragMode.None;
        private TemplateElement _selectedTemplateElement = null;
        private readonly Dictionary<TemplateElement, Point> _startTemplateElemOffsets = new Dictionary<TemplateElement, Point>();
        private System.Windows.Shapes.Rectangle _rubberBandRect = null;
        private double _startElemX;
        private double _startElemY;
        private double _startElemW;
        private double _startElemH;
        private double _startFontSize;
        private int _startRotation;
        private int _resizingTableLineIndex = -1;
        private double[] _startTableColRatios = null;
        private double[] _startTableRowRatios = null;

        private int _resizingRowIndex = -1;
        private int _resizingColNum = -1;
        private double _startHeaderWidthMm;
        private double _startHeaderHeightMm;
        private double _startTableWidthMm;
        private double _startTableHeightMm;
        private double _startSpecificRowHeightMm;
        private double _startItemWidthMm;

        private bool _isDragging = false;
        private bool _hasMovedDuringDrag = false;
        private bool _dragUndoRecorded = false;
        private int _selectedItemIndex = -1;
        private readonly HashSet<int> _selectedItemIndices = new HashSet<int>();
        private readonly Dictionary<int, Point> _startOffsets = new Dictionary<int, Point>();
        private Point _dragStartPoint;
        private int _startOffsetX;
        private int _startOffsetY;
        private Canvas _activeDragCanvas = null;
        private readonly System.Diagnostics.Stopwatch _dragRenderThrottleStopwatch = System.Diagnostics.Stopwatch.StartNew();
        private long _lastDragRenderMs = 0;

        public StartWindow DashboardWindow { get; set; }
        private bool _isReturningToDashboard = false;
        private System.Windows.Threading.DispatcherTimer _autoSaveTimer;

        public WpfMainWindow()
        {
            InitializeComponentSafely();
            // XAML LoadComponent 스택과 MainViewModel 생성자 스택을 분리하여 스택 오버플로우(0xc00000fd) 방지
            this.DataContext = new MainViewModel();
            Loaded += WpfMainWindow_Loaded;

            // 작업 중 비정상 종료 시에도 최근 작업 내역이 유실되지 않도록 60초 주기로 백그라운드 자동 저장
            _autoSaveTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(60)
            };
            _autoSaveTimer.Tick += (s, e) =>
            {
                if (IsLoaded && !_isReturningToDashboard && string.IsNullOrWhiteSpace(TouchPadEditTargetLbmPath))
                {
                    ViewModel?.SaveSettingsSilently(immediate: false);
                }
            };
            _autoSaveTimer.Start();

            Closing += (s, e) =>
            {
                CommitInlineCanvasTextEdit();
                bool isTouchPadModal = !string.IsNullOrWhiteSpace(TouchPadEditTargetLbmPath);

                if (isTouchPadModal)
                {
                    SaveCurrentTemplateForTouchPad(TouchPadEditTargetLbmPath);
                    _autoSaveTimer?.Stop();
                    ViewModel?.StopRealtimeStatusMonitoring();
                    return;
                }

                if (!_isReturningToDashboard && ViewModel != null && !ViewModel.ConfirmSaveAllOpenTabs())
                {
                    e.Cancel = true;
                    return;
                }

                _autoSaveTimer?.Stop();
                if (!_isReturningToDashboard)
                {
                    BarcodePrint.Model.PrinterOnlineDetector.IsAppExiting = true;
                    BarcodePrint.Model.UsbPrinterHelper.IsAppExiting = true;
                }
                ViewModel?.StopRealtimeStatusMonitoring();
                ViewModel?.SaveSettingsSilently(immediate: true);
                if (!_isReturningToDashboard)
                {
                    BarcodePrint.Model.PrinterOnlineDetector.WaitForWmiCompletion(600);
                }
            };

            BarcodePrint.Services.StoreLicenseService.Instance.LicenseChanged += OnAddonLicenseChanged;
            Loaded += (s, e) =>
            {
                RefreshTouchPadButtonVisibility();
                RefreshPaperSizePresetList();
            };
        }

        private sealed class PaperSizePresetItem
        {
            public string Icon { get; set; }
            public string TitleKey { get; set; }
            public string Title => BarcodePrint.Services.LocalizationService.Instance[TitleKey];
            public string Category { get; set; }
            public double WidthMm { get; set; }
            public double HeightMm { get; set; }
            public string SizeBadge => $"{WidthMm:0}×{HeightMm:0} mm";
        }

        private static readonly List<PaperSizePresetItem> AllPaperSizePresets = new List<PaperSizePresetItem>
        {
            new PaperSizePresetItem { Icon = "🏷️", TitleKey = "PresetQrMini", Category = "BARCODE", WidthMm = 20, HeightMm = 20 },
            new PaperSizePresetItem { Icon = "🏷️", TitleKey = "PresetBarcodeSmallH", Category = "BARCODE", WidthMm = 40, HeightMm = 15 },
            new PaperSizePresetItem { Icon = "📦", TitleKey = "PresetCoupangStd", Category = "BARCODE", WidthMm = 40, HeightMm = 20 },
            new PaperSizePresetItem { Icon = "🏷️", TitleKey = "PresetProductSmall", Category = "BARCODE", WidthMm = 40, HeightMm = 30 },
            new PaperSizePresetItem { Icon = "🏷️", TitleKey = "PresetProductStd", Category = "BARCODE", WidthMm = 50, HeightMm = 30 },
            new PaperSizePresetItem { Icon = "🥗", TitleKey = "PresetFoodMedium", Category = "FOOD", WidthMm = 60, HeightMm = 40 },
            new PaperSizePresetItem { Icon = "🥗", TitleKey = "PresetFoodIngred", Category = "FOOD", WidthMm = 70, HeightMm = 50 },
            new PaperSizePresetItem { Icon = "🏪", TitleKey = "PresetPriceStock", Category = "FOOD", WidthMm = 80, HeightMm = 50 },
            new PaperSizePresetItem { Icon = "📦", TitleKey = "PresetBoxNotice", Category = "SHIPPING", WidthMm = 100, HeightMm = 75 },
            new PaperSizePresetItem { Icon = "📦", TitleKey = "PresetBoxMedium", Category = "SHIPPING", WidthMm = 100, HeightMm = 80 },
            new PaperSizePresetItem { Icon = "📦", TitleKey = "PresetLogisticsSquare", Category = "SHIPPING", WidthMm = 100, HeightMm = 100 },
            new PaperSizePresetItem { Icon = "🚚", TitleKey = "PresetDomesticWaybill", Category = "SHIPPING", WidthMm = 100, HeightMm = 123 },
            new PaperSizePresetItem { Icon = "🚚", TitleKey = "PresetShipping4x6", Category = "SHIPPING", WidthMm = 100, HeightMm = 150 }
        };

        private string _activePaperPresetCategory = "ALL";

        private void RefreshPaperSizePresetList()
        {
            if (PaperPresetList == null) return;
            string q = (TxtPaperPresetSearch?.Text ?? "").Trim();
            if (TxtPaperPresetSearchHint != null)
            {
                TxtPaperPresetSearchHint.Visibility = string.IsNullOrEmpty(q) ? Visibility.Visible : Visibility.Collapsed;
            }

            var filtered = AllPaperSizePresets.Where(item =>
            {
                bool catOk = _activePaperPresetCategory == "ALL" ||
                             string.Equals(item.Category, _activePaperPresetCategory, StringComparison.OrdinalIgnoreCase);
                if (!catOk) return false;
                if (string.IsNullOrEmpty(q)) return true;
                return item.Title.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                       item.SizeBadge.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                       $"{item.WidthMm:0}x{item.HeightMm:0}".IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
            }).ToList();

            PaperPresetList.ItemsSource = filtered;
        }

        private void OnPaperPresetSearchChanged(object sender, TextChangedEventArgs e)
        {
            RefreshPaperSizePresetList();
        }

        private void OnPaperPresetCategoryChanged(object sender, RoutedEventArgs e)
        {
            if (sender is RadioButton rb && rb.Tag is string cat)
            {
                _activePaperPresetCategory = cat;
                RefreshPaperSizePresetList();
            }
        }

        private void OnPaperPresetItemClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is PaperSizePresetItem item && ViewModel != null)
            {
                ViewModel.PaperWidthStr = item.WidthMm.ToString("0");
                ViewModel.PaperHeightStr = item.HeightMm.ToString("0");
                if (BtnPaperSizePopover != null) BtnPaperSizePopover.IsChecked = false;
            }
        }

        private void OnTabPaperSizeKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                Keyboard.ClearFocus();
                e.Handled = true;
            }
        }

        private void OnAddonLicenseChanged(object sender, BarcodePrint.Model.Addons.AddonModuleType module)
        {
            if (module == BarcodePrint.Model.Addons.AddonModuleType.QuickTouchPad)
            {
                Dispatcher.BeginInvoke(new Action(RefreshTouchPadButtonVisibility));
            }
        }

        private void RefreshTouchPadButtonVisibility()
        {
            if (!BarcodePrint.Services.AppFeatureFlags.EnableAddonStudios)
            {
                if (BtnRegisterTouchPad != null) BtnRegisterTouchPad.Visibility = Visibility.Collapsed;
                if (MenuRegisterTouchPad != null) MenuRegisterTouchPad.Visibility = Visibility.Collapsed;
                return;
            }

            if (BtnRegisterTouchPad == null) return;
            bool isTouchPadEditMode = !string.IsNullOrWhiteSpace(TouchPadEditTargetLbmPath);
            bool isTouchPadActivated = false;
            try
            {
                var st = BarcodePrint.Services.StoreLicenseService.Instance.GetModuleState(BarcodePrint.Model.Addons.AddonModuleType.QuickTouchPad);
                isTouchPadActivated = st != null && st.IsPurchased;
            }
            catch { }

            BtnRegisterTouchPad.Visibility = (isTouchPadActivated || isTouchPadEditMode)
                ? Visibility.Visible
                : Visibility.Collapsed;
            if (MenuRegisterTouchPad != null)
            {
                MenuRegisterTouchPad.Visibility = Visibility.Visible;
            }
        }

        private System.Windows.Interop.HwndSource _hwndSource;
        private DateTime _lastDeviceChangeHandled = DateTime.MinValue;

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            try
            {
                var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                _hwndSource = System.Windows.Interop.HwndSource.FromHwnd(handle);
                _hwndSource?.AddHook(WndProcDeviceChange);
            }
            catch { }
        }

        private IntPtr WndProcDeviceChange(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_DEVICECHANGE = 0x0219;
            if (msg == WM_DEVICECHANGE)
            {
                if ((DateTime.Now - _lastDeviceChangeHandled).TotalMilliseconds > 350)
                {
                    _lastDeviceChangeHandled = DateTime.Now;
                    ViewModel?.OnHardwareDeviceChanged();
                }
            }
            return IntPtr.Zero;
        }

        protected override void OnClosed(EventArgs e)
        {
            try
            {
                if (!_isReturningToDashboard)
                {
                    BarcodePrint.Model.PrinterOnlineDetector.IsAppExiting = true;
                    BarcodePrint.Model.UsbPrinterHelper.IsAppExiting = true;
                }
                _hwndSource?.RemoveHook(WndProcDeviceChange);
                BarcodePrint.Services.StoreLicenseService.Instance.LicenseChanged -= OnAddonLicenseChanged;
                ViewModel?.StopRealtimeStatusMonitoring();
                AppSettings.Default?.SaveImmediate();
                if (!_isReturningToDashboard)
                {
                    BarcodePrint.Model.PrinterOnlineDetector.WaitForWmiCompletion(600);
                }
            }
            catch { }
            base.OnClosed(e);
            if (!_isReturningToDashboard && DashboardWindow != null && !DashboardWindow.IsVisible)
            {
                DashboardWindow.Close();
            }
        }

        public WpfMainWindow(double width, double height, string paperType, int rotation,
            int labelColumns = 1, int labelRows = 1, double marginLeft = 0.0, double marginRight = 0.0, double columnGap = 2.0, double rowGap = 2.0, bool? useRibbon = null) : this()
        {
            if (ViewModel != null)
            {
                ViewModel.ApplyWizardSetup(width, height, paperType, rotation, labelColumns, labelRows, marginLeft, marginRight, columnGap, rowGap, useRibbon);
            }
            else
            {
                Loaded += (s, e) => ViewModel?.ApplyWizardSetup(width, height, paperType, rotation, labelColumns, labelRows, marginLeft, marginRight, columnGap, rowGap, useRibbon);
            }
        }

        /// <summary>
        /// 터치 원클릭 패드 카드 설정에서 '편집화면에서 디자인/수정'으로 열린 경우 자동 저장할 대상 .lbm 경로
        /// </summary>
        public string TouchPadEditTargetLbmPath { get; set; }

        /// <summary>
        /// 퀵 스캔 출력 등에서 모달 편집 시 .lbm 내부에 ExcelFilePath가 고착되지 않도록 저장 직전에 제거할지 여부
        /// </summary>
        public bool StripExcelPathOnModalSave { get; set; }

        public void LoadTemplateFileForTouchPad(string lbmPath)
        {
            if (!string.IsNullOrWhiteSpace(lbmPath) && System.IO.File.Exists(lbmPath))
            {
                ViewModel?.LoadTemplateFromFile(lbmPath);
            }
            if (BtnRegisterTouchPad != null && !string.IsNullOrWhiteSpace(TouchPadEditTargetLbmPath))
            {
                BtnRegisterTouchPad.Content = BarcodePrint.Services.LocalizationService.Instance["Loc_acd8b0c0"];
                BtnRegisterTouchPad.ToolTip = BarcodePrint.Services.LocalizationService.Instance["Loc_4c6afe12"];
                BtnRegisterTouchPad.Visibility = Visibility.Visible;
            }
        }

        public void LoadTemplateFileForScanPrint(string lbmPath, string excelFilePath)
        {
            StripExcelPathOnModalSave = true;
            if (!string.IsNullOrWhiteSpace(lbmPath) && System.IO.File.Exists(lbmPath))
            {
                ViewModel?.LoadTemplateFromFile(lbmPath);
            }
            if (!string.IsNullOrWhiteSpace(excelFilePath) && System.IO.File.Exists(excelFilePath))
            {
                ViewModel?.TryRestoreExcelFromTemplate(excelFilePath);
            }
            if (BtnRegisterTouchPad != null)
            {
                BtnRegisterTouchPad.Content = BarcodePrint.Services.LocalizationService.Instance["ScanPrintSaveAndReturn"];
                BtnRegisterTouchPad.ToolTip = BarcodePrint.Services.LocalizationService.Instance["ScanPrintSaveAndReturnTip"];
                BtnRegisterTouchPad.Visibility = Visibility.Visible;
            }
        }

        private bool SaveCurrentTemplateForTouchPad(string targetLbmPath)
        {
            if (string.IsNullOrWhiteSpace(targetLbmPath) || ViewModel?.CurrentTemplate == null) return false;
            try
            {
                string dir = System.IO.Path.GetDirectoryName(targetLbmPath);
                if (!string.IsNullOrEmpty(dir) && !System.IO.Directory.Exists(dir))
                {
                    System.IO.Directory.CreateDirectory(dir);
                }
                ViewModel.SyncViewModelToCurrentTemplate();
                var tpl = ViewModel.CurrentTemplate;
                string prevExcelPath = tpl.ExcelFilePath;
                string prevExcelName = tpl.ExcelFileName;
                if (StripExcelPathOnModalSave)
                {
                    tpl.ExcelFilePath = null;
                    tpl.ExcelFileName = null;
                }
                try
                {
                    var svc = new BarcodePrint.Services.TemplateService();
                    return svc.ExportTemplateModel(tpl, targetLbmPath, out _);
                }
                finally
                {
                    if (StripExcelPathOnModalSave)
                    {
                        tpl.ExcelFilePath = prevExcelPath;
                        tpl.ExcelFileName = prevExcelName;
                    }
                }
            }
            catch
            {
                return false;
            }
        }

        private void OnRegisterToTouchPadClick(object sender, RoutedEventArgs e)
        {
            CommitInlineCanvasTextEdit();

            // 터치 패드 설정 창에서 모달로 열린 편집 모드라면 즉시 저장 후 터치 카드 설정 창으로 복귀
            if (!string.IsNullOrWhiteSpace(TouchPadEditTargetLbmPath))
            {
                SaveCurrentTemplateForTouchPad(TouchPadEditTargetLbmPath);
                this.Close();
                return;
            }

            if (ViewModel?.CurrentTemplate == null)
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_b0a050e5"], BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                string baseName = !string.IsNullOrWhiteSpace(ViewModel.CurrentTemplate.TemplateName)
                    ? ViewModel.CurrentTemplate.TemplateName
                    : $"터치라벨_{DateTime.Now:MMdd_HHmm}";
                foreach (char ch in System.IO.Path.GetInvalidFileNameChars()) baseName = baseName.Replace(ch, '_');

                string lbmPath = System.IO.Path.Combine(
                    Addons.TouchCardEditDialog.TouchPadTemplatesDirectory,
                    $"{baseName}_{DateTime.Now:yyyyMMdd_HHmmss}.lbm");

                if (!SaveCurrentTemplateForTouchPad(lbmPath))
                {
                    MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_4f53cb47"], BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                var boardData = BarcodePrint.Model.Addons.TouchPad.TouchPadBoardStore.Load();
                var draftCard = new BarcodePrint.Model.Addons.TouchPad.TouchCardItem
                {
                    CardTitle = baseName,
                    Category = boardData.Categories.FirstOrDefault() ?? "일반",
                    PaperWidthMm = ViewModel.CurrentTemplate.WidthMm > 0 ? ViewModel.CurrentTemplate.WidthMm : ViewModel.EffectivePaperWidth,
                    PaperHeightMm = ViewModel.CurrentTemplate.HeightMm > 0 ? ViewModel.CurrentTemplate.HeightMm : ViewModel.EffectivePaperHeight,
                    LinkedLbmPath = lbmPath
                };

                var dlg = new Addons.TouchCardEditDialog(draftCard, boardData.Categories, draftCard.Category)
                {
                    Owner = this
                };
                if (dlg.ShowDialog() == true && !dlg.IsDeleteRequested)
                {
                    boardData.Cards.Add(dlg.Card);
                    if (!string.IsNullOrWhiteSpace(dlg.Card.Category) && !boardData.Categories.Contains(dlg.Card.Category))
                    {
                        boardData.Categories.Add(dlg.Card.Category);
                    }
                    BarcodePrint.Model.Addons.TouchPad.TouchPadBoardStore.Save(boardData);
                    ViewModel.StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_9af3c3c7"], dlg.Card.CardTitle, dlg.Card.Category);
                    var goTouch = MessageBox.Show(
                        $"'{dlg.Card.CardTitle}' 버튼이 터치 원클릭 패드 [{dlg.Card.Category}] 카테고리에 등록되었습니다.\n\n지금 바로 원클릭 터치 패드 화면으로 이동할까요?",
                        "터치 패드 등록 완료",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Information);
                    if (goTouch == MessageBoxResult.Yes)
                    {
                        _isReturningToDashboard = true;
                        _autoSaveTimer?.Stop();
                        ViewModel?.SaveSettingsSilently(immediate: true);
                        AppSettings.Default?.SaveImmediate();
                        if (DashboardWindow != null)
                        {
                            if (Application.Current != null)
                            {
                                Application.Current.MainWindow = DashboardWindow;
                            }
                            WindowLocationHelper.SyncWindowBounds(this, DashboardWindow);
                            DashboardWindow.Show();
                            DashboardWindow.Activate();
                            DashboardWindow.OpenTouchPadStudio();
                            this.Close();
                        }
                        else
                        {
                            var start = new StartWindow();
                            WindowLocationHelper.TransitionToWindow(this, start);
                            start.OpenTouchPadStudio();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_c4ce4b03"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnProgramSettingsClick(object sender, RoutedEventArgs e)
        {
            var dlg = new ProgramSettingsWindow();
            dlg.Owner = this;
            dlg.ShowDialog();
        }

        private void OnUserManualClick(object sender, RoutedEventArgs e)
        {
            BarcodePrint.Services.EmbeddedDocsService.OpenUserManual();
        }

        private void OnExcelGuideClick(object sender, RoutedEventArgs e)
        {
            BarcodePrint.Services.EmbeddedDocsService.OpenExcelGuide();
        }

        private void OnDownloadSampleExcelClick(object sender, RoutedEventArgs e)
        {
            BarcodePrint.Services.EmbeddedDocsService.SaveSampleExcel(this);
        }

        private void OnTroubleshootingGuideClick(object sender, RoutedEventArgs e)
        {
            var dlg = new TroubleshootingGuideWindow();
            dlg.Owner = this;
            dlg.ShowDialog();
        }

        private void OnGoHomeClick(object sender, RoutedEventArgs e)
        {
            CommitInlineCanvasTextEdit();
            if (!string.IsNullOrWhiteSpace(TouchPadEditTargetLbmPath))
            {
                this.Close();
                return;
            }
            if (ViewModel != null && !ViewModel.ConfirmSaveAllOpenTabs())
            {
                return;
            }

            _isReturningToDashboard = true;
            _autoSaveTimer?.Stop();
            ViewModel?.SaveSettingsSilently(immediate: true);
            AppSettings.Default?.SaveImmediate();

            if (DashboardWindow != null)
            {
                if (Application.Current != null)
                {
                    Application.Current.MainWindow = DashboardWindow;
                }
                WindowLocationHelper.SyncWindowBounds(this, DashboardWindow);
                DashboardWindow.Show();
                DashboardWindow.Activate();
                DashboardWindow.RefreshDashboard();
                this.Close();
            }
            else
            {
                var start = new StartWindow();
                WindowLocationHelper.TransitionToWindow(this, start);
            }
        }

        private void OnAddShapeClick(object sender, RoutedEventArgs e)
        {
            if (PopupAddShape != null)
            {
                PopupAddShape.IsOpen = !PopupAddShape.IsOpen;
            }
        }

        private void OnCloseShapePopupClick(object sender, RoutedEventArgs e)
        {
            if (PopupAddShape != null)
            {
                PopupAddShape.IsOpen = false;
            }
        }

        private void OnShapePickBtnClick(object sender, RoutedEventArgs e)
        {
            if (PopupAddShape != null)
            {
                PopupAddShape.IsOpen = false;
            }
        }

        private void OnAddLineClick(object sender, RoutedEventArgs e)
        {
            if (PopupAddLine != null)
            {
                PopupAddLine.IsOpen = !PopupAddLine.IsOpen;
            }
        }

        private void OnCloseLinePopupClick(object sender, RoutedEventArgs e)
        {
            if (PopupAddLine != null)
            {
                PopupAddLine.IsOpen = false;
            }
        }

        private void OnLinePickBtnClick(object sender, RoutedEventArgs e)
        {
            if (PopupAddLine != null)
            {
                PopupAddLine.IsOpen = false;
            }
        }

        private void OnPaletteAddTextClick(object sender, RoutedEventArgs e)
        {
            if (ViewModel != null)
            {
                ViewModel.AddNewElement(ElementType.TEXT);
                RedrawInteractiveCanvas();
            }
        }

        private void OnPaletteAddBarcodeClick(object sender, RoutedEventArgs e)
        {
            if (ViewModel != null)
            {
                ViewModel.AddNewElement(ElementType.BARCODE);
                RedrawInteractiveCanvas();
            }
        }

        private void OnPaletteAddQrClick(object sender, RoutedEventArgs e)
        {
            if (ViewModel != null)
            {
                ViewModel.AddNewElement(ElementType.QR_CODE);
                RedrawInteractiveCanvas();
            }
        }

        private void OnPaletteAddTableClick(object sender, RoutedEventArgs e)
        {
            if (ViewModel != null)
            {
                ViewModel.AddNewElement(ElementType.TABLE);
                RedrawInteractiveCanvas();
            }
        }

        private void OnPaletteAddImageClick(object sender, RoutedEventArgs e)
        {
            if (ViewModel != null)
            {
                ViewModel.AddImageElement();
                RedrawInteractiveCanvas();
            }
        }

        private void OnPaletteAddDateTimeClick(object sender, RoutedEventArgs e)
        {
            if (ViewModel != null)
            {
                ViewModel.AddNewElement(ElementType.DATE_TIME);
                RedrawInteractiveCanvas();
            }
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            HandleCanvasKeyShortcuts(e);
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            HandleCanvasKeyShortcuts(e);
        }

        private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (PageNavigatorBorder != null && e.OriginalSource is DependencyObject src)
            {
                if (!IsVisualDescendantOf(src, PageNavigatorBorder))
                {
                    _isPageSelectedForDelete = false;
                }
            }
            else
            {
                _isPageSelectedForDelete = false;
            }
        }

        private static DependencyObject GetSafeParent(DependencyObject obj)
        {
            if (obj == null) return null;
            if (obj is Visual || obj is System.Windows.Media.Media3D.Visual3D)
            {
                return VisualTreeHelper.GetParent(obj);
            }
            if (obj is ContentElement ce)
            {
                return ContentOperations.GetParent(ce) ?? LogicalTreeHelper.GetParent(ce);
            }
            return LogicalTreeHelper.GetParent(obj);
        }

        private static bool IsVisualDescendantOf(DependencyObject child, DependencyObject parent)
        {
            DependencyObject current = child;
            while (current != null)
            {
                if (current == parent) return true;
                current = GetSafeParent(current);
            }
            return false;
        }

        private void HandleCanvasKeyShortcuts(KeyEventArgs e)
        {
            if (e.Handled) return;

            bool isCtrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
            bool isShift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;

            // 0. 전역 단축키: Ctrl + P (인쇄 실행 - 텍스트 입력창 포커스 여부와 관계없이 즉시 인쇄 실행)
            if (isCtrl && e.Key == Key.P)
            {
                if (ViewModel?.SinglePrintCommand != null && ViewModel.SinglePrintCommand.CanExecute(null))
                {
                    ViewModel.SinglePrintCommand.Execute(null);
                    e.Handled = true;
                    return;
                }
            }

            // 텍스트 입력 컨트롤에 커서가 있는 경우 처리
            if (Keyboard.FocusedElement is TextBox tb)
            {
                // 인라인 편집 또는 텍스트 입력창에서 Escape 키를 누르면 포커스를 캔버스로 복귀하고 선택 해제
                if (e.Key == Key.Escape)
                {
                    GlobalCanvas?.Focus();
                    if (ViewModel != null)
                    {
                        ViewModel.DeselectElement();
                        RedrawInteractiveCanvas();
                    }
                    e.Handled = true;
                    return;
                }

                // 텍스트박스 내부에서 텍스트 타이핑/선택 중일 때는 텍스트박스 기본 동작 보장
                return;
            }

            if (Keyboard.FocusedElement is RichTextBox || Keyboard.FocusedElement is PasswordBox)
            {
                return;
            }

            if (ViewModel == null) return;

            // 0-1. 페이지 썸네일이 선택된 상태에서 Del 키 입력 시 페이지 삭제 (내용 삭제 방지)
            if (e.Key == Key.Delete && _isPageSelectedForDelete)
            {
                if (ViewModel.HasMultiplePages)
                {
                    ViewModel.DeleteCurrentPage();
                    PageNavigatorBorder?.Focus();
                }
                else
                {
                    ViewModel.StatusMessage = BarcodePrint.Services.LocalizationService.Instance["Loc_d2210158"];
                }
                e.Handled = true;
                return;
            }

            // 1. Del / Backspace: 선택된 요소 삭제
            if (e.Key == Key.Delete || e.Key == Key.Back)
            {
                if (ViewModel.HasSelectedElement || ViewModel.HasMultipleSelectedElements || _selectedItemIndices.Count > 0 || _selectedItemIndex >= 0)
                {
                    // 레거시 _selectedItemIndices만 있고 ViewModel.SelectedElements가 비어있다면 동기화
                    if (!ViewModel.HasSelectedElement && !ViewModel.HasMultipleSelectedElements && ViewModel.CurrentTemplate?.Elements != null)
                    {
                        var targetsFromIndices = new List<TemplateElement>();
                        foreach (int idx in _selectedItemIndices)
                        {
                            int colNum = idx + 1;
                            var elem = ViewModel.CurrentTemplate.Elements.FirstOrDefault(el => el.IsVariable && el.InputOrder == colNum);
                            if (elem != null && !targetsFromIndices.Contains(elem)) targetsFromIndices.Add(elem);
                        }
                        if (_selectedItemIndex >= 0)
                        {
                            int colNum = _selectedItemIndex + 1;
                            var elem = ViewModel.CurrentTemplate.Elements.FirstOrDefault(el => el.IsVariable && el.InputOrder == colNum);
                            if (elem != null && !targetsFromIndices.Contains(elem)) targetsFromIndices.Add(elem);
                        }
                        if (targetsFromIndices.Count > 0)
                        {
                            ViewModel.SetSelectedElements(targetsFromIndices);
                        }
                    }

                    ViewModel.DeleteSelectedElement();
                    _selectedItemIndices.Clear();
                    _selectedItemIndex = -1;
                    _selectedTemplateElement = null;
                    RedrawInteractiveCanvas();
                    e.Handled = true;
                }
            }
            // 2. Ctrl + A: 캔버스 모든 요소 전체 선택
            else if (isCtrl && e.Key == Key.A)
            {
                ViewModel.SelectAllElements();
                _selectedItemIndices.Clear();
                int activeCount = Math.Max(1, Math.Min(8, ViewModel.ActiveColumnCount));
                for (int i = 0; i < activeCount; i++) _selectedItemIndices.Add(i);
                if (ViewModel.IsDateTimeEnabled) _selectedItemIndices.Add(99);
                if (ViewModel.IsSerialEnabled) _selectedItemIndices.Add(101);
                RedrawInteractiveCanvas();
                e.Handled = true;
            }
            // 3. Ctrl + C: 요소 복사
            else if (isCtrl && e.Key == Key.C)
            {
                if (ViewModel.HasSelectedElement || ViewModel.HasMultipleSelectedElements)
                {
                    ViewModel.CopySelectedElement();
                    e.Handled = true;
                }
            }
            // 4. Ctrl + V: 요소 붙여넣기
            else if (isCtrl && e.Key == Key.V)
            {
                ViewModel.PasteElement();
                RedrawInteractiveCanvas();
                e.Handled = true;
            }
            // 5. Ctrl + Z: 실행 취소 (Undo)
            else if (isCtrl && !isShift && e.Key == Key.Z)
            {
                ViewModel.Undo();
                RedrawInteractiveCanvas();
                e.Handled = true;
            }
            // 6. Ctrl + Y 또는 Ctrl + Shift + Z: 다시 실행 (Redo)
            else if ((isCtrl && e.Key == Key.Y) || (isCtrl && isShift && e.Key == Key.Z))
            {
                ViewModel.Redo();
                RedrawInteractiveCanvas();
                e.Handled = true;
            }
            // 7. Ctrl + D: 선택된 요소 복제
            else if (isCtrl && e.Key == Key.D)
            {
                if (ViewModel.HasSelectedElement || ViewModel.HasMultipleSelectedElements)
                {
                    ViewModel.DuplicateSelectedElement();
                    RedrawInteractiveCanvas();
                    e.Handled = true;
                }
            }
            // 8. 앞/뒤 순서 변경 단축키 (Z-Order)
            // Ctrl + Shift + ]: 맨 앞으로 가져오기 (Bring to Front)
            // Ctrl + Shift + [: 맨 뒤로 보내기 (Send to Back)
            // Ctrl + ]: 한 단계 앞으로 (Bring Forward)
            // Ctrl + [: 한 단계 뒤로 (Send Backward)
            else if (isCtrl && (e.Key == Key.OemCloseBrackets || e.Key == Key.Oem6))
            {
                if (isShift) ViewModel.BringToFront();
                else ViewModel.BringForward();
                RedrawInteractiveCanvas();
                e.Handled = true;
            }
            else if (isCtrl && (e.Key == Key.OemOpenBrackets || e.Key == Key.Oem4))
            {
                if (isShift) ViewModel.SendToBack();
                else ViewModel.SendBackward();
                RedrawInteractiveCanvas();
                e.Handled = true;
            }
            // 9. ESC: 선택 해제
            else if (e.Key == Key.Escape)
            {
                ViewModel.DeselectElement();
                RedrawInteractiveCanvas();
                e.Handled = true;
            }
            // 9. 방향키: 미세 위치 이동 (Shift 누르면 0.2mm 정밀 이동, 기본 1.0mm)
            else if (e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Up || e.Key == Key.Down)
            {
                if (ViewModel.HasSelectedElement || ViewModel.HasMultipleSelectedElements)
                {
                    double step = isShift ? 0.2 : 1.0;
                    double dx = 0, dy = 0;
                    if (e.Key == Key.Left) dx = -step;
                    else if (e.Key == Key.Right) dx = step;
                    else if (e.Key == Key.Up) dy = -step;
                    else if (e.Key == Key.Down) dy = step;

                    ViewModel.MoveSelectedElement(dx, dy);
                    RedrawInteractiveCanvas();
                    e.Handled = true;
                }
            }
        }

        private void OnNewTemplateWizardClick(object sender, RoutedEventArgs e)
        {
            CommitInlineCanvasTextEdit();
            double curW = ViewModel?.EffectivePaperWidth ?? 0;
            double curH = ViewModel?.EffectivePaperHeight ?? 0;
            var wizard = new LabelSetupWizardDialog(curW, curH);
            wizard.Owner = this;
            if (wizard.ShowDialog() == true)
            {
                ViewModel?.SaveSettingsSilently();
                ViewModel?.ApplyWizardSetup(
                    wizard.SelectedWidth, wizard.SelectedHeight, wizard.SelectedPaperType, wizard.SelectedRotation,
                    wizard.SelectedColumns, wizard.SelectedRows, wizard.SelectedMarginLeft, wizard.SelectedMarginRight,
                    wizard.SelectedColumnGap, wizard.SelectedRowGap, wizard.SelectedUseRibbon);
                RedrawInteractiveCanvas();
            }
        }

        private void OnSelectedAlignLeftClick(object sender, RoutedEventArgs e)
        {
            if (ViewModel != null && ViewModel.IsSelectedElementTextOrTable)
            {
                ViewModel.SetSelectedElementTextAlignment("LEFT");
                RedrawInteractiveCanvas();
            }
        }

        private void OnSelectedAlignCenterClick(object sender, RoutedEventArgs e)
        {
            if (ViewModel != null && ViewModel.IsSelectedElementTextOrTable)
            {
                ViewModel.SetSelectedElementTextAlignment("CENTER");
                RedrawInteractiveCanvas();
            }
        }

        private void OnSelectedAlignRightClick(object sender, RoutedEventArgs e)
        {
            if (ViewModel != null && ViewModel.IsSelectedElementTextOrTable)
            {
                ViewModel.SetSelectedElementTextAlignment("RIGHT");
                RedrawInteractiveCanvas();
            }
        }

        private void InitializeComponentSafely()
        {
            try
            {
                var resourceLocater = new Uri("/LabelMaster;component/wpfview/wpfmainwindow.xaml", UriKind.Relative);
                System.Windows.Application.LoadComponent(this, resourceLocater);
            }
            catch (Exception ex)
            {
                BarcodePrint.Services.CrashLogger.LogException("WpfMainWindow.InitializeComponentSafely", ex);
                throw;
            }
        }

        private void WpfMainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                double screenH = SystemParameters.WorkArea.Height;
                double screenW = SystemParameters.WorkArea.Width;
                if (this.Height > screenH - 16) this.Height = Math.Max(560, screenH - 16);
                if (this.Width > screenW - 16) this.Width = Math.Max(960, screenW - 16);
                if (screenH <= 768 && screenW <= 1366)
                {
                    this.WindowState = WindowState.Maximized;
                }
            }
            catch { }

            Dispatcher.BeginInvoke(new Action(FitCanvasToViewportIfOverflow), System.Windows.Threading.DispatcherPriority.Loaded);

            if (ViewModel != null)
            {
                ViewModel.EnsureInitialTab();
                ViewModel.FocusFirstInputRequested = FocusFirstInput;
                ViewModel.RequestPreviewRedraw = RedrawInteractiveCanvas;
                ViewModel.RequestNewLabelWizard = () =>
                {
                    var choiceDlg = new EmptyTabsActionDialog { Owner = this };
                    if (choiceDlg.ShowDialog() == true)
                    {
                        if (choiceDlg.Choice == EmptyTabsActionChoice.NewDocument)
                        {
                            OnNewTemplateWizardClick(this, new RoutedEventArgs());
                        }
                        else if (choiceDlg.Choice == EmptyTabsActionChoice.OpenDocument)
                        {
                            ViewModel?.ExecuteImportTemplate();
                        }
                    }
                };
                ViewModel.ScrollToLatestRecordRequested = ScrollToLatestRecord;
                ViewModel.ActiveColumnCountChanged += UpdateDataGridColumnsVisibility;
                ViewModel.PropertyChanged += (s, args) =>
                {
                    if (args.PropertyName != null && args.PropertyName.StartsWith("Column") && args.PropertyName.EndsWith("Header"))
                    {
                        UpdateDataGridColumnsVisibility(ViewModel.ActiveColumnCount);
                    }
                    else if (args.PropertyName == nameof(ViewModel.ZoomRatio) || 
                             args.PropertyName == nameof(ViewModel.EffectivePaperWidth) || 
                             args.PropertyName == nameof(ViewModel.EffectivePaperHeight) ||
                             args.PropertyName == "PaperWidthStr" ||
                             args.PropertyName == "PaperHeightStr")
                    {
                        Dispatcher.BeginInvoke(new Action(UpdateRulers), System.Windows.Threading.DispatcherPriority.Loaded);
                    }
                    else if (args.PropertyName == nameof(ViewModel.SelectedElement))
                    {
                        _selectedTemplateElement = ViewModel.SelectedElement;
                    }
                };
                UpdateDataGridColumnsVisibility(ViewModel.ActiveColumnCount);
            }

            if (ViewModel != null && ViewModel.SelectedElement != null)
            {
                _selectedTemplateElement = ViewModel.SelectedElement;
            }

            FocusFirstInput();
            RedrawInteractiveCanvas();
            Dispatcher.BeginInvoke(new Action(() =>
            {
                RedrawInteractiveCanvas();
                UpdateRulers();
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private static bool IsSupportedDropExtension(string ext)
        {
            return ext == ".xlsx" || ext == ".xls" ||
                   ext == ".pdf" ||
                   ImageFormatHelper.IsSupportedImageExtension(ext) ||
                   ext == ".lbm" || ext == ".json";
        }

        private void Window_DragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (files != null && files.Length > 0)
                {
                    string ext = System.IO.Path.GetExtension(files[0])?.ToLowerInvariant() ?? "";
                    if (IsSupportedDropExtension(ext))
                    {
                        e.Effects = DragDropEffects.Copy;
                        e.Handled = true;
                        return;
                    }
                }
            }
            e.Effects = DragDropEffects.None;
            e.Handled = true;
        }

        private void Window_Drop(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (files != null && files.Length > 0)
                {
                    foreach (string filePath in files)
                    {
                        string ext = System.IO.Path.GetExtension(filePath)?.ToLowerInvariant() ?? "";
                        if (ext == ".xlsx" || ext == ".xls")
                        {
                            ViewModel?.ExecuteImportFromExcel(filePath);
                        }
                        else if (ext == ".lbm" || ext == ".json")
                        {
                            ViewModel?.LoadTemplateFromFile(filePath);
                        }
                        else if (IsSupportedDropExtension(ext))
                        {
                            ViewModel?.ImportPdfOrImageFile(filePath);
                        }
                        else
                        {
                            System.Windows.MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_4c791c33"], BarcodePrint.Services.LocalizationService.Instance["Loc_b25e21ad"], MessageBoxButton.OK, MessageBoxImage.Information);
                        }
                    }
                    e.Handled = true;
                }
            }
        }

        private void ScrollToLatestRecord()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var dg = FindName("MainDataGrid") as DataGrid;
                if (dg != null && dg.Items.Count > 0)
                {
                    dg.ScrollIntoView(dg.Items[dg.Items.Count - 1]);
                }
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        private void UpdateDataGridColumnsVisibility(int activeCount)
        {
            void Apply()
            {
                var dg = (FindName("ExcelDataGrid") as DataGrid) ?? (FindName("MainDataGrid") as DataGrid);
                if (dg == null || dg.Columns.Count < 10) return;

                bool useExcelHeaders = ViewModel != null && ViewModel.IsExcelFileLoaded &&
                                       ViewModel.LoadedExcelHeaders != null && ViewModel.LoadedExcelHeaders.Count > 0;
                int effectiveCount = useExcelHeaders ? ViewModel.LoadedExcelHeaders.Count : activeCount;

                // 1. 기본 1~8열 가시성 및 헤더 갱신
                for (int i = 1; i <= 8; i++)
                {
                    int colIdx = i + 1; // [0]=선택, [1]=순번, [2]=Col1, [3]=Col2, ..., [9]=Col8
                    if (colIdx < dg.Columns.Count)
                    {
                        dg.Columns[colIdx].Visibility = (i <= effectiveCount) ? Visibility.Visible : Visibility.Collapsed;
                        if (ViewModel != null)
                        {
                            string headerText = useExcelHeaders
                                ? (i <= ViewModel.LoadedExcelHeaders.Count ? ViewModel.LoadedExcelHeaders[i - 1] : "")
                                : ViewModel.GetHeaderByIndex(i);
                            dg.Columns[colIdx].Header = !string.IsNullOrWhiteSpace(headerText) ? headerText : string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_a04bc956"], i);
                        }
                    }
                }

                // 2. 8개 초과 컬럼 동적 추가 및 동기화 (컬럼 개수 제한 완전 해제)
                for (int c = dg.Columns.Count - 1; c >= 10; c--)
                {
                    if (dg.Columns[c] is DataGridTextColumn dgc && dgc.SortMemberPath != null && dgc.SortMemberPath.StartsWith("COL_"))
                    {
                        if (int.TryParse(dgc.SortMemberPath.Substring(4), out int cIdx) && cIdx > effectiveCount)
                        {
                            dg.Columns.RemoveAt(c);
                        }
                    }
                }

                for (int i = 9; i <= effectiveCount; i++)
                {
                    int targetColIndex = i;
                    string colKey = $"COL_{targetColIndex}";
                    var existingCol = dg.Columns.OfType<DataGridTextColumn>().FirstOrDefault(c => c.SortMemberPath == colKey);
                    string headerText = useExcelHeaders
                        ? (i <= ViewModel.LoadedExcelHeaders.Count ? ViewModel.LoadedExcelHeaders[i - 1] : $"{targetColIndex}열")
                        : (ViewModel != null ? ViewModel.GetHeaderByIndex(targetColIndex) : $"{targetColIndex}열");
                    if (string.IsNullOrWhiteSpace(headerText)) headerText = $"{targetColIndex}열";

                    if (existingCol == null)
                    {
                        var newCol = new DataGridTextColumn
                        {
                            Header = headerText,
                            SortMemberPath = colKey,
                            Width = new DataGridLength(85),
                            Binding = new System.Windows.Data.Binding($"[{targetColIndex}]")
                            {
                                Mode = System.Windows.Data.BindingMode.TwoWay,
                                UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged
                            }
                        };
                        dg.Columns.Add(newCol);
                    }
                    else
                    {
                        existingCol.Header = headerText;
                        existingCol.Visibility = Visibility.Visible;
                    }
                }
            }

            if (Dispatcher.CheckAccess())
            {
                Apply();
            }
            else
            {
                Dispatcher.BeginInvoke(new Action(Apply), System.Windows.Threading.DispatcherPriority.Normal);
            }
        }

        private void MainDataGrid_PreviewMouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            var header = FindAncestor<System.Windows.Controls.Primitives.DataGridColumnHeader>(e.OriginalSource as DependencyObject);
            if (header?.Column != null && sender is DataGrid dg)
            {
                int rawIdx = dg.Columns.IndexOf(header.Column);
                int colIndex = rawIdx - 1; // 2열(Col1) -> 1, ..., 9열(Col8) -> 8
                if (colIndex >= 1 && (ViewModel == null || colIndex <= ViewModel.ActiveColumnCount))
                {
                    PromptChangeColumnHeader(colIndex);
                    e.Handled = true;
                }
            }
        }

        private void MainDataGrid_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            var header = FindAncestor<System.Windows.Controls.Primitives.DataGridColumnHeader>(e.OriginalSource as DependencyObject);
            if (header?.Column != null && sender is DataGrid dg)
            {
                int rawIdx = dg.Columns.IndexOf(header.Column);
                int colIndex = rawIdx - 1; // 2열(Col1) -> 1, ..., 9열(Col8) -> 8
                if (colIndex >= 1 && colIndex <= 8)
                {
                    var cm = new ContextMenu();
                    var miEdit = new MenuItem { Header = "✏️ 컬럼 헤더명 변경..." };
                    miEdit.Click += (s, ev) => PromptChangeColumnHeader(colIndex);

                    var miDel = new MenuItem 
                    { 
                        Header = "🗑️ 이 컬럼 삭제", 
                        Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#DC2626")) 
                    };
                    miDel.Click += (s, ev) => ViewModel?.RemoveColumnAt(colIndex);

                    cm.Items.Add(miEdit);
                    cm.Items.Add(new Separator());
                    cm.Items.Add(miDel);

                    cm.PlacementTarget = header;
                    cm.IsOpen = true;
                    e.Handled = true;
                }
            }
        }

        private static T FindAncestor<T>(DependencyObject current) where T : DependencyObject
        {
            while (current != null)
            {
                if (current is T match) return match;
                if (current is ContextMenu cm) current = cm.PlacementTarget;
                else current = GetSafeParent(current);
            }
            return null;
        }

        private void PromptChangeColumnHeader(int colIndex)
        {
            if (ViewModel == null) return;
            string current = ViewModel.GetHeaderByIndex(colIndex);
            var dlg = new HeaderEditDialog(colIndex, current)
            {
                Owner = this
            };

            if (dlg.ShowDialog() == true)
            {
                string newHeader = dlg.HeaderResult;
                if (!string.IsNullOrWhiteSpace(newHeader) && newHeader != current)
                {
                    ViewModel.SetColumnHeaderByIndex(colIndex, newHeader);
                    UpdateDataGridColumnsVisibility(ViewModel.ActiveColumnCount);
                }
            }
        }

        public void FocusFirstInput()
        {
            FocusControlByName("TxtCol1");
        }

        private void FocusControlByName(string name)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (FindName(name) is TextBox tb)
                {
                    tb.Focus();
                    tb.SelectAll();
                }
            }), System.Windows.Threading.DispatcherPriority.Input);
        }

        /// <summary>
        /// 동적 활성 컬럼(1~8개) 입력 TextBox 탭/엔터키 네비게이션 & 마지막 컬럼 동작(기록+인쇄 또는 기록만)
        /// </summary>
        private void OnInputPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Tab)
            {
                e.Handled = true;

                if (sender is TextBox currentTb && currentTb.Tag != null)
                {
                    if (int.TryParse(currentTb.Tag.ToString(), out int index))
                    {
                        int activeCount = Math.Max(1, Math.Min(8, ViewModel != null ? ViewModel.ActiveColumnCount : 1));
                        bool isShift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;

                        if (isShift)
                        {
                            // Shift + Tab: 이전 활성 컬럼으로 이동 (순환)
                            int prevIndex = (index > 0) ? index - 1 : activeCount - 1;
                            FocusControlByName($"TxtCol{prevIndex + 1}");
                        }
                        else
                        {
                            // Tab: 다음 활성 컬럼으로 이동 (마지막이면 1번으로 순환)
                            int nextIndex = (index < activeCount - 1) ? index + 1 : 0;
                            FocusControlByName($"TxtCol{nextIndex + 1}");
                        }
                    }
                }
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;

                if (sender is TextBox currentTb && currentTb.Tag != null)
                {
                    // 현재 입력값을 즉시 ViewModel에 커밋
                    var binding = currentTb.GetBindingExpression(TextBox.TextProperty);
                    binding?.UpdateSource();

                    if (int.TryParse(currentTb.Tag.ToString(), out int index))
                    {
                        int activeCount = Math.Max(1, Math.Min(8, ViewModel != null ? ViewModel.ActiveColumnCount : 1));
                        bool isMultilineShortcut = (Keyboard.Modifiers & (ModifierKeys.Shift | ModifierKeys.Alt | ModifierKeys.Control)) != ModifierKeys.None;

                        if (isMultilineShortcut)
                        {
                            // Shift+Enter / Alt+Enter / Ctrl+Enter: 현재 입력창 내 줄바꿈 삽입
                            int caret = currentTb.CaretIndex;
                            string text = currentTb.Text ?? string.Empty;
                            if (currentTb.SelectionLength > 0)
                            {
                                int selStart = currentTb.SelectionStart;
                                text = text.Remove(selStart, currentTb.SelectionLength);
                                caret = selStart;
                            }
                            currentTb.Text = text.Insert(caret, Environment.NewLine);
                            currentTb.CaretIndex = caret + Environment.NewLine.Length;
                            binding?.UpdateSource();
                            return;
                        }

                        // 다음 직접 입력 가능한 열 찾기
                        int targetNextIndex = -1;
                        for (int k = index + 1; k < activeCount; k++)
                        {
                            if (FindName($"TxtCol{k + 1}") is TextBox nextTb && nextTb.IsEnabled && nextTb.IsVisible)
                            {
                                targetNextIndex = k;
                                break;
                            }
                        }

                        // 다음 직접 입력 가능한 열이 있으면 포커스 이동, 없으면 즉시 라벨 인쇄 실행
                        if (targetNextIndex != -1)
                        {
                            FocusControlByName($"TxtCol{targetNextIndex + 1}");
                        }
                        else
                        {
                            if (ViewModel != null)
                            {
                                if (ViewModel.SinglePrintCommand != null && ViewModel.SinglePrintCommand.CanExecute(null))
                                {
                                    ViewModel.SinglePrintCommand.Execute(null);
                                }
                                else
                                {
                                    ViewModel.ExecutePrintOnly();
                                }
                            }
                        }
                    }
                }
            }
        }

        #region WYSIWYG Interactive Canvas Designer (우측 전역 미리보기 & 탭2 캔버스 동시 렌더링 & 드래그)

        private const double MM_TO_PX = 96.0 / 25.4; // 표준 96 DPI WPF Device Independent Pixels per mm (3.779527559)

        private Brush _cachedGridBrush = null;
        private Brush CreatePaperGridBrush()
        {
            if (_cachedGridBrush != null) return _cachedGridBrush;

            double unit10mm = 10.0 * MM_TO_PX; // 약 37.795px
            double unit5mm = 5.0 * MM_TO_PX;   // 약 18.898px

            var group = new DrawingGroup();

            // 1. 흰색 기본 바탕
            group.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0, 0, unit10mm, unit10mm))));

            // 2. 5mm 보조 눈금선 (더 연한 점선 느낌의 연회색)
            var subPen = new Pen(new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F1F5F9")), 0.6);
            subPen.Freeze();
            group.Children.Add(new GeometryDrawing(null, subPen, new LineGeometry(new Point(0, unit5mm), new Point(unit10mm, unit5mm))));
            group.Children.Add(new GeometryDrawing(null, subPen, new LineGeometry(new Point(unit5mm, 0), new Point(unit5mm, unit10mm))));

            // 3. 10mm 주 눈금선 (깔끔한 라인)
            var mainPen = new Pen(new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E2E8F0")), 0.8);
            mainPen.Freeze();
            group.Children.Add(new GeometryDrawing(null, mainPen, new LineGeometry(new Point(0, 0), new Point(unit10mm, 0))));
            group.Children.Add(new GeometryDrawing(null, mainPen, new LineGeometry(new Point(0, 0), new Point(0, unit10mm))));

            var brush = new DrawingBrush(group)
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, unit10mm, unit10mm),
                ViewportUnits = BrushMappingMode.Absolute
            };
            brush.Freeze();
            _cachedGridBrush = brush;
            return _cachedGridBrush;
        }

        public void RedrawInteractiveCanvas()
        {
            if (ViewModel == null) return;

            if (ViewModel.SelectedElement == null && !ViewModel.HasMultipleSelectedElements)
            {
                _selectedTemplateElement = null;
                _selectedItemIndex = -1;
                _selectedItemIndices.Clear();
            }

            var gCanvas = GlobalCanvas;
            var eCanvas = ExcelCanvas;
            var dCanvas = DragCanvas;

            bool renderedAny = false;
            if (gCanvas != null && gCanvas.IsVisible)
            {
                RenderCanvasContent(gCanvas, true);
                renderedAny = true;
            }
            if (eCanvas != null && eCanvas.IsVisible)
            {
                RenderCanvasContent(eCanvas, true);
                renderedAny = true;
            }
            if (dCanvas != null && dCanvas.IsVisible)
            {
                RenderCanvasContent(dCanvas, false);
                renderedAny = true;
            }

            // 초기 로딩 또는 캔버스 IsVisible 지연 시 기본적으로 GlobalCanvas 렌더링 보장
            if (!renderedAny && gCanvas != null)
            {
                RenderCanvasContent(gCanvas, true);
            }
        }

        /// <summary>
        /// 마우스 드래그 중 60~120fps 고속 렌더링: 비활성 캔버스를 건너뛰고 현재 마우스 조작 중인 캔버스 1개만 즉시 갱신
        /// </summary>
        private void RedrawActiveDragCanvas(Canvas canvas)
        {
            if (canvas == null || ViewModel == null) return;
            RenderCanvasContent(canvas, canvas == GlobalCanvas || canvas == ExcelCanvas);
        }

        private void OnCanvasScrollViewerScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            UpdateRulers();
        }

        private void OnCanvasScrollViewerSizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateRulers();
        }

        private string _lastRulerStateKey = "";
        private static readonly Brush _rulerTextBrush = CreateFrozenBrush("#475569");
        private static readonly Brush _rulerMajorBrush = CreateFrozenBrush("#64748B");
        private static readonly Brush _rulerMinorBrush = CreateFrozenBrush("#94A3B8");
        private static readonly Brush _rulerMicroBrush = CreateFrozenBrush("#CBD5E1");

        private static Brush CreateFrozenBrush(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        public void UpdateRulers()
        {
            var topCanvas = FindName("TopRulerCanvas") as Canvas;
            var leftCanvas = FindName("LeftRulerCanvas") as Canvas;
            var globalCanvas = GlobalCanvas;

            if (topCanvas == null || leftCanvas == null || globalCanvas == null || ViewModel == null) return;
            if (!globalCanvas.IsVisible || globalCanvas.ActualWidth <= 0 || globalCanvas.ActualHeight <= 0) return;

            try
            {
                double zoom = ViewModel.ZoomRatio > 0 ? ViewModel.ZoomRatio : 1.0;
                double pxPerMm = MM_TO_PX * zoom;
                if (pxPerMm <= 0) return;

                int wMm = ViewModel.EffectivePaperWidth > 0 ? ViewModel.EffectivePaperWidth : 100;
                int hMm = ViewModel.EffectivePaperHeight > 0 ? ViewModel.EffectivePaperHeight : 100;

                Point ptTop = globalCanvas.TranslatePoint(new Point(0, 0), topCanvas);
                Point ptLeft = globalCanvas.TranslatePoint(new Point(0, 0), leftCanvas);

                double originX = ptTop.X;
                double originY = ptLeft.Y;

                double rulerW = topCanvas.ActualWidth > 0 ? topCanvas.ActualWidth : 1200;
                double rulerH = topCanvas.ActualHeight > 0 ? topCanvas.ActualHeight : 22;
                double leftRulerW = leftCanvas.ActualWidth > 0 ? leftCanvas.ActualWidth : 22;
                double leftRulerH = leftCanvas.ActualHeight > 0 ? leftCanvas.ActualHeight : 800;

                string stateKey = $"{zoom:F2}_{wMm}_{hMm}_{originX:F1}_{originY:F1}_{rulerW:F0}_{leftRulerH:F0}";
                if (stateKey == _lastRulerStateKey && topCanvas.Children.Count > 0 && leftCanvas.Children.Count > 0)
                {
                    return;
                }
                _lastRulerStateKey = stateKey;

                // 1. 상단 가로 눈금자 (Top Ruler) 렌더링
                topCanvas.Children.Clear();

                // 라벨 용지 너비 영역 하이라이트 배경 (흰색)
                double paperStartPx = originX;
                double paperEndPx = originX + (wMm * pxPerMm);
                if (paperEndPx > 0 && paperStartPx < rulerW)
                {
                    double drawLeft = Math.Max(0, paperStartPx);
                    double drawW = Math.Min(rulerW, paperEndPx) - drawLeft;
                    if (drawW > 0)
                    {
                        var paperBg = new Rectangle
                        {
                            Width = drawW,
                            Height = rulerH,
                            Fill = Brushes.White
                        };
                        Canvas.SetLeft(paperBg, drawLeft);
                        Canvas.SetTop(paperBg, 0);
                        topCanvas.Children.Add(paperBg);
                    }
                }

                int minMm = (int)Math.Floor(-originX / pxPerMm) - 2;
                int maxMm = (int)Math.Ceiling((rulerW - originX) / pxPerMm) + 2;

                int stepMm = 10;
                if (pxPerMm * 10 < 30) stepMm = 20;
                if (pxPerMm * 20 < 30) stepMm = 50;
                if (pxPerMm * 50 < 30) stepMm = 100;

                var textBrush = _rulerTextBrush;
                var majorTickBrush = _rulerMajorBrush;
                var minorTickBrush = _rulerMinorBrush;
                var microTickBrush = _rulerMicroBrush;

                for (int mm = minMm; mm <= maxMm; mm++)
                {
                    double x = originX + (mm * pxPerMm);
                    if (x < -30 || x > rulerW + 30) continue;

                    if (mm % stepMm == 0)
                    {
                        // 주 눈금선 (높이 8px)
                        var line = new Line
                        {
                            X1 = x, Y1 = rulerH - 8,
                            X2 = x, Y2 = rulerH,
                            Stroke = majorTickBrush,
                            StrokeThickness = 1.0
                        };
                        topCanvas.Children.Add(line);

                        // 숫자 라벨
                        var tb = new TextBlock
                        {
                            Text = mm.ToString(),
                            FontSize = 8.5,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = textBrush
                        };
                        Canvas.SetLeft(tb, x + 2);
                        Canvas.SetTop(tb, 1.5);
                        topCanvas.Children.Add(tb);
                    }
                    else if (mm % 5 == 0)
                    {
                        // 5mm 중간 눈금선 (높이 5px)
                        var line = new Line
                        {
                            X1 = x, Y1 = rulerH - 5,
                            X2 = x, Y2 = rulerH,
                            Stroke = minorTickBrush,
                            StrokeThickness = 0.8
                        };
                        topCanvas.Children.Add(line);
                    }
                    else if (pxPerMm >= 3.0)
                    {
                        // 1mm 미세 눈금선 (높이 3px)
                        var line = new Line
                        {
                            X1 = x, Y1 = rulerH - 3,
                            X2 = x, Y2 = rulerH,
                            Stroke = microTickBrush,
                            StrokeThickness = 0.6
                        };
                        topCanvas.Children.Add(line);
                    }
                }

                // 2. 좌측 세로 눈금자 (Left Ruler) 렌더링
                leftCanvas.Children.Clear();

                // 라벨 용지 높이 영역 하이라이트 배경 (흰색)
                double paperTopPx = originY;
                double paperBottomPx = originY + (hMm * pxPerMm);
                if (paperBottomPx > 0 && paperTopPx < leftRulerH)
                {
                    double drawTop = Math.Max(0, paperTopPx);
                    double drawH = Math.Min(leftRulerH, paperBottomPx) - drawTop;
                    if (drawH > 0)
                    {
                        var paperBg = new Rectangle
                        {
                            Width = leftRulerW,
                            Height = drawH,
                            Fill = Brushes.White
                        };
                        Canvas.SetLeft(paperBg, 0);
                        Canvas.SetTop(paperBg, drawTop);
                        leftCanvas.Children.Add(paperBg);
                    }
                }

                int minMmY = (int)Math.Floor(-originY / pxPerMm) - 2;
                int maxMmY = (int)Math.Ceiling((leftRulerH - originY) / pxPerMm) + 2;

                for (int mm = minMmY; mm <= maxMmY; mm++)
                {
                    double y = originY + (mm * pxPerMm);
                    if (y < -30 || y > leftRulerH + 30) continue;

                    if (mm % stepMm == 0)
                    {
                        // 주 눈금선 (가로 너비 8px)
                        var line = new Line
                        {
                            X1 = leftRulerW - 8, Y1 = y,
                            X2 = leftRulerW, Y2 = y,
                            Stroke = majorTickBrush,
                            StrokeThickness = 1.0
                        };
                        leftCanvas.Children.Add(line);

                        // 숫자 라벨
                        var tb = new TextBlock
                        {
                            Text = mm.ToString(),
                            FontSize = 8.0,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = textBrush
                        };
                        Canvas.SetLeft(tb, 1.5);
                        Canvas.SetTop(tb, y + 1.5);
                        leftCanvas.Children.Add(tb);
                    }
                    else if (mm % 5 == 0)
                    {
                        // 5mm 중간 눈금선 (가로 너비 5px)
                        var line = new Line
                        {
                            X1 = leftRulerW - 5, Y1 = y,
                            X2 = leftRulerW, Y2 = y,
                            Stroke = minorTickBrush,
                            StrokeThickness = 0.8
                        };
                        leftCanvas.Children.Add(line);
                    }
                    else if (pxPerMm >= 3.0)
                    {
                        // 1mm 미세 눈금선 (가로 너비 3px)
                        var line = new Line
                        {
                            X1 = leftRulerW - 3, Y1 = y,
                            X2 = leftRulerW, Y2 = y,
                            Stroke = microTickBrush,
                            StrokeThickness = 0.6
                        };
                        leftCanvas.Children.Add(line);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"UpdateRulers Exception: {ex.Message}");
            }
        }

        private void RenderCanvasContent(Canvas targetCanvas, bool isGlobal)
        {
            if (targetCanvas == null || ViewModel == null) return;

            targetCanvas.Children.Clear();

            if (ViewModel.OpenTabs.Count == 0)
            {
                targetCanvas.Width = 0;
                targetCanvas.Height = 0;
                return;
            }

            int wMm = ViewModel.EffectivePaperWidth > 0 ? ViewModel.EffectivePaperWidth : 80;
            int hMm = ViewModel.EffectivePaperHeight > 0 ? ViewModel.EffectivePaperHeight : 60;

            // 캔버스의 1:1 절대 해상도 설정 (1mm = 4.5px)
            targetCanvas.Width = wMm * MM_TO_PX;
            targetCanvas.Height = hMm * MM_TO_PX;

            // 캔버스 전체에 균일한 벡터 스케일 변환(ScaleTransform) 적용 -> 줌에 따른 위치 왜곡 100% 제거
            targetCanvas.LayoutTransform = new ScaleTransform(ViewModel.ZoomRatio, ViewModel.ZoomRatio);

            // 1. 라벨 용지 외곽선 사각형 및 깨끗한 순백색 배경 (내부 격자선 제거)
            var borderRect = new Rectangle
            {
                Width = targetCanvas.Width,
                Height = targetCanvas.Height,
                Stroke = Brushes.Gray,
                StrokeThickness = 1.2,
                Fill = Brushes.White
            };
            targetCanvas.Children.Add(borderRect);

            // 1-0-a. 다중 행·열 라벨지인 경우 인접 슬롯(2열, 2행 등)에 실제 페이지 미리보기 및 클릭 전환 지원
            if (ViewModel.IsMultiLabelLayout && (ViewModel.LabelColumns > 1 || ViewModel.LabelRows > 1))
            {
                int cols = Math.Max(1, ViewModel.LabelColumns);
                int rows = Math.Max(1, ViewModel.LabelRows);
                double gapXPx = ViewModel.ColumnGapMm * MM_TO_PX;
                double gapYPx = ViewModel.RowGapMm * MM_TO_PX;
                var ghostStroke = new SolidColorBrush(Color.FromRgb(148, 163, 184));
                var ghostFill = new SolidColorBrush(Color.FromArgb(40, 241, 245, 249));

                int slotIdx = 0;
                for (int r = 0; r < rows; r++)
                {
                    for (int c = 0; c < cols; c++)
                    {
                        if (r == 0 && c == 0)
                        {
                            slotIdx++;
                            continue; // 1번 슬롯은 실제 편집 캔버스
                        }
                        double gx = c * (targetCanvas.Width + gapXPx);
                        double gy = r * (targetCanvas.Height + gapYPx);

                        if (slotIdx < ViewModel.TotalPageCount)
                        {
                            var pageThumb = ViewModel.RenderPageThumbnail(ViewModel.GetPageElements(slotIdx));
                            var slotContainer = new Border
                            {
                                Width = targetCanvas.Width,
                                Height = targetCanvas.Height,
                                BorderBrush = ghostStroke,
                                BorderThickness = new Thickness(1.0),
                                Background = Brushes.White,
                                Opacity = 0.88,
                                Cursor = Cursors.Hand,
                                Tag = $"PAGE_SLOT_{slotIdx}",
                                ToolTip = $"{slotIdx + 1}페이지 클릭 시 편집 전환"
                            };
                            if (pageThumb != null)
                            {
                                slotContainer.Child = new Image
                                {
                                    Source = pageThumb,
                                    Stretch = Stretch.Fill,
                                    IsHitTestVisible = false
                                };
                            }
                            Canvas.SetLeft(slotContainer, gx);
                            Canvas.SetTop(slotContainer, gy);
                            targetCanvas.Children.Add(slotContainer);
                        }
                        else
                        {
                            var ghostRect = new Rectangle
                            {
                                Width = targetCanvas.Width,
                                Height = targetCanvas.Height,
                                Stroke = ghostStroke,
                                StrokeThickness = 1.0,
                                StrokeDashArray = new DoubleCollection { 4, 3 },
                                Fill = ghostFill,
                                IsHitTestVisible = false
                            };
                            Canvas.SetLeft(ghostRect, gx);
                            Canvas.SetTop(ghostRect, gy);
                            targetCanvas.Children.Add(ghostRect);

                            var ghostLabel = new TextBlock
                            {
                                Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["EdAutoGridCellFmt"], r + 1, c + 1),
                                FontSize = 10,
                                Foreground = ghostStroke,
                                IsHitTestVisible = false
                            };
                            Canvas.SetLeft(ghostLabel, gx + 6);
                            Canvas.SetTop(ghostLabel, gy + 4);
                            targetCanvas.Children.Add(ghostLabel);
                        }
                        slotIdx++;
                    }
                }
            }

            // 1-0. 격자(Grid) 표시 (1mm 보조눈금 / 5mm 주눈금, IsHitTestVisible=false)
            if (ViewModel.ShowCanvasGrid)
            {
                var minorBrush = new SolidColorBrush(Color.FromRgb(241, 245, 249));
                var majorBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240));
                for (int xMm = 1; xMm < wMm; xMm++)
                {
                    double xPx = xMm * MM_TO_PX;
                    bool isMajor = (xMm % 5 == 0);
                    targetCanvas.Children.Add(new Line
                    {
                        X1 = xPx, Y1 = 0, X2 = xPx, Y2 = targetCanvas.Height,
                        Stroke = isMajor ? majorBrush : minorBrush,
                        StrokeThickness = isMajor ? 0.9 : 0.6,
                        IsHitTestVisible = false
                    });
                }
                for (int yMm = 1; yMm < hMm; yMm++)
                {
                    double yPx = yMm * MM_TO_PX;
                    bool isMajor = (yMm % 5 == 0);
                    targetCanvas.Children.Add(new Line
                    {
                        X1 = 0, Y1 = yPx, X2 = targetCanvas.Width, Y2 = yPx,
                        Stroke = isMajor ? majorBrush : minorBrush,
                        StrokeThickness = isMajor ? 0.9 : 0.6,
                        IsHitTestVisible = false
                    });
                }
            }

            if (ViewModel.CurrentTemplate == null)
            {
                return;
            }

            // 1-1. 표 위 제목 (Title) 실시간 렌더링
            double startXMm = (ViewModel.TableOffsetX >= 0 ? ViewModel.TableOffsetX : 2.0);
            double startYMm = (ViewModel.TableOffsetY >= 0 ? ViewModel.TableOffsetY : 2.0);

            if (ViewModel.IsTableTitleEnabled && !string.IsNullOrWhiteSpace(ViewModel.TableTitleText))
            {
                double tableW = (ViewModel.TableWidth > 0 ? ViewModel.TableWidth : (wMm - (startXMm * 2)));
                double titleY = startYMm + ViewModel.TableTitleOffsetY;
                AddWysiwygItem(targetCanvas, 100, ViewModel.TableTitleText, "제목", false, false, false, "NONE", true, ViewModel.TableTitleSize, startXMm + ViewModel.TableTitleOffsetX, titleY, tableW, 0, ViewModel.TableTitleAlign, ViewModel.TableTitleFont, ViewModel.TableTitleBold, ViewModel.TableTitleItalic);

                startYMm += Math.Max(4.0, ViewModel.TableTitleHeight) + ViewModel.TableTitleOffsetY;

                if (ViewModel.IsTableTitleUnderline)
                {
                    double titleLineYPx = startYMm * MM_TO_PX;
                    double lineWPx = tableW * MM_TO_PX;
                    var titleLine = new Line
                    {
                        X1 = startXMm * MM_TO_PX,
                        Y1 = titleLineYPx,
                        X2 = (startXMm * MM_TO_PX) + lineWPx,
                        Y2 = titleLineYPx,
                        Stroke = Brushes.Black,
                        StrokeThickness = Math.Max(1, ViewModel.TableBorderThickness)
                    };
                    targetCanvas.Children.Add(titleLine);

                    startYMm += 1.0;
                }

                startYMm += ViewModel.TableTitleSpacing;
            }

            int activeCount = Math.Max(0, Math.Min(8, ViewModel.ActiveColumnCount));
            var renderedLegacyElements = new HashSet<TemplateElement>();

            // 바코드 컬럼 여부 확인 및 텍스트 컬럼 리스트 추출
            var textColIndices = new List<int>();
            var barcodeColIndices = new List<int>();
            for (int i = 0; i < activeCount; i++)
            {
                int colNum = i + 1;
                TemplateElement elem = ViewModel.CurrentTemplate?.Elements?.FirstOrDefault(el => el.IsVariable && el.InputOrder == colNum);
                bool isBarcodeCol = (elem != null) 
                    ? (elem.Type == ElementType.BARCODE || elem.Type == ElementType.QR_CODE) 
                    : ViewModel.GetBarcodeByIndex(colNum);

                if (isBarcodeCol) barcodeColIndices.Add(colNum);
                else textColIndices.Add(colNum);
            }

            int textRowCount = Math.Max(1, textColIndices.Count);
            double tableX = startXMm * MM_TO_PX;
            double tableY = startYMm * MM_TO_PX;
            double defaultTableWMm = Math.Max(10, wMm - 4);
            double tableWMm = (ViewModel.TableWidth > 0 ? ViewModel.TableWidth : defaultTableWMm);
            double tableWPx = tableWMm * MM_TO_PX;

            // 표 기준 높이: 상단 제목 및 여백을 고려한 최대 가용 높이(availTableHMm)를 산출하여 인쇄영역을 벗어나지 않도록 보장
            double bottomMarginMm = ViewModel.IsDateTimeEnabled ? 6.0 : 2.0;
            double availTableHMm = Math.Max(6.0, hMm - startYMm - bottomMarginMm);

            double userSpecifiedTotalMm = 0;
            int autoCount = 0;
            for (int r = 0; r < textColIndices.Count; r++)
            {
                int colNum = textColIndices[r];
                int userH = ViewModel.GetRowHeightByIndex(colNum);
                if (userH > 0) userSpecifiedTotalMm += userH;
                else autoCount++;
            }

            double baseTableHMm;
            if (ViewModel.TableHeight > 0)
            {
                baseTableHMm = Math.Min(ViewModel.TableHeight, availTableHMm);
            }
            else if (autoCount == 0 && userSpecifiedTotalMm > 0)
            {
                baseTableHMm = Math.Min(userSpecifiedTotalMm, availTableHMm);
            }
            else
            {
                baseTableHMm = availTableHMm;
            }

            double tableHPx = baseTableHMm * MM_TO_PX;

            // 행별 세로 높이(픽셀) 및 시작 Y좌표 계산 (개별 지정 높이 및 글자 크기 비례 자동 배분 지원)
            double[] rowHeightsPx = new double[textRowCount];
            double[] rowTopsPx = new double[textRowCount];
            double userSpecifiedTotalPx = userSpecifiedTotalMm * MM_TO_PX;

            for (int r = 0; r < textColIndices.Count; r++)
            {
                int colNum = textColIndices[r];
                int userH = ViewModel.GetRowHeightByIndex(colNum);
                if (userH > 0)
                {
                    rowHeightsPx[r] = userH * MM_TO_PX;
                }
            }

            if (textColIndices.Count == 0)
            {
                rowHeightsPx[0] = tableHPx;
            }
            else if (autoCount > 0)
            {
                double remainingPx = Math.Max(autoCount * 4.0 * MM_TO_PX, tableHPx - userSpecifiedTotalPx);
                double totalWeight = 0;
                double[] weights = new double[textRowCount];
                for (int r = 0; r < textColIndices.Count; r++)
                {
                    int colNum = textColIndices[r];
                    if (ViewModel.GetRowHeightByIndex(colNum) <= 0)
                    {
                        int sz = ViewModel.GetSizeByIndex(colNum);
                        weights[r] = Math.Max(6, sz);
                        totalWeight += weights[r];
                    }
                }
                for (int r = 0; r < textColIndices.Count; r++)
                {
                    int colNum = textColIndices[r];
                    if (ViewModel.GetRowHeightByIndex(colNum) <= 0)
                    {
                        rowHeightsPx[r] = totalWeight > 0 ? remainingPx * (weights[r] / totalWeight) : (remainingPx / Math.Max(1, autoCount));
                    }
                }
            }

            // 각 행의 Top 좌표 및 표의 실제 총 높이 계산
            double currentY = tableY;
            for (int r = 0; r < textRowCount; r++)
            {
                rowTopsPx[r] = currentY;
                currentY += rowHeightsPx[r];
            }
            double actualTableHPx = currentY - tableY;

            // 1-2. 표 (Table / 격자 테두리) 실시간 미리보기 렌더링
            if (ViewModel.IsTableBorderEnabled)
            {
                string[] values = ViewModel.GetEffectivePreviewColumnValues();

                // [가로형 표 모드 (헤더 상단 / 열 단위 배치)]
                if (ViewModel.TableOrientation == 1)
                {
                    int colCount = Math.Max(1, textColIndices.Count);
                    double colWidthPx = tableWPx / colCount;
                    double colWidthMm = tableWMm / colCount;

                    // 헤더 표시 항목이 하나라도 있는지 확인
                    bool anyIncludeHeader = textColIndices.Any(c => ViewModel.GetIncludeHeaderByIndex(c));
                    double headerHMm = anyIncludeHeader ? Math.Max(3.0, Math.Min(ViewModel.TableHeaderHeightMm, baseTableHMm * 0.6)) : 0;
                    double headerHPx = headerHMm * MM_TO_PX;
                    double dataHMm = anyIncludeHeader ? Math.Max(3.0, baseTableHMm - headerHMm) : baseTableHMm;
                    double dataHPx = dataHMm * MM_TO_PX;
                    double totalTableHPx = baseTableHMm * MM_TO_PX;
                    double headerBottomY = tableY + headerHPx;

                    // 1. 외곽 박스
                    if (ViewModel.TableBorderStyle == 0 || ViewModel.TableBorderStyle == 1)
                    {
                        var tableBox = new Rectangle
                        {
                            Width = Math.Max(10, tableWPx),
                            Height = Math.Max(10, totalTableHPx),
                            Stroke = Brushes.Black,
                            StrokeThickness = Math.Max(1, ViewModel.TableBorderThickness),
                            Fill = Brushes.Transparent
                        };
                        Canvas.SetLeft(tableBox, tableX);
                        Canvas.SetTop(tableBox, tableY);
                        targetCanvas.Children.Add(tableBox);
                    }

                    // 2. 가로 구분선 (전체 격자: 헤더 구분선 / 가로선만: 상단, 중간, 하단선)
                    if (ViewModel.TableBorderStyle == 0 && anyIncludeHeader)
                    {
                        var hLine = new Line
                        {
                            X1 = tableX,
                            Y1 = headerBottomY,
                            X2 = tableX + tableWPx,
                            Y2 = headerBottomY,
                            Stroke = Brushes.Black,
                            StrokeThickness = Math.Max(1, ViewModel.TableBorderThickness)
                        };
                        targetCanvas.Children.Add(hLine);
                    }
                    else if (ViewModel.TableBorderStyle == 2)
                    {
                        // 상단선
                        targetCanvas.Children.Add(new Line { X1 = tableX, Y1 = tableY, X2 = tableX + tableWPx, Y2 = tableY, Stroke = Brushes.Black, StrokeThickness = Math.Max(1, ViewModel.TableBorderThickness) });
                        // 헤더 구분선
                        if (anyIncludeHeader)
                        {
                            targetCanvas.Children.Add(new Line { X1 = tableX, Y1 = headerBottomY, X2 = tableX + tableWPx, Y2 = headerBottomY, Stroke = Brushes.Black, StrokeThickness = Math.Max(1, ViewModel.TableBorderThickness) });
                        }
                        // 하단선
                        targetCanvas.Children.Add(new Line { X1 = tableX, Y1 = tableY + totalTableHPx, X2 = tableX + tableWPx, Y2 = tableY + totalTableHPx, Stroke = Brushes.Black, StrokeThickness = Math.Max(1, ViewModel.TableBorderThickness) });
                    }

                    // 3. 세로 구분선 (전체 격자 모드일 때 각 열 사이)
                    if (ViewModel.TableBorderStyle == 0)
                    {
                        for (int c = 1; c < colCount; c++)
                        {
                            double vx = tableX + (c * colWidthPx);
                            var vLine = new Line
                            {
                                X1 = vx,
                                Y1 = tableY,
                                X2 = vx,
                                Y2 = tableY + totalTableHPx,
                                Stroke = Brushes.Black,
                                StrokeThickness = Math.Max(1, ViewModel.TableBorderThickness)
                            };
                            targetCanvas.Children.Add(vLine);
                        }
                    }

                    // 4. 각 열별 텍스트 렌더링
                    for (int c = 0; c < textColIndices.Count; c++)
                    {
                        int colNum = textColIndices[c];
                        int i = colNum - 1;
                        string val = values[i] ?? "";
                        TemplateElement elem = ViewModel.CurrentTemplate?.Elements?.FirstOrDefault(el => el.IsVariable && el.InputOrder == colNum);
                        if (elem != null) renderedLegacyElements.Add(elem);
                        if (elem != null && (!string.IsNullOrEmpty(elem.DataSourceColumn) || ViewModel.CurrentPreviewIndex > 0))
                        {
                            val = ViewModel.GetElementEffectiveContent(elem);
                        }
                        string header = ViewModel.GetHeaderByIndex(colNum);
                        bool isPrice = ViewModel.GetPriceByIndex(colNum);
                        bool isIncludeHeader = ViewModel.GetIncludeHeaderByIndex(colNum);
                        int size = ViewModel.GetSizeByIndex(colNum);
                        string headerAlign = ViewModel.GetHeaderAlignByIndex(colNum);
                        string contentAlign = ViewModel.GetAlignByIndex(colNum);
                        string fontName = ViewModel.GetFontByIndex(colNum);
                        bool isBold = ViewModel.GetBoldByIndex(colNum);
                        bool isItalic = ViewModel.GetItalicByIndex(colNum);

                        double colLeftPx = tableX + (c * colWidthPx);
                        double colLeftMm = colLeftPx / MM_TO_PX;
                        double tableYMm = tableY / MM_TO_PX;
                        double dataTopMm = (tableY + headerHPx) / MM_TO_PX;

                        if (anyIncludeHeader)
                        {
                            // 상단 헤더 셀
                            if (isIncludeHeader)
                            {
                                AddWysiwygItem(targetCanvas, -colNum, header, header, false, false, false, "NONE", true, size, colLeftMm, tableYMm, colWidthMm, headerHMm, headerAlign, fontName, isBold, isItalic, 1.0);
                            }

                            // 하단 내용 셀
                            AddWysiwygItem(targetCanvas, i, val, header, isPrice, false, false, "NONE", true, size, colLeftMm, dataTopMm, colWidthMm, dataHMm, contentAlign, fontName, isBold, isItalic, 1.0);
                        }
                        else
                        {
                            // 헤더 없는 단일 행 셀
                            AddWysiwygItem(targetCanvas, i, val, header, isPrice, false, false, "NONE", true, size, colLeftMm, tableYMm, colWidthMm, baseTableHMm, contentAlign, fontName, isBold, isItalic, 1.0);
                        }
                    }

                    // 5. 가로형 표 상단 헤더선 드래그 조절 감지선
                    if (anyIncludeHeader)
                    {
                        var hHeaderHitLine = new Line
                        {
                            X1 = tableX,
                            Y1 = headerBottomY,
                            X2 = tableX + tableWPx,
                            Y2 = headerBottomY,
                            Stroke = Brushes.Transparent,
                            StrokeThickness = 8,
                            Tag = "H_HEADER_LINE",
                            Cursor = Cursors.SizeNS,
                            ToolTip = "가로선 드래그: 상단 헤더 높이 조절"
                        };
                        targetCanvas.Children.Add(hHeaderHitLine);
                    }
                }
                else
                {
                    // [기존 세로형 표 모드 (헤더 좌측 / 행 단위 배치)]
                    // 0: 전체 격자, 1: 외곽 박스
                    if (ViewModel.TableBorderStyle == 0 || ViewModel.TableBorderStyle == 1)
                    {
                        var tableBox = new Rectangle
                        {
                            Width = Math.Max(10, tableWPx),
                            Height = Math.Max(10, actualTableHPx),
                            Stroke = Brushes.Black,
                            StrokeThickness = Math.Max(1, ViewModel.TableBorderThickness),
                            Fill = Brushes.Transparent
                        };
                        Canvas.SetLeft(tableBox, tableX);
                        Canvas.SetTop(tableBox, tableY);
                        targetCanvas.Children.Add(tableBox);
                    }

                    // 0: 전체 격자 (내부 가로선)
                    if (ViewModel.TableBorderStyle == 0)
                    {
                        for (int lineIdx = 1; lineIdx < textRowCount; lineIdx++)
                        {
                            double y = rowTopsPx[lineIdx];
                            var hLine = new Line
                            {
                                X1 = tableX,
                                Y1 = y,
                                X2 = tableX + tableWPx,
                                Y2 = y,
                                Stroke = Brushes.Black,
                                StrokeThickness = Math.Max(1, ViewModel.TableBorderThickness)
                            };
                            targetCanvas.Children.Add(hLine);
                        }
                    }
                    // 2: 가로 구분선만 (맨 위, 중간 구분선들, 맨 마지막 항목 아래까지 가로선 표시)
                    else if (ViewModel.TableBorderStyle == 2)
                    {
                        for (int lineIdx = 0; lineIdx <= textRowCount; lineIdx++)
                        {
                            double y = (lineIdx < textRowCount) ? rowTopsPx[lineIdx] : (rowTopsPx[textRowCount - 1] + rowHeightsPx[textRowCount - 1]);
                            var hLine = new Line
                            {
                                X1 = tableX,
                                Y1 = y,
                                X2 = tableX + tableWPx,
                                Y2 = y,
                                Stroke = Brushes.Black,
                                StrokeThickness = Math.Max(1, ViewModel.TableBorderThickness)
                            };
                            targetCanvas.Children.Add(hLine);
                        }
                    }

                    // 3. 텍스트 컬럼들만 순서대로 표 내부 각 행에 렌더링
                    for (int r = 0; r < textColIndices.Count; r++)
                    {
                        int colNum = textColIndices[r];
                        int i = colNum - 1;
                        string val = values[i] ?? "";
                        TemplateElement elem = ViewModel.CurrentTemplate?.Elements?.FirstOrDefault(el => el.IsVariable && el.InputOrder == colNum);
                        if (elem != null) renderedLegacyElements.Add(elem);
                        if (elem != null && (!string.IsNullOrEmpty(elem.DataSourceColumn) || ViewModel.CurrentPreviewIndex > 0))
                        {
                            val = ViewModel.GetElementEffectiveContent(elem);
                        }
                        string header = ViewModel.GetHeaderByIndex(colNum);
                        bool isPrice = ViewModel.GetPriceByIndex(colNum);
                        bool isIncludeHeader = ViewModel.GetIncludeHeaderByIndex(colNum);
                        int size = ViewModel.GetSizeByIndex(colNum);
                        string headerAlign = ViewModel.GetHeaderAlignByIndex(colNum);
                        string contentAlign = ViewModel.GetAlignByIndex(colNum);
                        string fontName = ViewModel.GetFontByIndex(colNum);
                        bool isBold = ViewModel.GetBoldByIndex(colNum);
                        bool isItalic = ViewModel.GetItalicByIndex(colNum);

                        double rowTop = rowTopsPx[r];
                        double currentRowHPx = rowHeightsPx[r];
                        double rowBottom = rowTop + currentRowHPx;
                        double headerLineX = tableX + (ViewModel.TableHeaderWidthMm * MM_TO_PX);

                        double textHeightMm = size * 0.3527;
                        double rowHMm = currentRowHPx / MM_TO_PX;
                        double rowTopMm = rowTop / MM_TO_PX;

                        if (isIncludeHeader)
                        {
                            // 전체 격자(0) 모드일 때만 제목과 내용 사이 세로 구분선 그리기
                            if (ViewModel.IsTableBorderEnabled && ViewModel.TableBorderStyle == 0)
                            {
                                var vLine = new Line
                                {
                                    X1 = headerLineX,
                                    Y1 = rowTop,
                                    X2 = headerLineX,
                                    Y2 = rowBottom,
                                    Stroke = Brushes.Black,
                                    StrokeThickness = Math.Max(1, ViewModel.TableBorderThickness)
                                };
                                targetCanvas.Children.Add(vLine);
                            }

                            // 1. 좌측 헤더 셀 (정확한 너비와 셀 높이, TextAlignment 및 세로 중앙 정렬)
                            double headerWidthMm = ViewModel.TableHeaderWidthMm;
                            AddWysiwygItem(targetCanvas, -colNum, header, header, false, false, false, "NONE", true, size, (tableX / MM_TO_PX), rowTopMm, headerWidthMm, rowHMm, headerAlign, fontName, isBold, isItalic, 1.5);

                            // 2. 우측 내용 셀 (정확한 너비와 셀 높이, TextAlignment 및 세로 중앙 정렬)
                            double contentCellWidthMm = Math.Max(5.0, tableWMm - ViewModel.TableHeaderWidthMm);
                            AddWysiwygItem(targetCanvas, i, val, header, isPrice, false, false, "NONE", true, size, (headerLineX / MM_TO_PX), rowTopMm, contentCellWidthMm, rowHMm, contentAlign, fontName, isBold, isItalic, 1.5);
                        }
                        else
                        {
                            // 텍스트 단독 (제목표시 미체크: 전체 표 너비 기준 정렬 및 1.5mm 내부 여백 적용)
                            AddWysiwygItem(targetCanvas, i, val, header, isPrice, false, false, "NONE", true, size, (tableX / MM_TO_PX), rowTopMm, tableWMm, rowHMm, contentAlign, fontName, isBold, isItalic, 1.5);
                        }
                    }

                    // 3-1. 표 인터랙티브 조절 라인 및 핸들 (세로형 모드 전용 내부 가로선 조절)
                    for (int lineIdx = 1; lineIdx < textRowCount; lineIdx++)
                    {
                        double y = rowTopsPx[lineIdx];
                        var hHitLine = new Line
                        {
                            X1 = tableX,
                            Y1 = y,
                            X2 = tableX + tableWPx,
                            Y2 = y,
                            Stroke = Brushes.Transparent,
                            StrokeThickness = 7,
                            Cursor = Cursors.SizeNS,
                            Tag = $"ROW_LINE_{lineIdx}"
                        };
                        targetCanvas.Children.Add(hHitLine);
                    }
                }

                // (2) 제목 열 너비 세로선 조절 핸들 (세로형 표 모드 && 제목 표시가 켜져 있을 때)
                if (ViewModel.TableOrientation == 0)
                {
                    bool anyIncludeHeader = false;
                    for (int r = 0; r < textColIndices.Count; r++)
                    {
                        if (ViewModel.GetIncludeHeaderByIndex(textColIndices[r])) { anyIncludeHeader = true; break; }
                    }
                    if (anyIncludeHeader)
                    {
                        double headerLineX = tableX + (ViewModel.TableHeaderWidthMm * MM_TO_PX);
                        var vHitLine = new Line
                        {
                            X1 = headerLineX,
                            Y1 = tableY,
                            X2 = headerLineX,
                            Y2 = tableY + actualTableHPx,
                            Stroke = Brushes.Transparent,
                            StrokeThickness = 8,
                            Tag = "V_HEADER_LINE",
                            Cursor = Cursors.SizeWE,
                            ToolTip = "세로선 드래그: 제목 열 너비 조절"
                        };
                        targetCanvas.Children.Add(vHitLine);
                    }
                }

                // (3) 표 오른쪽 외곽선 (표 폭 조절)
                var rightHitLine = new Line
                {
                    X1 = tableX + tableWPx,
                    Y1 = tableY,
                    X2 = tableX + tableWPx,
                    Y2 = tableY + actualTableHPx,
                    Stroke = Brushes.Transparent,
                    StrokeThickness = 8,
                    Tag = "BORDER_RIGHT",
                    Cursor = Cursors.SizeWE,
                    ToolTip = "오른쪽 테두리 드래그: 표 전체 너비 조절"
                };
                targetCanvas.Children.Add(rightHitLine);

                // (4) 표 아래쪽 외곽선 (표 높이 조절)
                var bottomHitLine = new Line
                {
                    X1 = tableX,
                    Y1 = tableY + actualTableHPx,
                    X2 = tableX + tableWPx,
                    Y2 = tableY + actualTableHPx,
                    Stroke = Brushes.Transparent,
                    StrokeThickness = 8,
                    Tag = "BORDER_BOTTOM",
                    Cursor = Cursors.SizeNS,
                    ToolTip = "하단 테두리 드래그: 표 전체 높이 조절"
                };
                targetCanvas.Children.Add(bottomHitLine);

                // 4. 바코드 컬럼들은 표 외부 독립 렌더링
                for (int b = 0; b < barcodeColIndices.Count; b++)
                {
                    int colNum = barcodeColIndices[b];
                    int i = colNum - 1;
                    string val = values[i] ?? "";
                    string header = ViewModel.GetHeaderByIndex(colNum);
                    string bType = ViewModel.GetBarcodeTypeByIndex(colNum);
                    bool showBText = ViewModel.GetBarcodeTextByIndex(colNum);
                    int size = ViewModel.GetSizeByIndex(colNum);
                    int offX = ViewModel.GetOffsetXByIndex(colNum);
                    int offY = ViewModel.GetOffsetYByIndex(colNum);
                    string fontName = ViewModel.GetFontByIndex(colNum);
                    bool isBold = ViewModel.GetBoldByIndex(colNum);
                    bool isItalic = ViewModel.GetItalicByIndex(colNum);
                    TemplateElement elem = ViewModel.CurrentTemplate?.Elements?.FirstOrDefault(el => el.IsVariable && el.InputOrder == colNum);
                    if (elem != null)
                    {
                        renderedLegacyElements.Add(elem);
                        if (elem.Type == ElementType.BARCODE || elem.Type == ElementType.QR_CODE)
                        {
                            bType = elem.BarcodeType;
                            showBText = elem.ShowBarcodeText;
                        }
                        val = ViewModel.GetElementEffectiveContent(elem);
                    }
                    double finalX = (elem != null) ? elem.X : offX;
                    double finalY = (elem != null) ? elem.Y : offY;
                    double finalW = (elem != null && elem.Width > 0) ? elem.Width : 0;
                    double finalH = (elem != null && elem.Height > 0) ? elem.Height : 0;
                    AddWysiwygItem(targetCanvas, i, val, header, false, false, true, bType, showBText, size, finalX, finalY, finalW, finalH, "LEFT", fontName, isBold, isItalic, 0, elem);
                }
            }
            else
            {
                // 표 비활성화 모드 (자유 레이아웃)
                string[] values = ViewModel.GetEffectivePreviewColumnValues();
                for (int i = 0; i < activeCount; i++)
                {
                    int colNum = i + 1;
                    string val = values[i] ?? "";
                    string header = ViewModel.GetHeaderByIndex(colNum);
                    bool isPrice = ViewModel.GetPriceByIndex(colNum);
                    bool isIncludeHeader = ViewModel.GetIncludeHeaderByIndex(colNum);
                    bool isBarcode = ViewModel.GetBarcodeByIndex(colNum);
                    string bType = ViewModel.GetBarcodeTypeByIndex(colNum);
                    bool showBText = ViewModel.GetBarcodeTextByIndex(colNum);
                    int offX = ViewModel.GetOffsetXByIndex(colNum);
                    int offY = ViewModel.GetOffsetYByIndex(colNum);
                    string align = ViewModel.GetAlignByIndex(colNum);
                    string fontName = ViewModel.GetFontByIndex(colNum);
                    bool isBold = ViewModel.GetBoldByIndex(colNum);
                    bool isItalic = ViewModel.GetItalicByIndex(colNum);
                    int userWMm = ViewModel.GetWidthByIndex(colNum);

                    // 템플릿 요소 찾기 (크기/위치 및 객체 전달)
                    TemplateElement elem = ViewModel.CurrentTemplate?.Elements?.FirstOrDefault(el => el.IsVariable && el.InputOrder == colNum);
                    if (elem == null && ViewModel.CurrentTemplate?.Elements != null)
                    {
                        // 템플릿에 존재하지 않는 가변 컬럼은 그리지 않고 건너뜀 (삭제된 컬럼 유령 렌더링 방지)
                        continue;
                    }
                    if (elem != null)
                    {
                        renderedLegacyElements.Add(elem);
                        isBarcode = (elem.Type == ElementType.BARCODE || elem.Type == ElementType.QR_CODE);
                        if (isBarcode)
                        {
                            bType = elem.BarcodeType;
                            showBText = elem.ShowBarcodeText;
                        }

                        val = ViewModel.GetElementEffectiveContent(elem);
                    }
                    int size = (elem != null && elem.FontSize > 0) ? (int)Math.Round(elem.FontSize) : ViewModel.GetSizeByIndex(colNum);
                    double finalX = (elem != null) ? elem.X : offX;
                    double finalY = (elem != null) ? elem.Y : offY;
                    double finalW = (elem != null && elem.Width > 0) ? elem.Width : userWMm;
                    double finalH = (elem != null && elem.Height > 0) ? elem.Height : 0;

                    AddWysiwygItem(targetCanvas, i, val, header, isPrice, isIncludeHeader, isBarcode, bType, showBText, size, finalX, finalY, finalW, finalH, align, fontName, isBold, isItalic, 0, elem);
                }
            }

            // 4. 날짜-시간 항목 렌더링
            if (ViewModel.IsDateTimeEnabled)
            {
                string dtStr = ViewModel.GetFormattedDateTimeString();
                AddWysiwygItem(targetCanvas, 99, dtStr, "날짜시간", false, false, false, "NONE", true, ViewModel.DateTimeSize, ViewModel.DateTimeOffsetX, ViewModel.DateTimeOffsetY, ViewModel.DateTimeWidth, 0, "CENTER", ViewModel.DateTimeFont, ViewModel.DateTimeBold, ViewModel.DateTimeItalic, 0);
            }

            // 5. 순번 (카운터/일련번호) 렌더링
            if (ViewModel.IsSerialEnabled)
            {
                string serialStr = ViewModel.FormattedSerialPreview;
                AddWysiwygItem(targetCanvas, 101, serialStr, "순번", false, false, false, "NONE", true, ViewModel.SerialSize, ViewModel.SerialOffsetX, ViewModel.SerialOffsetY, ViewModel.SerialWidth, 0, ViewModel.SerialAlign, ViewModel.SerialFont, ViewModel.SerialBold, ViewModel.SerialItalic, 0);
            }

            // 6. 안드로이드 호환 자유 배치 커스텀 요소 렌더링 (선, 도형, 추가 텍스트/바코드 등)
            RenderCustomTemplateElements(targetCanvas, renderedLegacyElements);

            // 7. 선택된 요소 변형 조작 핸들 오버레이 (다중 선택 지원 & 레거시 인덱스 선택 연동)
            if (ViewModel.HasMultipleSelectedElements)
            {
                foreach (var elem in ViewModel.SelectedElements)
                {
                    bool isPrimary = (elem == ViewModel.SelectedElement);
                    DrawSelectionOverlay(targetCanvas, elem, showHandles: isPrimary);
                }
            }
            else if (ViewModel.SelectedElement != null)
            {
                if (ViewModel.CurrentTemplate?.Elements != null && ViewModel.CurrentTemplate.Elements.Contains(ViewModel.SelectedElement))
                {
                    _selectedTemplateElement = ViewModel.SelectedElement;
                    DrawSelectionOverlay(targetCanvas, ViewModel.SelectedElement, showHandles: true);
                }
                else
                {
                    _selectedTemplateElement = null;
                }
            }
            else if (_selectedItemIndex >= 0 && ViewModel.CurrentTemplate?.Elements != null)
            {
                int targetColNum = (_selectedItemIndex == 99 || _selectedItemIndex == 101) ? _selectedItemIndex : _selectedItemIndex + 1;
                var matchingElem = ViewModel.CurrentTemplate.Elements.FirstOrDefault(el =>
                    (_selectedItemIndex == 99 && el.Id == "DATETIME_ELEMENT") ||
                    (_selectedItemIndex == 101 && el.Id == "SERIAL_ELEMENT") ||
                    (el.IsVariable && el.InputOrder == targetColNum));
                if (matchingElem != null)
                {
                    _selectedTemplateElement = matchingElem;
                    DrawSelectionOverlay(targetCanvas, matchingElem, showHandles: true);
                }
                else
                {
                    _selectedTemplateElement = null;
                }
            }
            else
            {
                _selectedTemplateElement = null;
            }
        }

        private void SetCanvasElementZIndex(UIElement uiElement, TemplateElement elem)
        {
            if (uiElement == null) return;
            int zIndex = (ViewModel?.CurrentTemplate?.Elements != null && elem != null)
                ? ViewModel.CurrentTemplate.Elements.IndexOf(elem)
                : -1;
            Panel.SetZIndex(uiElement, zIndex >= 0 ? zIndex * 2 + 10 : 10);
        }

        private void RenderCustomTemplateElements(Canvas targetCanvas, HashSet<TemplateElement> renderedLegacyElements = null)
        {
            if (ViewModel == null || ViewModel.CurrentTemplate == null || ViewModel.CurrentTemplate.Elements == null) return;

            foreach (var elem in ViewModel.CurrentTemplate.Elements)
            {
                // 고정 1~8열 변수로 이미 실제 렌더링된 요소만 건너뜀 (동일 InputOrder 충돌 시 누락/투명 박스 방지)
                if (renderedLegacyElements != null)
                {
                    if (renderedLegacyElements.Contains(elem))
                    {
                        continue;
                    }
                }
                else if (elem.IsVariable && elem.InputOrder <= 8 && elem.InputOrder <= ViewModel.ActiveColumnCount)
                {
                    continue;
                }

                if (elem.Id == "TITLE_ELEMENT" || elem.Id == "DATETIME_ELEMENT") continue;

                double leftPx = elem.X * MM_TO_PX;
                double topPx = elem.Y * MM_TO_PX;
                double widthPx = elem.Width * MM_TO_PX;
                double heightPx = elem.Height * MM_TO_PX;
                bool isSelected = (ViewModel != null && (ViewModel.SelectedElements.Contains(elem) || ViewModel.SelectedElement == elem));

                switch (elem.Type)
                {
                    case ElementType.LINE:
                        double lWidth = Math.Max(10, widthPx);
                        double strokeL = Math.Max(1.0, elem.LineWidth);
                        double lHeight = Math.Max(strokeL * 3.0, Math.Max(8, heightPx + 4));
                        var lineBorder = new Border
                        {
                            Width = lWidth,
                            Height = lHeight,
                            ClipToBounds = false,
                            Background = Brushes.Transparent,
                            BorderBrush = isSelected ? Brushes.Blue : Brushes.Transparent,
                            BorderThickness = new Thickness(isSelected ? 1 : 0),
                            Cursor = Cursors.SizeAll,
                            Tag = elem
                        };
                        if (elem.Rotation != 0)
                        {
                            lineBorder.RenderTransformOrigin = new Point(0, 0.5);
                            lineBorder.RenderTransform = new RotateTransform(elem.Rotation);
                        }
                        var linePath = new System.Windows.Shapes.Path
                        {
                            ClipToBounds = false,
                            Data = ShapeGeometryHelper.CreateLineGeometry(elem.LineStyle, lWidth, lHeight, strokeL),
                            Stroke = Brushes.Black,
                            StrokeThickness = strokeL,
                            StrokeDashArray = ShapeGeometryHelper.GetStrokeDashArray(elem.LineStyle)
                        };
                        lineBorder.Child = linePath;
                        Canvas.SetLeft(lineBorder, leftPx);
                        Canvas.SetTop(lineBorder, topPx);
                        SetCanvasElementZIndex(lineBorder, elem);
                        targetCanvas.Children.Add(lineBorder);
                        break;

                    case ElementType.SHAPE:
                        double shapeW = Math.Max(5, widthPx);
                        double shapeH = Math.Max(5, heightPx);
                        double strokeS = Math.Max(1.0, elem.LineWidth);
                        var shapePath = new System.Windows.Shapes.Path
                        {
                            Width = shapeW,
                            Height = shapeH,
                            ClipToBounds = false,
                            StrokeLineJoin = PenLineJoin.Round,
                            Data = ShapeGeometryHelper.CreateShapeGeometry(elem.ShapeType, shapeW, shapeH, strokeS),
                            Stroke = isSelected ? Brushes.Blue : Brushes.Black,
                            StrokeThickness = strokeS,
                            Fill = elem.IsFilled ? Brushes.Black : Brushes.Transparent, // 채우기 없을 때도 Transparent로 지정해 내부 클릭/드래그 가능
                            Cursor = Cursors.SizeAll,
                            Tag = elem
                        };
                        if (elem.Rotation != 0)
                        {
                            shapePath.RenderTransformOrigin = new Point(0.5, 0.5);
                            shapePath.RenderTransform = new RotateTransform(elem.Rotation);
                        }
                        Canvas.SetLeft(shapePath, leftPx);
                        Canvas.SetTop(shapePath, topPx);
                        SetCanvasElementZIndex(shapePath, elem);
                        targetCanvas.Children.Add(shapePath);
                        break;

                    case ElementType.IMAGE:
                        var imgBorder = new Border
                        {
                            Width = Math.Max(15, widthPx),
                            Height = Math.Max(15, heightPx),
                            Background = isSelected ? new SolidColorBrush(Color.FromArgb(40, 37, 99, 235)) : new SolidColorBrush(Color.FromArgb(10, 0, 0, 0)),
                            BorderBrush = isSelected ? Brushes.Blue : Brushes.LightGray,
                            BorderThickness = new Thickness(isSelected ? 2 : 1),
                            Cursor = Cursors.SizeAll,
                            Tag = elem
                        };
                        if (elem.Rotation != 0)
                        {
                            imgBorder.RenderTransformOrigin = new Point(0.5, 0.5);
                            imgBorder.RenderTransform = new RotateTransform(elem.Rotation);
                        }
                        try
                        {
                            if (!string.IsNullOrEmpty(elem.Content) && System.IO.File.Exists(elem.Content))
                            {
                                var bmp = GetCachedImageSource(elem.Content);
                                if (bmp != null)
                                {
                                    var imgCtrl = new Image { Source = bmp, Stretch = Stretch.Fill };
                                    imgBorder.Child = imgCtrl;
                                }
                            }
                            else
                            {
                                var fallbackText = new TextBlock
                                {
                                    Text = "🖼️ 이미지",
                                    Foreground = Brushes.Gray,
                                    HorizontalAlignment = HorizontalAlignment.Center,
                                    VerticalAlignment = VerticalAlignment.Center,
                                    FontSize = 11
                                };
                                imgBorder.Child = fallbackText;
                            }
                        }
                        catch
                        {
                            // fallback
                        }
                        Canvas.SetLeft(imgBorder, leftPx);
                        Canvas.SetTop(imgBorder, topPx);
                        SetCanvasElementZIndex(imgBorder, elem);
                        targetCanvas.Children.Add(imgBorder);
                        break;

                    case ElementType.TABLE:
                        AddWysiwygTableItem(targetCanvas, elem);
                        break;

                    case ElementType.TEXT:
                    case ElementType.DATE_TIME:
                    case ElementType.BARCODE:
                    case ElementType.QR_CODE:
                        string effectiveContent = ViewModel != null ? ViewModel.GetElementEffectiveContent(elem) : elem.Content;
                        AddWysiwygItem(targetCanvas, -100 - elem.InputOrder, effectiveContent, elem.HeaderName, elem.IsPriceFormat, elem.IncludeHeaderOnLabel, elem.Type == ElementType.BARCODE || elem.Type == ElementType.QR_CODE, elem.BarcodeType, elem.ShowBarcodeText, (int)Math.Round(elem.FontSize), elem.X, elem.Y, elem.Width, elem.Height, elem.Alignment, elem.FontName, elem.IsBold, elem.IsItalic, 0, elem);
                        break;
                }
            }
        }

        private void AddWysiwygTableItem(Canvas targetCanvas, TemplateElement elem)
        {
            if (elem == null || targetCanvas == null) return;
            elem.EnsureTableData();

            int rows = Math.Max(1, elem.Rows);
            int cols = Math.Max(1, elem.Columns);
            double widthPx = Math.Max(20, elem.Width * MM_TO_PX);
            double heightPx = Math.Max(15, elem.Height * MM_TO_PX);
            double leftPx = elem.X * MM_TO_PX;
            double topPx = elem.Y * MM_TO_PX;
            double outerStrokeW = Math.Max(0.5, elem.LineWidth);
            string outerStyle = string.IsNullOrWhiteSpace(elem.LineStyle) ? "SOLID" : elem.LineStyle.ToUpperInvariant();
            double innerStrokeW = Math.Max(0.5, elem.TableInnerLineWidth ?? elem.LineWidth);
            string innerStyle = string.IsNullOrWhiteSpace(elem.TableInnerLineStyle) ? "SOLID" : elem.TableInnerLineStyle.ToUpperInvariant();
            bool isSelected = (ViewModel != null && ViewModel.SelectedElement == elem);

            var outerBorder = new Border
            {
                Width = widthPx,
                Height = heightPx,
                BorderBrush = isSelected ? Brushes.Blue : Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Background = Brushes.White,
                Cursor = Cursors.SizeAll,
                Tag = elem,
                ClipToBounds = true
            };

            if (elem.Rotation != 0)
            {
                outerBorder.RenderTransformOrigin = new Point(0.5, 0.5);
                outerBorder.RenderTransform = new RotateTransform(elem.Rotation);
            }

            var wrapper = new Grid();
            var grid = new Grid();

            double[] colWeights = elem.ColumnWidths;
            for (int c = 0; c < cols; c++)
            {
                double weight = (colWeights != null && colWeights.Length == cols && colWeights[c] > 0) ? colWeights[c] : 1.0;
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weight, GridUnitType.Star) });
            }

            double[] rowWeights = elem.RowHeights;
            for (int r = 0; r < rows; r++)
            {
                double weight = (rowWeights != null && rowWeights.Length == rows && rowWeights[r] > 0) ? rowWeights[r] : 1.0;
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(weight, GridUnitType.Star) });
            }

            for (int r = 0; r < rows; r++)
            {
                bool isHeader = (r == 0);
                for (int c = 0; c < cols; c++)
                {
                    var cellBorder = new Border
                    {
                        BorderThickness = new Thickness(0),
                        Background = (isHeader && elem.IsFilled) ? new SolidColorBrush(Color.FromRgb(226, 232, 240)) : Brushes.Transparent,
                        ClipToBounds = true
                    };
                    Grid.SetRow(cellBorder, r);
                    Grid.SetColumn(cellBorder, c);

                    string cellText = (ViewModel != null)
                        ? ViewModel.GetTableCellEffectiveContent(elem, r, c)
                        : ((elem.TableData != null && r < elem.TableData.Length && c < elem.TableData[r].Length) ? elem.TableData[r][c] : "");

                    var style = elem.GetCellResolvedStyle(r, c);
                    string cellFontName = string.IsNullOrWhiteSpace(style.FontName) ? (string.IsNullOrWhiteSpace(elem.FontName) ? "맑은 고딕" : elem.FontName) : style.FontName;
                    double cellFontSizePt = style.FontSize > 0 ? style.FontSize : 9.0;
                    double cellFontSizePx = cellFontSizePt * 1.35;

                    if (Math.Abs(elem.LetterSpacing) > 0.001 && !string.IsNullOrEmpty(cellText))
                    {
                        cellBorder.Child = new SpacedTextElement
                        {
                            Text = cellText,
                            FontName = cellFontName,
                            FontSizePt = cellFontSizePt,
                            IsBold = style.IsBold,
                            IsItalic = elem.IsItalic,
                            IsUnderline = elem.IsUnderline,
                            Foreground = Brushes.Black,
                            Alignment = style.Alignment ?? "CENTER",
                            FontScaleX = elem.FontScaleX,
                            LineSpacing = elem.LineSpacing,
                            LetterSpacing = elem.LetterSpacing,
                            CellPaddingMm = Math.Max(0.5, elem.CellPadding),
                            UseActualWidthAsFixed = true,
                            HorizontalAlignment = HorizontalAlignment.Stretch,
                            VerticalAlignment = VerticalAlignment.Stretch
                        };
                    }
                    else
                    {
                        double cellPadX = Math.Max(2.0, elem.CellPadding * MM_TO_PX);
                        var tb = new TextBlock
                        {
                            Text = cellText ?? "",
                            FontFamily = new FontFamily(cellFontName),
                            FontSize = cellFontSizePx,
                            FontWeight = style.IsBold ? FontWeights.Bold : FontWeights.Normal,
                            FontStyle = elem.IsItalic ? FontStyles.Italic : FontStyles.Normal,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(cellPadX, 0, cellPadX, 0),
                            Padding = new Thickness(0),
                            TextWrapping = TextWrapping.Wrap,
                            TextTrimming = TextTrimming.None
                        };

                        if (elem.IsUnderline)
                        {
                            tb.TextDecorations = TextDecorations.Underline;
                        }

                        switch ((style.Alignment ?? "CENTER").ToUpperInvariant())
                        {
                            case "LEFT":
                                tb.HorizontalAlignment = HorizontalAlignment.Left;
                                tb.TextAlignment = TextAlignment.Left;
                                break;
                            case "RIGHT":
                                tb.HorizontalAlignment = HorizontalAlignment.Right;
                                tb.TextAlignment = TextAlignment.Right;
                                break;
                            default:
                                tb.HorizontalAlignment = HorizontalAlignment.Center;
                                tb.TextAlignment = TextAlignment.Center;
                                break;
                        }

                        cellBorder.Child = tb;
                    }
                    grid.Children.Add(cellBorder);
                }
            }

            var linesOverlay = new Canvas
            {
                Width = widthPx,
                Height = heightPx,
                IsHitTestVisible = false
            };

            // 내부 선 그리기 (세로선 / 가로선) - 외곽선 밖으로 삐져나오지 않도록 외곽선 두께 절반만큼 안쪽으로 제한
            double lineInset = (outerStyle != "NONE" && outerStrokeW > 0) ? (outerStrokeW / 2.0) : 0.0;
            if (innerStyle != "NONE" && innerStrokeW > 0)
            {
                var innerDash = ShapeGeometryHelper.GetStrokeDashArray(innerStyle);
                double[] colRatios = GetTableColumnRatios(elem);
                double curX = 0;
                double yStart = lineInset;
                double yEnd = Math.Max(lineInset, heightPx - lineInset);
                for (int c = 1; c < cols; c++)
                {
                    curX += colRatios[c - 1] * widthPx;
                    linesOverlay.Children.Add(new Line
                    {
                        X1 = curX, Y1 = yStart,
                        X2 = curX, Y2 = yEnd,
                        Stroke = Brushes.Black,
                        StrokeThickness = innerStrokeW,
                        StrokeDashArray = innerDash != null ? innerDash.Clone() : null
                    });
                }

                double[] rowRatios = GetTableRowRatios(elem);
                double curY = 0;
                double xStart = lineInset;
                double xEnd = Math.Max(lineInset, widthPx - lineInset);
                for (int r = 1; r < rows; r++)
                {
                    curY += rowRatios[r - 1] * heightPx;
                    linesOverlay.Children.Add(new Line
                    {
                        X1 = xStart, Y1 = curY,
                        X2 = xEnd, Y2 = curY,
                        Stroke = Brushes.Black,
                        StrokeThickness = innerStrokeW,
                        StrokeDashArray = innerDash != null ? innerDash.Clone() : null
                    });
                }
            }

            // 외곽 테두리 그리기 (WPF Rectangle.Stroke는 Width/Height 경계 안쪽으로 그려지므로 (0,0) 기준 전체 크기 사용)
            if (outerStyle != "NONE" && outerStrokeW > 0)
            {
                var outerDash = ShapeGeometryHelper.GetStrokeDashArray(outerStyle);
                var outerRect = new Rectangle
                {
                    Width = Math.Max(1.0, widthPx),
                    Height = Math.Max(1.0, heightPx),
                    Stroke = isSelected ? Brushes.Blue : Brushes.Black,
                    StrokeThickness = outerStrokeW,
                    StrokeDashArray = outerDash != null ? outerDash.Clone() : null,
                    Fill = null
                };
                Canvas.SetLeft(outerRect, 0);
                Canvas.SetTop(outerRect, 0);
                linesOverlay.Children.Add(outerRect);
            }

            wrapper.Children.Add(grid);
            wrapper.Children.Add(linesOverlay);
            outerBorder.Child = wrapper;
            Canvas.SetLeft(outerBorder, leftPx);
            Canvas.SetTop(outerBorder, topPx);
            SetCanvasElementZIndex(outerBorder, elem);
            targetCanvas.Children.Add(outerBorder);
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, System.Windows.Media.Imaging.BitmapSource> _imageFileCache
            = new System.Collections.Concurrent.ConcurrentDictionary<string, System.Windows.Media.Imaging.BitmapSource>(StringComparer.OrdinalIgnoreCase);

        private static System.Windows.Media.Imaging.BitmapSource GetCachedImageSource(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !System.IO.File.Exists(filePath)) return null;
            try
            {
                long ticks = System.IO.File.GetLastWriteTimeUtc(filePath).Ticks;
                string key = $"{filePath}_{ticks}";
                if (_imageFileCache.TryGetValue(key, out var cached)) return cached;

                var bmp = ImageFormatHelper.LoadBitmapSource(filePath, 1200);
                if (bmp == null) return null;

                if (_imageFileCache.Count > 30) _imageFileCache.Clear();
                _imageFileCache[key] = bmp;
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Typeface> _typefaceCache
            = new System.Collections.Concurrent.ConcurrentDictionary<string, Typeface>();

        private struct CachedTextMeasurement
        {
            public double WidthPx;
            public double HeightPx;
            public Thickness Padding;
            public bool IsWrapped;
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, CachedTextMeasurement> _textMeasureCache
            = new System.Collections.Concurrent.ConcurrentDictionary<string, CachedTextMeasurement>();

        private static Typeface GetCachedTypeface(string family, FontStyle style, FontWeight weight)
        {
            string key = $"{family}_{style}_{weight}";
            if (!_typefaceCache.TryGetValue(key, out var tf))
            {
                tf = new Typeface(new FontFamily(family), style, weight, FontStretches.Normal);
                _typefaceCache[key] = tf;
            }
            return tf;
        }

        private void MeasureTextDimensions(TemplateElement elem, double requestedWidthMm, out double finalWidthPx, out double finalHeightPx, out Thickness padding, out bool isWrapped)
        {
            if (elem == null)
            {
                finalWidthPx = 40.0;
                finalHeightPx = 20.0;
                padding = new Thickness(6, 4, 6, 4);
                isWrapped = false;
                return;
            }

            string textToMeasure = ViewModel != null ? ViewModel.GetElementEffectiveContent(elem) : elem.Content;
            if (string.IsNullOrEmpty(textToMeasure))
            {
                if (elem.Type == ElementType.TEXT)
                {
                    textToMeasure = (elem.IncludeHeaderOnLabel && !string.IsNullOrEmpty(elem.HeaderName))
                        ? $"{elem.HeaderName}: "
                        : "";
                }
                else
                {
                    var locPh = BarcodePrint.Services.LocalizationService.Instance;
                    textToMeasure = !string.IsNullOrEmpty(elem.HeaderName) ? $"[{elem.HeaderName}]" : locPh["UI_b2b2efa7"];
                }
            }
            else if (elem.IncludeHeaderOnLabel && !string.IsNullOrEmpty(elem.HeaderName))
            {
                textToMeasure = $"{elem.HeaderName}: {textToMeasure}";
            }
            if (elem.IsPriceFormat && !string.IsNullOrEmpty(textToMeasure))
            {
                textToMeasure = PriceFormatHelper.FormatPrice(textToMeasure, true);
            }
            if (elem.Type == ElementType.DATE_TIME)
            {
                textToMeasure = $"🕒 {textToMeasure}";
            }
            if (elem.IsVertical && !string.IsNullOrEmpty(textToMeasure))
            {
                textToMeasure = MainViewModel.ConvertToVerticalText(textToMeasure);
            }

            string family = string.IsNullOrWhiteSpace(elem.FontName) ? "맑은 고딕" : elem.FontName;
            var style = elem.IsItalic ? FontStyles.Italic : FontStyles.Normal;
            var weight = elem.IsBold ? FontWeights.Bold : FontWeights.Normal;
            double fontSizePx = (elem.FontSize > 0 ? elem.FontSize : 10.0) * 1.35;
            double scaleX = (elem.FontScaleX > 0) ? elem.FontScaleX : 1.0;
            double lineSpacing = (elem.LineSpacing > 0) ? elem.LineSpacing : 1.0;
            double letterSpacing = elem.LetterSpacing;

            string measureCacheKey = $"{textToMeasure}|{family}|{elem.IsBold}|{elem.IsItalic}|{fontSizePx:F2}|{scaleX:F2}|{lineSpacing:F2}|{letterSpacing:F3}|{requestedWidthMm:F1}";
            if (_textMeasureCache.TryGetValue(measureCacheKey, out var cachedMeas))
            {
                finalWidthPx = cachedMeas.WidthPx;
                finalHeightPx = cachedMeas.HeightPx;
                padding = cachedMeas.Padding;
                isWrapped = cachedMeas.IsWrapped;
                return;
            }

            // 인쇄(DrawTextOnDc)와 100% 1:1 좌표 일치를 위해 텍스트 여백(Padding)을 0으로 통일
            double padX = 0;
            double padY = 0;
            padding = new Thickness(0);

            var typeface = GetCachedTypeface(family, style, weight);

            if (string.IsNullOrEmpty(textToMeasure))
            {
                var ftEmpty = new FormattedText(
                    " ",
                    System.Globalization.CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    typeface,
                    Math.Max(1.0, fontSizePx),
                    Brushes.Black,
                    1.0);
                double emptyMinCharWPx = ((fontSizePx * 1.1) * scaleX) + (padX * 2);
                isWrapped = false;
                finalWidthPx = (requestedWidthMm > 0) ? Math.Max(emptyMinCharWPx, requestedWidthMm * MM_TO_PX) : Math.Max(emptyMinCharWPx, 24.0);
                finalHeightPx = (ftEmpty.Height * lineSpacing) + (padY * 2);

                if (_textMeasureCache.Count > 500) _textMeasureCache.Clear();
                _textMeasureCache[measureCacheKey] = new CachedTextMeasurement
                {
                    WidthPx = finalWidthPx,
                    HeightPx = finalHeightPx,
                    Padding = padding,
                    IsWrapped = isWrapped
                };
                return;
            }

            if (Math.Abs(letterSpacing) > 0.001)
            {
                TextLayoutRenderHelper.MeasureSpacedText(
                    textToMeasure,
                    typeface,
                    fontSizePx,
                    scaleX,
                    lineSpacing,
                    letterSpacing,
                    requestedWidthMm,
                    MM_TO_PX,
                    out finalWidthPx,
                    out finalHeightPx,
                    out isWrapped);

                if (_textMeasureCache.Count > 500) _textMeasureCache.Clear();
                _textMeasureCache[measureCacheKey] = new CachedTextMeasurement
                {
                    WidthPx = finalWidthPx,
                    HeightPx = finalHeightPx,
                    Padding = padding,
                    IsWrapped = isWrapped
                };
                return;
            }

            // 1. 단일행 기준 텍스트 전체 크기 측정
            var ftSingle = new FormattedText(
                textToMeasure,
                System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                typeface,
                Math.Max(1.0, fontSizePx),
                Brushes.Black,
                1.0);

            string[] lines = textToMeasure.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
            int maxChars = 0;
            foreach (var line in lines)
            {
                if (line.Length > maxChars) maxChars = line.Length;
            }
            double extraSpacingPx = Math.Max(0, maxChars - 1) * (fontSizePx * letterSpacing) * scaleX;

            // 최소 1글자 너비 보장 (절대 1글자보다 좁아져서 테두리가 글자를 뚫지 못하도록)
            double minCharWPx = ((fontSizePx * 1.1) * scaleX) + (padX * 2);
            double singleLineTotalWPx = (ftSingle.Width * scaleX) + extraSpacingPx + (padX * 2);

            bool hasExplicitNewline = textToMeasure.Contains("\n") || textToMeasure.Contains("\r");

            if (requestedWidthMm > 0)
            {
                double reqWPx = Math.Max(minCharWPx, requestedWidthMm * MM_TO_PX);

                // 사용자가 요청한 폭이 텍스트 단일행 길이보다 좁거나, 텍스트에 명시적 줄바꿈(Enter)이 포함된 경우
                if (reqWPx < singleLineTotalWPx - 2.0 || hasExplicitNewline)
                {
                    isWrapped = true;
                    double safeFontPx = Math.Max(1.0, fontSizePx);
                    var ftWrap = new FormattedText(
                        textToMeasure,
                        System.Globalization.CultureInfo.CurrentCulture,
                        FlowDirection.LeftToRight,
                        typeface,
                        safeFontPx,
                        Brushes.Black,
                        1.0);
                    ftWrap.MaxTextWidth = Math.Max(10.0, reqWPx - (padX * 2));
                    if (lineSpacing > 0 && Math.Abs(lineSpacing - 1.0) > 0.001)
                    {
                        ftWrap.LineHeight = safeFontPx * lineSpacing;
                    }

                    finalWidthPx = reqWPx;
                    finalHeightPx = ftWrap.Height + (padY * 2);
                }
                else
                {
                    isWrapped = false;
                    finalWidthPx = reqWPx;
                    finalHeightPx = (ftSingle.Height * lineSpacing) + (padY * 2);
                }
            }
            else
            {
                isWrapped = hasExplicitNewline;
                finalWidthPx = singleLineTotalWPx;
                finalHeightPx = (ftSingle.Height * lineSpacing) + (padY * 2);
            }

            if (_textMeasureCache.Count > 500) _textMeasureCache.Clear();
            _textMeasureCache[measureCacheKey] = new CachedTextMeasurement
            {
                WidthPx = finalWidthPx,
                HeightPx = finalHeightPx,
                Padding = padding,
                IsWrapped = isWrapped
            };
        }

        private void GetElementVisualDimensions(TemplateElement elem, out double widthPx, out double heightPx)
        {
            if (elem == null)
            {
                widthPx = 40.0;
                heightPx = 20.0;
                return;
            }

            if (elem.Type == ElementType.TEXT || elem.Type == ElementType.DATE_TIME)
            {
                MeasureTextDimensions(elem, elem.Width, out widthPx, out heightPx, out _, out _);
                double textHMm = Math.Round(heightPx / MM_TO_PX, 1);
                if (elem.Height > textHMm)
                {
                    heightPx = elem.Height * MM_TO_PX;
                }
                else if (Math.Abs(elem.Height - textHMm) > 0.05)
                {
                    elem.Height = textHMm;
                }
            }
            else if (elem.Type == ElementType.TABLE)
            {
                double effW = (elem.Width > 0) ? elem.Width : 50.0;
                double effH = (elem.Height > 0) ? elem.Height : 18.0;
                widthPx = Math.Max(20.0, effW * MM_TO_PX);
                heightPx = Math.Max(15.0, effH * MM_TO_PX);
            }
            else
            {
                double defaultW = (elem.Type == ElementType.QR_CODE) ? 18.0 : (elem.Type == ElementType.BARCODE ? 45.0 : 30.0);
                double defaultH = (elem.Type == ElementType.QR_CODE) ? 18.0 : (elem.Type == ElementType.BARCODE ? 15.0 : 15.0);
                double effW = (elem.Width > 0) ? elem.Width : defaultW;
                double effH = (elem.Height > 0) ? elem.Height : defaultH;
                widthPx = Math.Max(14.0, effW * MM_TO_PX);
                heightPx = Math.Max(10.0, effH * MM_TO_PX);
            }
        }

        private static double[] GetTableColumnRatios(TemplateElement elem)
        {
            int cols = Math.Max(1, elem?.Columns ?? 1);
            double[] ratios = new double[cols];
            if (elem?.ColumnWidths != null && elem.ColumnWidths.Length == cols)
            {
                double sum = 0;
                for (int c = 0; c < cols; c++)
                {
                    ratios[c] = Math.Max(0.02, elem.ColumnWidths[c]);
                    sum += ratios[c];
                }
                if (sum > 0)
                {
                    for (int c = 0; c < cols; c++) ratios[c] /= sum;
                    return ratios;
                }
            }
            for (int c = 0; c < cols; c++) ratios[c] = 1.0 / cols;
            return ratios;
        }

        private static double[] GetTableRowRatios(TemplateElement elem)
        {
            int rows = Math.Max(1, elem?.Rows ?? 1);
            double[] ratios = new double[rows];
            if (elem?.RowHeights != null && elem.RowHeights.Length == rows)
            {
                double sum = 0;
                for (int r = 0; r < rows; r++)
                {
                    ratios[r] = Math.Max(0.02, elem.RowHeights[r]);
                    sum += ratios[r];
                }
                if (sum > 0)
                {
                    for (int r = 0; r < rows; r++) ratios[r] /= sum;
                    return ratios;
                }
            }
            for (int r = 0; r < rows; r++) ratios[r] = 1.0 / rows;
            return ratios;
        }

        private static bool TryHitTestTableInternalLine(TemplateElement elem, double localX, double localY, double widthPx, double heightPx, out bool isColumnLine, out int lineIndex)
        {
            isColumnLine = false;
            lineIndex = -1;
            if (elem == null || elem.Type != ElementType.TABLE) return false;

            const double HIT_TOLERANCE = 6.0;
            const double OUTER_MARGIN = 6.0;

            if (localX < OUTER_MARGIN || localX > widthPx - OUTER_MARGIN ||
                localY < OUTER_MARGIN || localY > heightPx - OUTER_MARGIN)
            {
                return false;
            }

            int cols = Math.Max(1, elem.Columns);
            int rows = Math.Max(1, elem.Rows);

            if (cols > 1)
            {
                double[] colRatios = GetTableColumnRatios(elem);
                double curX = 0;
                for (int c = 1; c < cols; c++)
                {
                    curX += colRatios[c - 1] * widthPx;
                    if (Math.Abs(localX - curX) <= HIT_TOLERANCE)
                    {
                        isColumnLine = true;
                        lineIndex = c;
                        return true;
                    }
                }
            }

            if (rows > 1)
            {
                double[] rowRatios = GetTableRowRatios(elem);
                double curY = 0;
                for (int r = 1; r < rows; r++)
                {
                    curY += rowRatios[r - 1] * heightPx;
                    if (Math.Abs(localY - curY) <= HIT_TOLERANCE)
                    {
                        isColumnLine = false;
                        lineIndex = r;
                        return true;
                    }
                }
            }

            return false;
        }

        private void AddWysiwygItem(Canvas targetCanvas, int index, string rawText, string headerName, bool isPrice, bool isIncludeHeader, bool isBarcode, string barcodeType, bool showBarcodeText, int size, double xMm, double yMm, double widthMm = 0, double heightMm = 0, string align = "CENTER", string fontName = "맑은 고딕", bool isBold = true, bool isItalic = false, double cellPaddingMm = 0, TemplateElement elem = null)
        {
            double left = xMm * MM_TO_PX;
            double top = yMm * MM_TO_PX;

            string displayVal = (isPrice && !string.IsNullOrEmpty(rawText)) ? PriceFormatHelper.FormatPrice(rawText, true) : (rawText ?? "");
            if (string.IsNullOrEmpty(displayVal))
            {
                if (isBarcode || index == 99 || index == 101)
                {
                    displayVal = $"[{headerName}]";
                }
                else if (isIncludeHeader && !string.IsNullOrEmpty(headerName) && index >= 0)
                {
                    displayVal = $"{headerName}: ";
                }
                else
                {
                    displayVal = "";
                }
            }
            else if (isIncludeHeader && !isBarcode && index >= 0 && index != 99 && index != 101)
            {
                displayVal = $"{headerName}: {displayVal}";
            }

            string renderedText = (index == 99) ? $"🕒 {displayVal}" : ((index == 101) ? $"🔢 {displayVal}" : displayVal);
            if (elem != null && elem.IsVertical)
            {
                renderedText = MainViewModel.ConvertToVerticalText(renderedText);
            }
            bool isSelected = _selectedItemIndices.Contains(index) || (_selectedItemIndex == index) || 
                              (elem != null && ViewModel != null && (ViewModel.SelectedElements.Contains(elem) || ViewModel.SelectedElement == elem));

            // 선택 오버레이(DrawSelectionOverlay)가 렌더링될 대상인지 확인하여 테두리 2중 생성 원천 방지
            bool hasSelectionOverlay = (ViewModel != null && (
                                       (ViewModel.SelectedElement != null && (ViewModel.SelectedElement == elem || (elem != null && ViewModel.SelectedElement.Id == elem.Id))) ||
                                       (elem != null && ViewModel.SelectedElements.Contains(elem))));

            double itemWPx;
            double itemHPx;
            Thickness itemPadding;
            bool isWrapped = false;

            if (elem != null && (elem.Type == ElementType.TEXT || elem.Type == ElementType.DATE_TIME))
            {
                MeasureTextDimensions(elem, elem.Width, out itemWPx, out itemHPx, out itemPadding, out isWrapped);
                double textHMm = Math.Round(itemHPx / MM_TO_PX, 1);
                if (elem.Height > textHMm)
                {
                    itemHPx = elem.Height * MM_TO_PX;
                }
                else
                {
                    elem.Height = textHMm;
                }
            }
            else if (isBarcode)
            {
                bool isQr = (barcodeType != null && barcodeType.ToUpper().Contains("QR")) || (elem != null && elem.Type == ElementType.QR_CODE);
                double defaultW = isQr ? 18.0 : 45.0;
                double defaultH = isQr ? 18.0 : 15.0;

                double effW = (widthMm > 0) ? widthMm : (elem != null && elem.Width > 0 ? elem.Width : defaultW);
                double effH = (heightMm > 0) ? heightMm : (elem != null && elem.Height > 0 ? elem.Height : defaultH);

                itemWPx = Math.Max(20.0, effW * MM_TO_PX);
                itemHPx = Math.Max(12.0, effH * MM_TO_PX);
                itemPadding = cellPaddingMm > 0 ? new Thickness(cellPaddingMm * MM_TO_PX) : new Thickness(0);
            }
            else
            {
                double effectiveFontSizePt = (elem != null && elem.FontSize > 0) ? elem.FontSize : size;
                double exactTextWMm = (ViewModel != null) 
                    ? ViewModel.CalculateExactTextWidthMm(renderedText, fontName, (int)Math.Round(effectiveFontSizePt), isBold, isItalic)
                    : 20.0;
                double effectiveItemWMm = (widthMm > 0) ? widthMm : exactTextWMm;
                itemWPx = Math.Max(12.0, effectiveItemWMm * MM_TO_PX);
                itemHPx = (heightMm > 0) ? heightMm * MM_TO_PX : (elem != null && elem.Height > 0 ? elem.Height * MM_TO_PX : 24.0);
                itemPadding = cellPaddingMm > 0 ? new Thickness(cellPaddingMm * MM_TO_PX) : new Thickness(0);
            }

            var containerBg = Brushes.Transparent;
            if (elem != null && elem.IsInverse)
            {
                containerBg = Brushes.Black;
            }
            else if (isSelected && !hasSelectionOverlay)
            {
                containerBg = new SolidColorBrush(Color.FromArgb(60, 37, 99, 235));
            }

            var container = new Border
            {
                Background = containerBg,
                BorderBrush = (isSelected && !hasSelectionOverlay) ? new SolidColorBrush(Color.FromRgb(37, 99, 235)) : Brushes.Transparent,
                BorderThickness = new Thickness((isSelected && !hasSelectionOverlay) ? 2.0 : 0.0),
                CornerRadius = new CornerRadius(2),
                Padding = itemPadding,
                Cursor = (index >= 0 || index == 100 || index == 101 || index <= -1 || elem != null) ? Cursors.SizeAll : Cursors.Arrow,
                Tag = (elem != null) ? (object)elem : index,
                Width = itemWPx,
                Height = itemHPx
            };

            if (isBarcode)
            {
                string textPos = (elem != null && !string.IsNullOrEmpty(elem.BarcodeTextPosition))
                    ? elem.BarcodeTextPosition
                    : (showBarcodeText ? "BELOW" : "NONE");

                var barcodeVisual = BarcodeVisualHelper.CreateBarcodeVisual(
                    displayVal, 
                    barcodeType, 
                    size, 
                    isSelected, 
                    showBarcodeText, 
                    itemWPx, 
                    itemHPx,
                    textPos,
                    elem?.BarcodeTextFontSize ?? 0.0);
                container.Child = barcodeVisual;
            }
            else
            {
                var textAlignment = TextAlignment.Left;
                if (align == "CENTER") textAlignment = TextAlignment.Center;
                else if (align == "RIGHT") textAlignment = TextAlignment.Right;

                double effectiveFontSizePt = (elem != null && elem.FontSize > 0) ? elem.FontSize : size;
                double scaleX = (elem != null && elem.FontScaleX > 0) ? elem.FontScaleX : 1.0;
                double lineSpacing = (elem != null && elem.LineSpacing > 0) ? elem.LineSpacing : 1.0;
                double letterSpacing = (elem != null) ? elem.LetterSpacing : 0.0;

                var textFg = (elem != null && elem.IsInverse)
                    ? Brushes.White
                    : ((index == 99) ? Brushes.DarkBlue : ((index == 101) ? Brushes.DarkGreen : Brushes.Black));

                if (Math.Abs(letterSpacing) > 0.001 && !string.IsNullOrEmpty(renderedText))
                {
                    double fixedWMm = (elem != null && elem.Width > 0) ? elem.Width : widthMm;
                    var spacedVisual = new SpacedTextElement
                    {
                        Text = renderedText,
                        FontName = string.IsNullOrWhiteSpace(fontName) ? "맑은 고딕" : fontName,
                        FontSizePt = effectiveFontSizePt,
                        IsBold = isBold,
                        IsItalic = isItalic,
                        IsUnderline = (elem != null && elem.IsUnderline),
                        Foreground = textFg,
                        Alignment = align,
                        FontScaleX = scaleX,
                        LineSpacing = lineSpacing,
                        LetterSpacing = letterSpacing,
                        CellPaddingMm = cellPaddingMm,
                        FixedWidthMm = fixedWMm,
                        UseActualWidthAsFixed = false,
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        VerticalAlignment = VerticalAlignment.Stretch
                    };
                    container.Child = spacedVisual;
                }
                else
                {
                    var textBlock = new TextBlock
                    {
                        FontFamily = new FontFamily(string.IsNullOrWhiteSpace(fontName) ? "맑은 고딕" : fontName),
                        FontSize = effectiveFontSizePt * 1.35,
                        Foreground = textFg,
                        FontWeight = isBold ? FontWeights.Bold : FontWeights.Normal,
                        FontStyle = isItalic ? FontStyles.Italic : FontStyles.Normal,
                        TextDecorations = (elem != null && elem.IsUnderline) ? TextDecorations.Underline : null,
                        TextAlignment = textAlignment,
                        TextWrapping = isWrapped ? TextWrapping.Wrap : TextWrapping.NoWrap,
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        VerticalAlignment = VerticalAlignment.Center,
                        IsHitTestVisible = false
                    };

                    if (Math.Abs(lineSpacing - 1.0) > 0.001)
                    {
                        textBlock.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                        textBlock.LineHeight = effectiveFontSizePt * 1.35 * lineSpacing;
                    }

                    if (Math.Abs(scaleX - 1.0) > 0.001)
                    {
                        textBlock.LayoutTransform = new ScaleTransform(scaleX, 1.0);
                    }

                    textBlock.Text = renderedText;
                    container.Child = textBlock;
                }
            }

            if (elem != null && (elem.IsMirrored || elem.Rotation != 0))
            {
                var transformGroup = new TransformGroup();
                if (elem.IsMirrored)
                {
                    transformGroup.Children.Add(new ScaleTransform(-1.0, 1.0));
                }
                if (elem.Rotation != 0)
                {
                    transformGroup.Children.Add(new RotateTransform(elem.Rotation));
                }
                container.RenderTransformOrigin = new Point(0.5, 0.5);
                container.RenderTransform = transformGroup;
            }

            Canvas.SetLeft(container, left);
            Canvas.SetTop(container, top);
            SetCanvasElementZIndex(container, elem);

            targetCanvas.Children.Add(container);

            // 선택된 아이템 우측 크기 조절 핸들 추가 (바코드/QR코드 및 텍스트 모두 지원)
            bool canResizeWidth = isSelected && ViewModel != null && 
                                  ((index == 99 || index == 101) || (index >= 0 && index < 8 && (!ViewModel.IsTableBorderEnabled || isBarcode))) &&
                                  !hasSelectionOverlay;

            if (canResizeWidth)
            {
                int colNum = (index == 99 || index == 101) ? index : index + 1;
                string handleToolTip = (index == 99) 
                    ? "드래그: 날짜/시간 박스 너비 조절" 
                    : ((index == 101) ? "드래그: 순번 박스 너비 조절" : (isBarcode ? $"드래그: {colNum}열 바코드/QR 너비 조절" : $"드래그: {colNum}열 박스 너비(자동 줄바꿈 폭) 조절"));
                
                var resizeHandle = new Border
                {
                    Width = 8,
                    Height = 20,
                    Background = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                    BorderBrush = Brushes.White,
                    BorderThickness = new Thickness(1.2),
                    CornerRadius = new CornerRadius(3),
                    Cursor = Cursors.SizeWE,
                    Tag = $"RESIZE_ITEM_WIDTH_{colNum}",
                    ToolTip = handleToolTip
                };

                // 박스 우측 테두리에 완벽 밀착
                Canvas.SetLeft(resizeHandle, left + itemWPx - 4);
                double handleTop = top + Math.Max(0, (itemHPx / 2.0) - 10);
                Canvas.SetTop(resizeHandle, handleTop);
                Panel.SetZIndex(resizeHandle, 100);
                targetCanvas.Children.Add(resizeHandle);
            }
        }

        #region Selection Overlay & Transform Handles (회전 핸들 & 8방향 리사이즈 핸들)

        private void DrawSelectionOverlay(Canvas targetCanvas, TemplateElement elem, bool showHandles = true)
        {
            if (targetCanvas == null || elem == null) return;

            double leftPx = elem.X * MM_TO_PX;
            double topPx = elem.Y * MM_TO_PX;
            double widthPx;
            double heightPx;
            GetElementVisualDimensions(elem, out widthPx, out heightPx);

            // 1. 선(LINE) 요소 전용 조작 오버레이 (시작점 / 끝점 원형 핸들)
            if (elem.Type == ElementType.LINE)
            {
                var lineOverlay = new Canvas
                {
                    Width = widthPx,
                    Height = Math.Max(16.0, elem.LineWidth + 12),
                    IsHitTestVisible = true,
                    Tag = elem
                };
                Canvas.SetLeft(lineOverlay, leftPx);
                Canvas.SetTop(lineOverlay, topPx);
                Panel.SetZIndex(lineOverlay, 1000);

                if (elem.Rotation != 0)
                {
                    lineOverlay.RenderTransformOrigin = new Point(0, 0.5); // 시작점 기준 회전
                    lineOverlay.RenderTransform = new RotateTransform(elem.Rotation);
                }

                if (!showHandles)
                {
                    // 다중 선택 시 보조 요소: 테두리 윤곽만 표시
                    var selLine = new Line
                    {
                        X1 = 0,
                        Y1 = lineOverlay.Height / 2.0,
                        X2 = widthPx,
                        Y2 = lineOverlay.Height / 2.0,
                        Stroke = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                        StrokeThickness = 2.0,
                        StrokeDashArray = new DoubleCollection { 3, 2 },
                        IsHitTestVisible = false
                    };
                    lineOverlay.Children.Add(selLine);
                    targetCanvas.Children.Add(lineOverlay);
                    return;
                }

                double zoom = Math.Max(0.5, ViewModel?.ZoomRatio ?? 1.0);
                double lineHRadius = Math.Max(0.9, Math.Min(2.0, 2.0 / zoom));
                double centerY = lineOverlay.Height / 2.0;

                // 시작점 핸들 (Cross Cursor, 줌 보정 슬림 원형 핸들)
                var hStart = CreateCircleHandle("HANDLE_LINE_START", Cursors.Cross, "선 시작점 드래그: 위치 및 길이 조절");
                Canvas.SetLeft(hStart, -lineHRadius);
                Canvas.SetTop(hStart, centerY - lineHRadius);
                lineOverlay.Children.Add(hStart);

                // 끝점 핸들 (Cross Cursor, 줌 보정 슬림 원형 핸들)
                var hEnd = CreateCircleHandle("HANDLE_LINE_END", Cursors.Cross, "선 끝점 드래그: 길이 및 회전각도 조절");
                Canvas.SetLeft(hEnd, widthPx - lineHRadius);
                Canvas.SetTop(hEnd, centerY - lineHRadius);
                lineOverlay.Children.Add(hEnd);

                targetCanvas.Children.Add(lineOverlay);
                return;
            }

            // 2. 일반 요소 (텍스트, 바코드, QR코드, 도형, 이미지) 통합 변형 오버레이
            var overlay = new Canvas
            {
                Width = widthPx,
                Height = heightPx,
                IsHitTestVisible = true,
                Tag = elem
            };
            Canvas.SetLeft(overlay, leftPx);
            Canvas.SetTop(overlay, topPx);
            Panel.SetZIndex(overlay, 1000);

            if (elem.Rotation != 0)
            {
                overlay.RenderTransformOrigin = new Point(0.5, 0.5);
                overlay.RenderTransform = new RotateTransform(elem.Rotation);
            }

            // [A] 선택 외곽 테두리 (줌 배율 보정으로 확대 시에도 항상 가늘고 선명한 선 유지)
            double zoomScale = Math.Max(0.5, ViewModel?.ZoomRatio ?? 1.0);
            double boxStrokeThick = Math.Max(0.35, (showHandles ? 0.9 : 0.7) / zoomScale);
            var borderRect = new Rectangle
            {
                Width = widthPx,
                Height = heightPx,
                Stroke = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                StrokeThickness = boxStrokeThick,
                StrokeDashArray = showHandles ? null : new DoubleCollection { 3, 2 },
                RadiusX = 1.5,
                RadiusY = 1.5,
                Fill = Brushes.Transparent, // 텍스트 가림 방지
                IsHitTestVisible = false
            };
            overlay.Children.Add(borderRect);

            if (!showHandles)
            {
                targetCanvas.Children.Add(overlay);
                return;
            }

            // [B] 상단 회전 핸들 (연결선 + ↻ 원형 버튼, 줌 보정 슬림 크기)
            double rotDist = Math.Max(7.0, Math.Min(15.0, 15.0 / zoomScale));
            double rotBtnSize = Math.Max(5.5, Math.Min(12.0, 12.0 / zoomScale));
            double rotHalf = rotBtnSize / 2.0;
            var rotLine = new Line
            {
                X1 = widthPx / 2.0,
                Y1 = 0,
                X2 = widthPx / 2.0,
                Y2 = -rotDist,
                Stroke = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                StrokeThickness = boxStrokeThick,
                IsHitTestVisible = false
            };
            overlay.Children.Add(rotLine);

            var rotBtn = new Border
            {
                Width = rotBtnSize,
                Height = rotBtnSize,
                CornerRadius = new CornerRadius(rotHalf),
                Background = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(Math.Max(0.4, 0.9 / zoomScale)),
                Cursor = Cursors.Hand,
                Tag = "HANDLE_ROTATE",
                ToolTip = $"회전 핸들: 마우스 드래그로 회전 방향 조절 (현재: {elem.Rotation}°)"
            };
            var rotIcon = new TextBlock
            {
                Text = "↻",
                FontSize = Math.Max(3.5, Math.Min(7.5, 7.5 / zoomScale)),
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -0.5, 0, 0)
            };
            rotBtn.Child = rotIcon;
            Canvas.SetLeft(rotBtn, (widthPx / 2.0) - rotHalf);
            Canvas.SetTop(rotBtn, -rotDist - rotHalf);
            overlay.Children.Add(rotBtn);

            // [C] 4개 테두리선(상, 하, 좌, 우) 직접 드래그 리사이즈 감지 영역 (작은 요소 내부 이동 영역 보호를 위해 안쪽 침범 제한)
            double circleDiam = Math.Max(1.8, Math.Min(4.0, 4.0 / zoomScale));
            double hR = circleDiam / 2.0; // 줌 보정 포인트 반경 (가늘고 정교한 크기)
            double outStrip = 6.0;
            double inStripX = Math.Min(4.0, widthPx * 0.18);
            double inStripY = Math.Min(4.0, heightPx * 0.18);

            // [C-0] 표(ElementType.TABLE) 내부 열/행 구분선 드래그 리사이즈 영역
            if (elem.Type == ElementType.TABLE)
            {
                int cols = Math.Max(1, elem.Columns);
                int rows = Math.Max(1, elem.Rows);
                double innerThick = 10.0;
                double halfInner = innerThick / 2.0;

                if (cols > 1)
                {
                    double[] colRatios = GetTableColumnRatios(elem);
                    double curX = 0;
                    for (int c = 1; c < cols; c++)
                    {
                        curX += colRatios[c - 1] * widthPx;
                        AddResizeEdgeStrip(
                            overlay,
                            curX - halfInner,
                            hR,
                            innerThick,
                            Math.Max(1.0, heightPx - 2 * hR),
                            $"HANDLE_TABLE_COL_{c}",
                            GetRotatedCursor(Cursors.SizeWE, elem.Rotation),
                            $"세로선 드래그: {c}열 / {c + 1}열 내부 간격(너비) 조절");
                    }
                }

                if (rows > 1)
                {
                    double[] rowRatios = GetTableRowRatios(elem);
                    double curY = 0;
                    for (int r = 1; r < rows; r++)
                    {
                        curY += rowRatios[r - 1] * heightPx;
                        AddResizeEdgeStrip(
                            overlay,
                            hR,
                            curY - halfInner,
                            Math.Max(1.0, widthPx - 2 * hR),
                            innerThick,
                            $"HANDLE_TABLE_ROW_{r}",
                            GetRotatedCursor(Cursors.SizeNS, elem.Rotation),
                            $"가로선 드래그: {r}행 / {r + 1}행 내부 간격(높이) 조절");
                    }
                }
            }

            // 상단 테두리선
            AddResizeEdgeStrip(overlay, hR, -outStrip, Math.Max(1.0, widthPx - 2 * hR), outStrip + inStripY, "HANDLE_RESIZE_N", Cursors.SizeNS, "상단 테두리 드래그: 크기 조절");
            // 하단 테두리선
            AddResizeEdgeStrip(overlay, hR, heightPx - inStripY, Math.Max(1.0, widthPx - 2 * hR), inStripY + outStrip, "HANDLE_RESIZE_S", Cursors.SizeNS, "하단 테두리 드래그: 크기 조절");
            // 좌측 테두리선
            AddResizeEdgeStrip(overlay, -outStrip, hR, outStrip + inStripX, Math.Max(1.0, heightPx - 2 * hR), "HANDLE_RESIZE_W", Cursors.SizeWE, "좌측 테두리 드래그: 너비 조절");
            // 우측 테두리선
            AddResizeEdgeStrip(overlay, widthPx - inStripX, hR, inStripX + outStrip, Math.Max(1.0, heightPx - 2 * hR), "HANDLE_RESIZE_E", Cursors.SizeWE, "우측 테두리 드래그: 너비(폭) 조절");

            // [D] 정확히 8개의 리사이즈 포인트 (NW, N, NE, E, SE, S, SW, W - 지름 8px 단정하고 세련된 크기)
            // 1. 좌상단 (NW)
            AddResizeCircleHandle(overlay, -hR, -hR, "HANDLE_RESIZE_NW", Cursors.SizeNWSE, "좌상단 크기 조절");
            // 2. 상단 중앙 (N)
            AddResizeCircleHandle(overlay, (widthPx / 2.0) - hR, -hR, "HANDLE_RESIZE_N", Cursors.SizeNS, "상단 높이 조절");
            // 3. 우상단 (NE)
            AddResizeCircleHandle(overlay, widthPx - hR, -hR, "HANDLE_RESIZE_NE", Cursors.SizeNESW, "우상단 크기 조절");

            // 4. 우측 중앙 (E)
            AddResizeCircleHandle(overlay, widthPx - hR, (heightPx / 2.0) - hR, "HANDLE_RESIZE_E", Cursors.SizeWE, "우측 너비(폭) 조절");
            // 5. 우하단 (SE)
            AddResizeCircleHandle(overlay, widthPx - hR, heightPx - hR, "HANDLE_RESIZE_SE", Cursors.SizeNWSE, "우하단 크기 조절 (너비+높이/폰트 비례)");

            // 6. 하단 중앙 (S)
            AddResizeCircleHandle(overlay, (widthPx / 2.0) - hR, heightPx - hR, "HANDLE_RESIZE_S", Cursors.SizeNS, "하단 높이 조절");
            // 7. 좌하단 (SW)
            AddResizeCircleHandle(overlay, -hR, heightPx - hR, "HANDLE_RESIZE_SW", Cursors.SizeNESW, "좌하단 크기 조절");
            // 8. 좌측 중앙 (W)
            AddResizeCircleHandle(overlay, -hR, (heightPx / 2.0) - hR, "HANDLE_RESIZE_W", Cursors.SizeWE, "좌측 너비 조절");

            targetCanvas.Children.Add(overlay);
        }

        private Border CreateCircleHandle(string tag, Cursor cursor, string tooltip)
        {
            double zoomScale = Math.Max(0.5, ViewModel?.ZoomRatio ?? 1.0);
            double diam = Math.Max(1.8, Math.Min(4.0, 4.0 / zoomScale));
            double thick = Math.Max(0.35, 0.75 / zoomScale);
            return new Border
            {
                Width = diam,
                Height = diam,
                CornerRadius = new CornerRadius(diam / 2.0),
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                BorderThickness = new Thickness(thick),
                Cursor = cursor,
                Tag = tag,
                ToolTip = tooltip
            };
        }

        private void AddResizeCircleHandle(Canvas container, double x, double y, string tag, Cursor cursor, string tooltip)
        {
            double zoomScale = Math.Max(0.5, ViewModel?.ZoomRatio ?? 1.0);
            double diam = Math.Max(1.8, Math.Min(4.0, 4.0 / zoomScale));
            double thick = Math.Max(0.35, 0.75 / zoomScale);
            var h = new Border
            {
                Width = diam,
                Height = diam,
                CornerRadius = new CornerRadius(diam / 2.0),
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                BorderThickness = new Thickness(thick),
                Cursor = cursor,
                Tag = tag,
                ToolTip = tooltip
            };
            Canvas.SetLeft(h, x);
            Canvas.SetTop(h, y);
            container.Children.Add(h);
        }

        private void AddResizeEdgeStrip(Canvas container, double x, double y, double w, double h, string tag, Cursor cursor, string tooltip)
        {
            if (w <= 0 || h <= 0) return;
            var strip = new Border
            {
                Width = w,
                Height = h,
                Background = Brushes.Transparent,
                Cursor = cursor,
                Tag = tag,
                ToolTip = tooltip
            };
            Canvas.SetLeft(strip, x);
            Canvas.SetTop(strip, y);
            container.Children.Add(strip);
        }

        #endregion

        #region Mouse Drag & Wheel Handlers for Both Canvases

        private int GetTextColNumByIndex(int textRowIdx)
        {
            if (ViewModel == null) return 1;
            int activeCount = Math.Max(1, Math.Min(8, ViewModel.ActiveColumnCount));
            var textCols = new List<int>();
            for (int i = 0; i < activeCount; i++)
            {
                int colNum = i + 1;
                if (!ViewModel.GetBarcodeByIndex(colNum)) textCols.Add(colNum);
            }
            if (textRowIdx >= 0 && textRowIdx < textCols.Count) return textCols[textRowIdx];
            return textRowIdx + 1;
        }

        private void UpdateCustomDragInfo(string message)
        {
            if (DragInfoBlock != null) DragInfoBlock.Text = message;
            if (GlobalDragInfoBlock != null) GlobalDragInfoBlock.Text = message;
        }

        #region Canvas In-Place Inline Text Editor (캔버스 직접 더블클릭 편집)

        private TextBox _canvasInlineTextBox = null;

        private void FocusInspectorContentTextBox()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var tb = FindName("TxtInspectorContent") as TextBox;
                if (tb != null && tb.IsVisible)
                {
                    tb.Focus();
                    tb.SelectAll();
                }
            }), System.Windows.Threading.DispatcherPriority.Input);
        }

        private void StartInlineCanvasTextEdit(Canvas canvas, TemplateElement elem)
        {
            if (canvas == null || elem == null) return;

            CommitInlineCanvasTextEdit();

            double fontSize = (elem.FontSize > 0 ? elem.FontSize : 14) * 1.35;
            _canvasInlineTextBox = new TextBox
            {
                Text = elem.Content ?? "",
                FontFamily = new FontFamily(string.IsNullOrWhiteSpace(elem.FontName) ? "맑은 고딕" : elem.FontName),
                FontSize = fontSize,
                FontWeight = elem.IsBold ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = elem.IsItalic ? FontStyles.Italic : FontStyles.Normal,
                Background = Brushes.White,
                Foreground = Brushes.Black,
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2563EB")),
                BorderThickness = new Thickness(2),
                Padding = new Thickness(4, 2, 4, 2),
                AcceptsReturn = true,
                TextWrapping = elem.Width > 0 ? TextWrapping.Wrap : TextWrapping.NoWrap,
                Tag = elem
            };

            double wPx = elem.Width > 0 ? elem.Width * MM_TO_PX : Math.Max(80, (elem.Content?.Length ?? 5) * (fontSize * 0.9) + 30);
            _canvasInlineTextBox.Width = Math.Max(80, wPx + 10);
            _canvasInlineTextBox.MinHeight = Math.Max(26, elem.Height > 0 ? elem.Height * MM_TO_PX : 26);

            Canvas.SetLeft(_canvasInlineTextBox, elem.X * MM_TO_PX);
            Canvas.SetTop(_canvasInlineTextBox, elem.Y * MM_TO_PX);
            Panel.SetZIndex(_canvasInlineTextBox, 9999);

            _canvasInlineTextBox.KeyDown += (s, ke) =>
            {
                if (ke.Key == Key.Enter)
                {
                    bool isCtrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
                    if (isCtrl)
                    {
                        CommitInlineCanvasTextEdit();
                        ke.Handled = true;
                    }
                    // 일반 Enter는 AcceptsReturn=true에 의해 줄바꿈 삽입
                }
                else if (ke.Key == Key.Escape)
                {
                    CancelInlineCanvasTextEdit();
                    ke.Handled = true;
                }
            };

            _canvasInlineTextBox.LostFocus += (s, lfe) =>
            {
                CommitInlineCanvasTextEdit();
            };

            canvas.Children.Add(_canvasInlineTextBox);

            Dispatcher.BeginInvoke(new Action(() =>
            {
                _canvasInlineTextBox?.Focus();
                _canvasInlineTextBox?.SelectAll();
            }), System.Windows.Threading.DispatcherPriority.Input);
        }

        private void StartInlineCanvasTableCellEdit(Canvas canvas, TemplateElement elem, Point posInsideTable)
        {
            if (canvas == null || elem == null) return;
            elem.EnsureTableData();

            int rows = Math.Max(1, elem.Rows);
            int cols = Math.Max(1, elem.Columns);
            double totalW = Math.Max(20, elem.Width * MM_TO_PX);
            double totalH = Math.Max(15, elem.Height * MM_TO_PX);

            double[] colWeights = elem.ColumnWidths;
            double[] rowWeights = elem.RowHeights;

            double[] colBoundaries = new double[cols + 1];
            colBoundaries[0] = 0;
            double totalColWeight = 0;
            if (colWeights != null && colWeights.Length == cols)
            {
                foreach (var w in colWeights) totalColWeight += Math.Max(0.1, w);
            }
            if (totalColWeight <= 0) totalColWeight = cols;
            double currX = 0;
            for (int c = 0; c < cols; c++)
            {
                double weight = (colWeights != null && colWeights.Length == cols) ? Math.Max(0.1, colWeights[c]) : 1.0;
                currX += totalW * (weight / totalColWeight);
                colBoundaries[c + 1] = (c == cols - 1) ? totalW : currX;
            }

            double[] rowBoundaries = new double[rows + 1];
            rowBoundaries[0] = 0;
            double totalRowWeight = 0;
            if (rowWeights != null && rowWeights.Length == rows)
            {
                foreach (var h in rowWeights) totalRowWeight += Math.Max(0.1, h);
            }
            if (totalRowWeight <= 0) totalRowWeight = rows;
            double currY = 0;
            for (int r = 0; r < rows; r++)
            {
                double weight = (rowWeights != null && rowWeights.Length == rows) ? Math.Max(0.1, rowWeights[r]) : 1.0;
                currY += totalH * (weight / totalRowWeight);
                rowBoundaries[r + 1] = (r == rows - 1) ? totalH : currY;
            }

            int targetC = 0;
            for (int c = 0; c < cols; c++)
            {
                if (posInsideTable.X >= colBoundaries[c] && posInsideTable.X < colBoundaries[c + 1])
                {
                    targetC = c;
                    break;
                }
                if (c == cols - 1 && posInsideTable.X >= colBoundaries[c]) targetC = c;
            }

            int targetR = 0;
            for (int r = 0; r < rows; r++)
            {
                if (posInsideTable.Y >= rowBoundaries[r] && posInsideTable.Y < rowBoundaries[r + 1])
                {
                    targetR = r;
                    break;
                }
                if (r == rows - 1 && posInsideTable.Y >= rowBoundaries[r]) targetR = r;
            }

            CommitInlineCanvasTextEdit();

            double cellLeft = elem.X * MM_TO_PX + colBoundaries[targetC];
            double cellTop = elem.Y * MM_TO_PX + rowBoundaries[targetR];
            double cellWidth = colBoundaries[targetC + 1] - colBoundaries[targetC];
            double cellHeight = rowBoundaries[targetR + 1] - rowBoundaries[targetR];

            string currentCellText = (elem.TableData != null && targetR < elem.TableData.Length && targetC < elem.TableData[targetR].Length)
                ? (elem.TableData[targetR][targetC] ?? "")
                : "";

            var cellStyle = elem.GetCellResolvedStyle(targetR, targetC);
            string activeFontName = string.IsNullOrWhiteSpace(cellStyle.FontName) ? (string.IsNullOrWhiteSpace(elem.FontName) ? "맑은 고딕" : elem.FontName) : cellStyle.FontName;
            double fontSize = (cellStyle.FontSize > 0 ? cellStyle.FontSize : 9.0) * 1.35;
            _canvasInlineTextBox = new TextBox
            {
                Text = currentCellText,
                FontFamily = new FontFamily(activeFontName),
                FontSize = fontSize,
                FontWeight = cellStyle.IsBold ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = elem.IsItalic ? FontStyles.Italic : FontStyles.Normal,
                Background = Brushes.White,
                Foreground = Brushes.Black,
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2563EB")),
                BorderThickness = new Thickness(2),
                Padding = new Thickness(4, 2, 4, 2),
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                Width = Math.Max(40, cellWidth),
                MinHeight = Math.Max(22, cellHeight),
                Tag = new TableCellEditInfo { Element = elem, Row = targetR, Column = targetC }
            };

            Canvas.SetLeft(_canvasInlineTextBox, cellLeft);
            Canvas.SetTop(_canvasInlineTextBox, cellTop);
            Panel.SetZIndex(_canvasInlineTextBox, 9999);

            _canvasInlineTextBox.KeyDown += (s, ke) =>
            {
                if (ke.Key == Key.Enter)
                {
                    bool isCtrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
                    if (isCtrl)
                    {
                        CommitInlineCanvasTextEdit();
                        ke.Handled = true;
                    }
                    // Enter 단독 입력 시에는 AcceptsReturn=true에 의해 줄바꿈 삽입되도록 ke.Handled를 설정하지 않음
                }
                else if (ke.Key == Key.Escape)
                {
                    CancelInlineCanvasTextEdit();
                    ke.Handled = true;
                }
            };

            _canvasInlineTextBox.LostFocus += (s, lfe) =>
            {
                CommitInlineCanvasTextEdit();
            };

            canvas.Children.Add(_canvasInlineTextBox);

            Dispatcher.BeginInvoke(new Action(() =>
            {
                _canvasInlineTextBox?.Focus();
                _canvasInlineTextBox?.SelectAll();
            }), System.Windows.Threading.DispatcherPriority.Input);
        }

        private void CommitInlineCanvasTextEdit()
        {
            if (_canvasInlineTextBox != null)
            {
                var box = _canvasInlineTextBox;
                _canvasInlineTextBox = null;

                if (box.Tag is TableCellEditInfo cellInfo && ViewModel != null)
                {
                    if (cellInfo.Element != null && cellInfo.Element.TableData != null &&
                        cellInfo.Row < cellInfo.Element.TableData.Length &&
                        cellInfo.Column < cellInfo.Element.TableData[cellInfo.Row].Length)
                    {
                        cellInfo.Element.TableData[cellInfo.Row][cellInfo.Column] = box.Text;
                        ViewModel.RefreshTableCells();
                        ViewModel.UpdatePreview();
                    }
                }
                else if (box.Tag is TemplateElement elem && ViewModel != null)
                {
                    string newText = box.Text;
                    elem.Content = newText;
                    if (ViewModel.SelectedElement == elem)
                    {
                        ViewModel.SelectedElementContent = newText;
                    }
                    ViewModel.SyncElementToLegacyColumn(elem);
                    ViewModel.UpdatePreview();
                }

                if (box.Parent is Canvas parent)
                {
                    parent.Children.Remove(box);
                }

                RedrawInteractiveCanvas();
            }
        }

        private void CancelInlineCanvasTextEdit()
        {
            if (_canvasInlineTextBox != null)
            {
                var box = _canvasInlineTextBox;
                _canvasInlineTextBox = null;

                if (box.Parent is Canvas parent)
                {
                    parent.Children.Remove(box);
                }

                RedrawInteractiveCanvas();
            }
        }

        #endregion

        private void StartCanvasDrag(Canvas canvas, MouseButtonEventArgs e)
        {
            if (canvas == null || ViewModel == null) return;

            _hasMovedDuringDrag = false;
            _dragUndoRecorded = false;

            // 캔버스 클릭 시 키보드 포커스를 즉시 전환하여 단축키(Del, Ctrl+C/V/Z/A 등)가 즉각 반응하도록 보장
            canvas.Focusable = true;
            canvas.Focus();

            // 기존 인라인 편집 중 다른 곳 클릭 시 자동 커밋
            if (_canvasInlineTextBox != null && !ReferenceEquals(e.OriginalSource, _canvasInlineTextBox))
            {
                CommitInlineCanvasTextEdit();
            }

            try
            {
                var hit = e.OriginalSource as DependencyObject;
                FrameworkElement hitElement = null;
                while (hit != null && hit != canvas)
                {
                    if (hit is FrameworkElement fe && fe.Tag != null)
                    {
                        hitElement = fe;
                        break;
                    }
                    hit = GetSafeParent(hit);
                }

                string tagStr = hitElement?.Tag?.ToString() ?? "";

                // 캔버스 인터랙션 시작 시 선택된 템플릿 요소 동기화 보장 (화면 첫 진입 또는 요소 선택 후 null 상태 원천 방지)
                if (_selectedTemplateElement == null && ViewModel.SelectedElement != null)
                {
                    _selectedTemplateElement = ViewModel.SelectedElement;
                }

                // 시각 트리(8px 원형 핸들)의 바깥쪽 여유 영역(UpdateCanvasHoverCursor와 동일한 히트 반경)을 클릭한 경우에도
                // 핸들/테두리 리사이즈 및 회전이 100% 일관되게 작동하도록 좌표 기반 보조 판정 수행
                if (!tagStr.StartsWith("HANDLE_") && _selectedTemplateElement != null)
                {
                    string coordHandleTag = HitTestSelectedElementHandle(_selectedTemplateElement, e.GetPosition(canvas));
                    if (!string.IsNullOrEmpty(coordHandleTag))
                    {
                        tagStr = coordHandleTag;
                    }
                }

                // 0-a. 다중 행·열 슬롯 클릭 시 해당 페이지로 즉시 전환
                if (tagStr.StartsWith("PAGE_SLOT_") && int.TryParse(tagStr.Substring(10), out int targetPageSlot))
                {
                    ViewModel.SwitchToPage(targetPageSlot);
                    e.Handled = true;
                    return;
                }

                // 0. 요소 변형 핸들(회전 / 리사이즈 / 선 제어) 조작 인터랙션 검사
                if (tagStr == "HANDLE_ROTATE" && _selectedTemplateElement != null)
                {
                    _currentDragMode = TableDragMode.RotateElement;
                    _isDragging = true;
                    _activeDragCanvas = canvas;
                    _dragStartPoint = e.GetPosition(canvas);
                    _startRotation = _selectedTemplateElement.Rotation;
                    canvas.CaptureMouse();
                    UpdateCustomDragInfo($"[{_selectedTemplateElement.HeaderName} 회전 조절] 시작: {_startRotation}°");
                    e.Handled = true;
                    return;
                }
                else if (tagStr == "HANDLE_LINE_START" && _selectedTemplateElement != null)
                {
                    _currentDragMode = TableDragMode.ResizeLineStart;
                    _isDragging = true;
                    _activeDragCanvas = canvas;
                    _dragStartPoint = e.GetPosition(canvas);
                    _startElemX = _selectedTemplateElement.X;
                    _startElemY = _selectedTemplateElement.Y;
                    _startElemW = _selectedTemplateElement.Width;
                    _startRotation = _selectedTemplateElement.Rotation;
                    canvas.CaptureMouse();
                    UpdateCustomDragInfo($"[선 시작점 이동] 조작 시작");
                    e.Handled = true;
                    return;
                }
                else if (tagStr == "HANDLE_LINE_END" && _selectedTemplateElement != null)
                {
                    _currentDragMode = TableDragMode.ResizeLineEnd;
                    _isDragging = true;
                    _activeDragCanvas = canvas;
                    _dragStartPoint = e.GetPosition(canvas);
                    _startElemX = _selectedTemplateElement.X;
                    _startElemY = _selectedTemplateElement.Y;
                    _startElemW = _selectedTemplateElement.Width;
                    _startRotation = _selectedTemplateElement.Rotation;
                    canvas.CaptureMouse();
                    UpdateCustomDragInfo($"[선 끝점/길이/회전 조절] 조작 시작");
                    e.Handled = true;
                    return;
                }
                else if (tagStr.StartsWith("HANDLE_TABLE_COL_") && _selectedTemplateElement != null && _selectedTemplateElement.Type == ElementType.TABLE)
                {
                    if (int.TryParse(tagStr.Substring(17), out int colLineIdx))
                    {
                        _currentDragMode = TableDragMode.ResizeTableElementColumn;
                        _resizingTableLineIndex = colLineIdx;
                        _startTableColRatios = GetTableColumnRatios(_selectedTemplateElement);
                        GetElementVisualDimensions(_selectedTemplateElement, out double vWPx, out double vHPx);
                        _startElemW = (_selectedTemplateElement.Width > 0) ? _selectedTemplateElement.Width : Math.Round(vWPx / MM_TO_PX, 1);
                        _startElemH = (_selectedTemplateElement.Height > 0) ? _selectedTemplateElement.Height : Math.Round(vHPx / MM_TO_PX, 1);
                        _startRotation = _selectedTemplateElement.Rotation;
                        _isDragging = true;
                        _activeDragCanvas = canvas;
                        _dragStartPoint = e.GetPosition(canvas);
                        canvas.CaptureMouse();
                        UpdateCustomDragInfo($"[표 내부 열 너비 조절] {colLineIdx}열 / {colLineIdx + 1}열 간격");
                        e.Handled = true;
                        return;
                    }
                }
                else if (tagStr.StartsWith("HANDLE_TABLE_ROW_") && _selectedTemplateElement != null && _selectedTemplateElement.Type == ElementType.TABLE)
                {
                    if (int.TryParse(tagStr.Substring(17), out int rowLineIdx))
                    {
                        _currentDragMode = TableDragMode.ResizeTableElementRow;
                        _resizingTableLineIndex = rowLineIdx;
                        _startTableRowRatios = GetTableRowRatios(_selectedTemplateElement);
                        GetElementVisualDimensions(_selectedTemplateElement, out double vWPx, out double vHPx);
                        _startElemW = (_selectedTemplateElement.Width > 0) ? _selectedTemplateElement.Width : Math.Round(vWPx / MM_TO_PX, 1);
                        _startElemH = (_selectedTemplateElement.Height > 0) ? _selectedTemplateElement.Height : Math.Round(vHPx / MM_TO_PX, 1);
                        _startRotation = _selectedTemplateElement.Rotation;
                        _isDragging = true;
                        _activeDragCanvas = canvas;
                        _dragStartPoint = e.GetPosition(canvas);
                        canvas.CaptureMouse();
                        UpdateCustomDragInfo($"[표 내부 행 높이 조절] {rowLineIdx}행 / {rowLineIdx + 1}행 간격");
                        e.Handled = true;
                        return;
                    }
                }
                else if (tagStr.StartsWith("HANDLE_RESIZE_") && _selectedTemplateElement != null)
                {
                    string dir = tagStr.Substring(14);
                    switch (dir)
                    {
                        case "NW": _currentDragMode = TableDragMode.ResizeElementNW; break;
                        case "N": _currentDragMode = TableDragMode.ResizeElementN; break;
                        case "NE": _currentDragMode = TableDragMode.ResizeElementNE; break;
                        case "E": _currentDragMode = TableDragMode.ResizeElementE; break;
                        case "SE": _currentDragMode = TableDragMode.ResizeElementSE; break;
                        case "S": _currentDragMode = TableDragMode.ResizeElementS; break;
                        case "SW": _currentDragMode = TableDragMode.ResizeElementSW; break;
                        case "W": _currentDragMode = TableDragMode.ResizeElementW; break;
                    }
                    _isDragging = true;
                    _activeDragCanvas = canvas;
                    _dragStartPoint = e.GetPosition(canvas);

                    // 초기 크기가 0.0인 경우(자연 크기 모드) 실제 렌더링된 시각 치수로 시작 기준값 보정
                    GetElementVisualDimensions(_selectedTemplateElement, out double vWPx, out double vHPx);
                    double vWMm = Math.Round(vWPx / MM_TO_PX, 1);
                    double vHMm = Math.Round(vHPx / MM_TO_PX, 1);

                    _startElemX = _selectedTemplateElement.X;
                    _startElemY = _selectedTemplateElement.Y;
                    _startElemW = (_selectedTemplateElement.Width > 0) ? _selectedTemplateElement.Width : vWMm;
                    _startElemH = (_selectedTemplateElement.Height > 0) ? _selectedTemplateElement.Height : vHMm;
                    _startFontSize = (_selectedTemplateElement.FontSize > 0) ? _selectedTemplateElement.FontSize : 10.0;
                    _startRotation = _selectedTemplateElement.Rotation;
                    canvas.CaptureMouse();
                    UpdateCustomDragInfo($"[{_selectedTemplateElement.HeaderName} 크기 조절] {_startElemW:F1} × {_startElemH:F1} mm");
                    e.Handled = true;
                    return;
                }

                // 1. 표 전용 라인 및 테두리 조작 인터랙션 검사
                if (tagStr == "V_HEADER_LINE")
                {
                    _currentDragMode = TableDragMode.ResizeHeaderCol;
                    _startHeaderWidthMm = ViewModel.TableHeaderWidthMm;
                    _isDragging = true;
                    _activeDragCanvas = canvas;
                    _dragStartPoint = e.GetPosition(canvas);
                    canvas.CaptureMouse();
                    UpdateCustomDragInfo($"[제목 열 너비 조절] {ViewModel.TableHeaderWidthMm} mm");
                    e.Handled = true;
                    return;
                }
                else if (tagStr == "H_HEADER_LINE")
                {
                    _currentDragMode = TableDragMode.ResizeHeaderHeight;
                    _startHeaderHeightMm = ViewModel.TableHeaderHeightMm;
                    _isDragging = true;
                    _activeDragCanvas = canvas;
                    _dragStartPoint = e.GetPosition(canvas);
                    canvas.CaptureMouse();
                    UpdateCustomDragInfo($"[헤더 행 높이 조절] {ViewModel.TableHeaderHeightMm} mm");
                    e.Handled = true;
                    return;
                }
                else if (tagStr.StartsWith("H_LINE_") || tagStr.StartsWith("ROW_LINE_"))
                {
                    _currentDragMode = TableDragMode.ResizeRowSeparator;
                    int parsedIdx = tagStr.StartsWith("ROW_LINE_")
                        ? Math.Max(0, int.Parse(tagStr.Substring(9)) - 1)
                        : int.Parse(tagStr.Substring(7));
                    _resizingRowIndex = parsedIdx;
                    int targetColNum = GetTextColNumByIndex(_resizingRowIndex);
                    int curH = ViewModel.GetRowHeightByIndex(targetColNum);
                    _startSpecificRowHeightMm = curH > 0 ? curH : 10;
                    _isDragging = true;
                    _activeDragCanvas = canvas;
                    _dragStartPoint = e.GetPosition(canvas);
                    canvas.CaptureMouse();
                    UpdateCustomDragInfo($"[{targetColNum}열 높이 조절] {_startSpecificRowHeightMm} mm");
                    e.Handled = true;
                    return;
                }
                else if (tagStr == "BORDER_RIGHT")
                {
                    _currentDragMode = TableDragMode.ResizeRightBorder;
                    _startTableWidthMm = ViewModel.TableWidth > 0 ? ViewModel.TableWidth : Math.Max(10, ViewModel.PaperWidth - 4);
                    _isDragging = true;
                    _activeDragCanvas = canvas;
                    _dragStartPoint = e.GetPosition(canvas);
                    canvas.CaptureMouse();
                    UpdateCustomDragInfo($"[표 전체 너비 조절] {_startTableWidthMm} mm");
                    e.Handled = true;
                    return;
                }
                else if (tagStr == "BORDER_BOTTOM")
                {
                    _currentDragMode = TableDragMode.ResizeBottomBorder;
                    int startY = ViewModel.TableOffsetY > 0 ? ViewModel.TableOffsetY : 2;
                    _startTableHeightMm = ViewModel.TableHeight > 0 ? ViewModel.TableHeight : Math.Max(10, (ViewModel.EffectivePaperHeight > 0 ? ViewModel.EffectivePaperHeight : ViewModel.PaperHeight) - startY - 2);
                    _isDragging = true;
                    _activeDragCanvas = canvas;
                    _dragStartPoint = e.GetPosition(canvas);
                    canvas.CaptureMouse();
                    UpdateCustomDragInfo($"[표 전체 높이 조절] {_startTableHeightMm} mm");
                    e.Handled = true;
                    return;
                }
                else if (tagStr.StartsWith("RESIZE_ITEM_WIDTH_"))
                {
                    _currentDragMode = TableDragMode.ResizeItemWidth;
                    _resizingColNum = int.Parse(tagStr.Substring(18));
                    int curW = ViewModel.GetWidthByIndex(_resizingColNum);
                    if (curW > 0)
                    {
                        _startItemWidthMm = curW;
                    }
                    else
                    {
                        string displayText = ViewModel.GetPreviewDisplayTextForColumn(_resizingColNum);
                        string fontName = ViewModel.GetFontByIndex(_resizingColNum);
                        int size = ViewModel.GetSizeByIndex(_resizingColNum);
                        bool isBold = ViewModel.GetBoldByIndex(_resizingColNum);
                        bool isItalic = ViewModel.GetItalicByIndex(_resizingColNum);
                        _startItemWidthMm = Math.Max(10, Math.Round(ViewModel.CalculateExactTextWidthMm(displayText, fontName, size, isBold, isItalic)));
                    }
                    _isDragging = true;
                    _activeDragCanvas = canvas;
                    _dragStartPoint = e.GetPosition(canvas);
                    canvas.CaptureMouse();
                    string name = (_resizingColNum == 99) ? "날짜/시간" : ((_resizingColNum == 101) ? "순번" : $"{_resizingColNum}열");
                    UpdateCustomDragInfo($"[{name} 박스 너비 조절] {_startItemWidthMm:F0} mm");
                    e.Handled = true;
                    return;
                }

                // 2. 자유 배치 템플릿 요소 (텍스트, 바코드, QR, 선, 도형, 이미지) 직접 선택 및 드래그
                bool isMultiKey = Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl) || Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);

                if (hitElement != null && hitElement.Tag is TemplateElement hitElem)
                {
                    bool selectionChanged = false;
                    if (isMultiKey)
                    {
                        ViewModel.ToggleElementSelection(hitElem);
                        _selectedTemplateElement = ViewModel.SelectedElement;
                        selectionChanged = true;
                    }
                    else
                    {
                        if (!ViewModel.SelectedElements.Contains(hitElem))
                        {
                            ViewModel.SelectedElement = hitElem;
                            selectionChanged = true;
                        }
                        else if (_selectedTemplateElement != hitElem)
                        {
                            _selectedTemplateElement = hitElem;
                            selectionChanged = true;
                        }
                        _selectedTemplateElement = hitElem;
                    }

                    // 더블클릭 감지: 미리보기 영역(캔버스)에서 바로 인라인 편집 & 우측 텍스트 입력창 포커스
                    if (e.ClickCount == 2)
                    {
                        FocusInspectorContentTextBox();
                        if (hitElem.Type == ElementType.TEXT || hitElem.Type == ElementType.DATE_TIME)
                        {
                            StartInlineCanvasTextEdit(canvas, hitElem);
                            e.Handled = true;
                            return;
                        }
                        else if (hitElem.Type == ElementType.TABLE)
                        {
                            Point posInsideTable = e.GetPosition(hitElement);
                            StartInlineCanvasTableCellEdit(canvas, hitElem, posInsideTable);
                            e.Handled = true;
                            return;
                        }
                    }

                    GetElementVisualDimensions(hitElem, out double vWPx, out double vHPx);
                    double leftPx = hitElem.X * MM_TO_PX;
                    double topPx = hitElem.Y * MM_TO_PX;

                    Point centerPt = new Point(leftPx + vWPx / 2.0, topPx + vHPx / 2.0);
                    Point curMousePt = e.GetPosition(canvas);
                    double relX = curMousePt.X - centerPt.X;
                    double relY = curMousePt.Y - centerPt.Y;

                    if (hitElem.Rotation != 0)
                    {
                        double rad = -hitElem.Rotation * Math.PI / 180.0;
                        double cos = Math.Cos(rad);
                        double sin = Math.Sin(rad);
                        double unrotX = relX * cos - relY * sin;
                        double unrotY = relX * sin + relY * cos;
                        relX = unrotX;
                        relY = unrotY;
                    }

                    double localX = relX + vWPx / 2.0;
                    double localY = relY + vHPx / 2.0;

                    double inTolX = Math.Min(6.0, vWPx * 0.18);
                    double inTolY = Math.Min(6.0, vHPx * 0.18);
                    const double OUT_TOL = 8.0;
                    bool nearL = localX >= -OUT_TOL && localX <= inTolX;
                    bool nearR = localX >= vWPx - inTolX && localX <= vWPx + OUT_TOL;
                    bool nearT = localY >= -OUT_TOL && localY <= inTolY;
                    bool nearB = localY >= vHPx - inTolY && localY <= vHPx + OUT_TOL;

                    _currentDragMode = TableDragMode.MoveTemplateElement;
                    if (nearL && nearT) _currentDragMode = TableDragMode.ResizeElementNW;
                    else if (nearR && nearT) _currentDragMode = TableDragMode.ResizeElementNE;
                    else if (nearL && nearB) _currentDragMode = TableDragMode.ResizeElementSW;
                    else if (nearR && nearB) _currentDragMode = TableDragMode.ResizeElementSE;
                    else if (nearT) _currentDragMode = TableDragMode.ResizeElementN;
                    else if (nearB) _currentDragMode = TableDragMode.ResizeElementS;
                    else if (nearL) _currentDragMode = TableDragMode.ResizeElementW;
                    else if (nearR) _currentDragMode = TableDragMode.ResizeElementE;
                    else if (hitElem.Type == ElementType.TABLE &&
                             TryHitTestTableInternalLine(hitElem, localX, localY, vWPx, vHPx, out bool isInternalColLine, out int internalLineIdx))
                    {
                        if (isInternalColLine)
                        {
                            _currentDragMode = TableDragMode.ResizeTableElementColumn;
                            _resizingTableLineIndex = internalLineIdx;
                            _startTableColRatios = GetTableColumnRatios(hitElem);
                        }
                        else
                        {
                            _currentDragMode = TableDragMode.ResizeTableElementRow;
                            _resizingTableLineIndex = internalLineIdx;
                            _startTableRowRatios = GetTableRowRatios(hitElem);
                        }
                    }

                    _isDragging = true;
                    _activeDragCanvas = canvas;
                    _dragStartPoint = e.GetPosition(canvas);
                    _startElemX = hitElem.X;
                    _startElemY = hitElem.Y;
                    _startElemW = (hitElem.Width > 0) ? hitElem.Width : Math.Round(vWPx / MM_TO_PX, 1);
                    _startElemH = (hitElem.Height > 0) ? hitElem.Height : Math.Round(vHPx / MM_TO_PX, 1);
                    _startFontSize = hitElem.FontSize;
                    _startRotation = hitElem.Rotation;

                    // 다중 선택 요소들의 시작 위치 저장
                    _startTemplateElemOffsets.Clear();
                    var moveTargets = ViewModel.HasMultipleSelectedElements ? ViewModel.SelectedElements : (ViewModel.SelectedElement != null ? new List<TemplateElement> { ViewModel.SelectedElement } : new List<TemplateElement>());
                    foreach (var target in moveTargets)
                    {
                        _startTemplateElemOffsets[target] = new Point(target.X, target.Y);
                    }

                    canvas.CaptureMouse();
                    if (selectionChanged)
                    {
                        RedrawInteractiveCanvas();
                    }
                    string selDesc = ViewModel.HasMultipleSelectedElements ? $"{ViewModel.SelectedElementsCount}개 요소 선택" : $"[{hitElem.HeaderName}] 선택 (X={hitElem.X:F1}mm, Y={hitElem.Y:F1}mm)";
                    UpdateCustomDragInfo(selDesc);
                    e.Handled = true;
                    return;
                }

                // 3. 일반 아이템 및 표 내부 셀 (위치 이동)
                if (hitElement != null && int.TryParse(tagStr, out int rawIndex))
                {
                    _currentDragMode = TableDragMode.MoveItemOrTable;
                    int index = rawIndex;
                    if (index < 0 && index >= -8)
                    {
                        index = Math.Abs(index) - 1; // 헤더 셀(-1~-8) 클릭 시 해당 컬럼 인덱스(0~7)로 매핑
                    }

                    // 자유 배치 모드이거나 바코드 컬럼인 경우 대응되는 TemplateElement 찾아 활성화
                    bool isBarcodeColItem = (index >= 0 && index < 8) && ViewModel.GetBarcodeByIndex(index + 1);
                    if (!ViewModel.IsTableBorderEnabled || isBarcodeColItem || index == 99 || index == 101)
                    {
                        int targetColNum = (index == 99 || index == 101) ? index : index + 1;
                        if (ViewModel.CurrentTemplate == null)
                        {
                            ViewModel.InitializeDefaultTemplateFromCurrentSettings();
                        }
                        if (ViewModel.CurrentTemplate != null)
                        {
                            var matchingElem = ViewModel.CurrentTemplate.Elements.FirstOrDefault(el =>
                                (index == 99 && el.Id == "DATETIME_ELEMENT") ||
                                (index == 101 && el.Id == "SERIAL_ELEMENT") ||
                                (el.IsVariable && el.InputOrder == targetColNum));
                            if (matchingElem != null)
                            {
                                if (isMultiKey)
                                {
                                    ViewModel.ToggleElementSelection(matchingElem);
                                    _selectedTemplateElement = ViewModel.SelectedElement;
                                }
                                else
                                {
                                    if (!ViewModel.SelectedElements.Contains(matchingElem))
                                    {
                                        ViewModel.SelectedElement = matchingElem;
                                    }
                                    _selectedTemplateElement = matchingElem;
                                }

                                if (_selectedTemplateElement != null)
                                {
                                    _startElemX = _selectedTemplateElement.X;
                                    _startElemY = _selectedTemplateElement.Y;
                                    _startElemW = _selectedTemplateElement.Width;
                                    _startElemH = _selectedTemplateElement.Height;
                                    _startFontSize = _selectedTemplateElement.FontSize;
                                    _startRotation = _selectedTemplateElement.Rotation;
                                }
                            }
                        }
                    }

                    if (isMultiKey)
                    {
                        // Ctrl/Shift 다중 선택 토글
                        if (_selectedItemIndices.Contains(index))
                        {
                            _selectedItemIndices.Remove(index);
                        }
                        else
                        {
                            _selectedItemIndices.Add(index);
                        }
                        _selectedItemIndex = _selectedItemIndices.Count > 0 ? _selectedItemIndices.First() : -999;
                        ViewModel.SelectedItemIndex = _selectedItemIndex;
                    }
                    else
                    {
                        // 일반 클릭: 이미 다중 선택된 그룹 내부를 누른 것이 아니라면 단일 선택으로 교체
                        if (!_selectedItemIndices.Contains(index))
                        {
                            _selectedItemIndices.Clear();
                            _selectedItemIndices.Add(index);
                        }
                        _selectedItemIndex = index;
                        ViewModel.SelectedItemIndex = index;
                    }

                    _isDragging = true;
                    _activeDragCanvas = canvas;
                    _dragStartPoint = e.GetPosition(canvas);

                    // 다중 선택된 모든 항목의 시작 위치(StartOffset) 저장
                    _startOffsets.Clear();
                    foreach (int selIdx in _selectedItemIndices)
                    {
                        bool isSelBarcode = (selIdx >= 0 && selIdx < 8) && ViewModel.GetBarcodeByIndex(selIdx + 1);
                        if (ViewModel.IsTableBorderEnabled && selIdx >= 0 && selIdx < 8 && !isSelBarcode)
                        {
                            _startOffsets[selIdx] = new Point(ViewModel.TableOffsetX > 0 ? ViewModel.TableOffsetX : 2, ViewModel.TableOffsetY > 0 ? ViewModel.TableOffsetY : 2);
                        }
                        else
                        {
                            GetItemOffset(selIdx, out int sx, out int sy);
                            _startOffsets[selIdx] = new Point(sx, sy);
                        }
                    }

                    bool isBarcodeCol = (index >= 0 && index < 8) && ViewModel.GetBarcodeByIndex(index + 1);
                    if (ViewModel.IsTableBorderEnabled && index >= 0 && index < 8 && !isBarcodeCol)
                    {
                        _startOffsetX = ViewModel.TableOffsetX > 0 ? ViewModel.TableOffsetX : 2;
                        _startOffsetY = ViewModel.TableOffsetY > 0 ? ViewModel.TableOffsetY : 2;

                        // 위치 이동 시 표의 현재 크기가 유지되도록 확정
                        if (ViewModel.TableWidth <= 0)
                        {
                            ViewModel.TableWidth = Math.Max(10, ViewModel.PaperWidth - 4);
                        }
                    }
                    else
                    {
                        GetItemOffset(index, out _startOffsetX, out _startOffsetY);
                    }

                    canvas.CaptureMouse();
                    RedrawInteractiveCanvas();
                    UpdateDragInfoText();
                    e.Handled = true;
                }
                else
                {
                    // 빈 공간 클릭: 러버밴드(영역 드래그 사각형) 다중 선택 모드 진입
                    if (!isMultiKey)
                    {
                        _selectedItemIndices.Clear();
                        _selectedItemIndex = -999;
                        ViewModel.SelectedItemIndex = -999;
                        _selectedTemplateElement = null;
                        ViewModel.ClearSelectedElements();
                        ViewModel.SelectedElement = null;
                        RedrawInteractiveCanvas();
                    }

                    _currentDragMode = TableDragMode.RubberBandSelect;
                    _isDragging = true;
                    _activeDragCanvas = canvas;
                    _dragStartPoint = e.GetPosition(canvas);

                    if (_rubberBandRect != null)
                    {
                        canvas.Children.Remove(_rubberBandRect);
                        _rubberBandRect = null;
                    }

                    _rubberBandRect = new Rectangle
                    {
                        Stroke = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                        StrokeThickness = 1.2,
                        StrokeDashArray = new DoubleCollection { 3, 2 },
                        Fill = new SolidColorBrush(Color.FromArgb(35, 59, 130, 246)),
                        IsHitTestVisible = false
                    };
                    Canvas.SetLeft(_rubberBandRect, _dragStartPoint.X);
                    Canvas.SetTop(_rubberBandRect, _dragStartPoint.Y);
                    _rubberBandRect.Width = 0;
                    _rubberBandRect.Height = 0;
                    Panel.SetZIndex(_rubberBandRect, 2000);
                    canvas.Children.Add(_rubberBandRect);

                    canvas.CaptureMouse();
                    e.Handled = true;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"StartCanvasDrag Error: {ex.Message}");
            }
        }

        private void ProcessCanvasDrag(Canvas canvas, MouseEventArgs e)
        {
            if (!_isDragging || ViewModel == null || _activeDragCanvas != canvas) return;

            try
            {
                Point currentPoint = e.GetPosition(canvas);
                if (Math.Abs(currentPoint.X - _dragStartPoint.X) > 2 || Math.Abs(currentPoint.Y - _dragStartPoint.Y) > 2)
                {
                    _hasMovedDuringDrag = true;
                    if (!_dragUndoRecorded && _currentDragMode != TableDragMode.RubberBandSelect)
                    {
                        ViewModel.RecordUndoSnapshot();
                        _dragUndoRecorded = true;
                    }
                }
                double diffXMm = (currentPoint.X - _dragStartPoint.X) / MM_TO_PX;
                double diffYMm = (currentPoint.Y - _dragStartPoint.Y) / MM_TO_PX;

                int effW = ViewModel.EffectivePaperWidth > 0 ? ViewModel.EffectivePaperWidth : ViewModel.PaperWidth;
                int effH = ViewModel.EffectivePaperHeight > 0 ? ViewModel.EffectivePaperHeight : ViewModel.PaperHeight;
                int maxX = Math.Max(10, effW - 2);
                int maxY = Math.Max(10, effH - 2);

                using (ViewModel.SuppressPreviewUpdate())
                {
                switch (_currentDragMode)
                {
                    case TableDragMode.MoveTemplateElement:
                        bool isShiftSnap = Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);
                        bool useGridSnap = ViewModel.SnapToGrid;
                        double boundMinX = -Math.Max(100.0, effW);
                        double boundMinY = -Math.Max(100.0, effH);
                        double boundMaxX = effW + Math.Max(100.0, effW);
                        double boundMaxY = effH + Math.Max(100.0, effH);

                        Func<double, double> snapCoord = v =>
                        {
                            if (isShiftSnap) return Math.Round(v * 2.0) / 2.0; // Shift: 0.5mm 스냅
                            if (useGridSnap) return Math.Round(v);             // 격자 스냅: 1.0mm
                            return Math.Round(v, 1);                           // 자유 이동: 0.1mm
                        };

                        if (_startTemplateElemOffsets.Count > 0)
                        {
                            foreach (var kvp in _startTemplateElemOffsets)
                            {
                                var elem = kvp.Key;
                                var startPt = kvp.Value;
                                double newX = Math.Max(boundMinX, Math.Min(boundMaxX, snapCoord(startPt.X + diffXMm)));
                                double newY = Math.Max(boundMinY, Math.Min(boundMaxY, snapCoord(startPt.Y + diffYMm)));
                                if (elem.X != newX || elem.Y != newY)
                                {
                                    elem.X = newX;
                                    elem.Y = newY;
                                    UpdateCanvasTemplateElementPosition(canvas, elem, newX, newY);
                                }
                            }
                            if (ViewModel.HasMultipleSelectedElements)
                            {
                                UpdateCustomDragInfo($"{ViewModel.SelectedElementsCount}개 요소 이동 중");
                            }
                            else if (_selectedTemplateElement != null)
                            {
                                UpdateCustomDragInfo($"[{_selectedTemplateElement.HeaderName}] X={_selectedTemplateElement.X:F1}mm, Y={_selectedTemplateElement.Y:F1}mm" + (isShiftSnap ? " (0.5mm 스냅)" : (useGridSnap ? " (1mm 스냅)" : " (드래그 중)")));
                            }
                        }
                        else if (_selectedTemplateElement != null)
                        {
                            double newX = Math.Max(boundMinX, Math.Min(boundMaxX, snapCoord(_startElemX + diffXMm)));
                            double newY = Math.Max(boundMinY, Math.Min(boundMaxY, snapCoord(_startElemY + diffYMm)));
                            if (_selectedTemplateElement.X != newX || _selectedTemplateElement.Y != newY)
                            {
                                _selectedTemplateElement.X = newX;
                                _selectedTemplateElement.Y = newY;
                                UpdateCanvasTemplateElementPosition(canvas, _selectedTemplateElement, newX, newY);
                            }
                            UpdateCustomDragInfo($"[{_selectedTemplateElement.HeaderName}] X={newX:F1}mm, Y={newY:F1}mm" + (isShiftSnap ? " (0.5mm 스냅)" : (useGridSnap ? " (1mm 스냅)" : "")));
                        }
                        break;

                    case TableDragMode.RubberBandSelect:
                        if (_rubberBandRect != null)
                        {
                            double rx = Math.Min(_dragStartPoint.X, currentPoint.X);
                            double ry = Math.Min(_dragStartPoint.Y, currentPoint.Y);
                            double rw = Math.Abs(currentPoint.X - _dragStartPoint.X);
                            double rh = Math.Abs(currentPoint.Y - _dragStartPoint.Y);

                            Canvas.SetLeft(_rubberBandRect, rx);
                            Canvas.SetTop(_rubberBandRect, ry);
                            _rubberBandRect.Width = rw;
                            _rubberBandRect.Height = rh;

                            UpdateCustomDragInfo($"[영역 선택] {rw / MM_TO_PX:F1} × {rh / MM_TO_PX:F1} mm");
                        }
                        break;

                    case TableDragMode.RotateElement:
                        if (_selectedTemplateElement != null)
                        {
                            var elem = _selectedTemplateElement;
                            double cxMm = elem.X + (elem.Width / 2.0);
                            double cyMm = elem.Y + (elem.Height / 2.0);
                            if (elem.Type == ElementType.LINE)
                            {
                                cxMm = elem.X;
                                cyMm = elem.Y;
                            }
                            double curXMm = currentPoint.X / MM_TO_PX;
                            double curYMm = currentPoint.Y / MM_TO_PX;
                            double rad = Math.Atan2(curYMm - cyMm, curXMm - cxMm);
                            double deg = rad * (180.0 / Math.PI);
                            double newAngle = deg + 90.0; // 상단 회전 핸들 기준 (0도가 12시 방향)
                            newAngle = (newAngle % 360.0 + 360.0) % 360.0;

                            bool isShiftDown = Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);
                            if (!isShiftDown)
                            {
                                newAngle = Math.Round(newAngle / 15.0) * 15.0; // 15도 스냅
                                newAngle = (newAngle % 360.0 + 360.0) % 360.0;
                            }

                            int finalDeg = (int)Math.Round(newAngle);
                            if (elem.Rotation != finalDeg)
                            {
                                elem.Rotation = finalDeg;
                                ViewModel.SelectedElementRotation = finalDeg;
                                RequestThrottledCanvasRedraw(canvas);
                            }
                            UpdateCustomDragInfo($"[{elem.HeaderName} 회전] {finalDeg}°" + (isShiftDown ? " (자유 각도)" : " (15° 스냅)"));
                        }
                        break;

                    case TableDragMode.ResizeLineStart:
                        if (_selectedTemplateElement != null)
                        {
                            var elem = _selectedTemplateElement;
                            double rad = _startRotation * Math.PI / 180.0;
                            double endXMm = _startElemX + _startElemW * Math.Cos(rad);
                            double endYMm = _startElemY + _startElemW * Math.Sin(rad);

                            double newStartX = Math.Max(0, Math.Min(effW, currentPoint.X / MM_TO_PX));
                            double newStartY = Math.Max(0, Math.Min(effH, currentPoint.Y / MM_TO_PX));

                            double dx = endXMm - newStartX;
                            double dy = endYMm - newStartY;
                            double newLen = Math.Sqrt(dx * dx + dy * dy);
                            double newAngle = Math.Atan2(dy, dx) * 180.0 / Math.PI;

                            bool isShiftDown = Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);
                            if (!isShiftDown)
                            {
                                newAngle = Math.Round(newAngle / 15.0) * 15.0;
                            }
                            int finalAngle = (int)Math.Round((newAngle % 360.0 + 360.0) % 360.0);

                            elem.X = Math.Round(newStartX, 1);
                            elem.Y = Math.Round(newStartY, 1);
                            elem.Width = Math.Max(1.0, Math.Round(newLen, 1));
                            elem.Rotation = finalAngle;
                            ViewModel.SelectedElementRotation = finalAngle;
                            RequestThrottledCanvasRedraw(canvas);
                            UpdateCustomDragInfo($"[선 시작점 이동] 길이: {elem.Width:F1}mm, 각도: {elem.Rotation}°");
                        }
                        break;

                    case TableDragMode.ResizeLineEnd:
                        if (_selectedTemplateElement != null)
                        {
                            var elem = _selectedTemplateElement;
                            double curXMm = Math.Max(0, Math.Min(effW, currentPoint.X / MM_TO_PX));
                            double curYMm = Math.Max(0, Math.Min(effH, currentPoint.Y / MM_TO_PX));

                            double dx = curXMm - _startElemX;
                            double dy = curYMm - _startElemY;
                            double newLen = Math.Sqrt(dx * dx + dy * dy);
                            double newAngle = Math.Atan2(dy, dx) * 180.0 / Math.PI;

                            bool isShiftDown = Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);
                            if (!isShiftDown)
                            {
                                newAngle = Math.Round(newAngle / 15.0) * 15.0;
                            }
                            int finalAngle = (int)Math.Round((newAngle % 360.0 + 360.0) % 360.0);

                            elem.Width = Math.Max(1.0, Math.Round(newLen, 1));
                            elem.Rotation = finalAngle;
                            ViewModel.SelectedElementRotation = finalAngle;
                            RequestThrottledCanvasRedraw(canvas);
                            UpdateCustomDragInfo($"[선 끝점 조절] 길이: {elem.Width:F1}mm, 각도: {elem.Rotation}°");
                        }
                        break;

                    case TableDragMode.ResizeElementNW:
                    case TableDragMode.ResizeElementN:
                    case TableDragMode.ResizeElementNE:
                    case TableDragMode.ResizeElementE:
                    case TableDragMode.ResizeElementSE:
                    case TableDragMode.ResizeElementS:
                    case TableDragMode.ResizeElementSW:
                    case TableDragMode.ResizeElementW:
                        if (_selectedTemplateElement != null)
                        {
                            var elem = _selectedTemplateElement;
                            double rotRad = _startRotation * Math.PI / 180.0;
                            double cos = Math.Cos(rotRad);
                            double sin = Math.Sin(rotRad);

                            double localDx = diffXMm * cos + diffYMm * sin;
                            double localDy = -diffXMm * sin + diffYMm * cos;

                            double newW = _startElemW;
                            double newH = _startElemH;

                            const double MIN_SIZE = 3.0;

                            bool isCorner = (_currentDragMode == TableDragMode.ResizeElementSE ||
                                             _currentDragMode == TableDragMode.ResizeElementSW ||
                                             _currentDragMode == TableDragMode.ResizeElementNE ||
                                             _currentDragMode == TableDragMode.ResizeElementNW);
                            bool isVert = (_currentDragMode == TableDragMode.ResizeElementS ||
                                           _currentDragMode == TableDragMode.ResizeElementN);
                            bool isHoriz = (_currentDragMode == TableDragMode.ResizeElementE ||
                                            _currentDragMode == TableDragMode.ResizeElementW);

                            if (elem.Type == ElementType.TEXT || elem.Type == ElementType.DATE_TIME)
                            {
                                double baseFont = (_startFontSize > 0) ? _startFontSize : 10.0;

                                if (isCorner)
                                {
                                    // 1. 모서리 드래그: 대각선 방향 드래그 시 폰트 크기 비례 조절 (부드러운 실시간 스케일링)
                                    double delta = 0;
                                    if (_currentDragMode == TableDragMode.ResizeElementSE) delta = (localDx + localDy) / 2.0;
                                    else if (_currentDragMode == TableDragMode.ResizeElementNW) delta = -(localDx + localDy) / 2.0;
                                    else if (_currentDragMode == TableDragMode.ResizeElementNE) delta = (localDx - localDy) / 2.0;
                                    else if (_currentDragMode == TableDragMode.ResizeElementSW) delta = -(localDx - localDy) / 2.0;

                                    double scale = Math.Max(0.2, (_startElemW + delta) / Math.Max(1.0, _startElemW));
                                    double newFont = Math.Max(1.0, Math.Min(120.0, Math.Round(baseFont * scale, 1)));
                                    elem.FontSize = newFont;
                                    if (ViewModel != null)
                                    {
                                        ViewModel.SelectedElementFontSize = (int)Math.Round(newFont);
                                    }

                                    // 폰트 크기에 따른 텍스트 자연 크기 측정
                                    MeasureTextDimensions(elem, 0, out double wPx, out double hPx, out _, out _);
                                    newW = Math.Max(MIN_SIZE, Math.Round(wPx / MM_TO_PX, 1));
                                    newH = Math.Max(MIN_SIZE, Math.Round(hPx / MM_TO_PX, 1));
                                }
                                else if (isVert)
                                {
                                    // 2. 세로(상/하) 테두리 드래그: 폰트 크기와 가로폭을 고정하고, 텍스트 상자 세로 높이(상하 여백)를 0.1mm 단위로 부드럽게 조절
                                    MeasureTextDimensions(elem, _startElemW, out double wPx, out double hPx, out _, out _);
                                    double minTextHMm = Math.Round(hPx / MM_TO_PX, 1);

                                    double deltaY = (_currentDragMode == TableDragMode.ResizeElementS) ? localDy : -localDy;
                                    newH = Math.Max(minTextHMm, Math.Round(_startElemH + deltaY, 1));
                                    newW = _startElemW; // 가로폭 절대 보존
                                }
                                else if (isHoriz)
                                {
                                    // 3. 가로(좌/우) 테두리 드래그: 폰트 크기는 그대로 유지하고 너비를 0.1mm 단위로 연속 조절하여 자동 줄바꿈 영역 제어
                                    double deltaX = (_currentDragMode == TableDragMode.ResizeElementE) ? localDx : -localDx;
                                    newW = Math.Max(MIN_SIZE, Math.Round(_startElemW + deltaX, 1));

                                    // 줄바꿈에 따른 필요 높이 계산 (가로 확장으로 줄 수가 줄어들면 높이도 여백 없이 자동 축소)
                                    MeasureTextDimensions(elem, newW, out double wPx, out double hPx, out _, out bool isWrapped);
                                    double textHMm = Math.Round(hPx / MM_TO_PX, 1);
                                    newH = textHMm;
                                }
                            }
                            else
                            {
                                // 일반 요소 (바코드, QR코드, 도형, 이미지 등)
                                switch (_currentDragMode)
                                {
                                    case TableDragMode.ResizeElementE:
                                        newW = Math.Max(MIN_SIZE, Math.Round(_startElemW + localDx, 1));
                                        break;
                                    case TableDragMode.ResizeElementW:
                                        newW = Math.Max(MIN_SIZE, Math.Round(_startElemW - localDx, 1));
                                        break;
                                    case TableDragMode.ResizeElementS:
                                        newH = Math.Max(MIN_SIZE, Math.Round(_startElemH + localDy, 1));
                                        break;
                                    case TableDragMode.ResizeElementN:
                                        newH = Math.Max(MIN_SIZE, Math.Round(_startElemH - localDy, 1));
                                        break;
                                    case TableDragMode.ResizeElementSE:
                                        newW = Math.Max(MIN_SIZE, Math.Round(_startElemW + localDx, 1));
                                        newH = Math.Max(MIN_SIZE, Math.Round(_startElemH + localDy, 1));
                                        break;
                                    case TableDragMode.ResizeElementSW:
                                        newW = Math.Max(MIN_SIZE, Math.Round(_startElemW - localDx, 1));
                                        newH = Math.Max(MIN_SIZE, Math.Round(_startElemH + localDy, 1));
                                        break;
                                    case TableDragMode.ResizeElementNE:
                                        newW = Math.Max(MIN_SIZE, Math.Round(_startElemW + localDx, 1));
                                        newH = Math.Max(MIN_SIZE, Math.Round(_startElemH - localDy, 1));
                                        break;
                                    case TableDragMode.ResizeElementNW:
                                        newW = Math.Max(MIN_SIZE, Math.Round(_startElemW - localDx, 1));
                                        newH = Math.Max(MIN_SIZE, Math.Round(_startElemH - localDy, 1));
                                        break;
                                }

                                if (elem.Type == ElementType.QR_CODE && isCorner)
                                {
                                    // QR코드는 모서리 조절 시 완벽한 1:1 정사각형 비율 유지
                                    double maxDim = Math.Max(newW, newH);
                                    newW = maxDim;
                                    newH = maxDim;
                                }
                                else if (elem.Type == ElementType.BARCODE)
                                {
                                    int calcBarH = (int)Math.Max(10, Math.Min(120, Math.Round(newH * 2.5)));
                                    elem.FontSize = calcBarH;
                                    if (ViewModel != null)
                                    {
                                        ViewModel.SelectedElementFontSize = calcBarH;
                                    }
                                }
                            }

                            // 수학적 앵커(Anchor) 모델: 고정되어야 할 반대편 변/모서리를 0.001mm 오차도 없이 화면에 완벽 고정
                            double c0x = _startElemX + (_startElemW / 2.0);
                            double c0y = _startElemY + (_startElemH / 2.0);
                            double uAnchor = 0;
                            double vAnchor = 0;
                            double uPrimeAnchor = 0;
                            double vPrimeAnchor = 0;

                            switch (_currentDragMode)
                            {
                                case TableDragMode.ResizeElementE:
                                    uAnchor = -_startElemW / 2.0; vAnchor = 0;
                                    uPrimeAnchor = -newW / 2.0; vPrimeAnchor = 0;
                                    break;
                                case TableDragMode.ResizeElementW:
                                    uAnchor = _startElemW / 2.0; vAnchor = 0;
                                    uPrimeAnchor = newW / 2.0; vPrimeAnchor = 0;
                                    break;
                                case TableDragMode.ResizeElementS:
                                    uAnchor = 0; vAnchor = -_startElemH / 2.0;
                                    uPrimeAnchor = 0; vPrimeAnchor = -newH / 2.0;
                                    break;
                                case TableDragMode.ResizeElementN:
                                    uAnchor = 0; vAnchor = _startElemH / 2.0;
                                    uPrimeAnchor = 0; vPrimeAnchor = newH / 2.0;
                                    break;
                                case TableDragMode.ResizeElementSE:
                                    uAnchor = -_startElemW / 2.0; vAnchor = -_startElemH / 2.0;
                                    uPrimeAnchor = -newW / 2.0; vPrimeAnchor = -newH / 2.0;
                                    break;
                                case TableDragMode.ResizeElementSW:
                                    uAnchor = _startElemW / 2.0; vAnchor = -_startElemH / 2.0;
                                    uPrimeAnchor = newW / 2.0; vPrimeAnchor = -newH / 2.0;
                                    break;
                                case TableDragMode.ResizeElementNE:
                                    uAnchor = -_startElemW / 2.0; vAnchor = _startElemH / 2.0;
                                    uPrimeAnchor = -newW / 2.0; vPrimeAnchor = newH / 2.0;
                                    break;
                                case TableDragMode.ResizeElementNW:
                                    uAnchor = _startElemW / 2.0; vAnchor = _startElemH / 2.0;
                                    uPrimeAnchor = newW / 2.0; vPrimeAnchor = newH / 2.0;
                                    break;
                            }

                            // 앵커 점의 불변 글로벌 좌표
                            double anchorGx = c0x + (uAnchor * cos - vAnchor * sin);
                            double anchorGy = c0y + (uAnchor * sin + vAnchor * cos);

                            // 새 중심점 및 좌상단 좌표 역산
                            double cPrimeX = anchorGx - (uPrimeAnchor * cos - vPrimeAnchor * sin);
                            double cPrimeY = anchorGy - (uPrimeAnchor * sin + vPrimeAnchor * cos);

                            double newX = cPrimeX - (newW / 2.0);
                            double newY = cPrimeY - (newH / 2.0);

                            // 0.1mm 정밀도로 부드럽게 갱신 (용지 밖으로도 자유롭게 크기/위치 조절 가능)
                            newX = Math.Max(-100.0, Math.Min(effW + 100.0, Math.Round(newX, 1)));
                            newY = Math.Max(-100.0, Math.Min(effH + 100.0, Math.Round(newY, 1)));
                            newW = Math.Round(newW, 1);
                            newH = Math.Round(newH, 1);

                            elem.X = newX;
                            elem.Y = newY;
                            elem.Width = newW;
                            elem.Height = newH;

                            RequestThrottledCanvasRedraw(canvas);
                            UpdateCustomDragInfo($"[{elem.HeaderName} 크기 조절] {newW:F1} × {newH:F1} mm" + (elem.Type == ElementType.TEXT ? $", 폰트: {elem.FontSize:F1}pt" : ""));
                        }
                        break;

                    case TableDragMode.ResizeTableElementColumn:
                        if (_selectedTemplateElement != null && _selectedTemplateElement.Type == ElementType.TABLE && _startTableColRatios != null)
                        {
                            var elem = _selectedTemplateElement;
                            int cols = _startTableColRatios.Length;
                            if (_resizingTableLineIndex > 0 && _resizingTableLineIndex < cols)
                            {
                                double rotRad = _startRotation * Math.PI / 180.0;
                                double localDx = diffXMm * Math.Cos(rotRad) + diffYMm * Math.Sin(rotRad);
                                double tableW = Math.Max(4.0, _startElemW > 0 ? _startElemW : elem.Width);
                                double deltaRatio = localDx / tableW;
                                double minRatio = Math.Max(0.05, 2.0 / tableW);

                                int leftIdx = _resizingTableLineIndex - 1;
                                int rightIdx = _resizingTableLineIndex;
                                double maxNeg = -(_startTableColRatios[leftIdx] - minRatio);
                                double maxPos = _startTableColRatios[rightIdx] - minRatio;
                                double clampedDelta = Math.Max(maxNeg, Math.Min(maxPos, deltaRatio));

                                double[] newRatios = (double[])_startTableColRatios.Clone();
                                newRatios[leftIdx] = _startTableColRatios[leftIdx] + clampedDelta;
                                newRatios[rightIdx] = _startTableColRatios[rightIdx] - clampedDelta;

                                double sum = 0;
                                for (int c = 0; c < cols; c++) sum += newRatios[c];
                                if (sum > 0)
                                {
                                    for (int c = 0; c < cols; c++) newRatios[c] /= sum;
                                }

                                elem.ColumnWidths = newRatios;
                                RequestThrottledCanvasRedraw(canvas);
                                double leftMm = newRatios[leftIdx] * tableW;
                                double rightMm = newRatios[rightIdx] * tableW;
                                UpdateCustomDragInfo($"[표 내부 열 너비 조절] {leftIdx + 1}열: {leftMm:F1}mm ({newRatios[leftIdx] * 100:F0}%) | {rightIdx + 1}열: {rightMm:F1}mm ({newRatios[rightIdx] * 100:F0}%)");
                            }
                        }
                        break;

                    case TableDragMode.ResizeTableElementRow:
                        if (_selectedTemplateElement != null && _selectedTemplateElement.Type == ElementType.TABLE && _startTableRowRatios != null)
                        {
                            var elem = _selectedTemplateElement;
                            int rows = _startTableRowRatios.Length;
                            if (_resizingTableLineIndex > 0 && _resizingTableLineIndex < rows)
                            {
                                double rotRad = _startRotation * Math.PI / 180.0;
                                double localDy = -diffXMm * Math.Sin(rotRad) + diffYMm * Math.Cos(rotRad);
                                double tableH = Math.Max(4.0, _startElemH > 0 ? _startElemH : elem.Height);
                                double deltaRatio = localDy / tableH;
                                double minRatio = Math.Max(0.05, 2.0 / tableH);

                                int topIdx = _resizingTableLineIndex - 1;
                                int bottomIdx = _resizingTableLineIndex;
                                double maxNeg = -(_startTableRowRatios[topIdx] - minRatio);
                                double maxPos = _startTableRowRatios[bottomIdx] - minRatio;
                                double clampedDelta = Math.Max(maxNeg, Math.Min(maxPos, deltaRatio));

                                double[] newRatios = (double[])_startTableRowRatios.Clone();
                                newRatios[topIdx] = _startTableRowRatios[topIdx] + clampedDelta;
                                newRatios[bottomIdx] = _startTableRowRatios[bottomIdx] - clampedDelta;

                                double sum = 0;
                                for (int r = 0; r < rows; r++) sum += newRatios[r];
                                if (sum > 0)
                                {
                                    for (int r = 0; r < rows; r++) newRatios[r] /= sum;
                                }

                                elem.RowHeights = newRatios;
                                RequestThrottledCanvasRedraw(canvas);
                                double topMm = newRatios[topIdx] * tableH;
                                double bottomMm = newRatios[bottomIdx] * tableH;
                                UpdateCustomDragInfo($"[표 내부 행 높이 조절] {topIdx + 1}행: {topMm:F1}mm ({newRatios[topIdx] * 100:F0}%) | {bottomIdx + 1}행: {bottomMm:F1}mm ({newRatios[bottomIdx] * 100:F0}%)");
                            }
                        }
                        break;

                    case TableDragMode.ResizeItemWidth:
                        {
                            int offX = ViewModel.GetOffsetXByIndex(_resizingColNum);
                            int maxAvailableWMm = Math.Max(5, effW - offX);
                            int newW = (int)Math.Max(5, Math.Min(maxAvailableWMm, Math.Round(_startItemWidthMm + diffXMm)));
                            if (ViewModel.GetWidthByIndex(_resizingColNum) != newW)
                            {
                                ViewModel.SetWidthByIndex(_resizingColNum, newW);
                                if (ViewModel.CurrentTemplate?.Elements != null)
                                {
                                    var matchingElem = ViewModel.CurrentTemplate.Elements.FirstOrDefault(el => el.IsVariable && el.InputOrder == _resizingColNum);
                                    if (matchingElem != null)
                                    {
                                        matchingElem.Width = newW;
                                    }
                                }
                                RequestThrottledCanvasRedraw(canvas);
                            }
                            string colDesc = (_resizingColNum == 99) ? "날짜/시간" : ((_resizingColNum == 101) ? "순번" : $"{_resizingColNum}열");
                            UpdateCustomDragInfo($"[{colDesc} 박스 너비] {newW} mm (줄바꿈 폭)");
                        }
                        break;
                    case TableDragMode.ResizeHeaderCol:
                        {
                            double curTableWMm = ViewModel.TableWidth > 0 ? ViewModel.TableWidth : Math.Max(10, effW - 4);
                            int newW = (int)Math.Max(3, Math.Min(curTableWMm - 5, Math.Round(_startHeaderWidthMm + diffXMm)));
                            if (ViewModel.TableHeaderWidthMm != newW)
                            {
                                ViewModel.TableHeaderWidthMm = newW;
                                RequestThrottledCanvasRedraw(canvas);
                            }
                            UpdateCustomDragInfo($"[제목 열 너비] {newW} mm");
                        }
                        break;

                    case TableDragMode.ResizeHeaderHeight:
                        {
                            int startY = ViewModel.TableOffsetY > 0 ? ViewModel.TableOffsetY : 2;
                            double curTableHMm = ViewModel.TableHeight > 0 ? ViewModel.TableHeight : Math.Max(10, effH - startY - 4);
                            int newH = (int)Math.Max(3, Math.Min(curTableHMm - 3, Math.Round(_startHeaderHeightMm + diffYMm)));
                            if (ViewModel.TableHeaderHeightMm != newH)
                            {
                                ViewModel.TableHeaderHeightMm = newH;
                                RequestThrottledCanvasRedraw(canvas);
                            }
                            UpdateCustomDragInfo($"[헤더 행 높이] {newH} mm");
                        }
                        break;

                    case TableDragMode.ResizeRowSeparator:
                        {
                            int targetColNum = GetTextColNumByIndex(_resizingRowIndex);
                            int newH = (int)Math.Max(3, Math.Min(maxY, Math.Round(_startSpecificRowHeightMm + diffYMm)));
                            ViewModel.SetRowHeightByIndex(targetColNum, newH);
                            RequestThrottledCanvasRedraw(canvas);
                            UpdateCustomDragInfo($"[{targetColNum}열 높이] {newH} mm");
                        }
                        break;

                    case TableDragMode.ResizeRightBorder:
                        {
                            int startXMm = ViewModel.TableOffsetX > 0 ? ViewModel.TableOffsetX : 2;
                            int maxW = Math.Max(10, effW - startXMm);
                            int newW = (int)Math.Max(10, Math.Min(maxW, Math.Round(_startTableWidthMm + diffXMm)));
                            if (ViewModel.TableWidth != newW)
                            {
                                ViewModel.TableWidth = newW;
                                RequestThrottledCanvasRedraw(canvas);
                            }
                            UpdateCustomDragInfo($"[표 전체 너비] {newW} mm");
                        }
                        break;

                    case TableDragMode.ResizeBottomBorder:
                        {
                            int startYMm = ViewModel.TableOffsetY > 0 ? ViewModel.TableOffsetY : 2;
                            int maxH = Math.Max(10, effH - startYMm);
                            int newH = (int)Math.Max(10, Math.Min(maxH, Math.Round(_startTableHeightMm + diffYMm)));
                            if (ViewModel.TableHeight != newH)
                            {
                                ViewModel.TableHeight = newH;
                                RequestThrottledCanvasRedraw(canvas);
                            }
                            UpdateCustomDragInfo($"[표 전체 높이] {newH} mm");
                        }
                        break;

                    case TableDragMode.MoveItemOrTable:
                        {
                            bool isBarcodeCol = (_selectedItemIndex >= 0 && _selectedItemIndex < 8) && ViewModel.GetBarcodeByIndex(_selectedItemIndex + 1);
                            if (ViewModel.IsTableBorderEnabled && _selectedItemIndex >= 0 && _selectedItemIndex < 8 && !isBarcodeCol)
                            {
                                // 표 모드: 표 내부 텍스트 셀 드래그 시 표 전체 위치 이동 (표 폭과 높이는 절대 변하지 않음!)
                                int targetXMm = Math.Max(0, Math.Min(maxX, (int)Math.Round(_startOffsetX + diffXMm)));
                                int targetYMm = Math.Max(0, Math.Min(maxY, (int)Math.Round(_startOffsetY + diffYMm)));
                                ViewModel.TableOffsetX = targetXMm;
                                ViewModel.TableOffsetY = targetYMm;
                                RequestThrottledCanvasRedraw(canvas);
                                UpdateCustomDragInfo($"[표 위치] X: {targetXMm}mm, Y: {targetYMm}mm");
                            }
                            else if (_selectedItemIndex == 100)
                            {
                                // 표 상단 제목 이동 (기존 정렬 유지)
                                int targetXMm = Math.Max(0, Math.Min(maxX, (int)Math.Round(_startOffsetX + diffXMm)));
                                int targetYMm = Math.Max(0, Math.Min(maxY, (int)Math.Round(_startOffsetY + diffYMm)));
                                double startXMm = ViewModel.TableOffsetX > 0 ? ViewModel.TableOffsetX : 2.0;
                                ViewModel.TableTitleOffsetX = (int)Math.Round(targetXMm - startXMm);
                                ViewModel.TableTitleOffsetY = Math.Max(0, targetYMm - (ViewModel.TableOffsetY > 0 ? ViewModel.TableOffsetY : 2));
                                RequestThrottledCanvasRedraw(canvas);
                                UpdateCustomDragInfo($"[표 제목 위치] X: {targetXMm}mm, Y: {targetYMm}mm");
                            }
                            else
                            {
                                // 바코드 또는 자유 배치 모드: 다중 선택된 모든 항목 일괄 동시 이동
                                foreach (var kvp in _startOffsets)
                                {
                                    int idx = kvp.Key;
                                    int targetX = Math.Max(0, Math.Min(maxX, (int)Math.Round(kvp.Value.X + diffXMm)));
                                    int targetY = Math.Max(0, Math.Min(maxY, (int)Math.Round(kvp.Value.Y + diffYMm)));

                                    ViewModel.SetItemOffsetDirect(idx, targetX, targetY, triggerPreview: false);
                                    UpdateCanvasElementPosition(GlobalCanvas, idx, targetX, targetY);
                                    UpdateCanvasElementPosition(ExcelCanvas, idx, targetX, targetY);
                                    UpdateCanvasElementPosition(DragCanvas, idx, targetX, targetY);
                                }
                                UpdateDragInfoText();
                            }
                        }
                        break;
                }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ProcessCanvasDrag Error: {ex.Message}");
            }
        }

        private void UpdateCanvasElementPosition(Canvas canvas, int itemIndex, int xMm, int yMm)
        {
            if (canvas == null) return;
            try
            {
                for (int i = 0; i < canvas.Children.Count; i++)
                {
                    if (canvas.Children[i] is FrameworkElement fe && fe.Tag != null && int.TryParse(fe.Tag.ToString(), out int tagIdx))
                    {
                        if (tagIdx == itemIndex || (tagIdx < 0 && Math.Abs(tagIdx) - 1 == itemIndex))
                        {
                            Canvas.SetLeft(fe, xMm * MM_TO_PX);
                            Canvas.SetTop(fe, yMm * MM_TO_PX);
                        }
                    }
                }
            }
            catch { }
        }

        private void RequestThrottledCanvasRedraw(Canvas canvas)
        {
            if (canvas == null) return;
            long now = _dragRenderThrottleStopwatch.ElapsedMilliseconds;
            if (now - _lastDragRenderMs >= 16) // ~60fps 주기로 스로틀링하여 UI 스레드 100% 포화 방지
            {
                _lastDragRenderMs = now;
                RedrawActiveDragCanvas(canvas);
            }
        }

        private void UpdateCanvasTemplateElementPosition(Canvas canvas, TemplateElement elem, double xMm, double yMm)
        {
            if (canvas == null || elem == null) return;
            try
            {
                double leftPx = xMm * MM_TO_PX;
                double topPx = yMm * MM_TO_PX;

                for (int i = 0; i < canvas.Children.Count; i++)
                {
                    if (canvas.Children[i] is FrameworkElement fe && fe.Tag != null)
                    {
                        if (ReferenceEquals(fe.Tag, elem) || 
                            (fe.Tag is TemplateElement te && te.Id == elem.Id))
                        {
                            Canvas.SetLeft(fe, leftPx);
                            Canvas.SetTop(fe, topPx);
                        }
                        else if (elem.IsVariable && elem.InputOrder >= 1 && elem.InputOrder <= 8 &&
                                 int.TryParse(fe.Tag.ToString(), out int rawIdx) && rawIdx == elem.InputOrder - 1)
                        {
                            Canvas.SetLeft(fe, leftPx);
                            Canvas.SetTop(fe, topPx);
                        }
                        else if (elem.Id == "DATETIME_ELEMENT" && fe.Tag.ToString() == "99")
                        {
                            Canvas.SetLeft(fe, leftPx);
                            Canvas.SetTop(fe, topPx);
                        }
                        else if (elem.Id == "SERIAL_ELEMENT" && fe.Tag.ToString() == "101")
                        {
                            Canvas.SetLeft(fe, leftPx);
                            Canvas.SetTop(fe, topPx);
                        }
                    }
                }
            }
            catch { }
        }

        private void EndCanvasDrag(Canvas canvas)
        {
            if (!_isDragging) return;

            try
            {
                var prevDragMode = _currentDragMode;
                _isDragging = false;
                _currentDragMode = TableDragMode.None;
                _activeDragCanvas = null;
                canvas?.ReleaseMouseCapture();

                if (prevDragMode == TableDragMode.MoveTemplateElement)
                {
                    bool isMultiKey = Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl) || 
                                      Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);
                    // 다중 선택 상태에서 마우스 이동 없이(드래그 없이) 단일 클릭한 경우 해당 요소만 단일 선택으로 전환
                    if (!_hasMovedDuringDrag && !isMultiKey && _selectedTemplateElement != null && ViewModel != null && ViewModel.HasMultipleSelectedElements)
                    {
                        ViewModel.SelectedElement = _selectedTemplateElement;
                    }
                }

                if (prevDragMode == TableDragMode.RubberBandSelect)
                {
                    if (_rubberBandRect != null)
                    {
                        double rx = Canvas.GetLeft(_rubberBandRect);
                        double ry = Canvas.GetTop(_rubberBandRect);
                        double rw = _rubberBandRect.Width;
                        double rh = _rubberBandRect.Height;

                        canvas?.Children.Remove(_rubberBandRect);
                        _rubberBandRect = null;

                        bool isMultiKey = Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl) || 
                                          Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);

                        // 마우스 드래그 박스가 4px 이상일 때 영역 내 요소 검색
                        if (rw > 4 && rh > 4)
                        {
                            var hitSet = new HashSet<TemplateElement>();

                            // [1] 캔버스에 실제로 배치된 UIElement들의 픽셀 Rect 교차 검사 (WYSIWYG 100% 일치)
                            var selRectPx = new Rect(rx, ry, rw, rh);
                            if (canvas != null)
                            {
                                foreach (UIElement child in canvas.Children)
                                {
                                    if (child is FrameworkElement fe && fe.Tag != null)
                                    {
                                        double cLeft = Canvas.GetLeft(fe);
                                        double cTop = Canvas.GetTop(fe);
                                        if (double.IsNaN(cLeft) || double.IsNaN(cTop)) continue;

                                        double cW = fe.Width > 0 ? fe.Width : fe.ActualWidth;
                                        double cH = fe.Height > 0 ? fe.Height : fe.ActualHeight;
                                        if (cW <= 0) cW = 10;
                                        if (cH <= 0) cH = 10;

                                        var childRect = new Rect(cLeft, cTop, cW, cH);
                                        if (selRectPx.IntersectsWith(childRect))
                                        {
                                            if (fe.Tag is TemplateElement te)
                                            {
                                                hitSet.Add(te);
                                            }
                                            else if (int.TryParse(fe.Tag.ToString(), out int rawIdx))
                                            {
                                                int targetColNum = (rawIdx == 99 || rawIdx == 101) ? rawIdx : rawIdx + 1;
                                                var matching = ViewModel?.CurrentTemplate?.Elements?.FirstOrDefault(el =>
                                                    (rawIdx == 99 && el.Id == "DATETIME_ELEMENT") ||
                                                    (rawIdx == 101 && el.Id == "SERIAL_ELEMENT") ||
                                                    (el.IsVariable && el.InputOrder == targetColNum));
                                                if (matching != null)
                                                {
                                                    hitSet.Add(matching);
                                                }
                                            }
                                        }
                                    }
                                }
                            }

                            // [2] 템플릿 모델(TemplateElements) mm 좌표 기반 보조 검사
                            if (ViewModel?.CurrentTemplate?.Elements != null)
                            {
                                double selLeftMm = rx / MM_TO_PX;
                                double selTopMm = ry / MM_TO_PX;
                                var selRectMm = new Rect(selLeftMm, selTopMm, rw / MM_TO_PX, rh / MM_TO_PX);

                                foreach (var elem in ViewModel.CurrentTemplate.Elements)
                                {
                                    if (elem.IsVariable && elem.InputOrder > ViewModel.ActiveColumnCount) continue;

                                    GetElementVisualDimensions(elem, out double vWPx, out double vHPx);
                                    double elemW = Math.Max(4.0, vWPx / MM_TO_PX);
                                    double elemH = Math.Max(4.0, vHPx / MM_TO_PX);
                                    var elemRect = new Rect(elem.X, elem.Y, elemW, elemH);

                                    if (selRectMm.IntersectsWith(elemRect))
                                    {
                                        hitSet.Add(elem);
                                    }
                                }
                            }

                            if (hitSet.Count > 0)
                            {
                                ViewModel?.SetSelectedElements(hitSet, addToExisting: isMultiKey);
                                _selectedItemIndices.Clear();
                                if (ViewModel?.SelectedElements != null)
                                {
                                    foreach (var h in ViewModel.SelectedElements)
                                    {
                                        if (h.IsVariable && h.InputOrder >= 1 && h.InputOrder <= 8)
                                        {
                                            _selectedItemIndices.Add(h.InputOrder - 1);
                                        }
                                    }
                                }
                                _selectedTemplateElement = ViewModel?.SelectedElement;
                                UpdateCustomDragInfo($"{ViewModel?.SelectedElementsCount ?? hitSet.Count}개 요소 선택됨");
                            }
                            else if (!isMultiKey)
                            {
                                ViewModel?.ClearSelectedElements();
                                _selectedTemplateElement = null;
                                _selectedItemIndices.Clear();
                                _selectedItemIndex = -1;
                            }
                        }
                    }
                    RedrawInteractiveCanvas();
                    return;
                }

                if (ViewModel != null)
                {
                    using (ViewModel.SuppressPreviewUpdate())
                    {
                        if (ViewModel.HasMultipleSelectedElements)
                        {
                            foreach (var elem in ViewModel.SelectedElements)
                            {
                                ViewModel.SyncElementToLegacyColumn(elem);
                            }
                            ViewModel.NotifySelectedElementProperties();
                        }
                        else if (_selectedTemplateElement != null)
                        {
                            ViewModel.SyncElementToLegacyColumn(_selectedTemplateElement);
                            ViewModel.NotifySelectedElementProperties();
                        }
                        else
                        {
                            bool isBarcodeCol = (_selectedItemIndex >= 0 && _selectedItemIndex < 8) && ViewModel.GetBarcodeByIndex(_selectedItemIndex + 1);
                            if (ViewModel.IsTableBorderEnabled && _selectedItemIndex >= 0 && _selectedItemIndex < 8 && !isBarcodeCol)
                            {
                                // 표 모드 위치/너비 변경 완료
                            }
                            else if (_selectedItemIndex == 100)
                            {
                                // 표 제목 변경 완료
                            }
                            else
                            {
                                foreach (int idx in _selectedItemIndices)
                                {
                                    GetItemOffset(idx, out int x, out int y);
                                    ViewModel.SetItemOffsetDirect(idx, x, y, triggerPreview: false);
                                }
                            }
                        }
                    }

                    if (_hasMovedDuringDrag)
                    {
                        RedrawInteractiveCanvas();
                    }

                    // 드래그 조작 완료 후 변경된 설정 안전하게 자동 보존 (UI 스레드에서 호출해 크로스스레드 예외 방지)
                    ViewModel?.SaveSettingsSilently();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"EndCanvasDrag Error: {ex.Message}");
            }
        }

        // 1. 우측 전역 미리보기 캔버스 이벤트 (단건 / 엑셀 통합)
        private void OnGlobalCanvasMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => StartCanvasDrag(sender as Canvas ?? GlobalCanvas, e);
        private void OnGlobalCanvasMouseMove(object sender, MouseEventArgs e)
        {
            var canvas = sender as Canvas ?? GlobalCanvas;
            if (_isDragging)
            {
                ProcessCanvasDrag(canvas, e);
            }
            else
            {
                UpdateCanvasHoverCursor(canvas, e);
            }
        }
        private void OnGlobalCanvasMouseLeftButtonUp(object sender, MouseButtonEventArgs e) => EndCanvasDrag(sender as Canvas ?? GlobalCanvas);
        private void OnGlobalCanvasMouseWheel(object sender, MouseWheelEventArgs e) => HandleCanvasZoomWheel(e);

        // 2. 탭2 내부 캔버스 이벤트
        private void OnCanvasMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => StartCanvasDrag(sender as Canvas ?? DragCanvas, e);
        private void OnCanvasMouseMove(object sender, MouseEventArgs e)
        {
            var canvas = sender as Canvas ?? DragCanvas;
            if (_isDragging)
            {
                ProcessCanvasDrag(canvas, e);
            }
            else
            {
                UpdateCanvasHoverCursor(canvas, e);
            }
        }
        private void OnCanvasMouseLeftButtonUp(object sender, MouseButtonEventArgs e) => EndCanvasDrag(sender as Canvas ?? DragCanvas);
        private void OnCanvasMouseWheel(object sender, MouseWheelEventArgs e) => HandleCanvasZoomWheel(e);

        private void OnCanvasMouseLeave(object sender, MouseEventArgs e)
        {
            if (!_isDragging && sender is Canvas canvas)
            {
                canvas.Cursor = Cursors.Arrow;
            }
        }

        private string HitTestSelectedElementHandle(TemplateElement selElem, Point mousePt)
        {
            if (selElem == null) return null;

            GetElementVisualDimensions(selElem, out double wPx, out double hPx);
            double leftPx = selElem.X * MM_TO_PX;
            double topPx = selElem.Y * MM_TO_PX;

            if (selElem.Type == ElementType.LINE)
            {
                Point startPt = new Point(leftPx, topPx);
                double lengthPx = wPx;
                double rotRad = selElem.Rotation * Math.PI / 180.0;
                Point endPt = new Point(leftPx + lengthPx * Math.Cos(rotRad), topPx + lengthPx * Math.Sin(rotRad));

                double dStart = (mousePt.X - startPt.X) * (mousePt.X - startPt.X) + (mousePt.Y - startPt.Y) * (mousePt.Y - startPt.Y);
                double dEnd = (mousePt.X - endPt.X) * (mousePt.X - endPt.X) + (mousePt.Y - endPt.Y) * (mousePt.Y - endPt.Y);

                if (dStart <= 120) return "HANDLE_LINE_START";
                if (dEnd <= 120) return "HANDLE_LINE_END";
                return null;
            }

            Point centerPt = new Point(leftPx + wPx / 2.0, topPx + hPx / 2.0);
            double relX = mousePt.X - centerPt.X;
            double relY = mousePt.Y - centerPt.Y;

            if (selElem.Rotation != 0)
            {
                double rad = -selElem.Rotation * Math.PI / 180.0;
                double cos = Math.Cos(rad);
                double sin = Math.Sin(rad);
                double unrotX = relX * cos - relY * sin;
                double unrotY = relX * sin + relY * cos;
                relX = unrotX;
                relY = unrotY;
            }

            double localX = relX + wPx / 2.0;
            double localY = relY + hPx / 2.0;

            // 회전 핸들: 줌 보정된 rotDist 기준 히트 판정
            double zoomScale = Math.Max(0.5, ViewModel?.ZoomRatio ?? 1.0);
            double rotDist = Math.Max(7.0, Math.Min(15.0, 15.0 / zoomScale));
            double rotHitR = Math.Max(6.0, 10.0 / zoomScale);
            if (Math.Abs(localX - wPx / 2.0) <= rotHitR && Math.Abs(localY - (-rotDist)) <= rotHitR)
            {
                return "HANDLE_ROTATE";
            }

            const double CORNER_OUT = 10.0;
            const double EDGE_OUT = 8.0;
            double inCornerX = Math.Min(6.0, wPx * 0.18);
            double inCornerY = Math.Min(6.0, hPx * 0.18);
            double inEdgeX = Math.Min(5.0, wPx * 0.18);
            double inEdgeY = Math.Min(5.0, hPx * 0.18);

            // 4 모서리 (코너 핸들)
            if (localX >= -CORNER_OUT && localX <= inCornerX && localY >= -CORNER_OUT && localY <= inCornerY) return "HANDLE_RESIZE_NW";
            if (localX >= wPx - inCornerX && localX <= wPx + CORNER_OUT && localY >= -CORNER_OUT && localY <= inCornerY) return "HANDLE_RESIZE_NE";
            if (localX >= -CORNER_OUT && localX <= inCornerX && localY >= hPx - inCornerY && localY <= hPx + CORNER_OUT) return "HANDLE_RESIZE_SW";
            if (localX >= wPx - inCornerX && localX <= wPx + CORNER_OUT && localY >= hPx - inCornerY && localY <= hPx + CORNER_OUT) return "HANDLE_RESIZE_SE";

            // 4 테두리선 (상, 하, 좌, 우)
            if (localY >= -EDGE_OUT && localY <= inEdgeY && localX >= -EDGE_OUT && localX <= wPx + EDGE_OUT) return "HANDLE_RESIZE_N";
            if (localY >= hPx - inEdgeY && localY <= hPx + EDGE_OUT && localX >= -EDGE_OUT && localX <= wPx + EDGE_OUT) return "HANDLE_RESIZE_S";
            if (localX >= -EDGE_OUT && localX <= inEdgeX && localY >= -EDGE_OUT && localY <= hPx + EDGE_OUT) return "HANDLE_RESIZE_W";
            if (localX >= wPx - inEdgeX && localX <= wPx + EDGE_OUT && localY >= -EDGE_OUT && localY <= hPx + EDGE_OUT) return "HANDLE_RESIZE_E";

            // 표 내부 구분선
            if (selElem.Type == ElementType.TABLE && localX >= 0 && localX <= wPx && localY >= 0 && localY <= hPx &&
                TryHitTestTableInternalLine(selElem, localX, localY, wPx, hPx, out bool isInternalCol, out int internalLineIdx))
            {
                return isInternalCol ? $"HANDLE_TABLE_COL_{internalLineIdx}" : $"HANDLE_TABLE_ROW_{internalLineIdx}";
            }

            return null;
        }

        private void UpdateCanvasHoverCursor(Canvas canvas, MouseEventArgs e)
        {
            if (_isDragging || ViewModel == null || canvas == null) return;

            if (_canvasInlineTextBox != null && _canvasInlineTextBox.IsMouseOver)
            {
                canvas.Cursor = Cursors.IBeam;
                return;
            }

            Point mousePt = e.GetPosition(canvas);

            // 1. 선택된 요소가 있는 경우 최우선 판별 (핸들 및 테두리선)
            var selElem = _selectedTemplateElement ?? ViewModel.SelectedElement;
            if (selElem != null)
            {
                string handleTag = HitTestSelectedElementHandle(selElem, mousePt);
                if (!string.IsNullOrEmpty(handleTag))
                {
                    if (handleTag == "HANDLE_LINE_START" || handleTag == "HANDLE_LINE_END")
                    {
                        canvas.Cursor = Cursors.Cross;
                        return;
                    }
                    if (handleTag == "HANDLE_ROTATE")
                    {
                        canvas.Cursor = Cursors.Hand;
                        return;
                    }
                    if (handleTag == "HANDLE_RESIZE_NW" || handleTag == "HANDLE_RESIZE_SE")
                    {
                        canvas.Cursor = GetRotatedCursor(Cursors.SizeNWSE, selElem.Rotation);
                        return;
                    }
                    if (handleTag == "HANDLE_RESIZE_NE" || handleTag == "HANDLE_RESIZE_SW")
                    {
                        canvas.Cursor = GetRotatedCursor(Cursors.SizeNESW, selElem.Rotation);
                        return;
                    }
                    if (handleTag == "HANDLE_RESIZE_N" || handleTag == "HANDLE_RESIZE_S" || handleTag.StartsWith("HANDLE_TABLE_ROW_"))
                    {
                        canvas.Cursor = GetRotatedCursor(Cursors.SizeNS, selElem.Rotation);
                        return;
                    }
                    if (handleTag == "HANDLE_RESIZE_W" || handleTag == "HANDLE_RESIZE_E" || handleTag.StartsWith("HANDLE_TABLE_COL_"))
                    {
                        canvas.Cursor = GetRotatedCursor(Cursors.SizeWE, selElem.Rotation);
                        return;
                    }
                }

                if (selElem.Type != ElementType.LINE)
                {
                    GetElementVisualDimensions(selElem, out double wPx, out double hPx);
                    double leftPx = selElem.X * MM_TO_PX;
                    double topPx = selElem.Y * MM_TO_PX;
                    Point centerPt = new Point(leftPx + wPx / 2.0, topPx + hPx / 2.0);
                    double relX = mousePt.X - centerPt.X;
                    double relY = mousePt.Y - centerPt.Y;

                    if (selElem.Rotation != 0)
                    {
                        double rad = -selElem.Rotation * Math.PI / 180.0;
                        double cos = Math.Cos(rad);
                        double sin = Math.Sin(rad);
                        double unrotX = relX * cos - relY * sin;
                        double unrotY = relX * sin + relY * cos;
                        relX = unrotX;
                        relY = unrotY;
                    }

                    double localX = relX + wPx / 2.0;
                    double localY = relY + hPx / 2.0;

                    if (localX >= 0 && localX <= wPx && localY >= 0 && localY <= hPx)
                    {
                        canvas.Cursor = Cursors.SizeAll;
                        return;
                    }
                }
            }

            // 2. 다른 요소들 호버 판정 (테두리선 근처면 리사이즈 커서, 내부면 SizeAll)
            if (ViewModel.CurrentTemplate?.Elements != null)
            {
                for (int i = ViewModel.CurrentTemplate.Elements.Count - 1; i >= 0; i--)
                {
                    var elem = ViewModel.CurrentTemplate.Elements[i];
                    if (elem.IsVariable && elem.InputOrder > ViewModel.ActiveColumnCount) continue;

                    GetElementVisualDimensions(elem, out double wPx, out double hPx);
                    double leftPx = elem.X * MM_TO_PX;
                    double topPx = elem.Y * MM_TO_PX;

                    Point centerPt = new Point(leftPx + wPx / 2.0, topPx + hPx / 2.0);
                    double relX = mousePt.X - centerPt.X;
                    double relY = mousePt.Y - centerPt.Y;

                    if (elem.Rotation != 0)
                    {
                        double rad = -elem.Rotation * Math.PI / 180.0;
                        double cos = Math.Cos(rad);
                        double sin = Math.Sin(rad);
                        double unrotX = relX * cos - relY * sin;
                        double unrotY = relX * sin + relY * cos;
                        relX = unrotX;
                        relY = unrotY;
                    }

                    double localX = relX + wPx / 2.0;
                    double localY = relY + hPx / 2.0;

                    const double EDGE_TOLERANCE = 6.0;
                    bool nearLeft = Math.Abs(localX) <= EDGE_TOLERANCE;
                    bool nearRight = Math.Abs(localX - wPx) <= EDGE_TOLERANCE;
                    bool nearTop = Math.Abs(localY) <= EDGE_TOLERANCE;
                    bool nearBottom = Math.Abs(localY - hPx) <= EDGE_TOLERANCE;

                    if (localX >= -EDGE_TOLERANCE && localX <= wPx + EDGE_TOLERANCE &&
                        localY >= -EDGE_TOLERANCE && localY <= hPx + EDGE_TOLERANCE)
                    {
                        if ((nearLeft || nearRight) && (nearTop || nearBottom))
                        {
                            canvas.Cursor = (nearLeft == nearTop) ? GetRotatedCursor(Cursors.SizeNWSE, elem.Rotation) : GetRotatedCursor(Cursors.SizeNESW, elem.Rotation);
                            return;
                        }
                        if (nearTop || nearBottom)
                        {
                            canvas.Cursor = GetRotatedCursor(Cursors.SizeNS, elem.Rotation);
                            return;
                        }
                        if (nearLeft || nearRight)
                        {
                            canvas.Cursor = GetRotatedCursor(Cursors.SizeWE, elem.Rotation);
                            return;
                        }

                        if (elem.Type == ElementType.TABLE &&
                            TryHitTestTableInternalLine(elem, localX, localY, wPx, hPx, out bool isInternalCol, out _))
                        {
                            canvas.Cursor = GetRotatedCursor(isInternalCol ? Cursors.SizeWE : Cursors.SizeNS, elem.Rotation);
                            return;
                        }

                        canvas.Cursor = Cursors.SizeAll;
                        return;
                    }
                }
            }

            canvas.Cursor = Cursors.Arrow;
        }

        private Cursor GetRotatedCursor(Cursor baseCursor, int rotation)
        {
            int normRot = ((rotation % 360) + 360) % 360;
            if (normRot >= 45 && normRot < 135)
            {
                if (baseCursor == Cursors.SizeWE) return Cursors.SizeNS;
                if (baseCursor == Cursors.SizeNS) return Cursors.SizeWE;
                if (baseCursor == Cursors.SizeNWSE) return Cursors.SizeNESW;
                if (baseCursor == Cursors.SizeNESW) return Cursors.SizeNWSE;
            }
            else if (normRot >= 135 && normRot < 225)
            {
                return baseCursor;
            }
            else if (normRot >= 225 && normRot < 315)
            {
                if (baseCursor == Cursors.SizeWE) return Cursors.SizeNS;
                if (baseCursor == Cursors.SizeNS) return Cursors.SizeWE;
                if (baseCursor == Cursors.SizeNWSE) return Cursors.SizeNESW;
                if (baseCursor == Cursors.SizeNESW) return Cursors.SizeNWSE;
            }
            return baseCursor;
        }

        private bool _isPanningCanvas = false;
        private Point _panStartScreenPoint;
        private double _panStartHOffset;
        private double _panStartVOffset;

        private void OnCanvasScrollViewerBackgroundMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.Handled || _isPanningCanvas) return;

            CommitInlineCanvasTextEdit();
            _selectedItemIndices.Clear();
            _selectedItemIndex = -999;
            _selectedTemplateElement = null;
            if (ViewModel != null)
            {
                ViewModel.SelectedItemIndex = -999;
                ViewModel.ClearSelectedElements();
                ViewModel.SelectedElement = null;
            }
            RedrawInteractiveCanvas();
            GlobalCanvas?.Focus();
        }

        private void OnCanvasScrollViewerPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (CanvasScrollViewer == null) return;
            bool isSpacePan = (e.ChangedButton == MouseButton.Left && Keyboard.IsKeyDown(Key.Space));
            bool isMiddlePan = (e.ChangedButton == MouseButton.Middle);
            if (isSpacePan || isMiddlePan)
            {
                _isPanningCanvas = true;
                _panStartScreenPoint = e.GetPosition(CanvasScrollViewer);
                _panStartHOffset = CanvasScrollViewer.HorizontalOffset;
                _panStartVOffset = CanvasScrollViewer.VerticalOffset;
                CanvasScrollViewer.CaptureMouse();
                CanvasScrollViewer.Cursor = Cursors.Hand;
                e.Handled = true;
                return;
            }

            if (e.ChangedButton == MouseButton.Left)
            {
                var src = e.OriginalSource as DependencyObject;
                var gCanvas = GlobalCanvas;
                while (src != null)
                {
                    if (gCanvas != null && ReferenceEquals(src, gCanvas))
                    {
                        return; // 용지(GlobalCanvas) 내부 클릭은 기존 캔버스 핸들러가 처리
                    }
                    if (src is System.Windows.Controls.Primitives.ScrollBar)
                    {
                        return; // 스크롤바 조작은 그대로 통과
                    }
                    src = GetSafeParent(src);
                }

                // 용지 바깥 회색 영역 클릭 시 선택 해제
                OnCanvasScrollViewerBackgroundMouseLeftButtonDown(sender, e);
            }
        }

        private void OnCanvasScrollViewerPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isPanningCanvas || CanvasScrollViewer == null) return;
            Point cur = e.GetPosition(CanvasScrollViewer);
            double dx = cur.X - _panStartScreenPoint.X;
            double dy = cur.Y - _panStartScreenPoint.Y;
            CanvasScrollViewer.ScrollToHorizontalOffset(_panStartHOffset - dx);
            CanvasScrollViewer.ScrollToVerticalOffset(_panStartVOffset - dy);
            e.Handled = true;
        }

        private void OnCanvasScrollViewerPreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_isPanningCanvas && CanvasScrollViewer != null)
            {
                _isPanningCanvas = false;
                CanvasScrollViewer.ReleaseMouseCapture();
                CanvasScrollViewer.Cursor = Cursors.Arrow;
                e.Handled = true;
            }
        }

        private void FitCanvasToViewportIfOverflow()
        {
            if (CanvasScrollViewer == null || GlobalPreviewCanvas == null || ViewModel == null) return;
            CanvasScrollViewer.UpdateLayout();

            double vpW = CanvasScrollViewer.ViewportWidth;
            double vpH = CanvasScrollViewer.ViewportHeight;
            double cW = GlobalPreviewCanvas.Width;
            double cH = GlobalPreviewCanvas.Height;
            if (vpW <= 80 || vpH <= 80 || cW <= 0 || cH <= 0) return;

            const double padding = 80.0; // Margin(36*2) + 여유
            double maxFitZoomW = (vpW - padding) / cW;
            double maxFitZoomH = (vpH - padding) / cH;
            double maxFitZoom = Math.Max(0.2, Math.Min(maxFitZoomW, maxFitZoomH));

            if (ViewModel.ZoomRatio > maxFitZoom)
            {
                ViewModel.ZoomRatio = Math.Round(maxFitZoom, 2);
                RedrawInteractiveCanvas();
            }
        }

        private void OnCenterCanvasViewClick(object sender, RoutedEventArgs e)
        {
            if (CanvasScrollViewer == null) return;
            CanvasScrollViewer.UpdateLayout();
            if (CanvasScrollViewer.ScrollableWidth > 0)
            {
                CanvasScrollViewer.ScrollToHorizontalOffset(CanvasScrollViewer.ScrollableWidth / 2.0);
            }
            if (CanvasScrollViewer.ScrollableHeight > 0)
            {
                CanvasScrollViewer.ScrollToVerticalOffset(CanvasScrollViewer.ScrollableHeight / 2.0);
            }
        }

        private Point _pageDragStartPoint;
        private MainViewModel.TemplatePageItem _draggedPageItem;
        private bool _pageDragStarted = false;
        private bool _isPageSelectedForDelete = false;

        private void OnPageThumbnailMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject src)
            {
                DependencyObject cur = src;
                while (cur != null && cur != sender)
                {
                    if (cur is Button) return;
                    cur = GetSafeParent(cur);
                }
            }

            _pageDragStartPoint = e.GetPosition(this);
            _draggedPageItem = (sender as FrameworkElement)?.DataContext as MainViewModel.TemplatePageItem;
            _pageDragStarted = false;
        }

        private void OnPageThumbnailMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || _draggedPageItem == null || _pageDragStarted) return;
            Point cur = e.GetPosition(this);
            if (Math.Abs(cur.X - _pageDragStartPoint.X) > SystemParameters.MinimumHorizontalDragDistance ||
                Math.Abs(cur.Y - _pageDragStartPoint.Y) > SystemParameters.MinimumVerticalDragDistance)
            {
                _pageDragStarted = true;
                var item = _draggedPageItem;
                _draggedPageItem = null;
                DragDrop.DoDragDrop((DependencyObject)sender, item, DragDropEffects.Move);
                _pageDragStarted = false;
            }
        }

        private void OnPageThumbnailMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_pageDragStarted && (sender as FrameworkElement)?.DataContext is MainViewModel.TemplatePageItem item)
            {
                ViewModel?.SwitchToPage(item.PageIndex);
                _isPageSelectedForDelete = true;
                PageNavigatorBorder?.Focus();
            }
            _draggedPageItem = null;
            _pageDragStarted = false;
        }

        private void OnDeletePageThumbnailClick(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if ((sender as FrameworkElement)?.Tag is int pageIndex)
            {
                ViewModel?.DeletePageAt(pageIndex);
                _isPageSelectedForDelete = ViewModel != null && ViewModel.HasMultiplePages;
                PageNavigatorBorder?.Focus();
            }
        }

        private void OnPageThumbnailDragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(typeof(MainViewModel.TemplatePageItem)))
            {
                e.Effects = DragDropEffects.Move;
                e.Handled = true;
            }
        }

        private void OnPageThumbnailDrop(object sender, DragEventArgs e)
        {
            if (ViewModel == null) return;
            if (e.Data.GetData(typeof(MainViewModel.TemplatePageItem)) is MainViewModel.TemplatePageItem source &&
                (sender as FrameworkElement)?.DataContext is MainViewModel.TemplatePageItem target)
            {
                ViewModel.MovePage(source.PageIndex, target.PageIndex);
                e.Handled = true;
            }
        }

        private void OnCanvasScrollViewerPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            HandleCanvasZoomWheel(e);
        }

        private void HandleCanvasZoomWheel(MouseWheelEventArgs e)
        {
            if (ViewModel != null)
            {
                var scrollViewer = CanvasScrollViewer;
                var gCanvas = GlobalCanvas;
                Point mouseInViewport = (scrollViewer != null) ? e.GetPosition(scrollViewer) : default;
                Point mouseOnCanvas = (gCanvas != null) ? e.GetPosition(gCanvas) : default;

                double step = Math.Max(0.1, Math.Round(ViewModel.ZoomRatio * 0.12, 2));
                if (e.Delta > 0)
                {
                    ViewModel.ZoomRatio += step;
                }
                else
                {
                    ViewModel.ZoomRatio -= step;
                }
                RedrawInteractiveCanvas();

                // 마우스 커서 위치 기준으로 확대/축소되도록 스크롤 오프셋 보정
                if (scrollViewer != null && gCanvas != null && gCanvas.IsVisible)
                {
                    scrollViewer.UpdateLayout();
                    Point newMouseInViewport = gCanvas.TranslatePoint(mouseOnCanvas, scrollViewer);
                    double dx = newMouseInViewport.X - mouseInViewport.X;
                    double dy = newMouseInViewport.Y - mouseInViewport.Y;
                    scrollViewer.ScrollToHorizontalOffset(scrollViewer.HorizontalOffset + dx);
                    scrollViewer.ScrollToVerticalOffset(scrollViewer.VerticalOffset + dy);
                }
                e.Handled = true;
            }
        }

        #endregion

        private void GetItemOffset(int index, out int x, out int y)
        {
            x = 0; y = 0;
            if (ViewModel == null) return;
            switch (index)
            {
                case 0: x = ViewModel.Col1OffsetX; y = ViewModel.Col1OffsetY; break;
                case 1: x = ViewModel.Col2OffsetX; y = ViewModel.Col2OffsetY; break;
                case 2: x = ViewModel.Col3OffsetX; y = ViewModel.Col3OffsetY; break;
                case 3: x = ViewModel.Col4OffsetX; y = ViewModel.Col4OffsetY; break;
                case 4: x = ViewModel.Col5OffsetX; y = ViewModel.Col5OffsetY; break;
                case 5: x = ViewModel.Col6OffsetX; y = ViewModel.Col6OffsetY; break;
                case 6: x = ViewModel.Col7OffsetX; y = ViewModel.Col7OffsetY; break;
                case 7: x = ViewModel.Col8OffsetX; y = ViewModel.Col8OffsetY; break;
                case 99: x = ViewModel.DateTimeOffsetX; y = ViewModel.DateTimeOffsetY; break;
                case 100: x = ViewModel.TableTitleOffsetX; y = ViewModel.TableTitleOffsetY; break;
                case 101: x = ViewModel.SerialOffsetX; y = ViewModel.SerialOffsetY; break;
            }
        }

        private void SetItemOffset(int index, int x, int y)
        {
            if (ViewModel == null) return;
            switch (index)
            {
                case 0: ViewModel.Col1OffsetX = x; ViewModel.Col1OffsetY = y; break;
                case 1: ViewModel.Col2OffsetX = x; ViewModel.Col2OffsetY = y; break;
                case 2: ViewModel.Col3OffsetX = x; ViewModel.Col3OffsetY = y; break;
                case 3: ViewModel.Col4OffsetX = x; ViewModel.Col4OffsetY = y; break;
                case 4: ViewModel.Col5OffsetX = x; ViewModel.Col5OffsetY = y; break;
                case 5: ViewModel.Col6OffsetX = x; ViewModel.Col6OffsetY = y; break;
                case 6: ViewModel.Col7OffsetX = x; ViewModel.Col7OffsetY = y; break;
                case 7: ViewModel.Col8OffsetX = x; ViewModel.Col8OffsetY = y; break;
                case 99: ViewModel.DateTimeOffsetX = x; ViewModel.DateTimeOffsetY = y; break;
                case 100: ViewModel.TableTitleOffsetX = x; ViewModel.TableTitleOffsetY = y; break;
                case 101: ViewModel.SerialOffsetX = x; ViewModel.SerialOffsetY = y; break;
            }
        }

        private void UpdateDragInfoText()
        {
            if (ViewModel == null) return;
            if (_selectedItemIndex >= 0)
            {
                bool isBarcode = (_selectedItemIndex < 8) && ViewModel.GetBarcodeByIndex(_selectedItemIndex + 1);
                string typeStr = isBarcode ? " [바코드]" : "";
                string name = (_selectedItemIndex == 99) ? "날짜-시간" : (_selectedItemIndex == 101 ? "순번" : $"컬럼 {_selectedItemIndex + 1} ({GetColumnHeader(_selectedItemIndex)}){typeStr}");
                GetItemOffset(_selectedItemIndex, out int x, out int y);
                string text = $"선택: [{name}] 위치: X={x}mm, Y={y}mm (드래그로 이동 중)";

                if (DragInfoBlock != null) DragInfoBlock.Text = text;
                if (GlobalDragInfoBlock != null) GlobalDragInfoBlock.Text = text;
            }
        }

        private string GetColumnHeader(int index)
        {
            if (ViewModel == null) return "";
            switch (index)
            {
                case 0: return ViewModel.Column1Header;
                case 1: return ViewModel.Column2Header;
                case 2: return ViewModel.Column3Header;
                case 3: return ViewModel.Column4Header;
                case 4: return ViewModel.Column5Header;
                case 5: return ViewModel.Column6Header;
                case 6: return ViewModel.Column7Header;
                case 7: return ViewModel.Column8Header;
                default: return "";
            }
        }

        #endregion
    }
}
