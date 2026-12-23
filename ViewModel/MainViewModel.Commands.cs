using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Text.RegularExpressions;
using BarcodePrint.Model;

namespace BarcodePrint.ViewModel
{
    public partial class MainViewModel
    {
        #region Commands Declarations

        public ICommand PrintAndRecordCommand { get; private set; }
        public ICommand PrintOnlyCommand { get; private set; }
        public ICommand RecordOnlyCommand { get; private set; }
        public ICommand ExportToExcelCommand { get; private set; }
        public ICommand ImportFromExcelCommand { get; private set; }
        public ICommand ImportFromExcelForElementCommand { get; private set; }
        public ICommand ImportBackupCommand { get; private set; }
        public ICommand ClearRecordsCommand { get; private set; }
        public ICommand AddNewBlankRecordCommand { get; private set; }
        public ICommand DeleteSelectedRecordCommand { get; private set; }
        public ICommand ReprintSelectedRecordsCommand { get; private set; }
        public ICommand SinglePrintCommand { get; private set; }
        public ICommand OpenPrintSetupCommand { get; private set; }
        public ICommand PrintExecuteCommand { get; private set; }
        public ICommand PrintCommand => SinglePrintCommand;
        public ICommand PrintAllRecordsCommand { get; private set; }
        public ICommand PrintUnprintedRecordsCommand { get; private set; }
        public ICommand DuplicateSelectedRecordsCommand { get; private set; }
        public ICommand DuplicateSingleRecordCommand { get; private set; }
        public ICommand IncreaseCopyCountCommand { get; private set; }
        public ICommand DecreaseCopyCountCommand { get; private set; }
        public ICommand IncreasePrintCopiesCommand { get; private set; }
        public ICommand DecreasePrintCopiesCommand { get; private set; }
        public ICommand ToggleAllRecordsCheckedCommand { get; private set; }
        public ICommand SaveSettingsCommand { get; private set; }
        public ICommand ClearInputsCommand { get; private set; }
        public ICommand RefreshPrintersCommand { get; private set; }
        public ICommand ZoomInCommand { get; private set; }
        public ICommand ZoomOutCommand { get; private set; }
        public ICommand ResetZoomCommand { get; private set; }

        public ICommand IncreaseItemSizeCommand { get; private set; }
        public ICommand DecreaseItemSizeCommand { get; private set; }

        // 컬럼 개수 추가 / 삭제 및 지정 삭제 커맨드
        public ICommand AddColumnCommand { get; private set; }
        public ICommand RemoveColumnCommand { get; private set; }
        public ICommand RemoveColumnAtCommand { get; private set; }
        public ICommand MoveColumnUpCommand { get; private set; }
        public ICommand MoveColumnDownCommand { get; private set; }

        // 레이아웃 초기화 및 정렬 커맨드
        public ICommand ResetLayoutCommand { get; private set; }
        public ICommand AlignLeftCommand { get; private set; }
        public ICommand AlignCenterCommand { get; private set; }
        public ICommand AlignRightCommand { get; private set; }
        public ICommand AlignTopCommand { get; private set; }
        public ICommand AlignMiddleCommand { get; private set; }
        public ICommand AlignBottomCommand { get; private set; }
        public ICommand DistributeVerticalCommand { get; private set; }
        public ICommand DistributeHorizontalCommand { get; private set; }
        public ICommand AutoFitTableLayoutCommand { get; private set; }

        // 안드로이드 호환 자유 편집 요소 추가 / 삭제 커맨드
        public ICommand AddTextElementCommand { get; private set; }
        public ICommand QuickAddExcelColumnCommand { get; private set; }
        public ICommand AutoPlaceExcelColumnsCommand { get; private set; }
        public ICommand AddBarcodeElementCommand { get; private set; }
        public ICommand AddQrElementCommand { get; private set; }
        public ICommand AddLineElementCommand { get; private set; }
        public ICommand AddShapeElementCommand { get; private set; }
        public ICommand AddImageElementCommand { get; private set; }
        public ICommand AddTableElementCommand { get; private set; }
        public ICommand AddDateTimeElementCommand { get; private set; }
        public ICommand AddSerialElementCommand { get; private set; }
        public ICommand ImportPdfCommand { get; private set; }
        public ICommand DeleteSelectedElementCommand { get; private set; }
        public ICommand BringToFrontCommand { get; private set; }
        public ICommand SendToBackCommand { get; private set; }
        public ICommand BringForwardCommand { get; private set; }
        public ICommand SendBackwardCommand { get; private set; }
        public ICommand CopySelectedCommand { get; private set; }
        public ICommand UndoCommand { get; private set; }
        public ICommand RedoCommand { get; private set; }
        public ICommand SelectTabCommand { get; private set; }
        public ICommand CloseTabCommand { get; private set; }
        public ICommand NewTabCommand { get; private set; }
        public ICommand AddPageCommand { get; private set; }
        public ICommand DuplicatePageCommand { get; private set; }
        public ICommand DeletePageCommand { get; private set; }
        public ICommand SelectPageCommand { get; private set; }
        public ICommand DeselectElementCommand { get; private set; }
        public ICommand StepXCommand { get; private set; }
        public ICommand StepYCommand { get; private set; }
        public ICommand StepWidthCommand { get; private set; }
        public ICommand StepHeightCommand { get; private set; }
        public ICommand StepFontSizeCommand { get; private set; }
        public ICommand StepBarcodeTextFontSizeCommand { get; private set; }
        public ICommand ResetBarcodeTextFontSizeCommand { get; private set; }
        public ICommand StepLineWidthCommand { get; private set; }
        public ICommand StepLetterSpacingCommand { get; private set; }
        public ICommand StepFontScaleXCommand { get; private set; }
        public ICommand StepLineSpacingCommand { get; private set; }
        public ICommand ResetTextSpacingCommand { get; private set; }
        public ICommand StepTableRowsCommand { get; private set; }
        public ICommand StepTableColumnsCommand { get; private set; }
        public ICommand StepTableLineWidthCommand { get; private set; }
        public ICommand StepTableInnerLineWidthCommand { get; private set; }
        public ICommand StepTableCellPaddingCommand { get; private set; }
        public ICommand SetElementTextAlignCommand { get; private set; }
        public ICommand EvenTableColumnsCommand { get; private set; }
        public ICommand EvenTableRowsCommand { get; private set; }
        public ICommand UnlinkExcelCommand { get; private set; }

        // 표 제목 및 헤더 제어 커맨드
        public ICommand IncreaseTableTitleSizeCommand { get; private set; }
        public ICommand DecreaseTableTitleSizeCommand { get; private set; }
        public ICommand SetTableTitleAlignCommand { get; private set; }
        public ICommand IncreaseTableHeaderHeightCommand { get; private set; }
        public ICommand DecreaseTableHeaderHeightCommand { get; private set; }

        // 프린터 하드웨어 유틸리티 커맨드
        public ICommand AutoDetectCommand { get; private set; }
        public ICommand HomeCommand { get; private set; }
        public ICommand FeedCommand { get; private set; }
        public ICommand TestPrintCommand { get; private set; }
        public ICommand SelfTestCommand { get; private set; }
        public ICommand ResetPrinterCommand { get; private set; }
        public ICommand RebootPrinterCommand { get; private set; }
        public ICommand FactoryResetPrinterCommand { get; private set; }
        public ICommand SetConnectionTypeCommand { get; private set; }
        public ICommand ScanNetworkPrintersCommand { get; private set; }
        public ICommand ScanBluetoothPrintersCommand { get; private set; }
        public ICommand OpenBluetoothDiscoveryCommand { get; private set; }
        public ICommand TestTcpConnectionCommand { get; private set; }
        public ICommand TestBluetoothConnectionCommand { get; private set; }
        public ICommand OpenBluetoothSettingsCommand { get; private set; }
        public ICommand OpenBluetoothComPortSettingsCommand { get; private set; }
        public ICommand OpenCommLogCommand { get; private set; }

        // 라벨 템플릿 파일 (*.lbm) 내보내기 및 불러오기 커맨드
        public ICommand ExportTemplateCommand { get; private set; }
        public ICommand SaveAsTemplateCommand { get; private set; }
        public ICommand ImportTemplateCommand { get; private set; }
        public ICommand SaveTemplateCommand { get; private set; }
        public ICommand LoadTemplateCommand { get; private set; }

        // 미리보기 페이지 네비게이션 커맨드
        public ICommand PreviewFirstPageCommand { get; private set; }
        public ICommand PreviewPreviousPageCommand { get; private set; }
        public ICommand PreviewNextPageCommand { get; private set; }
        public ICommand PreviewLastPageCommand { get; private set; }
        public ICommand JumpToExcelRowCommand { get; private set; }
        public ICommand PreviewLiveInputCommand { get; private set; }

        // 구간 인쇄 커맨드
        public ICommand PrintRangeCommand { get; private set; }

        // 특정 컬럼 삭제 및 순번 커맨드
        public ICommand RemoveSpecificColumnCommand { get; private set; }
        public ICommand IncreaseSerialStartNumberCommand { get; private set; }
        public ICommand DecreaseSerialStartNumberCommand { get; private set; }

        // 회전 제어 커맨드
        public ICommand Rotate90Command { get; private set; }
        public ICommand SetRotation0Command { get; private set; }
        public ICommand SetRotation90Command { get; private set; }
        public ICommand SetRotation180Command { get; private set; }
        public ICommand SetRotation270Command { get; private set; }

        // 전용 팝업 윈도우 열기 커맨드
        public ICommand OpenDesignEditorCommand { get; private set; }
        public ICommand OpenPrinterSettingsCommand { get; private set; }
        public ICommand OpenAboutCommand { get; private set; }
        public ICommand OpenColumnFormatCommand { get; private set; }
        public ICommand UnlinkColumnExcelCommand { get; private set; }
        public ICommand UnlinkSelectedElementExcelCommand { get; private set; }
        public ICommand UnlinkTableCellCommand { get; private set; }
        public ICommand ApplyTableRowFontCommand { get; private set; }
        public ICommand ApplyTableColumnFontCommand { get; private set; }
        public ICommand ResetTableFontsCommand { get; private set; }
        public ICommand StepTableTargetFontSizeCommand { get; private set; }
        public ICommand StepTableCellFontSizeCommand { get; private set; }
        public ICommand ToggleTableCellBoldCommand { get; private set; }

        #endregion

