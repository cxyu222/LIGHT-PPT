using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LightPPT
{
    public static class PngRender
    {
        public static byte[] Render(int width, int height, Action<DrawingContext> draw)
        {
            int w = Math.Max(1, width);
            int h = Math.Max(1, height);
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                draw(dc);
            }
            RenderTargetBitmap bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            PngBitmapEncoder enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (MemoryStream ms = new MemoryStream())
            {
                enc.Save(ms);
                return ms.ToArray();
            }
        }
    }

    /// <summary>
    /// Draws the generated poster for Video and Audio elements. The poster is
    /// embedded as a normal picture in PPTX and shown while media is paused.
    /// </summary>
    public static class MediaCardRenderer
    {
        public static void Draw(DrawingContext dc, ElementModel e, double w, double h, double pixelsPerDip)
        {
            if (dc == null || e == null || w < 2 || h < 2) return;
            bool video = e.Kind == ElementKind.Video;
            double radius = Math.Min(14, Math.Min(w, h) * 0.08);
            Rect rect = new Rect(0, 0, w, h);
            LinearGradientBrush grad = new LinearGradientBrush();
            grad.StartPoint = new Point(0, 0);
            grad.EndPoint = new Point(1, 1);
            if (video)
            {
                grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#1E3A8A"), 0));
                grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#6D28D9"), 1));
            }
            else
            {
                grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#0F766E"), 0));
                grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#1D4ED8"), 1));
            }
            grad.Freeze();

            Geometry clip = new RectangleGeometry(rect, radius, radius);
            dc.PushClip(clip);
            dc.DrawRectangle(grad, null, rect);
            // Soft decorative circles.
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)), null, new Point(w * 0.84, h * 0.14), h * 0.34, h * 0.34);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)), null, new Point(w * 0.1, h * 0.92), h * 0.42, h * 0.42);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(16, 0, 0, 0)), null, new Point(w * 0.5, h * 1.08), w * 0.55, h * 0.35);

            double ppd = pixelsPerDip;
            Typeface regular = new Typeface(new FontFamily("Microsoft YaHei"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            Typeface bold = new Typeface(new FontFamily("Microsoft YaHei"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            string displayName = string.IsNullOrEmpty(e.MediaName) ? (video ? "视频" : "音频") : e.MediaName;
            double iconR = video ? Math.Min(w, h) * 0.16 : Math.Min(h * 0.28, w * 0.12);
            iconR = Math.Max(8, iconR);

            if (video)
            {
                // Small label at top-left.
                FormattedText label = new FormattedText("视频", CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight,
                    bold, Math.Max(7, Math.Min(12, h * 0.055)), Brushes.White, ppd);
                dc.DrawText(label, new Point(Math.Max(8, w * 0.04), Math.Max(6, h * 0.05)));

                // Centre play button.
                Point c = new Point(w * 0.5, h * 0.5);
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(95, 0, 0, 0)), null, c, iconR * 1.2, iconR * 1.2);
                dc.DrawEllipse(Brushes.White, null, c, iconR, iconR);
                StreamGeometry tri = new StreamGeometry();
                using (StreamGeometryContext ctx = tri.Open())
                {
                    ctx.BeginFigure(new Point(c.X - iconR * 0.28, c.Y - iconR * 0.45), true, true);
                    ctx.LineTo(new Point(c.X + iconR * 0.52, c.Y), true, true);
                    ctx.LineTo(new Point(c.X - iconR * 0.28, c.Y + iconR * 0.45), true, true);
                }
                tri.Freeze();
                dc.DrawGeometry(BrushUtil.GetBrush("#4F46E5"), null, tri);

                // File name at bottom-left.
                if (h > 54)
                {
                    FormattedText name = new FormattedText(displayName, CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight,
                        regular, Math.Max(7.5, Math.Min(13, h * 0.06)), Brushes.White, ppd);
                    name.MaxTextWidth = Math.Max(20, w * 0.78);
                    name.MaxLineCount = 1;
                    name.Trimming = TextTrimming.CharacterEllipsis;
                    dc.DrawText(name, new Point(Math.Max(8, w * 0.04), h - name.Height - Math.Max(6, h * 0.05)));
                }
            }
            else
            {
                double iconCx = Math.Max(iconR + h * 0.12, h * 0.5);
                Point c = new Point(iconCx, h * 0.5);
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(75, 0, 0, 0)), null, c, iconR * 1.16, iconR * 1.16);
                dc.DrawEllipse(Brushes.White, null, c, iconR, iconR);
                FormattedText note = new FormattedText("♪", CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI Symbol"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                    iconR * 1.25, BrushUtil.GetBrush("#1D4ED8"), ppd);
                dc.DrawText(note, new Point(c.X - note.Width / 2.0, c.Y - note.Height / 2.0 - iconR * 0.06));

                double textX = iconCx + iconR + Math.Max(8, w * 0.045);
                double availW = Math.Max(10, w - textX - Math.Max(8, w * 0.04));
                if (availW > 20)
                {
                    FormattedText label = new FormattedText("音频", CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight,
                        bold, Math.Max(7, Math.Min(11, h * 0.13)), new SolidColorBrush(Color.FromArgb(205, 255, 255, 255)), ppd);
                    dc.DrawText(label, new Point(textX, h * 0.22));
                    FormattedText name = new FormattedText(displayName, CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight,
                        regular, Math.Max(8, Math.Min(14, h * 0.17)), Brushes.White, ppd);
                    name.MaxTextWidth = availW;
                    name.MaxLineCount = 1;
                    name.Trimming = TextTrimming.CharacterEllipsis;
                    dc.DrawText(name, new Point(textX, h * 0.48));
                }
            }
            dc.Pop();
            Pen borderPen = new Pen(new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), 1);
            borderPen.Freeze();
            dc.DrawRoundedRectangle(null, borderPen, new Rect(0.5, 0.5, Math.Max(0, w - 1), Math.Max(0, h - 1)), radius, radius);
        }

        public static byte[] RenderToPng(ElementModel e)
        {
            int pw = Math.Max(180, Math.Min(1400, (int)Math.Round(e.W * 2)));
            int ph = Math.Max(60, Math.Min(1000, (int)Math.Round(e.H * 2)));
            return PngRender.Render(pw, ph, delegate(DrawingContext dc)
            {
                Draw(dc, e, pw, ph, 1.0);
            });
        }
    }

    /// <summary>
    /// Media extension rules, content types and temporary-file helpers.
    /// WPF MediaElement plays from a file, so embedded bytes are materialized in
    /// a small per-user temp cache while a slideshow is running.
    /// </summary>
    public static class MediaUtil
    {
        private static readonly Dictionary<string, string> VideoTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "mp4", "video/mp4" },
            { "m4v", "video/mp4" },
            { "wmv", "video/x-ms-wmv" },
            { "avi", "video/x-msvideo" },
            { "mov", "video/quicktime" }
        };

        private static readonly Dictionary<string, string> AudioTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "mp3", "audio/mpeg" },
            { "wav", "audio/wav" },
            { "wma", "audio/x-ms-wma" },
            { "m4a", "audio/mp4" },
            { "aac", "audio/aac" }
        };

        public static bool IsVideoExtension(string ext)
        {
            ext = NormalizeExt(ext);
            return ext != null && VideoTypes.ContainsKey(ext);
        }

        public static bool IsAudioExtension(string ext)
        {
            ext = NormalizeExt(ext);
            return ext != null && AudioTypes.ContainsKey(ext);
        }

        public static bool IsSupportedMediaExtension(string ext)
        {
            return IsVideoExtension(ext) || IsAudioExtension(ext);
        }

        public static string NormalizeExt(string ext)
        {
            if (string.IsNullOrEmpty(ext)) return null;
            string s = ext.Trim().TrimStart('.').ToLowerInvariant();
            if (s.Length < 2 || s.Length > 5) return null;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))) return null;
            }
            return s;
        }

        public static string GetContentType(string ext)
        {
            string e = NormalizeExt(ext);
            if (e == null) return "application/octet-stream";
            string ct;
            if (VideoTypes.TryGetValue(e, out ct)) return ct;
            if (AudioTypes.TryGetValue(e, out ct)) return ct;
            return "application/octet-stream";
        }

        public static string GetVideoDialogFilter()
        {
            return "视频文件 (*.mp4;*.wmv;*.avi;*.mov;*.m4v)|*.mp4;*.wmv;*.avi;*.mov;*.m4v|所有文件 (*.*)|*.*";
        }

        public static string GetAudioDialogFilter()
        {
            return "音频文件 (*.mp3;*.wav;*.wma;*.m4a;*.aac)|*.mp3;*.wav;*.wma;*.m4a;*.aac|所有文件 (*.*)|*.*";
        }

        public static string GetTempMediaPath(byte[] data, string ext)
        {
            string e = NormalizeExt(ext) ?? "bin";
            string folder = Path.Combine(Path.GetTempPath(), "LightPPT", "media");
            Directory.CreateDirectory(folder);
            string hash;
            using (SHA1 sha = SHA1.Create())
            {
                byte[] h = sha.ComputeHash(data);
                hash = BitConverter.ToString(h).Replace("-", "").ToLowerInvariant();
            }
            string path = Path.Combine(folder, hash + "." + e);
            if (!File.Exists(path))
            {
                try
                {
                    File.WriteAllBytes(path, data);
                }
                catch
                {
                    // Fall back to a unique file if the hash file is locked.
                    path = Path.Combine(folder, Guid.NewGuid().ToString("N") + "." + e);
                    File.WriteAllBytes(path, data);
                }
            }
            return path;
        }
    }
}
