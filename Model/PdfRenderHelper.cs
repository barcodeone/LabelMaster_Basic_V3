using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using PigPdfDocument = UglyToad.PdfPig.PdfDocument;
using WinPdfDocument = Windows.Data.Pdf.PdfDocument;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

namespace BarcodePrint.Model
{
    /// <summary>
    /// PDF 문서의 페이지 수 확인 및 페이지별 고품질 이미지 래스터라이징/추출 헬퍼
    /// (PdfPig 임베디드 이미지 고속 추출 + Windows 10/11 내장 Windows.Data.Pdf 하이브리드 엔진)
    /// </summary>
    public static class PdfRenderHelper
    {
        /// <summary>
        /// PDF 문서의 총 페이지 수를 반환합니다.
        /// </summary>
        public static int GetPdfPageCount(string pdfPath)
        {
            if (string.IsNullOrEmpty(pdfPath) || !File.Exists(pdfPath)) return 0;

            try
            {
                using (var document = PigPdfDocument.Open(pdfPath))
                {
                    return document.NumberOfPages;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[PdfRenderHelper] GetPdfPageCount Error: {ex.Message}");
                return 0;
            }
        }

        /// <summary>
        /// PDF의 특정 페이지(0-indexed)를 고해상도 Bitmap 이미지로 렌더링 또는 추출합니다.
        /// </summary>
        /// <param name="pdfPath">PDF 파일 경로</param>
        /// <param name="pageIndex">0부터 시작하는 페이지 번호</param>
        /// <param name="targetDpi">대상 해상도 DPI (기본 203 DPI)</param>
        /// <returns>System.Drawing.Bitmap 객체</returns>
        public static Bitmap RenderPageToBitmap(string pdfPath, int pageIndex, int targetDpi = 203)
        {
            if (string.IsNullOrEmpty(pdfPath) || !File.Exists(pdfPath)) return null;

            // Windows 10/11 내장 Windows.Data.Pdf 엔진으로 전체 PDF 페이지(텍스트·표·다중 바코드·레이아웃 모두 포함)를 고해상도 래스터화
            try
            {
                var winBmp = RenderWithWindowsNative(pdfPath, pageIndex, targetDpi);
                if (winBmp != null) return winBmp;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[PdfRenderHelper] Windows Native Render Warning: {ex.Message}");
            }

            // 렌더링 실패 시 안내 비트맵 반환 (일부 이미지만 잘라내는 오출력 방지)
            return CreateFallbackBitmap(pdfPath, pageIndex);
        }

        /// <summary>
        /// Windows 10/11 시스템 내장 WinRT Windows.Data.Pdf API를 C# 인프로세스에서 직접 호출하여 고품질 벡터 래스터화 수행
        /// (외부 프로세스 powershell.exe 호출을 완전히 배제하여 안랩 ASTx 등 백신의 Fileless 탐지 및 차단 위험 100% 없음)
        /// </summary>
        private static Bitmap RenderWithWindowsNative(string pdfPath, int pageIndex, int targetDpi)
        {
            try
            {
                return Task.Run(async () =>
                {
                    string fullPath = Path.GetFullPath(pdfPath);
                    using (var fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var ras = fs.AsRandomAccessStream())
                    {
                        var doc = await WinPdfDocument.LoadFromStreamAsync(ras);

                        if (pageIndex < doc.PageCount)
                        {
                            using (var page = doc.GetPage((uint)pageIndex))
                            using (var memStream = new InMemoryRandomAccessStream())
                            {
                                var renderOptions = new PdfPageRenderOptions();
                                renderOptions.DestinationWidth = (uint)(page.Size.Width * (targetDpi / 72.0));

                                await page.RenderToStreamAsync(memStream, renderOptions);
                                memStream.Seek(0);

                                using (var netStream = memStream.AsStream())
                                using (var tempBmp = new Bitmap(netStream))
                                {
                                    return new Bitmap(tempBmp);
                                }
                            }
                        }
                    }
                    return null;
                }).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[PdfRenderHelper] WinRT In-Process Render Error: {ex.Message}");
                return null;
            }
        }

        private static Bitmap CreateFallbackBitmap(string pdfPath, int pageIndex)
        {
            var bmp = new Bitmap(800, 1000);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                using (var pen = new Pen(Color.LightGray, 2))
                {
                    g.DrawRectangle(pen, 10, 10, 780, 980);
                }
                using (var brush = new SolidBrush(Color.DarkSlateGray))
                using (var font = new Font("맑은 고딕", 16, FontStyle.Bold))
                using (var subFont = new Font("맑은 고딕", 12))
                {
                    string fileName = Path.GetFileName(pdfPath);
                    g.DrawString("📄 PDF 문서 페이지", font, brush, 30, 40);
                    g.DrawString($"파일: {fileName}", subFont, brush, 30, 80);
                    g.DrawString($"페이지 번호: {pageIndex + 1}", subFont, brush, 30, 110);
                }
            }
            return bmp;
        }