        private void InitializeCommands()
        {
            Rotate90Command = new RelayCommand(_ => LabelRotationAngle = (LabelRotationAngle + 90) % 360);
            SetRotation0Command = new RelayCommand(_ => LabelRotationAngle = 0);
            SetRotation90Command = new RelayCommand(_ => LabelRotationAngle = 90);
            SetRotation180Command = new RelayCommand(_ => LabelRotationAngle = 180);
            SetRotation270Command = new RelayCommand(_ => LabelRotationAngle = 270);

            OpenDesignEditorCommand = new RelayCommand(_ => ExecuteOpenDesignEditor());
            OpenPrinterSettingsCommand = new RelayCommand(_ => ExecuteOpenPrinterSettings());
            OpenAboutCommand = new RelayCommand(_ => ExecuteOpenAbout());
            OpenColumnFormatCommand = new RelayCommand(param => ExecuteOpenColumnFormat(param));
            ExportTemplateCommand = new RelayCommand(_ => ExecuteExportTemplate());
            SaveAsTemplateCommand = new RelayCommand(_ => ExecuteSaveAsTemplate());
            ImportTemplateCommand = new RelayCommand(_ => ExecuteImportTemplate());
            SaveTemplateCommand = ExportTemplateCommand;
            LoadTemplateCommand = ImportTemplateCommand;
            PrintAndRecordCommand = new RelayCommand(_ => ExecutePrintAndRecord(), _ => IsCurrentPrinterAuthorized);
            PrintOnlyCommand = new RelayCommand(_ => ExecutePrintOnly(), _ => IsCurrentPrinterAuthorized);
            RecordOnlyCommand = new RelayCommand(_ => ExecuteRecordOnly());
            PrintExecuteCommand = new RelayCommand(_ => ExecutePrintOnly(), _ => IsCurrentPrinterAuthorized);
            OpenPrintSetupCommand = new RelayCommand(_ => ExecuteOpenPrintSetupDialog());
            SinglePrintCommand = new RelayCommand(_ => ExecuteOpenPrintSetupDialog());
            ExportToExcelCommand = new RelayCommand(_ => ExecuteExportToExcel());
            ImportFromExcelCommand = new RelayCommand(_ => ExecuteImportFromExcel());
            ImportFromExcelForElementCommand = new RelayCommand(_ => ExecuteImportExcelForSelectedElement());
            UnlinkSelectedElementExcelCommand = new RelayCommand(_ => UnlinkSelectedElementExcel());
            UnlinkTableCellCommand = new RelayCommand(param => {
                if (param is TableCellItem cell) cell.SelectedExcelColumn = "0";
            });
            ApplyTableRowFontCommand = new RelayCommand(_ => ApplyTableRowFont());
            ApplyTableColumnFontCommand = new RelayCommand(_ => ApplyTableColumnFont());
            ResetTableFontsCommand = new RelayCommand(_ => ResetTableFonts());
            StepTableTargetFontSizeCommand = new RelayCommand(p => StepTableTargetFontSize(ParseStepDelta(p)));
            StepTableCellFontSizeCommand = new RelayCommand(p =>
            {
                if (p is TableCellItem item) StepTableCellFontSize(item, 1.0);
            });
            ToggleTableCellBoldCommand = new RelayCommand(p =>
            {
                if (p is TableCellItem item) ToggleTableCellBold(item);
            });
            ImportBackupCommand = new RelayCommand(_ => ExecuteImportBackup());
            ClearRecordsCommand = new RelayCommand(_ => ExecuteClearRecords());
            AddNewBlankRecordCommand = new RelayCommand(_ => AddNewBlankRecord());
            DeleteSelectedRecordCommand = new RelayCommand(param => ExecuteDeleteSelectedRecord(param));
            ReprintSelectedRecordsCommand = new RelayCommand(param => ExecuteReprintSelectedRecords(param), _ => IsCurrentPrinterAuthorized);
            PrintAllRecordsCommand = new RelayCommand(_ => ExecutePrintAllRecords(), _ => IsCurrentPrinterAuthorized);
            PrintUnprintedRecordsCommand = new RelayCommand(_ => ExecutePrintUnprintedRecords(), _ => IsCurrentPrinterAuthorized);
            PrintRangeCommand = new RelayCommand(_ => ExecutePrintRange(), _ => IsCurrentPrinterAuthorized);
            DuplicateSelectedRecordsCommand = new RelayCommand(param => ExecuteDuplicateRecords(param));
            DuplicateSingleRecordCommand = new RelayCommand(param => ExecuteDuplicateSingleRecord(param));
            IncreaseCopyCountCommand = new RelayCommand(_ => CopyCount = Math.Min(999, CopyCount + 1));
            DecreaseCopyCountCommand = new RelayCommand(_ => CopyCount = Math.Max(1, CopyCount - 1));
            IncreasePrintCopiesCommand = new RelayCommand(_ => PrintCopies = Math.Min(999, PrintCopies + 1));
            DecreasePrintCopiesCommand = new RelayCommand(_ => PrintCopies = Math.Max(1, PrintCopies - 1));

            RemoveSpecificColumnCommand = new RelayCommand(param => {
                if (int.TryParse(param?.ToString(), out int colIdx))
                {
                    RemoveColumnAt(colIdx);
                }
            });
            IncreaseSerialStartNumberCommand = new RelayCommand(_ => SerialStartNumber += Math.Max(1, Math.Abs(SerialStep)));
            DecreaseSerialStartNumberCommand = new RelayCommand(_ => SerialStartNumber = Math.Max(0, SerialStartNumber - Math.Max(1, Math.Abs(SerialStep))));
            ToggleAllRecordsCheckedCommand = new RelayCommand(param => {
                if (param is bool b)
                {
                    IsAllRecordsChecked = b;
                }
                else
                {
                    bool target = !(IsAllRecordsChecked == true);
                    IsAllRecordsChecked = target;
                }
            });
            SaveSettingsCommand = new RelayCommand(_ => ExecuteSaveSettings());
            ClearInputsCommand = new RelayCommand(_ => 
            { 
                ClearInputs(forceAll: false); 
                FocusFirstInputRequested?.Invoke(); 
            });
            RefreshPrintersCommand = new RelayCommand(_ => RefreshPrinters());

            ZoomInCommand = new RelayCommand(_ => ZoomRatio += 0.15);
            ZoomOutCommand = new RelayCommand(_ => ZoomRatio -= 0.15);
            ResetZoomCommand = new RelayCommand(_ => ZoomRatio = 1.4);

            IncreaseItemSizeCommand = new RelayCommand(param => ChangeSizeByParam(param, 1));
            DecreaseItemSizeCommand = new RelayCommand(param => ChangeSizeByParam(param, -1));

            AddColumnCommand = new RelayCommand(_ => AddNewColumn());
            RemoveColumnCommand = new RelayCommand(_ => { if (ActiveColumnCount > 1) RemoveColumnAt(ActiveColumnCount); });
            RemoveColumnAtCommand = new RelayCommand(param => {
                if (param != null && int.TryParse(param.ToString(), out int idx))
                {
                    RemoveColumnAt(idx);
                }
            });
            MoveColumnUpCommand = new RelayCommand(param => {
                if (param != null && int.TryParse(param.ToString(), out int idx))
                {
                    MoveColumnUp(idx);
                }
            });
            MoveColumnDownCommand = new RelayCommand(param => {
                if (param != null && int.TryParse(param.ToString(), out int idx))
                {
                    MoveColumnDown(idx);
                }
            });

            ResetLayoutCommand = new RelayCommand(_ => ExecuteResetLayout());
            AlignLeftCommand = new RelayCommand(_ => ExecuteAlignLeft());
            AlignCenterCommand = new RelayCommand(_ => ExecuteAlignCenter());
            AlignRightCommand = new RelayCommand(_ => ExecuteAlignRight());
            AlignTopCommand = new RelayCommand(_ => ExecuteAlignTop());
            AlignMiddleCommand = new RelayCommand(_ => ExecuteAlignMiddle());
            AlignBottomCommand = new RelayCommand(_ => ExecuteAlignBottom());
            DistributeVerticalCommand = new RelayCommand(_ => ExecuteDistributeVertical());
            DistributeHorizontalCommand = new RelayCommand(_ => ExecuteDistributeHorizontal());
            AutoFitTableLayoutCommand = new RelayCommand(_ => ExecuteAutoFitTableLayout());

            AddTextElementCommand = new RelayCommand(_ => AddNewElement(ElementType.TEXT));
            QuickAddExcelColumnCommand = new RelayCommand(p => QuickAddExcelColumnElement(p?.ToString()));
            AutoPlaceExcelColumnsCommand = new RelayCommand(_ => AutoPlaceAllExcelColumns());
            AddBarcodeElementCommand = new RelayCommand(_ => AddNewElement(ElementType.BARCODE));
            AddQrElementCommand = new RelayCommand(_ => AddNewElement(ElementType.QR_CODE));
            AddLineElementCommand = new RelayCommand(p => AddNewElement(ElementType.LINE, p?.ToString()));
            AddShapeElementCommand = new RelayCommand(p => AddNewElement(ElementType.SHAPE, p?.ToString()));
            AddImageElementCommand = new RelayCommand(_ => AddImageElement());
            AddTableElementCommand = new RelayCommand(_ => AddNewElement(ElementType.TABLE));
            AddDateTimeElementCommand = new RelayCommand(_ => AddNewElement(ElementType.DATE_TIME));
            AddSerialElementCommand = new RelayCommand(_ => AddNewElement(ElementType.TEXT, "SERIAL"));
            ImportPdfCommand = new RelayCommand(_ => ExecuteImportPdfToCanvas());
            DeleteSelectedElementCommand = new RelayCommand(_ => DeleteSelectedElement());
            BringToFrontCommand = new RelayCommand(_ => BringToFront(), _ => HasSelectedElement || HasMultipleSelectedElements);
            SendToBackCommand = new RelayCommand(_ => SendToBack(), _ => HasSelectedElement || HasMultipleSelectedElements);
            BringForwardCommand = new RelayCommand(_ => BringForward(), _ => HasSelectedElement || HasMultipleSelectedElements);
            SendBackwardCommand = new RelayCommand(_ => SendBackward(), _ => HasSelectedElement || HasMultipleSelectedElements);
            CopySelectedCommand = new RelayCommand(_ => DuplicateSelectedElement());
            UndoCommand = new RelayCommand(_ => Undo(), _ => CanUndo);
            RedoCommand = new RelayCommand(_ => Redo(), _ => CanRedo);
            SelectTabCommand = new RelayCommand(p => { if (p is DocumentTabItem tab) SwitchToTab(tab); });
            CloseTabCommand = new RelayCommand(p => { if (p is DocumentTabItem tab) CloseTab(tab); });
            NewTabCommand = new RelayCommand(_ => CreateNewBlankTab());
            AddPageCommand = new RelayCommand(_ => AddNewPage());
            DuplicatePageCommand = new RelayCommand(_ => DuplicateCurrentPage());
            DeletePageCommand = new RelayCommand(_ => DeleteCurrentPage(), _ => HasMultiplePages);
            SelectPageCommand = new RelayCommand(p => { if (p is TemplatePageItem page) SwitchToPage(page.PageIndex); });
            DeselectElementCommand = new RelayCommand(_ => DeselectElement());

            StepXCommand = new RelayCommand(p => StepSelectedElementX(ParseStepDelta(p)));
            StepYCommand = new RelayCommand(p => StepSelectedElementY(ParseStepDelta(p)));
            StepWidthCommand = new RelayCommand(p => StepSelectedElementWidth(ParseStepDelta(p)));
            StepHeightCommand = new RelayCommand(p => StepSelectedElementHeight(ParseStepDelta(p)));
            StepFontSizeCommand = new RelayCommand(p => StepSelectedElementFontSize(ParseStepDelta(p)));
            StepBarcodeTextFontSizeCommand = new RelayCommand(p => StepSelectedElementBarcodeTextFontSize(ParseStepDelta(p)));
            ResetBarcodeTextFontSizeCommand = new RelayCommand(_ => SelectedElementBarcodeTextFontSize = 0.0);
            StepLineWidthCommand = new RelayCommand(p => StepSelectedElementLineWidth(ParseStepDelta(p)));
            StepLetterSpacingCommand = new RelayCommand(p => StepSelectedElementLetterSpacing(ParseStepDelta(p)));
            StepFontScaleXCommand = new RelayCommand(p => StepSelectedElementFontScaleX(ParseStepDelta(p)));
            StepLineSpacingCommand = new RelayCommand(p => StepSelectedElementLineSpacing(ParseStepDelta(p)));
            ResetTextSpacingCommand = new RelayCommand(_ => ResetSelectedElementTextSpacing());
            StepTableRowsCommand = new RelayCommand(p => StepTableRows((int)ParseStepDelta(p)));
            StepTableColumnsCommand = new RelayCommand(p => StepTableColumns((int)ParseStepDelta(p)));
            StepTableLineWidthCommand = new RelayCommand(p => StepTableLineWidth((float)ParseStepDelta(p)));
            StepTableInnerLineWidthCommand = new RelayCommand(p => StepTableInnerLineWidth((float)ParseStepDelta(p)));
            StepTableCellPaddingCommand = new RelayCommand(p => StepTableCellPadding(ParseStepDelta(p)));
            SetElementTextAlignCommand = new RelayCommand(p => { if (p != null) SetSelectedElementTextAlignment(p.ToString()); });
            EvenTableColumnsCommand = new RelayCommand(_ => EvenTableColumns());
            EvenTableRowsCommand = new RelayCommand(_ => EvenTableRows());
            UnlinkExcelCommand = new RelayCommand(_ => ExecuteUnlinkExcel());
            UnlinkColumnExcelCommand = new RelayCommand(p => { if (p != null && int.TryParse(p.ToString(), out int col)) UnlinkColumnExcel(col); });

            IncreaseTableTitleSizeCommand = new RelayCommand(_ => { TableTitleSize = Math.Min(200, TableTitleSize + 1); });
            DecreaseTableTitleSizeCommand = new RelayCommand(_ => { TableTitleSize = Math.Max(1, TableTitleSize - 1); });
            SetTableTitleAlignCommand = new RelayCommand(param => { if (param != null) TableTitleAlign = param.ToString(); });

            AutoDetectCommand = new RelayCommand(_ => ExecuteAutoDetectUsbPrinters());
            HomeCommand = new RelayCommand(_ => ExecutePrinterAction("HOME"));
            FeedCommand = new RelayCommand(_ => ExecutePrinterAction("FEED"));
            TestPrintCommand = new RelayCommand(_ => ExecuteTestPrint());
            SelfTestCommand = new RelayCommand(_ => ExecutePrinterAction("SELFTEST"));
            ResetPrinterCommand = new RelayCommand(_ => ExecutePrinterAction("RESET"));
            RebootPrinterCommand = ResetPrinterCommand;
            FactoryResetPrinterCommand = new RelayCommand(_ => ExecutePrinterAction("FACTORY_RESET"));
            SetConnectionTypeCommand = new RelayCommand(param => { if (param != null) { _userSelectedConnectionTab = true; SelectedConnectionType = param.ToString(); } });
            ScanNetworkPrintersCommand = new RelayCommand(async _ => await ExecuteScanNetworkPrintersAsync());
            TestTcpConnectionCommand = new RelayCommand(_ => ExecuteTestTcpConnection());
            TestBluetoothConnectionCommand = new RelayCommand(_ => ExecuteTestBluetoothConnection());
            OpenBluetoothSettingsCommand = new RelayCommand(_ => ExecuteOpenBluetoothSettings());
            OpenBluetoothComPortSettingsCommand = new RelayCommand(_ => ExecuteOpenBluetoothComPortSettings());
            OpenCommLogCommand = new RelayCommand(_ => PrinterSerialLogger.OpenCommLogFile());

            IncreaseSinglePrintCopiesCommand = new RelayCommand(_ => SinglePrintCopies = Math.Min(999, SinglePrintCopies + 1));
            DecreaseSinglePrintCopiesCommand = new RelayCommand(_ => SinglePrintCopies = Math.Max(1, SinglePrintCopies - 1));
            IncreaseExcelPrintCopiesCommand = new RelayCommand(_ => ExcelPrintCopies = Math.Min(999, ExcelPrintCopies + 1));
            DecreaseExcelPrintCopiesCommand = new RelayCommand(_ => ExcelPrintCopies = Math.Max(1, ExcelPrintCopies - 1));
            ToggleBoldCommand = new RelayCommand(param => {
                if (param != null && int.TryParse(param.ToString(), out int idx))
                {
                    switch (idx)
                    {
                        case 1: Col1Bold = !Col1Bold; break;
                        case 2: Col2Bold = !Col2Bold; break;
                        case 3: Col3Bold = !Col3Bold; break;
                        case 4: Col4Bold = !Col4Bold; break;
                        case 5: Col5Bold = !Col5Bold; break;
                        case 6: Col6Bold = !Col6Bold; break;
                        case 7: Col7Bold = !Col7Bold; break;
                        case 8: Col8Bold = !Col8Bold; break;
                        case 100: TableTitleBold = !TableTitleBold; break;
                        case 101: SerialBold = !SerialBold; break;
                        case 99: DateTimeBold = !DateTimeBold; break;
                    }
                }
            });

            ToggleItalicCommand = new RelayCommand(param => {
                if (param != null && int.TryParse(param.ToString(), out int idx))
                {
                    switch (idx)
                    {
                        case 1: Col1Italic = !Col1Italic; break;
                        case 2: Col2Italic = !Col2Italic; break;
                        case 3: Col3Italic = !Col3Italic; break;
                        case 4: Col4Italic = !Col4Italic; break;
                        case 5: Col5Italic = !Col5Italic; break;
                        case 6: Col6Italic = !Col6Italic; break;
                        case 7: Col7Italic = !Col7Italic; break;
                        case 8: Col8Italic = !Col8Italic; break;
                        case 100: TableTitleItalic = !TableTitleItalic; break;
                        case 101: SerialItalic = !SerialItalic; break;
                        case 99: DateTimeItalic = !DateTimeItalic; break;
                    }
                }
            });

            IncreaseColRowHeightCommand = new RelayCommand(param => {
                if (param != null && int.TryParse(param.ToString(), out int idx))
                {
                    int current = GetRowHeightByIndex(idx);
                    SetRowHeightByIndex(idx, Math.Min(100, current + 1));
                }
            });

            DecreaseColRowHeightCommand = new RelayCommand(param => {
                if (param != null && int.TryParse(param.ToString(), out int idx))
                {
                    int current = GetRowHeightByIndex(idx);
                    SetRowHeightByIndex(idx, Math.Max(0, current - 1));
                }
            });

            IncreasePaperWidthCommand = new RelayCommand(_ => PaperWidth = Math.Min(300, PaperWidth + 1));
            DecreasePaperWidthCommand = new RelayCommand(_ => PaperWidth = Math.Max(10, PaperWidth - 1));
            IncreasePaperHeightCommand = new RelayCommand(_ => PaperHeight = Math.Min(AppSettings.MAX_PAPER_HEIGHT, PaperHeight + 1));
            DecreasePaperHeightCommand = new RelayCommand(_ => PaperHeight = Math.Max(10, PaperHeight - 1));
            IncreaseGapHeightCommand = new RelayCommand(_ => GapHeight = Math.Min(50, GapHeight + 1));
            DecreaseGapHeightCommand = new RelayCommand(_ => GapHeight = Math.Max(0, GapHeight - 1));

            IncreasePrintDarknessCommand = new RelayCommand(_ => PrintDarkness = Math.Min(15, PrintDarkness + 1));
            DecreasePrintDarknessCommand = new RelayCommand(_ => PrintDarkness = Math.Max(1, PrintDarkness - 1));
            IncreasePrintSpeedCommand = new RelayCommand(_ => PrintSpeed = Math.Min(8, PrintSpeed + 1));
            DecreasePrintSpeedCommand = new RelayCommand(_ => PrintSpeed = Math.Max(2, PrintSpeed - 1));

            IncreasePrinterOffsetXCommand = new RelayCommand(_ => PrinterOffsetX = Math.Min(50, PrinterOffsetX + 1));
            DecreasePrinterOffsetXCommand = new RelayCommand(_ => PrinterOffsetX = Math.Max(-50, PrinterOffsetX - 1));
            IncreasePrinterOffsetYCommand = new RelayCommand(_ => PrinterOffsetY = Math.Min(50, PrinterOffsetY + 1));
            DecreasePrinterOffsetYCommand = new RelayCommand(_ => PrinterOffsetY = Math.Max(-50, PrinterOffsetY - 1));
            ResetPrinterOffsetCommand = new RelayCommand(_ => { PrinterOffsetX = 0; PrinterOffsetY = 0; });
            IncreaseTearOffOffsetCommand = new RelayCommand(_ => TearOffOffset = Math.Min(50, TearOffOffset + 1));
            DecreaseTearOffOffsetCommand = new RelayCommand(_ => TearOffOffset = Math.Max(-50, TearOffOffset - 1));
            IncreaseBlineOffsetCommand = new RelayCommand(_ => BlineOffset = Math.Min(30.0, Math.Round(BlineOffset + 0.5, 1)));
            DecreaseBlineOffsetCommand = new RelayCommand(_ => BlineOffset = Math.Max(-30.0, Math.Round(BlineOffset - 0.5, 1)));

            IncreasePostPrintOffsetCommand = new RelayCommand(_ => PostPrintOffset = Math.Min(50, PostPrintOffset + 1));
            DecreasePostPrintOffsetCommand = new RelayCommand(_ => PostPrintOffset = Math.Max(-50, PostPrintOffset - 1));
            IncreasePostPrintCutIntervalCommand = new RelayCommand(_ => PostPrintCutInterval = Math.Min(999, PostPrintCutInterval + 1));
            DecreasePostPrintCutIntervalCommand = new RelayCommand(_ => PostPrintCutInterval = Math.Max(1, PostPrintCutInterval - 1));
            ApplyAdvancedHardwareSettingsCommand = new RelayCommand(_ => ExecuteApplyAdvancedHardwareSettings());

            IncreaseTableTitleSpacingCommand = new RelayCommand(_ => TableTitleSpacing = Math.Min(50, TableTitleSpacing + 1));
            DecreaseTableTitleSpacingCommand = new RelayCommand(_ => TableTitleSpacing = Math.Max(0, TableTitleSpacing - 1));
            IncreaseTableHeaderWidthCommand = new RelayCommand(_ => TableHeaderWidthMm = Math.Min(200, TableHeaderWidthMm + 1));
            DecreaseTableHeaderWidthCommand = new RelayCommand(_ => TableHeaderWidthMm = Math.Max(5, TableHeaderWidthMm - 1));
            IncreaseTableHeaderHeightCommand = new RelayCommand(_ => TableHeaderHeightMm = Math.Min(50, TableHeaderHeightMm + 1));
            DecreaseTableHeaderHeightCommand = new RelayCommand(_ => TableHeaderHeightMm = Math.Max(3, TableHeaderHeightMm - 1));

            IncreaseTableOffsetXCommand = new RelayCommand(_ => TableOffsetX = Math.Min(200, TableOffsetX + 1));
            DecreaseTableOffsetXCommand = new RelayCommand(_ => TableOffsetX = Math.Max(0, TableOffsetX - 1));
            IncreaseTableOffsetYCommand = new RelayCommand(_ => TableOffsetY = Math.Min(200, TableOffsetY + 1));
            DecreaseTableOffsetYCommand = new RelayCommand(_ => TableOffsetY = Math.Max(0, TableOffsetY - 1));
            IncreaseTableWidthCommand = new RelayCommand(_ => TableWidth = Math.Min(300, TableWidth + 1));
            DecreaseTableWidthCommand = new RelayCommand(_ => TableWidth = Math.Max(0, TableWidth - 1));
            IncreaseTableHeightCommand = new RelayCommand(_ => TableHeight = Math.Min(300, TableHeight + 1));
            IncreaseTableTitleOffsetXCommand = new RelayCommand(_ => TableTitleOffsetX = Math.Min(100, TableTitleOffsetX + 1));
            DecreaseTableTitleOffsetXCommand = new RelayCommand(_ => TableTitleOffsetX = Math.Max(-100, TableTitleOffsetX - 1));
            IncreaseTableTitleOffsetYCommand = new RelayCommand(_ => TableTitleOffsetY = Math.Min(100, TableTitleOffsetY + 1));
            DecreaseTableTitleOffsetYCommand = new RelayCommand(_ => TableTitleOffsetY = Math.Max(-100, TableTitleOffsetY - 1));

            MakeRowHeightsEqualCommand = new RelayCommand(_ =>
            {
                Col1RowHeight = 0;
                Col2RowHeight = 0;
                Col3RowHeight = 0;
                Col4RowHeight = 0;
                Col5RowHeight = 0;
                Col6RowHeight = 0;
                Col7RowHeight = 0;
                Col8RowHeight = 0;
                UpdatePreview();
            });

            IncreaseSerialStepCommand = new RelayCommand(_ => SerialStep = Math.Min(100, SerialStep + 1));
            DecreaseSerialStepCommand = new RelayCommand(_ => SerialStep = Math.Max(-100, SerialStep - 1));
            IncreaseSerialSizeCommand = new RelayCommand(_ => SerialSize = Math.Min(200, SerialSize + 1));
            DecreaseSerialSizeCommand = new RelayCommand(_ => SerialSize = Math.Max(1, SerialSize - 1));
            IncreaseSerialOffsetXCommand = new RelayCommand(_ => SerialOffsetX = Math.Min(200, SerialOffsetX + 1));
            DecreaseSerialOffsetXCommand = new RelayCommand(_ => SerialOffsetX = Math.Max(0, SerialOffsetX - 1));
            IncreaseSerialOffsetYCommand = new RelayCommand(_ => SerialOffsetY = Math.Min(200, SerialOffsetY + 1));
            DecreaseSerialOffsetYCommand = new RelayCommand(_ => SerialOffsetY = Math.Max(0, SerialOffsetY - 1));

            IncreaseDateTimeSizeCommand = new RelayCommand(_ => DateTimeSize = Math.Min(200, DateTimeSize + 1));
            DecreaseDateTimeSizeCommand = new RelayCommand(_ => DateTimeSize = Math.Max(1, DateTimeSize - 1));
            IncreaseDateTimeOffsetXCommand = new RelayCommand(_ => DateTimeOffsetX = Math.Min(200, DateTimeOffsetX + 1));
            DecreaseDateTimeOffsetXCommand = new RelayCommand(_ => DateTimeOffsetX = Math.Max(0, DateTimeOffsetX - 1));
            IncreaseDateTimeOffsetYCommand = new RelayCommand(_ => DateTimeOffsetY = Math.Min(200, DateTimeOffsetY + 1));
            DecreaseDateTimeOffsetYCommand = new RelayCommand(_ => DateTimeOffsetY = Math.Max(0, DateTimeOffsetY - 1));

            IncreasePrintRangeStartCommand = new RelayCommand(_ => PrintRangeStart = Math.Min(9999, PrintRangeStart + 1));
            DecreasePrintRangeStartCommand = new RelayCommand(_ => PrintRangeStart = Math.Max(1, PrintRangeStart - 1));
            IncreasePrintRangeEndCommand = new RelayCommand(_ => PrintRangeEnd = Math.Min(9999, PrintRangeEnd + 1));
            DecreasePrintRangeEndCommand = new RelayCommand(_ => PrintRangeEnd = Math.Max(1, PrintRangeEnd - 1));

            PreviewFirstPageCommand = new RelayCommand(_ => NavigatePreviewFirst());
            PreviewPreviousPageCommand = new RelayCommand(_ => NavigatePreviewPrev());
            PreviewNextPageCommand = new RelayCommand(_ => NavigatePreviewNext());
            PreviewLastPageCommand = new RelayCommand(_ => NavigatePreviewLast());
            JumpToExcelRowCommand = new RelayCommand(_ =>
            {
                if (Records != null && Records.Count > 0 && int.TryParse(ExcelJumpRowText?.Trim(), out int targetRow))
                {
                    CurrentPreviewIndex = Math.Max(1, Math.Min(Records.Count, targetRow));
                }
            });
            PreviewLiveInputCommand = new RelayCommand(_ => NavigatePreviewLiveInput());

            ConnectPrinterCommand = new RelayCommand(_ => ExecuteConnectPrinter());
            ReadPrinterHardwareInfoCommand = new RelayCommand(_ => ExecuteConnectPrinter());
            ScanBluetoothPrintersCommand = new RelayCommand(async _ => await ExecuteScanBluetoothPrintersAsync());
            OpenBluetoothDiscoveryCommand = new RelayCommand(_ => ExecuteOpenBluetoothDiscovery());
            CalibrateCommand = new RelayCommand(_ => ExecutePrinterAction("GAPDETECT"));
        }

