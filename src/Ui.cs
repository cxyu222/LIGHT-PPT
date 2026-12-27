using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Drawing = System.Drawing;

namespace LightPPT
{
    /// <summary>
    /// Shared styles, vector icons and the color picker button.
    /// </summary>
    public static class Ui
    {
        public const string AccentHex = "#2F6BFF";
        public static readonly SolidColorBrush Accent = BrushUtil.GetBrush(AccentHex);
        public static readonly SolidColorBrush TextPrimary = BrushUtil.GetBrush("#1F2937");
        public static readonly SolidColorBrush TextSecondary = BrushUtil.GetBrush("#64748B");
        public static readonly SolidColorBrush PanelBorder = BrushUtil.GetBrush("#DCE3EE");
        public static readonly SolidColorBrush PanelBackground = BrushUtil.GetBrush("#FFFFFF");
        public static readonly SolidColorBrush SoftBackground = BrushUtil.GetBrush("#F6F8FC");

        public static readonly Style PrimaryButtonStyle = CreateButtonStyle(
            "#2F6BFF", "#1F5CE8", "#184FD0", "#2F6BFF", "#FFFFFF", 8);
        public static readonly Style SecondaryButtonStyle = CreateButtonStyle(
            "#FFFFFF", "#F3F6FB", "#E8EEF8", "#DCE3EE", "#1F2937", 8);
        public static readonly Style GhostButtonStyle = CreateButtonStyle(
            "#00FFFFFF", "#EEF3FB", "#E3EBF7", "#00FFFFFF", "#334155", 8);
        public static readonly Style SoftButtonStyle = CreateButtonStyle(
            "#EAF1FF", "#DDE9FF", "#CFDFFF", "#C6D8FF", "#1D4ED8", 8);
        public static readonly Style ToolToggleStyle = CreateToggleStyle();
        public static readonly Style TextBoxStyle = CreateTextBoxStyle();
        public static readonly Style ComboBoxStyle = CreateComboBoxStyle();
        public static readonly DropShadowEffect PanelShadow = CreateShadow(0.16, 12, 4);

        private static readonly string[] Palette = new string[]
        {
            "#FFFFFF", "#F8FAFC", "#F1F5F9", "#E2E8F0", "#CBD5E1", "#94A3B8", "#64748B", "#475569", "#334155", "#0F172A",
            "#EFF6FF", "#DBEAFE", "#BFDBFE", "#93C5FD", "#60A5FA", "#3B82F6", "#2563EB", "#1D4ED8", "#1E40AF", "#172554",
            "#ECFDF5", "#D1FAE5", "#A7F3D0", "#6EE7B7", "#34D399", "#10B981", "#059669", "#047857", "#065F46", "#064E3B",
            "#FFF7ED", "#FFEDD5", "#FED7AA", "#FDBA74", "#FB923C", "#F97316", "#EA580C", "#C2410C", "#9A3412", "#7C2D12",
            "#FEF2F2", "#FEE2E2", "#FECACA", "#FCA5A5", "#F87171", "#EF4444", "#DC2626", "#B91C1C", "#991B1B", "#7F1D1D",
            "#F5F3FF", "#EDE9FE", "#DDD6FE", "#C4B5FD", "#A78BFA", "#8B5CF6", "#7C3AED", "#6D28D9", "#5B21B6", "#4C1D95",
            "#ECFEFF", "#CFFAFE", "#A5F3FC", "#67E8F9", "#22D3EE", "#06B6D4", "#0891B2", "#0E7490", "#155E75", "#164E63",
            "#FDF2F8", "#FCE7F3", "#FBCFE8", "#F9A8D4", "#F472B6", "#EC4899", "#DB2777", "#BE185D", "#9D174D", "#831843"
        };

        public static DropShadowEffect CreateShadow(double opacity, double blur, double depth)
        {
            DropShadowEffect fx = new DropShadowEffect();
            fx.Color = (Color)ColorConverter.ConvertFromString("#1E293B");
            fx.Opacity = opacity;
            fx.BlurRadius = blur;
            fx.ShadowDepth = depth;
            fx.Direction = 270;
            return fx;
        }

