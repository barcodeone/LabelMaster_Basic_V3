using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Argon;
using BarcodePrint.Model.Addons;
using BarcodePrint.Model.Addons.TouchPad;
using BarcodePrint.Services;
using Microsoft.Win32;

namespace BarcodePrint.WpfView.Addons
{
    public partial class QuickTouchPadWindow : Window
    {
        public event Action BackToDashboardRequested;

        private void OnBackToDashboardClick(object sender, RoutedEventArgs e)
        {
            if (BackToDashboardRequested != null) BackToDashboardRequested.Invoke();
            else Close();
        }
        private readonly IStoreLicenseService _licenseService = StoreLicenseService.Instance;
        private TouchPadData _boardData;
        private string _selectedCategory = "전체";
        private bool _isInitializingUi = true;
        private bool _isPrintingCard = false;
        private Point? _dragStartPoint;
        private Point _dragPointerOffset;
        private TouchCardItem _draggingCard;
        private Border _dragSourceBorder;
        private Border _dragGhostBorder;
        private bool _isLiveDragging = false;
        private bool _liveDragChanged = false;
        private bool _suppressNextCardClick = false;

        public QuickTouchPadWindow()
        {
            InitializeComponent();
            _licenseService.LicenseChanged += OnLicenseChanged;
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    if (_isLiveDragging)
                    {
                        EndLiveDrag(saveIfChanged: false);
                        e.Handled = true;
                        return;
                    }
                    if (ExitEditModeIfActive())
                    {
                        e.Handled = true;
                    }
                }
            };

            CardGridPanel.PreviewMouseMove += OnCardGridPreviewMouseMove;
            CardGridPanel.PreviewMouseLeftButtonUp += OnCardGridPreviewMouseLeftButtonUp;
            CardGridPanel.LostMouseCapture += (s, e) =>
            {
                if (_isLiveDragging) EndLiveDrag(saveIfChanged: true);
            };