        public ICommand CalibrateCommand { get; private set; }

        public ICommand IncreasePaperWidthCommand { get; private set; }
        public ICommand DecreasePaperWidthCommand { get; private set; }
        public ICommand IncreasePaperHeightCommand { get; private set; }
        public ICommand DecreasePaperHeightCommand { get; private set; }
        public ICommand IncreaseGapHeightCommand { get; private set; }
        public ICommand DecreaseGapHeightCommand { get; private set; }
        public ICommand IncreasePrintDarknessCommand { get; private set; }
        public ICommand DecreasePrintDarknessCommand { get; private set; }
        public ICommand IncreasePrintSpeedCommand { get; private set; }
        public ICommand DecreasePrintSpeedCommand { get; private set; }
        public ICommand IncreasePrinterOffsetXCommand { get; private set; }
        public ICommand DecreasePrinterOffsetXCommand { get; private set; }
        public ICommand IncreasePrinterOffsetYCommand { get; private set; }
        public ICommand DecreasePrinterOffsetYCommand { get; private set; }
        public ICommand ResetPrinterOffsetCommand { get; private set; }
        public ICommand IncreaseTearOffOffsetCommand { get; private set; }
        public ICommand DecreaseTearOffOffsetCommand { get; private set; }
        public ICommand IncreaseBlineOffsetCommand { get; private set; }
        public ICommand DecreaseBlineOffsetCommand { get; private set; }
        public ICommand IncreasePostPrintOffsetCommand { get; private set; }
        public ICommand DecreasePostPrintOffsetCommand { get; private set; }
        public ICommand IncreasePostPrintCutIntervalCommand { get; private set; }
        public ICommand DecreasePostPrintCutIntervalCommand { get; private set; }
        public ICommand ApplyAdvancedHardwareSettingsCommand { get; private set; }

