using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LightPPT
{
    public static class BrushUtil
    {
        private static readonly Dictionary<string, SolidColorBrush> BrushCache =
            new Dictionary<string, SolidColorBrush>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, FontFamily> FontFamilies =
            new Dictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase);

        public static Color GetColor(string hex, Color fallback)
        {
            string c = ColorUtil.Normalize(hex);
            if (c == "") return fallback;
            try
            {
                return (Color)ColorConverter.ConvertFromString(c);
            }
            catch
            {
                return fallback;
            }
        }

        public static SolidColorBrush GetBrush(string hex)
        {
            string key = (hex ?? "").Trim();
            if (key == "") return Brushes.Transparent;
            if (!key.StartsWith("#")) key = "#" + key;
            Color color;
            if (key.Length == 7)
            {
                string normalized = ColorUtil.Normalize(key);
                if (normalized == "") return Brushes.Transparent;
                key = normalized;
                color = (Color)ColorConverter.ConvertFromString(key);
            }
            else if (key.Length == 9)
            {
                key = key.ToUpperInvariant();
                try { color = (Color)ColorConverter.ConvertFromString(key); }
                catch { return Brushes.Transparent; }
            }
            else
            {
                return Brushes.Transparent;
            }
            lock (BrushCache)
            {
                SolidColorBrush b;
                if (!BrushCache.TryGetValue(key, out b))
                {
                    b = new SolidColorBrush(color);
                    b.Freeze();
                    BrushCache[key] = b;
                }
                return b;
            }
        }

        public static FontFamily GetFontFamily(string name)
        {
            if (string.IsNullOrEmpty(name)) name = "Microsoft YaHei";
            lock (FontFamilies)
            {
                FontFamily f;
                if (!FontFamilies.TryGetValue(name, out f))
                {
                    try { f = new FontFamily(name); }
                    catch { f = new FontFamily("Microsoft YaHei"); }
                    FontFamilies[name] = f;
                }
                return f;
            }
        }
    }

    /// <summary>
    /// Custom-drawn representation of one slide element. Used by the editor,
    /// thumbnails and the full-screen slideshow so all three look identical.
    /// </summary>
    public class ElementVisual : FrameworkElement
    {
        public ElementModel Element;
        public bool HideText;

        public ElementVisual(ElementModel element)
        {
            Element = element;
            IsHitTestVisible = false;
            SnapsToDevicePixels = false;
            Width = Math.Max(0.1, element.W);
            Height = Math.Max(0.1, element.H);
        }

        public void SyncFromModel()
        {
            if (Math.Abs(Width - Math.Max(0.1, Element.W)) > 0.001) Width = Math.Max(0.1, Element.W);
            if (Math.Abs(Height - Math.Max(0.1, Element.H)) > 0.001) Height = Math.Max(0.1, Element.H);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            ElementModel e = Element;
            if (e == null) return;
            double w = RenderSize.Width;
            double h = RenderSize.Height;
            if (w <= 0 || h <= 0) return;

            double dpi = 1.0;
            try { dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip; }
            catch { dpi = 1.0; }

            if (e.Kind == ElementKind.Image)
            {
                DrawImage(dc, e, w, h);
                return;
            }

            if (e.Kind == ElementKind.Video || e.Kind == ElementKind.Audio)
            {
                if (e.ImageData != null && e.ImageData.Length > 0) DrawImage(dc, e, w, h);
                else MediaCardRenderer.Draw(dc, e, w, h, dpi);
                return;
            }

            if (e.Kind == ElementKind.Chart)
            {
                ChartRenderer.Draw(dc, e, w, h, dpi);
                return;
            }

            if (e.Kind == ElementKind.Line)
            {
                DrawLine(dc, e, w, h);
                return;
            }

            Geometry geometry = CreateGeometry(e, w, h);
            Brush fill = string.IsNullOrEmpty(e.Fill) ? null : BrushUtil.GetBrush(e.Fill);
            Pen pen = null;
            if (e.StrokeWidth > 0 && ColorUtil.Normalize(e.Stroke) != "")
            {
                pen = new Pen(BrushUtil.GetBrush(e.Stroke), e.StrokeWidth);
                pen.Freeze();
            }

            if (fill != null) dc.DrawGeometry(fill, null, geometry);
            if (pen != null) dc.DrawGeometry(null, pen, geometry);

            if (!HideText && e.SupportsText && !string.IsNullOrEmpty(e.Text))
            {
                DrawText(dc, e, w, h, dpi);
            }
        }

        private static Geometry CreateGeometry(ElementModel e, double w, double h)
        {
            if (e.Kind == ElementKind.Ellipse)
            {
                return new EllipseGeometry(new Point(w / 2, h / 2), w / 2, h / 2);
            }
            if (e.Kind == ElementKind.Triangle)
            {
                StreamGeometry sg = new StreamGeometry();
                using (StreamGeometryContext ctx = sg.Open())
                {
                    ctx.BeginFigure(new Point(w / 2, 0), true, true);
                    ctx.LineTo(new Point(w, h), true, false);
                    ctx.LineTo(new Point(0, h), true, false);
                }
                sg.Freeze();
                return sg;
            }
            if (e.Kind == ElementKind.RoundedRect)
            {
                double radius = Math.Min(w, h) * 0.16667;
                return new RectangleGeometry(new Rect(0, 0, w, h), radius, radius);
            }
            return new RectangleGeometry(new Rect(0, 0, w, h));
        }

        private static void DrawLine(DrawingContext dc, ElementModel e, double w, double h)
        {
            if (e.StrokeWidth <= 0 || ColorUtil.Normalize(e.Stroke) == "") return;
            double x1 = e.FlipH ? w : 0;
            double x2 = e.FlipH ? 0 : w;
            double y1 = e.FlipV ? h : 0;
            double y2 = e.FlipV ? 0 : h;
            Pen pen = new Pen(BrushUtil.GetBrush(e.Stroke), e.StrokeWidth);
            pen.Freeze();
            dc.DrawLine(pen, new Point(x1, y1), new Point(x2, y2));
        }

        private static void DrawImage(DrawingContext dc, ElementModel e, double w, double h)
        {
            BitmapSource bmp = ImageUtil.GetBitmap(e.ImageData);
            if (bmp != null)
            {
                dc.DrawImage(bmp, new Rect(0, 0, w, h));
            }
            else
            {
                dc.DrawRectangle(BrushUtil.GetBrush("#F1F5F9"), new Pen(BrushUtil.GetBrush("#CBD5E1"), 1),
                    new Rect(0, 0, w, h));
            }
            if (e.StrokeWidth > 0 && ColorUtil.Normalize(e.Stroke) != "")
            {
                Pen pen = new Pen(BrushUtil.GetBrush(e.Stroke), e.StrokeWidth);
                pen.Freeze();
                dc.DrawRectangle(null, pen, new Rect(0, 0, w, h));
            }
        }

        private static void DrawText(DrawingContext dc, ElementModel e, double w, double h, double dpi)
        {
            double pl = Math.Max(0, e.PadLeft);
            double pr = Math.Max(0, e.PadRight);
            double pt = Math.Max(0, e.PadTop);
            double pb = Math.Max(0, e.PadBottom);
            double maxWidth = Math.Max(1, w - pl - pr);
            double fontSize = Math.Max(1, e.FontSize);

            FontFamily family = BrushUtil.GetFontFamily(e.FontFamily);
            Typeface typeface = new Typeface(family,
                e.Italic ? FontStyles.Italic : FontStyles.Normal,
                e.Bold ? FontWeights.Bold : FontWeights.Normal,
                FontStretches.Normal);

            CultureInfo culture;
            try { culture = CultureInfo.GetCultureInfo("zh-CN"); }
            catch { culture = CultureInfo.CurrentUICulture; }

            string text = (e.Text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            FormattedText ft = new FormattedText(text, culture, FlowDirection.LeftToRight,
                typeface, fontSize, BrushUtil.GetBrush(e.TextColor), dpi);
            ft.MaxTextWidth = maxWidth;
            if (e.HAlign == HAlign.Center) ft.TextAlignment = TextAlignment.Center;
            else if (e.HAlign == HAlign.Right) ft.TextAlignment = TextAlignment.Right;
            else ft.TextAlignment = TextAlignment.Left;
            if (e.Underline) ft.SetTextDecorations(TextDecorations.Underline);

            double y;
            if (e.VAlign == VAlign.Middle) y = (h - ft.Height) / 2.0;
            else if (e.VAlign == VAlign.Bottom) y = h - pb - ft.Height;
            else y = pt;

            dc.DrawText(ft, new Point(pl, y));
        }
    }

    /// <summary>
    /// Read-only slide visual used by thumbnails and the slideshow.
    /// </summary>
    public class SlidePreview : Canvas
    {
        public SlidePreview()
        {
            ClipToBounds = true;
            IsHitTestVisible = false;
            SnapsToDevicePixels = false;
        }

        public void SetSlide(SlideModel slide, double width, double height)
        {
            Width = Math.Max(1, width);
            Height = Math.Max(1, height);
            Background = BrushUtil.GetBrush(string.IsNullOrEmpty(slide.Background) ? "#FFFFFF" : slide.Background);
            Children.Clear();
            for (int i = 0; i < slide.Elements.Count; i++)
            {
                ElementModel e = slide.Elements[i];
                ElementVisual v = new ElementVisual(e);
                Canvas.SetLeft(v, e.X);
                Canvas.SetTop(v, e.Y);
                Children.Add(v);
            }
        }
    }
}
