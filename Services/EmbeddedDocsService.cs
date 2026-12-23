using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using Microsoft.Win32;

namespace BarcodePrint.Services
{
    /// <summary>
    /// 실행 파일 내부에 EmbeddedResource로 포함된 사용자 매뉴얼, 엑셀 가이드, 샘플 엑셀, 라이선스 문서를 추출·열기·저장하는 서비스
    /// </summary>
    public static class EmbeddedDocsService
    {
        public const string ResManualKo = "BarcodePrint.EmbeddedDocs.manual_ko.html";
        public const string ResManualEn = "BarcodePrint.EmbeddedDocs.manual_en.html";
        public const string ResExcelGuideKo = "BarcodePrint.EmbeddedDocs.excel_guide_ko.txt";
        public const string ResExcelGuideEn = "BarcodePrint.EmbeddedDocs.excel_guide_en.txt";
        public const string ResReadmeKo = "BarcodePrint.EmbeddedDocs.readme_ko.txt";
        public const string ResReadmeEn = "BarcodePrint.EmbeddedDocs.readme_en.txt";
        public const string ResSampleKo = "BarcodePrint.EmbeddedDocs.sample_ko.xlsx";
        public const string ResSampleEn = "BarcodePrint.EmbeddedDocs.sample_en.xlsx";
        public const string ResLicenses = "BarcodePrint.EmbeddedDocs.licenses.txt";

        private static bool IsKoreanCulture()
        {
            string lang = LocalizationService.Instance.CurrentLanguageCode ?? "ko";
            return lang.StartsWith("ko", StringComparison.OrdinalIgnoreCase);
        }

        public static byte[] ReadEmbeddedBytes(string logicalName)
        {
            if (string.IsNullOrWhiteSpace(logicalName))
                throw new ArgumentNullException(nameof(logicalName));

            Assembly asm = typeof(EmbeddedDocsService).Assembly;
            using (Stream stream = asm.GetManifestResourceStream(logicalName))
            {
                if (stream == null)
                    throw new FileNotFoundException($"Embedded document resource not found: {logicalName}");

                using (var ms = new MemoryStream())
                {
                    stream.CopyTo(ms);
                    return ms.ToArray();
                }
            }
        }

        public static string ExtractToTemp(string logicalName, string outputFileName)
        {
            byte[] data = ReadEmbeddedBytes(logicalName);
            string dir = Path.Combine(Path.GetTempPath(), "LabelMaster", "Docs");
            Directory.CreateDirectory(dir);
            string targetPath = Path.Combine(dir, outputFileName);
            File.WriteAllBytes(targetPath, data);
            return targetPath;
        }

        public static void OpenUserManual()
        {
            try
            {
                bool ko = IsKoreanCulture();
                string resName = ko ? ResManualKo : ResManualEn;
                string fileName = ko ? "LabelMaster_User_Manual_KO.html" : "LabelMaster_User_Manual_EN.html";
                string path = ExtractToTemp(resName, fileName);
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "LabelMaster", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        public static void OpenExcelGuide()
        {
            try
            {
                bool ko = IsKoreanCulture();
                string resName = ko ? ResExcelGuideKo : ResExcelGuideEn;
                string fileName = ko ? "LabelMaster_Excel_Guide_KO.txt" : "LabelMaster_Excel_Guide_EN.txt";
                string path = ExtractToTemp(resName, fileName);
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "LabelMaster", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        public static void OpenLicenseNotice()
        {
            try
            {
                string path = ExtractToTemp(ResLicenses, "LICENSES.txt");
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "LabelMaster", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        public static string SaveSampleExcel(Window owner = null)
        {
            try
            {
                bool ko = IsKoreanCulture();
                string resName = ko ? ResSampleKo : ResSampleEn;
                string defaultFileName = ko ? "샘플_상품라벨_출력목록.xlsx" : "Sample_Product_Labels.xlsx";
                byte[] data = ReadEmbeddedBytes(resName);

                var dlg = new SaveFileDialog
                {
                    Filter = "Excel Workbook (*.xlsx)|*.xlsx",
                    DefaultExt = ".xlsx",
                    FileName = defaultFileName,
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
                };

                bool? ok = (owner != null && owner.IsLoaded && owner.IsVisible)
                    ? dlg.ShowDialog(owner)
                    : dlg.ShowDialog();

                if (ok != true || string.IsNullOrWhiteSpace(dlg.FileName))
                    return null;

                File.WriteAllBytes(dlg.FileName, data);

                string msg = string.Format(LocalizationService.Instance["SampleExcelSavedMsg"], dlg.FileName);
                MessageBox.Show(msg, "LabelMaster", MessageBoxButton.OK, MessageBoxImage.Information);
                return dlg.FileName;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "LabelMaster", MessageBoxButton.OK, MessageBoxImage.Warning);
                return null;
            }
        }
    }
}