        private void ExecuteApplyAdvancedHardwareSettings()
        {
            SaveSettingsSilently(immediate: true);
            if (string.IsNullOrEmpty(SelectedPrinterName))
            {
                _dialogService.ShowMessage(BarcodePrint.Services.LocalizationService.Instance["Loc_c9db1a65"], BarcodePrint.Services.LocalizationService.Instance["Loc_9750ba73"], MessageBoxImage.Information);
                return;
            }
            var sb = new System.Text.StringBuilder();
            sb.Append($"OFFSET {PostPrintOffset} mm\r\n");
            if (LimitFeedMm > 0)
            {
                sb.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture, "LIMITFEED {0:F1} mm\r\n", LimitFeedMm));
            }
            if (PaperType == "BLINE")
            {
                sb.Append($"SET BLINE {BlineIntension}\r\n");
            }
            else if (PaperType != "CONTINUOUS")
            {
                sb.Append($"SET GAP {GapIntension}\r\n");
            }
            byte[] bytes = System.Text.Encoding.ASCII.GetBytes(sb.ToString());
            bool ok = _printerService.SendLabelPrintBytes(SelectedPrinterName, bytes, _cachedPrinters, out string err);
            if (ok)
                _dialogService.ShowMessage(BarcodePrint.Services.LocalizationService.Instance["Loc_46ac607e"], BarcodePrint.Services.LocalizationService.Instance["Loc_96a1a223"], MessageBoxImage.Information);
            else
                _dialogService.ShowMessage(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_663307ae"], err), BarcodePrint.Services.LocalizationService.Instance["Loc_18578b4c"], MessageBoxImage.Warning);
        }

