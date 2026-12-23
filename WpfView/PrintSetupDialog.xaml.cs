using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using BarcodePrint.Model;
using BarcodePrint.ViewModel;

namespace BarcodePrint.WpfView
{
    /// <summary>
    /// 안드로이드 / iOS / Mac과 완벽히 동일한 구조의 라벨 인쇄 설정 모달 다이얼로그
    /// </summary>
    public partial class PrintSetupDialog : Window
    {
        private readonly MainViewModel _vm;
        private bool _isAdvancedExpanded = false;

        public PrintSetupDialog(MainViewModel viewModel)
        {
            InitializeComponent();
            _vm = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            DataContext = _vm;

            Loaded += OnWindowLoaded;
            PreviewKeyDown += OnWindowPreviewKeyDown;
            MouseDown += (s, e) =>
            {
                if (e.ChangedButton == MouseButton.Left)
                {
                    DragMove();
                }
            };
        }

        private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                OnStartPrintClick(BtnStartPrint, new RoutedEventArgs());
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                OnCloseClick(null, null);
            }
        }

        private bool _isInitializingPrinters = false;

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            // 1. 프린터 목록 로드 및 현재 선택 프린터 동기화
            LoadPrintersIntoCombo();

            // 2. 인쇄 매수 초기화 (현재 세션의 마지막 인쇄 매수 유지)
            int defaultCopies = Math.Max(1, _vm.SinglePrintCopies);
            TxtCopies.Text = defaultCopies.ToString();

            // 3. 인쇄 방향 초기화
            int rot = _vm.CurrentTemplate != null ? _vm.CurrentTemplate.Rotation : _vm.LabelRotationAngle;
            switch (rot)
            {
                case 90: CboRotation.SelectedIndex = 1; break;
                case 180: CboRotation.SelectedIndex = 2; break;
                case 270: CboRotation.SelectedIndex = 3; break;
                default: CboRotation.SelectedIndex = 0; break;
            }

            // 4. 엑셀 연동 인쇄 범위 카드 초기화
            if (_vm.IsExcelFileLoaded && _vm.Records != null && _vm.Records.Count > 0)
            {
                BorderExcelPrintRange.Visibility = Visibility.Visible;
                int totalRows = _vm.Records.Count;
                TxtExcelTotalInfo.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_3df66f65"], totalRows);

                RbExcelAll.Content = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_217e0f7c"], totalRows, totalRows);
                int curPreviewRow = _vm.CurrentPreviewIndex > 0 ? _vm.CurrentPreviewIndex : 1;
                RbExcelCurrent.Content = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_90b35c63"], curPreviewRow);

                TxtRangeStart.Text = "1";
                TxtRangeEnd.Text = totalRows.ToString();
            }
            else
            {
                BorderExcelPrintRange.Visibility = Visibility.Collapsed;
            }

            // 4-2. 다중 페이지 인쇄 범위 카드 초기화 (엑셀 모드가 아니고 2페이지 이상일 때)
            if (BorderExcelPrintRange.Visibility != Visibility.Visible && _vm.HasMultiplePages)
            {
                BorderTemplatePageRange.Visibility = Visibility.Visible;
                int totalPages = _vm.TotalPageCount;
                TxtTemplatePageTotalInfo.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["PdfTotalPagesFmt"], totalPages);
                RbPageAll.Content = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_1372687b"], totalPages, totalPages);
                RbPageCurrent.Content = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_d685dde3"], _vm.CurrentPageNumber);
                TxtPageRangeStart.Text = "1";
                TxtPageRangeEnd.Text = totalPages.ToString();
            }
            else
            {
                BorderTemplatePageRange.Visibility = Visibility.Collapsed;
            }

            // 4-3. 다중 행·열 용지 배열 안내 표시 (다중 배열일 때만)
            if (_vm.IsMultiLabelLayout)
            {
                BorderMultiLayoutInfo.Visibility = Visibility.Visible;
                TxtMultiLayoutSummary.Text = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_dbb7b5b1"], _vm.LabelColumns, _vm.LabelRows, _vm.GetTotalSheetWidthMm(), _vm.GetTotalSheetHeightMm());
            }
            else
            {
                BorderMultiLayoutInfo.Visibility = Visibility.Collapsed;
            }

            // 5. 인쇄 방식 & 센서 유형 & 인쇄 후 동작 초기화
            CboPrintMethod.SelectedIndex = _vm.IsRibbon ? 1 : 0;
            if (_vm.PaperType == "BLINE" || string.Equals(_vm.PaperType, "BLACK_MARK", StringComparison.OrdinalIgnoreCase))
            {
                CboPaperSensor.SelectedIndex = 1;
            }
            else if (_vm.PaperType == "CONTINUOUS")
            {
                CboPaperSensor.SelectedIndex = 2;
            }
            else
            {
                CboPaperSensor.SelectedIndex = 0;
            }

            if (CboPostPrintAction != null)
            {
                string postAct = _vm.PostPrintAction ?? "DEFAULT";
                int postIdx = 0;
                for (int i = 0; i < CboPostPrintAction.Items.Count; i++)
                {
                    if ((CboPostPrintAction.Items[i] as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString() == postAct)
                    {
                        postIdx = i;
                        break;
                    }
                }
                CboPostPrintAction.SelectedIndex = postIdx;
            }

            // 6. 고급 옵션 목록 채우기 (속도 & 농도)
            CboSpeed.Items.Clear();
            CboSpeed.Items.Add("2.0 ips");
            CboSpeed.Items.Add("3.0 ips");
            CboSpeed.Items.Add("4.0 ips");
            CboSpeed.Items.Add("5.0 ips");
            CboSpeed.Items.Add("6.0 ips");
            CboSpeed.Items.Add("7.0 ips");
            CboSpeed.Items.Add("8.0 ips");

            int speed = _vm.PrintSpeed;
            int speedIdx = (speed >= 2 && speed <= 8) ? speed - 2 : 2;
            CboSpeed.SelectedIndex = speedIdx;

            var loc = Services.LocalizationService.Instance;
            CboDarkness.Items.Clear();
            CboDarkness.Items.Add(string.Format(loc["PrintDarknessLightFmt"], 1));
            for (int i = 2; i <= 14; i++)
            {
                if (i == 8)
                {
                    CboDarkness.Items.Add(string.Format(loc["PrintDarknessStdFmt"], 8));
                }
                else
                {
                    CboDarkness.Items.Add(string.Format(loc["PrintDarknessLevelFmt"], i));
                }
            }
            CboDarkness.Items.Add(string.Format(loc["PrintDarknessDarkFmt"], 15));

            int dark = _vm.PrintDarkness;
            int darkIdx = (dark >= 1 && dark <= 15) ? dark - 1 : 7;
            CboDarkness.SelectedIndex = darkIdx;

            // 7. 용지 간격 / 피드 오프셋 / 수동 DPI / XY 오프셋
            TxtGapHeight.Text = _vm.GapHeight.ToString(System.Globalization.CultureInfo.InvariantCulture);
            TxtFeedOffset.Text = _vm.BlineOffset.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            CboPrinterDpi.SelectedIndex = _vm.PrinterDpi == 203 ? 1 : (_vm.PrinterDpi == 300 ? 2 : 0);
            TxtOffsetX.Text = _vm.PrinterOffsetX.ToString();
            TxtOffsetY.Text = _vm.PrinterOffsetY.ToString();

            // 8. 팝업 오픈 즉시 엔터 키 인쇄를 위한 기본 포커스 설정
            Dispatcher.BeginInvoke(new Action(() =>
            {
                BtnStartPrint?.Focus();
            }), System.Windows.Threading.DispatcherPriority.Input);
        }

        private void LoadPrintersIntoCombo()
        {
            _isInitializingPrinters = true;
            try
            {
                var printers = new List<string>();
                if (_vm.AvailablePrinters != null && _vm.AvailablePrinters.Count > 0)
                {
                    printers.AddRange(_vm.AvailablePrinters.Where(p => !string.IsNullOrWhiteSpace(p)));
                }

                // 시스템 설치 프린터 목록 병합
                foreach (string sysPrinter in System.Drawing.Printing.PrinterSettings.InstalledPrinters)
                {
                    if (!string.IsNullOrWhiteSpace(sysPrinter) && !printers.Contains(sysPrinter))
                    {
                        printers.Add(sysPrinter);
                    }
                }

                if (!string.IsNullOrWhiteSpace(_vm.SelectedPrinterName) && !printers.Contains(_vm.SelectedPrinterName))
                {
                    printers.Insert(0, _vm.SelectedPrinterName);
                }

                CboTargetPrinter.ItemsSource = printers;
                if (!string.IsNullOrWhiteSpace(_vm.SelectedPrinterName) && printers.Contains(_vm.SelectedPrinterName))
                {
                    CboTargetPrinter.SelectedItem = _vm.SelectedPrinterName;
                }
                else if (printers.Count > 0)
                {
                    CboTargetPrinter.SelectedIndex = 0;
                    _vm.SelectedPrinterName = printers[0];
                }
            }
            finally
            {
                _isInitializingPrinters = false;
            }
        }

        private void OnTargetPrinterSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (_isInitializingPrinters) return;
            if (CboTargetPrinter.SelectedItem is string selected && !string.IsNullOrWhiteSpace(selected))
            {
                _vm.SelectedPrinterName = selected;
                _vm.TargetPrinterName = selected;
            }
        }

        private void OnRefreshPrintersClick(object sender, RoutedEventArgs e)
        {
            LoadPrintersIntoCombo();
        }

        private bool TryParseOffsetMm(string raw, out int offsetMm)
        {
            offsetMm = 0;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string trimmed = raw.Trim();
            if (int.TryParse(trimmed, out int iv))
            {
                offsetMm = Math.Max(-50, Math.Min(50, iv));
                return true;
            }
            if (double.TryParse(trimmed, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double dv) ||
                double.TryParse(trimmed, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out dv))
            {
                offsetMm = Math.Max(-50, Math.Min(50, (int)Math.Round(dv)));
                return true;
            }
            return false;
        }

        private void ApplyOffsetInputsToViewModel()
        {
            if (TxtOffsetX != null)
            {
                if (TryParseOffsetMm(TxtOffsetX.Text, out int offXVal))
                {
                    _vm.PrinterOffsetX = offXVal;
                }
                TxtOffsetX.Text = _vm.PrinterOffsetX.ToString();
            }
            if (TxtOffsetY != null)
            {
                if (TryParseOffsetMm(TxtOffsetY.Text, out int offYVal))
                {
                    _vm.PrinterOffsetY = offYVal;
                }
                TxtOffsetY.Text = _vm.PrinterOffsetY.ToString();
            }
        }

        private void OnOffsetInputLostFocus(object sender, RoutedEventArgs e)
        {
            ApplyOffsetInputsToViewModel();
        }

        private void OnCloseClick(object sender, RoutedEventArgs e)
        {
            ApplyOffsetInputsToViewModel();
            DialogResult = false;
            Close();
        }

        private void OnCopiesMinusClick(object sender, RoutedEventArgs e)
        {
            if (int.TryParse(TxtCopies.Text, out int val) && val > 1)
            {
                TxtCopies.Text = (val - 1).ToString();
            }
        }

        private void OnCopiesPlusClick(object sender, RoutedEventArgs e)
        {
            if (int.TryParse(TxtCopies.Text, out int val) && val < 999)
            {
                TxtCopies.Text = (val + 1).ToString();
            }
            else
            {
                TxtCopies.Text = "1";
            }
        }

        private void OnTemplatePageRangeOptionChanged(object sender, RoutedEventArgs e)
        {
            if (PanelPageRangeInputs == null || PanelPageSpecificInputs == null) return;
            PanelPageRangeInputs.Visibility = (RbPageRange.IsChecked == true) ? Visibility.Visible : Visibility.Collapsed;
            PanelPageSpecificInputs.Visibility = (RbPageSpecific.IsChecked == true) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnExcelRangeOptionChanged(object sender, RoutedEventArgs e)
        {
            if (PanelExcelRangeInputs == null || PanelExcelSpecificInputs == null) return;

            PanelExcelRangeInputs.Visibility = (RbExcelRange.IsChecked == true)
                ? Visibility.Visible
                : Visibility.Collapsed;

            PanelExcelSpecificInputs.Visibility = (RbExcelSpecific.IsChecked == true)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void OnToggleAdvancedClick(object sender, RoutedEventArgs e)
        {
            _isAdvancedExpanded = !_isAdvancedExpanded;
            PanelAdvancedOptions.Visibility = _isAdvancedExpanded ? Visibility.Visible : Visibility.Collapsed;
            TxtToggleAdvancedArrow.Text = _isAdvancedExpanded ? "▼" : "▶";
            var loc = Services.LocalizationService.Instance;
            TxtToggleAdvancedLabel.Text = _isAdvancedExpanded
                ? loc["PrintSetupAdvCollapse"]
                : loc["PrintSetupAdvExpand"];
        }

        private void OnQuickFeedClick(object sender, RoutedEventArgs e)
        {
            try
            {
                _vm.ExecutePrinterAction("FEED");
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_7bc9a66c"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnStartPrintClick(object sender, RoutedEventArgs e)
        {
            // 0. 선택된 출력 프린터 최종 반영 및 확인
            if (CboTargetPrinter.SelectedItem is string chosenPrinter && !string.IsNullOrWhiteSpace(chosenPrinter))
            {
                _vm.SelectedPrinterName = chosenPrinter;
                _vm.TargetPrinterName = chosenPrinter;
            }
            else
            {
                MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_28058c60"], BarcodePrint.Services.LocalizationService.Instance["Loc_54125139"], MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!int.TryParse(TxtCopies.Text, out int copies) || copies < 1)
            {
                copies = 1;
            }

            // 1. 인쇄 속도 / 농도 적용
            if (CboSpeed.SelectedIndex >= 0)
            {
                _vm.PrintSpeed = CboSpeed.SelectedIndex + 2;
            }
            if (CboDarkness.SelectedIndex >= 0)
            {
                _vm.PrintDarkness = CboDarkness.SelectedIndex + 1;
            }

            // 2. 인쇄 방향 적용
            if (CboRotation.SelectedIndex >= 0)
            {
                int rot = 0;
                switch (CboRotation.SelectedIndex)
                {
                    case 1: rot = 90; break;
                    case 2: rot = 180; break;
                    case 3: rot = 270; break;
                    default: rot = 0; break;
                }
                if (_vm.CurrentTemplate != null)
                {
                    _vm.CurrentTemplate.Rotation = rot;
                }
                _vm.LabelRotationAngle = rot;
            }

            // 3. 인쇄 방식, 센서 유형 및 인쇄 후 동작 적용
            if (CboPrintMethod.SelectedIndex >= 0)
            {
                _vm.IsRibbon = (CboPrintMethod.SelectedIndex == 1);
            }
            if (CboPaperSensor.SelectedIndex >= 0)
            {
                switch (CboPaperSensor.SelectedIndex)
                {
                    case 0: _vm.PaperType = "GAP"; break;
                    case 1: _vm.PaperType = "BLINE"; break;
                    case 2: _vm.PaperType = "CONTINUOUS"; break;
                }
            }
            if (CboPostPrintAction?.SelectedItem is System.Windows.Controls.ComboBoxItem postActionItem && postActionItem.Tag != null)
            {
                _vm.PostPrintAction = postActionItem.Tag.ToString();
            }

            // 4. 용지 갭, 피드 오프셋, 수동 DPI 및 XY 오프셋 적용
            if (double.TryParse(TxtGapHeight.Text?.Trim(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double gapVal))
            {
                _vm.GapHeight = Math.Max(0, (int)Math.Round(gapVal));
            }
            if (double.TryParse(TxtFeedOffset.Text?.Trim(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double feedOff))
            {
                _vm.BlineOffset = Math.Max(-30.0, Math.Min(30.0, Math.Round(feedOff, 1)));
            }
            if (CboPrinterDpi.SelectedIndex == 1) _vm.PrinterDpi = 203;
            else if (CboPrinterDpi.SelectedIndex == 2) _vm.PrinterDpi = 300;
            else _vm.PrinterDpi = 0;

            ApplyOffsetInputsToViewModel();

            // 5. 인쇄 분기 (엑셀 연동 vs 일반 라벨 단건)
            if (_vm.IsExcelFileLoaded && _vm.Records != null && _vm.Records.Count > 0)
            {
                _vm.ExcelPrintCopies = copies;

                if (RbExcelAll.IsChecked == true)
                {
                    // 전체 데이터 인쇄
                    _vm.ExecutePrintAllRecords();
                }
                else if (RbExcelCurrent.IsChecked == true)
                {
                    // 현재 미리보기 페이지만 인쇄
                    int curIdx = _vm.CurrentPreviewIndex - 1;
                    if (curIdx >= 0 && curIdx < _vm.Records.Count)
                    {
                        var rec = _vm.Records[curIdx];
                        _vm.PrintSingleExcelRecord(rec, copies);
                        rec.Status = "인쇄 완료";
                        _vm.SaveHistoryRecords();
                        _vm.StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_91546872"], curIdx + 1, copies);
                    }
                }
                else if (RbExcelRange.IsChecked == true)
                {
                    // 구간 지정 인쇄
                    int.TryParse(TxtRangeStart.Text, out int start);
                    int.TryParse(TxtRangeEnd.Text, out int end);
                    _vm.PrintRangeStart = Math.Max(1, start);
                    _vm.PrintRangeEnd = Math.Min(_vm.Records.Count, Math.Max(start, end));
                    _vm.ExecutePrintRange();
                }
                else if (RbExcelSpecific.IsChecked == true)
                {
                    // 특정 페이지 파싱 및 인쇄
                    string specText = TxtSpecificPages.Text != null ? TxtSpecificPages.Text.Trim() : "";
                    var pageIndices = ParseSpecificPages(specText, _vm.Records.Count);
                    if (pageIndices.Count == 0)
                    {
                        MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_c653cd7e"], BarcodePrint.Services.LocalizationService.Instance["Loc_a4b06998"], MessageBoxButton.OK, MessageBoxImage.Information);
                        return;
                    }

                    int successCount = 0;
                    var specRecords = pageIndices.Select(idx => _vm.Records[idx]).ToList();
                    if (_vm.IsMultiLabelLayout)
                    {
                        _vm.PrintRecordsMultiColumn(specRecords, copies);
                        successCount = specRecords.Count(r => r.Status == "인쇄 완료");
                    }
                    else
                    {
                        foreach (var rec in specRecords)
                        {
                            bool ok = _vm.PrintSingleExcelRecord(rec, copies);
                            if (ok)
                            {
                                rec.Status = "인쇄 완료";
                                successCount++;
                            }
                        }
                    }
                    _vm.SaveHistoryRecords();
                    _vm.StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_39a16a49"], pageIndices.Count, successCount, copies);
                }
            }
            else if (_vm.HasMultiplePages)
            {
                _vm.SinglePrintCopies = copies;
                int totalPages = _vm.TotalPageCount;
                List<int> targetIndices;

                if (RbPageCurrent.IsChecked == true)
                {
                    targetIndices = new List<int> { Math.Max(0, Math.Min(totalPages - 1, _vm.CurrentPageNumber - 1)) };
                }
                else if (RbPageRange.IsChecked == true)
                {
                    int.TryParse(TxtPageRangeStart.Text, out int startP);
                    int.TryParse(TxtPageRangeEnd.Text, out int endP);
                    startP = Math.Max(1, Math.Min(totalPages, startP));
                    endP = Math.Max(startP, Math.Min(totalPages, endP));
                    targetIndices = Enumerable.Range(startP - 1, endP - startP + 1).ToList();
                }
                else if (RbPageSpecific.IsChecked == true)
                {
                    targetIndices = ParseSpecificPages(TxtPageSpecific.Text?.Trim() ?? "", totalPages);
                    if (targetIndices.Count == 0)
                    {
                        MessageBox.Show(BarcodePrint.Services.LocalizationService.Instance["Loc_c653cd7e"], BarcodePrint.Services.LocalizationService.Instance["Loc_a4b06998"], MessageBoxButton.OK, MessageBoxImage.Information);
                        return;
                    }
                }
                else
                {
                    targetIndices = Enumerable.Range(0, totalPages).ToList();
                }

                _vm.ExecutePrintPages(targetIndices, copies);
            }
            else
            {
                // 일반 단건 인쇄
                _vm.SinglePrintCopies = copies;
                _vm.ExecutePrintOnly();
            }

            DialogResult = true;
            Close();
        }

        /// <summary>
        /// "1, 3, 5-8, 10" 형태의 문자열을 0-based 레코드 인덱스 리스트로 파싱
        /// </summary>
        private List<int> ParseSpecificPages(string input, int maxCount)
        {
            var result = new HashSet<int>();
            if (string.IsNullOrWhiteSpace(input)) return result.ToList();

            var tokens = input.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var token in tokens)
            {
                var trimmed = token.Trim();
                if (trimmed.Contains("-") || trimmed.Contains("~"))
                {
                    var rangeParts = trimmed.Split(new[] { '-', '~' }, StringSplitOptions.RemoveEmptyEntries);
                    if (rangeParts.Length == 2 &&
                        int.TryParse(rangeParts[0], out int rStart) &&
                        int.TryParse(rangeParts[1], out int rEnd))
                    {
                        int min = Math.Min(rStart, rEnd);
                        int max = Math.Max(rStart, rEnd);
                        for (int p = min; p <= max; p++)
                        {
                            if (p >= 1 && p <= maxCount)
                            {
                                result.Add(p - 1);
                            }
                        }
                    }
                }
                else if (int.TryParse(trimmed, out int singlePage))
                {
                    if (singlePage >= 1 && singlePage <= maxCount)
                    {
                        result.Add(singlePage - 1);
                    }
                }
            }

            return result.OrderBy(x => x).ToList();
        }
    }
}