        private static ControlTemplate CreateButtonTemplate(Type targetType, double cornerRadius)
        {
            ControlTemplate template = new ControlTemplate(targetType);
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "border";
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(cornerRadius));
            border.SetValue(UIElement.SnapsToDevicePixelsProperty, true);

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(ContentControl.ContentProperty));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
            cp.SetValue(TextElement.ForegroundProperty, new TemplateBindingExtension(Control.ForegroundProperty));
            cp.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            border.AppendChild(cp);
            template.VisualTree = border;
            return template;
        }

        private static Style CreateButtonStyle(string background, string hover, string pressed, string border,
            string foreground, double radius)
        {
            Style style = new Style(typeof(Button));
            style.Setters.Add(new Setter(Control.BackgroundProperty, BrushUtil.GetBrush(background)));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, BrushUtil.GetBrush(border)));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.ForegroundProperty, BrushUtil.GetBrush(foreground)));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 12.5));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 4, 10, 4)));
            style.Setters.Add(new Setter(Control.CursorProperty, Cursors.Hand));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Center));
            style.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
            style.Setters.Add(new Setter(Control.FocusVisualStyleProperty, null));
            style.Setters.Add(new Setter(Control.TemplateProperty, CreateButtonTemplate(typeof(Button), radius)));
            style.Setters.Add(new Setter(UIElement.SnapsToDevicePixelsProperty, true));

            Trigger hoverTrigger = new Trigger();
            hoverTrigger.Property = UIElement.IsMouseOverProperty;
            hoverTrigger.Value = true;
            hoverTrigger.Setters.Add(new Setter(Control.BackgroundProperty, BrushUtil.GetBrush(hover)));
            style.Triggers.Add(hoverTrigger);

            Trigger pressedTrigger = new Trigger();
            pressedTrigger.Property = ButtonBase.IsPressedProperty;
            pressedTrigger.Value = true;
            pressedTrigger.Setters.Add(new Setter(Control.BackgroundProperty, BrushUtil.GetBrush(pressed)));
            style.Triggers.Add(pressedTrigger);

            Trigger disabledTrigger = new Trigger();
            disabledTrigger.Property = UIElement.IsEnabledProperty;
            disabledTrigger.Value = false;
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.42));
            style.Triggers.Add(disabledTrigger);

            style.Seal();
            return style;
        }

        private static Style CreateToggleStyle()
        {
            Style style = new Style(typeof(ToggleButton));
            style.Setters.Add(new Setter(Control.BackgroundProperty, BrushUtil.GetBrush("#00FFFFFF")));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, BrushUtil.GetBrush("#00FFFFFF")));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.ForegroundProperty, BrushUtil.GetBrush("#334155")));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 12.5));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 4, 8, 4)));
            style.Setters.Add(new Setter(Control.CursorProperty, Cursors.Hand));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Center));
            style.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
            style.Setters.Add(new Setter(Control.FocusVisualStyleProperty, null));
            style.Setters.Add(new Setter(Control.TemplateProperty, CreateButtonTemplate(typeof(ToggleButton), 8)));
            style.Setters.Add(new Setter(UIElement.SnapsToDevicePixelsProperty, true));

            Trigger hoverTrigger = new Trigger();
            hoverTrigger.Property = UIElement.IsMouseOverProperty;
            hoverTrigger.Value = true;
            hoverTrigger.Setters.Add(new Setter(Control.BackgroundProperty, BrushUtil.GetBrush("#EEF3FB")));
            style.Triggers.Add(hoverTrigger);

            Trigger checkedTrigger = new Trigger();
            checkedTrigger.Property = ToggleButton.IsCheckedProperty;
            checkedTrigger.Value = true;
            checkedTrigger.Setters.Add(new Setter(Control.BackgroundProperty, BrushUtil.GetBrush("#E8F1FF")));
            checkedTrigger.Setters.Add(new Setter(Control.BorderBrushProperty, BrushUtil.GetBrush("#BCD1FF")));
            checkedTrigger.Setters.Add(new Setter(Control.ForegroundProperty, BrushUtil.GetBrush("#1D4ED8")));
            style.Triggers.Add(checkedTrigger);

            Trigger pressedTrigger = new Trigger();
            pressedTrigger.Property = ButtonBase.IsPressedProperty;
            pressedTrigger.Value = true;
            pressedTrigger.Setters.Add(new Setter(Control.BackgroundProperty, BrushUtil.GetBrush("#DCE9FF")));
            style.Triggers.Add(pressedTrigger);

            Trigger disabledTrigger = new Trigger();
            disabledTrigger.Property = UIElement.IsEnabledProperty;
            disabledTrigger.Value = false;
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.42));
            style.Triggers.Add(disabledTrigger);

            style.Seal();
            return style;
        }

        private static Style CreateTextBoxStyle()
        {
            Style style = new Style(typeof(TextBox));
            style.Setters.Add(new Setter(Control.BackgroundProperty, BrushUtil.GetBrush("#FFFFFF")));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, BrushUtil.GetBrush("#DCE3EE")));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.ForegroundProperty, BrushUtil.GetBrush("#1F2937")));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 12.5));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 4, 8, 4)));
            style.Setters.Add(new Setter(TextBoxBase.CaretBrushProperty, Accent));
            style.Setters.Add(new Setter(TextBoxBase.SelectionBrushProperty, BrushUtil.GetBrush("#BBD1FF")));
            style.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));

            ControlTemplate template = new ControlTemplate(typeof(TextBox));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "border";
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            border.SetValue(UIElement.SnapsToDevicePixelsProperty, true);

            FrameworkElementFactory sv = new FrameworkElementFactory(typeof(ScrollViewer));
            sv.Name = "PART_ContentHost";
            sv.SetValue(ScrollViewer.FocusableProperty, false);
            sv.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty,
                new TemplateBindingExtension(TextBoxBase.HorizontalScrollBarVisibilityProperty));
            sv.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty,
                new TemplateBindingExtension(TextBoxBase.VerticalScrollBarVisibilityProperty));
            border.AppendChild(sv);
            template.VisualTree = border;
            style.Setters.Add(new Setter(Control.TemplateProperty, template));

            Trigger focusTrigger = new Trigger();
            focusTrigger.Property = UIElement.IsKeyboardFocusWithinProperty;
            focusTrigger.Value = true;
            focusTrigger.Setters.Add(new Setter(Control.BorderBrushProperty, Accent));
            style.Triggers.Add(focusTrigger);

            Trigger disabledTrigger = new Trigger();
            disabledTrigger.Property = UIElement.IsEnabledProperty;
            disabledTrigger.Value = false;
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5));
            style.Triggers.Add(disabledTrigger);

            style.Seal();
            return style;
        }

        private static Style CreateComboBoxStyle()
        {
            Style style = new Style(typeof(ComboBox));
            style.Setters.Add(new Setter(Control.BackgroundProperty, BrushUtil.GetBrush("#FFFFFF")));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, BrushUtil.GetBrush("#DCE3EE")));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.ForegroundProperty, BrushUtil.GetBrush("#1F2937")));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 12.5));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(7, 0, 2, 0)));
            style.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
            style.Setters.Add(new Setter(FrameworkElement.HeightProperty, 30.0));
            style.Setters.Add(new Setter(UIElement.SnapsToDevicePixelsProperty, true));
            style.Seal();
            return style;
        }

        // ------------------------------------------------------------------
        // Vector icons
        // ------------------------------------------------------------------

        public static FrameworkElement CreateToolIcon(string icon)
        {
            Color iconColor = (Color)ColorConverter.ConvertFromString("#52627A");
            SolidColorBrush stroke = new SolidColorBrush(iconColor);
            SolidColorBrush light = BrushUtil.GetBrush("#DBEAFE");

            if (icon == "text")
            {
                Grid g = new Grid();
                g.Width = 18;
                g.Height = 18;
                TextBlock t = new TextBlock();
                t.Text = "T";
                t.FontSize = 16;
                t.FontWeight = FontWeights.Bold;
                t.Foreground = stroke;
                t.HorizontalAlignment = HorizontalAlignment.Center;
                t.VerticalAlignment = VerticalAlignment.Center;
                g.Children.Add(t);
                return g;
            }

            Canvas c = new Canvas();
            c.Width = 18;
            c.Height = 18;

            if (icon == "select")
            {
                Path p = new Path();
                p.Data = Geometry.Parse("M2.5,1.5 L2.5,14.8 L6,11.2 L8.6,16.2 L10.8,15 L8.2,10.2 L13.2,9.8 Z");
                p.Fill = stroke;
                p.Stroke = Brushes.White;
                p.StrokeThickness = 0.6;
                c.Children.Add(p);
            }
            else if (icon == "rect" || icon == "round")
            {
                Border b = new Border();
                b.Width = 15;
                b.Height = 11;
                b.Background = light;
                b.BorderBrush = stroke;
                b.BorderThickness = new Thickness(1.3);
                b.CornerRadius = new CornerRadius(icon == "round" ? 4 : 1);
                Canvas.SetLeft(b, 1.5);
                Canvas.SetTop(b, 3.5);
                c.Children.Add(b);
            }
            else if (icon == "ellipse")
            {
                Ellipse e = new Ellipse();
                e.Width = 15;
                e.Height = 11;
                e.Fill = light;
                e.Stroke = stroke;
                e.StrokeThickness = 1.3;
                Canvas.SetLeft(e, 1.5);
                Canvas.SetTop(e, 3.5);
                c.Children.Add(e);
            }
            else if (icon == "triangle")
            {
                Polygon p = new Polygon();
                p.Points = new PointCollection(new Point[] { new Point(9, 2), new Point(16.2, 14.5), new Point(1.8, 14.5) });
                p.Fill = light;
                p.Stroke = stroke;
                p.StrokeThickness = 1.3;
                c.Children.Add(p);
            }
            else if (icon == "line")
            {
                Line l = new Line();
                l.X1 = 2.5;
                l.Y1 = 14.5;
                l.X2 = 15.5;
                l.Y2 = 3.5;
                l.Stroke = stroke;
                l.StrokeThickness = 1.8;
                l.StrokeStartLineCap = PenLineCap.Round;
                l.StrokeEndLineCap = PenLineCap.Round;
                c.Children.Add(l);
            }
            else if (icon == "image")
            {
                Border b = new Border();
                b.Width = 15;
                b.Height = 12;
                b.Background = light;
                b.BorderBrush = stroke;
                b.BorderThickness = new Thickness(1.2);
                b.CornerRadius = new CornerRadius(2);
                b.ClipToBounds = true;
                Grid inner = new Grid();
                Ellipse dot = new Ellipse();
                dot.Width = 3;
                dot.Height = 3;
                dot.Fill = stroke;
                dot.HorizontalAlignment = HorizontalAlignment.Right;
                dot.VerticalAlignment = VerticalAlignment.Top;
                dot.Margin = new Thickness(0, 1.5, 2, 0);
                inner.Children.Add(dot);
                Path mountain = new Path();
                mountain.Data = Geometry.Parse("M0,9 L4,4.5 L6.5,7 L9,3.5 L13,9 Z");
                mountain.Fill = stroke;
                mountain.Stretch = Stretch.Fill;
                mountain.Margin = new Thickness(0, 3, 0, 0);
                inner.Children.Add(mountain);
                b.Child = inner;
                Canvas.SetLeft(b, 1.5);
                Canvas.SetTop(b, 3);
                c.Children.Add(b);
            }
            else if (icon == "video")
            {
                Border b = new Border();
                b.Width = 16;
                b.Height = 11;
                b.Background = stroke;
                b.CornerRadius = new CornerRadius(2.5);
                Grid inner = new Grid();
                Polygon play = new Polygon();
                play.Points = new PointCollection(new Point[] { new Point(5.5, 2.8), new Point(5.5, 8.2), new Point(10.5, 5.5) });
                play.Fill = Brushes.White;
                inner.Children.Add(play);
                b.Child = inner;
                Canvas.SetLeft(b, 1);
                Canvas.SetTop(b, 3.5);
                c.Children.Add(b);
            }
            else if (icon == "audio")
            {
                TextBlock note = new TextBlock();
                note.Text = "♪";
                note.FontSize = 18;
                note.FontWeight = FontWeights.Bold;
                note.Foreground = stroke;
                note.FontFamily = new FontFamily("Segoe UI Symbol");
                note.HorizontalAlignment = HorizontalAlignment.Center;
                note.VerticalAlignment = VerticalAlignment.Center;
                Grid g = new Grid();
                g.Width = 18;
                g.Height = 18;
                g.Children.Add(note);
                return g;
            }
            else if (icon == "chart")
            {
                Border bar1 = MakeIconBar(3.5, 6, 2, 9);
                Border bar2 = MakeIconBar(3.5, 10, 7, 5);
                Border bar3 = MakeIconBar(3.5, 13, 12, 2);
                c.Children.Add(bar1);
                c.Children.Add(bar2);
                c.Children.Add(bar3);
                Line baseline = new Line();
                baseline.X1 = 1;
                baseline.Y1 = 15.5;
                baseline.X2 = 17;
                baseline.Y2 = 15.5;
                baseline.Stroke = stroke;
                baseline.StrokeThickness = 1.2;
                c.Children.Add(baseline);
            }
            else if (icon == "template")
            {
                for (int iy = 0; iy < 2; iy++)
                {
                    for (int ix = 0; ix < 2; ix++)
                    {
                        Border tile = new Border();
                        tile.Width = 7;
                        tile.Height = 7;
                        tile.CornerRadius = new CornerRadius(1.5);
                        tile.Background = ix == 0 && iy == 0 ? stroke : light;
                        tile.BorderBrush = stroke;
                        tile.BorderThickness = new Thickness(1);
                        Canvas.SetLeft(tile, 1.5 + ix * 8);
                        Canvas.SetTop(tile, 1.5 + iy * 8);
                        c.Children.Add(tile);
                    }
                }
            }
            else
            {
                return new Canvas();
            }
            return c;
        }

        private static Border MakeIconBar(double width, double height, double left, double top)
        {
            Border bar = new Border();
            bar.Width = width;
            bar.Height = height;
            bar.Background = BrushUtil.GetBrush("#93C5FD");
            bar.BorderBrush = BrushUtil.GetBrush("#52627A");
            bar.BorderThickness = new Thickness(0.9);
            bar.CornerRadius = new CornerRadius(0.8);
            Canvas.SetLeft(bar, left);
            Canvas.SetTop(bar, top);
            return bar;
        }

        public static StackPanel ToolContent(string icon, string label)
        {
            StackPanel panel = new StackPanel();
            panel.Orientation = Orientation.Horizontal;
            panel.VerticalAlignment = VerticalAlignment.Center;
            FrameworkElement ico = CreateToolIcon(icon);
            ico.Margin = new Thickness(0, 0, 6, 0);
            ico.VerticalAlignment = VerticalAlignment.Center;
            TextBlock text = new TextBlock();
            text.Text = label;
            text.VerticalAlignment = VerticalAlignment.Center;
            panel.Children.Add(ico);
            panel.Children.Add(text);
            return panel;
        }
    }

    /// <summary>
    /// Compact color picker used by the inspector. Raises ColorChanged only when
    /// the normalized color actually changes.
    /// </summary>
    public class ColorButton : Button
    {
        private readonly Border _swatch;
        private readonly TextBlock _label;
        private Popup _popup;
        private string _selectedColor = "";

        public bool AllowTransparent;
        public string TransparentLabel = "无填充";
        public event EventHandler ColorChanged;

        public string SelectedColor
        {
            get { return _selectedColor; }
        }

        public ColorButton()
        {
            Style = Ui.SecondaryButtonStyle;
            Height = 30;
            Padding = new Thickness(8, 0, 8, 0);
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            HorizontalAlignment = HorizontalAlignment.Stretch;

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _swatch = new Border();
            _swatch.Width = 16;
            _swatch.Height = 16;
            _swatch.CornerRadius = new CornerRadius(4);
            _swatch.BorderBrush = BrushUtil.GetBrush("#CBD5E1");
            _swatch.BorderThickness = new Thickness(1);
            _swatch.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_swatch, 0);
            grid.Children.Add(_swatch);

            _label = new TextBlock();
            _label.Margin = new Thickness(8, 0, 4, 0);
            _label.VerticalAlignment = VerticalAlignment.Center;
            _label.TextTrimming = TextTrimming.CharacterEllipsis;
            Grid.SetColumn(_label, 1);
            grid.Children.Add(_label);

            TextBlock arrow = new TextBlock();
            arrow.Text = "▾";
            arrow.FontSize = 11;
            arrow.Foreground = Ui.TextSecondary;
            arrow.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(arrow, 2);
            grid.Children.Add(arrow);

            Content = grid;
            Click += OnButtonClick;
            UpdateDisplay();
        }

        public void SetColorSilently(string color)
        {
            _selectedColor = ColorUtil.Normalize(color);
            UpdateDisplay();
        }

        private void UpdateDisplay()
        {
            if (_selectedColor == "")
            {
                _swatch.Background = Brushes.Transparent;
                _label.Text = TransparentLabel;
            }
            else
            {
                _swatch.Background = BrushUtil.GetBrush(_selectedColor);
                _label.Text = _selectedColor;
            }
        }

        private void OnButtonClick(object sender, RoutedEventArgs e)
        {
            BuildPopup();
            _popup.IsOpen = true;
        }

        private void BuildPopup()
        {
            Border root = new Border();
            root.Background = Brushes.White;
            root.BorderBrush = Ui.PanelBorder;
            root.BorderThickness = new Thickness(1);
            root.CornerRadius = new CornerRadius(10);
            root.Padding = new Thickness(12);
            root.Effect = Ui.CreateShadow(0.18, 18, 4);

            StackPanel stack = new StackPanel();
            WrapPanel wrap = new WrapPanel();
            wrap.Width = 216;
            string[] palette = new string[]
            {
                "#FFFFFF", "#F8FAFC", "#F1F5F9", "#E2E8F0", "#CBD5E1", "#94A3B8", "#64748B", "#475569", "#334155", "#0F172A",
                "#EFF6FF", "#DBEAFE", "#BFDBFE", "#93C5FD", "#60A5FA", "#3B82F6", "#2563EB", "#1D4ED8", "#1E40AF", "#172554",
                "#ECFDF5", "#D1FAE5", "#A7F3D0", "#6EE7B7", "#34D399", "#10B981", "#059669", "#047857", "#065F46", "#064E3B",
                "#FFF7ED", "#FFEDD5", "#FED7AA", "#FDBA74", "#FB923C", "#F97316", "#EA580C", "#C2410C", "#9A3412", "#7C2D12",
                "#FEF2F2", "#FEE2E2", "#FECACA", "#FCA5A5", "#F87171", "#EF4444", "#DC2626", "#B91C1C", "#991B1B", "#7F1D1D",
                "#F5F3FF", "#EDE9FE", "#DDD6FE", "#C4B5FD", "#A78BFA", "#8B5CF6", "#7C3AED", "#6D28D9", "#5B21B6", "#4C1D95",
                "#ECFEFF", "#CFFAFE", "#A5F3FC", "#67E8F9", "#22D3EE", "#06B6D4", "#0891B2", "#0E7490", "#155E75", "#164E63",
                "#FDF2F8", "#FCE7F3", "#FBCFE8", "#F9A8D4", "#F472B6", "#EC4899", "#DB2777", "#BE185D", "#9D174D", "#831843"
            };
            for (int i = 0; i < palette.Length; i++)
            {
                string color = palette[i];
                Border swatch = new Border();
                swatch.Width = 18;
                swatch.Height = 18;
                swatch.Margin = new Thickness(2);
                swatch.CornerRadius = new CornerRadius(4);
                swatch.Background = BrushUtil.GetBrush(color);
                swatch.BorderBrush = string.Equals(color, _selectedColor, StringComparison.OrdinalIgnoreCase)
                    ? Ui.Accent : BrushUtil.GetBrush("#DCE3EE");
                swatch.BorderThickness = new Thickness(string.Equals(color, _selectedColor, StringComparison.OrdinalIgnoreCase) ? 2 : 1);
                swatch.Cursor = Cursors.Hand;
                swatch.ToolTip = color;
                swatch.Tag = color;
                swatch.MouseEnter += delegate(object s, MouseEventArgs args)
                {
                    Border b = (Border)s;
                    b.BorderBrush = Ui.Accent;
                };
                swatch.MouseLeave += delegate(object s, MouseEventArgs args)
                {
                    Border b = (Border)s;
                    string c = (string)b.Tag;
                    b.BorderBrush = string.Equals(c, _selectedColor, StringComparison.OrdinalIgnoreCase)
                        ? Ui.Accent : BrushUtil.GetBrush("#DCE3EE");
                };
                swatch.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs args)
                {
                    Border b = (Border)s;
                    Choose((string)b.Tag);
                    args.Handled = true;
                };
                wrap.Children.Add(swatch);
            }
            stack.Children.Add(wrap);

            Border separator = new Border();
            separator.Height = 1;
            separator.Background = BrushUtil.GetBrush("#EDF1F7");
            separator.Margin = new Thickness(0, 9, 0, 9);
            stack.Children.Add(separator);

            StackPanel actions = new StackPanel();
            actions.Orientation = Orientation.Horizontal;
            if (AllowTransparent)
            {
                Button none = MakeSmallButton(TransparentLabel);
                none.Click += delegate(object s, RoutedEventArgs e) { Choose(""); };
                actions.Children.Add(none);
            }
            Button custom = MakeSmallButton("自定义颜色…");
            custom.Click += delegate(object s, RoutedEventArgs e)
            {
                using (System.Windows.Forms.ColorDialog dlg = new System.Windows.Forms.ColorDialog())
                {
                    dlg.FullOpen = true;
                    string current = _selectedColor;
                    if (current != "")
                    {
                        Color c = BrushUtil.GetColor(current, Colors.Black);
                        dlg.Color = Drawing.Color.FromArgb(c.A, c.R, c.G, c.B);
                    }
                    if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    {
                        string hex = "#" + dlg.Color.R.ToString("X2") + dlg.Color.G.ToString("X2") + dlg.Color.B.ToString("X2");
                        Choose(hex);
                    }
                }
            };
            actions.Children.Add(custom);
            stack.Children.Add(actions);
            root.Child = stack;

            _popup = new Popup();
            _popup.Placement = PlacementMode.Bottom;
            _popup.PlacementTarget = this;
            _popup.StaysOpen = false;
            _popup.AllowsTransparency = true;
            _popup.PopupAnimation = PopupAnimation.Fade;
            _popup.VerticalOffset = 4;
            _popup.Child = root;
        }

        private static Button MakeSmallButton(string text)
        {
            Button b = new Button();
            b.Content = text;
            b.Style = Ui.SoftButtonStyle;
            b.Height = 28;
            b.Margin = new Thickness(0, 0, 6, 0);
            b.Padding = new Thickness(9, 2, 9, 2);
            b.FontSize = 12;
            return b;
        }

        private void Choose(string color)
        {
            string normalized = ColorUtil.Normalize(color);
            if (_popup != null) _popup.IsOpen = false;
            if (normalized == _selectedColor) return;
            _selectedColor = normalized;
            UpdateDisplay();
            EventHandler handler = ColorChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }
    }
}
