using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace LightPPT
{
    public partial class MainWindow : Window
    {
        private PresentationModel _pres;
        private string _filePath;
        private bool _dirty;
        private int _slideIndex;

        private readonly List<UndoSnapshot> _undoStack = new List<UndoSnapshot>();
        private readonly List<UndoSnapshot> _redoStack = new List<UndoSnapshot>();
        private const int UndoLimit = 100;

        private EditorCanvas _editor;
        private EditorTool _currentTool = EditorTool.Select;
        private readonly Dictionary<EditorTool, ToggleButton> _toolButtons =
            new Dictionary<EditorTool, ToggleButton>();
        private TextBlock _toolHint;

        private TextBlock _titleFile;
        private Border _dirtyBadge;
        private TextBlock _dirtyBadgeText;
        private Button _undoButton;
        private Button _redoButton;

        private Border _emptyHint;
        private ScrollViewer _slideScroll;
        private StackPanel _slideListPanel;
        private TextBlock _slideCountText;
        private readonly List<SlideCard> _slideCards = new List<SlideCard>();
        private Button _slideUpButton;
        private Button _slideDownButton;
        private Button _slideCopyButton;
        private Button _slideDeleteButton;

        private ScrollViewer _inspectorScroll;
        private StackPanel _inspectorStack;

        private TextBlock _statusLeft;
        private TextBlock _statusCenter;
        private TextBlock _statusRight;

        private string _freshTextId;
        private bool _freshTextDirtyBefore;
        private string _lastImageDir;
        private SlideshowWindow _showWindow;

        public MainWindow(string startFile)
        {
            Title = "轻PPT";
            Width = 1380;
            Height = 860;
            MinWidth = 1100;
            MinHeight = 620;
            // Fit the initial window to the current work area (WPF reports it
            // in device-independent units) and centre it. Positioning is done
            // manually because CenterScreen is inconsistent on some high-DPI
            // Windows/.NET combinations.
            WindowStartupLocation = WindowStartupLocation.Manual;
            try
            {
                Rect wa = SystemParameters.WorkArea;
                if (wa.Width > 0) Width = Math.Max(MinWidth, Math.Min(1380, wa.Width - 48));
                if (wa.Height > 0) Height = Math.Max(MinHeight, Math.Min(860, wa.Height - 48));
                if (wa.Width > 0) Left = Math.Max(0, wa.X + (wa.Width - Width) / 2.0);
                if (wa.Height > 0) Top = Math.Max(0, wa.Y + (wa.Height - Height) / 2.0);
            }
            catch
            {
            }
            Background = BrushUtil.GetBrush("#F3F5F9");
            FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
            FontSize = 12.5;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            AllowDrop = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            SetWindowIcon();

            BuildUi();
            WireEditorEvents();
            PreviewKeyDown += OnWindowPreviewKeyDown;
            Closing += OnWindowClosing;
            Loaded += OnWindowLoaded;
            Drop += OnWindowDrop;
            DragOver += OnWindowDragOver;
            SizeChanged += delegate { UpdateToolbarHintVisibility(); };

            ResetDocument(PresentationModel.CreateBlank(), null);

            if (!string.IsNullOrEmpty(startFile))
            {
                // Stored for the Loaded handler so the window is visible first.
                Tag = startFile;
            }
        }

        public MainWindow() : this(null)
        {
        }

        private void SetWindowIcon()
        {
            try
            {
                string exe = Assembly.GetExecutingAssembly().Location;
                using (System.Drawing.Icon icon = System.Drawing.Icon.ExtractAssociatedIcon(exe))
                {
                    if (icon != null)
                    {
                        Icon = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty,
                            BitmapSizeOptions.FromEmptyOptions());
                    }
                }
            }
            catch
            {
                // The default application icon is fine if extraction fails.
            }
        }

        private SlideModel CurrentSlide
        {
            get
            {
                if (_pres == null || _pres.Slides.Count == 0) return null;
                int i = Math.Max(0, Math.Min(_pres.Slides.Count - 1, _slideIndex));
                return _pres.Slides[i];
            }
        }

        // ------------------------------------------------------------------
        // UI construction
        // ------------------------------------------------------------------

        private void BuildUi()
        {
            Grid root = new Grid();
            root.Background = BrushUtil.GetBrush("#F3F5F9");
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(58) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });

            UIElement topBar = BuildTopBar();
            Grid.SetRow(topBar, 0);
            root.Children.Add(topBar);

            UIElement toolbar = BuildToolbar();
            Grid.SetRow(toolbar, 1);
            root.Children.Add(toolbar);

            Grid body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(228) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(296) });

            UIElement slidePanel = BuildSlidePanel();
            Grid.SetColumn(slidePanel, 0);
            body.Children.Add(slidePanel);

            UIElement stage = BuildStage();
            Grid.SetColumn(stage, 1);
            body.Children.Add(stage);

            UIElement inspector = BuildInspectorShell();
            Grid.SetColumn(inspector, 2);
            body.Children.Add(inspector);

            Grid.SetRow(body, 2);
            root.Children.Add(body);

            UIElement status = BuildStatusBar();
            Grid.SetRow(status, 3);
            root.Children.Add(status);

            Content = root;
        }

        private FrameworkElement BuildLogo()
        {
            Border logo = new Border();
            logo.Width = 36;
            logo.Height = 36;
            logo.CornerRadius = new CornerRadius(10);
            LinearGradientBrush grad = new LinearGradientBrush();
            grad.StartPoint = new Point(0, 0);
            grad.EndPoint = new Point(1, 1);
            grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#4F8BFF"), 0));
            grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#1D4ED8"), 1));
            grad.Freeze();
            logo.Background = grad;
            logo.VerticalAlignment = VerticalAlignment.Center;

            Grid g = new Grid();
            TextBlock p = new TextBlock();
            p.Text = "P";
            p.Foreground = Brushes.White;
            p.FontSize = 20;
            p.FontWeight = FontWeights.Bold;
            p.HorizontalAlignment = HorizontalAlignment.Center;
            p.VerticalAlignment = VerticalAlignment.Center;
            p.Margin = new Thickness(0, -1, 0, 0);
            g.Children.Add(p);
            Border accent = new Border();
            accent.Width = 7;
            accent.Height = 7;
            accent.CornerRadius = new CornerRadius(4);
            accent.Background = BrushUtil.GetBrush("#FBBF24");
            accent.HorizontalAlignment = HorizontalAlignment.Right;
            accent.VerticalAlignment = VerticalAlignment.Bottom;
            accent.Margin = new Thickness(0, 0, 3, 3);
            g.Children.Add(accent);
            logo.Child = g;
            return logo;
        }

        private FrameworkElement BuildTopBar()
        {
            Border bar = new Border();
            bar.Background = Brushes.White;
            bar.BorderBrush = BrushUtil.GetBrush("#E4E9F2");
            bar.BorderThickness = new Thickness(0, 0, 0, 1);
            bar.Padding = new Thickness(18, 0, 14, 0);

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = new StackPanel();
            left.Orientation = Orientation.Horizontal;
            left.VerticalAlignment = VerticalAlignment.Center;

            left.Children.Add(BuildLogo());

            StackPanel brand = new StackPanel();
            brand.VerticalAlignment = VerticalAlignment.Center;
            brand.Margin = new Thickness(10, 0, 0, 0);
            TextBlock brandName = new TextBlock();
            brandName.Text = "轻PPT";
            brandName.FontSize = 17;
            brandName.FontWeight = FontWeights.Bold;
            brandName.Foreground = Ui.TextPrimary;
            TextBlock brandSub = new TextBlock();
            brandSub.Text = "轻量演示编辑器";
            brandSub.FontSize = 10.5;
            brandSub.Foreground = Ui.TextSecondary;
            brandSub.Margin = new Thickness(0, 1, 0, 0);
            brand.Children.Add(brandName);
            brand.Children.Add(brandSub);
            left.Children.Add(brand);

            Border divider = new Border();
            divider.Width = 1;
            divider.Height = 26;
            divider.Background = BrushUtil.GetBrush("#E5EAF2");
            divider.Margin = new Thickness(16, 0, 16, 0);
            divider.VerticalAlignment = VerticalAlignment.Center;
            left.Children.Add(divider);

            StackPanel fileStack = new StackPanel();
            fileStack.VerticalAlignment = VerticalAlignment.Center;

            _titleFile = new TextBlock();
            _titleFile.Text = "未命名演示文稿";
            _titleFile.FontSize = 13;
            _titleFile.FontWeight = FontWeights.SemiBold;
            _titleFile.Foreground = Ui.TextPrimary;
            _titleFile.TextTrimming = TextTrimming.CharacterEllipsis;
            _titleFile.MaxWidth = 420;
            fileStack.Children.Add(_titleFile);

            StackPanel badgeRow = new StackPanel();
            badgeRow.Orientation = Orientation.Horizontal;
            badgeRow.Margin = new Thickness(0, 2, 0, 0);
            _dirtyBadge = new Border();
            _dirtyBadge.CornerRadius = new CornerRadius(4);
            _dirtyBadge.Padding = new Thickness(6, 1, 6, 1);
            _dirtyBadge.Background = BrushUtil.GetBrush("#EAF1FF");
            _dirtyBadgeText = new TextBlock();
            _dirtyBadgeText.Text = "新文档";
            _dirtyBadgeText.FontSize = 10.5;
            _dirtyBadgeText.Foreground = BrushUtil.GetBrush("#1D4ED8");
            _dirtyBadge.Child = _dirtyBadgeText;
            badgeRow.Children.Add(_dirtyBadge);
            fileStack.Children.Add(badgeRow);
            left.Children.Add(fileStack);

            Grid.SetColumn(left, 0);
            grid.Children.Add(left);

            StackPanel right = new StackPanel();
            right.Orientation = Orientation.Horizontal;
            right.VerticalAlignment = VerticalAlignment.Center;
            right.HorizontalAlignment = HorizontalAlignment.Right;

            _undoButton = MakeButton("撤销", Ui.GhostButtonStyle, 34, 58, "撤销 (Ctrl+Z)");
            _undoButton.Click += delegate { Undo(); };
            right.Children.Add(_undoButton);

            _redoButton = MakeButton("重做", Ui.GhostButtonStyle, 34, 56, "重做 (Ctrl+Y)");
            _redoButton.Click += delegate { Redo(); };
            right.Children.Add(_redoButton);

            right.Children.Add(MakeTopSeparator());

            Button btnNew = MakeButton("新建", Ui.SecondaryButtonStyle, 34, 54, "新建演示文稿 (Ctrl+N)");
            btnNew.Click += delegate { NewDocument(); };
            right.Children.Add(btnNew);

            Button btnOpen = MakeButton("打开", Ui.SecondaryButtonStyle, 34, 54, "打开 .pptx 文件 (Ctrl+O)");
            btnOpen.Click += delegate { OpenWithPrompt(); };
            right.Children.Add(btnOpen);

            Button btnSave = MakeButton("保存", Ui.SecondaryButtonStyle, 34, 54, "保存 (Ctrl+S)");
            btnSave.Click += delegate { SavePresentation(); };
            right.Children.Add(btnSave);

            Button btnSaveAs = MakeButton("另存为", Ui.SecondaryButtonStyle, 34, 64, "另存为 (Ctrl+Shift+S)");
            btnSaveAs.Click += delegate { SavePresentationAs(); };
            right.Children.Add(btnSaveAs);

            right.Children.Add(MakeTopSeparator());

            Button present = MakeButton("▶ 放映", Ui.PrimaryButtonStyle, 34, 88, "从当前页开始放映 (Shift+F5)；F5 从头放映");
            present.FontWeight = FontWeights.SemiBold;
            present.Margin = new Thickness(0);
            present.Click += delegate { StartShow(_slideIndex); };
            right.Children.Add(present);

            Grid.SetColumn(right, 1);
            grid.Children.Add(right);
            bar.Child = grid;
            return bar;
        }

        private Border MakeTopSeparator()
        {
            Border sep = new Border();
            sep.Width = 1;
            sep.Height = 24;
            sep.Background = BrushUtil.GetBrush("#E5EAF2");
            sep.Margin = new Thickness(9, 0, 9, 0);
            sep.VerticalAlignment = VerticalAlignment.Center;
            return sep;
        }

        private Button MakeButton(string text, Style style, double height, double width, string tooltip)
        {
            Button b = new Button();
            b.Content = text;
            b.Style = style;
            b.Height = height;
            if (width > 0) b.Width = width;
            b.Padding = new Thickness(9, 3, 9, 3);
            b.Margin = new Thickness(0, 0, 5, 0);
            b.FontSize = 12.5;
            if (style == Ui.PrimaryButtonStyle) b.Foreground = Brushes.White;
            if (!string.IsNullOrEmpty(tooltip)) ToolTipService.SetToolTip(b, tooltip);
            return b;
        }

        private FrameworkElement BuildToolbar()
        {
            Border bar = new Border();
            bar.Background = BrushUtil.GetBrush("#FBFCFE");
            bar.BorderBrush = BrushUtil.GetBrush("#E4E9F2");
            bar.BorderThickness = new Thickness(0, 0, 0, 1);
            bar.Padding = new Thickness(14, 0, 14, 0);

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel tools = new StackPanel();
            tools.Orientation = Orientation.Horizontal;
            tools.VerticalAlignment = VerticalAlignment.Center;

            AddToolButton(tools, EditorTool.Select, "select", "选择", "选择 / 移动对象");
            AddToolButton(tools, EditorTool.Text, "text", "文本", "添加文本框");
            AddToolButton(tools, EditorTool.Rect, "rect", "矩形", "添加矩形");
            AddToolButton(tools, EditorTool.RoundedRect, "round", "圆角", "添加圆角矩形");
            AddToolButton(tools, EditorTool.Ellipse, "ellipse", "椭圆", "添加椭圆");
            AddToolButton(tools, EditorTool.Triangle, "triangle", "三角", "添加三角形");
            AddToolButton(tools, EditorTool.Line, "line", "直线", "添加直线");

            Border sep = new Border();
            sep.Width = 1;
            sep.Height = 22;
            sep.Background = BrushUtil.GetBrush("#E1E7F0");
            sep.Margin = new Thickness(8, 0, 8, 0);
            sep.VerticalAlignment = VerticalAlignment.Center;
            tools.Children.Add(sep);

            Button image = new Button();
            image.Content = Ui.ToolContent("image", "图片");
            image.Style = Ui.GhostButtonStyle;
            image.Height = 36;
            image.Padding = new Thickness(10, 4, 10, 4);
            image.Margin = new Thickness(0, 0, 4, 0);
            ToolTipService.SetToolTip(image, "插入图片（PNG / JPG / GIF / BMP / TIFF）");
            image.Click += delegate { ChooseAndInsertImage(); };
            tools.Children.Add(image);

            Button video = MakeInsertButton("video", "视频", "插入视频（MP4 / WMV / AVI / MOV / M4V）", delegate { ChooseAndInsertVideo(); });
            tools.Children.Add(video);
            Button audio = MakeInsertButton("audio", "音频", "插入音频（MP3 / WAV / WMA / M4A / AAC）", delegate { ChooseAndInsertAudio(); });
            tools.Children.Add(audio);
            Button chart = MakeInsertButton("chart", "图表", "插入可编辑图表（柱状 / 条形 / 折线 / 饼图）", delegate { ChooseAndInsertChart(); });
            tools.Children.Add(chart);
            Button templates = MakeInsertButton("template", "模板", "打开模板中心，创建一套可编辑演示文稿", delegate { OpenTemplateCenter(); });
            tools.Children.Add(templates);

            Grid.SetColumn(tools, 0);
            grid.Children.Add(tools);

            _toolHint = new TextBlock();
            _toolHint.FontSize = 11.5;
            _toolHint.Foreground = Ui.TextSecondary;
            _toolHint.VerticalAlignment = VerticalAlignment.Center;
            _toolHint.TextTrimming = TextTrimming.CharacterEllipsis;
            _toolHint.MaxWidth = 500;
            _toolHint.Margin = new Thickness(12, 0, 0, 0);
            Grid.SetColumn(_toolHint, 1);
            grid.Children.Add(_toolHint);

            bar.Child = grid;
            UpdateToolbarHintVisibility();
            return bar;
        }

        private Button MakeInsertButton(string icon, string label, string tooltip, RoutedEventHandler click)
        {
            Button b = new Button();
            b.Content = Ui.ToolContent(icon, label);
            b.Style = Ui.GhostButtonStyle;
            b.Height = 36;
            b.Padding = new Thickness(9, 4, 9, 4);
            b.Margin = new Thickness(0, 0, 4, 0);
            ToolTipService.SetToolTip(b, tooltip);
            System.Windows.Automation.AutomationProperties.SetName(b, label);
            System.Windows.Automation.AutomationProperties.SetHelpText(b, tooltip);
            b.Click += click;
            return b;
        }

        private void UpdateToolbarHintVisibility()
        {
            if (_toolHint == null) return;
            // At narrow widths the insert buttons get priority; the hint text is
            // already repeated in the status bar and tooltips.
            _toolHint.Visibility = ActualWidth > 0 && ActualWidth < 1260 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void AddToolButton(StackPanel parent, EditorTool tool, string icon, string label, string tooltip)
        {
            ToggleButton b = new ToggleButton();
            b.Content = Ui.ToolContent(icon, label);
            b.Style = Ui.ToolToggleStyle;
            b.Height = 36;
            b.Padding = new Thickness(10, 4, 10, 4);
            b.Margin = new Thickness(0, 0, 4, 0);
            b.Tag = tool;
            b.IsChecked = tool == EditorTool.Select;
            b.Click += OnToolButtonClick;
            ToolTipService.SetToolTip(b, tooltip);
            System.Windows.Automation.AutomationProperties.SetName(b, label);
            System.Windows.Automation.AutomationProperties.SetHelpText(b, tooltip);
            _toolButtons[tool] = b;
            parent.Children.Add(b);
        }

        private FrameworkElement BuildStage()
        {
            Border outer = new Border();
            outer.Background = BrushUtil.GetBrush("#EEF1F6");

            Grid grid = new Grid();
            grid.Margin = new Thickness(26);

            _editor = new EditorCanvas();

            Border stageBorder = new Border();
            stageBorder.Background = Brushes.White;
            stageBorder.BorderBrush = BrushUtil.GetBrush("#D6DEEA");
            stageBorder.BorderThickness = new Thickness(1);
            stageBorder.CornerRadius = new CornerRadius(2);
            stageBorder.Child = _editor;
            stageBorder.Effect = Ui.CreateShadow(0.20, 26, 8);

            Viewbox viewbox = new Viewbox();
            viewbox.Stretch = Stretch.Uniform;
            viewbox.Child = stageBorder;
            grid.Children.Add(viewbox);

            _emptyHint = new Border();
            _emptyHint.Background = BrushUtil.GetBrush("#F2FFFFFF");
            _emptyHint.BorderBrush = BrushUtil.GetBrush("#D8E0EC");
            _emptyHint.BorderThickness = new Thickness(1);
            _emptyHint.CornerRadius = new CornerRadius(12);
            _emptyHint.Padding = new Thickness(24, 16, 24, 16);
            _emptyHint.HorizontalAlignment = HorizontalAlignment.Center;
            _emptyHint.VerticalAlignment = VerticalAlignment.Center;
            _emptyHint.IsHitTestVisible = false;

            StackPanel hintStack = new StackPanel();
            TextBlock hintTitle = new TextBlock();
            hintTitle.Text = "空白幻灯片";
            hintTitle.FontSize = 16;
            hintTitle.FontWeight = FontWeights.Bold;
            hintTitle.Foreground = Ui.TextPrimary;
            hintTitle.HorizontalAlignment = HorizontalAlignment.Center;
            TextBlock hintBody = new TextBlock();
            hintBody.Text = "从工具栏添加文本、形状或图片开始创作";
            hintBody.FontSize = 12;
            hintBody.Foreground = Ui.TextSecondary;
            hintBody.Margin = new Thickness(0, 5, 0, 0);
            hintBody.HorizontalAlignment = HorizontalAlignment.Center;
            TextBlock hintSmall = new TextBlock();
            hintSmall.Text = "也可直接打开已有的 .pptx 文件";
            hintSmall.FontSize = 11;
            hintSmall.Foreground = BrushUtil.GetBrush("#94A3B8");
            hintSmall.Margin = new Thickness(0, 2, 0, 0);
            hintSmall.HorizontalAlignment = HorizontalAlignment.Center;
            hintStack.Children.Add(hintTitle);
            hintStack.Children.Add(hintBody);
            hintStack.Children.Add(hintSmall);
            _emptyHint.Child = hintStack;
            grid.Children.Add(_emptyHint);

            outer.Child = grid;
            return outer;
        }

        private FrameworkElement BuildInspectorShell()
        {
            Border panel = new Border();
            panel.Background = Brushes.White;
            panel.BorderBrush = BrushUtil.GetBrush("#E4E9F2");
            panel.BorderThickness = new Thickness(1, 0, 0, 0);

            Grid grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Border header = new Border();
            header.BorderBrush = BrushUtil.GetBrush("#EEF1F7");
            header.BorderThickness = new Thickness(0, 0, 0, 1);
            header.Padding = new Thickness(12, 0, 12, 0);
            StackPanel tabs = new StackPanel();
            tabs.Orientation = Orientation.Horizontal;
            tabs.VerticalAlignment = VerticalAlignment.Center;
            _tabPropertiesButton = MakeInspectorTab("属性");
            _tabPropertiesButton.Checked += OnInspectorTabChecked;
            _tabPropertiesButton.Unchecked += OnInspectorTabUnchecked;
            tabs.Children.Add(_tabPropertiesButton);
            _tabAnimationButton = MakeInspectorTab("动画");
            _tabAnimationButton.Checked += OnInspectorTabChecked;
            _tabAnimationButton.Unchecked += OnInspectorTabUnchecked;
            tabs.Children.Add(_tabAnimationButton);
            header.Child = tabs;
            Grid.SetRow(header, 0);
            grid.Children.Add(header);
            SyncInspectorTabs();

            _inspectorScroll = new ScrollViewer();
            _inspectorScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _inspectorScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _inspectorScroll.Background = Brushes.Transparent;
            _inspectorScroll.Padding = new Thickness(0);
            _inspectorStack = new StackPanel();
            _inspectorStack.Margin = new Thickness(16, 12, 16, 18);
            _inspectorScroll.Content = _inspectorStack;
            Grid.SetRow(_inspectorScroll, 1);
            grid.Children.Add(_inspectorScroll);

            panel.Child = grid;
            return panel;
        }

        private ToggleButton MakeInspectorTab(string text)
        {
            ToggleButton b = new ToggleButton();
            b.Content = text;
            b.Style = Ui.ToolToggleStyle;
            b.Height = 32;
            b.Padding = new Thickness(14, 3, 14, 3);
            b.Margin = new Thickness(0, 0, 6, 0);
            b.FontSize = 13.5;
            b.FontWeight = FontWeights.SemiBold;
            return b;
        }

        private void SyncInspectorTabs()
        {
            _tabSyncing = true;
            try
            {
                if (_tabPropertiesButton != null) _tabPropertiesButton.IsChecked = _inspectorTab == InspectorTab.Properties;
                if (_tabAnimationButton != null) _tabAnimationButton.IsChecked = _inspectorTab == InspectorTab.Animation;
            }
            finally
            {
                _tabSyncing = false;
            }
        }

        private void OnInspectorTabChecked(object sender, RoutedEventArgs e)
        {
            if (_tabSyncing) return;
            InspectorTab target = sender == _tabAnimationButton ? InspectorTab.Animation : InspectorTab.Properties;
            if (_inspectorTab == target) return;
            _inspectorTab = target;
            SyncInspectorTabs();
            BuildInspector();
            if (_inspectorScroll != null) _inspectorScroll.ScrollToTop();
        }

        private void OnInspectorTabUnchecked(object sender, RoutedEventArgs e)
        {
            if (_tabSyncing) return;
            // Keep exactly one tab selected when the active tab is clicked again.
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (!_tabSyncing) SyncInspectorTabs();
            }), DispatcherPriority.Input);
        }

        private FrameworkElement BuildStatusBar()
        {
            Border bar = new Border();
            bar.Background = Brushes.White;
            bar.BorderBrush = BrushUtil.GetBrush("#E4E9F2");
            bar.BorderThickness = new Thickness(0, 1, 0, 0);
            bar.Padding = new Thickness(14, 0, 14, 0);

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _statusLeft = new TextBlock();
            _statusLeft.FontSize = 11.5;
            _statusLeft.Foreground = Ui.TextSecondary;
            _statusLeft.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_statusLeft, 0);
            grid.Children.Add(_statusLeft);

            _statusCenter = new TextBlock();
            _statusCenter.FontSize = 11.5;
            _statusCenter.Foreground = Ui.TextSecondary;
            _statusCenter.VerticalAlignment = VerticalAlignment.Center;
            _statusCenter.HorizontalAlignment = HorizontalAlignment.Center;
            _statusCenter.TextTrimming = TextTrimming.CharacterEllipsis;
            Grid.SetColumn(_statusCenter, 1);
            grid.Children.Add(_statusCenter);

            _statusRight = new TextBlock();
            _statusRight.FontSize = 11.5;
            _statusRight.Foreground = Ui.TextSecondary;
            _statusRight.VerticalAlignment = VerticalAlignment.Center;
            _statusRight.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(_statusRight, 2);
            grid.Children.Add(_statusRight);

            bar.Child = grid;
            return bar;
        }

        // ------------------------------------------------------------------
        // Document lifecycle and chrome
        // ------------------------------------------------------------------

        private void ResetDocument(PresentationModel pres, string path)
        {
            if (_editor.IsEditingText) _editor.CommitTextEdit();
            if (_editor.ActiveTool != EditorTool.Select) _editor.SetTool(EditorTool.Select);

            _pres = pres;
            _filePath = path;
            _dirty = false;
            _slideIndex = 0;
            _freshTextId = null;
            _freshTextDirtyBefore = false;
            _undoStack.Clear();
            _redoStack.Clear();
            _currentTool = EditorTool.Select;
            _inspectorTab = InspectorTab.Properties;
            SyncInspectorTabs();

            _editor.SetTool(EditorTool.Select);
            _editor.Reload(_pres, CurrentSlide, null);
            SyncToolButtons();
            UpdateToolHint();
            RebuildSlideList();
            BuildInspector();
            UpdateEmptyHint();
            UpdateStatus();
            UpdateDocumentChrome();
        }

        private void UpdateDocumentChrome()
        {
            if (_titleFile == null) return;
            string name = string.IsNullOrEmpty(_filePath) ? "未命名演示文稿" : Path.GetFileName(_filePath);
            _titleFile.Text = name;

            string badgeText;
            string badgeBg;
            string badgeFg;
            if (_filePath == null && !_dirty)
            {
                badgeText = "新文档";
                badgeBg = "#EAF1FF";
                badgeFg = "#1D4ED8";
            }
            else if (_dirty)
            {
                badgeText = "未保存";
                badgeBg = "#FFF4E5";
                badgeFg = "#B45309";
            }
            else
            {
                badgeText = "已保存";
                badgeBg = "#E8F7EE";
                badgeFg = "#15803D";
            }
            _dirtyBadgeText.Text = badgeText;
            _dirtyBadgeText.Foreground = BrushUtil.GetBrush(badgeFg);
            _dirtyBadge.Background = BrushUtil.GetBrush(badgeBg);

            Title = (_dirty ? "● " : "") + name + " - 轻PPT";
            _undoButton.IsEnabled = _undoStack.Count > 0;
            _redoButton.IsEnabled = _redoStack.Count > 0;
        }

        private void MarkDirty()
        {
            if (_dirty) return;
            _dirty = true;
            UpdateDocumentChrome();
        }

        private void UpdateStatus()
        {
            if (_pres == null || _statusLeft == null) return;
            SlideModel slide = CurrentSlide;
            int count = slide == null ? 0 : slide.Elements.Count;
            _statusLeft.Text = string.Format("第 {0} / {1} 张 · {2} 个元素",
                _slideIndex + 1, _pres.Slides.Count, count);

            ElementModel sel = _editor.SelectedElement;
            if (sel != null)
            {
                _statusCenter.Text = string.Format("已选中：{0} · {1} × {2} pt",
                    GetKindLabel(sel.Kind), FormatFigure(sel.W), FormatFigure(sel.H));
            }
            else
            {
                _statusCenter.Text = "双击文字或形状编辑内容 · 拖动控制点缩放";
            }

            string aspect;
            if (Math.Abs(_pres.Width / _pres.Height - 16.0 / 9.0) < 0.02) aspect = "16:9";
            else if (Math.Abs(_pres.Width / _pres.Height - 4.0 / 3.0) < 0.02) aspect = "4:3";
            else aspect = "自定义";
            _statusRight.Text = string.Format("{0} · {1} × {2} pt",
                aspect, FormatFigure(_pres.Width), FormatFigure(_pres.Height));
        }

        private static string FormatFigure(double v)
        {
            return v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        }

        private void UpdateEmptyHint()
        {
            if (_emptyHint == null) return;
            SlideModel slide = CurrentSlide;
            _emptyHint.Visibility = (slide != null && slide.Elements.Count == 0)
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private static bool IsInvisibleEmptyText(ElementModel e)
        {
            return e != null && e.Kind == ElementKind.Text && string.IsNullOrEmpty(e.Text) &&
                   string.IsNullOrEmpty(e.Fill) && e.StrokeWidth <= 0;
        }

        // ------------------------------------------------------------------
        // Editor events
        // ------------------------------------------------------------------

        private void WireEditorEvents()
        {
            _editor.SelectionChanged += OnEditorSelectionChanged;
            _editor.BeforeGeometryChange += PushUndo;
            _editor.GeometryChanged += OnEditorGeometryChanged;
            _editor.GeometryEditFinished += OnEditorGeometryFinished;
            _editor.InsertRequested += OnEditorInsertRequested;
            _editor.BeforeTextCommit += OnEditorBeforeTextCommit;
            _editor.TextCommitted += OnEditorTextCommitted;
            _editor.TextEditEnded += OnEditorTextEditEnded;
            _editor.ChartEditRequested += delegate(ElementModel e) { EditChartElement(e); };
            _editor.MediaPreviewRequested += delegate(ElementModel e) { PreviewMediaElement(e); };
        }

        private void OnEditorSelectionChanged()
        {
            BuildInspector();
            UpdateStatus();
        }

        private void OnEditorGeometryChanged()
        {
            SyncInspectorGeometry();
            UpdateStatus();
        }

        private void OnEditorGeometryFinished()
        {
            MarkDirty();
            SyncInspectorGeometry();
            RefreshCurrentThumbnail();
            UpdateStatus();
            UpdateEmptyHint();
        }

        private void OnEditorBeforeTextCommit(ElementModel e)
        {
            PushUndo();
        }

        private void OnEditorTextCommitted(ElementModel e, string oldText)
        {
            _freshTextId = null;
            SlideModel slide = CurrentSlide;
            if (slide == null) return;

            if (IsInvisibleEmptyText(e) && slide.Elements.Contains(e))
            {
                slide.Elements.Remove(e);
                RemoveAnimationsForElement(slide, e.Id);
                MarkDirty();
                _editor.Reload(_pres, slide, null);
                RefreshCurrentThumbnail();
                UpdateEmptyHint();
                BuildInspector();
                UpdateStatus();
                return;
            }

            MarkDirty();
            RefreshCurrentThumbnail();
            UpdateEmptyHint();
            if (_inspectorElement == e) SyncInspectorTextContent();
            UpdateStatus();
        }

        private void OnEditorTextEditEnded(ElementModel e)
        {
            if (_freshTextId == null || e == null || e.Id != _freshTextId) return;
            _freshTextId = null;
            SlideModel slide = CurrentSlide;
            if (slide == null) return;
            if (IsInvisibleEmptyText(e) && slide.Elements.Contains(e))
            {
                slide.Elements.Remove(e);
                RemoveAnimationsForElement(slide, e.Id);
                if (_undoStack.Count > 0) _undoStack.RemoveAt(_undoStack.Count - 1);
                _dirty = _freshTextDirtyBefore;
                _editor.SetTool(EditorTool.Select);
                _editor.Reload(_pres, slide, null);
                SyncToolButtons();
                RefreshCurrentThumbnail();
                UpdateEmptyHint();
                BuildInspector();
                UpdateStatus();
                UpdateDocumentChrome();
            }
        }

        private void OnEditorInsertRequested(InsertRequest req)
        {
            if (req == null) return;
            ElementModel e = CreateInsertedElement(req);
            if (e == null) return;
            InsertNewElement(e, e.Kind == ElementKind.Text);
        }

        private ElementModel CreateInsertedElement(InsertRequest req)
        {
            ElementModel e = new ElementModel();
            e.Kind = req.Kind;
            e.X = req.X;
            e.Y = req.Y;
            e.W = req.W;
            e.H = req.H;
            e.FlipH = req.FlipH;
            e.FlipV = req.FlipV;

            if (req.Kind == ElementKind.Text)
            {
                e.Fill = "";
                e.Stroke = "#334155";
                e.StrokeWidth = 0;
                e.Text = "";
                e.FontFamily = "Microsoft YaHei";
                e.FontSize = 24;
                e.TextColor = "#1F2937";
                e.HAlign = HAlign.Left;
                e.VAlign = VAlign.Top;
            }
            else if (req.Kind == ElementKind.Line)
            {
                e.Fill = "";
                e.Stroke = "#334155";
                e.StrokeWidth = 2;
            }
            else
            {
                e.Fill = "#DCEBFF";
                e.Stroke = "#5B8DEF";
                e.StrokeWidth = 1.5;
                e.Text = "";
                e.FontFamily = "Microsoft YaHei";
                e.FontSize = 20;
                e.TextColor = "#1F2937";
                e.HAlign = HAlign.Center;
                e.VAlign = VAlign.Middle;
            }
            return e;
        }

        private void InsertNewElement(ElementModel e, bool startTextEditing)
        {
            SlideModel slide = CurrentSlide;
            if (slide == null) return;
            bool wasDirty = _dirty;
            _freshTextId = null;
            PushUndo();
            slide.Elements.Add(e);
            MarkDirty();

            _editor.Reload(_pres, slide, null);
            _editor.SetTool(EditorTool.Select);
            _currentTool = EditorTool.Select;
            SyncToolButtons();
            UpdateToolHint();
            _editor.SelectElement(e);
            RefreshCurrentThumbnail();
            UpdateEmptyHint();
            UpdateStatus();

            if (startTextEditing)
            {
                _freshTextId = e.Id;
                _freshTextDirtyBefore = wasDirty;
                _editor.BeginTextEdit(e);
            }
        }

        // ------------------------------------------------------------------
        // Undo / redo
        // ------------------------------------------------------------------

        private UndoSnapshot CaptureSnapshot()
        {
            UndoSnapshot snap = new UndoSnapshot();
            snap.Presentation = _pres.Clone();
            snap.SlideIndex = _slideIndex;
            ElementModel sel = _editor.SelectedElement;
            snap.SelectedId = sel == null ? null : sel.Id;
            return snap;
        }

        private void PushUndo()
        {
            if (_editor != null && _editor.IsEditingText) _editor.CommitTextEdit();
            _undoStack.Add(CaptureSnapshot());
            if (_undoStack.Count > UndoLimit) _undoStack.RemoveAt(0);
            _redoStack.Clear();
            UpdateDocumentChrome();
        }

        private void Undo()
        {
            if (_editor.IsEditingText) _editor.CommitTextEdit();
            if (_undoStack.Count == 0) return;
            _redoStack.Add(CaptureSnapshot());
            UndoSnapshot snap = _undoStack[_undoStack.Count - 1];
            _undoStack.RemoveAt(_undoStack.Count - 1);
            RestoreSnapshot(snap);
        }

        private void Redo()
        {
            if (_editor.IsEditingText) _editor.CommitTextEdit();
            if (_redoStack.Count == 0) return;
            _undoStack.Add(CaptureSnapshot());
            UndoSnapshot snap = _redoStack[_redoStack.Count - 1];
            _redoStack.RemoveAt(_redoStack.Count - 1);
            RestoreSnapshot(snap);
        }

        private void RestoreSnapshot(UndoSnapshot snap)
        {
            _freshTextId = null;
            _pres = snap.Presentation;
            _slideIndex = Math.Max(0, Math.Min(_pres.Slides.Count - 1, snap.SlideIndex));
            _dirty = true;
            _currentTool = EditorTool.Select;
            _editor.SetTool(EditorTool.Select);
            _editor.Reload(_pres, CurrentSlide, snap.SelectedId);
            SyncToolButtons();
            RebuildSlideList();
            BuildInspector();
            UpdateEmptyHint();
            UpdateStatus();
            UpdateDocumentChrome();
        }

        // ------------------------------------------------------------------
        // Toolbar / tools / commands
        // ------------------------------------------------------------------

        private void OnToolButtonClick(object sender, RoutedEventArgs e)
        {
            ToggleButton b = sender as ToggleButton;
            if (b == null) return;
            EditorTool tool = (EditorTool)b.Tag;
            SetEditorTool(tool);
        }

        private void SetEditorTool(EditorTool tool)
        {
            if (_editor == null) return;
            if (_editor.IsEditingText) _editor.CommitTextEdit();
            _currentTool = tool;
            _editor.SetTool(tool);
            SyncToolButtons();
            UpdateToolHint();
        }

        private void SyncToolButtons()
        {
            foreach (KeyValuePair<EditorTool, ToggleButton> pair in _toolButtons)
            {
                pair.Value.IsChecked = pair.Key == _currentTool;
            }
        }

        private void UpdateToolHint()
        {
            if (_toolHint == null) return;
            if (_currentTool == EditorTool.Select) _toolHint.Text = "拖动对象移动 · 拖动控制点缩放 · 双击文本或形状编辑内容";
            else if (_currentTool == EditorTool.Text) _toolHint.Text = "单击画布创建文本框，或按住拖拽确定大小";
            else if (_currentTool == EditorTool.Line) _toolHint.Text = "单击插入直线，或按住拖拽绘制任意方向";
            else _toolHint.Text = "单击画布快速插入，或按住拖拽绘制形状";
        }

        private void FocusCanvas()
        {
            if (_editor != null) _editor.Focus();
        }

        private void SelectElementAndEditText(ElementModel e)
        {
            if (e == null || !e.SupportsText) return;
            SetEditorTool(EditorTool.Select);
            _editor.SelectElement(e);
            _editor.BeginTextEdit(e);
        }

        private void DeleteSelectedElement()
        {
            if (_editor == null || _editor.SelectedElement == null) return;
            if (_editor.IsEditingText) _editor.CommitTextEdit();
            ElementModel e = _editor.SelectedElement;
            SlideModel slide = CurrentSlide;
            if (e == null || slide == null) return;
            if (!slide.Elements.Contains(e)) return;
            PushUndo();
            slide.Elements.Remove(e);
            RemoveAnimationsForElement(slide, e.Id);
            MarkDirty();
            _editor.Reload(_pres, slide, null);
            RefreshCurrentThumbnail();
            UpdateEmptyHint();
            BuildInspector();
            UpdateStatus();
        }

        private static void RemoveAnimationsForElement(SlideModel slide, string elementId)
        {
            if (slide == null || string.IsNullOrEmpty(elementId)) return;
            slide.Animations.RemoveAll(delegate(AnimationModel a)
            {
                return a != null && a.TargetElementId == elementId;
            });
        }

        private void DuplicateSelectedElement()
        {
            if (_editor == null || _editor.SelectedElement == null) return;
            if (_editor.IsEditingText) _editor.CommitTextEdit();
            ElementModel e = _editor.SelectedElement;
            SlideModel slide = CurrentSlide;
            if (e == null || slide == null) return;
            int idx = slide.Elements.IndexOf(e);
            if (idx < 0) return;
            PushUndo();
            ElementModel copy = e.CloneWithNewId();
            copy.X = Math.Max(0, Math.Min(_pres.Width - copy.W, copy.X + 16));
            copy.Y = Math.Max(0, Math.Min(_pres.Height - copy.H, copy.Y + 16));
            slide.Elements.Insert(idx + 1, copy);
            MarkDirty();
            _freshTextId = null;
            _editor.SetTool(EditorTool.Select);
            _currentTool = EditorTool.Select;
            SyncToolButtons();
            _editor.Reload(_pres, slide, copy.Id);
            RefreshCurrentThumbnail();
            UpdateEmptyHint();
            BuildInspector();
            UpdateStatus();
        }

        private void NudgeSelected(double dx, double dy)
        {
            ElementModel e = _editor.SelectedElement;
            if (e == null || _pres == null) return;
            if (_editor.IsEditingText) return;
            double nx = Math.Max(0, Math.Min(Math.Max(0, _pres.Width - e.W), e.X + dx));
            double ny = Math.Max(0, Math.Min(Math.Max(0, _pres.Height - e.H), e.Y + dy));
            if (Math.Abs(nx - e.X) < 0.0001 && Math.Abs(ny - e.Y) < 0.0001) return;
            PushUndo();
            e.X = nx;
            e.Y = ny;
            MarkDirty();
            _editor.RefreshSelectedVisual();
            SyncInspectorGeometry();
            RefreshCurrentThumbnail();
            UpdateStatus();
        }

        // ------------------------------------------------------------------
        // Files
        // ------------------------------------------------------------------

        private void CommitPendingEdits()
        {
            if (_editor.IsEditingText) _editor.CommitTextEdit();
            if (!_editor.IsEditingText) Keyboard.ClearFocus();
        }

        private bool ConfirmSaveChanges()
        {
            if (!_dirty) return true;
            MessageBoxResult r = MessageBox.Show(this,
                "是否保存对当前演示文稿的更改？", "轻PPT",
                MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Yes) return SavePresentation();
            if (r == MessageBoxResult.No) return true;
            return false;
        }

        private void NewDocument()
        {
            CommitPendingEdits();
            if (!ConfirmSaveChanges()) return;
            ResetDocument(PresentationModel.CreateBlank(), null);
        }

        private void OpenWithPrompt()
        {
            CommitPendingEdits();
            if (!ConfirmSaveChanges()) return;
            OpenFileDialog dlg = new OpenFileDialog();
            dlg.Title = "打开演示文稿";
            dlg.Filter = "PowerPoint 演示文稿 (*.pptx)|*.pptx";
            dlg.CheckFileExists = true;
            dlg.Multiselect = false;
            if (!string.IsNullOrEmpty(_filePath))
            {
                string dir = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) dlg.InitialDirectory = dir;
            }
            if (dlg.ShowDialog(this) == true) OpenFile(dlg.FileName);
        }

        private void OpenFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            Cursor old = Cursor;
            Cursor = Cursors.Wait;
            try
            {
                PptxLoadResult result = PptxIO.Load(path);
                ResetDocument(result.Presentation, path);
                if (result.Warnings != null && result.Warnings.Count > 0)
                {
                    string msg = "文件已打开，但以下内容未被导入：\n\n";
                    for (int i = 0; i < result.Warnings.Count; i++)
                    {
                        msg += "• " + result.Warnings[i] + "\n";
                    }
                    msg += "\n轻PPT 支持文本、图片和基础形状；建议在 PowerPoint 中检查原稿的复杂内容。";
                    MessageBox.Show(this, msg, "部分内容已简化", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    "无法打开该文件。\n请确认它是未加密的 .pptx 演示文稿。\n\n详细信息：" + ex.Message,
                    "打开失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                Cursor = old;
            }
        }

        private bool SavePresentation()
        {
            CommitPendingEdits();
            if (string.IsNullOrEmpty(_filePath)) return SavePresentationAs();
            return SaveToPath(_filePath);
        }

        private bool SavePresentationAs()
        {
            CommitPendingEdits();
            SaveFileDialog dlg = new SaveFileDialog();
            dlg.Title = "另存为";
            dlg.Filter = "PowerPoint 演示文稿 (*.pptx)|*.pptx";
            dlg.DefaultExt = ".pptx";
            dlg.AddExtension = true;
            dlg.OverwritePrompt = true;
            string suggested = string.IsNullOrEmpty(_filePath) ? "未命名演示文稿.pptx" : Path.GetFileName(_filePath);
            dlg.FileName = suggested;
            if (!string.IsNullOrEmpty(_filePath))
            {
                string dir = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) dlg.InitialDirectory = dir;
            }
            if (dlg.ShowDialog(this) != true) return false;
            string path = dlg.FileName;
            if (!path.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase)) path += ".pptx";
            return SaveToPath(path);
        }

        private bool SaveToPath(string path)
        {
            Cursor old = Cursor;
            Cursor = Cursors.Wait;
            try
            {
                PptxIO.Save(_pres, path);
                _filePath = path;
                _dirty = false;
                _freshTextId = null;
                UpdateDocumentChrome();
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    "保存失败。\n请检查目标文件夹是否可写，或文件是否正被其他程序占用。\n\n详细信息：" + ex.Message,
                    "保存失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            finally
            {
                Cursor = old;
            }
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_editor != null && _editor.IsEditingText) _editor.CommitTextEdit();
            if (!ConfirmSaveChanges()) e.Cancel = true;
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            string pending = Tag as string;
            if (!string.IsNullOrEmpty(pending))
            {
                Tag = null;
                if (File.Exists(pending)) OpenFile(pending);
            }
            FocusCanvas();
        }

        private void OnWindowDragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0) e.Effects = DragDropEffects.Copy;
                else e.Effects = DragDropEffects.None;
                e.Handled = true;
            }
        }

        private void OnWindowDrop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;
            string path = files[0];
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".pptx")
            {
                CommitPendingEdits();
                if (!ConfirmSaveChanges()) return;
                OpenFile(path);
            }
            else if (IsSupportedImageExtension(ext))
            {
                InsertImageFromFile(path, true);
            }
            else if (MediaUtil.IsVideoExtension(ext))
            {
                InsertMediaFromPath(path, true);
            }
            else if (MediaUtil.IsAudioExtension(ext))
            {
                InsertMediaFromPath(path, false);
            }
            e.Handled = true;
        }

        // ------------------------------------------------------------------
        // Images
        // ------------------------------------------------------------------

        private static bool IsSupportedImageExtension(string ext)
        {
            ext = (ext ?? "").ToLowerInvariant();
            return ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".gif" ||
                   ext == ".bmp" || ext == ".tif" || ext == ".tiff" || ext == ".ico";
        }

        private string ShowImagePicker()
        {
            OpenFileDialog dlg = new OpenFileDialog();
            dlg.Title = "选择图片";
            dlg.Filter = "图片文件 (*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.tif;*.tiff)|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.tif;*.tiff|所有文件 (*.*)|*.*";
            dlg.CheckFileExists = true;
            dlg.Multiselect = false;
            if (!string.IsNullOrEmpty(_lastImageDir) && Directory.Exists(_lastImageDir))
                dlg.InitialDirectory = _lastImageDir;
            else
            {
                string pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                if (!string.IsNullOrEmpty(pictures) && Directory.Exists(pictures)) dlg.InitialDirectory = pictures;
            }
            if (dlg.ShowDialog(this) != true) return null;
            return dlg.FileName;
        }

        private void ChooseAndInsertImage()
        {
            string path = ShowImagePicker();
            if (path == null) return;
            _lastImageDir = Path.GetDirectoryName(path);
            InsertImageFromFile(path, false);
        }

        private void InsertImageFromFile(string path, bool atDrop)
        {
            byte[] bytes;
            try { bytes = File.ReadAllBytes(path); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法读取图片：" + ex.Message, "图片", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            byte[] normalized;
            string ext;
            int pxW, pxH;
            if (!ImageUtil.TryNormalize(bytes, out normalized, out ext, out pxW, out pxH))
            {
                MessageBox.Show(this,
                    "无法读取该图片。\n请选择 PNG、JPG、GIF、BMP 或 TIFF 格式的图片。",
                    "不支持的图片", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (_editor.IsEditingText) _editor.CommitTextEdit();
            SlideModel slide = CurrentSlide;
            if (slide == null) return;

            double maxW = Math.Max(40, _pres.Width * 0.58);
            double maxH = Math.Max(40, _pres.Height * 0.58);
            double scale = Math.Min(1.0, Math.Min(maxW / pxW, maxH / pxH));
            double w = Math.Max(8, pxW * scale);
            double h = Math.Max(8, pxH * scale);

            ElementModel e = new ElementModel();
            e.Kind = ElementKind.Image;
            e.ImageData = normalized;
            e.ImageExt = ext;
            e.W = w;
            e.H = h;
            e.Fill = "";
            e.StrokeWidth = 0;
            if (atDrop)
            {
                // Insert near the centre; the drop position is already close.
                e.X = Math.Max(0, (_pres.Width - w) / 2);
                e.Y = Math.Max(0, (_pres.Height - h) / 2);
            }
            else
            {
                e.X = Math.Max(0, (_pres.Width - w) / 2);
                e.Y = Math.Max(0, (_pres.Height - h) / 2);
            }
            InsertNewElement(e, false);
        }

        // ------------------------------------------------------------------
        // Video, audio and charts
        // ------------------------------------------------------------------

        private string ShowMediaPicker(bool video)
        {
            OpenFileDialog dlg = new OpenFileDialog();
            dlg.Title = video ? "选择视频" : "选择音频";
            dlg.Filter = video ? MediaUtil.GetVideoDialogFilter() : MediaUtil.GetAudioDialogFilter();
            dlg.CheckFileExists = true;
            dlg.Multiselect = false;
            try
            {
                string folder = Environment.GetFolderPath(video ? Environment.SpecialFolder.MyVideos : Environment.SpecialFolder.MyMusic);
                if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder)) dlg.InitialDirectory = folder;
            }
            catch { }
            if (dlg.ShowDialog(this) != true) return null;
            return dlg.FileName;
        }

        private void ChooseAndInsertVideo()
        {
            if (_editor.IsEditingText) _editor.CommitTextEdit();
            string path = ShowMediaPicker(true);
            if (path == null) return;
            InsertMediaFromPath(path, true);
        }

        private void ChooseAndInsertAudio()
        {
            if (_editor.IsEditingText) _editor.CommitTextEdit();
            string path = ShowMediaPicker(false);
            if (path == null) return;
            InsertMediaFromPath(path, false);
        }

        private void InsertMediaFromPath(string path, bool video)
        {
            if (string.IsNullOrEmpty(path)) return;
            string ext = MediaUtil.NormalizeExt(Path.GetExtension(path));
            bool valid = video ? MediaUtil.IsVideoExtension(ext) : MediaUtil.IsAudioExtension(ext);
            if (!valid)
            {
                MessageBox.Show(this, video
                    ? "不支持的视频格式。请使用 MP4、WMV、AVI、MOV 或 M4V。"
                    : "不支持的音频格式。请使用 MP3、WAV、WMA、M4A 或 AAC。",
                    "媒体", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try
            {
                long length = new FileInfo(path).Length;
                if (length > 350L * 1024 * 1024)
                {
                    MessageBox.Show(this, "媒体文件超过 350 MB，嵌入后会让演示文稿非常大，已取消插入。",
                        "媒体", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }
            catch { }
            byte[] bytes;
            try { bytes = File.ReadAllBytes(path); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法读取媒体文件：" + ex.Message, "媒体", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (_editor.IsEditingText) _editor.CommitTextEdit();
            if (_pres == null || CurrentSlide == null) return;

            ElementModel e = new ElementModel();
            e.Kind = video ? ElementKind.Video : ElementKind.Audio;
            e.MediaData = bytes;
            e.MediaExt = ext;
            e.MediaName = Path.GetFileName(path);
            e.AutoPlay = false;
            e.Loop = false;
            e.Fill = "";
            e.StrokeWidth = 0;
            if (video)
            {
                e.W = Math.Min(480, _pres.Width * 0.55);
                e.H = e.W * 9.0 / 16.0;
                double maxH = _pres.Height * 0.65;
                if (e.H > maxH)
                {
                    e.H = maxH;
                    e.W = e.H * 16.0 / 9.0;
                }
            }
            else
            {
                e.W = Math.Min(300, _pres.Width * 0.5);
                e.H = Math.Min(84, Math.Max(52, _pres.Height * 0.16));
            }
            e.X = Math.Max(0, (_pres.Width - e.W) / 2.0);
            e.Y = Math.Max(0, (_pres.Height - e.H) / 2.0);
            e.ImageData = MediaCardRenderer.RenderToPng(e);
            e.ImageExt = "png";
            InsertNewElement(e, false);
        }

        private ElementModel CreateDefaultChart()
        {
            ElementModel e = new ElementModel();
            e.Kind = ElementKind.Chart;
            e.ChartType = ChartKind.Column;
            e.ChartTitle = "季度数据";
            e.Fill = "";
            e.StrokeWidth = 0;
            e.ChartCategories = new List<string>(new string[] { "Q1", "Q2", "Q3", "Q4" });
            e.ChartSeries = new List<ChartSeries>();
            ChartSeries s1 = new ChartSeries();
            s1.Name = "收入";
            s1.Values = new List<double>(new double[] { 42, 58, 65, 81 });
            e.ChartSeries.Add(s1);
            ChartSeries s2 = new ChartSeries();
            s2.Name = "成本";
            s2.Values = new List<double>(new double[] { 30, 36, 40, 45 });
            e.ChartSeries.Add(s2);
            return e;
        }

        private void ChooseAndInsertChart()
        {
            if (_editor.IsEditingText) _editor.CommitTextEdit();
            if (_pres == null || CurrentSlide == null) return;
            ElementModel e = CreateDefaultChart();
            e.W = Math.Min(520, _pres.Width * 0.58);
            e.H = Math.Min(320, _pres.Height * 0.58);
            e.X = Math.Max(0, (_pres.Width - e.W) / 2.0);
            e.Y = Math.Max(0, (_pres.Height - e.H) / 2.0);

            ChartEditorWindow win = new ChartEditorWindow(e);
            win.Owner = this;
            if (win.ShowDialog() != true) return;
            e.ChartType = win.ResultType;
            e.ChartTitle = win.ResultTitle ?? "";
            e.ChartCategories = win.ResultCategories ?? new List<string>();
            e.ChartSeries = win.ResultSeries ?? new List<ChartSeries>();
            InsertNewElement(e, false);
        }

        // ------------------------------------------------------------------
        // Slideshow
        // ------------------------------------------------------------------

        private void StartShow(int startIndex)
        {
            CommitPendingEdits();
            if (_showWindow != null)
            {
                _showWindow.Activate();
                return;
            }
            if (_pres == null || _pres.Slides.Count == 0) return;
            int idx = Math.Max(0, Math.Min(_pres.Slides.Count - 1, startIndex));
            _showWindow = new SlideshowWindow(_pres, idx);
            _showWindow.Owner = this;
            _showWindow.Closed += delegate
            {
                _showWindow = null;
                Activate();
                FocusCanvas();
            };
            _showWindow.Show();
        }

        // ------------------------------------------------------------------
        // Keyboard shortcuts
        // ------------------------------------------------------------------

        private bool IsTextInputFocused()
        {
            if (_editor.IsEditingText) return true;
            DependencyObject focused = Keyboard.FocusedElement as DependencyObject;
            if (focused == null) return false;
            return focused is TextBox || focused is ComboBox || focused is PasswordBox;
        }

        private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            ModifierKeys mods = Keyboard.Modifiers;
            bool ctrl = (mods & ModifierKeys.Control) == ModifierKeys.Control;
            bool shift = (mods & ModifierKeys.Shift) == ModifierKeys.Shift;
            bool textInput = IsTextInputFocused();

            if (ctrl)
            {
                if (key == Key.S)
                {
                    e.Handled = true;
                    if (shift) SavePresentationAs();
                    else SavePresentation();
                    return;
                }
                if (key == Key.O)
                {
                    e.Handled = true;
                    OpenWithPrompt();
                    return;
                }
                if (key == Key.N)
                {
                    e.Handled = true;
                    NewDocument();
                    return;
                }
                if (!textInput)
                {
                    if (key == Key.Z && !shift)
                    {
                        e.Handled = true;
                        Undo();
                        return;
                    }
                    if (key == Key.Y || (key == Key.Z && shift))
                    {
                        e.Handled = true;
                        Redo();
                        return;
                    }
                    if (key == Key.D)
                    {
                        e.Handled = true;
                        DuplicateSelectedElement();
                        return;
                    }
                }
                return;
            }

            if (key == Key.F5)
            {
                e.Handled = true;
                StartShow(shift ? _slideIndex : 0);
                return;
            }

            if (textInput) return;

            if (key == Key.Delete || key == Key.Back)
            {
                e.Handled = true;
                DeleteSelectedElement();
                return;
            }
            if (key == Key.F2)
            {
                ElementModel sel = _editor.SelectedElement;
                if (sel != null && sel.SupportsText)
                {
                    e.Handled = true;
                    SelectElementAndEditText(sel);
                }
                return;
            }
            if (key == Key.Escape)
            {
                if (_editor.SelectedElement != null)
                {
                    _editor.ClearSelection();
                    e.Handled = true;
                }
                else if (_currentTool != EditorTool.Select)
                {
                    SetEditorTool(EditorTool.Select);
                    e.Handled = true;
                }
                return;
            }
            if (key == Key.PageDown)
            {
                if (_slideIndex < _pres.Slides.Count - 1)
                {
                    SelectSlide(_slideIndex + 1);
                    e.Handled = true;
                }
                return;
            }
            if (key == Key.PageUp)
            {
                if (_slideIndex > 0)
                {
                    SelectSlide(_slideIndex - 1);
                    e.Handled = true;
                }
                return;
            }
            if (key == Key.Left || key == Key.Right || key == Key.Up || key == Key.Down)
            {
                if (_editor.SelectedElement != null)
                {
                    double step = shift ? 10 : 1;
                    if (key == Key.Left) NudgeSelected(-step, 0);
                    else if (key == Key.Right) NudgeSelected(step, 0);
                    else if (key == Key.Up) NudgeSelected(0, -step);
                    else NudgeSelected(0, step);
                    e.Handled = true;
                }
                return;
            }
        }
    }
}