        public ICommand IncreaseTableTitleSpacingCommand { get; private set; }
        public ICommand DecreaseTableTitleSpacingCommand { get; private set; }
        public ICommand IncreaseTableHeaderWidthCommand { get; private set; }
        public ICommand DecreaseTableHeaderWidthCommand { get; private set; }
        public ICommand IncreaseTableOffsetXCommand { get; private set; }
        public ICommand DecreaseTableOffsetXCommand { get; private set; }
        public ICommand IncreaseTableOffsetYCommand { get; private set; }
        public ICommand DecreaseTableOffsetYCommand { get; private set; }
        public ICommand IncreaseTableWidthCommand { get; private set; }
        public ICommand DecreaseTableWidthCommand { get; private set; }
        public ICommand IncreaseTableHeightCommand { get; private set; }
        public ICommand DecreaseTableHeightCommand { get; private set; }
        public ICommand IncreaseTableTitleOffsetXCommand { get; private set; }
        public ICommand DecreaseTableTitleOffsetXCommand { get; private set; }
        public ICommand IncreaseTableTitleOffsetYCommand { get; private set; }
        public ICommand DecreaseTableTitleOffsetYCommand { get; private set; }
        public ICommand IncreaseColRowHeightCommand { get; private set; }
        public ICommand DecreaseColRowHeightCommand { get; private set; }
        public ICommand MakeRowHeightsEqualCommand { get; private set; }

        public ICommand IncreaseSerialStepCommand { get; private set; }
        public ICommand DecreaseSerialStepCommand { get; private set; }
        public ICommand IncreaseSerialSizeCommand { get; private set; }
        public ICommand DecreaseSerialSizeCommand { get; private set; }
        public ICommand IncreaseSerialOffsetXCommand { get; private set; }
        public ICommand DecreaseSerialOffsetXCommand { get; private set; }
        public ICommand IncreaseSerialOffsetYCommand { get; private set; }
        public ICommand DecreaseSerialOffsetYCommand { get; private set; }

        public ICommand IncreaseDateTimeSizeCommand { get; private set; }
        public ICommand DecreaseDateTimeSizeCommand { get; private set; }
        public ICommand IncreaseDateTimeOffsetXCommand { get; private set; }
        public ICommand DecreaseDateTimeOffsetXCommand { get; private set; }
        public ICommand IncreaseDateTimeOffsetYCommand { get; private set; }
        public ICommand DecreaseDateTimeOffsetYCommand { get; private set; }

        public ICommand IncreasePrintRangeStartCommand { get; private set; }
        public ICommand DecreasePrintRangeStartCommand { get; private set; }
        public ICommand IncreasePrintRangeEndCommand { get; private set; }
        public ICommand DecreasePrintRangeEndCommand { get; private set; }

        public ICommand ToggleBoldCommand { get; private set; }
        public ICommand ToggleItalicCommand { get; private set; }

        public ICommand IncreaseSinglePrintCopiesCommand { get; private set; }
        public ICommand DecreaseSinglePrintCopiesCommand { get; private set; }
        public ICommand IncreaseExcelPrintCopiesCommand { get; private set; }
        public ICommand DecreaseExcelPrintCopiesCommand { get; private set; }
        public ICommand PrintSelectedRecordsCommand => ReprintSelectedRecordsCommand;
        public ICommand ReadPrinterHardwareInfoCommand { get; private set; }
        public ICommand ConnectPrinterCommand { get; private set; }