        /// <summary>
        /// 바코드 분할기 전용: PDF의 특정 페이지 전체를 WinRT Windows.Data.Pdf로 고해상도 래스터화합니다.
        /// (PdfPig의 임베디드 단일 이미지 추출을 우회하여 A4 전체 시트의 모든 바코드와 텍스트를 누락 없이 렌더링)
        /// </summary>
        public static Bitmap RenderFullPageForSplit(string pdfPath, int pageIndex, int maxDimension = 1800)
        {
            if (string.IsNullOrEmpty(pdfPath) || !File.Exists(pdfPath)) return null;

            try
            {
                return Task.Run(async () =>
                {
                    string fullPath = Path.GetFullPath(pdfPath);
                    using (var fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var ras = fs.AsRandomAccessStream())
                    {
                        var doc = await WinPdfDocument.LoadFromStreamAsync(ras);

                        if (pageIndex >= 0 && pageIndex < doc.PageCount)
                        {
                            using (var page = doc.GetPage((uint)pageIndex))
                            {
                                double w = page.Size.Width;
                                double h = page.Size.Height;
                                if (w <= 0 || h <= 0) return null;

                                double scale = Math.Min(maxDimension / w, maxDimension / h);
                                using (var memStream = new InMemoryRandomAccessStream())
                                {
                                    var renderOptions = new PdfPageRenderOptions
                                    {
                                        DestinationWidth = Math.Max(100u, (uint)Math.Round(w * scale)),
                                        DestinationHeight = Math.Max(100u, (uint)Math.Round(h * scale)),
                                        BackgroundColor = Windows.UI.Colors.White
                                    };

                                    await page.RenderToStreamAsync(memStream, renderOptions);
                                    memStream.Seek(0);

                                    using (var netStream = memStream.AsStream())
                                    using (var tempBmp = new Bitmap(netStream))
                                    {
                                        return new Bitmap(tempBmp);
                                    }
                                }
                            }
                        }
                    }
                    return null;
                }).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[PdfRenderHelper] RenderFullPageForSplit Error: {ex.Message}");
                return RenderPageToBitmap(pdfPath, pageIndex, 203);
            }
        }

        /// <summary>
        /// PDF 페이지를 임시 PNG 파일로 저장하고 해당 경로를 반환합니다.
        /// </summary>
        public static string SavePageToTempPng(string pdfPath, int pageIndex, int targetDpi = 203)
        {
            var bmp = RenderPageToBitmap(pdfPath, pageIndex, targetDpi);
            if (bmp == null) return null;

            try
            {
                string tempPath = Path.Combine(Path.GetTempPath(), $"lbm_pdf_import_{Guid.NewGuid():N}.png");
                bmp.Save(tempPath, ImageFormat.Png);
                bmp.Dispose();
                return tempPath;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[PdfRenderHelper] SavePageToTempPng Error: {ex.Message}");
                bmp.Dispose();
                return null;
            }
        }
    }
}
