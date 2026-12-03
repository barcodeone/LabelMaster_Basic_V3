using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;

namespace BarcodePrint.Model.Addons.Splitter
{
    /// <summary>
    /// 외부 라이브러리 의존 없이 분리된 라벨 Bitmap들을 1페이지=1라벨 다중 페이지 PDF(mm 물리 규격)로 생성하는 경량 PDF 빌더
    /// </summary>
    public static class SimpleMultiPagePdfWriter
    {
        public static void SaveImagesAsMultiPagePdf(
            string outputPdfPath,
            IReadOnlyList<Bitmap> pageBitmaps,
            double paperWidthMm,
            double paperHeightMm)
        {
            if (pageBitmaps == null || pageBitmaps.Count == 0)
                throw new ArgumentException("저장할 라벨 이미지가 없습니다.");

            double pageWpt = Math.Max(20.0, paperWidthMm) * 72.0 / 25.4;
            double pageHpt = Math.Max(15.0, paperHeightMm) * 72.0 / 25.4;

            using (var fs = new FileStream(outputPdfPath, FileMode.Create, FileAccess.Write))
            {
                var offsets = new List<long> { 0 }; // 0번 객체는 free

                void WriteAscii(string text)
                {
                    byte[] b = Encoding.ASCII.GetBytes(text);
                    fs.Write(b, 0, b.Length);
                }

                int BeginObject()
                {
                    offsets.Add(fs.Position);
                    int id = offsets.Count - 1;
                    WriteAscii($"{id} 0 obj\n");
                    return id;
                }

                void EndObject()
                {
                    WriteAscii("\nendobj\n");
                }

                WriteAscii("%PDF-1.4\n%\xE2\xE3\xCF\xD3\n");

                // 1: Catalog, 2: Pages (placeholder, object id 예약)
                int catalogId = BeginObject();
                WriteAscii("<< /Type /Catalog /Pages 2 0 R >>");
                EndObject();

                // 2번 Pages 객체는 모든 페이지 생성 후 끝에 기록하면 순차 ID가 꼬이므로, 먼저 페이지별 ID를 계산하여 기록
                int count = pageBitmaps.Count;
                // 각 페이지마다 3개 객체 사용: Image(3 + i*3), Content(4 + i*3), Page(5 + i*3)
                var pageIds = new List<int>();
                for (int i = 0; i < count; i++)
                {
                    pageIds.Add(5 + i * 3);
                }

                int pagesId = BeginObject();
                var kidsSb = new StringBuilder();
                foreach (int pid in pageIds) kidsSb.Append($"{pid} 0 R ");
                WriteAscii($"<< /Type /Pages /Kids [ {kidsSb}] /Count {count} >>");
                EndObject();

                string wStr = pageWpt.ToString("0.###", CultureInfo.InvariantCulture);
                string hStr = pageHpt.ToString("0.###", CultureInfo.InvariantCulture);

                for (int i = 0; i < count; i++)
                {
                    Bitmap bmp = pageBitmaps[i];
                    byte[] jpegBytes;
                    using (var ms = new MemoryStream())
                    {
                        var encoder = GetJpegEncoder();
                        if (encoder != null)
                        {
                            var ep = new EncoderParameters(1);
                            ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 95L);
                            bmp.Save(ms, encoder, ep);
                        }
                        else
                        {
                            bmp.Save(ms, ImageFormat.Jpeg);
                        }
                        jpegBytes = ms.ToArray();
                    }

                    // Image XObject (id = 3 + i*3)
                    int imgObjId = BeginObject();
                    WriteAscii($"<< /Type /XObject /Subtype /Image /Width {bmp.Width} /Height {bmp.Height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {jpegBytes.Length} >>\nstream\n");
                    fs.Write(jpegBytes, 0, jpegBytes.Length);
                    WriteAscii("\nendstream");
                    EndObject();

                    // Content Stream (id = 4 + i*3)
                    string content = $"q\n{wStr} 0 0 {hStr} 0 0 cm\n/Im0 Do\nQ\n";
                    byte[] contentBytes = Encoding.ASCII.GetBytes(content);
                    int contentObjId = BeginObject();
                    WriteAscii($"<< /Length {contentBytes.Length} >>\nstream\n");
                    fs.Write(contentBytes, 0, contentBytes.Length);
                    WriteAscii("\nendstream");
                    EndObject();

                    // Page Object (id = 5 + i*3)
                    BeginObject();
                    WriteAscii($"<< /Type /Page /Parent {pagesId} 0 R /MediaBox [0 0 {wStr} {hStr}] /Resources << /XObject << /Im0 {imgObjId} 0 R >> >> /Contents {contentObjId} 0 R >>");
                    EndObject();
                }

                long xrefPos = fs.Position;
                WriteAscii($"xref\n0 {offsets.Count}\n");
                WriteAscii("0000000000 65535 f \n");
                for (int i = 1; i < offsets.Count; i++)
                {
                    WriteAscii($"{offsets[i]:D10} 00000 n \n");
                }
                WriteAscii($"trailer\n<< /Size {offsets.Count} /Root {catalogId} 0 R >>\nstartxref\n{xrefPos}\n%%EOF\n");
            }
        }

        private static ImageCodecInfo GetJpegEncoder()
        {
            foreach (var codec in ImageCodecInfo.GetImageEncoders())
            {
                if (codec.FormatID == ImageFormat.Jpeg.Guid) return codec;
            }
            return null;
        }
    }
}