        public async void ExecuteConnectPrinter()
        {
            if (string.IsNullOrEmpty(TargetPrinterName))
            {
                _dialogService?.ShowWarning(BarcodePrint.Services.LocalizationService.Instance["Loc_5572ee8e"], BarcodePrint.Services.LocalizationService.Instance["Loc_54125139"]);
                return;
            }

            var targetInfo = _cachedPrinters?.FirstOrDefault(p => p.Name.Equals(TargetPrinterName, StringComparison.OrdinalIgnoreCase));

            // 미페어링 또는 가상 포트 미연결 블루투스 장치 선택 시 자동 페어링/포트 생성 안내 및 실행
            if (targetInfo != null && (!targetInfo.IsPaired || targetInfo.Name.Contains("(페어링 필요)") || targetInfo.Name.Contains("(가상포트 연결 필요)")))
            {
                bool isJustPort = targetInfo.Name.Contains("(가상포트 연결 필요)");
                string promptMsg = isJustPort
                    ? $"선택하신 [{targetInfo.FriendlyName}] 블루투스 프린터는 Windows에 등록되어 있으나 가상 직렬(COM) 포트가 아직 생성되지 않았습니다.\n\n지금 자동으로 직렬 포트(SPP) 서비스를 활성화하고 COM 포트를 연결하시겠습니까?"
                    : $"선택하신 [{targetInfo.FriendlyName}] 블루투스 프린터는 아직 Windows에 페어링되지 않았습니다.\n\n지금 자동으로 블루투스 페어링(기본 PIN: 0000 / 1234) 및 가상 직렬(COM) 포트 생성을 진행하시겠습니까?";

                bool confirmed = _dialogService != null && _dialogService.ShowQuestion(promptMsg, isJustPort ? BarcodePrint.Services.LocalizationService.Instance["Loc_4a6d079f"] : BarcodePrint.Services.LocalizationService.Instance["Loc_fc1857d5"]);

                if (confirmed)
                {
                    StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_1434f70d"], targetInfo.FriendlyName);

                    // 고유 MAC 주소(Address/Serial) 또는 장치명 정확히 추출 (MAC 주소 최우선)
                    string devId = "";
                    if (!string.IsNullOrEmpty(targetInfo.Address) && !targetInfo.Address.StartsWith("COM", StringComparison.OrdinalIgnoreCase))
                    {
                        devId = targetInfo.Address;
                    }
                    else if (!string.IsNullOrEmpty(targetInfo.Serial) && targetInfo.Serial != "-")
                    {
                        devId = targetInfo.Serial;
                    }
                    else
                    {
                        devId = targetInfo.FriendlyName;
                    }

                    var pairRes = await UsbPrinterHelper.PairAndSetupBluetoothPrinterAsync(devId);

                    if (pairRes.success)
                    {
                        targetInfo.IsPaired = true;

                        if (!string.IsNullOrEmpty(pairRes.portName))
                        {
                            targetInfo.PortName = pairRes.portName;
                            targetInfo.Name = $"[블루투스] {targetInfo.FriendlyName}";
                            targetInfo.Address = pairRes.portName;

                            ApplyPrinterFilter();
                            TargetPrinterName = targetInfo.Name;
                            SelectedPrinterName = targetInfo.Name;
                            BluetoothPortName = pairRes.portName;

                            _dialogService?.ShowMessage(pairRes.message + BarcodePrint.Services.LocalizationService.Instance["Loc_5403dc30"], BarcodePrint.Services.LocalizationService.Instance["Loc_215ee46b"], System.Windows.MessageBoxImage.Information);
                            ExecuteReadPrinterHardwareInfo(showLoadingPopup: true);
                        }
                        else
                        {
                            targetInfo.PortName = "";
                            targetInfo.Name = $"[블루투스] {targetInfo.FriendlyName} (가상포트 연결 필요)";
                            targetInfo.Address = "";

                            ApplyPrinterFilter();
                            TargetPrinterName = targetInfo.Name;
                            SelectedPrinterName = targetInfo.Name;
                            BluetoothPortName = "가상포트 연결 필요";

                            _dialogService?.ShowMessage(pairRes.message, BarcodePrint.Services.LocalizationService.Instance["Loc_4d071b56"], System.Windows.MessageBoxImage.Information);
                        }
                        return;
                    }
                    else
                    {
                        _dialogService?.ShowError(pairRes.message, BarcodePrint.Services.LocalizationService.Instance["Loc_687fa9ce"]);
                        return;
                    }
                }
                else
                {
                    return;
                }
            }

            // 블루투스 프린터의 경우 유효한 COM 포트 확인
            bool isBt = TargetPrinterName.StartsWith("[블루투스]", StringComparison.OrdinalIgnoreCase) || TargetPrinterName.Contains("블루투스") || IsFilterBt;
            if (isBt)
            {
                var cached = _cachedPrinters?.FirstOrDefault(p => p.Name.Equals(TargetPrinterName, StringComparison.OrdinalIgnoreCase));
                string devName = cached?.FriendlyName ?? TargetPrinterName;
                string cleanDevName = devName.Replace("[블루투스]", "").Trim();
                string realHardwarePort = UsbPrinterHelper.GetBluetoothPortForDeviceName(cleanDevName);
                if (string.IsNullOrEmpty(realHardwarePort) && cleanDevName != devName)
                {
                    realHardwarePort = UsbPrinterHelper.GetBluetoothPortForDeviceName(devName);
                }
                if (string.IsNullOrEmpty(realHardwarePort) && cached != null && !string.IsNullOrEmpty(cached.Address) && !cached.Address.StartsWith("COM", StringComparison.OrdinalIgnoreCase))
                {
                    realHardwarePort = UsbPrinterHelper.FindComPortForBluetoothMac(cached.Address);
                }

                // 시스템에 실제 할당된 포트가 있다면 그 포트를 최우선 사용하고 UI와 캐시를 일치시킴
                string targetPort = !string.IsNullOrEmpty(realHardwarePort) ? realHardwarePort : BluetoothPortName;
                if (string.IsNullOrEmpty(targetPort) || !Regex.IsMatch(targetPort, @"COM\d+", RegexOptions.IgnoreCase))
                {
                    if (!string.IsNullOrEmpty(_settings.BluetoothPortName) && Regex.IsMatch(_settings.BluetoothPortName, @"COM\d+", RegexOptions.IgnoreCase))
                    {
                        targetPort = _settings.BluetoothPortName;
                    }
                }

                if (string.IsNullOrEmpty(targetPort) || !Regex.IsMatch(targetPort, @"COM\d+", RegexOptions.IgnoreCase))
                {
                    _dialogService?.ShowWarning(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_f0a5f266"], TargetPrinterName), BarcodePrint.Services.LocalizationService.Instance["Loc_6c9b0d20"]);
                    return;
                }

                BluetoothPortName = targetPort;
                if (cached != null)
                {
                    cached.PortName = targetPort;
                    cached.Address = targetPort;
                }
                _settings.BluetoothPortName = targetPort;
                _settings.Save();
            }

            SelectedPrinterName = TargetPrinterName;
            ExecuteReadPrinterHardwareInfo(showLoadingPopup: true);
        }

        private bool _isReadingHardwareInfo = false;
        private System.Threading.CancellationTokenSource _hardwareInfoCts;

        public void CancelHardwareInfoQuery()
        {
            try { _hardwareInfoCts?.Cancel(); } catch { }
        }

        public async void ExecuteReadPrinterHardwareInfo(bool showLoadingPopup = true)
        {
            if (_isReadingHardwareInfo) return;
            _isReadingHardwareInfo = true;

            _hardwareInfoCts?.Cancel();
            _hardwareInfoCts = new System.Threading.CancellationTokenSource();
            var token = _hardwareInfoCts.Token;

            WpfView.ConnectionProgressWindow progressWin = null;
            try
            {
                if (string.IsNullOrEmpty(SelectedPrinterName))
                {
                    PrinterHardwareSummaryText = "⚠️ 선택된 프린터가 없습니다. 프린터를 먼저 선택해주세요.";
                    IsCurrentPrinterAuthorized = false;
                    return;
                }

                if (_settings != null)
                {
                    _settings.LastSelectedPrinterName = SelectedPrinterName;
                    _settings.Save();
                }

                PrinterHardwareSummaryText = string.Format(BarcodePrint.Services.LocalizationService.Instance["PrinterHwQueryingFmt"], SelectedPrinterName);

                // 연결 시도 안내 팝업 표시
                if (showLoadingPopup && Application.Current != null)
                {
                    try
                    {
                        var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current.MainWindow;
                        progressWin = new WpfView.ConnectionProgressWindow(SelectedPrinterName, owner);
                        progressWin.Cancelled += () =>
                        {
                            try { _hardwareInfoCts?.Cancel(); } catch { }
                        };
                        progressWin.Show();
                    }
                    catch { }
                }

                string currentPrinter = SelectedPrinterName;
                // 최대 4초 타임아웃을 적용하여 무한 대기 팝업 프리징 원천 방지
                var queryTask = System.Threading.Tasks.Task.Run(() => _printerService.GetPrinterHardwareDetails(currentPrinter, _cachedPrinters), token);
                var completedTask = await System.Threading.Tasks.Task.WhenAny(queryTask, System.Threading.Tasks.Task.Delay(4000, token));

                // 비동기 조회 완료 즉시 안내 팝업을 확실하게 닫아 메인 윈도우 프리징 방지
                if (progressWin != null)
                {
                    try { progressWin.Close(); } catch { }
                    progressWin = null;
                }

                if (token.IsCancellationRequested)
                {
                    var loc = BarcodePrint.Services.LocalizationService.Instance;
                    PrinterHardwareSummaryText = string.Format(loc["PrinterConnCancelledFmt"], currentPrinter);
                    PrinterStatusBadge = loc["PrinterConnCancelledBadge"];
                    PrinterStatusColor = "#64748B";
                    IsCurrentPrinterAuthorized = false;
                    return;
                }

                Dictionary<string, string> dict;
                if (completedTask == queryTask)
                {
                    dict = await queryTask;
                }
                else
                {
                    var loc = BarcodePrint.Services.LocalizationService.Instance;
                    dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    dict[loc["PrinterTimeoutStateKey"]] = loc["PrinterTimeoutStateVal"];
                    dict["STATUS"] = loc["PrinterTimeoutDetail"];
                }

                PrinterHardwareDetailsList.Clear();
                string serial = "-";
                foreach (var kvp in dict)
                {
                    PrinterHardwareDetailsList.Add(LocalizePrinterHardwareKvp(kvp));
                    if (kvp.Key.Equals("시리얼", StringComparison.OrdinalIgnoreCase))
                    {
                        serial = kvp.Value;
                    }
                }

                // 하드웨어 해상도(DPI) 전역 동기화 (300 DPI / 203 DPI 자동 반영)
                BarcodePrint.Services.PrinterService.SyncGlobalPrinterDpi(currentPrinter, dict);

                // 네트워크 프린터의 경우 수신된 모델명을 영구 저장하고 표시 이름 자동 승격
                string modelName = null;
                if (dict.TryGetValue("모델명", out string mdl) && !string.IsNullOrWhiteSpace(mdl) && mdl != "-")
                {
                    modelName = mdl.Trim();
                    if (_settings != null && (currentPrinter.StartsWith("[네트워크]", StringComparison.OrdinalIgnoreCase) || IsFilterLan))
                    {
                        _settings.LastTcpPrinterModel = modelName;
                        _settings.Save();
                    }
                }

                // 캐시된 프린터 정보에 실제 수신된 하드웨어 시리얼 번호 및 모델명 반영
                var cachedInfo = _cachedPrinters?.FirstOrDefault(p => p.Name.Equals(currentPrinter, StringComparison.OrdinalIgnoreCase));
                if (cachedInfo != null)
                {
                    if (!string.IsNullOrEmpty(serial) && serial != "-") cachedInfo.Serial = serial;
                    if (!string.IsNullOrEmpty(modelName))
                    {
                        cachedInfo.FriendlyName = modelName;
                        if (cachedInfo.Type.Equals("LAN", StringComparison.OrdinalIgnoreCase))
                        {
                            string newDisplayName = $"[네트워크] {modelName}";
                            if (!cachedInfo.Name.Equals(newDisplayName, StringComparison.OrdinalIgnoreCase))
                            {
                                cachedInfo.Name = newDisplayName;
                                // 콤보박스 목록 갱신 반영
                                ApplyPrinterFilter();
                            }
                        }
                    }
                }

                bool isSuccess = dict.TryGetValue("IS_SUCCESS", out string succ) && succ == "true";
                if (!isSuccess)
                {
                    // 💡 [2차 안전 폴백]: TSPL 하드웨어 직렬 응답이 없더라도 Windows 인쇄 스풀러 상 온라인/준비 상태인 경우
                    // 일부 PC(포트 독점, 보안 차단, 양방향 미지원 포트 등)에서도 정상 인쇄가 가능하도록 자동 폴백 승인
                    bool isSpoolerOnline = false;
                    try
                    {
                        var spoolerTask = System.Threading.Tasks.Task.Run(() => PrinterOnlineDetector.CheckIsPrinterOnline(currentPrinter), token);
                        var spoolerDone = await System.Threading.Tasks.Task.WhenAny(spoolerTask, System.Threading.Tasks.Task.Delay(2000, token));
                        if (spoolerDone == spoolerTask && !token.IsCancellationRequested)
                        {
                            isSpoolerOnline = await spoolerTask;
                        }
                    }
                    catch { }

                    if (isSpoolerOnline)
                    {
                        isSuccess = true;
                        dict["IS_SUCCESS"] = "true";
                        dict["통신 모드"] = "Windows 스풀러 인쇄 모드 (단방향)";
                    }
                }

                if (!isSuccess)
                {
                    var loc = BarcodePrint.Services.LocalizationService.Instance;
                    IsCurrentPrinterAuthorized = false;
                    PrinterHardwareSummaryText = string.Format(loc["PrinterNoResponseFmt"], currentPrinter);
                    PrinterStatusBadge = loc["PrinterOfflineBadge"];
                    PrinterStatusColor = "#DC2626";
                    PrinterSerialLogger.WriteLog($"[프린터 하드웨어 점검] 대상: {currentPrinter}, 통신 응답 없음 (오프라인)");
                }
                else
                {
                    bool isSpoolerFallback = dict.TryGetValue("통신 모드", out string cmVal) && cmVal.Contains("스풀러");

                    // 하드웨어 시리얼 번호 정품 라이선스 검증
                    bool isAuth = ValidatePrinterAuthorization(serial);
                    var licenseMode = TrialLicenseManager.EvaluateLicense(isAuth, serial, currentPrinter);
                    UpdateTrialLicenseState();

                    PrinterSerialLogger.WriteLog($"[프린터 시리얼 검증] 대상: {currentPrinter}, 수신 시리얼: {serial}, 모드: {(isSpoolerFallback ? "스풀러 모드" : "TSPL 다이렉트")}, 라이선스 상태: {licenseMode}");

                    var locConn = BarcodePrint.Services.LocalizationService.Instance;
                    IsCurrentPrinterAuthorized = true;
                    if (isSpoolerFallback)
                    {
                        PrinterHardwareSummaryText = string.Format(locConn["PrinterConnectedSpoolerFmt"], currentPrinter);
                        PrinterStatusBadge = locConn["PrinterReadySpoolerBadge"];
                        PrinterStatusColor = "#16A34A";
                    }
                    else
                    {
                        PrinterHardwareSummaryText = string.Format(locConn["PrinterConnectedSerialFmt"], currentPrinter, serial);
                        PrinterStatusBadge = locConn["PrinterReadyBadge"];
                        PrinterStatusColor = "#16A34A";

                        // UI 스레드 프리징을 방지하기 위해 백그라운드 태스크로 상태 조회 실행
                        CheckRealtimePrinterStatus();
                    }
                }

                // UI 인쇄 버튼 상태 강제 즉시 갱신
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
            catch (Exception ex)
            {
                PrinterHardwareSummaryText = string.Format(BarcodePrint.Services.LocalizationService.Instance["PrinterQueryFailedFmt"], ex.Message);
                IsCurrentPrinterAuthorized = false;
            }
            finally
            {
                if (progressWin != null)
                {
                    try { progressWin.Close(); } catch { }
                    progressWin = null;
                }
                _hardwareInfoCts = null;
                _isReadingHardwareInfo = false;
            }
        }

        private static KeyValuePair<string, string> LocalizePrinterHardwareKvp(KeyValuePair<string, string> kvp)
        {
            var loc = BarcodePrint.Services.LocalizationService.Instance;
            string k = kvp.Key;
            string v = kvp.Value ?? "";

            switch (k)
            {
                case "통신 모드": k = loc["HwSpecCommMode"]; break;
                case "해상도": k = loc["HwSpecResolution"]; break;
                case "모델명": k = loc["HwSpecModel"]; break;
                case "시리얼": k = loc["HwSpecSerial"]; break;
                case "펌웨어": k = loc["HwSpecFirmware"]; break;
                case "누적거리": k = loc["HwSpecMileage"]; break;
                case "센서타입": k = loc["HwSpecSensorType"]; break;
                case "용지폭": k = loc["HwSpecPaperWidth"]; break;
                case "용지길이": k = loc["HwSpecPaperLength"]; break;
                case "간격(Gap)": k = loc["HwSpecGap"]; break;
                case "표시(Bline)": k = loc["HwSpecBline"]; break;
                case "리본사용": k = loc["HwSpecRibbon"]; break;
                case "커터사용": k = loc["HwSpecCutter"]; break;
                case "인쇄후작업": k = loc["HwSpecPostPrint"]; break;
                case "인쇄속도": k = loc["HwSpecPrintSpeed"]; break;
                case "인쇄농도": k = loc["HwSpecPrintDensity"]; break;
                case "갭 감도": k = loc["HwSpecGapInt"]; break;
                case "블랙마크 감도": k = loc["HwSpecBlineInt"]; break;
                case "연속지 감도": k = loc["HwSpecContInt"]; break;
                case "용지 공급 오프셋": k = loc["HwSpecFeedOffset"]; break;
                case "최대 인쇄 거리": k = loc["HwSpecLimitFeed"]; break;
                case "인쇄 기준점": k = loc["HwSpecRefPoint"]; break;
                case "IP 주소": k = loc["HwSpecIpAddr"]; break;
                case "MAC 주소": k = loc["HwSpecMacAddr"]; break;
                case "COM 포트": k = loc["HwSpecComPort"]; break;
                case "연결 포트": k = loc["HwSpecConnPort"]; break;
                case "연결 방식": k = loc["HwSpecConnType"]; break;
                case "실시간 상태": k = loc["HwSpecLiveStatus"]; break;
            }

            if (v == "TSPL 양방향 모드") v = loc["HwSpecTsplBidi"];
            else if (v.StartsWith("Windows 스풀러 인쇄 모드")) v = loc["HwSpecSpoolerMode"];
            else if (v.Contains("(수동)")) v = v.Replace("(수동)", loc["HwSpecManualSuffix"]);
            else if (v == "정상 준비 (Ready)") v = loc["HwStatusReady"];
            else if (v == "정상 준비 (스풀러 인쇄 모드)") v = loc["HwStatusReadySpooler"];
            else if (v == "정상 준비 (블루투스 직렬 모드)") v = loc["HwStatusReadyBtSerial"];
            else if (v == "오프라인 (USB 케이블 미연결 / 전원 꺼짐)") v = loc["HwStatusOfflineUsb"];
            else if (v == "오프라인 (네트워크 응답 없음 / 전원 꺼짐)") v = loc["HwStatusOfflineNet"];
            else if (v == "오프라인 (블루투스 미연결 / 전원 꺼짐)") v = loc["HwStatusOfflineBt"];
            else if (v == "오프라인 (통신 응답 없음)") v = loc["HwStatusOfflineNoResp"];
            else if (v == "오프라인 (WorkOffline)") v = loc["HwStatusOfflineWork"];

            return new KeyValuePair<string, string>(k, v);
        }

        private void ExecuteOpenDesignEditor()
        {
            try
            {
                var win = new WpfView.DesignEditorWindow
                {
                    DataContext = this,
                    Owner = System.Windows.Application.Current?.MainWindow
                };
                win.Show();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"디자인 편집기 창 열기 오류: {ex.Message}");
            }
        }

        public void ExecuteOpenPrintSetupDialog()
        {
            try
            {
                TargetPrinterName = SelectedPrinterName;
                var dlg = new WpfView.PrintSetupDialog(this)
                {
                    Owner = System.Windows.Application.Current?.MainWindow
                };
                dlg.ShowDialog();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"라벨 인쇄 설정 다이얼로그 열기 오류: {ex.Message}");
            }
        }

