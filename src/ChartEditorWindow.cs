using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LightPPT
{
    /// <summary>
    /// Small CSV-style chart data editor. The first row contains series names and
    /// the first column contains category names.
    /// </summary>
    public class ChartEditorWindow : Window
    {
        private ComboBox _typeBox;
        private TextBox _titleBox;
        private TextBox _dataBox;
        private TextBlock _errorText;
        private static readonly string[] TypeNames = new string[] { "柱状图", "条形图", "折线图", "饼图" };

        public ChartKind ResultType { get; private set; }
        public string ResultTitle { get; private set; }
        public List<string> ResultCategories { get; private set; }
        public List<ChartSeries> ResultSeries { get; private set; }

        public ChartEditorWindow(ElementModel source)
        {
            if (source == null) source = new ElementModel();
            Title = "编辑图表数据";
            Width = 640;
            Height = 700;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Background = BrushUtil.GetBrush("#F3F5F9");
            FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
            FontSize = 12.5;
            UseLayoutRounding = true;

            Border card = new Border();
            card.Background = Brushes.White;
            card.CornerRadius = new CornerRadius(12);
            card.Padding = new Thickness(18, 14, 18, 14);
            card.Effect = Ui.CreateShadow(0.14, 16, 4);

            StackPanel stack = new StackPanel();
            TextBlock heading = new TextBlock();
            heading.Text = "图表数据";
            heading.FontSize = 17;
            heading.FontWeight = FontWeights.Bold;
            heading.Foreground = Ui.TextPrimary;
            stack.Children.Add(heading);

            TextBlock intro = new TextBlock();
            intro.Text = "第一行写系列名称，第一列写类别；数值列用 Tab 或逗号分隔。";
            intro.FontSize = 11.5;
            intro.Foreground = Ui.TextSecondary;
            intro.Margin = new Thickness(0, 3, 0, 10);
            stack.Children.Add(intro);

            Grid typeRow = new Grid();
            typeRow.Margin = new Thickness(0, 0, 0, 8);
            typeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });
            typeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            TextBlock typeLabel = new TextBlock();
            typeLabel.Text = "类型";
            typeLabel.VerticalAlignment = VerticalAlignment.Center;
            typeLabel.Foreground = BrushUtil.GetBrush("#52627A");
            Grid.SetColumn(typeLabel, 0);
            typeRow.Children.Add(typeLabel);
            _typeBox = new ComboBox();
            _typeBox.Style = Ui.ComboBoxStyle;
            _typeBox.ItemsSource = TypeNames;
            _typeBox.SelectedIndex = (int)source.ChartType;
            if (_typeBox.SelectedIndex < 0) _typeBox.SelectedIndex = 0;
            _typeBox.HorizontalAlignment = HorizontalAlignment.Left;
            _typeBox.Width = 180;
            Grid.SetColumn(_typeBox, 1);
            typeRow.Children.Add(_typeBox);
            stack.Children.Add(typeRow);

            Grid titleRow = new Grid();
            titleRow.Margin = new Thickness(0, 0, 0, 8);
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            TextBlock titleLabel = new TextBlock();
            titleLabel.Text = "标题";
            titleLabel.VerticalAlignment = VerticalAlignment.Center;
            titleLabel.Foreground = BrushUtil.GetBrush("#52627A");
            Grid.SetColumn(titleLabel, 0);
            titleRow.Children.Add(titleLabel);
            _titleBox = new TextBox();
            _titleBox.Style = Ui.TextBoxStyle;
            _titleBox.Height = 30;
            _titleBox.VerticalContentAlignment = VerticalAlignment.Center;
            _titleBox.Text = source.ChartTitle ?? "";
            Grid.SetColumn(_titleBox, 1);
            titleRow.Children.Add(_titleBox);
            stack.Children.Add(titleRow);

            TextBlock dataLabel = new TextBlock();
            dataLabel.Text = "数据";
            dataLabel.Foreground = BrushUtil.GetBrush("#52627A");
            dataLabel.Margin = new Thickness(0, 4, 0, 4);
            stack.Children.Add(dataLabel);

            _dataBox = new TextBox();
            _dataBox.Style = Ui.TextBoxStyle;
            _dataBox.Height = 260;
            _dataBox.AcceptsReturn = true;
            _dataBox.AcceptsTab = true;
            _dataBox.TextWrapping = TextWrapping.NoWrap;
            _dataBox.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            _dataBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _dataBox.VerticalContentAlignment = VerticalAlignment.Top;
            _dataBox.Padding = new Thickness(9, 7, 9, 7);
            _dataBox.FontFamily = new FontFamily("Consolas, Microsoft YaHei");
            _dataBox.FontSize = 12.5;
            _dataBox.Text = BuildDataText(source);
            stack.Children.Add(_dataBox);

            TextBlock hint = new TextBlock();
            hint.Text = "示例：\r\n类别\t收入\t成本\r\nQ1\t640\t420\r\nQ2\t705\t460";
            hint.FontSize = 11;
            hint.Foreground = BrushUtil.GetBrush("#94A3B8");
            hint.Margin = new Thickness(0, 5, 0, 0);
            stack.Children.Add(hint);

            _errorText = new TextBlock();
            _errorText.Foreground = BrushUtil.GetBrush("#DC2626");
            _errorText.FontSize = 11.5;
            _errorText.Margin = new Thickness(0, 4, 0, 0);
            _errorText.TextWrapping = TextWrapping.Wrap;
            stack.Children.Add(_errorText);

            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            buttons.Margin = new Thickness(0, 10, 0, 0);
            Button cancel = new Button();
            cancel.Content = "取消";
            cancel.Style = Ui.SecondaryButtonStyle;
            cancel.Width = 86;
            cancel.Height = 32;
            cancel.Margin = new Thickness(0, 0, 8, 0);
            cancel.Click += delegate { DialogResult = false; };
            buttons.Children.Add(cancel);
            Button ok = new Button();
            ok.Content = "确定";
            ok.Style = Ui.PrimaryButtonStyle;
            ok.Foreground = Brushes.White;
            ok.Width = 86;
            ok.Height = 32;
            ok.Click += OnOkClick;
            buttons.Children.Add(ok);
            stack.Children.Add(buttons);

            card.Child = stack;
            Border outer = new Border();
            outer.Padding = new Thickness(18);
            outer.Child = card;
            Content = outer;

            Loaded += delegate { _titleBox.Focus(); _titleBox.SelectAll(); };
        }

        private static string BuildDataText(ElementModel source)
        {
            List<string> categories = source.ChartCategories ?? new List<string>();
            List<ChartSeries> series = source.ChartSeries ?? new List<ChartSeries>();
            if (categories.Count == 0 || series.Count == 0)
            {
                return "类别\t系列1\r\n类别1\t30\r\n类别2\t50\r\n类别3\t80";
            }
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append("类别");
            for (int s = 0; s < series.Count; s++) sb.Append('\t').Append(CleanCell(series[s].Name));
            sb.AppendLine();
            for (int c = 0; c < categories.Count; c++)
            {
                sb.Append(CleanCell(categories[c]));
                for (int s = 0; s < series.Count; s++)
                {
                    double v = 0;
                    if (series[s].Values != null && c < series[s].Values.Count) v = series[s].Values[c];
                    sb.Append('\t').Append(v.ToString("0.###", CultureInfo.InvariantCulture));
                }
                sb.AppendLine();
            }
            return sb.ToString();
        }

        private static string CleanCell(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value.Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
        }

        private void OnOkClick(object sender, RoutedEventArgs e)
        {
            List<string> categories;
            List<ChartSeries> series;
            string error;
            if (!TryParseChartData(_dataBox.Text, out categories, out series, out error))
            {
                _errorText.Text = error;
                return;
            }
            ResultType = (ChartKind)Math.Max(0, Math.Min(3, _typeBox.SelectedIndex));
            ResultTitle = (_titleBox.Text ?? "").Trim();
            ResultCategories = categories;
            ResultSeries = series;
            DialogResult = true;
        }

        public static bool TryParseChartData(string text, out List<string> categories, out List<ChartSeries> series, out string error)
        {
            categories = new List<string>();
            series = new List<ChartSeries>();
            error = "";
            if (string.IsNullOrEmpty(text))
            {
                error = "请输入图表数据。";
                return false;
            }
            string[] rawLines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            List<string[]> rows = new List<string[]>();
            for (int i = 0; i < rawLines.Length; i++)
            {
                string line = rawLines[i].TrimEnd();
                if (line.Trim().Length == 0) continue;
                rows.Add(SplitCells(line));
            }
            if (rows.Count < 2)
            {
                error = "至少需要一行表头和一行数据。";
                return false;
            }
            string[] header = rows[0];
            if (header.Length < 2)
            {
                error = "表头至少需要包含一个类别列和一个数据系列列。";
                return false;
            }
            int seriesCount = header.Length - 1;
            List<string> names = new List<string>();
            for (int s = 0; s < seriesCount; s++)
            {
                string name = (s + 1 < header.Length && header[s + 1] != null) ? header[s + 1].Trim() : "";
                if (name.Length == 0) name = "系列" + (s + 1).ToString(CultureInfo.InvariantCulture);
                names.Add(name);
            }
            for (int r = 1; r < rows.Count; r++)
            {
                string[] cells = rows[r];
                string cat = cells.Length > 0 ? cells[0].Trim() : "";
                if (cat.Length == 0) cat = "类别" + r.ToString(CultureInfo.InvariantCulture);
                categories.Add(cat);
                for (int s = 0; s < seriesCount; s++)
                {
                    string raw = (s + 1 < cells.Length) ? cells[s + 1].Trim() : "";
                    double v = 0;
                    if (raw.Length > 0)
                    {
                        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out v) &&
                            !double.TryParse(raw, NumberStyles.Float, CultureInfo.CurrentCulture, out v))
                        {
                            error = string.Format("第 {0} 行的第 {1} 个数据“{2}”不是有效数字。", r + 1, s + 1, raw);
                            return false;
                        }
                    }
                    if (series.Count <= s)
                    {
                        ChartSeries cs = new ChartSeries();
                        cs.Name = names[s];
                        series.Add(cs);
                    }
                    series[s].Values.Add(v);
                }
            }
            if (categories.Count == 0)
            {
                error = "至少需要一行数据。";
                return false;
            }
            // Series rows are created lazily; ensure every series has all values.
            for (int s = 0; s < seriesCount; s++)
            {
                if (series.Count <= s)
                {
                    ChartSeries cs = new ChartSeries();
                    cs.Name = names[s];
                    series.Add(cs);
                }
                while (series[s].Values.Count < categories.Count) series[s].Values.Add(0);
            }
            return true;
        }

        private static string[] SplitCells(string line)
        {
            char sep = '\t';
            if (line.IndexOf('\t') < 0)
            {
                if (line.IndexOf(',') >= 0) sep = ',';
                else if (line.IndexOf(';') >= 0) sep = ';';
                else if (line.IndexOf('，') >= 0) sep = '，';
            }
            string[] parts = line.Split(new char[] { sep });
            for (int i = 0; i < parts.Length; i++) parts[i] = parts[i].Trim();
            return parts;
        }
    }
}
