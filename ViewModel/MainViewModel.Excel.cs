using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using Argon;
using BarcodePrint.Model;

namespace BarcodePrint.ViewModel
{
    public partial class MainViewModel
    {
        public void ExecuteExportToExcel()
        {
            if (Records == null || Records.Count == 0)
            {
                _dialogService.ShowMessage(BarcodePrint.Services.LocalizationService.Instance["Loc_750d6665"], BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxImage.Information);
                return;
            }

            string defaultName = $"LabelMaster_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx";
            if (_dialogService.ShowSaveFileDialog("Excel 워크시트 (*.xlsx)|*.xlsx", ".xlsx", defaultName, out string filePath))
            {
                bool success = _excelService.ExportToExcel(Records, _settings, filePath, out string err);
                if (success)
                {
                    StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_755cde50"], filePath);
                    _dialogService.ShowMessage(BarcodePrint.Services.LocalizationService.Instance["Loc_d69c51aa"], BarcodePrint.Services.LocalizationService.Instance["Loc_4f8e308f"], MessageBoxImage.Information);
                }
                else
                {
                    StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_cd9a8030"], err);
                    _dialogService.ShowError(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_aac45a94"], err), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"]);
                }
            }
        }

        public void ExecuteImportExcelForSelectedElement(string specifiedFilePath = null)
        {
            string filePath = specifiedFilePath;
            if (string.IsNullOrWhiteSpace(filePath))
            {
                if (!_dialogService.ShowOpenFileDialog("Excel 워크시트 (*.xlsx;*.xls)|*.xlsx;*.xls", ".xlsx", out filePath))
                {
                    return;
                }
            }

            if (!File.Exists(filePath))
            {
                _dialogService.ShowError(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_48070091"], filePath), BarcodePrint.Services.LocalizationService.Instance["Loc_9bf2846f"]);
                return;
            }

            // 팝업 없이 첫 번째 시트의 전체 데이터 직접 로드
            var sheets = _excelService.GetSheetNames(filePath);
            string sheetName = (sheets != null && sheets.Count > 0) ? sheets[0] : "";

            bool success = _excelService.ImportFromExcelWithMapping(filePath, sheetName, null, out List<string> headers, out List<PrintRecordModel> importedRecords, out string err);
            if (success)
            {
                Records.Clear();
                int idx = 0;
                foreach (var rec in importedRecords)
                {
                    idx++;
                    rec.Index = idx;
                    Records.Add(rec);
                }
                _recordCounter = idx;

                _loadedExcelFilePath = filePath;
                if (_currentTemplate != null)
                {
                    _currentTemplate.ExcelFilePath = filePath;
                    _currentTemplate.ExcelFileName = Path.GetFileName(filePath);
                }
                LoadedExcelHeaders = headers != null ? new List<string>(headers) : new List<string>();
                LoadedExcelFileName = Path.GetFileName(filePath);
                RebuildAvailableExcelColumnOptions();
                CurrentPreviewIndex = Records.Count > 0 ? 1 : 0;
                if (Records.Count > 0)
                {
                    SelectedRecord = Records[0];
                }

                // 엑셀 로드 시 요소들을 임의로 자동 매핑하지 않고, 사용자가 선택한 매핑만 유지하도록 함
                RefreshTableCells();

                OnPropertyChanged(nameof(AvailableExcelColumnOptions));
                OnPropertyChanged(nameof(IsExcelFileLoaded));
                OnPropertyChanged(nameof(LoadedExcelFileName));
                OnPropertyChanged(nameof(Records));
                OnPropertyChanged(nameof(SelectedElementExcelColumn));
                OnPropertyChanged(nameof(IsSelectedElementExcelLinked));
                OnPropertyChanged(nameof(IsSelectedElementExcelNotLinked));
                OnPropertyChanged(nameof(IsSelectedElementExcelPending));
                OnPropertyChanged(nameof(SelectedElementContent));
                NotifyAllColumnsEffectiveTextChanged();
                ActiveColumnCountChanged?.Invoke(ActiveColumnCount);
                UpdatePreview();

                StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_1aca34be"], LoadedExcelFileName, Records.Count, LoadedExcelHeaders.Count);
                _dialogService.ShowMessage(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_2feedd5c"], Records.Count, LoadedExcelHeaders.Count), BarcodePrint.Services.LocalizationService.Instance["Loc_f3ee49ec"], MessageBoxImage.Information);
            }
            else
            {
                StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_c4ac0735"], err);
                _dialogService.ShowError(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_92b0bf5c"], err), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"]);
            }
        }

        public void ExecuteImportFromExcel(string specifiedFilePath = null)
        {
            // 요소가 선택되어 있든 아니든 동일하게 팝업 없이 엑셀 전체 데이터 로드
            ExecuteImportExcelForSelectedElement(specifiedFilePath);
        }

        public void TryRestoreExcelFromTemplate(string excelFilePath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(excelFilePath) || !File.Exists(excelFilePath)) return;

                var sheets = _excelService.GetSheetNames(excelFilePath);
                string sheetName = (sheets != null && sheets.Count > 0) ? sheets[0] : "";

                if (_excelService.ImportFromExcelWithMapping(excelFilePath, sheetName, null, out List<string> headers, out List<PrintRecordModel> importedRecords, out _))
                {
                    Records.Clear();
                    int idx = 0;
                    foreach (var rec in importedRecords)
                    {
                        idx++;
                        rec.Index = idx;
                        Records.Add(rec);
                    }
                    _recordCounter = idx;

                    _loadedExcelFilePath = excelFilePath;
                    LoadedExcelHeaders = headers != null ? new List<string>(headers) : new List<string>();
                    LoadedExcelFileName = Path.GetFileName(excelFilePath);
                    RebuildAvailableExcelColumnOptions();
                    CurrentPreviewIndex = Records.Count > 0 ? 1 : 0;
                    if (Records.Count > 0)
                    {
                        SelectedRecord = Records[0];
                    }
                    RefreshTableCells();
                    ActiveColumnCountChanged?.Invoke(ActiveColumnCount);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"TryRestoreExcelFromTemplate Error: {ex.Message}");
            }
        }

        public void ExecuteImportBackup()
        {
            try
            {
                string backupDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "backup");
                if (!Directory.Exists(backupDir)) Directory.CreateDirectory(backupDir);

                if (_dialogService.ShowOpenFileDialog("LabelMaster Backup (*.bak)|*.bak|Text Backup (*.txt)|*.txt|All Files (*.*)|*.*", ".bak", out string filePath))
                {
                    var recoveredList = _excelService.ImportBackup(filePath, out string err);
                    if (recoveredList == null || recoveredList.Count == 0)
                    {
                        _dialogService.ShowWarning(err ?? BarcodePrint.Services.LocalizationService.Instance["Loc_2d7cd13a"], BarcodePrint.Services.LocalizationService.Instance["Loc_3f4532c8"]);
                        return;
                    }

                    Records.Clear();
                    int idx = 0;
                    foreach (var item in recoveredList)
                    {
                        idx++;
                        item.Index = idx;
                        Records.Add(item);
                    }
                    _recordCounter = idx;

                    SaveHistoryRecords();

                    StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_46dac41a"], Path.GetFileName(filePath), Records.Count);
                    _dialogService.ShowMessage(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_226748d0"], Path.GetFileName(filePath), Records.Count), 
                                               "백업 복구 완료", MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_1d55d103"], ex.Message);
                _dialogService.ShowError(string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_3d9f64dd"], ex.Message), BarcodePrint.Services.LocalizationService.Instance["Loc_08ffab5e"]);
            }
        }

        public void SaveHistoryRecords()
        {
            try
            {
                var recordList = Records.ToList();

                // 1. Info 폴더 생성 및 JSON 파일 저장
                string infoDir = AppDataPathHelper.WritableInfoDirectory;
                if (!Directory.Exists(infoDir))
                {
                    Directory.CreateDirectory(infoDir);
                }

                string jsonPath = Path.Combine(infoDir, "print_history.json");
                string json = JsonConvert.SerializeObject(recordList, Formatting.Indented);
                AppDataPathHelper.WriteAllTextAtomic(jsonPath, json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"SaveHistoryRecords Error: {ex.Message}");
            }
        }

        public void LoadHistoryRecords()
        {
            try
            {
                string infoDir = AppDataPathHelper.WritableInfoDirectory;
                string jsonPath = Path.Combine(infoDir, "print_history.json");
                string legacyJsonPath = Path.Combine(AppDataPathHelper.LegacyInfoDirectory, "print_history.json");
                string rootJsonPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "print_history.json");
                
                List<PrintRecordModel> loadedList = null;

                if (File.Exists(jsonPath))
                {
                    string json = File.ReadAllText(jsonPath, Encoding.UTF8);
                    loadedList = JsonConvert.DeserializeObject<List<PrintRecordModel>>(json);
                }
                else if (File.Exists(legacyJsonPath))
                {
                    string json = File.ReadAllText(legacyJsonPath, Encoding.UTF8);
                    loadedList = JsonConvert.DeserializeObject<List<PrintRecordModel>>(json);
                }
                else if (File.Exists(rootJsonPath))
                {
                    string json = File.ReadAllText(rootJsonPath, Encoding.UTF8);
                    loadedList = JsonConvert.DeserializeObject<List<PrintRecordModel>>(json);
                }

                if (loadedList != null)
                {
                    Records.Clear();
                    int idx = 0;
                    foreach (var item in loadedList)
                    {
                        bool isItemEmpty = string.IsNullOrWhiteSpace(item.Col1) &&
                                           string.IsNullOrWhiteSpace(item.Col2) &&
                                           string.IsNullOrWhiteSpace(item.Col3) &&
                                           string.IsNullOrWhiteSpace(item.Col4) &&
                                           string.IsNullOrWhiteSpace(item.Col5) &&
                                           string.IsNullOrWhiteSpace(item.Col6) &&
                                           string.IsNullOrWhiteSpace(item.Col7) &&
                                           string.IsNullOrWhiteSpace(item.Col8);
                        if (!isItemEmpty)
                        {
                            idx++;
                            item.Index = idx;
                            Records.Add(item);
                        }
                    }
                    _recordCounter = idx;

                    if (Records.Count > 0)
                    {
                        var last = Records.Last();
                        var lastSummary = new List<string>();
                        if (!string.IsNullOrWhiteSpace(last.Col1)) lastSummary.Add(last.Col1);
                        if (!string.IsNullOrWhiteSpace(last.Col2)) lastSummary.Add(last.Col2);
                        if (!string.IsNullOrWhiteSpace(last.Col3)) lastSummary.Add(last.Col3);
                        if (!string.IsNullOrWhiteSpace(last.Col4)) lastSummary.Add(last.Col4);
                        if (!string.IsNullOrWhiteSpace(last.Col5)) lastSummary.Add(last.Col5);
                        if (!string.IsNullOrWhiteSpace(last.Col6)) lastSummary.Add(last.Col6);
                        if (!string.IsNullOrWhiteSpace(last.Col7)) lastSummary.Add(last.Col7);
                        if (!string.IsNullOrWhiteSpace(last.Col8)) lastSummary.Add(last.Col8);
                        StatusMessage = $"마지막 인쇄 기록 [No.{last.Index}]: {string.Join(" | ", lastSummary)} ({last.Timestamp})";
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"LoadHistoryRecords Error: {ex.Message}");
            }
        }

        public void ExecuteDuplicateRecords(object parameter = null)
        {
            var targets = new List<PrintRecordModel>();

            var checkedRecords = Records.Where(r => r.IsChecked).ToList();
            if (checkedRecords.Count > 0)
            {
                targets.AddRange(checkedRecords);
            }
            else if (parameter is System.Collections.IList list && list.Count > 0)
            {
                foreach (var item in list)
                {
                    if (item is PrintRecordModel rec)
                    {
                        targets.Add(rec);
                    }
                }
            }
            else if (parameter is PrintRecordModel singleTarget)
            {
                targets.Add(singleTarget);
            }
            else if (SelectedRecord != null)
            {
                targets.Add(SelectedRecord);
            }

            if (targets.Count == 0)
            {
                _dialogService.ShowMessage(BarcodePrint.Services.LocalizationService.Instance["Loc_bab949b5"], BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxImage.Information);
                return;
            }

            int repeatCount = Math.Max(1, Math.Min(999, CopyCount));
            int totalAdded = 0;
            PrintRecordModel lastAddedItem = null;

            var orderedTargets = targets.OrderByDescending(t => Records.IndexOf(t)).ToList();

            foreach (var src in orderedTargets)
            {
                int srcIdx = Records.IndexOf(src);
                if (srcIdx < 0) srcIdx = Records.Count - 1;

                int insertPos = srcIdx + 1;

                for (int i = 0; i < repeatCount; i++)
                {
                    var newRec = new PrintRecordModel
                    {
                        Index = 0,
                        Timestamp = IsDateTimeEnabled ? DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") : "",
                        Col1 = src.Col1,
                        Col2 = src.Col2,
                        Col3 = src.Col3,
                        Col4 = src.Col4,
                        Col5 = src.Col5,
                        Col6 = src.Col6,
                        Col7 = src.Col7,
                        Col8 = src.Col8,
                        Status = "",
                        IsChecked = false
                    };

                    if (insertPos <= Records.Count)
                    {
                        Records.Insert(insertPos + i, newRec);
                    }
                    else
                    {
                        Records.Add(newRec);
                    }

                    lastAddedItem = newRec;
                    totalAdded++;
                }
            }

            int seq = 0;
            foreach (var r in Records)
            {
                seq++;
                r.Index = seq;
            }
            _recordCounter = seq;

            SaveHistoryRecords();

            if (lastAddedItem != null)
            {
                SelectedRecord = lastAddedItem;
            }

            StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_6b314b75"], totalAdded, repeatCount);
        }

        public void ExecuteDuplicateSingleRecord(object parameter)
        {
            PrintRecordModel target = parameter as PrintRecordModel ?? SelectedRecord;
            if (target == null) return;

            int srcIdx = Records.IndexOf(target);
            if (srcIdx < 0) srcIdx = Records.Count - 1;

            int insertPos = srcIdx + 1;

            var newRec = new PrintRecordModel
            {
                Index = 0,
                Timestamp = IsDateTimeEnabled ? DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") : "",
                Col1 = target.Col1,
                Col2 = target.Col2,
                Col3 = target.Col3,
                Col4 = target.Col4,
                Col5 = target.Col5,
                Col6 = target.Col6,
                Col7 = target.Col7,
                Col8 = target.Col8,
                Status = "",
                IsChecked = false
            };

            if (insertPos <= Records.Count)
            {
                Records.Insert(insertPos, newRec);
            }
            else
            {
                Records.Add(newRec);
            }

            int seq = 0;
            foreach (var r in Records)
            {
                seq++;
                r.Index = seq;
            }
            _recordCounter = seq;

            SaveHistoryRecords();
            SelectedRecord = newRec;
            StatusMessage = string.Format(BarcodePrint.Services.LocalizationService.Instance["Loc_4814acb6"], target.Index);
        }

        public void ExecuteDeleteSelectedRecord(object parameter = null)
        {
            var targets = new List<PrintRecordModel>();

            if (parameter is System.Collections.IList list && list.Count > 0)
            {
                foreach (var item in list)
                {
                    if (item is PrintRecordModel rec)
                    {
                        targets.Add(rec);
                    }
                }
            }
            else if (parameter is PrintRecordModel singleTarget)
            {
                targets.Add(singleTarget);
            }
            else if (SelectedRecord != null)
            {
                targets.Add(SelectedRecord);
            }

            if (targets.Count == 0)
            {
                var checkedItems = Records.Where(r => r.IsChecked).ToList();
                if (checkedItems.Count > 0)
                {
                    targets.AddRange(checkedItems);
                }
            }
            else
            {
                var checkedItems = Records.Where(r => r.IsChecked).ToList();
                foreach (var c in checkedItems)
                {
                    if (!targets.Contains(c)) targets.Add(c);
                }
            }

            if (targets.Count == 0)
            {
                _dialogService.ShowMessage(BarcodePrint.Services.LocalizationService.Instance["Loc_65ca82e0"], BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxImage.Information);
                return;
            }

            string confirmMsg = targets.Count == 1
                ? $"[No.{targets[0].Index}] 기록 데이터를 삭제하시겠습니까?"
                : $"선택한 {targets.Count}개의 기록 데이터를 모두 삭제하시겠습니까?";

            if (!_dialogService.ShowQuestion(confirmMsg, BarcodePrint.Services.LocalizationService.Instance["Loc_63843da2"]))
            {
                return;
            }

            foreach (var item in targets)
            {
                Records.Remove(item);
            }

            int idx = 0;
            foreach (var r in Records)
            {
                idx++;
                r.Index = idx;
            }
            _recordCounter = idx;

            SaveHistoryRecords();
            StatusMessage = targets.Count == 1 
                ? $"선택한 기록 [No.{targets[0].Index}]이(가) 삭제되었습니다. (남은 기록: {Records.Count}건)"
                : $"선택한 {targets.Count}건의 기록이 삭제되었습니다. (남은 기록: {Records.Count}건)";
        }

        public void ExecuteClearRecords()
        {
            if (Records == null || Records.Count == 0)
            {
                _dialogService.ShowMessage(BarcodePrint.Services.LocalizationService.Instance["Loc_33021208"], BarcodePrint.Services.LocalizationService.Instance["Loc_d3f1b4c4"], MessageBoxImage.Information);
                return;
            }

            if (_dialogService.ShowQuestion(BarcodePrint.Services.LocalizationService.Instance["Loc_84a1b00b"], BarcodePrint.Services.LocalizationService.Instance["Loc_ed64aa6f"]))
            {
                Records.Clear();
                _recordCounter = 0;
                LoadedExcelFileName = "";
                CurrentPreviewIndex = 0;
                SelectedRecord = null;
                SaveHistoryRecords();
                StatusMessage = BarcodePrint.Services.LocalizationService.Instance["Loc_37061219"];
                UpdatePreview();
            }
        }
    }
}