        private void ExecuteOpenPrinterSettings()
        {
            try
            {
                TargetPrinterName = SelectedPrinterName;
                var win = new WpfView.PrinterSettingsWindow
                {
                    DataContext = this,
                    Owner = System.Windows.Application.Current?.MainWindow
                };
                win.ShowDialog();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"프린터 설정 창 열기 오류: {ex.Message}");
            }
        }

        private void ExecuteOpenAbout()
        {
            try
            {
                var win = new WpfView.AboutWindow
                {
                    Owner = System.Windows.Application.Current?.MainWindow
                };
                win.ShowDialog();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"프로그램 정보 창 열기 오류: {ex.Message}");
            }
        }

        public void ExecuteOpenColumnFormat(object param)
        {
            try
            {
                int colIndex = 1;
                if (param != null && int.TryParse(param.ToString(), out int parsed))
                {
                    colIndex = parsed;
                }

                var dlg = new WpfView.ColumnFormatDialog(this, colIndex)
                {
                    Owner = System.Windows.Application.Current?.MainWindow
                };
                dlg.ShowDialog();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"컬럼 서식 창 열기 오류: {ex.Message}");
            }
        }

        private void ExecuteAutoDetectUsbPrinters()
        {
            try
            {
                // 1. USB 프린터 하드웨어 스캔 및 목록 갱신 (라벨 배출 명령 없이 장치만 탐색)
                RefreshPrinters();

                if (AvailablePrinters.Count > 0)
                {
                    if (string.IsNullOrEmpty(SelectedPrinterName) || !AvailablePrinters.Contains(SelectedPrinterName))
                    {
                        SelectedPrinterName = AvailablePrinters[0];
                    }

                    StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_833da6ca"], SelectedPrinterName);
                    _dialogService?.ShowMessage(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_c171b185"], SelectedPrinterName), BarcodePrint.Services.LocalizationService.Instance["Loc_edc0ac3c"], System.Windows.MessageBoxImage.Information);

                    // 하드웨어 정보 실시간 조회
                    ExecuteReadPrinterHardwareInfo();
                }
                else
                {
                    StatusMessage = BarcodePrint.Services.LocalizationService.Instance["Loc_b51741f5"];
                    _dialogService?.ShowWarning(BarcodePrint.Services.LocalizationService.Instance["Loc_0f48bb04"], BarcodePrint.Services.LocalizationService.Instance["Loc_fe5bad31"]);
                }
            }
            catch (Exception ex)
            {
                StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_69c482ff"], ex.Message);
                _dialogService?.ShowError(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_2e91333a"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"]);
            }
        }

        private async Task ExecuteScanNetworkPrintersAsync()
        {
            try
            {
                IsScanningNetwork = true;
                StatusMessage = BarcodePrint.Services.LocalizationService.Instance["Loc_7e12de4f"];
                var found = await UsbPrinterHelper.ScanSubnetForXprinterTcpAsync();
                if (found != null && found.Count > 0)
                {
                    foreach (var p in found)
                    {
                        var existing = _cachedPrinters.FirstOrDefault(x => x.Address == p.Address);
                        if (existing != null)
                        {
                            existing.Name = p.Name;
                            existing.FriendlyName = p.FriendlyName;
                            existing.Serial = p.Serial;
                        }
                        else
                        {
                            _cachedPrinters.Add(p);
                        }
                    }
                    ApplyPrinterFilter();
                    SelectedPrinterName = found[0].Name;
                    TcpPrinterIp = found[0].Address;
                    StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_dc1a16cf"], found.Count, found[0].Name);
                    _dialogService?.ShowMessage(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_8322f9a0"], found.Count, found[0].Name, found[0].Serial), BarcodePrint.Services.LocalizationService.Instance["Loc_fb36c81c"], System.Windows.MessageBoxImage.Information);
                    
                    // 하드웨어 정보 즉시 실시간 조회
                    ExecuteReadPrinterHardwareInfo();
                }
                else
                {
                    StatusMessage = BarcodePrint.Services.LocalizationService.Instance["Loc_5a16adc5"];
                    _dialogService?.ShowWarning(BarcodePrint.Services.LocalizationService.Instance["Loc_92c9bcc7"], BarcodePrint.Services.LocalizationService.Instance["Loc_9b69a2be"]);
                }
            }
            catch (Exception ex)
            {
                StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_aca92229"], ex.Message);
                _dialogService?.ShowError(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_aca92229"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"]);
            }
            finally
            {
                IsScanningNetwork = false;
            }
        }

        private void ExecuteTestTcpConnection()
        {
            try
            {
                if (string.IsNullOrEmpty(TcpPrinterIp))
                {
                    _dialogService?.ShowWarning(BarcodePrint.Services.LocalizationService.Instance["Loc_473ed1c3"], BarcodePrint.Services.LocalizationService.Instance["Loc_3bd23330"]);
                    return;
                }

                StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_96b01e6f"], TcpPrinterIp, TcpPrinterPort);
                string res = UsbPrinterHelper.QueryTsplSerialViaTcp(TcpPrinterIp, TcpPrinterPort, 1200);
                if (!string.IsNullOrEmpty(res) && res != "-")
                {
                    StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_33bf138f"], res);

                    // 통신 성공한 장치를 즉시 캐시 및 인쇄 대상 프린터로 자동 등록 및 선택
                    string netDeviceName = $"[네트워크] {TcpPrinterIp}";
                    var existing = _cachedPrinters.FirstOrDefault(p => p.Type == "LAN" && p.Address == TcpPrinterIp);
                    if (existing != null)
                    {
                        existing.Serial = res;
                        netDeviceName = existing.Name;
                    }
                    else
                    {
                        _cachedPrinters.Add(new UsbPrinterInfo
                        {
                            Name = netDeviceName,
                            FriendlyName = "Network Printer",
                            PortName = $"{TcpPrinterIp}:{TcpPrinterPort}",
                            Serial = res,
                            Type = "LAN",
                            Address = TcpPrinterIp
                        });
                    }

                    ApplyPrinterFilter();
                    SelectedPrinterName = netDeviceName;

                    _dialogService?.ShowMessage(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_8c796df6"], TcpPrinterIp, TcpPrinterPort, res), BarcodePrint.Services.LocalizationService.Instance["Loc_14a49300"], System.Windows.MessageBoxImage.Information);

                    // 우측 하드웨어 정보 실시간 자동 로드
                    ExecuteReadPrinterHardwareInfo();
                }
                else
                {
                    StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_75f0ddda"], TcpPrinterIp, TcpPrinterPort);
                    _dialogService?.ShowWarning(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_a9d002e7"], TcpPrinterIp, TcpPrinterPort), BarcodePrint.Services.LocalizationService.Instance["Loc_b6b9df8b"]);
                }
            }
            catch (Exception ex)
            {
                _dialogService?.ShowError(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_d0e270c6"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"]);
            }
        }

        private async void ExecuteTestBluetoothConnection()
        {
            try
            {
                if (string.IsNullOrEmpty(BluetoothPortName))
                {
                    _dialogService?.ShowWarning(BarcodePrint.Services.LocalizationService.Instance["Loc_8ab93596"], BarcodePrint.Services.LocalizationService.Instance["Loc_2ffd1b6f"]);
                    return;
                }

                StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_c9052dc8"], BluetoothPortName);
                var prevCursor = System.Windows.Input.Mouse.OverrideCursor;
                System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;

                string res = null;
                try
                {
                    res = await Task.Run(() => UsbPrinterHelper.QueryTsplSerialViaCom(BluetoothPortName, 9600, 2500));
                }
                finally
                {
                    System.Windows.Input.Mouse.OverrideCursor = prevCursor;
                }

                if (!string.IsNullOrEmpty(res))
                {
                    string realDevName = UsbPrinterHelper.GetBluetoothDeviceNameForPort(BluetoothPortName);
                    if (string.IsNullOrEmpty(realDevName) || realDevName == BluetoothPortName)
                    {
                        realDevName = (res.StartsWith("XP-") || res.StartsWith("Xprinter")) ? res : "Xprinter (Bluetooth)";
                    }
                    string btDeviceName = !string.IsNullOrEmpty(realDevName) ? $"[블루투스] {realDevName}" : "[블루투스] 블루투스 라벨 프린터";
                    StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_5d07faa5"], realDevName, res);

                    // 통신 성공한 블루투스 장치를 즉시 캐시 및 인쇄 대상 프린터로 자동 등록 및 선택
                    var existing = _cachedPrinters.FirstOrDefault(p => p.Type == "Bluetooth" && (p.PortName == BluetoothPortName || p.FriendlyName == realDevName));
                    if (existing != null)
                    {
                        existing.Name = btDeviceName;
                        existing.FriendlyName = realDevName;
                        existing.Serial = res;
                        existing.PortName = BluetoothPortName;
                    }
                    else
                    {
                        _cachedPrinters.Add(new UsbPrinterInfo
                        {
                            Name = btDeviceName,
                            FriendlyName = realDevName,
                            PortName = BluetoothPortName,
                            Serial = res,
                            Type = "Bluetooth",
                            Address = BluetoothPortName
                        });
                    }

                    ApplyPrinterFilter();
                    SelectedPrinterName = btDeviceName;
                    TargetPrinterName = btDeviceName;

                    _dialogService?.ShowMessage(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_fc0dc951"], realDevName, BluetoothPortName, res), BarcodePrint.Services.LocalizationService.Instance["Loc_a169b0e7"], System.Windows.MessageBoxImage.Information);

                    // 우측 하드웨어 정보 실시간 자동 로드
                    ExecuteReadPrinterHardwareInfo();
                }
                else
                {
                    StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_cf60bc5e"], BluetoothPortName);
                    _dialogService?.ShowWarning(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_0689af2d"], BluetoothPortName), BarcodePrint.Services.LocalizationService.Instance["Loc_283054ac"]);
                }
            }
            catch (Exception ex)
            {
                _dialogService?.ShowError(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_203a3da8"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"]);
            }
        }

        private void ExecuteOpenBluetoothSettings()
        {
            try
            {
                Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true });
            }
            catch
            {
                try
                {
                    Process.Start(new ProcessStartInfo("control", "bthprops.cpl") { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    _dialogService?.ShowError(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_e1e04a4a"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"]);
                }
            }
        }

        private void ExecuteOpenBluetoothComPortSettings()
        {
            try
            {
                Process.Start(new ProcessStartInfo("control", "bthprops.cpl") { UseShellExecute = true });
                _dialogService?.ShowMessage(
                    "Windows 블루투스 COM 포트 설정 창이 열렸습니다.\n\n" +
                    "■ 장치별 COM 포트 추가 방법:\n" +
                    "1. 상단 [COM 포트] 탭으로 이동합니다.\n" +
                    "2. [추가...] 버튼을 클릭합니다.\n" +
                    "3. '발신(이 컴퓨터가 연결 시작)'을 선택하고 원하는 블루투스 프린터를 선택합니다.\n" +
                    "4. [확인]을 누르면 해당 프린터 전용 COM 포트(예: COM3, COM4 등)가 생성됩니다.\n\n" +
                    "생성된 포트 번호를 프로그램의 [블루투스 COM]에서 선택하여 연결 점검을 진행하세요.",
                    "Windows 블루투스 COM 포트 추가 안내",
                    System.Windows.MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                _dialogService?.ShowError(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_857c7227"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"]);
            }
        }

        private void ExecuteOpenBluetoothDiscovery()
        {
            try
            {
                var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
                    ?? Application.Current?.MainWindow;
                var dlg = new WpfView.BluetoothDiscoveryDialog();
                if (owner != null && owner != dlg) dlg.Owner = owner;
                if (dlg.ShowDialog() != true) return;

                string port = dlg.ViewModel.PairedPortName;
                string devName = dlg.ViewModel.PairedDeviceName;
                if (string.IsNullOrEmpty(port)) return;

                string displayName = $"[BT] {devName} ({port})";
                UsbPrinterInfo targetEntry = _cachedPrinters?.FirstOrDefault(p =>
                    !string.IsNullOrEmpty(p.PortName) &&
                    p.PortName.Equals(port, StringComparison.OrdinalIgnoreCase));

                if (targetEntry == null)
                {
                    targetEntry = new UsbPrinterInfo
                    {
                        Name = displayName,
                        FriendlyName = devName,
                        PortName = port,
                        Address = port,
                        Serial = dlg.ViewModel.PairedMac12,
                        Type = "Bluetooth",
                        IsPaired = true
                    };
                    _cachedPrinters?.Add(targetEntry);
                }
                else
                {
                    targetEntry.Name = displayName;
                    targetEntry.FriendlyName = devName;
                    targetEntry.Type = "Bluetooth";
                    targetEntry.IsPaired = true;
                    targetEntry.Address = port;
                }

                _userSelectedConnectionTab = true;
                SelectedConnectionType = "BT";
                ApplyPrinterFilter();

                string finalName = targetEntry?.Name ?? displayName;
                if (!AvailablePrinters.Contains(finalName))
                {
                    finalName = AvailablePrinters.FirstOrDefault(x => x.IndexOf(devName, StringComparison.OrdinalIgnoreCase) >= 0) ?? finalName;
                }

                BluetoothPortName = port;
                TargetPrinterName = finalName;
                SelectedPrinterName = finalName;
                if (_settings != null)
                {
                    _settings.LastSelectedPrinterName = finalName;
                    _settings.BluetoothPortName = port;
                    _settings.Save();
                }
                CheckRealtimePrinterStatus();

                var loc = BarcodePrint.Services.LocalizationService.Instance;
                StatusMessage = string.Format(loc["BtDiscConnectedToast"], devName, port);
            }
            catch (Exception ex)
            {
                _dialogService?.ShowError(
                    string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_c60d61d3"], ex.Message),
                    BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"]);
            }
        }

        private async Task ExecuteScanBluetoothPrintersAsync()
        {
            try
            {
                IsScanningBluetooth = true;
                StatusMessage = BarcodePrint.Services.LocalizationService.Instance["Loc_f7eef904"];
                var found = await UsbPrinterHelper.ScanBluetoothPrintersAsync();
                if (found != null && found.Count > 0)
                {
                    Func<string, string> normKey = s => (s ?? "").Replace(":", "").Replace("-", "").Replace(" ", "").Trim().ToUpperInvariant();

                    foreach (var p in found)
                    {
                        string pMac = normKey(p.Address);
                        string pSerial = normKey(p.Serial);
                        string pName = normKey(p.FriendlyName);

                        // 블루투스 장치 동일성 판단: 고유 MAC 주소 일치 우선 -> 유효 포트 일치 -> 이름 일치
                        // (주의: PortName이 둘 다 빈 문자열 ""인 미페어링 장치들을 동일 장치로 오인해 덮어쓰지 않음)
                        var existing = _cachedPrinters.FirstOrDefault(x =>
                            x.Type == "Bluetooth" && (
                                (!string.IsNullOrEmpty(pMac) && normKey(x.Address) == pMac) ||
                                (!string.IsNullOrEmpty(pSerial) && normKey(x.Serial) == pSerial && pSerial != "-") ||
                                (!string.IsNullOrEmpty(p.PortName) && !string.IsNullOrEmpty(x.PortName) && x.PortName.Equals(p.PortName, StringComparison.OrdinalIgnoreCase)) ||
                                (string.IsNullOrEmpty(p.PortName) && string.IsNullOrEmpty(x.PortName) && normKey(x.FriendlyName) == pName)
                            )
                        );

                        if (existing != null)
                        {
                            existing.Name = p.Name;
                            existing.FriendlyName = p.FriendlyName;
                            existing.PortName = p.PortName;
                            existing.Serial = p.Serial;
                            existing.Address = p.Address;
                            existing.IsPaired = p.IsPaired;
                        }
                        else
                        {
                            _cachedPrinters.Add(p);
                        }
                    }
                    ApplyPrinterFilter();

                    // 자동 연결 및 강제 선택 방지: 기존 선택 유지 및 사용자 직접 연결 유도
                    if (string.IsNullOrEmpty(SelectedPrinterName) || !AvailablePrinters.Contains(SelectedPrinterName))
                    {
                        TargetPrinterName = found[0].Name;
                    }

                    StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_599a5329"], found.Count);

                    var devSummary = string.Join("\n", found.Select(f => $"• {f.Name} (포트: {f.PortName})"));
                    _dialogService?.ShowMessage(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_0f0a4ecc"], found.Count, devSummary), BarcodePrint.Services.LocalizationService.Instance["Loc_1c64929c"], System.Windows.MessageBoxImage.Information);
                }
                else
                {
                    StatusMessage = BarcodePrint.Services.LocalizationService.Instance["Loc_ec37b942"];
                    _dialogService?.ShowWarning(BarcodePrint.Services.LocalizationService.Instance["Loc_879986c7"], BarcodePrint.Services.LocalizationService.Instance["Loc_effe45e6"]);
                }
            }
            catch (Exception ex)
            {
                StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_c60d61d3"], ex.Message);
                _dialogService?.ShowError(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_c60d61d3"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"]);
            }
            finally
            {
                IsScanningBluetooth = false;
            }
        }
    }
}