            _boardData = TouchPadBoardStore.Load();
            LoadPrinters();
            RefreshLicenseBanner();
            RefreshSerialButtonText();
            BuildCategoryTabs();
            RenderCardGrid();
            _isInitializingUi = false;
        }

        private void OnCardGridPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (_draggingCard == null || BtnEditMode.IsChecked != true) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                if (_isLiveDragging) EndLiveDrag(saveIfChanged: true);
                else { _draggingCard = null; _dragStartPoint = null; _dragSourceBorder = null; }
                return;
            }

            Point overlayPos = e.GetPosition(DragOverlayCanvas);

            if (!_isLiveDragging)
            {
                if (_dragStartPoint == null) return;
                if (Math.Abs(overlayPos.X - _dragStartPoint.Value.X) <= 6 &&
                    Math.Abs(overlayPos.Y - _dragStartPoint.Value.Y) <= 6)
                {
                    return;
                }

                // 실시간 고스트 카드 생성 & 마우스 캡처 시작
                _isLiveDragging = true;
                _suppressNextCardClick = true;
                _liveDragChanged = false;

                if (_dragSourceBorder != null)
                {
                    var visualBrush = new VisualBrush(_dragSourceBorder)
                    {
                        Stretch = Stretch.None,
                        AlignmentX = AlignmentX.Left,
                        AlignmentY = AlignmentY.Top
                    };
                    _dragGhostBorder = new Border
                    {
                        Width = _dragSourceBorder.ActualWidth > 0 ? _dragSourceBorder.ActualWidth : 212,
                        Height = _dragSourceBorder.ActualHeight > 0 ? _dragSourceBorder.ActualHeight : 132,
                        CornerRadius = new CornerRadius(12),
                        Background = visualBrush,
                        Opacity = 0.92,
                        IsHitTestVisible = false,
                        RenderTransformOrigin = new Point(0.5, 0.5),
                        RenderTransform = new ScaleTransform(1.04, 1.04),
                        Effect = new System.Windows.Media.Effects.DropShadowEffect
                        {
                            BlurRadius = 24,
                            ShadowDepth = 8,
                            Opacity = 0.55,
                            Color = Colors.Black
                        }
                    };
                    DragOverlayCanvas.Children.Clear();
                    DragOverlayCanvas.Children.Add(_dragGhostBorder);
                    _dragSourceBorder.Opacity = 0.22;
                    _dragSourceBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(56, 189, 248));
                }

                CardGridPanel.CaptureMouse();
            }

            // 1. 고스트 카드를 마우스 커서 위치로 실시간 이동
            if (_dragGhostBorder != null)
            {
                Canvas.SetLeft(_dragGhostBorder, overlayPos.X - _dragPointerOffset.X);
                Canvas.SetTop(_dragGhostBorder, overlayPos.Y - _dragPointerOffset.Y);
            }

            // 2. 마우스 아래의 타겟 카드 감지 → 마우스 떼기 전에 실시간으로 자리 교환(Live Reorder)
            Point gridPos = e.GetPosition(CardGridPanel);
            TouchCardItem hoveredCard = null;
            foreach (UIElement child in CardGridPanel.Children)
            {
                if (child is Border b && b.Tag is TouchCardItem item && item != _draggingCard)
                {
                    Point topLeft = b.TransformToAncestor(CardGridPanel).Transform(new Point(0, 0));
                    Rect bounds = new Rect(topLeft, new Size(b.ActualWidth, b.ActualHeight));
                    if (bounds.Contains(gridPos))
                    {
                        hoveredCard = item;
                        break;
                    }
                }
            }

            if (hoveredCard != null)
            {
                int fromIdx = _boardData.Cards.IndexOf(_draggingCard);
                int toIdx = _boardData.Cards.IndexOf(hoveredCard);
                if (fromIdx >= 0 && toIdx >= 0 && fromIdx != toIdx)
                {
                    _boardData.Cards.RemoveAt(fromIdx);
                    _boardData.Cards.Insert(toIdx, _draggingCard);
                    _liveDragChanged = true;
                    RenderCardGrid();
                }
            }
        }

        private void OnCardGridPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_isLiveDragging)
            {
                EndLiveDrag(saveIfChanged: true);
                e.Handled = true;
            }
            else
            {
                _draggingCard = null;
                _dragStartPoint = null;
                _dragSourceBorder = null;
            }
        }

        private void EndLiveDrag(bool saveIfChanged)
        {
            var movedCard = _draggingCard;
            bool changed = _liveDragChanged;

            _isLiveDragging = false;
            _draggingCard = null;
            _dragStartPoint = null;
            _dragSourceBorder = null;
            _liveDragChanged = false;

            if (DragOverlayCanvas != null) DragOverlayCanvas.Children.Clear();
            _dragGhostBorder = null;

            if (CardGridPanel.IsMouseCaptured)
            {
                CardGridPanel.ReleaseMouseCapture();
            }

            if (saveIfChanged && changed && movedCard != null)
            {
                TouchPadBoardStore.Save(_boardData);
                TxtStatusToast.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_c27278e1"], TouchPadBoardStore.TranslateDefaultText(movedCard.CardTitle));
                TxtStatusToast.Foreground = new SolidColorBrush(Color.FromRgb(56, 189, 248));
            }
            RenderCardGrid();
        }

        public bool ExitEditModeIfActive()
        {
            if (BtnEditMode != null && BtnEditMode.IsChecked == true)
            {
                BtnEditMode.IsChecked = false;
                TxtStatusToast.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_9121d503"];
                TxtStatusToast.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
                return true;
            }
            return false;
        }

        private void OnEditHeaderPrinterProfileClick(object sender, RoutedEventArgs e)
        {
            string printer = CboPrinters.SelectedItem?.ToString();
            if (string.IsNullOrWhiteSpace(printer))
            {
                var locErr = BarcodePrint.Services.LocalizationService.Instance;
                MessageBox.Show(locErr["TouchMsgSelectPrinterFirst"], locErr["TouchMsgSelectPrinterTitle"], MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (_boardData.PrinterProfiles == null)
            {
                _boardData.PrinterProfiles = new Dictionary<string, TouchPrinterProfile>(StringComparer.OrdinalIgnoreCase);
            }
            if (TouchCardEditDialog.ShowPrinterProfileDialog(printer, _boardData.PrinterProfiles, ResolveOwnerWindow()))
            {
                TouchPadBoardStore.Save(_boardData);
                TxtStatusToast.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["TouchToastPrinterSavedFmt"], printer);
                TxtStatusToast.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
            }
        }

        private void OnEditMacroFormatClick(object sender, RoutedEventArgs e)
        {
            var dlg = new Window
            {
                Title = "📅 날짜 · 시간 · 순번 양식 설정",
                Width = 420,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = ResolveOwnerWindow(),
                ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                FontFamily = BarcodePrint.Services.LocalizationService.Instance.DefaultUiFontFamily
            };

            var root = new StackPanel { Margin = new Thickness(18) };
            root.Children.Add(new TextBlock
            {
                Text = "자동 날짜 · 시간 · 순번 표시 양식",
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
                Margin = new Thickness(0, 0, 0, 12)
            });

            var dateOptions = new[]
            {
                new { Label = "2026-12-08 (yyyy-MM-dd)", Code = "yyyy-MM-dd" },
                new { Label = "2026.12.08 (yyyy.MM.dd)", Code = "yyyy.MM.dd" },
                new { Label = "26.12.08 (yy.MM.dd)", Code = "yy.MM.dd" },
                new { Label = "12/08 (MM/dd)", Code = "MM/dd" },
                new { Label = "2026년 12월 08일", Code = "yyyy년 MM월 dd일" }
            };
            var timeOptions = new[]
            {
                new { Label = "13:20 (24시간)", Code = "HH:mm" },
                new { Label = "13:20:05 (초 포함)", Code = "HH:mm:ss" },
                new { Label = "오후 1:20 (오전/오후)", Code = "tt h:mm" }
            };
            var serialOptions = new[]
            {
                new { Label = "3자리 (001, 002...)", Digits = 3 },
                new { Label = "4자리 (0001, 0002...)", Digits = 4 },
                new { Label = "자릿수 없음 (1, 2...)", Digits = 1 }
            };

            root.Children.Add(new TextBlock { Text = "날짜 양식", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)), Margin = new Thickness(0, 0, 0, 4) });
            var cboDate = new ComboBox { ItemsSource = dateOptions, DisplayMemberPath = "Label", SelectedValuePath = "Code", Height = 30, FontSize = 12, Margin = new Thickness(0, 0, 0, 10) };
            cboDate.SelectedValue = string.IsNullOrWhiteSpace(_boardData.DateFormat) ? "yyyy-MM-dd" : _boardData.DateFormat;
            if (cboDate.SelectedIndex < 0) cboDate.SelectedIndex = 0;
            root.Children.Add(cboDate);

            root.Children.Add(new TextBlock { Text = "시간 양식", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)), Margin = new Thickness(0, 0, 0, 4) });
            var cboTime = new ComboBox { ItemsSource = timeOptions, DisplayMemberPath = "Label", SelectedValuePath = "Code", Height = 30, FontSize = 12, Margin = new Thickness(0, 0, 0, 10) };
            cboTime.SelectedValue = string.IsNullOrWhiteSpace(_boardData.TimeFormat) ? "HH:mm" : _boardData.TimeFormat;
            if (cboTime.SelectedIndex < 0) cboTime.SelectedIndex = 0;
            root.Children.Add(cboTime);

            root.Children.Add(new TextBlock { Text = "순번 자릿수", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)), Margin = new Thickness(0, 0, 0, 4) });
            var cboSerial = new ComboBox { ItemsSource = serialOptions, DisplayMemberPath = "Label", SelectedValuePath = "Digits", Height = 30, FontSize = 12, Margin = new Thickness(0, 0, 0, 12) };
            cboSerial.SelectedValue = (_boardData.SerialDigits >= 1 && _boardData.SerialDigits <= 6) ? _boardData.SerialDigits : 3;
            if (cboSerial.SelectedIndex < 0) cboSerial.SelectedIndex = 0;
            root.Children.Add(cboSerial);

            var txtPreview = new TextBlock
            {
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(29, 78, 216)),
                TextWrapping = TextWrapping.Wrap
            };
            var previewBox = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(239, 246, 255)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(191, 219, 254)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 14),
                Child = txtPreview
            };
            root.Children.Add(previewBox);

            Action updateSample = () =>
            {
                string df = cboDate.SelectedValue as string ?? "yyyy-MM-dd";
                string tf = cboTime.SelectedValue as string ?? "HH:mm";
                int dg = cboSerial.SelectedValue is int d ? d : 3;
                DateTime now = DateTime.Now;
                txtPreview.Text = $"미리보기:  {now.ToString(df)}   {now.ToString(tf)}   #{1.ToString($"D{dg}")}";
            };
            cboDate.SelectionChanged += (s2, e2) => updateSample();
            cboTime.SelectionChanged += (s2, e2) => updateSample();
            cboSerial.SelectionChanged += (s2, e2) => updateSample();
            updateSample();

            var btnPanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var btnCancel = new Button { Content = "취소", Width = 76, Height = 32, Margin = new Thickness(0, 0, 8, 0), Background = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)), BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
            btnCancel.Click += (s2, e2) => { dlg.DialogResult = false; dlg.Close(); };
            var btnSave = new Button { Content = "저장", Width = 84, Height = 32, Background = new SolidColorBrush(Color.FromRgb(37, 99, 235)), Foreground = Brushes.White, FontWeight = FontWeights.Bold, BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
            btnSave.Click += (s2, e2) =>
            {
                _boardData.DateFormat = cboDate.SelectedValue as string ?? "yyyy-MM-dd";
                _boardData.TimeFormat = cboTime.SelectedValue as string ?? "HH:mm";
                _boardData.SerialDigits = cboSerial.SelectedValue is int d ? d : 3;
                TouchPadBoardStore.Save(_boardData);
                RefreshSerialButtonText();
                dlg.DialogResult = true;
                dlg.Close();
                TxtStatusToast.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_697b7dd1"];
                TxtStatusToast.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
            };
            btnPanel.Children.Add(btnCancel);
            btnPanel.Children.Add(btnSave);
            root.Children.Add(btnPanel);

            dlg.Content = root;
            dlg.ShowDialog();
        }

        private void OnBoardMenuClick(object sender, RoutedEventArgs e)
        {
            if (BtnBoardMenu?.ContextMenu != null)
            {
                var menu = BtnBoardMenu.ContextMenu;
                menu.PlacementTarget = BtnBoardMenu;
                menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Custom;
                menu.CustomPopupPlacementCallback = (popupSize, targetSize, offset) =>
                {
                    double x = targetSize.Width - popupSize.Width;
                    if (x > 0) x = 0;
                    return new[]
                    {
                        new System.Windows.Controls.Primitives.CustomPopupPlacement(
                            new System.Windows.Point(x, targetSize.Height + 2),
                            System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal)
                    };
                };
                menu.IsOpen = true;
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            _licenseService.LicenseChanged -= OnLicenseChanged;
            base.OnClosed(e);
        }

        private void OnLicenseChanged(object sender, AddonModuleType module)
        {
            if (module == AddonModuleType.QuickTouchPad)
            {
                Dispatcher.BeginInvoke(new Action(RefreshLicenseBanner));
            }
        }

        private void RefreshLicenseBanner()
        {
            var state = _licenseService.GetModuleState(AddonModuleType.QuickTouchPad);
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
                LicenseBadgeBorder.Background = new SolidColorBrush(Color.FromRgb(30, 58, 138));
                LicenseBadgeBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                TxtLicenseBanner.Foreground = new SolidColorBrush(Color.FromRgb(191, 219, 254));
            }
        }

        private void RefreshSerialButtonText()
        {
            if (BtnResetSerial == null || _boardData == null) return;
            int nextSerial = TouchPadBoardStore.PeekNextDailySerial(_boardData);
            int digits = (_boardData.SerialDigits >= 1 && _boardData.SerialDigits <= 6) ? _boardData.SerialDigits : 3;
            BtnResetSerial.Content = $"🔄 {BarcodePrint.Services.LocalizationService.Instance["TouchSerialLabel"]} {nextSerial.ToString($"D{digits}")}";
        }

        private Window ResolveOwnerWindow()
        {
            return this.IsLoaded && this.IsVisible ? this : Application.Current?.MainWindow;
        }

        private void OnUpgradeClick(object sender, RoutedEventArgs e)
        {
            var dlg = new AddonPurchaseDialog(AddonModuleType.QuickTouchPad) { Owner = ResolveOwnerWindow() };
            dlg.ShowDialog();
            RefreshLicenseBanner();
        }

        private bool EnsureCanExecuteOrShowPurchase()
        {
            if (_licenseService.GetModuleState(AddonModuleType.QuickTouchPad).CanExecuteAction)
            {
                return true;
            }
            var dlg = new AddonPurchaseDialog(AddonModuleType.QuickTouchPad) { Owner = ResolveOwnerWindow() };
            dlg.ShowDialog();
            RefreshLicenseBanner();
            return _licenseService.GetModuleState(AddonModuleType.QuickTouchPad).CanExecuteAction;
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

        private Border CreatePillButton(string text, Color bgColor, Color hoverColor, Color borderColor, Color fgColor, Action onClick, string toolTip = null, ContextMenu contextMenu = null, Thickness? margin = null, Thickness? padding = null)
        {
            var bdr = new Border
            {
                Background = new SolidColorBrush(bgColor),
                BorderBrush = new SolidColorBrush(borderColor),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = padding ?? new Thickness(12, 6, 12, 6),
                Margin = margin ?? new Thickness(0, 0, 6, 4),
                Cursor = Cursors.Hand,
                ToolTip = toolTip,
                ContextMenu = contextMenu
            };

            var tb = new TextBlock
            {
                Text = text,
                FontWeight = FontWeights.Bold,
                FontSize = 12,
                Foreground = new SolidColorBrush(fgColor),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            bdr.Child = tb;

            bdr.MouseEnter += (s, e) => bdr.Background = new SolidColorBrush(hoverColor);
            bdr.MouseLeave += (s, e) => bdr.Background = new SolidColorBrush(bgColor);
            bdr.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                onClick?.Invoke();
            };

            return bdr;
        }

        private void BuildCategoryTabs()
        {
            CategoryPanel.Children.Clear();
            TouchPadBoardStore.EnsureCategoriesSynced(_boardData);

            var cats = new List<string> { "전체" };
            cats.AddRange(_boardData.Categories);

            if (!cats.Contains(_selectedCategory))
            {
                _selectedCategory = "전체";
            }

            foreach (string cat in cats)
            {
                bool active = cat == _selectedCategory;
                int count = cat == "전체"
                    ? _boardData.Cards.Count
                    : _boardData.Cards.Count(c => c.Category == cat);

                ContextMenu ctx = null;
                if (cat != "전체")
                {
                    ctx = new ContextMenu();
                    var miRename = new MenuItem { Header = $"✎ '{cat}' 카테고리 이름 수정" };
                    miRename.Click += (s, e) => PromptRenameCategory(cat);

                    var miMoveLeft = new MenuItem { Header = "◀ 앞으로 이동" };
                    miMoveLeft.Click += (s, e) => MoveCategory(cat, -1);

                    var miMoveRight = new MenuItem { Header = "▶ 뒤로 이동" };
                    miMoveRight.Click += (s, e) => MoveCategory(cat, 1);

                    var miDelete = new MenuItem { Header = $"🗑 '{cat}' 카테고리 삭제" };
                    miDelete.Click += (s, e) => PromptDeleteCategory(cat);

                    ctx.Items.Add(miRename);
                    ctx.Items.Add(miMoveLeft);
                    ctx.Items.Add(miMoveRight);
                    ctx.Items.Add(new Separator());
                    ctx.Items.Add(miDelete);
                }

                Color bg = active ? Color.FromRgb(5, 150, 105) : Color.FromRgb(30, 41, 59);
                Color hover = active ? Color.FromRgb(4, 120, 87) : Color.FromRgb(51, 65, 85);
                Color border = active ? Color.FromRgb(16, 185, 129) : Color.FromRgb(51, 65, 85);

                string dispCat = cat == "전체"
                    ? BarcodePrint.Services.LocalizationService.Instance["TouchAllCategory"]
                    : TouchPadBoardStore.TranslateDefaultText(cat);
                string label = $"{dispCat} ({count})";
                string tip = cat == "전체" ? dispCat : $"클릭하여 '{dispCat}' 보기 · 우클릭하여 카테고리 수정/삭제";
                var pill = CreatePillButton(label, bg, hover, border, Colors.White, () =>
                {
                    _selectedCategory = cat;
                    BuildCategoryTabs();
                    RenderCardGrid();
                }, tip, ctx);

                CategoryPanel.Children.Add(pill);
            }

            // + 카테고리 추가 버튼
            var addCatBtn = CreatePillButton(
                BarcodePrint.Services.LocalizationService.Instance["TouchAddCategory"],
                Color.FromRgb(15, 23, 42),
                Color.FromRgb(30, 41, 59),
                Color.FromRgb(71, 85, 105),
                Color.FromRgb(52, 211, 153),
                PromptAddCategory,
                "새 카테고리를 추가합니다.",
                null,
                new Thickness(2, 0, 4, 4),
                new Thickness(10, 6, 10, 6));
            CategoryPanel.Children.Add(addCatBtn);

            // 특정 카테고리 선택 시 인라인 수정/삭제 버튼 표시
            if (_selectedCategory != "전체")
            {
                string targetCat = _selectedCategory;
                var editCatBtn = CreatePillButton(
                    "✎ 이름수정",
                    Color.FromRgb(30, 41, 59),
                    Color.FromRgb(51, 65, 85),
                    Color.FromRgb(71, 85, 105),
                    Color.FromRgb(147, 197, 253),
                    () => PromptRenameCategory(targetCat),
                    $"선택된 '{targetCat}' 카테고리 이름을 변경합니다.",
                    null,
                    new Thickness(0, 0, 4, 4),
                    new Thickness(9, 6, 9, 6));

                var delCatBtn = CreatePillButton(
                    "🗑 삭제",
                    Color.FromRgb(30, 41, 59),
                    Color.FromRgb(127, 29, 29),
                    Color.FromRgb(153, 27, 27),
                    Color.FromRgb(252, 165, 165),
                    () => PromptDeleteCategory(targetCat),
                    $"선택된 '{targetCat}' 카테고리를 삭제합니다.",
                    null,
                    new Thickness(0, 0, 4, 4),
                    new Thickness(9, 6, 9, 6));

                CategoryPanel.Children.Add(editCatBtn);
                CategoryPanel.Children.Add(delCatBtn);
            }
        }

        private string ShowCategoryNamePrompt(string title, string description, string initialValue = "")
        {
            var win = new Window
            {
                Title = title,
                Width = 380,
                Height = 190,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = ResolveOwnerWindow(),
                ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                FontFamily = this.FontFamily
            };

            var root = new Grid { Margin = new Thickness(18, 16, 18, 16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            root.Children.Add(new TextBlock
            {
                Text = description,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                Margin = new Thickness(0, 0, 0, 8)
            });

            var tb = new TextBox
            {
                Text = initialValue ?? "",
                Height = 32,
                Padding = new Thickness(8, 5, 8, 5),
                FontSize = 13,
                Background = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
                Foreground = Brushes.White,
                CaretBrush = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(tb, 1);
            root.Children.Add(tb);

            var btnRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom
            };

            string resultValue = null;
            var cancelBtn = new Button
            {
                Content = BarcodePrint.Services.LocalizationService.Instance["BtnCancel"],
                Width = 74,
                Height = 32,
                Margin = new Thickness(0, 0, 8, 0),
                Style = (this.Content as FrameworkElement)?.TryFindResource("DarkBtn") as Style ?? TryFindResource("DarkBtn") as Style
            };
            cancelBtn.Click += (s, e) => { win.DialogResult = false; win.Close(); };

            var okBtn = new Button
            {
                Content = BarcodePrint.Services.LocalizationService.Instance["BtnOk"],
                Width = 84,
                Height = 32,
                IsDefault = true,
                Style = (this.Content as FrameworkElement)?.TryFindResource("GreenPrimaryBtn") as Style ?? TryFindResource("GreenPrimaryBtn") as Style
            };
            okBtn.Click += (s, e) =>
            {
                string val = tb.Text?.Trim();
                if (string.IsNullOrWhiteSpace(val))
                {
                    MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_048f42e0"], BarcodePrint.Services.LocalizationService.Instance["BtnOk"], MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (val == "전체")
                {
                    MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_e20677c0"], BarcodePrint.Services.LocalizationService.Instance["BtnOk"], MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                resultValue = val;
                win.DialogResult = true;
                win.Close();
            };

            btnRow.Children.Add(cancelBtn);
            btnRow.Children.Add(okBtn);
            Grid.SetRow(btnRow, 2);
            root.Children.Add(btnRow);

            win.Content = root;
            win.Loaded += (s, e) =>
            {
                tb.Focus();
                tb.SelectAll();
            };

            return win.ShowDialog() == true ? resultValue : null;
        }

        private void PromptAddCategory()
        {
            var loc = BarcodePrint.Services.LocalizationService.Instance;
            string newCat = ShowCategoryNamePrompt(loc["TouchAddCatTitle"], loc["TouchAddCatPrompt"]);
            if (string.IsNullOrWhiteSpace(newCat)) return;

            if (_boardData.Categories.Any(c => string.Equals(c, newCat, StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_71c388f9"], newCat), BarcodePrint.Services.LocalizationService.Instance["Loc_691d065e"], MessageBoxButton.OK, MessageBoxImage.Information);
                _selectedCategory = _boardData.Categories.First(c => string.Equals(c, newCat, StringComparison.OrdinalIgnoreCase));
                BuildCategoryTabs();
                RenderCardGrid();
                return;
            }

            _boardData.Categories.Add(newCat);
            _selectedCategory = newCat;
            TouchPadBoardStore.Save(_boardData);
            BuildCategoryTabs();
            RenderCardGrid();
            TxtStatusToast.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_2508224a"], newCat);
            TxtStatusToast.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
        }

        private void PromptRenameCategory(string oldCat)
        {
            if (string.IsNullOrWhiteSpace(oldCat) || oldCat == "전체") return;

            var loc = BarcodePrint.Services.LocalizationService.Instance;
            string newCat = ShowCategoryNamePrompt(loc["TouchRenameCatTitle"], string.Format(loc["TouchRenameCatPromptFmt"], oldCat), oldCat);
            if (string.IsNullOrWhiteSpace(newCat) || newCat == oldCat) return;

            int idx = _boardData.Categories.IndexOf(oldCat);
            if (_boardData.Categories.Contains(newCat))
            {
                var mergeConfirm = MessageBox.Show(
                    $"이미 '{newCat}' 카테고리가 존재합니다.\n'{oldCat}'의 메뉴 카드를 모두 '{newCat}' 카테고리로 병합하시겠습니까?",
                    "카테고리 병합 확인",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (mergeConfirm != MessageBoxResult.Yes) return;
                _boardData.Categories.Remove(oldCat);
            }
            else if (idx >= 0)
            {
                _boardData.Categories[idx] = newCat;
            }
            else
            {
                _boardData.Categories.Add(newCat);
            }

            foreach (var card in _boardData.Cards.Where(c => c.Category == oldCat))
            {
                card.Category = newCat;
            }

            if (_selectedCategory == oldCat)
            {
                _selectedCategory = newCat;
            }

            TouchPadBoardStore.Save(_boardData);
            BuildCategoryTabs();
            RenderCardGrid();
            TxtStatusToast.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_3e96e2de"], oldCat, newCat);
            TxtStatusToast.Foreground = new SolidColorBrush(Color.FromRgb(96, 165, 250));
        }

        private void MoveCategory(string cat, int delta)
        {
            int idx = _boardData.Categories.IndexOf(cat);
            int targetIdx = idx + delta;
            if (idx >= 0 && targetIdx >= 0 && targetIdx < _boardData.Categories.Count)
            {
                _boardData.Categories.RemoveAt(idx);
                _boardData.Categories.Insert(targetIdx, cat);
                TouchPadBoardStore.Save(_boardData);
                BuildCategoryTabs();
            }
        }

        private void PromptDeleteCategory(string cat)
        {
            if (string.IsNullOrWhiteSpace(cat) || cat == "전체") return;

            var cardsInCat = _boardData.Cards.Where(c => c.Category == cat).ToList();
            if (cardsInCat.Count > 0)
            {
                string fallbackCat = _boardData.Categories.FirstOrDefault(c => c != cat) ?? "일반";
                var res = MessageBox.Show(
                    $"'{cat}' 카테고리에 {cardsInCat.Count}개의 메뉴 카드가 있습니다.\n\n" +
                    $"• [예(Yes)]: 카테고리만 삭제하고 메뉴 카드는 '{fallbackCat}' 카테고리로 이동\n" +
                    $"• [아니오(No)]: 카테고리와 소속 메뉴 카드 {cardsInCat.Count}개를 모두 삭제\n" +
                    $"• [취소(Cancel)]: 삭제 취소",
                    "카테고리 삭제 옵션",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Question);

                if (res == MessageBoxResult.Cancel) return;

                if (res == MessageBoxResult.Yes)
                {
                    if (!_boardData.Categories.Contains(fallbackCat))
                    {
                        _boardData.Categories.Add(fallbackCat);
                    }
                    foreach (var c in cardsInCat)
                    {
                        c.Category = fallbackCat;
                    }
                }
                else if (res == MessageBoxResult.No)
                {
                    foreach (var c in cardsInCat)
                    {
                        _boardData.Cards.Remove(c);
                    }
                }
            }
            else
            {
                var confirm = MessageBox.Show(
                    $"비어 있는 '{cat}' 카테고리를 삭제하시겠습니까?",
                    "카테고리 삭제",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (confirm != MessageBoxResult.Yes) return;
            }

            _boardData.Categories.Remove(cat);
            if (_selectedCategory == cat)
            {
                _selectedCategory = "전체";
            }

            TouchPadBoardStore.Save(_boardData);
            BuildCategoryTabs();
            RenderCardGrid();
            TxtStatusToast.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_1d3c263d"], cat);
            TxtStatusToast.Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113));
        }

        private Border CreateCardActionIconButton(string content, Color bg, string tooltip, Action onClick)
        {
            var bdr = new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(bg),
                Margin = new Thickness(3, 0, 0, 0),
                Cursor = Cursors.Hand,
                ToolTip = tooltip,
                Child = new TextBlock
                {
                    Text = content,
                    Foreground = Brushes.White,
                    FontWeight = FontWeights.Bold,
                    FontSize = 11,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            bdr.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                onClick?.Invoke();
            };
            return bdr;
        }

        private void OpenLinkedLbmInEditor(TouchCardItem card)
        {
            if (card == null || string.IsNullOrWhiteSpace(card.LinkedLbmPath) || !File.Exists(card.LinkedLbmPath)) return;
            try
            {
                var editor = new WpfMainWindow
                {
                    Owner = ResolveOwnerWindow(),
                    TouchPadEditTargetLbmPath = card.LinkedLbmPath
                };
                editor.Loaded += (s, ev) => editor.LoadTemplateFileForTouchPad(card.LinkedLbmPath);
                editor.ShowDialog();

                var svc = new TemplateService();
                var model = svc.ImportTemplateModel(card.LinkedLbmPath, out _);
                if (model != null && model.WidthMm > 0 && model.HeightMm > 0)
                {
                    card.PaperWidthMm = model.WidthMm;
                    card.PaperHeightMm = model.HeightMm;
                    TouchPadBoardStore.Save(_boardData);
                }
                RenderCardGrid();
                TxtStatusToast.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_e823dbce"], card.CardTitle);
                TxtStatusToast.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_e70904e6"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OpenEditCardDialog(TouchCardItem card)
        {
            if (_boardData.PrinterProfiles == null)
            {
                _boardData.PrinterProfiles = new Dictionary<string, TouchPrinterProfile>(StringComparer.OrdinalIgnoreCase);
            }
            var dlg = new TouchCardEditDialog(card, _boardData.Categories, _selectedCategory, _boardData.PrinterProfiles, CboPrinters.SelectedItem?.ToString(), _boardData)
            {
                Owner = ResolveOwnerWindow()
            };
            if (dlg.ShowDialog() == true)
            {
                if (dlg.IsDeleteRequested)
                {
                    _boardData.Cards.Remove(card);
                    TxtStatusToast.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_1b95a6e5"], card.CardTitle);
                    TxtStatusToast.Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113));
                }
                else
                {
                    int idx = _boardData.Cards.IndexOf(card);
                    if (idx >= 0) _boardData.Cards[idx] = dlg.Card;
                    if (!string.IsNullOrWhiteSpace(dlg.Card.Category) && !_boardData.Categories.Contains(dlg.Card.Category))
                    {
                        _boardData.Categories.Add(dlg.Card.Category);
                    }
                    TxtStatusToast.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_b5f13230"], dlg.Card.CardTitle);
                    TxtStatusToast.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
                }
                TouchPadBoardStore.Save(_boardData);
                BuildCategoryTabs();
                RenderCardGrid();
            }
        }

        private void DuplicateCard(TouchCardItem card)
        {
            var copy = new TouchCardItem
            {
                Category = card.Category,
                CardTitle = card.CardTitle + " (복사)",
                CardColorHex = card.CardColorHex,
                PaperWidthMm = card.PaperWidthMm,
                PaperHeightMm = card.PaperHeightMm,
                DefaultCopies = card.DefaultCopies,
                PrintHeader = card.PrintHeader,
                PrintBody = card.PrintBody,
                PrintFooter = card.PrintFooter,
                BarcodeValue = card.BarcodeValue,
                LinkedLbmPath = card.LinkedLbmPath,
                TargetPrinterName = card.TargetPrinterName
            };
            int curIdx = _boardData.Cards.IndexOf(card);
            _boardData.Cards.Insert(curIdx >= 0 ? curIdx + 1 : _boardData.Cards.Count, copy);
            TouchPadBoardStore.Save(_boardData);
            BuildCategoryTabs();
            RenderCardGrid();
            TxtStatusToast.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_4a3d8ae7"], card.CardTitle);
            TxtStatusToast.Foreground = new SolidColorBrush(Color.FromRgb(96, 165, 250));
        }

        private void DeleteCard(TouchCardItem card)
        {
            var confirm = MessageBox.Show(
                $"'{card.CardTitle}' 메뉴 카드를 삭제하시겠습니까?",
                "메뉴 삭제 확인",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            _boardData.Cards.Remove(card);
            TouchPadBoardStore.Save(_boardData);
            BuildCategoryTabs();
            RenderCardGrid();
            TxtStatusToast.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_1b95a6e5"], card.CardTitle);
            TxtStatusToast.Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113));
        }

        private void MoveCard(TouchCardItem card, int delta)
        {
            int curIdx = _boardData.Cards.IndexOf(card);
            int targetIdx = curIdx + delta;
            if (curIdx >= 0 && targetIdx >= 0 && targetIdx < _boardData.Cards.Count)
            {
                _boardData.Cards.RemoveAt(curIdx);
                _boardData.Cards.Insert(targetIdx, card);
                TouchPadBoardStore.Save(_boardData);
                RenderCardGrid();
            }
        }

        private void RenderCardGrid()
        {
            CardGridPanel.Children.Clear();
            bool isEditMode = BtnEditMode.IsChecked == true;

            if (BtnRestoreDefaults != null)
            {
                BtnRestoreDefaults.Visibility = (isEditMode || _boardData.Cards.Count == 0)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }

            string query = TxtSearchCard?.Text?.Trim() ?? "";
            var filtered = _boardData.Cards.Where(c =>
                (_selectedCategory == "전체" || c.Category == _selectedCategory) &&
                (string.IsNullOrEmpty(query) ||
                 (c.CardTitle?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                 (TouchPadBoardStore.TranslateDefaultText(c.CardTitle)?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                 (c.Category?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                 (TouchPadBoardStore.TranslateDefaultText(c.Category)?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                 (c.PrintHeader?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                 (TouchPadBoardStore.TranslateDefaultText(c.PrintHeader)?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                 (c.PrintBody?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                 (c.BarcodeValue?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0))).ToList();

            foreach (var card in filtered)
            {
                Color baseColor;
                try
                {
                    baseColor = (Color)ColorConverter.ConvertFromString(card.CardColorHex);
                }
                catch
                {
                    baseColor = Color.FromRgb(37, 99, 235);
                }

                Color hoverColor = Color.FromRgb(
                    (byte)Math.Min(255, baseColor.R + 18),
                    (byte)Math.Min(255, baseColor.G + 18),
                    (byte)Math.Min(255, baseColor.B + 18));

                var cardCtx = new ContextMenu();
                var miEdit = new MenuItem { Header = "✎ 메뉴 카드 설정 수정" };
                miEdit.Click += (s, e) => OpenEditCardDialog(card);
                cardCtx.Items.Add(miEdit);

                if (!string.IsNullOrWhiteSpace(card.LinkedLbmPath) && File.Exists(card.LinkedLbmPath))
                {
                    var miOpenDesigner = new MenuItem { Header = "🎨 연결된 라벨 디자인 바로 편집" };
                    miOpenDesigner.Click += (s, e) => OpenLinkedLbmInEditor(card);
                    cardCtx.Items.Add(miOpenDesigner);
                }

                var miDup = new MenuItem { Header = "📋 메뉴 복제" };
                miDup.Click += (s, e) => DuplicateCard(card);
                var miLeft = new MenuItem { Header = "◀ 앞으로 이동" };
                miLeft.Click += (s, e) => MoveCard(card, -1);
                var miRight = new MenuItem { Header = "▶ 뒤로 이동" };
                miRight.Click += (s, e) => MoveCard(card, 1);
                var miDel = new MenuItem { Header = "🗑 메뉴 삭제" };
                miDel.Click += (s, e) => DeleteCard(card);

                cardCtx.Items.Add(miDup);
                cardCtx.Items.Add(new Separator());
                cardCtx.Items.Add(miLeft);
                cardCtx.Items.Add(miRight);
                cardCtx.Items.Add(new Separator());
                cardCtx.Items.Add(miDel);

                bool isBeingDragged = _isLiveDragging && card == _draggingCard;
                var cardBorder = new Border
                {
                    Width = 212,
                    Height = 132,
                    Margin = new Thickness(7),
                    CornerRadius = new CornerRadius(12),
                    Background = new SolidColorBrush(baseColor),
                    Opacity = isBeingDragged ? 0.22 : 1.0,
                    BorderThickness = new Thickness(isEditMode ? 2 : 1),
                    BorderBrush = isBeingDragged
                        ? new SolidColorBrush(Color.FromRgb(56, 189, 248))
                        : (isEditMode
                            ? new SolidColorBrush(Color.FromRgb(250, 204, 21))
                            : new SolidColorBrush(Color.FromArgb(75, 255, 255, 255))),
                    Cursor = isEditMode ? Cursors.SizeAll : Cursors.Hand,
                    Tag = card,
                    ContextMenu = cardCtx,
                    Effect = new System.Windows.Media.Effects.DropShadowEffect
                    {
                        BlurRadius = 14,
                        ShadowDepth = 3,
                        Opacity = 0.32,
                        Color = Colors.Black
                    }
                };

                var innerGrid = new Grid { Margin = new Thickness(13, 10, 13, 10) };
                innerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                innerGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                innerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                // 상단 카테고리 배지 & 빠른 편집/액션 바
                var topBar = new DockPanel();
                var catBadge = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(55, 0, 0, 0)),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(6, 2, 6, 2),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Child = new TextBlock
                    {
                        Text = string.IsNullOrWhiteSpace(card.Category)
                            ? BarcodePrint.Services.LocalizationService.Instance["TouchCatGeneral"]
                            : TouchPadBoardStore.TranslateDefaultText(card.Category),
                        FontSize = 10,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = new SolidColorBrush(Color.FromArgb(235, 255, 255, 255))
                    }
                };
                topBar.Children.Add(catBadge);

                var actionBar = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Opacity = isEditMode ? 1.0 : 0.0,
                    IsHitTestVisible = true
                };

                if (isEditMode)
                {
                    actionBar.Children.Add(CreateCardActionIconButton("◀", Color.FromRgb(30, 41, 59), "앞으로 이동", () => MoveCard(card, -1)));
                    actionBar.Children.Add(CreateCardActionIconButton("▶", Color.FromRgb(30, 41, 59), "뒤로 이동", () => MoveCard(card, 1)));
                    actionBar.Children.Add(CreateCardActionIconButton("📋", Color.FromRgb(37, 99, 235), "메뉴 복제", () => DuplicateCard(card)));
                    actionBar.Children.Add(CreateCardActionIconButton("✕", Color.FromRgb(220, 38, 38), "메뉴 삭제", () => DeleteCard(card)));
                }
                else
                {
                    actionBar.Children.Add(CreateCardActionIconButton("✎", Color.FromArgb(150, 15, 23, 42), "메뉴 수정 (또는 우클릭)", () => OpenEditCardDialog(card)));
                    actionBar.Children.Add(CreateCardActionIconButton("✕", Color.FromArgb(150, 185, 28, 28), "메뉴 삭제", () => DeleteCard(card)));
                }

                topBar.Children.Add(actionBar);
                Grid.SetRow(topBar, 0);
                innerGrid.Children.Add(topBar);

                // 중앙 타이틀 + 요약 미리보기
                var contentStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 0, 2) };
                string dispCardTitle = TouchPadBoardStore.TranslateDefaultText(card.CardTitle);
                contentStack.Children.Add(new TextBlock
                {
                    Text = dispCardTitle,
                    FontSize = 14.5,
                    FontWeight = FontWeights.Bold,
                    TextWrapping = TextWrapping.Wrap,
                    MaxHeight = 42,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = Brushes.White
                });

                string dispHeader = TouchPadBoardStore.TranslateDefaultText(card.PrintHeader);
                string dispBody = TouchPadBoardStore.TranslateDefaultText(card.PrintBody);
                string previewLine = !string.IsNullOrWhiteSpace(dispHeader)
                    ? dispHeader
                    : (dispBody ?? "").Replace("\r\n", " · ").Replace("\n", " · ");
                if (!string.IsNullOrWhiteSpace(previewLine))
                {
                    contentStack.Children.Add(new TextBlock
                    {
                        Text = previewLine,
                        FontSize = 11,
                        Foreground = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255)),
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        Margin = new Thickness(0, 3, 0, 0)
                    });
                }
                Grid.SetRow(contentStack, 1);
                innerGrid.Children.Add(contentStack);

                // 하단 용지 규격 & 전용 프린터 / 기본 매수
                var locCard = BarcodePrint.Services.LocalizationService.Instance;
                string copiesInfo = card.DefaultCopies > 1 ? string.Format(locCard["TouchCardSheetsSuffixFmt"], card.DefaultCopies) : "";
                string printerTag = !string.IsNullOrWhiteSpace(card.TargetPrinterName) ? $" · 🖨️{card.TargetPrinterName}" : "";
                var footerTb = new TextBlock
                {
                    Text = isEditMode
                        ? $"{card.PaperWidthMm:0}×{card.PaperHeightMm:0}mm{copiesInfo}{locCard["TouchCardEditHint"]}"
                        : $"{card.PaperWidthMm:0}×{card.PaperHeightMm:0}mm{copiesInfo}{printerTag}",
                    FontSize = 10.5,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255))
                };
                Grid.SetRow(footerTb, 2);
                innerGrid.Children.Add(footerTb);

                cardBorder.Child = innerGrid;

                cardBorder.MouseEnter += (s, e) =>
                {
                    if (_isLiveDragging) return;
                    cardBorder.Background = new SolidColorBrush(hoverColor);
                    if (!isEditMode) actionBar.Opacity = 1.0;
                };
                cardBorder.MouseLeave += (s, e) =>
                {
                    if (_isLiveDragging) return;
                    cardBorder.Background = new SolidColorBrush(baseColor);
                    if (!isEditMode) actionBar.Opacity = 0.0;
                };

                if (isEditMode)
                {
                    cardBorder.PreviewMouseLeftButtonDown += (s, e) =>
                    {
                        if (IsVisualDescendantOf(e.OriginalSource as DependencyObject, actionBar))
                        {
                            _dragStartPoint = null;
                            _draggingCard = null;
                            _dragSourceBorder = null;
                            return;
                        }
                        _dragStartPoint = e.GetPosition(DragOverlayCanvas);
                        _dragPointerOffset = e.GetPosition(cardBorder);
                        _draggingCard = card;
                        _dragSourceBorder = cardBorder;
                        _suppressNextCardClick = false;
                    };
                }

                cardBorder.MouseLeftButtonUp += async (s, e) =>
                {
                    if (BtnEditMode.IsChecked == true)
                    {
                        if (_suppressNextCardClick)
                        {
                            _suppressNextCardClick = false;
                            return;
                        }
                        OpenEditCardDialog(card);
                    }
                    else
                    {
                        await PrintCardImmediatelyAsync(card);
                    }
                };

                CardGridPanel.Children.Add(cardBorder);
            }

            // 그리드 마지막에 '+ 새 메뉴 추가' 타일 항상 표시
            var addTile = new Border
            {
                Width = 212,
                Height = 132,
                Margin = new Thickness(6),
                CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                BorderThickness = new Thickness(1.5),
                Cursor = Cursors.Hand,
                ToolTip = "클릭하여 새 터치 메뉴 카드를 추가합니다."
            };
            var addStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            addStack.Children.Add(new TextBlock
            {
                Text = BarcodePrint.Services.LocalizationService.Instance["TouchAddNewMenu"],
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 4)
            });
            addStack.Children.Add(new TextBlock
            {
                Text = _selectedCategory == "전체"
                    ? BarcodePrint.Services.LocalizationService.Instance["TouchAddNewMenuSub"]
                    : string.Format(BarcodePrint.Services.LocalizationService.Instance["TouchAddToCatFmt"], _selectedCategory),
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                HorizontalAlignment = HorizontalAlignment.Center
            });
            addTile.Child = addStack;
            addTile.MouseEnter += (s, e) => addTile.Background = new SolidColorBrush(Color.FromRgb(51, 65, 85));
            addTile.MouseLeave += (s, e) => addTile.Background = new SolidColorBrush(Color.FromRgb(30, 41, 59));
            addTile.MouseLeftButtonUp += (s, e) => OnAddCardClick(s, new RoutedEventArgs());

            CardGridPanel.Children.Add(addTile);
        }

        private int ResolvePrintCopies(TouchCardItem card)
        {
            if (RbQty1.IsChecked == true) return 1;
            if (RbQty2.IsChecked == true) return 2;
            if (RbQty5.IsChecked == true) return 5;
            if (RbQty10.IsChecked == true) return 10;
            return Math.Max(1, card.DefaultCopies);
        }

        private static bool IsVisualDescendantOf(DependencyObject child, DependencyObject ancestor)
        {
            while (child != null)
            {
                if (ReferenceEquals(child, ancestor)) return true;
                child = VisualTreeHelper.GetParent(child);
            }
            return false;
        }

        private static System.Drawing.Bitmap ApplyOffsetIfNeeded(System.Drawing.Bitmap src, double offsetXMm, double offsetYMm, int dpi)
        {
            if (src == null || (Math.Abs(offsetXMm) < 0.05 && Math.Abs(offsetYMm) < 0.05)) return src;
            double dpmm = Math.Max(203, dpi) / 25.4;
            int dx = (int)Math.Round(offsetXMm * dpmm);
            int dy = (int)Math.Round(offsetYMm * dpmm);
            var shifted = new System.Drawing.Bitmap(src.Width, src.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = System.Drawing.Graphics.FromImage(shifted))
            {
                g.Clear(System.Drawing.Color.White);
                g.DrawImageUnscaled(src, dx, dy);
            }
            src.Dispose();
            return shifted;
        }

        private async Task PrintCardImmediatelyAsync(TouchCardItem card)
        {
            if (_isPrintingCard) return;

            string printer = !string.IsNullOrWhiteSpace(card.TargetPrinterName)
                ? card.TargetPrinterName
                : CboPrinters.SelectedItem?.ToString();
            if (string.IsNullOrWhiteSpace(printer))
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_e7138cfd"], BarcodePrint.Services.LocalizationService.Instance["TouchMsgSelectPrinterTitle"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!EnsureCanExecuteOrShowPurchase()) return;

            TouchPrinterProfile profile = null;
            if (_boardData.PrinterProfiles != null && _boardData.PrinterProfiles.TryGetValue(printer, out var foundProfile))
            {
                profile = foundProfile;
            }

            _isPrintingCard = true;
            try
            {
                int copies = ResolvePrintCopies(card);
                Func<string, bool> containsSerialMacro = s =>
                    !string.IsNullOrEmpty(s) && (
                        s.Contains("{{일련번호}}") ||
                        s.IndexOf("{{COUNT}}", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        s.IndexOf("{{SERIAL}}", StringComparison.OrdinalIgnoreCase) >= 0);

                bool hasSerialMacro =
                    containsSerialMacro(card.PrintHeader) ||
                    containsSerialMacro(card.PrintBody) ||
                    containsSerialMacro(card.PrintFooter) ||
                    containsSerialMacro(card.BarcodeValue);

                int dpi = (profile != null && profile.Dpi > 0) ? profile.Dpi : AddonPrintHelper.GetTargetPrinterDpi(printer);
                bool isContinuous = profile?.IsContinuous ?? false;
                bool? useRibbon = profile?.UseThermalRibbon;
                bool? useCutter = profile?.UseCutter;
                double offX = profile?.OffsetXMm ?? 0.0;
                double offY = profile?.OffsetYMm ?? 0.0;

                string displayCardTitle = TouchPadBoardStore.TranslateDefaultText(card.CardTitle);
                TxtStatusToast.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_8e6b9080"], displayCardTitle, printer, copies);
                TxtStatusToast.Foreground = new SolidColorBrush(Color.FromRgb(250, 204, 21));

                string err = "";
                bool ok = false;
                if (hasSerialMacro && copies > 1)
                {
                    var serials = new List<int>(copies);
                    for (int i = 0; i < copies; i++)
                    {
                        serials.Add(TouchPadBoardStore.NextDailySerial(_boardData));
                    }
                    ok = await Task.Run(() =>
                    {
                        foreach (int sNum in serials)
                        {
                            using (var bmp = ApplyOffsetIfNeeded(TouchCardRenderEngine.RenderCardToBitmap(card, sNum, dpi, _boardData), offX, offY, dpi))
                            {
                                if (!AddonPrintHelper.PrintLabelBitmap(
                                    printer, bmp, card.PaperWidthMm, card.PaperHeightMm,
                                    1, isContinuous: isContinuous, useRibbon: useRibbon, useCutter: useCutter,
                                    preferTsplDirect: true, out err))
                                {
                                    return false;
                                }
                            }
                        }
                        return true;
                    });
                }
                else
                {
                    int serial = TouchPadBoardStore.NextDailySerial(_boardData);
                    ok = await Task.Run(() =>
                    {
                        using (var bmp = ApplyOffsetIfNeeded(TouchCardRenderEngine.RenderCardToBitmap(card, serial, dpi, _boardData), offX, offY, dpi))
                        {
                            return AddonPrintHelper.PrintLabelBitmap(
                                printer, bmp, card.PaperWidthMm, card.PaperHeightMm,
                                copies, isContinuous: isContinuous, useRibbon: useRibbon, useCutter: useCutter,
                                preferTsplDirect: true, out err);
                        }
                    });
                }

                RefreshSerialButtonText();

                if (ok)
                {
                    _licenseService.TryConsumeTicket(AddonModuleType.QuickTouchPad, out _);
                    RefreshLicenseBanner();
                    TxtStatusToast.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_b45fd545"], DateTime.Now, displayCardTitle, printer, copies);
                    TxtStatusToast.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
                }
                else
                {
                    TxtStatusToast.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_91f7aedd"], err);
                    TxtStatusToast.Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113));
                }
            }
            finally
            {
                _isPrintingCard = false;
            }
        }

        private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
        {
            bool hasText = !string.IsNullOrEmpty(TxtSearchCard?.Text);
            if (TxtSearchPlaceholder != null)
            {
                TxtSearchPlaceholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
            }
            if (BtnClearSearch != null)
            {
                BtnClearSearch.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
            }
            if (_isInitializingUi) return;
            RenderCardGrid();
        }

        private void OnClearSearchClick(object sender, RoutedEventArgs e)
        {
            TxtSearchCard.Text = "";
            TxtSearchCard.Focus();
        }

        private void OnResetSerialClick(object sender, RoutedEventArgs e)
        {
            var loc = BarcodePrint.Services.LocalizationService.Instance;
            if (MessageBox.Show(loc["TouchMsgResetSerialConfirm"], loc["TouchMsgResetSerialTitle"], MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                _boardData.SerialDateKey = DateTime.Now.ToString("yyyy-MM-dd");
                _boardData.DailySerialCounter = 0;
                TouchPadBoardStore.Save(_boardData);
                RefreshSerialButtonText();
                TxtStatusToast.Text = loc["TouchToastSerialReset"];
                TxtStatusToast.Foreground = new SolidColorBrush(Color.FromRgb(96, 165, 250));
            }
        }

        private void OnRestoreDefaultsClick(object sender, RoutedEventArgs e)
        {
            var loc = BarcodePrint.Services.LocalizationService.Instance;
            if (MessageBox.Show(loc["TouchMsgRestoreDefaultsConfirm"], loc["TouchMsgRestoreDefaultsTitle"], MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                _boardData = TouchPadBoardStore.CreateDefaultData();
                TouchPadBoardStore.Save(_boardData);
                _selectedCategory = "전체";
                RefreshSerialButtonText();
                BuildCategoryTabs();
                RenderCardGrid();
                TxtStatusToast.Text = loc["TouchToastDefaultsRestored"];
                TxtStatusToast.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
            }
        }

        private void OnResetAllTouchPadClick(object sender, RoutedEventArgs e)
        {
            var confirm = MessageBox.Show(
                "터치 패드의 모든 메뉴 카드, 사용자 카테고리, 프린터별 개별 설정 및 일련번호를 완전히 초기화하시겠습니까?\n\n※ 이 작업은 되돌릴 수 없습니다. 필요하면 먼저 [설정 내보내기(.lmpad)]로 백업해 주세요.",
                "터치 패드 전체 초기화",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);

            if (confirm != MessageBoxResult.Yes) return;

            _boardData = TouchPadBoardStore.CreateDefaultData();
            _boardData.Cards.Clear();
            _boardData.PrinterProfiles.Clear();
            _boardData.DailySerialCounter = 1;
            TouchPadBoardStore.Save(_boardData);

            _selectedCategory = "전체";
            if (TxtSearchCard != null) TxtSearchCard.Text = "";
            if (BtnEditMode != null) BtnEditMode.IsChecked = false;

            RefreshSerialButtonText();
            BuildCategoryTabs();
            RenderCardGrid();
            TxtStatusToast.Text = BarcodePrint.Services.LocalizationService.Instance["TouchToastAllReset"];
            TxtStatusToast.Foreground = new SolidColorBrush(Color.FromRgb(251, 191, 36));
        }

        private void OnBatchResizeCardsClick(object sender, RoutedEventArgs e)
        {
            if (_boardData?.Cards == null || _boardData.Cards.Count == 0)
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_c2ce4984"], BarcodePrint.Services.LocalizationService.Instance["Loc_9750ba73"], MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            int totalCount = _boardData.Cards.Count;
            int catCount = string.Equals(_selectedCategory, "전체", StringComparison.OrdinalIgnoreCase)
                ? totalCount
                : _boardData.Cards.Count(c => string.Equals(c.Category, _selectedCategory, StringComparison.OrdinalIgnoreCase));

            var dlg = new Window
            {
                Title = "📐 터치 카드 용지 규격 일괄 변경",
                Width = 420,
                Height = 335,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = ResolveOwnerWindow(),
                ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                FontFamily = this.FontFamily
            };

            var root = new StackPanel { Margin = new Thickness(18) };
            root.Children.Add(new TextBlock
            {
                Text = "변경할 라벨 용지 규격 (mm)",
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
                Margin = new Thickness(0, 0, 0, 8)
            });

            var tbW = new TextBox { Text = "50", Height = 30, Padding = new Thickness(6, 2, 6, 2), VerticalContentAlignment = VerticalAlignment.Center, FontWeight = FontWeights.Bold };
            var tbH = new TextBox { Text = "30", Height = 30, Padding = new Thickness(6, 2, 6, 2), VerticalContentAlignment = VerticalAlignment.Center, FontWeight = FontWeights.Bold };

            // 인기 규격 프리셋 버튼
            var presetWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var presets = new (string label, double w, double h)[]
            {
                ("40×30", 40, 30), ("50×30", 50, 30), ("50×40", 50, 40),
                ("60×40", 60, 40), ("70×50", 70, 50), ("80×50", 80, 50), ("100×75", 100, 75)
            };
            foreach (var p in presets)
            {
                var chip = new Button
                {
                    Content = p.label,
                    Padding = new Thickness(8, 3, 8, 3),
                    Margin = new Thickness(0, 0, 5, 5),
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Background = new SolidColorBrush(Color.FromRgb(239, 246, 255)),
                    Foreground = new SolidColorBrush(Color.FromRgb(29, 78, 216)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(191, 219, 254)),
                    BorderThickness = new Thickness(1),
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                double pw = p.w, ph = p.h;
                chip.Click += (s2, e2) => { tbW.Text = pw.ToString("0"); tbH.Text = ph.ToString("0"); };
                presetWrap.Children.Add(chip);
            }
            root.Children.Add(presetWrap);

            // 가로 x 세로 입력 행
            var dimGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            dimGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            dimGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            dimGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var wPanel = new DockPanel();
            wPanel.Children.Add(new TextBlock { Text = "가로(mm) ", FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)), VerticalAlignment = VerticalAlignment.Center });
            wPanel.Children.Add(tbW);
            Grid.SetColumn(wPanel, 0);
            dimGrid.Children.Add(wPanel);

            var xLbl = new TextBlock { Text = "×", FontSize = 14, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(xLbl, 1);
            dimGrid.Children.Add(xLbl);

            var hPanel = new DockPanel();
            hPanel.Children.Add(new TextBlock { Text = "세로(mm) ", FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)), VerticalAlignment = VerticalAlignment.Center });
            hPanel.Children.Add(tbH);
            Grid.SetColumn(hPanel, 2);
            dimGrid.Children.Add(hPanel);
            root.Children.Add(dimGrid);

            // 적용 대상 범위
            var rbScopeAll = new RadioButton { Content = $"전체 카드 ({totalCount}개)", IsChecked = true, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) };
            var rbScopeCat = new RadioButton
            {
                Content = $"현재 카테고리 '{_selectedCategory}' 만 ({catCount}개)",
                IsEnabled = !string.Equals(_selectedCategory, "전체", StringComparison.OrdinalIgnoreCase),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 10)
            };
            root.Children.Add(rbScopeAll);
            root.Children.Add(rbScopeCat);

            // 서식(.lbm) 연결 카드 포함 옵션
            var chkIncludeLbm = new CheckBox
            {
                Content = "라벨 서식(.lbm) 연결 카드도 포함 (원본 비율 유지 자동 맞춤)",
                IsChecked = true,
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                Margin = new Thickness(0, 0, 0, 14)
            };
            root.Children.Add(chkIncludeLbm);

            // 하단 버튼
            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var btnCancel = new Button { Content = "취소", Width = 78, Height = 32, Margin = new Thickness(0, 0, 8, 0) };
            btnCancel.Click += (s2, e2) => { dlg.DialogResult = false; dlg.Close(); };
            var btnApply = new Button
            {
                Content = "일괄 적용",
                Width = 96,
                Height = 32,
                IsDefault = true,
                Background = new SolidColorBrush(Color.FromRgb(16, 185, 129)),
                Foreground = System.Windows.Media.Brushes.White,
                FontWeight = FontWeights.Bold,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            btnApply.Click += (s2, e2) =>
            {
                if (!double.TryParse(tbW.Text, out double wv) || wv < 15 || wv > 210 ||
                    !double.TryParse(tbH.Text, out double hv) || hv < 10 || hv > 300)
                {
                    MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_91fc4ecf"], BarcodePrint.Services.LocalizationService.Instance["Loc_d6c530f0"], MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                dlg.DialogResult = true;
                dlg.Close();
            };
            btnRow.Children.Add(btnCancel);
            btnRow.Children.Add(btnApply);
            root.Children.Add(btnRow);

            dlg.Content = root;
            if (dlg.ShowDialog() != true) return;

            double newW = double.Parse(tbW.Text);
            double newH = double.Parse(tbH.Text);
            bool onlyCurrentCat = rbScopeCat.IsChecked == true;
            bool includeLbm = chkIncludeLbm.IsChecked == true;

            int updated = 0;
            foreach (var card in _boardData.Cards)
            {
                if (onlyCurrentCat && !string.Equals(card.Category, _selectedCategory, StringComparison.OrdinalIgnoreCase))
                    continue;
                bool hasLbm = !string.IsNullOrWhiteSpace(card.LinkedLbmPath);
                if (hasLbm && !includeLbm)
                    continue;

                card.PaperWidthMm = newW;
                card.PaperHeightMm = newH;
                updated++;
            }

            if (updated > 0)
            {
                TouchPadBoardStore.Save(_boardData);
                RenderCardGrid();
                TxtStatusToast.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_720a2076"], updated, newW, newH);
                TxtStatusToast.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
            }
            else
            {
                TxtStatusToast.Text = BarcodePrint.Services.LocalizationService.Instance["Loc_bf0e8b7c"];
            }
        }

        private void OnEditModeChanged(object sender, RoutedEventArgs e)
        {
            bool edit = BtnEditMode.IsChecked == true;
            var loc = BarcodePrint.Services.LocalizationService.Instance;
            TxtStatusToast.Text = edit
                ? loc["TouchToastEditModeHint"]
                : loc["UI_cf742819"];
            TxtStatusToast.Foreground = edit
                ? new SolidColorBrush(Color.FromRgb(251, 191, 36))
                : new SolidColorBrush(Color.FromRgb(52, 211, 153));
            RenderCardGrid();
        }

        private void OnAddCardClick(object sender, RoutedEventArgs e)
        {
            if (_boardData.PrinterProfiles == null)
            {
                _boardData.PrinterProfiles = new Dictionary<string, TouchPrinterProfile>(StringComparer.OrdinalIgnoreCase);
            }
            var dlg = new TouchCardEditDialog(null, _boardData.Categories, _selectedCategory, _boardData.PrinterProfiles, CboPrinters.SelectedItem?.ToString(), _boardData)
            {
                Owner = ResolveOwnerWindow()
            };
            if (dlg.ShowDialog() == true && !dlg.IsDeleteRequested)
            {
                _boardData.Cards.Add(dlg.Card);
                if (!string.IsNullOrWhiteSpace(dlg.Card.Category) && !_boardData.Categories.Contains(dlg.Card.Category))
                {
                    _boardData.Categories.Add(dlg.Card.Category);
                }
                _selectedCategory = dlg.Card.Category;
                TouchPadBoardStore.Save(_boardData);
                BuildCategoryTabs();
                RenderCardGrid();
                TxtStatusToast.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_1cdada32"], TouchPadBoardStore.TranslateDefaultText(dlg.Card.CardTitle), TouchPadBoardStore.TranslateDefaultText(dlg.Card.Category));
                TxtStatusToast.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
            }
        }

        private void OnExportBoardClick(object sender, RoutedEventArgs e)
        {
            var sfd = new SaveFileDialog { Filter = "터치 패드 설정 (*.lmpad)|*.lmpad", FileName = "LabelMaster_TouchPad.lmpad" };
            if (sfd.ShowDialog() == true)
            {
                File.WriteAllText(sfd.FileName, JsonConvert.SerializeObject(_boardData, Formatting.Indented));
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_21a95007"], BarcodePrint.Services.LocalizationService.Instance["Loc_1ec962d6"], MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void OnImportBoardClick(object sender, RoutedEventArgs e)
        {
            var ofd = new OpenFileDialog { Filter = "터치 패드 설정 (*.lmpad)|*.lmpad" };
            if (ofd.ShowDialog() == true)
            {
                try
                {
                    var imported = JsonConvert.DeserializeObject<TouchPadData>(File.ReadAllText(ofd.FileName));
                    if (imported?.Cards != null)
                    {
                        _boardData = imported;
                        TouchPadBoardStore.Save(_boardData);
                        _selectedCategory = "전체";
                        RefreshSerialButtonText();
                        BuildCategoryTabs();
                        RenderCardGrid();
                        MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_8294f45f"], _boardData.Cards.Count), BarcodePrint.Services.LocalizationService.Instance["Loc_4cd9a045"], MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_30f3519b"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"], MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }
}
