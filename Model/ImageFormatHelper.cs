using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace BarcodePrint.Model
{
    /// <summary>
    /// 다양한 이미지 포맷(PNG, JPG, JPEG, JFIF, BMP, DIB, GIF, TIF, TIFF, ICO, WEBP, SVG, SVGZ, EMF, WMF, HEIC, HEIF, AVIF, JXR)
    /// 로딩 및 화면-인쇄 간 완벽한 1:1 종횡비(Uniform Aspect Ratio) 계산 헬퍼
    /// </summary>
    public static class ImageFormatHelper
    {
        public const string OpenFileDialogFilter =
            "지원하는 모든 이미지 (*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.ico;*.webp;*.svg;*.svgz;*.emf;*.wmf;*.heic;*.heif;*.avif;*.jfif;*.jxr)|" +
            "*.png;*.jpg;*.jpeg;*.jpe;*.jfif;*.bmp;*.dib;*.gif;*.tif;*.tiff;*.ico;*.webp;*.svg;*.svgz;*.emf;*.wmf;*.heic;*.heif;*.avif;*.wdp;*.jxr|" +
            "SVG 벡터 그래픽 (*.svg;*.svgz)|*.svg;*.svgz|" +
            "일반 이미지 (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.jpe;*.jfif;*.bmp;*.dib;*.gif|" +
            "고급/모던 이미지 (*.webp;*.tif;*.tiff;*.ico;*.emf;*.wmf;*.heic;*.heif;*.avif)|*.webp;*.tif;*.tiff;*.ico;*.emf;*.wmf;*.heic;*.heif;*.avif|" +
            "모든 파일 (*.*)|*.*";

        private static readonly HashSet<string> SupportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".jpe", ".jfif",
            ".bmp", ".dib", ".gif",
            ".tif", ".tiff", ".ico",
            ".webp", ".heic", ".heif", ".avif", ".wdp", ".hdp", ".jxr",
            ".svg", ".svgz", ".emf", ".wmf"
        };

        private static readonly ConcurrentDictionary<string, BitmapSource> _cache
            = new ConcurrentDictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);

        public static bool IsSupportedImageExtension(string ext)
        {
            if (string.IsNullOrWhiteSpace(ext)) return false;
            if (!ext.StartsWith(".")) ext = "." + ext;
            return SupportedExtensions.Contains(ext);
        }

        public static Rect CalculateUniformRect(Rect containerBox, double imgWidth, double imgHeight)
            => CalculateUniformDestRect(containerBox, imgWidth, imgHeight);

        public static BitmapSource LoadBitmapSource(string filePath, int targetVectorMaxPx = 1200)
            => GetCachedBitmapSource(filePath);

        /// <summary>
        /// 컨테이너 사각형(containerBox) 내부에 원본 이미지(imgWidth x imgHeight)를
        /// WPF Image.Stretch = Stretch.Uniform 과 100% 동일한 비율 유지 + 정중앙 정렬로 배치할 사각형을 계산합니다.
        /// </summary>
        public static Rect CalculateUniformDestRect(Rect containerBox, double imgWidth, double imgHeight)
        {
            if (containerBox.Width <= 0 || containerBox.Height <= 0 || imgWidth <= 0 || imgHeight <= 0)
            {
                return containerBox;
            }

            double scaleX = containerBox.Width / imgWidth;
            double scaleY = containerBox.Height / imgHeight;
            double scale = Math.Min(scaleX, scaleY);

            double drawW = imgWidth * scale;
            double drawH = imgHeight * scale;
            double drawX = containerBox.X + (containerBox.Width - drawW) / 2.0;
            double drawY = containerBox.Y + (containerBox.Height - drawH) / 2.0;

            return new Rect(drawX, drawY, drawW, drawH);
        }

        public static BitmapSource GetCachedBitmapSource(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return null;

            try
            {
                long ticks = File.GetLastWriteTimeUtc(filePath).Ticks;
                string key = $"{filePath}_{ticks}";
                if (_cache.TryGetValue(key, out var cached))
                {
                    return cached;
                }

                BitmapSource loaded = LoadBitmapSourceInternal(filePath);
                if (loaded != null)
                {
                    if (loaded.CanFreeze && !loaded.IsFrozen)
                    {
                        loaded.Freeze();
                    }
                    if (_cache.Count > 40)
                    {
                        _cache.Clear();
                    }
                    _cache[key] = loaded;
                }
                return loaded;
            }
            catch
            {
                return null;
            }
        }

        private static BitmapSource LoadBitmapSourceInternal(string filePath)
        {
            string ext = Path.GetExtension(filePath)?.ToLowerInvariant() ?? "";

            // 1. SVG / SVGZ 벡터 그래픽
            if (ext == ".svg" || ext == ".svgz")
            {
                var svgBmp = RenderSvgFileToBitmapSource(filePath, 1200);
                if (svgBmp != null) return svgBmp;
            }

            // 2. EMF / WMF Windows Metafile 벡터
            if (ext == ".emf" || ext == ".wmf")
            {
                var mfBmp = RenderMetafileToBitmapSource(filePath, 1200);
                if (mfBmp != null) return mfBmp;
            }

            // 3. ICO 아이콘 파일 (가장 큰 해상도 프레임 우선 선택)
            if (ext == ".ico")
            {
                var icoBmp = LoadIcoLargestFrame(filePath);
                if (icoBmp != null) return icoBmp;
            }

            // 4. WIC BitmapDecoder (PNG, JPG, BMP, GIF, TIFF, WEBP, HEIC, AVIF, JXR + EXIF 회전 보정)
            try
            {
                byte[] bytes = File.ReadAllBytes(filePath);
                using (var ms = new MemoryStream(bytes))
                {
                    var decoder = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                    if (decoder.Frames != null && decoder.Frames.Count > 0)
                    {
                        BitmapFrame frame = decoder.Frames
                            .OrderByDescending(f => (long)f.PixelWidth * f.PixelHeight)
                            .First();
                        BitmapSource oriented = ApplyExifOrientation(frame);
                        return ConvertToPbgra32IfNeeded(oriented);
                    }
                }
            }
            catch { }

            // 5. WPF BitmapImage 폴백
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bi.UriSource = new Uri(filePath, UriKind.Absolute);
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
            catch { }

            // 6. GDI+ System.Drawing.Image 폴백
            try
            {
                using (var gdiImg = System.Drawing.Image.FromFile(filePath))
                using (var bmp = new System.Drawing.Bitmap(gdiImg.Width, gdiImg.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    using (var g = System.Drawing.Graphics.FromImage(bmp))
                    {
                        g.Clear(System.Drawing.Color.Transparent);
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(gdiImg, 0, 0, gdiImg.Width, gdiImg.Height);
                    }
                    return ConvertGdiBitmapToBitmapSource(bmp);
                }
            }
            catch { }

            // 7. 확장자가 잘못 지정된 SVG 텍스트 파일일 가능성 점검
            try
            {
                string head = File.ReadAllText(filePath);
                if (head.IndexOf("<svg", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return RenderSvgXmlToBitmapSource(head, Path.GetDirectoryName(filePath), 1200);
                }
            }
            catch { }

            return null;
        }

        private static BitmapSource LoadIcoLargestFrame(string filePath)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(filePath);
                using (var ms = new MemoryStream(bytes))
                {
                    var decoder = new IconBitmapDecoder(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    if (decoder.Frames.Count > 0)
                    {
                        var best = decoder.Frames.OrderByDescending(f => f.PixelWidth * f.PixelHeight).First();
                        return ConvertToPbgra32IfNeeded(best);
                    }
                }
            }
            catch { }

            try
            {
                using (var ico = new System.Drawing.Icon(filePath, 256, 256))
                using (var bmp = ico.ToBitmap())
                {
                    return ConvertGdiBitmapToBitmapSource(bmp);
                }
            }
            catch { }

            return null;
        }

        private static BitmapSource RenderMetafileToBitmapSource(string filePath, int maxSidePx)
        {
            try
            {
                using (var mf = new System.Drawing.Imaging.Metafile(filePath))
                {
                    double w = Math.Max(1, mf.Width);
                    double h = Math.Max(1, mf.Height);
                    double scale = maxSidePx / Math.Max(w, h);
                    int outW = Math.Max(64, (int)Math.Round(w * scale));
                    int outH = Math.Max(64, (int)Math.Round(h * scale));

                    using (var bmp = new System.Drawing.Bitmap(outW, outH, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                    {
                        using (var g = System.Drawing.Graphics.FromImage(bmp))
                        {
                            g.Clear(System.Drawing.Color.Transparent);
                            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.DrawImage(mf, 0, 0, outW, outH);
                        }
                        return ConvertGdiBitmapToBitmapSource(bmp);
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private static BitmapSource ApplyExifOrientation(BitmapFrame frame)
        {
            try
            {
                if (frame.Metadata is BitmapMetadata meta && meta.ContainsQuery("/app1/ifd/{ushort=274}"))
                {
                    object val = meta.GetQuery("/app1/ifd/{ushort=274}");
                    if (val is ushort orientation)
                    {
                        Transform transform = null;
                        switch (orientation)
                        {
                            case 2: transform = new ScaleTransform(-1, 1); break;
                            case 3: transform = new RotateTransform(180); break;
                            case 4: transform = new ScaleTransform(1, -1); break;
                            case 5:
                                var tg5 = new TransformGroup();
                                tg5.Children.Add(new RotateTransform(90));
                                tg5.Children.Add(new ScaleTransform(-1, 1));
                                transform = tg5;
                                break;
                            case 6: transform = new RotateTransform(90); break;
                            case 7:
                                var tg7 = new TransformGroup();
                                tg7.Children.Add(new RotateTransform(270));
                                tg7.Children.Add(new ScaleTransform(-1, 1));
                                transform = tg7;
                                break;
                            case 8: transform = new RotateTransform(270); break;
                        }

                        if (transform != null)
                        {
                            var tb = new TransformedBitmap(frame, transform);
                            tb.Freeze();
                            return tb;
                        }
                    }
                }
            }
            catch { }
            return frame;
        }

        private static BitmapSource ConvertToPbgra32IfNeeded(BitmapSource source)
        {
            if (source == null) return null;
            if (source.Format == PixelFormats.Pbgra32 || source.Format == PixelFormats.Bgra32 || source.Format == PixelFormats.Bgr32)
            {
                if (source.CanFreeze && !source.IsFrozen) source.Freeze();
                return source;
            }
            try
            {
                var conv = new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);
                conv.Freeze();
                return conv;
            }
            catch
            {
                return source;
            }
        }

        private static BitmapSource ConvertGdiBitmapToBitmapSource(System.Drawing.Bitmap bmp)
        {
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

        #region Pure WPF Vector SVG / SVGZ Parser & Renderer

        private static BitmapSource RenderSvgFileToBitmapSource(string filePath, int targetMaxSidePx)
        {
            try
            {
                string ext = Path.GetExtension(filePath)?.ToLowerInvariant() ?? "";
                string xmlText;
                if (ext == ".svgz")
                {
                    using (var fs = File.OpenRead(filePath))
                    using (var gz = new GZipStream(fs, CompressionMode.Decompress))
                    using (var sr = new StreamReader(gz))
                    {
                        xmlText = sr.ReadToEnd();
                    }
                }
                else
                {
                    // 일부 .svg 파일도 gzip 헤더(0x1F 0x8B)일 수 있음
                    byte[] raw = File.ReadAllBytes(filePath);
                    if (raw.Length >= 2 && raw[0] == 0x1F && raw[1] == 0x8B)
                    {
                        using (var ms = new MemoryStream(raw))
                        using (var gz = new GZipStream(ms, CompressionMode.Decompress))
                        using (var sr = new StreamReader(gz))
                        {
                            xmlText = sr.ReadToEnd();
                        }
                    }
                    else
                    {
                        xmlText = File.ReadAllText(filePath);
                    }
                }

                return RenderSvgXmlToBitmapSource(xmlText, Path.GetDirectoryName(filePath), targetMaxSidePx);
            }
            catch
            {
                return null;
            }
        }

        private sealed class SvgContext
        {
            public string BaseDir;
            public Dictionary<string, XElement> DefsById = new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, Dictionary<string, string>> CssRules = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, Brush> GradientBrushes = new Dictionary<string, Brush>(StringComparer.OrdinalIgnoreCase);
        }

        private static BitmapSource RenderSvgXmlToBitmapSource(string svgXml, string baseDir, int targetMaxSidePx)
        {
            if (string.IsNullOrWhiteSpace(svgXml)) return null;

            // DOCTYPE 제거 (외부 DTD 네트워크 접근 방지)
            svgXml = Regex.Replace(svgXml, @"<!DOCTYPE[^>]*>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);

            XDocument doc = XDocument.Parse(svgXml, LoadOptions.None);
            XElement root = doc.Root;
            if (root == null) return null;

            var ctx = new SvgContext { BaseDir = baseDir };
            IndexSvgDefinitionsAndStyles(root, ctx);

            // viewBox 및 width/height 파싱
            Rect viewBox = new Rect(0, 0, 0, 0);
            bool hasViewBox = false;
            string vbAttr = GetAttr(root, "viewBox") ?? GetAttr(root, "viewbox");
            if (!string.IsNullOrWhiteSpace(vbAttr))
            {
                double[] nums = ParseNumberList(vbAttr);
                if (nums.Length >= 4 && nums[2] > 0 && nums[3] > 0)
                {
                    viewBox = new Rect(nums[0], nums[1], nums[2], nums[3]);
                    hasViewBox = true;
                }
            }

            double attrW = ParseSvgLength(GetAttr(root, "width"), hasViewBox ? viewBox.Width : 300, isPercentBase: hasViewBox ? viewBox.Width : 300);
            double attrH = ParseSvgLength(GetAttr(root, "height"), hasViewBox ? viewBox.Height : 300, isPercentBase: hasViewBox ? viewBox.Height : 300);

            var rootDrawing = new DrawingGroup();
            var initialStyle = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["fill"] = "#000000",
                ["stroke"] = "none",
                ["stroke-width"] = "1",
                ["opacity"] = "1",
                ["fill-opacity"] = "1",
                ["stroke-opacity"] = "1",
                ["fill-rule"] = "nonzero"
            };

            RenderSvgChildren(root, rootDrawing, initialStyle, ctx, 0);

            if (!hasViewBox)
            {
                Rect bounds = rootDrawing.Bounds;
                if (!bounds.IsEmpty && bounds.Width > 0 && bounds.Height > 0 && (attrW <= 0 || attrH <= 0))
                {
                    viewBox = bounds;
                    hasViewBox = true;
                }
                else if (attrW > 0 && attrH > 0)
                {
                    viewBox = new Rect(0, 0, attrW, attrH);
                    hasViewBox = true;
                }
                else if (!bounds.IsEmpty && bounds.Width > 0 && bounds.Height > 0)
                {
                    viewBox = bounds;
                    hasViewBox = true;
                }
                else
                {
                    viewBox = new Rect(0, 0, 300, 300);
                    hasViewBox = true;
                }
            }

            // 만약 rootDrawing의 실제 콘텐츠가 viewBox 바깥이나 작은 영역에 있을 경우 보정
            if (viewBox.Width <= 0 || viewBox.Height <= 0)
            {
                Rect b = rootDrawing.Bounds;
                viewBox = (!b.IsEmpty && b.Width > 0 && b.Height > 0) ? b : new Rect(0, 0, 200, 200);
            }

            double aspect = viewBox.Width / viewBox.Height;
            if (double.IsNaN(aspect) || double.IsInfinity(aspect) || aspect <= 0) aspect = 1.0;

            // width/height 속성에 별도 종횡비가 명시된 경우 반영
            if (attrW > 0 && attrH > 0 && !GetAttr(root, "width", "").EndsWith("%") && !GetAttr(root, "height", "").EndsWith("%"))
            {
                aspect = attrW / attrH;
            }

            int pixelW, pixelH;
            if (aspect >= 1.0)
            {
                pixelW = Math.Max(64, targetMaxSidePx);
                pixelH = Math.Max(64, (int)Math.Round(targetMaxSidePx / aspect));
            }
            else
            {
                pixelH = Math.Max(64, targetMaxSidePx);
                pixelW = Math.Max(64, (int)Math.Round(targetMaxSidePx * aspect));
            }

            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                double scaleX = pixelW / viewBox.Width;
                double scaleY = pixelH / viewBox.Height;
                double scale = Math.Min(scaleX, scaleY);

                double offsetX = (pixelW - viewBox.Width * scale) / 2.0 - viewBox.X * scale;
                double offsetY = (pixelH - viewBox.Height * scale) / 2.0 - viewBox.Y * scale;

                var tg = new TransformGroup();
                tg.Children.Add(new ScaleTransform(scale, scale));
                tg.Children.Add(new TranslateTransform(offsetX, offsetY));

                dc.PushTransform(tg);
                dc.DrawDrawing(rootDrawing);
                dc.Pop();
            }

            var rtb = new RenderTargetBitmap(pixelW, pixelH, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            rtb.Freeze();
            return rtb;
        }

        private static void IndexSvgDefinitionsAndStyles(XElement root, SvgContext ctx)
        {
            foreach (var el in root.Descendants())
            {
                string id = GetAttr(el, "id");
                if (!string.IsNullOrWhiteSpace(id) && !ctx.DefsById.ContainsKey(id))
                {
                    ctx.DefsById[id] = el;
                }

                string local = el.Name.LocalName.ToLowerInvariant();
                if (local == "style")
                {
                    ParseCssStyleSheet(el.Value, ctx.CssRules);
                }
            }

            // Gradient 정의 파싱
            foreach (var el in root.Descendants())
            {
                string local = el.Name.LocalName.ToLowerInvariant();
                string id = GetAttr(el, "id");
                if (string.IsNullOrWhiteSpace(id)) continue;

                if (local == "lineargradient")
                {
                    var lg = ParseLinearGradient(el, ctx);
                    if (lg != null) ctx.GradientBrushes[id] = lg;
                }
                else if (local == "radialgradient")
                {
                    var rg = ParseRadialGradient(el, ctx);
                    if (rg != null) ctx.GradientBrushes[id] = rg;
                }
            }
        }

        private static void ParseCssStyleSheet(string cssText, Dictionary<string, Dictionary<string, string>> rules)
        {
            if (string.IsNullOrWhiteSpace(cssText)) return;
            cssText = Regex.Replace(cssText, @"/\*.*?\*/", "", RegexOptions.Singleline);
            foreach (Match m in Regex.Matches(cssText, @"([^{]+)\{([^}]*)\}"))
            {
                string selectors = m.Groups[1].Value;
                string body = m.Groups[2].Value;
                var props = ParseInlineStyle(body);
                foreach (string sel in selectors.Split(','))
                {
                    string key = sel.Trim();
                    if (string.IsNullOrEmpty(key)) continue;
                    if (!rules.TryGetValue(key, out var existing))
                    {
                        existing = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        rules[key] = existing;
                    }
                    foreach (var kv in props) existing[kv.Key] = kv.Value;
                }
            }
        }

        private static Brush ParseLinearGradient(XElement el, SvgContext ctx)
        {
            try
            {
                var stops = CollectGradientStops(el, ctx);
                if (stops.Count == 0) return null;
                double x1 = ParsePercentOrNumber(GetAttr(el, "x1"), 0);
                double y1 = ParsePercentOrNumber(GetAttr(el, "y1"), 0);
                double x2 = ParsePercentOrNumber(GetAttr(el, "x2"), 1);
                double y2 = ParsePercentOrNumber(GetAttr(el, "y2"), 0);
                var brush = new LinearGradientBrush(stops, new Point(x1, y1), new Point(x2, y2));
                if (string.Equals(GetAttr(el, "gradientUnits"), "userSpaceOnUse", StringComparison.OrdinalIgnoreCase))
                {
                    brush.MappingMode = BrushMappingMode.Absolute;
                }
                return brush;
            }
            catch { return null; }
        }

        private static Brush ParseRadialGradient(XElement el, SvgContext ctx)
        {
            try
            {
                var stops = CollectGradientStops(el, ctx);
                if (stops.Count == 0) return null;
                double cx = ParsePercentOrNumber(GetAttr(el, "cx"), 0.5);
                double cy = ParsePercentOrNumber(GetAttr(el, "cy"), 0.5);
                double r = ParsePercentOrNumber(GetAttr(el, "r"), 0.5);
                var brush = new RadialGradientBrush(stops)
                {
                    Center = new Point(cx, cy),
                    GradientOrigin = new Point(cx, cy),
                    RadiusX = r,
                    RadiusY = r
                };
                if (string.Equals(GetAttr(el, "gradientUnits"), "userSpaceOnUse", StringComparison.OrdinalIgnoreCase))
                {
                    brush.MappingMode = BrushMappingMode.Absolute;
                }
                return brush;
            }
            catch { return null; }
        }

        private static GradientStopCollection CollectGradientStops(XElement el, SvgContext ctx)
        {
            var col = new GradientStopCollection();
            var stopEls = el.Elements().Where(x => x.Name.LocalName.Equals("stop", StringComparison.OrdinalIgnoreCase)).ToList();
            if (stopEls.Count == 0)
            {
                string href = GetHref(el);
                if (!string.IsNullOrEmpty(href) && href.StartsWith("#") && ctx.DefsById.TryGetValue(href.Substring(1), out var refEl))
                {
                    stopEls = refEl.Elements().Where(x => x.Name.LocalName.Equals("stop", StringComparison.OrdinalIgnoreCase)).ToList();
                }
            }

            foreach (var st in stopEls)
            {
                var stStyle = ParseInlineStyle(GetAttr(st, "style"));
                string offsetStr = GetAttr(st, "offset") ?? "0";
                double offset = ParsePercentOrNumber(offsetStr, 0);
                string colorStr = stStyle.ContainsKey("stop-color") ? stStyle["stop-color"] : (GetAttr(st, "stop-color") ?? "#000000");
                string opStr = stStyle.ContainsKey("stop-opacity") ? stStyle["stop-opacity"] : (GetAttr(st, "stop-opacity") ?? "1");
                double op = ParseDouble(opStr, 1.0);

                if (TryParseSvgColor(colorStr, out Color c))
                {
                    c.A = (byte)Math.Max(0, Math.Min(255, Math.Round(c.A * op)));
                    col.Add(new GradientStop(c, offset));
                }
            }
            return col;
        }

        private static void RenderSvgChildren(XElement parent, DrawingGroup targetGroup, Dictionary<string, string> inheritedStyle, SvgContext ctx, int depth)
        {
            if (depth > 32) return;

            foreach (var child in parent.Elements())
            {
                string tag = child.Name.LocalName.ToLowerInvariant();
                if (tag == "defs" || tag == "style" || tag == "metadata" || tag == "title" || tag == "desc" ||
                    tag == "lineargradient" || tag == "radialgradient" || tag == "clippath" || tag == "mask" || tag == "symbol")
                {
                    continue;
                }

                RenderSvgElement(child, targetGroup, inheritedStyle, ctx, depth + 1);
            }
        }

        private static void RenderSvgElement(XElement el, DrawingGroup parentGroup, Dictionary<string, string> parentStyle, SvgContext ctx, int depth)
        {
            if (depth > 32) return;

            var style = ResolveElementStyle(el, parentStyle, ctx);
            if (style.TryGetValue("display", out string disp) && string.Equals(disp, "none", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            if (style.TryGetValue("visibility", out string vis) && string.Equals(vis, "hidden", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var elemGroup = new DrawingGroup();

            string transformStr = GetAttr(el, "transform");
            if (!string.IsNullOrWhiteSpace(transformStr))
            {
                Transform t = ParseSvgTransform(transformStr);
                if (t != null) elemGroup.Transform = t;
            }

            // element-level opacity
            string ownOpacityStr = GetOwnStyleOrAttr(el, "opacity", ctx);
            if (!string.IsNullOrWhiteSpace(ownOpacityStr))
            {
                double op = ParseDouble(ownOpacityStr, 1.0);
                if (op < 1.0) elemGroup.Opacity = Math.Max(0, Math.Min(1, op));
            }

            string tag = el.Name.LocalName.ToLowerInvariant();
            if (tag == "g" || tag == "svg" || tag == "a" || tag == "switch")
            {
                if (tag == "svg" && el.Parent != null)
                {
                    double sx = ParseSvgLength(GetAttr(el, "x"), 0);
                    double sy = ParseSvgLength(GetAttr(el, "y"), 0);
                    if (sx != 0 || sy != 0)
                    {
                        var tg = new TransformGroup();
                        if (elemGroup.Transform != null) tg.Children.Add(elemGroup.Transform);
                        tg.Children.Add(new TranslateTransform(sx, sy));
                        elemGroup.Transform = tg;
                    }
                }
                RenderSvgChildren(el, elemGroup, style, ctx, depth);
            }
            else if (tag == "use")
            {
                string href = GetHref(el);
                if (!string.IsNullOrWhiteSpace(href))
                {
                    string refId = href.TrimStart('#');
                    if (ctx.DefsById.TryGetValue(refId, out var targetEl))
                    {
                        double ux = ParseSvgLength(GetAttr(el, "x"), 0);
                        double uy = ParseSvgLength(GetAttr(el, "y"), 0);
                        if (ux != 0 || uy != 0)
                        {
                            var tg = new TransformGroup();
                            if (elemGroup.Transform != null) tg.Children.Add(elemGroup.Transform);
                            tg.Children.Add(new TranslateTransform(ux, uy));
                            elemGroup.Transform = tg;
                        }

                        if (targetEl.Name.LocalName.Equals("symbol", StringComparison.OrdinalIgnoreCase))
                        {
                            RenderSvgChildren(targetEl, elemGroup, style, ctx, depth + 1);
                        }
                        else
                        {
                            RenderSvgElement(targetEl, elemGroup, style, ctx, depth + 1);
                        }
                    }
                }
            }
            else if (tag == "text")
            {
                RenderSvgTextElement(el, elemGroup, style);
            }
            else if (tag == "image")
            {
                RenderSvgImageElement(el, elemGroup, ctx);
            }
            else
            {
                Geometry geom = BuildElementGeometry(el, tag, style);
                if (geom != null)
                {
                    Brush fillBrush = ResolveFillBrush(style, ctx);
                    Pen strokePen = ResolveStrokePen(style, ctx);
                    if (fillBrush != null || strokePen != null)
                    {
                        elemGroup.Children.Add(new GeometryDrawing(fillBrush, strokePen, geom));
                    }
                }
            }

            if (elemGroup.Children.Count > 0)
            {
                parentGroup.Children.Add(elemGroup);
            }
        }

        private static Geometry BuildElementGeometry(XElement el, string tag, Dictionary<string, string> style)
        {
            try
            {
                FillRule fillRule = FillRule.Nonzero;
                if (style.TryGetValue("fill-rule", out string fr) && string.Equals(fr, "evenodd", StringComparison.OrdinalIgnoreCase))
                {
                    fillRule = FillRule.EvenOdd;
                }

                switch (tag)
                {
                    case "path":
                    {
                        string d = GetAttr(el, "d");
                        if (string.IsNullOrWhiteSpace(d)) return null;
                        Geometry g = Geometry.Parse(d);
                        if (g is StreamGeometry sg)
                        {
                            PathGeometry pg = PathGeometry.CreateFromGeometry(sg);
                            pg.FillRule = fillRule;
                            return pg;
                        }
                        if (g is PathGeometry pathG)
                        {
                            pathG.FillRule = fillRule;
                        }
                        return g;
                    }
                    case "rect":
                    {
                        double x = ParseSvgLength(GetAttr(el, "x"), 0);
                        double y = ParseSvgLength(GetAttr(el, "y"), 0);
                        double w = ParseSvgLength(GetAttr(el, "width"), 0);
                        double h = ParseSvgLength(GetAttr(el, "height"), 0);
                        if (w <= 0 || h <= 0) return null;
                        double rx = ParseSvgLength(GetAttr(el, "rx"), 0);
                        double ry = ParseSvgLength(GetAttr(el, "ry"), rx);
                        if (rx <= 0 && ry > 0) rx = ry;
                        return new RectangleGeometry(new Rect(x, y, w, h), rx, ry);
                    }
                    case "circle":
                    {
                        double cx = ParseSvgLength(GetAttr(el, "cx"), 0);
                        double cy = ParseSvgLength(GetAttr(el, "cy"), 0);
                        double r = ParseSvgLength(GetAttr(el, "r"), 0);
                        if (r <= 0) return null;
                        return new EllipseGeometry(new Point(cx, cy), r, r);
                    }
                    case "ellipse":
                    {
                        double cx = ParseSvgLength(GetAttr(el, "cx"), 0);
                        double cy = ParseSvgLength(GetAttr(el, "cy"), 0);
                        double rx = ParseSvgLength(GetAttr(el, "rx"), 0);
                        double ry = ParseSvgLength(GetAttr(el, "ry"), 0);
                        if (rx <= 0 || ry <= 0) return null;
                        return new EllipseGeometry(new Point(cx, cy), rx, ry);
                    }
                    case "line":
                    {
                        double x1 = ParseSvgLength(GetAttr(el, "x1"), 0);
                        double y1 = ParseSvgLength(GetAttr(el, "y1"), 0);
                        double x2 = ParseSvgLength(GetAttr(el, "x2"), 0);
                        double y2 = ParseSvgLength(GetAttr(el, "y2"), 0);
                        return new LineGeometry(new Point(x1, y1), new Point(x2, y2));
                    }
                    case "polygon":
                    case "polyline":
                    {
                        string ptsStr = GetAttr(el, "points");
                        if (string.IsNullOrWhiteSpace(ptsStr)) return null;
                        double[] coords = ParseNumberList(ptsStr);
                        if (coords.Length < 4) return null;

                        var fig = new PathFigure
                        {
                            StartPoint = new Point(coords[0], coords[1]),
                            IsClosed = (tag == "polygon"),
                            IsFilled = (tag == "polygon")
                        };
                        for (int i = 2; i + 1 < coords.Length; i += 2)
                        {
                            fig.Segments.Add(new LineSegment(new Point(coords[i], coords[i + 1]), true));
                        }
                        var pg = new PathGeometry { FillRule = fillRule };
                        pg.Figures.Add(fig);
                        return pg;
                    }
                }
            }
            catch { }
            return null;
        }

        private static void RenderSvgTextElement(XElement el, DrawingGroup targetGroup, Dictionary<string, string> style)
        {
            try
            {
                string text = string.Concat(el.Nodes().OfType<XText>().Select(t => t.Value)).Trim();
                if (string.IsNullOrEmpty(text))
                {
                    text = el.Value?.Trim() ?? "";
                }
                if (string.IsNullOrEmpty(text)) return;

                double x = ParseSvgLength(GetAttr(el, "x"), 0);
                double y = ParseSvgLength(GetAttr(el, "y"), 0);
                double fontSize = style.TryGetValue("font-size", out string fsStr) ? ParseSvgLength(fsStr, 16) : 16;
                if (fontSize <= 0) fontSize = 16;

                string fontFamily = style.TryGetValue("font-family", out string ff) && !string.IsNullOrWhiteSpace(ff)
                    ? ff.Split(',')[0].Trim('\'', '"', ' ')
                    : "맑은 고딕";

                FontWeight weight = FontWeights.Normal;
                if (style.TryGetValue("font-weight", out string fw) &&
                    (fw.IndexOf("bold", StringComparison.OrdinalIgnoreCase) >= 0 || fw == "700" || fw == "800" || fw == "900"))
                {
                    weight = FontWeights.Bold;
                }

                var typeface = new Typeface(new FontFamily(fontFamily), FontStyles.Normal, weight, FontStretches.Normal);
                var ft = new FormattedText(
                    text,
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    typeface,
                    fontSize,
                     Brushes.Black,
                    96.0);

                double drawX = x;
                if (style.TryGetValue("text-anchor", out string anchor))
                {
                    if (string.Equals(anchor, "middle", StringComparison.OrdinalIgnoreCase)) drawX -= ft.Width / 2.0;
                    else if (string.Equals(anchor, "end", StringComparison.OrdinalIgnoreCase)) drawX -= ft.Width;
                }

                Geometry textGeom = ft.BuildGeometry(new Point(drawX, y - ft.Baseline));
                Brush fill = ResolveFillBrush(style, null) ?? Brushes.Black;
                Pen stroke = ResolveStrokePen(style, null);
                targetGroup.Children.Add(new GeometryDrawing(fill, stroke, textGeom));
            }
            catch { }
        }

        private static void RenderSvgImageElement(XElement el, DrawingGroup targetGroup, SvgContext ctx)
        {
            try
            {
                string href = GetHref(el);
                if (string.IsNullOrWhiteSpace(href)) return;

                double x = ParseSvgLength(GetAttr(el, "x"), 0);
                double y = ParseSvgLength(GetAttr(el, "y"), 0);
                double w = ParseSvgLength(GetAttr(el, "width"), 0);
                double h = ParseSvgLength(GetAttr(el, "height"), 0);
                if (w <= 0 || h <= 0) return;

                BitmapSource bmp = null;
                if (href.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
                {
                    int commaIdx = href.IndexOf(',');
                    if (commaIdx > 0)
                    {
                        byte[] bytes = Convert.FromBase64String(href.Substring(commaIdx + 1));
                        using (var ms = new MemoryStream(bytes))
                        {
                            var bi = new BitmapImage();
                            bi.BeginInit();
                            bi.CacheOption = BitmapCacheOption.OnLoad;
                            bi.StreamSource = ms;
                            bi.EndInit();
                            bi.Freeze();
                            bmp = bi;
                        }
                    }
                }
                else if (!string.IsNullOrEmpty(ctx?.BaseDir))
                {
                    string candidate = Path.Combine(ctx.BaseDir, href);
                    if (File.Exists(candidate))
                    {
                        bmp = GetCachedBitmapSource(candidate);
                    }
                }

                if (bmp != null)
                {
                    targetGroup.Children.Add(new ImageDrawing(bmp, new Rect(x, y, w, h)));
                }
            }
            catch { }
        }

        private static readonly string[] StyleProps =
        {
            "fill", "stroke", "stroke-width", "stroke-linecap", "stroke-linejoin", "stroke-dasharray",
            "opacity", "fill-opacity", "stroke-opacity", "fill-rule", "color",
            "font-family", "font-size", "font-weight", "text-anchor", "display", "visibility"
        };

        private static Dictionary<string, string> ResolveElementStyle(XElement el, Dictionary<string, string> parentStyle, SvgContext ctx)
        {
            var result = new Dictionary<string, string>(parentStyle, StringComparer.OrdinalIgnoreCase);

            // tag CSS
            string tagKey = el.Name.LocalName;
            if (ctx.CssRules.TryGetValue(tagKey, out var tagCss))
            {
                foreach (var kv in tagCss) result[kv.Key] = kv.Value;
            }

            // class CSS
            string classAttr = GetAttr(el, "class");
            if (!string.IsNullOrWhiteSpace(classAttr))
            {
                foreach (string cls in classAttr.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (ctx.CssRules.TryGetValue("." + cls, out var clsCss))
                    {
                        foreach (var kv in clsCss) result[kv.Key] = kv.Value;
                    }
                }
            }

            // id CSS
            string idAttr = GetAttr(el, "id");
            if (!string.IsNullOrWhiteSpace(idAttr) && ctx.CssRules.TryGetValue("#" + idAttr, out var idCss))
            {
                foreach (var kv in idCss) result[kv.Key] = kv.Value;
            }

            // direct attributes
            foreach (string prop in StyleProps)
            {
                string val = GetAttr(el, prop);
                if (!string.IsNullOrWhiteSpace(val) && !string.Equals(val, "inherit", StringComparison.OrdinalIgnoreCase))
                {
                    result[prop] = val.Trim();
                }
            }

            // inline style
            string inlineStyle = GetAttr(el, "style");
            if (!string.IsNullOrWhiteSpace(inlineStyle))
            {
                foreach (var kv in ParseInlineStyle(inlineStyle))
                {
                    if (!string.Equals(kv.Value, "inherit", StringComparison.OrdinalIgnoreCase))
                    {
                        result[kv.Key] = kv.Value;
                    }
                }
            }

            return result;
        }

        private static string GetOwnStyleOrAttr(XElement el, string propName, SvgContext ctx)
        {
            string inline = GetAttr(el, "style");
            if (!string.IsNullOrWhiteSpace(inline))
            {
                var dict = ParseInlineStyle(inline);
                if (dict.TryGetValue(propName, out string v)) return v;
            }
            return GetAttr(el, propName);
        }

        private static Dictionary<string, string> ParseInlineStyle(string style)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(style)) return dict;

            foreach (string part in style.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int colon = part.IndexOf(':');
                if (colon > 0)
                {
                    string k = part.Substring(0, colon).Trim();
                    string v = part.Substring(colon + 1).Trim();
                    if (!string.IsNullOrEmpty(k)) dict[k] = v;
                }
            }
            return dict;
        }

        private static Brush ResolveFillBrush(Dictionary<string, string> style, SvgContext ctx)
        {
            string fill = style.TryGetValue("fill", out string f) ? f?.Trim() : "#000000";
            if (string.IsNullOrEmpty(fill)) fill = "#000000";
            if (string.Equals(fill, "none", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fill, "transparent", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            double fillOp = style.TryGetValue("fill-opacity", out string fo) ? ParseDouble(fo, 1.0) : 1.0;

            if (fill.StartsWith("url(", StringComparison.OrdinalIgnoreCase) && ctx != null)
            {
                Match m = Regex.Match(fill, @"url\(\s*['""]?#([^)'""]+)['""]?\s*\)");
                if (m.Success && ctx.GradientBrushes.TryGetValue(m.Groups[1].Value, out Brush grad))
                {
                    Brush clone = grad.Clone();
                    clone.Opacity = Math.Max(0, Math.Min(1, fillOp));
                    return clone;
                }
            }

            if (string.Equals(fill, "currentColor", StringComparison.OrdinalIgnoreCase))
            {
                fill = style.TryGetValue("color", out string cVal) && !string.IsNullOrWhiteSpace(cVal) ? cVal : "#000000";
            }

            if (TryParseSvgColor(fill, out Color color))
            {
                color.A = (byte)Math.Max(0, Math.Min(255, Math.Round(color.A * Math.Max(0, Math.Min(1, fillOp)))));
                return new SolidColorBrush(color);
            }

            return Brushes.Black;
        }

        private static Pen ResolveStrokePen(Dictionary<string, string> style, SvgContext ctx)
        {
            if (!style.TryGetValue("stroke", out string stroke) || string.IsNullOrWhiteSpace(stroke)) return null;
            stroke = stroke.Trim();
            if (string.Equals(stroke, "none", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(stroke, "transparent", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            double strokeW = style.TryGetValue("stroke-width", out string sw) ? ParseSvgLength(sw, 1.0) : 1.0;
            if (strokeW <= 0) return null;

            double strokeOp = style.TryGetValue("stroke-opacity", out string so) ? ParseDouble(so, 1.0) : 1.0;
            if (string.Equals(stroke, "currentColor", StringComparison.OrdinalIgnoreCase))
            {
                stroke = style.TryGetValue("color", out string cVal) && !string.IsNullOrWhiteSpace(cVal) ? cVal : "#000000";
            }

            Brush strokeBrush = null;
            if (stroke.StartsWith("url(", StringComparison.OrdinalIgnoreCase) && ctx != null)
            {
                Match m = Regex.Match(stroke, @"url\(\s*['""]?#([^)'""]+)['""]?\s*\)");
                if (m.Success && ctx.GradientBrushes.TryGetValue(m.Groups[1].Value, out Brush grad))
                {
                    strokeBrush = grad.Clone();
                    strokeBrush.Opacity = Math.Max(0, Math.Min(1, strokeOp));
                }
            }

            if (strokeBrush == null)
            {
                if (!TryParseSvgColor(stroke, out Color c)) c = Colors.Black;
                c.A = (byte)Math.Max(0, Math.Min(255, Math.Round(c.A * Math.Max(0, Math.Min(1, strokeOp)))));
                strokeBrush = new SolidColorBrush(c);
            }

            var pen = new Pen(strokeBrush, strokeW);

            if (style.TryGetValue("stroke-linecap", out string cap))
            {
                if (string.Equals(cap, "round", StringComparison.OrdinalIgnoreCase))
                {
                    pen.StartLineCap = PenLineCap.Round;
                    pen.EndLineCap = PenLineCap.Round;
                    pen.DashCap = PenLineCap.Round;
                }
                else if (string.Equals(cap, "square", StringComparison.OrdinalIgnoreCase))
                {
                    pen.StartLineCap = PenLineCap.Square;
                    pen.EndLineCap = PenLineCap.Square;
                }
            }

            if (style.TryGetValue("stroke-linejoin", out string join))
            {
                if (string.Equals(join, "round", StringComparison.OrdinalIgnoreCase)) pen.LineJoin = PenLineJoin.Round;
                else if (string.Equals(join, "bevel", StringComparison.OrdinalIgnoreCase)) pen.LineJoin = PenLineJoin.Bevel;
            }

            if (style.TryGetValue("stroke-dasharray", out string dash) &&
                !string.IsNullOrWhiteSpace(dash) &&
                !string.Equals(dash, "none", StringComparison.OrdinalIgnoreCase))
            {
                double[] dVals = ParseNumberList(dash);
                if (dVals.Length > 0 && strokeW > 0)
                {
                    pen.DashStyle = new DashStyle(dVals.Select(v => v / strokeW), 0);
                }
            }

            return pen;
        }

        private static bool TryParseSvgColor(string raw, out Color color)
        {
            color = Colors.Black;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            raw = raw.Trim();

            if (raw.StartsWith("rgb", StringComparison.OrdinalIgnoreCase))
            {
                double[] nums = ParseNumberList(raw);
                if (nums.Length >= 3)
                {
                    byte r = (byte)Math.Max(0, Math.Min(255, Math.Round(nums[0])));
                    byte g = (byte)Math.Max(0, Math.Min(255, Math.Round(nums[1])));
                    byte b = (byte)Math.Max(0, Math.Min(255, Math.Round(nums[2])));
                    byte a = nums.Length >= 4
                        ? (byte)Math.Max(0, Math.Min(255, Math.Round(nums[3] <= 1.0 ? nums[3] * 255 : nums[3])))
                        : (byte)255;
                    color = Color.FromArgb(a, r, g, b);
                    return true;
                }
            }

            try
            {
                object converted = ColorConverter.ConvertFromString(raw);
                if (converted is Color c)
                {
                    color = c;
                    return true;
                }
            }
            catch { }

            return false;
        }

        private static Transform ParseSvgTransform(string transformStr)
        {
            if (string.IsNullOrWhiteSpace(transformStr)) return null;

            var tg = new TransformGroup();
            // SVG transform 리스트는 오른쪽에서 왼쪽(안쪽에서 바깥쪽)으로 적용되므로 역순 또는 Matrix 곱셈 순서를 맞춤
            var matches = Regex.Matches(transformStr, @"([a-zA-Z]+)\s*\(([^)]*)\)");
            var list = new List<Transform>();

            foreach (Match m in matches)
            {
                string fn = m.Groups[1].Value.ToLowerInvariant();
                double[] args = ParseNumberList(m.Groups[2].Value);
                if (args.Length == 0) continue;

                switch (fn)
                {
                    case "translate":
                    {
                        double tx = args[0];
                        double ty = args.Length > 1 ? args[1] : 0;
                        list.Add(new TranslateTransform(tx, ty));
                        break;
                    }
                    case "scale":
                    {
                        double sx = args[0];
                        double sy = args.Length > 1 ? args[1] : sx;
                        list.Add(new ScaleTransform(sx, sy));
                        break;
                    }
                    case "rotate":
                    {
                        double angle = args[0];
                        double cx = args.Length >= 3 ? args[1] : 0;
                        double cy = args.Length >= 3 ? args[2] : 0;
                        list.Add(new RotateTransform(angle, cx, cy));
                        break;
                    }
                    case "skewx":
                    {
                        list.Add(new SkewTransform(args[0], 0));
                        break;
                    }
                    case "skewy":
                    {
                        list.Add(new SkewTransform(0, args[0]));
                        break;
                    }
                    case "matrix":
                    {
                        if (args.Length >= 6)
                        {
                            list.Add(new MatrixTransform(args[0], args[1], args[2], args[3], args[4], args[5]));
                        }
                        break;
                    }
                }
            }

            // WPF TransformGroup.Children은 첫 번째 요소부터 순서대로 곱해지므로 SVG의 오른쪽->왼쪽 적용을 위해 역순 추가
            for (int i = list.Count - 1; i >= 0; i--)
            {
                tg.Children.Add(list[i]);
            }

            return tg.Children.Count > 0 ? tg : null;
        }

        private static string GetAttr(XElement el, string localName, string defaultValue = null)
        {
            if (el == null) return defaultValue;
            var attr = el.Attributes().FirstOrDefault(a => string.Equals(a.Name.LocalName, localName, StringComparison.OrdinalIgnoreCase));
            return attr != null ? attr.Value : defaultValue;
        }

        private static string GetHref(XElement el)
        {
            if (el == null) return null;
            var attr = el.Attributes().FirstOrDefault(a =>
                string.Equals(a.Name.LocalName, "href", StringComparison.OrdinalIgnoreCase));
            return attr?.Value?.Trim();
        }

        private static double[] ParseNumberList(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return Array.Empty<double>();
            var matches = Regex.Matches(input, @"[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?");
            var res = new double[matches.Count];
            for (int i = 0; i < matches.Count; i++)
            {
                double.TryParse(matches[i].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out res[i]);
            }
            return res;
        }

        private static double ParseSvgLength(string raw, double defaultValue, double isPercentBase = 100.0)
        {
            if (string.IsNullOrWhiteSpace(raw)) return defaultValue;
            raw = raw.Trim().ToLowerInvariant();

            if (raw.EndsWith("%"))
            {
                if (double.TryParse(raw.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out double pct))
                {
                    return isPercentBase * (pct / 100.0);
                }
                return defaultValue;
            }

            double factor = 1.0;
            if (raw.EndsWith("px")) raw = raw.Substring(0, raw.Length - 2);
            else if (raw.EndsWith("pt")) { raw = raw.Substring(0, raw.Length - 2); factor = 96.0 / 72.0; }
            else if (raw.EndsWith("mm")) { raw = raw.Substring(0, raw.Length - 2); factor = 96.0 / 25.4; }
            else if (raw.EndsWith("cm")) { raw = raw.Substring(0, raw.Length - 2); factor = 96.0 / 2.54; }
            else if (raw.EndsWith("in")) { raw = raw.Substring(0, raw.Length - 2); factor = 96.0; }
            else if (raw.EndsWith("em") || raw.EndsWith("rem")) { raw = Regex.Replace(raw, "[a-z]+$", ""); factor = 16.0; }

            if (double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
            {
                return val * factor;
            }
            return defaultValue;
        }

        private static double ParsePercentOrNumber(string raw, double defaultValue)
        {
            if (string.IsNullOrWhiteSpace(raw)) return defaultValue;
            raw = raw.Trim();
            if (raw.EndsWith("%"))
            {
                if (double.TryParse(raw.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out double pct))
                {
                    return pct / 100.0;
                }
                return defaultValue;
            }
            return ParseDouble(raw, defaultValue);
        }

        private static double ParseDouble(string raw, double defaultValue)
        {
            if (string.IsNullOrWhiteSpace(raw)) return defaultValue;
            return double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : defaultValue;
        }

        #endregion
    }
}
