using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LightPPT
{
    /// <summary>
    /// Draws column, bar, line and pie charts directly with DrawingContext so the
    /// editor, thumbnails, slideshow and the exported PNG use the same renderer.
    /// </summary>
    public static class ChartRenderer
    {
        private static readonly string[] Palette = new string[]
        {
            "#2F6BFF", "#14B8A6", "#F59E0B", "#EF4444", "#8B5CF6", "#06B6D4", "#EC4899", "#84CC16"
        };
        private static readonly SolidColorBrush GridBrush = BrushUtil.GetBrush("#E8EDF5");
        private static readonly SolidColorBrush AxisBrush = BrushUtil.GetBrush("#B8C4D6");
        private static readonly SolidColorBrush LabelBrush = BrushUtil.GetBrush("#5B6B82");
        private static readonly SolidColorBrush TitleBrush = BrushUtil.GetBrush("#334155");
        private static readonly SolidColorBrush BorderBrush = BrushUtil.GetBrush("#E2E8F0");

        private class LegendEntry
        {
            public string Text;
            public SolidColorBrush Brush;
            public double TextWidth;
            public double Width;
        }

        private class ChartText
        {
            public FormattedText Format;
            public double Width;
            public double Height;
        }

        public static void Draw(DrawingContext dc, ElementModel e, double w, double h, double pixelsPerDip)
        {
            if (dc == null || e == null || w < 2 || h < 2) return;
            double radius = Math.Min(10, Math.Min(w, h) * 0.06);
            Pen borderPen = new Pen(BorderBrush, 1);
            borderPen.Freeze();
            dc.DrawRoundedRectangle(Brushes.White, borderPen, new Rect(0, 0, w, h), radius, radius);

            double pad = Math.Max(6, Math.Min(w, h) * 0.04);
            double baseFont = Math.Max(7, Math.Min(14, h * 0.038));
            double titleFont = baseFont * 1.38;
            Typeface regular = new Typeface(new FontFamily("Microsoft YaHei"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            Typeface bold = new Typeface(new FontFamily("Microsoft YaHei"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

            double titleHeight = 0;
            if (!string.IsNullOrEmpty(e.ChartTitle))
            {
                ChartText title = MakeText(e.ChartTitle, bold, titleFont, TitleBrush, pixelsPerDip);
                title.Format.MaxTextWidth = Math.Max(1, w - pad * 2);
                title.Format.MaxLineCount = 1;
                title.Format.Trimming = TextTrimming.CharacterEllipsis;
                title.Format.TextAlignment = TextAlignment.Center;
                title.Width = w - pad * 2;
                dc.DrawText(title.Format, new Point(pad, pad));
                titleHeight = title.Height + pad * 0.4;
            }
            double top = pad + titleHeight;

            List<string> categories = new List<string>();
            if (e.ChartCategories != null)
            {
                for (int i = 0; i < e.ChartCategories.Count; i++)
                    categories.Add(e.ChartCategories[i] ?? "");
            }

            List<ChartSeries> series = new List<ChartSeries>();
            if (e.ChartSeries != null)
            {
                for (int i = 0; i < e.ChartSeries.Count; i++)
                    if (e.ChartSeries[i] != null) series.Add(e.ChartSeries[i]);
            }

            if (categories.Count == 0 || series.Count == 0)
            {
                DrawEmptyHint(dc, "暂无图表数据", "在属性面板中点击“编辑图表数据”添加内容", w, h, regular, baseFont, pixelsPerDip);
                return;
            }

            // Legend (pie: category labels with percentages; other charts: series names when >1 series).
            List<LegendEntry> legend = new List<LegendEntry>();
            double[] pieValues = null;
            double pieTotal = 0;
            if (e.ChartType == ChartKind.Pie)
            {
                ChartSeries first = series[0];
                pieValues = ValuesOf(first, categories.Count);
                for (int i = 0; i < pieValues.Length; i++) if (pieValues[i] > 0) pieTotal += pieValues[i];
                for (int i = 0; i < categories.Count; i++)
                {
                    double pct = pieTotal > 0 ? Math.Max(0, pieValues[i]) / pieTotal * 100.0 : 0;
                    LegendEntry le = new LegendEntry();
                    le.Text = categories[i] + " " + pct.ToString("0.#", CultureInfo.InvariantCulture) + "%";
                    le.Brush = BrushUtil.GetBrush(Palette[i % Palette.Length]);
                    legend.Add(le);
                }
            }
            else if (series.Count > 1)
            {
                for (int i = 0; i < series.Count; i++)
                {
                    LegendEntry le = new LegendEntry();
                    le.Text = string.IsNullOrEmpty(series[i].Name) ? "系列" + (i + 1) : series[i].Name;
                    le.Brush = BrushUtil.GetBrush(Palette[i % Palette.Length]);
                    legend.Add(le);
                }
            }

            double legendFont = Math.Max(6.5, Math.Min(11, baseFont * 0.9));
            double legendRowHeight = legendFont * 1.75;
            double legendHeight = 0;
            if (legend.Count > 0)
            {
                List<List<LegendEntry>> legendRows = LayoutLegend(legend, w - pad * 2, legendFont, regular, pixelsPerDip);
                legendHeight = legendRows.Count * legendRowHeight;
                legendHeight = DrawLegend(dc, legendRows, pad, h - pad - legendHeight, w - pad * 2, legendFont, legendRowHeight, regular, pixelsPerDip);
            }
            double bottomLimit = h - pad - legendHeight;

            if (e.ChartType == ChartKind.Pie)
            {
                DrawPie(dc, pieValues, pieTotal, w, h, pad, top, bottomLimit, baseFont, regular, pixelsPerDip);
                return;
            }

            // Compute value range (include zero).
            double minValue = 0;
            double maxValue = 0;
            bool any = false;
            for (int s = 0; s < series.Count; s++)
            {
                double[] values = ValuesOf(series[s], categories.Count);
                for (int i = 0; i < values.Length; i++)
                {
                    if (!any) { minValue = maxValue = values[i]; any = true; }
                    else { minValue = Math.Min(minValue, values[i]); maxValue = Math.Max(maxValue, values[i]); }
                }
            }
            if (!any) { minValue = 0; maxValue = 1; }
            minValue = Math.Min(0, minValue);
            maxValue = Math.Max(0, maxValue);
            if (Math.Abs(maxValue - minValue) < 0.000001) maxValue = minValue + 1;
            double range = maxValue - minValue;
            double step = NiceNumber(range / 4.0, true);
            double axisMin = Math.Floor(minValue / step) * step;
            double axisMax = Math.Ceiling(maxValue / step) * step;
            if (axisMax - axisMin < step) axisMax = axisMin + step;
            int tickCount = (int)Math.Round((axisMax - axisMin) / step);
            if (tickCount < 1) tickCount = 1;
            if (tickCount > 12) tickCount = 12;

            double tickFont = Math.Max(6.5, Math.Min(10.5, baseFont * 0.9));
            double tickLabelHeight = tickFont * 1.55;
            double valueAxisTextWidth = 0;
            for (int i = 0; i <= tickCount; i++)
            {
                double v = axisMin + step * i;
                ChartText ct = MakeText(FormatAxisNumber(v), regular, tickFont, LabelBrush, pixelsPerDip);
                if (ct.Width > valueAxisTextWidth) valueAxisTextWidth = ct.Width;
            }

            if (e.ChartType == ChartKind.Column || e.ChartType == ChartKind.Line)
            {
                double plotLeft = pad + valueAxisTextWidth + baseFont * 0.7;
                double plotRight = w - pad - baseFont * 0.2;
                double plotTop = top + tickFont * 0.9;
                double plotBottom = bottomLimit - tickLabelHeight * 1.55;
                DrawValueAxes(dc, new Rect(plotLeft, plotTop, Math.Max(10, plotRight - plotLeft), Math.Max(10, plotBottom - plotTop)),
                    axisMin, axisMax, tickCount, step, tickFont, regular, pixelsPerDip, valueAxisTextWidth);
                Rect plot = new Rect(plotLeft, plotTop, Math.Max(10, plotRight - plotLeft), Math.Max(10, plotBottom - plotTop));
                double groupWidth = plot.Width / categories.Count;
                double yZero = MapY(0, plot, axisMin, axisMax);

                if (e.ChartType == ChartKind.Column)
                {
                    double inner = groupWidth * 0.68;
                    double barWidth = inner / series.Count;
                    for (int c = 0; c < categories.Count; c++)
                    {
                        for (int s = 0; s < series.Count; s++)
                        {
                            double[] values = ValuesOf(series[s], categories.Count);
                            double v = values[c];
                            double y = MapY(v, plot, axisMin, axisMax);
                            double x = plot.Left + c * groupWidth + (groupWidth - inner) / 2.0 + s * barWidth;
                            Rect bar = new Rect(x + 0.6, Math.Min(y, yZero), Math.Max(1, barWidth - 1.2), Math.Max(0.5, Math.Abs(y - yZero)));
                            dc.DrawRectangle(BrushUtil.GetBrush(Palette[s % Palette.Length]), null, bar);
                        }
                    }
                }
                else
                {
                    for (int s = 0; s < series.Count; s++)
                    {
                        double[] values = ValuesOf(series[s], categories.Count);
                        PointCollection points = new PointCollection();
                        for (int c = 0; c < categories.Count; c++)
                        {
                            double x = plot.Left + (c + 0.5) * groupWidth;
                            double y = MapY(values[c], plot, axisMin, axisMax);
                            points.Add(new Point(x, y));
                        }
                        if (points.Count >= 2)
                        {
                            Pen linePen = new Pen(BrushUtil.GetBrush(Palette[s % Palette.Length]), Math.Max(1.4, baseFont * 0.17));
                            linePen.LineJoin = PenLineJoin.Round;
                            StreamGeometry geo = new StreamGeometry();
                            using (StreamGeometryContext ctx = geo.Open())
                            {
                                ctx.BeginFigure(points[0], false, false);
                                for (int i = 1; i < points.Count; i++) ctx.LineTo(points[i], true, true);
                            }
                            geo.Freeze();
                            dc.DrawGeometry(null, linePen, geo);
                        }
                        double marker = Math.Max(2.2, baseFont * 0.24);
                        for (int i = 0; i < points.Count; i++)
                        {
                            dc.DrawEllipse(Brushes.White, new Pen(BrushUtil.GetBrush(Palette[s % Palette.Length]), Math.Max(1.2, baseFont * 0.14)), points[i], marker, marker);
                        }
                    }
                }

                DrawCategoryLabels(dc, categories, plot.Left, plot.Bottom + tickLabelHeight * 0.35, groupWidth, tickFont, regular, pixelsPerDip);
            }
            else // Bar
            {
                double maxCatWidth = 0;
                for (int i = 0; i < categories.Count; i++)
                {
                    ChartText ct = MakeText(categories[i], regular, tickFont, LabelBrush, pixelsPerDip);
                    if (ct.Width > maxCatWidth) maxCatWidth = ct.Width;
                }
                maxCatWidth = Math.Min(maxCatWidth, (w - pad * 2) * 0.28);
                double plotLeft = pad + maxCatWidth + baseFont * 0.7;
                double plotRight = w - pad - baseFont * 0.2;
                double plotTop = top + tickFont * 0.9;
                double plotBottom = bottomLimit - tickLabelHeight * 1.65;
                Rect plot = new Rect(plotLeft, plotTop, Math.Max(10, plotRight - plotLeft), Math.Max(10, plotBottom - plotTop));
                DrawCategoryAxisForBar(dc, categories, maxCatWidth, plot, tickFont, regular, pixelsPerDip);
                DrawValueAxisForBar(dc, plot, axisMin, axisMax, tickCount, step, tickFont, regular, pixelsPerDip, tickLabelHeight);

                double groupHeight = plot.Height / categories.Count;
                double inner = groupHeight * 0.68;
                double barHeight = inner / series.Count;
                double xZero = MapX(0, plot, axisMin, axisMax);
                for (int c = 0; c < categories.Count; c++)
                {
                    for (int s = 0; s < series.Count; s++)
                    {
                        double[] values = ValuesOf(series[s], categories.Count);
                        double v = values[c];
                        double x = MapX(v, plot, axisMin, axisMax);
                        double y = plot.Top + c * groupHeight + (groupHeight - inner) / 2.0 + s * barHeight;
                        Rect bar = new Rect(Math.Min(x, xZero), y + 0.6, Math.Max(0.5, Math.Abs(x - xZero)), Math.Max(1, barHeight - 1.2));
                        dc.DrawRectangle(BrushUtil.GetBrush(Palette[s % Palette.Length]), null, bar);
                    }
                }
            }
        }

        private static void DrawValueAxes(DrawingContext dc, Rect plot, double axisMin, double axisMax, int ticks,
            double step, double tickFont, Typeface regular, double ppd, double labelWidth)
        {
            for (int i = 0; i <= ticks; i++)
            {
                double v = axisMin + step * i;
                double y = MapY(v, plot, axisMin, axisMax);
                Pen gridPen = new Pen(GridBrush, 1);
                dc.DrawLine(gridPen, new Point(plot.Left, y), new Point(plot.Right, y));
                ChartText ct = MakeText(FormatAxisNumber(v), regular, tickFont, LabelBrush, ppd);
                ct.Format.TextAlignment = TextAlignment.Right;
                dc.DrawText(ct.Format, new Point(plot.Left - labelWidth - 5, y - ct.Height / 2.0));
            }
            Pen axisPen = new Pen(AxisBrush, 1.2);
            dc.DrawLine(axisPen, new Point(plot.Left, plot.Top), new Point(plot.Left, plot.Bottom));
            dc.DrawLine(axisPen, new Point(plot.Left, plot.Bottom), new Point(plot.Right, plot.Bottom));
            if (axisMin < 0 && axisMax > 0)
            {
                double yZero = MapY(0, plot, axisMin, axisMax);
                Pen zeroPen = new Pen(AxisBrush, 1.4);
                dc.DrawLine(zeroPen, new Point(plot.Left, yZero), new Point(plot.Right, yZero));
            }
        }

        private static void DrawCategoryAxisForBar(DrawingContext dc, List<string> categories, double maxCatWidth, Rect plot,
            double tickFont, Typeface regular, double ppd)
        {
            for (int c = 0; c < categories.Count; c++)
            {
                double y = plot.Top + (c + 0.5) * plot.Height / categories.Count;
                ChartText ct = MakeText(categories[c], regular, tickFont, LabelBrush, ppd);
                ct.Format.MaxTextWidth = Math.Max(10, maxCatWidth);
                ct.Format.MaxLineCount = 1;
                ct.Format.Trimming = TextTrimming.CharacterEllipsis;
                ct.Format.TextAlignment = TextAlignment.Right;
                dc.DrawText(ct.Format, new Point(plot.Left - maxCatWidth - 6, y - ct.Height / 2.0));
            }
            Pen axisPen = new Pen(AxisBrush, 1.2);
            dc.DrawLine(axisPen, new Point(plot.Left, plot.Top), new Point(plot.Left, plot.Bottom));
        }

        private static void DrawValueAxisForBar(DrawingContext dc, Rect plot, double axisMin, double axisMax, int ticks,
            double step, double tickFont, Typeface regular, double ppd, double labelHeight)
        {
            for (int i = 0; i <= ticks; i++)
            {
                double v = axisMin + step * i;
                double x = MapX(v, plot, axisMin, axisMax);
                Pen gridPen = new Pen(GridBrush, 1);
                dc.DrawLine(gridPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
                ChartText ct = MakeText(FormatAxisNumber(v), regular, tickFont, LabelBrush, ppd);
                ct.Format.TextAlignment = TextAlignment.Center;
                dc.DrawText(ct.Format, new Point(x - ct.Width / 2.0, plot.Bottom + labelHeight * 0.12));
            }
            Pen axisPen = new Pen(AxisBrush, 1.2);
            dc.DrawLine(axisPen, new Point(plot.Left, plot.Bottom), new Point(plot.Right, plot.Bottom));
        }

        private static void DrawCategoryLabels(DrawingContext dc, List<string> categories, double left, double y, double groupWidth,
            double tickFont, Typeface regular, double ppd)
        {
            double labelWidth = groupWidth * 0.94;
            if (labelWidth < 8) return;
            ChartText sample = MakeText("测", regular, tickFont, LabelBrush, ppd);
            double needed = sample.Width * 3.2;
            int step = Math.Max(1, (int)Math.Ceiling(needed / Math.Max(1, labelWidth)));
            for (int c = 0; c < categories.Count; c += step)
            {
                ChartText ct = MakeText(categories[c], regular, tickFont, LabelBrush, ppd);
                ct.Format.MaxTextWidth = Math.Max(5, labelWidth);
                ct.Format.MaxLineCount = 1;
                ct.Format.Trimming = TextTrimming.CharacterEllipsis;
                ct.Format.TextAlignment = TextAlignment.Center;
                dc.DrawText(ct.Format, new Point(left + c * groupWidth + (groupWidth - labelWidth) / 2.0, y));
            }
        }

        private static void DrawPie(DrawingContext dc, double[] values, double total, double w, double h, double pad,
            double top, double bottom, double baseFont, Typeface regular, double ppd)
        {
            if (values == null || total <= 0)
            {
                DrawEmptyHint(dc, "暂无图表数据", "饼图至少需要一个正数数据", w, h, regular, baseFont, ppd);
                return;
            }
            double areaHeight = Math.Max(10, bottom - top);
            double radius = Math.Min((w - pad * 2) * 0.34, areaHeight * 0.44);
            if (radius < 4) return;
            Point center = new Point(w * 0.5, top + areaHeight * 0.5);
            double startAngle = -90.0;
            for (int i = 0; i < values.Length; i++)
            {
                double v = Math.Max(0, values[i]);
                if (v <= 0 || total <= 0) continue;
                double sweep = v / total * 360.0;
                if (i == values.Length - 1) sweep = Math.Max(0, 360.0 - (startAngle + 90.0));
                if (sweep <= 0.01) { startAngle += sweep; continue; }
                Geometry geo;
                if (sweep >= 359.99)
                {
                    geo = new EllipseGeometry(center, radius, radius);
                }
                else
                {
                    geo = CreateWedge(center, radius, startAngle, sweep);
                }
                Pen slicePen = new Pen(Brushes.White, Math.Max(0.8, baseFont * 0.07));
                dc.DrawGeometry(BrushUtil.GetBrush(Palette[i % Palette.Length]), slicePen, geo);
                if (sweep >= 22)
                {
                    double mid = (startAngle + sweep / 2.0) * Math.PI / 180.0;
                    double pct = v / total * 100.0;
                    string label = pct >= 10 ? Math.Round(pct).ToString(CultureInfo.InvariantCulture) + "%" : pct.ToString("0.#", CultureInfo.InvariantCulture) + "%";
                    FormattedText ft = new FormattedText(label, CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight,
                        new Typeface(new FontFamily("Microsoft YaHei"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                        Math.Max(7, baseFont * 0.92), Brushes.White, ppd);
                    Point lp = new Point(center.X + radius * 0.62 * Math.Cos(mid), center.Y + radius * 0.62 * Math.Sin(mid));
                    dc.DrawText(ft, new Point(lp.X - ft.Width / 2.0, lp.Y - ft.Height / 2.0));
                }
                startAngle += sweep;
            }
        }

        private static Geometry CreateWedge(Point center, double radius, double startDeg, double sweepDeg)
        {
            double a1 = startDeg * Math.PI / 180.0;
            double a2 = (startDeg + sweepDeg) * Math.PI / 180.0;
            Point p1 = new Point(center.X + radius * Math.Cos(a1), center.Y + radius * Math.Sin(a1));
            Point p2 = new Point(center.X + radius * Math.Cos(a2), center.Y + radius * Math.Sin(a2));
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                ctx.BeginFigure(center, true, true);
                ctx.LineTo(p1, true, true);
                ctx.ArcTo(p2, new Size(radius, radius), 0, sweepDeg > 180, SweepDirection.Clockwise, true, false);
                ctx.LineTo(center, true, false);
            }
            geo.Freeze();
            return geo;
        }

        private static void DrawEmptyHint(DrawingContext dc, string title, string message, double w, double h,
            Typeface regular, double baseFont, double ppd)
        {
            double centerY = h * 0.46;
            FormattedText ft1 = MakeText(title, new Typeface(new FontFamily("Microsoft YaHei"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                Math.Max(9, baseFont * 1.15), LabelBrush, ppd).Format;
            ft1.TextAlignment = TextAlignment.Center;
            dc.DrawText(ft1, new Point(10, centerY - ft1.Height));
            FormattedText ft2 = MakeText(message, regular, Math.Max(7, baseFont * 0.9), LabelBrush, ppd).Format;
            ft2.MaxTextWidth = Math.Max(20, w - 20);
            ft2.TextAlignment = TextAlignment.Center;
            dc.DrawText(ft2, new Point(10, centerY + 2));
        }

        private static double[] ValuesOf(ChartSeries series, int count)
        {
            double[] values = new double[count];
            if (series != null && series.Values != null)
            {
                for (int i = 0; i < count && i < series.Values.Count; i++) values[i] = series.Values[i];
            }
            return values;
        }

        private static double MapY(double value, Rect plot, double min, double max)
        {
            double range = max - min;
            if (range <= 0.000001) range = 1;
            return plot.Bottom - (value - min) / range * plot.Height;
        }

        private static double MapX(double value, Rect plot, double min, double max)
        {
            double range = max - min;
            if (range <= 0.000001) range = 1;
            return plot.Left + (value - min) / range * plot.Width;
        }

        private static ChartText MakeText(string text, Typeface typeface, double fontSize, Brush brush, double ppd)
        {
            FormattedText ft = new FormattedText(text ?? "", CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight,
                typeface, Math.Max(1, fontSize), brush, ppd);
            ChartText ct = new ChartText();
            ct.Format = ft;
            ct.Width = ft.Width;
            ct.Height = ft.Height;
            return ct;
        }

        private static string FormatAxisNumber(double value)
        {
            if (Math.Abs(value) < 0.000001) return "0";
            return value.ToString("0.#", CultureInfo.InvariantCulture);
        }

        private static double NiceNumber(double range, bool round)
        {
            if (range <= 0) return 1;
            double exponent = Math.Floor(Math.Log10(range));
            double fraction = range / Math.Pow(10, exponent);
            double niceFraction;
            if (round)
            {
                if (fraction < 1.5) niceFraction = 1;
                else if (fraction < 3) niceFraction = 2;
                else if (fraction < 7) niceFraction = 5;
                else niceFraction = 10;
            }
            else
            {
                if (fraction <= 1) niceFraction = 1;
                else if (fraction <= 2) niceFraction = 2;
                else if (fraction <= 5) niceFraction = 5;
                else niceFraction = 10;
            }
            return niceFraction * Math.Pow(10, exponent);
        }

        private static List<List<LegendEntry>> LayoutLegend(List<LegendEntry> entries, double maxWidth, double fontSize,
            Typeface regular, double ppd)
        {
            List<List<LegendEntry>> rows = new List<List<LegendEntry>>();
            List<LegendEntry> current = new List<LegendEntry>();
            double currentWidth = 0;
            double swatch = fontSize * 0.8;
            double gap = fontSize * 0.4;
            double entryGap = fontSize * 1.1;
            for (int i = 0; i < entries.Count; i++)
            {
                LegendEntry le = entries[i];
                ChartText ct = MakeText(le.Text, regular, fontSize, LabelBrush, ppd);
                if (ct.Width > Math.Max(20, maxWidth - swatch - gap * 2))
                {
                    ct.Format.MaxTextWidth = Math.Max(20, maxWidth - swatch - gap * 2);
                    ct.Format.MaxLineCount = 1;
                    ct.Format.Trimming = TextTrimming.CharacterEllipsis;
                    ct.Width = Math.Max(20, maxWidth - swatch - gap * 2);
                }
                le.TextWidth = ct.Width;
                le.Width = swatch + gap + ct.Width + entryGap;
                if (currentWidth + le.Width > maxWidth && current.Count > 0)
                {
                    rows.Add(current);
                    current = new List<LegendEntry>();
                    currentWidth = 0;
                }
                current.Add(le);
                currentWidth += le.Width;
            }
            if (current.Count > 0) rows.Add(current);
            return rows;
        }

        private static double DrawLegend(DrawingContext dc, List<List<LegendEntry>> rows, double x, double y, double maxWidth,
            double fontSize, double rowHeight, Typeface regular, double ppd)
        {
            double swatch = fontSize * 0.8;
            double gap = fontSize * 0.4;
            for (int r = 0; r < rows.Count; r++)
            {
                double cx = x;
                double cy = y + r * rowHeight;
                for (int i = 0; i < rows[r].Count; i++)
                {
                    LegendEntry le = rows[r][i];
                    double sh = fontSize * 0.8;
                    dc.DrawRoundedRectangle(le.Brush, null, new Rect(cx, cy + (rowHeight - sh) / 2.0, swatch, sh), 2, 2);
                    ChartText ct = MakeText(le.Text, regular, fontSize, LabelBrush, ppd);
                    if (ct.Width > Math.Max(20, le.TextWidth))
                    {
                        ct.Format.MaxTextWidth = Math.Max(20, le.TextWidth);
                        ct.Format.MaxLineCount = 1;
                        ct.Format.Trimming = TextTrimming.CharacterEllipsis;
                    }
                    dc.DrawText(ct.Format, new Point(cx + swatch + gap, cy + (rowHeight - ct.Height) / 2.0));
                    cx += le.Width;
                }
            }
            return rows.Count * rowHeight;
        }

        /// <summary>
        /// Render a chart element to PNG bytes for embedding as a picture in PPTX.
        /// </summary>
        public static byte[] RenderToPng(ElementModel e)
        {
            double scale = 2.0;
            int pw = Math.Max(200, Math.Min(1600, (int)Math.Round(e.W * scale)));
            int ph = Math.Max(120, Math.Min(1200, (int)Math.Round(e.H * scale)));
            return PngRender.Render(pw, ph, delegate(DrawingContext dc)
            {
                Draw(dc, e, pw, ph, 1.0);
            });
        }
    }
}
