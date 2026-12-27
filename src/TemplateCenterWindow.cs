using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace LightPPT
{
    internal sealed class TemplateInfo
    {
        public string Name;
        public string Description;
        public string Accent;
        public string Background;
        public string Text;
        public string Muted;
        public string Font = "Microsoft YaHei";
        public PresentationModel Presentation;

        public override string ToString()
        {
            return Name;
        }
    }

    internal static class TemplateCatalog
    {
        public static List<TemplateInfo> Create()
        {
            List<TemplateInfo> result = new List<TemplateInfo>();
            result.Add(Build("商务蓝", "稳重清晰 · 适合企业汇报", "#2563EB", "#F7FAFF", "#172554", "#64748B", "Microsoft YaHei", "BUSINESS"));
            result.Add(Build("深色科技", "深色背景 · 适合科技产品与发布会", "#38BDF8", "#0B1220", "#F8FAFC", "#94A3B8", "Microsoft YaHei", "TECH"));
            result.Add(Build("极简留白", "大留白 · 适合品牌与设计展示", "#111827", "#FFFFFF", "#111827", "#6B7280", "Microsoft YaHei", "MINIMAL"));
            result.Add(Build("教育课堂", "明快友好 · 适合课程与教学课件", "#0D9488", "#F0FDFA", "#134E4A", "#64748B", "Microsoft YaHei", "EDU"));
            result.Add(Build("学术答辩", "规范严谨 · 适合论文与项目答辩", "#7C3AED", "#FAF8FF", "#2E1065", "#6B7280", "Microsoft YaHei", "ACADEMIC"));
            result.Add(Build("创意橙", "活力醒目 · 适合创意提案与活动", "#EA580C", "#FFF7ED", "#431407", "#78716C", "Microsoft YaHei", "CREATIVE"));
            return result;
        }

        private static TemplateInfo Build(string name, string desc, string accent, string bg,
            string text, string muted, string font, string code)
        {
            TemplateInfo t = new TemplateInfo();
            t.Name = name; t.Description = desc; t.Accent = accent;
            t.Background = bg; t.Text = text; t.Muted = muted; t.Font = font;
            t.Presentation = new PresentationModel();
            t.Presentation.Width = 960;
            t.Presentation.Height = 540;
            t.Presentation.Slides.Add(Cover(t, code));
            t.Presentation.Slides.Add(Agenda(t, code));
            t.Presentation.Slides.Add(Chapter(t, code));
            t.Presentation.Slides.Add(Content(t, code));
            t.Presentation.Slides.Add(Ending(t, code));
            return t;
        }

        private static SlideModel NewSlide(TemplateInfo t)
        {
            return new SlideModel { Background = t.Background };
        }

        private static void AddText(SlideModel s, TemplateInfo t, string value,
            double x, double y, double w, double h, double size, bool bold, string color,
            HAlign align)
        {
            ElementModel e = new ElementModel();
            e.Kind = ElementKind.Text;
            e.Text = value;
            e.X = x; e.Y = y; e.W = w; e.H = h;
            e.FontFamily = t.Font;
            e.FontSize = size;
            e.Bold = bold;
            e.TextColor = color;
            e.Fill = "";
            e.Stroke = "";
            e.StrokeWidth = 0;
            e.HAlign = align;
            e.VAlign = VAlign.Middle;
            e.PadLeft = 0; e.PadRight = 0; e.PadTop = 0; e.PadBottom = 0;
            s.Elements.Add(e);
        }

        private static void AddShape(SlideModel s, ElementKind kind, string fill, string stroke,
            double x, double y, double w, double h)
        {
            ElementModel e = new ElementModel();
            e.Kind = kind;
            e.X = x; e.Y = y; e.W = w; e.H = h;
            e.Fill = fill;
            e.Stroke = stroke ?? "";
            e.StrokeWidth = 0;
            s.Elements.Add(e);
        }

        private static SlideModel Cover(TemplateInfo t, string code)
        {
            SlideModel s = NewSlide(t);
            AddShape(s, ElementKind.Rect, t.Accent, "", 0, 0, 18, 540);
            if (code == "TECH")
            {
                AddShape(s, ElementKind.Ellipse, "#13243B", "", 690, -70, 360, 360);
                AddShape(s, ElementKind.Ellipse, "#102B43", "", 760, 270, 260, 260);
            }
            AddText(s, t, "演示文稿标题", 88, 142, 780, 78, 42, true, t.Text, HAlign.Left);
            AddText(s, t, "在这里填写副标题或项目名称", 92, 230, 700, 42, 20, false, t.Muted, HAlign.Left);
            AddShape(s, ElementKind.Rect, t.Accent, "", 92, 315, 92, 5);
            AddText(s, t, "汇报人 / 团队名称     ·     2026.12", 92, 350, 650, 32, 14, false, t.Muted, HAlign.Left);
            AddText(s, t, code, 92, 465, 300, 22, 11, true, t.Accent, HAlign.Left);
            return s;
        }

        private static SlideModel Agenda(TemplateInfo t, string code)
        {
            SlideModel s = NewSlide(t);
            AddText(s, t, "目录", 70, 55, 820, 58, 34, true, t.Text, HAlign.Left);
            AddText(s, t, "CONTENTS", 73, 112, 400, 22, 11, true, t.Accent, HAlign.Left);
            string[] items = { "01  项目背景与目标", "02  核心思路与方案", "03  关键成果与数据", "04  总结与下一步计划" };
            for (int i = 0; i < items.Length; i++)
            {
                double y = 175 + i * 72;
                AddShape(s, ElementKind.RoundedRect, "#FFFFFF", "#E2E8F0", 72, y, 800, 54);
                AddText(s, t, items[i], 98, y + 4, 730, 46, 19, true, t.Text, HAlign.Left);
            }
            return s;
        }

        private static SlideModel Chapter(TemplateInfo t, string code)
        {
            SlideModel s = NewSlide(t);
            AddShape(s, ElementKind.Rect, t.Accent, "", 0, 0, 960, 540);
            AddText(s, t, "PART 01", 88, 150, 400, 32, 16, true, "#FFFFFF", HAlign.Left);
            AddText(s, t, "章节标题", 88, 198, 780, 76, 42, true, "#FFFFFF", HAlign.Left);
            AddText(s, t, "用一句话概括本章节的核心观点", 92, 292, 730, 40, 18, false, "#FFFFFF", HAlign.Left);
            AddText(s, t, "SECTION", 92, 450, 300, 24, 12, true, "#FFFFFF", HAlign.Left);
            return s;
        }

        private static SlideModel Content(TemplateInfo t, string code)
        {
            SlideModel s = NewSlide(t);
            AddText(s, t, "核心内容标题", 64, 42, 820, 58, 31, true, t.Text, HAlign.Left);
            AddShape(s, ElementKind.Rect, t.Accent, "", 66, 108, 64, 4);
            AddText(s, t, "关键观点", 72, 155, 350, 34, 20, true, t.Accent, HAlign.Left);
            AddText(s, t, "在此补充主要结论、论据或说明文字。建议每页聚焦一个主题，保持内容简洁。", 72, 202, 360, 120, 17, false, t.Text, HAlign.Left);
            AddShape(s, ElementKind.RoundedRect, "#FFFFFF", "#E2E8F0", 500, 152, 370, 250);
            AddText(s, t, "数据 / 图片 / 图表区域", 520, 245, 330, 54, 20, true, t.Muted, HAlign.Center);
            AddText(s, t, "示例页面 · 可直接编辑", 68, 485, 500, 22, 11, false, t.Muted, HAlign.Left);
            return s;
        }

        private static SlideModel Ending(TemplateInfo t, string code)
        {
            SlideModel s = NewSlide(t);
            AddShape(s, ElementKind.Rect, t.Accent, "", 0, 0, 960, 12);
            AddText(s, t, "感谢聆听", 80, 170, 800, 82, 44, true, t.Text, HAlign.Center);
            AddText(s, t, "THANK YOU", 80, 258, 800, 34, 16, true, t.Accent, HAlign.Center);
            AddText(s, t, "欢迎交流 · 联系方式 / 邮箱 / 官网", 100, 335, 760, 34, 16, false, t.Muted, HAlign.Center);
            return s;
        }
    }

    public sealed class TemplateCenterWindow : Window
    {
        private readonly List<TemplateInfo> _templates;
        private readonly ListBox _list;
        private readonly StackPanel _previewStack;
        public PresentationModel Result { get; private set; }

        public TemplateCenterWindow()
        {
            Title = "模板中心";
            Width = 900; Height = 610;
            MinWidth = 780; MinHeight = 520;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.CanResize;
            Background = BrushUtil.GetBrush("#F3F5F9");
            FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
            _templates = TemplateCatalog.Create();

            Grid root = new Grid { Margin = new Thickness(18) };
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Border left = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Margin = new Thickness(0,0,14,0) };
            DockPanel leftDock = new DockPanel();
            TextBlock leftTitle = new TextBlock { Text = "选择主题", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = BrushUtil.GetBrush("#172033"), Margin = new Thickness(4,2,4,12) };
            DockPanel.SetDock(leftTitle, Dock.Top); leftDock.Children.Add(leftTitle);
            _list = new ListBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent, FontSize = 14 };
            _list.SelectionChanged += delegate { RefreshPreview(); };
            leftDock.Children.Add(_list);
            left.Child = leftDock;
            Grid.SetColumn(left, 0); Grid.SetRow(left, 0); root.Children.Add(left);

            Border right = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(10), Padding = new Thickness(18) };
            DockPanel rightDock = new DockPanel();
            TextBlock previewTitle = new TextBlock { Text = "页面预览", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = BrushUtil.GetBrush("#172033"), Margin = new Thickness(2,0,0,12) };
            DockPanel.SetDock(previewTitle, Dock.Top); rightDock.Children.Add(previewTitle);
            ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _previewStack = new StackPanel { Orientation = Orientation.Vertical };
            scroll.Content = _previewStack;
            rightDock.Children.Add(scroll);
            right.Child = rightDock;
            Grid.SetColumn(right, 1); Grid.SetRow(right, 0); root.Children.Add(right);

            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0,14,0,0) };
            Button cancel = new Button { Content = "取消", Width = 92, Height = 36, Margin = new Thickness(0,0,8,0), Padding = new Thickness(10,4,10,4), IsCancel = true };
            cancel.Click += delegate { DialogResult = false; };
            Button use = new Button { Content = "使用此模板", Width = 120, Height = 36, Padding = new Thickness(10,4,10,4), Background = BrushUtil.GetBrush("#2563EB"), Foreground = Brushes.White, BorderThickness = new Thickness(0), FontWeight = FontWeights.SemiBold, IsDefault = true };
            use.Click += delegate {
                TemplateInfo selected = _list.SelectedItem as TemplateInfo;
                if (selected == null) return;
                Result = selected.Presentation.Clone();
                DialogResult = true;
            };
            buttons.Children.Add(cancel); buttons.Children.Add(use);
            Grid.SetColumn(buttons, 1); Grid.SetRow(buttons, 1); root.Children.Add(buttons);

            Content = root;
            for (int i = 0; i < _templates.Count; i++) _list.Items.Add(_templates[i]);
            if (_list.Items.Count > 0) _list.SelectedIndex = 0;
        }

        private void RefreshPreview()
        {
            if (_previewStack == null) return;
            _previewStack.Children.Clear();
            TemplateInfo t = _list.SelectedItem as TemplateInfo;
            if (t == null) return;

            TextBlock description = new TextBlock { Text = t.Description, Foreground = BrushUtil.GetBrush("#64748B"), Margin = new Thickness(0,0,0,12), FontSize = 12 };
            _previewStack.Children.Add(description);
            for (int i = 0; i < t.Presentation.Slides.Count; i++)
            {
                Border card = new Border { Background = BrushUtil.GetBrush("#F8FAFC"), BorderBrush = BrushUtil.GetBrush("#E2E8F0"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(8), Margin = new Thickness(0,0,0,10) };
                Grid g = new Grid { Width = 520, Height = 292, Background = BrushUtil.GetBrush(t.Background), ClipToBounds = true };
                Canvas canvas = new Canvas();
                DrawPreviewSlide(canvas, t, i);
                g.Children.Add(canvas);
                card.Child = g;
                _previewStack.Children.Add(card);
            }
        }

        private void DrawPreviewSlide(Canvas c, TemplateInfo t, int index)
        {
            double sx = 520.0 / 960.0, sy = 292.0 / 540.0;
            SlideModel slide = t.Presentation.Slides[index];
            c.Background = BrushUtil.GetBrush(slide.Background);
            for (int i = 0; i < slide.Elements.Count; i++)
            {
                ElementModel e = slide.Elements[i];
                if (e.Kind == ElementKind.Rect || e.Kind == ElementKind.RoundedRect || e.Kind == ElementKind.Ellipse)
                {
                    Shape shape = e.Kind == ElementKind.Ellipse ? (Shape)new Ellipse() : (e.Kind == ElementKind.RoundedRect ? (Shape)new Rectangle { RadiusX = 7, RadiusY = 7 } : new Rectangle());
                    if (!string.IsNullOrEmpty(e.Fill)) shape.Fill = BrushUtil.GetBrush(e.Fill);
                    if (!string.IsNullOrEmpty(e.Stroke) && e.StrokeWidth > 0) shape.Stroke = BrushUtil.GetBrush(e.Stroke);
                    shape.Width = Math.Max(1, e.W * sx); shape.Height = Math.Max(1, e.H * sy);
                    Canvas.SetLeft(shape, e.X * sx); Canvas.SetTop(shape, e.Y * sy);
                    c.Children.Add(shape);
                }
                else if (e.Kind == ElementKind.Text)
                {
                    TextBlock tb = new TextBlock { Text = e.Text, FontFamily = new FontFamily(e.FontFamily), FontSize = Math.Max(7, e.FontSize * sx), FontWeight = e.Bold ? FontWeights.Bold : FontWeights.Normal, Foreground = BrushUtil.GetBrush(e.TextColor), TextWrapping = TextWrapping.Wrap, TextAlignment = e.HAlign == HAlign.Center ? TextAlignment.Center : (e.HAlign == HAlign.Right ? TextAlignment.Right : TextAlignment.Left), Width = Math.Max(1, e.W * sx), Height = Math.Max(1, e.H * sy) };
                    Canvas.SetLeft(tb, e.X * sx); Canvas.SetTop(tb, e.Y * sy);
                    c.Children.Add(tb);
                }
            }
            TextBlock page = new TextBlock { Text = (index + 1).ToString("00"), Foreground = BrushUtil.GetBrush(t.Muted), FontSize = 8 };
            Canvas.SetRight(page, 8); Canvas.SetBottom(page, 5); c.Children.Add(page);
        }
    }
}
