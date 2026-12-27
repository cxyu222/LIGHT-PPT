using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace LightPPT
{
    public partial class MainWindow
    {
        private enum InspectorTab { Properties, Animation }

        private InspectorTab _inspectorTab = InspectorTab.Properties;
        private bool _tabSyncing;
        private ToggleButton _tabPropertiesButton, _tabAnimationButton;
        private ElementModel _inspectorElement;
        private bool _inspectorSyncing;
        private bool _inspectorTextUndoPushed;
        private TextBox _insX, _insY, _insW, _insH, _insStrokeWidth, _insTextContent;
        private ComboBox _fontCombo, _fontSizeCombo;
        private ToggleButton _boldToggle, _italicToggle, _underlineToggle;
        private ToggleButton _alignLeft, _alignCenter, _alignRight;
        private ToggleButton _valignTop, _valignMiddle, _valignBottom;
        private ColorButton _textColorButton, _fillColorButton, _strokeColorButton, _slideBgButton;
        private ToggleButton _aspectWideButton, _aspectStandardButton;
        private TextBlock _slideSizeCaption;
        private ComboBox _slideTransitionCombo, _slideTransitionSpeedCombo;
        private Button _replaceImageButton;

        private ComboBox _animEffectCombo, _animTriggerCombo;
        private TextBox _animDurationBox;
        private ComboBox _fxEffectCombo, _fxTriggerCombo;
        private TextBox _fxDurationBox;
        private Button _animPreviewButton;

        private static readonly string[] ObjectAnimationNames = new string[]
        {
            "出现", "淡入", "飞入：从左", "飞入：从右", "飞入：从上", "飞入：从下",
            "放大进入", "脉冲（强调）", "旋转（强调）", "淡出", "缩小退出", "动作路径（向右）"
        };
        private static readonly AnimationEffect[] ObjectAnimationValues = new AnimationEffect[]
        {
            AnimationEffect.Appear, AnimationEffect.FadeIn, AnimationEffect.FlyInLeft, AnimationEffect.FlyInRight,
            AnimationEffect.FlyInTop, AnimationEffect.FlyInBottom, AnimationEffect.ZoomIn, AnimationEffect.Pulse,
            AnimationEffect.Spin, AnimationEffect.FadeOut, AnimationEffect.ZoomOut, AnimationEffect.MotionPath
        };
        private static readonly string[] SpecialEffectNames = new string[] { "满屏烟花", "彩纸雨" };
        private static readonly AnimationEffect[] SpecialEffectValues = new AnimationEffect[]
        {
            AnimationEffect.Fireworks, AnimationEffect.Confetti
        };

        private static List<string> _cachedFontNames;
        private static readonly double[] FontSizePresets = new double[]
        {
            6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 18, 20, 22, 24, 26, 28, 30, 32,
            36, 40, 44, 48, 54, 60, 66, 72, 80, 88, 96, 108, 120, 144, 180, 200
        };

        private static string GetKindLabel(ElementKind kind)
        {
            switch (kind)
            {
                case ElementKind.Text: return "文本框";
                case ElementKind.Rect: return "矩形";
                case ElementKind.RoundedRect: return "圆角矩形";
                case ElementKind.Ellipse: return "椭圆";
                case ElementKind.Triangle: return "三角形";
                case ElementKind.Line: return "直线";
                case ElementKind.Image: return "图片";
                case ElementKind.Video: return "视频";
                case ElementKind.Audio: return "音频";
                case ElementKind.Chart: return "图表";
                default: return "对象";
            }
        }

        // ------------------------------------------------------------------
        // Inspector construction
        // ------------------------------------------------------------------

        private void ResetInspectorFields()
        {
            _inspectorElement = null;
            _inspectorTextUndoPushed = false;
            _insX = _insY = _insW = _insH = null;
            _insStrokeWidth = null;
            _insTextContent = null;
            _fontCombo = null;
            _fontSizeCombo = null;
            _boldToggle = _italicToggle = _underlineToggle = null;
            _alignLeft = _alignCenter = _alignRight = null;
            _valignTop = _valignMiddle = _valignBottom = null;
            _textColorButton = _fillColorButton = _strokeColorButton = _slideBgButton = null;
            _aspectWideButton = _aspectStandardButton = null;
            _slideSizeCaption = null;
            _slideTransitionCombo = _slideTransitionSpeedCombo = null;
            _replaceImageButton = null;
            _animEffectCombo = _animTriggerCombo = null;
            _animDurationBox = null;
            _fxEffectCombo = _fxTriggerCombo = null;
            _fxDurationBox = null;
            _animPreviewButton = null;
        }

        private void BuildInspector()
        {
            if (_inspectorStack == null) return;
            _inspectorSyncing = true;
            try
            {
                _inspectorStack.Children.Clear();
                ResetInspectorFields();
                ElementModel e = _editor.SelectedElement;
                _inspectorElement = e;
                if (_inspectorTab == InspectorTab.Animation)
                {
                    BuildAnimationInspector();
                }
                else if (e == null)
                {
                    BuildSlideInspector();
                }
                else
                {
                    BuildElementInspector(e);
                }
            }
            finally
            {
                _inspectorSyncing = false;
            }
        }

        private void AddInspectorHeading(string title, string hint)
        {
            TextBlock t = new TextBlock();
            t.Text = title;
            t.FontSize = 17;
            t.FontWeight = FontWeights.Bold;
            t.Foreground = Ui.TextPrimary;
            _inspectorStack.Children.Add(t);

            TextBlock h = new TextBlock();
            h.Text = hint;
            h.FontSize = 11.5;
            h.Foreground = Ui.TextSecondary;
            h.TextWrapping = TextWrapping.Wrap;
            h.Margin = new Thickness(0, 3, 0, 0);
            _inspectorStack.Children.Add(h);
        }

        private void AddInspectorSection(string title)
        {
            TextBlock t = new TextBlock();
            t.Text = title;
            t.FontSize = 11.5;
            t.FontWeight = FontWeights.SemiBold;
            t.Foreground = BrushUtil.GetBrush("#7B8798");
            t.Margin = new Thickness(0, 16, 0, 8);
            _inspectorStack.Children.Add(t);
        }

        private void AddInspectorRow(string label, FrameworkElement control)
        {
            Grid row = new Grid();
            row.Margin = new Thickness(0, 0, 0, 8);
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            TextBlock lbl = new TextBlock();
            lbl.Text = label;
            lbl.FontSize = 12;
            lbl.Foreground = BrushUtil.GetBrush("#52627A");
            lbl.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(lbl, 0);
            row.Children.Add(lbl);
            Grid.SetColumn(control, 1);
            row.Children.Add(control);
            _inspectorStack.Children.Add(row);
        }

        private void AddMutedHint(string text, Thickness margin)
        {
            TextBlock t = new TextBlock();
            t.Text = text;
            t.FontSize = 11.5;
            t.Foreground = Ui.TextSecondary;
            t.TextWrapping = TextWrapping.Wrap;
            t.Margin = margin;
            _inspectorStack.Children.Add(t);
        }

        private void AddTipsCard()
        {
            Border card = new Border();
            card.Background = BrushUtil.GetBrush("#F6F8FC");
            card.CornerRadius = new CornerRadius(9);
            card.Padding = new Thickness(12, 10, 12, 10);
            card.Margin = new Thickness(0, 18, 0, 0);
            StackPanel sp = new StackPanel();
            TextBlock title = new TextBlock();
            title.Text = "小贴士";
            title.FontSize = 12;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = BrushUtil.GetBrush("#52627A");
            title.Margin = new Thickness(0, 0, 0, 5);
            sp.Children.Add(title);
            string[] tips = new string[]
            {
                "双击文本或形状可直接编辑文字，Esc 取消。",
                "方向键微调 1 pt，Shift + 方向键移动 10 pt。",
                "F5 从头放映，Shift + F5 从当前页放映。",
                "保存为标准 .pptx，可在 PowerPoint 或 WPS 中继续编辑。"
            };
            for (int i = 0; i < tips.Length; i++)
            {
                TextBlock t = new TextBlock();
                t.Text = "• " + tips[i];
                t.FontSize = 11.5;
                t.Foreground = Ui.TextSecondary;
                t.TextWrapping = TextWrapping.Wrap;
                t.Margin = new Thickness(0, 0, 0, 3);
                sp.Children.Add(t);
            }
            card.Child = sp;
            _inspectorStack.Children.Add(card);
        }

        private void BuildSlideInspector()
        {
            AddInspectorHeading("幻灯片", "当前未选中对象，可设置这一页的版式、背景与页面切换。");

            AddInspectorSection("版式");
            Grid aspect = new Grid();
            aspect.Margin = new Thickness(0, 0, 0, 8);
            aspect.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            aspect.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _aspectWideButton = MakeAspectButton("16:9 宽屏", "切换为宽屏 16:9 版式");
            _aspectWideButton.Margin = new Thickness(0, 0, 4, 0);
            _aspectWideButton.Click += OnAspectButtonClick;
            Grid.SetColumn(_aspectWideButton, 0);
            aspect.Children.Add(_aspectWideButton);

            _aspectStandardButton = MakeAspectButton("4:3 标准", "切换为标准 4:3 版式");
            _aspectStandardButton.Margin = new Thickness(4, 0, 0, 0);
            _aspectStandardButton.Click += OnAspectButtonClick;
            Grid.SetColumn(_aspectStandardButton, 1);
            aspect.Children.Add(_aspectStandardButton);
            _inspectorStack.Children.Add(aspect);

            _slideSizeCaption = new TextBlock();
            _slideSizeCaption.FontSize = 11.5;
            _slideSizeCaption.Foreground = Ui.TextSecondary;
            _slideSizeCaption.Margin = new Thickness(0, 0, 0, 2);
            _slideSizeCaption.TextWrapping = TextWrapping.Wrap;
            _inspectorStack.Children.Add(_slideSizeCaption);
            SyncAspectButtons();
            AddMutedHint("切换版式时，所有页面会等比缩放并居中，形状和图片不会变形。", new Thickness(0, 4, 0, 0));

            AddInspectorSection("背景");
            _slideBgButton = new ColorButton();
            _slideBgButton.AllowTransparent = false;
            _slideBgButton.SetColorSilently(CurrentSlide == null ? "#FFFFFF" : CurrentSlide.Background);
            _slideBgButton.ColorChanged += OnSlideBackgroundChanged;
            AddInspectorRow("颜色", _slideBgButton);
            AddMutedHint("背景色只应用到当前幻灯片。", new Thickness(0, 0, 0, 0));

            AddInspectorSection("页面切换");
            _slideTransitionCombo = new ComboBox();
            _slideTransitionCombo.Style = Ui.ComboBoxStyle;
            _slideTransitionCombo.ItemsSource = SlideTransitionCatalog.EffectNames;
            _slideTransitionCombo.MaxDropDownHeight = 360;
            _slideTransitionCombo.SelectedIndex = CurrentSlide == null
                ? 0
                : SlideTransitionCatalog.ValueIndex(CurrentSlide.TransitionEffect);
            _slideTransitionCombo.SelectionChanged += OnSlideTransitionChanged;
            AddInspectorRow("效果", _slideTransitionCombo);

            _slideTransitionSpeedCombo = new ComboBox();
            _slideTransitionSpeedCombo.Style = Ui.ComboBoxStyle;
            _slideTransitionSpeedCombo.ItemsSource = SlideTransitionCatalog.SpeedNames;
            _slideTransitionSpeedCombo.SelectedIndex = CurrentSlide == null
                ? 1
                : SlideTransitionCatalog.NearestSpeedIndex(CurrentSlide.TransitionDurationMs);
            _slideTransitionSpeedCombo.SelectionChanged += OnSlideTransitionSpeedChanged;
            AddInspectorRow("速度", _slideTransitionSpeedCombo);
            AddMutedHint("切换用于放映进入这一页时；WPS 原生但未列出的切换会作为“其他原生切换”保留。",
                new Thickness(0, 2, 0, 0));

            AddTipsCard();
        }

        private ToggleButton MakeAspectButton(string text, string tooltip)
        {
            ToggleButton b = new ToggleButton();
            b.Content = text;
            b.Style = Ui.ToolToggleStyle;
            b.Height = 34;
            b.Padding = new Thickness(4, 2, 4, 2);
            b.FontSize = 12;
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            b.HorizontalContentAlignment = HorizontalAlignment.Center;
            ToolTipService.SetToolTip(b, tooltip);
            return b;
        }

        private void SyncAspectButtons()
        {
            if (_slideSizeCaption == null || _pres == null) return;
            bool wide = Math.Abs(_pres.Width - 960) < 0.5 && Math.Abs(_pres.Height - 540) < 0.5;
            bool standard = Math.Abs(_pres.Width - 720) < 0.5 && Math.Abs(_pres.Height - 540) < 0.5;
            if (_aspectWideButton != null) _aspectWideButton.IsChecked = wide;
            if (_aspectStandardButton != null) _aspectStandardButton.IsChecked = standard;
            string label;
            if (wide) label = "16:9 宽屏";
            else if (standard) label = "4:3 标准";
            else label = "自定义";
            _slideSizeCaption.Text = string.Format("当前尺寸：{0} × {1} pt（{2}）",
                FormatFigure(_pres.Width), FormatFigure(_pres.Height), label);
        }

        private void OnAspectButtonClick(object sender, RoutedEventArgs e)
        {
            if (_inspectorSyncing) return;
            ToggleButton b = sender as ToggleButton;
            if (b == null) return;
            if (b.IsChecked != true)
            {
                SyncAspectButtons();
                return;
            }
            double w = b == _aspectWideButton ? 960 : 720;
            ChangeSlideSize(w, 540);
        }

        private void ChangeSlideSize(double width, double height)
        {
            if (_pres == null) return;
            if (Math.Abs(_pres.Width - width) < 0.5 && Math.Abs(_pres.Height - height) < 0.5)
            {
                SyncAspectButtons();
                return;
            }
            if (_editor.IsEditingText) _editor.CommitTextEdit();
            // "Ensure fit": scale all content uniformly and centre it, so shapes
            // and pictures never get stretched out of proportion.
            double uniform = Math.Min(width / _pres.Width, height / _pres.Height);
            double offsetX = (width - _pres.Width * uniform) / 2.0;
            double offsetY = (height - _pres.Height * uniform) / 2.0;
            string selectedId = _editor.SelectedElement == null ? null : _editor.SelectedElement.Id;
            PushUndo();
            for (int s = 0; s < _pres.Slides.Count; s++)
            {
                SlideModel slide = _pres.Slides[s];
                for (int i = 0; i < slide.Elements.Count; i++)
                {
                    ElementModel e = slide.Elements[i];
                    e.X = offsetX + e.X * uniform;
                    e.Y = offsetY + e.Y * uniform;
                    e.W *= uniform;
                    e.H *= uniform;
                    e.PadLeft *= uniform;
                    e.PadRight *= uniform;
                    e.PadTop *= uniform;
                    e.PadBottom *= uniform;
                    e.StrokeWidth *= uniform;
                    e.FontSize = Math.Max(4, Math.Min(400, e.FontSize * uniform));
                }
            }
            _pres.Width = width;
            _pres.Height = height;
            _freshTextId = null;
            MarkDirty();
            _editor.Reload(_pres, CurrentSlide, selectedId);
            RebuildSlideList();
            BuildInspector();
            UpdateEmptyHint();
            UpdateStatus();
        }

        private void OnSlideBackgroundChanged(object sender, EventArgs e)
        {
            if (_inspectorSyncing || CurrentSlide == null) return;
            ColorButton btn = sender as ColorButton;
            if (btn == null) return;
            string color = btn.SelectedColor;
            if (string.IsNullOrEmpty(color) || color == CurrentSlide.Background) return;
            if (_editor.IsEditingText) _editor.CommitTextEdit();
            string selectedId = _editor.SelectedElement == null ? null : _editor.SelectedElement.Id;
            PushUndo();
            CurrentSlide.Background = color;
            MarkDirty();
            _editor.Reload(_pres, CurrentSlide, selectedId);
            RefreshCurrentThumbnail();
            UpdateEmptyHint();
            UpdateStatus();
        }

        private void OnSlideTransitionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_inspectorSyncing || CurrentSlide == null || _slideTransitionCombo == null) return;
            int index = _slideTransitionCombo.SelectedIndex;
            if (index < 0 || index >= SlideTransitionCatalog.EffectValues.Length) return;
            string value = SlideTransitionCatalog.EffectValues[index];
            if (string.Equals(CurrentSlide.TransitionEffect ?? "", value, StringComparison.OrdinalIgnoreCase)) return;
            PushUndo();
            CurrentSlide.TransitionEffect = value;
            if (!string.Equals(value, SlideTransitionCatalog.Other, StringComparison.OrdinalIgnoreCase))
                CurrentSlide.TransitionRawEffect = "";
            MarkDirty();
            UpdateStatus();
        }

        private void OnSlideTransitionSpeedChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_inspectorSyncing || CurrentSlide == null || _slideTransitionSpeedCombo == null) return;
            int index = _slideTransitionSpeedCombo.SelectedIndex;
            if (index < 0 || index >= SlideTransitionCatalog.SpeedValues.Length) return;
            int value = SlideTransitionCatalog.SpeedValues[index];
            if (CurrentSlide.TransitionDurationMs == value) return;
            PushUndo();
            CurrentSlide.TransitionDurationMs = value;
            MarkDirty();
            UpdateStatus();
        }

        private void BuildElementInspector(ElementModel e)
        {
            string hint;
            if (e.Kind == ElementKind.Image) hint = "拖动控制点可调整图片大小，也可以在下方更换图片。";
            else if (e.Kind == ElementKind.Chart) hint = "双击图表可编辑图表类型与数据，也可以使用下方按钮。";
            else if (e.Kind == ElementKind.Video) hint = "双击可预览播放；在放映时点击画面播放或暂停。";
            else if (e.Kind == ElementKind.Audio) hint = "双击可预览播放；在放映时点击音频卡片播放或暂停。";
            else if (e.Kind == ElementKind.Line) hint = "拖动两个端点可调整直线方向与长度。";
            else if (e.SupportsText) hint = "双击画布中的对象可直接编辑文字，也可在下方修改。";
            else hint = "拖动对象或控制点调整位置和大小。";
            AddInspectorHeading(GetKindLabel(e.Kind), hint);

            if (e.SupportsText)
            {
                AddInspectorSection("内容");
                AddMutedHint("修改文字会实时同步到画布。", new Thickness(0, 0, 0, 5));
                _insTextContent = new TextBox();
                _insTextContent.Style = Ui.TextBoxStyle;
                _insTextContent.Height = 78;
                _insTextContent.AcceptsReturn = true;
                _insTextContent.TextWrapping = TextWrapping.Wrap;
                _insTextContent.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
                _insTextContent.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                _insTextContent.VerticalContentAlignment = VerticalAlignment.Top;
                _insTextContent.Padding = new Thickness(8, 6, 8, 6);
                _insTextContent.FontSize = 12.5;
                _insTextContent.Text = e.Text ?? "";
                _insTextContent.TextChanged += OnInspectorTextChanged;
                _insTextContent.LostFocus += OnInspectorTextLostFocus;
                _inspectorStack.Children.Add(_insTextContent);
            }
            else if (e.Kind == ElementKind.Image)
            {
                AddInspectorSection("图片");
                _replaceImageButton = new Button();
                _replaceImageButton.Content = "更换图片…";
                _replaceImageButton.Style = Ui.SoftButtonStyle;
                _replaceImageButton.Height = 30;
                _replaceImageButton.Padding = new Thickness(11, 2, 11, 2);
                _replaceImageButton.FontSize = 12;
                _replaceImageButton.HorizontalAlignment = HorizontalAlignment.Left;
                _replaceImageButton.Click += OnReplaceImageClick;
                _inspectorStack.Children.Add(_replaceImageButton);
                AddMutedHint("更换后保持当前对象的位置和大小。", new Thickness(0, 6, 0, 0));
            }
            else if (e.Kind == ElementKind.Chart)
            {
                BuildChartInspector(e);
            }
            else if (e.Kind == ElementKind.Video || e.Kind == ElementKind.Audio)
            {
                BuildMediaInspector(e);
            }

            if (e.SupportsText) BuildTextStyleInspector(e);

            if (e.Kind == ElementKind.Line) BuildLineInspector(e);
            else if (e.SupportsText || e.IsShape) BuildAppearanceInspector(e);

            BuildGeometryInspector(e);
            BuildLayerInspector(e);
        }

        // ------------------------------------------------------------------
        // Chart / media inspector sections
        // ------------------------------------------------------------------

        private void BuildChartInspector(ElementModel e)
        {
            AddInspectorSection("图表");
            Button edit = new Button();
            edit.Content = "编辑图表数据…";
            edit.Style = Ui.SoftButtonStyle;
            edit.Height = 30;
            edit.Padding = new Thickness(11, 2, 11, 2);
            edit.FontSize = 12;
            edit.HorizontalAlignment = HorizontalAlignment.Left;
            edit.Click += delegate { EditChartElement(e); };
            _inspectorStack.Children.Add(edit);
            string summary = string.Format("{0} · {1} 个类别 · {2} 个系列",
                AnimationLabels.ChartName(e.ChartType),
                e.ChartCategories == null ? 0 : e.ChartCategories.Count,
                e.ChartSeries == null ? 0 : e.ChartSeries.Count);
            AddMutedHint(summary, new Thickness(0, 6, 0, 0));
            AddMutedHint("图表在轻PPT内可以继续编辑；保存到 .pptx 时会同时保存一张静态图片供 PowerPoint / WPS 显示。",
                new Thickness(0, 4, 0, 0));
        }

        private void BuildMediaInspector(ElementModel e)
        {
            bool video = e.Kind == ElementKind.Video;
            AddInspectorSection(video ? "视频" : "音频");
            if (!string.IsNullOrEmpty(e.MediaName))
            {
                AddMutedHint(e.MediaName, new Thickness(0, 0, 0, 6));
            }
            else
            {
                AddMutedHint(video ? "已插入视频" : "已插入音频", new Thickness(0, 0, 0, 6));
            }

            StackPanel actions = new StackPanel();
            actions.Orientation = Orientation.Horizontal;
            actions.Margin = new Thickness(0, 0, 0, 8);
            Button preview = new Button();
            preview.Content = "▶ 预览播放";
            preview.Style = Ui.SoftButtonStyle;
            preview.Height = 30;
            preview.Padding = new Thickness(10, 2, 10, 2);
            preview.Margin = new Thickness(0, 0, 8, 0);
            preview.FontSize = 12;
            preview.Click += delegate { PreviewMediaElement(e); };
            actions.Children.Add(preview);
            Button replace = new Button();
            replace.Content = "更换媒体…";
            replace.Style = Ui.SecondaryButtonStyle;
            replace.Height = 30;
            replace.Padding = new Thickness(10, 2, 10, 2);
            replace.FontSize = 12;
            replace.Click += delegate { ReplaceMediaElement(e); };
            actions.Children.Add(replace);
            _inspectorStack.Children.Add(actions);

            StackPanel toggles = new StackPanel();
            toggles.Orientation = Orientation.Horizontal;
            ToggleButton auto = new ToggleButton();
            auto.Content = "自动播放";
            auto.Style = Ui.ToolToggleStyle;
            auto.Height = 30;
            auto.Padding = new Thickness(10, 3, 10, 3);
            auto.Margin = new Thickness(0, 0, 8, 0);
            auto.IsChecked = e.AutoPlay;
            ToolTipService.SetToolTip(auto, "进入幻灯片时自动开始播放");
            auto.Click += delegate
            {
                if (_inspectorSyncing) return;
                bool value = auto.IsChecked == true;
                if (e.AutoPlay == value) return;
                ApplyVisualChange(e, delegate { e.AutoPlay = value; });
            };
            toggles.Children.Add(auto);
            ToggleButton loop = new ToggleButton();
            loop.Content = "循环播放";
            loop.Style = Ui.ToolToggleStyle;
            loop.Height = 30;
            loop.Padding = new Thickness(10, 3, 10, 3);
            loop.IsChecked = e.Loop;
            ToolTipService.SetToolTip(loop, "播放结束后从头重新播放");
            loop.Click += delegate
            {
                if (_inspectorSyncing) return;
                bool value = loop.IsChecked == true;
                if (e.Loop == value) return;
                ApplyVisualChange(e, delegate { e.Loop = value; });
            };
            toggles.Children.Add(loop);
            _inspectorStack.Children.Add(toggles);
            AddMutedHint("播放效果取决于 Windows 的媒体解码器；导出的 .pptx 同时包含 PowerPoint/WPS 原生嵌入媒体与播放计时。双击或在放映中点击媒体区域可播放 / 暂停。",
                new Thickness(0, 8, 0, 0));
        }

        private void EditChartElement(ElementModel e)
        {
            if (e == null || e.Kind != ElementKind.Chart) return;
            if (!IsCurrentSelection(e) && e != _editor.SelectedElement) return;
            ChartEditorWindow win = new ChartEditorWindow(e);
            win.Owner = this;
            if (win.ShowDialog() != true) return;
            PushUndo();
            e.ChartType = win.ResultType;
            e.ChartTitle = win.ResultTitle ?? "";
            e.ChartCategories = win.ResultCategories ?? new List<string>();
            e.ChartSeries = win.ResultSeries ?? new List<ChartSeries>();
            MarkDirty();
            _editor.RefreshSelectedVisual();
            RefreshCurrentThumbnail();
            UpdateStatus();
            if (_inspectorTab == InspectorTab.Properties) BuildInspector();
        }

        private void PreviewMediaElement(ElementModel e)
        {
            if (e == null || !e.IsMedia) return;
            if (e.MediaData == null || e.MediaData.Length == 0)
            {
                MessageBox.Show(this, "这个媒体对象没有可播放的数据。", "轻PPT", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            MediaPreviewWindow win = new MediaPreviewWindow(e);
            win.Owner = this;
            win.ShowDialog();
        }

        private void ReplaceMediaElement(ElementModel e)
        {
            if (e == null || !e.IsMedia || !IsCurrentSelection(e)) return;
            string path = ShowMediaPicker(e.Kind == ElementKind.Video);
            if (path == null) return;
            byte[] bytes;
            try { bytes = File.ReadAllBytes(path); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法读取媒体文件：" + ex.Message, "媒体", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            string ext = MediaUtil.NormalizeExt(Path.GetExtension(path));
            bool valid = e.Kind == ElementKind.Video ? MediaUtil.IsVideoExtension(ext) : MediaUtil.IsAudioExtension(ext);
            if (!valid)
            {
                MessageBox.Show(this, "不支持该媒体格式。", "媒体", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            string name = Path.GetFileName(path);
            ElementModel probe = e.Clone();
            probe.MediaData = bytes;
            probe.MediaExt = ext;
            probe.MediaName = name;
            byte[] poster = MediaCardRenderer.RenderToPng(probe);
            ApplyVisualChange(e, delegate
            {
                e.MediaData = bytes;
                e.MediaExt = ext;
                e.MediaName = name;
                e.ImageData = poster;
                e.ImageExt = "png";
            });
            if (_inspectorTab == InspectorTab.Properties) BuildInspector();
        }

        // ------------------------------------------------------------------
        // Animation inspector
        // ------------------------------------------------------------------

        private void BuildAnimationInspector()
        {
            SlideModel slide = CurrentSlide;
            if (slide == null) return;
            ElementModel target = _editor.SelectedElement;
            _inspectorElement = target;

            AddInspectorHeading("动画与特效", "为选中的对象插入进入 / 强调 / 退出动画，或为整页添加全屏特效。");

            _animPreviewButton = new Button();
            _animPreviewButton.Content = "▶ 预览本页动画";
            _animPreviewButton.Style = Ui.SoftButtonStyle;
            _animPreviewButton.Height = 32;
            _animPreviewButton.Padding = new Thickness(12, 3, 12, 3);
            _animPreviewButton.FontSize = 12;
            _animPreviewButton.HorizontalAlignment = HorizontalAlignment.Left;
            _animPreviewButton.Margin = new Thickness(0, 10, 0, 0);
            _animPreviewButton.Click += delegate { StartShow(_slideIndex); };
            _inspectorStack.Children.Add(_animPreviewButton);
            AddMutedHint("放映时按触发方式播放（单击时 / 与上一动画同时 / 上一动画之后）；本页动画播完后再次单击翻页。", new Thickness(0, 6, 0, 0));

            AddInspectorSection("对象动画");
            if (target == null)
            {
                AddMutedHint("请先在画布上选中一个对象（文本、形状、图片、图表、视频或音频）。", new Thickness(0, 0, 0, 6));
            }
            else
            {
                AddMutedHint("目标：" + DescribeAnimationTargetObject(slide, target), new Thickness(0, 0, 0, 6));
            }

            _animEffectCombo = new ComboBox();
            _animEffectCombo.Style = Ui.ComboBoxStyle;
            _animEffectCombo.ItemsSource = ObjectAnimationNames;
            _animEffectCombo.SelectedIndex = 1;
            _animEffectCombo.MaxDropDownHeight = 320;
            _animEffectCombo.IsEnabled = target != null;
            AddInspectorRow("效果", _animEffectCombo);

            _animTriggerCombo = new ComboBox();
            _animTriggerCombo.Style = Ui.ComboBoxStyle;
            _animTriggerCombo.ItemsSource = new string[] { "单击时", "与上一动画同时", "上一动画之后" };
            _animTriggerCombo.SelectedIndex = 0;
            _animTriggerCombo.IsEnabled = target != null;
            AddInspectorRow("触发", _animTriggerCombo);

            StackPanel animDurationRow = new StackPanel();
            animDurationRow.Orientation = Orientation.Horizontal;
            _animDurationBox = new TextBox();
            _animDurationBox.Style = Ui.TextBoxStyle;
            _animDurationBox.Height = 28;
            _animDurationBox.Width = 82;
            _animDurationBox.Padding = new Thickness(7, 2, 7, 2);
            _animDurationBox.FontSize = 12;
            _animDurationBox.TextAlignment = TextAlignment.Right;
            _animDurationBox.Text = "600";
            _animDurationBox.IsEnabled = target != null;
            _animDurationBox.Margin = new Thickness(0, 0, 6, 0);
            animDurationRow.Children.Add(_animDurationBox);
            TextBlock animUnit = new TextBlock();
            animUnit.Text = "毫秒（100–60000）";
            animUnit.FontSize = 11;
            animUnit.Foreground = Ui.TextSecondary;
            animUnit.VerticalAlignment = VerticalAlignment.Center;
            animDurationRow.Children.Add(animUnit);
            AddInspectorRow("时长", animDurationRow);

            Button insertAnim = new Button();
            insertAnim.Content = "＋ 插入动画";
            insertAnim.Style = Ui.SoftButtonStyle;
            insertAnim.Height = 32;
            insertAnim.Padding = new Thickness(12, 3, 12, 3);
            insertAnim.FontSize = 12;
            insertAnim.IsEnabled = target != null;
            insertAnim.HorizontalAlignment = HorizontalAlignment.Left;
            insertAnim.Margin = new Thickness(0, 2, 0, 4);
            insertAnim.Click += delegate { InsertObjectAnimation(); };
            _inspectorStack.Children.Add(insertAnim);

            AddInspectorSection("页面特效");
            _fxEffectCombo = new ComboBox();
            _fxEffectCombo.Style = Ui.ComboBoxStyle;
            _fxEffectCombo.ItemsSource = SpecialEffectNames;
            _fxEffectCombo.SelectedIndex = 0;
            AddInspectorRow("特效", _fxEffectCombo);

            _fxTriggerCombo = new ComboBox();
            _fxTriggerCombo.Style = Ui.ComboBoxStyle;
            _fxTriggerCombo.ItemsSource = new string[] { "单击时", "与上一动画同时", "上一动画之后" };
            _fxTriggerCombo.SelectedIndex = 0;
            AddInspectorRow("触发", _fxTriggerCombo);

            StackPanel fxDurationRow = new StackPanel();
            fxDurationRow.Orientation = Orientation.Horizontal;
            _fxDurationBox = new TextBox();
            _fxDurationBox.Style = Ui.TextBoxStyle;
            _fxDurationBox.Height = 28;
            _fxDurationBox.Width = 82;
            _fxDurationBox.Padding = new Thickness(7, 2, 7, 2);
            _fxDurationBox.FontSize = 12;
            _fxDurationBox.TextAlignment = TextAlignment.Right;
            _fxDurationBox.Text = "5000";
            _fxDurationBox.Margin = new Thickness(0, 0, 6, 0);
            fxDurationRow.Children.Add(_fxDurationBox);
            TextBlock fxUnit = new TextBlock();
            fxUnit.Text = "毫秒";
            fxUnit.FontSize = 11;
            fxUnit.Foreground = Ui.TextSecondary;
            fxUnit.VerticalAlignment = VerticalAlignment.Center;
            fxDurationRow.Children.Add(fxUnit);
            AddInspectorRow("时长", fxDurationRow);

            Button insertFx = new Button();
            insertFx.Content = "＋ 插入特效";
            insertFx.Style = Ui.PrimaryButtonStyle;
            insertFx.Foreground = Brushes.White;
            insertFx.Height = 32;
            insertFx.Padding = new Thickness(12, 3, 12, 3);
            insertFx.FontSize = 12;
            insertFx.HorizontalAlignment = HorizontalAlignment.Left;
            insertFx.Margin = new Thickness(0, 2, 0, 4);
            insertFx.Click += delegate { InsertSpecialEffect(); };
            _inspectorStack.Children.Add(insertFx);
            AddMutedHint("全屏特效在轻PPT内使用粒子效果；保存 .pptx 时还会生成 PowerPoint/WPS 可播放的原生形状动画。",
                new Thickness(0, 2, 0, 0));

            AddInspectorSection(string.Format("本页动画顺序（{0}）", slide.Animations.Count));
            if (slide.Animations.Count == 0)
            {
                AddMutedHint("本页还没有动画或特效。", new Thickness(0, 0, 0, 0));
            }
            else
            {
                for (int i = 0; i < slide.Animations.Count; i++)
                {
                    AddAnimationRow(slide, slide.Animations[i], i);
                }
            }
            AddMutedHint("动画、媒体和特效会同时写入 PowerPoint/WPS 可播放的标准动画与媒体结构。",
                new Thickness(0, 10, 0, 0));
        }

        private string DescribeAnimationTargetObject(SlideModel slide, ElementModel e)
        {
            int idx = slide.Elements.IndexOf(e);
            string label = "对象 " + (idx + 1).ToString(CultureInfo.InvariantCulture) + " · " + GetKindLabel(e.Kind);
            string extra = "";
            if (!string.IsNullOrEmpty(e.Text)) extra = e.Text.Replace("\r", " ").Replace("\n", " ");
            else if (e.Kind == ElementKind.Chart) extra = e.ChartTitle;
            else if (e.IsMedia) extra = e.MediaName;
            if (!string.IsNullOrEmpty(extra))
            {
                extra = extra.Trim();
                if (extra.Length > 18) extra = extra.Substring(0, 18) + "…";
                label += " “" + extra + "”";
            }
            return label;
        }

        private void AddAnimationRow(SlideModel slide, AnimationModel a, int index)
        {
            Border row = new Border();
            row.Background = BrushUtil.GetBrush("#F7F9FD");
            row.BorderBrush = BrushUtil.GetBrush("#E7ECF5");
            row.BorderThickness = new Thickness(1);
            row.CornerRadius = new CornerRadius(8);
            row.Padding = new Thickness(9, 7, 6, 7);
            row.Margin = new Thickness(0, 0, 0, 6);

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock label = new TextBlock();
            label.Text = (index + 1).ToString(CultureInfo.InvariantCulture) + ". " + GetAnimationSummary(slide, a);
            label.FontSize = 11.5;
            label.Foreground = BrushUtil.GetBrush("#3F4B5F");
            label.TextWrapping = TextWrapping.Wrap;
            label.VerticalAlignment = VerticalAlignment.Center;
            label.Margin = new Thickness(0, 0, 6, 0);
            Grid.SetColumn(label, 0);
            grid.Children.Add(label);

            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.VerticalAlignment = VerticalAlignment.Center;
            Button up = MakeMiniButton("↑", "上移");
            up.Click += delegate { MoveAnimation(slide, a, -1); };
            buttons.Children.Add(up);
            Button down = MakeMiniButton("↓", "下移");
            down.Click += delegate { MoveAnimation(slide, a, 1); };
            buttons.Children.Add(down);
            Button del = MakeMiniButton("×", "删除");
            del.Click += delegate { DeleteAnimation(slide, a); };
            buttons.Children.Add(del);
            Grid.SetColumn(buttons, 1);
            grid.Children.Add(buttons);

            row.Child = grid;
            _inspectorStack.Children.Add(row);
        }

        private Button MakeMiniButton(string text, string tooltip)
        {
            Button b = new Button();
            b.Content = text;
            b.Style = Ui.GhostButtonStyle;
            b.Width = 25;
            b.Height = 25;
            b.Padding = new Thickness(0);
            b.Margin = new Thickness(1, 0, 0, 0);
            b.FontSize = 12;
            ToolTipService.SetToolTip(b, tooltip);
            return b;
        }

        private string GetAnimationSummary(SlideModel slide, AnimationModel a)
        {
            string target;
            if (string.IsNullOrEmpty(a.TargetElementId))
            {
                target = "整页";
            }
            else
            {
                ElementModel e = slide.FindById(a.TargetElementId);
                if (e == null) target = "对象（已删除）";
                else
                {
                    int idx = slide.Elements.IndexOf(e);
                    target = "对象 " + (idx + 1).ToString(CultureInfo.InvariantCulture) + " " + GetKindLabel(e.Kind);
                }
            }
            return target + " → " + AnimationLabels.EffectName(a.Effect) + " · " + AnimationLabels.TriggerName(a.Trigger);
        }

        private static bool TryParseAnimationDuration(string text, out int duration)
        {
            duration = 0;
            double value;
            if (!TryParseNumber(text, out value)) return false;
            if (value < 100 || value > 60000) return false;
            duration = (int)Math.Round(value);
            return true;
        }

        private AnimationTrigger TriggerFromIndex(int index)
        {
            if (index == 1) return AnimationTrigger.WithPrevious;
            if (index == 2) return AnimationTrigger.Auto;
            return AnimationTrigger.OnClick;
        }

        private void InsertObjectAnimation()
        {
            ElementModel target = _editor.SelectedElement;
            if (target == null) return;
            SlideModel slide = CurrentSlide;
            if (slide == null) return;
            int effectIndex = _animEffectCombo == null ? 1 : _animEffectCombo.SelectedIndex;
            if (effectIndex < 0 || effectIndex >= ObjectAnimationValues.Length) effectIndex = 1;
            int duration;
            if (!TryParseAnimationDuration(_animDurationBox == null ? "600" : _animDurationBox.Text, out duration))
            {
                MessageBox.Show(this, "动画时长请输入 100 到 60000 之间的毫秒数。", "轻PPT",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            PushUndo();
            AnimationModel a = new AnimationModel();
            a.TargetElementId = target.Id;
            a.Effect = ObjectAnimationValues[effectIndex];
            a.Trigger = TriggerFromIndex(_animTriggerCombo == null ? 0 : _animTriggerCombo.SelectedIndex);
            a.DurationMs = duration;
            if (a.Effect == AnimationEffect.MotionPath)
            {
                a.MotionPath = "M 0 0 L 0.25 0 E";
                a.MotionPathEditMode = "relative";
                a.MotionPathOrigin = "layout";
                a.MotionPathPresetId = 63;
            }
            slide.Animations.Add(a);
            MarkDirty();
            BuildInspector();
            ScrollInspectorToBottom();
            UpdateStatus();
        }

        private void InsertSpecialEffect()
        {
            SlideModel slide = CurrentSlide;
            if (slide == null) return;
            int effectIndex = _fxEffectCombo == null ? 0 : _fxEffectCombo.SelectedIndex;
            if (effectIndex < 0 || effectIndex >= SpecialEffectValues.Length) effectIndex = 0;
            int duration;
            if (!TryParseAnimationDuration(_fxDurationBox == null ? "5000" : _fxDurationBox.Text, out duration))
            {
                MessageBox.Show(this, "特效时长请输入 100 到 60000 之间的毫秒数。", "轻PPT",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            PushUndo();
            AnimationModel a = new AnimationModel();
            a.TargetElementId = null;
            a.Effect = SpecialEffectValues[effectIndex];
            a.Trigger = TriggerFromIndex(_fxTriggerCombo == null ? 0 : _fxTriggerCombo.SelectedIndex);
            a.DurationMs = duration;
            slide.Animations.Add(a);
            MarkDirty();
            BuildInspector();
            ScrollInspectorToBottom();
            UpdateStatus();
        }

        private void ScrollInspectorToBottom()
        {
            if (_inspectorScroll == null) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_inspectorScroll != null) _inspectorScroll.ScrollToEnd();
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        private void MoveAnimation(SlideModel slide, AnimationModel a, int delta)
        {
            if (slide == null || a == null) return;
            int index = slide.Animations.IndexOf(a);
            if (index < 0) return;
            int target = index + delta;
            if (target < 0 || target >= slide.Animations.Count) return;
            PushUndo();
            slide.Animations.RemoveAt(index);
            slide.Animations.Insert(target, a);
            MarkDirty();
            BuildInspector();
            UpdateStatus();
        }

        private void DeleteAnimation(SlideModel slide, AnimationModel a)
        {
            if (slide == null || a == null) return;
            if (!slide.Animations.Contains(a)) return;
            PushUndo();
            slide.Animations.Remove(a);
            MarkDirty();
            BuildInspector();
            UpdateStatus();
        }

        private void BuildTextStyleInspector(ElementModel e)
        {
            AddInspectorSection("文字样式");

            List<string> fonts = new List<string>(GetFontNames());
            string currentFont = string.IsNullOrEmpty(e.FontFamily) ? "Microsoft YaHei" : e.FontFamily;
            if (!fonts.Contains(currentFont))
            {
                fonts.Add(currentFont);
                fonts.Sort(StringComparer.CurrentCultureIgnoreCase);
            }
            _fontCombo = new ComboBox();
            _fontCombo.Style = Ui.ComboBoxStyle;
            _fontCombo.ItemsSource = fonts;
            _fontCombo.SelectedItem = currentFont;
            _fontCombo.MaxDropDownHeight = 320;
            _fontCombo.SelectionChanged += OnInspectorFontChanged;
            ToolTipService.SetToolTip(_fontCombo, "选择字体");
            AddInspectorRow("字体", _fontCombo);

            List<double> sizes = new List<double>(FontSizePresets);
            if (!sizes.Any(delegate(double s) { return Math.Abs(s - e.FontSize) < 0.001; }))
                sizes.Add(e.FontSize);
            sizes.Sort();
            List<string> sizeItems = sizes.Select(FormatFigure).ToList();
            _fontSizeCombo = new ComboBox();
            _fontSizeCombo.Style = Ui.ComboBoxStyle;
            _fontSizeCombo.ItemsSource = sizeItems;
            _fontSizeCombo.SelectedItem = FormatFigure(e.FontSize);
            _fontSizeCombo.MaxDropDownHeight = 320;
            _fontSizeCombo.SelectionChanged += OnInspectorFontSizeChanged;
            ToolTipService.SetToolTip(_fontSizeCombo, "选择字号（pt）");
            AddInspectorRow("字号", _fontSizeCombo);

            StackPanel glyphs = new StackPanel();
            glyphs.Orientation = Orientation.Horizontal;
            _boldToggle = MakeGlyphToggle("B", "加粗", true, false, false);
            _boldToggle.Checked += OnTextStyleToggleChanged;
            _boldToggle.Unchecked += OnTextStyleToggleChanged;
            glyphs.Children.Add(_boldToggle);
            _italicToggle = MakeGlyphToggle("I", "斜体", false, true, false);
            _italicToggle.Checked += OnTextStyleToggleChanged;
            _italicToggle.Unchecked += OnTextStyleToggleChanged;
            glyphs.Children.Add(_italicToggle);
            _underlineToggle = MakeGlyphToggle("U", "下划线", false, false, true);
            _underlineToggle.Checked += OnTextStyleToggleChanged;
            _underlineToggle.Unchecked += OnTextStyleToggleChanged;
            glyphs.Children.Add(_underlineToggle);
            AddInspectorRow("字形", glyphs);

            _textColorButton = new ColorButton();
            _textColorButton.AllowTransparent = false;
            _textColorButton.SetColorSilently(e.TextColor);
            _textColorButton.ColorChanged += OnTextColorChanged;
            AddInspectorRow("颜色", _textColorButton);

            StackPanel aligns = new StackPanel();
            aligns.Orientation = Orientation.Horizontal;
            _alignLeft = MakeSegmentToggle("左", "左对齐");
            _alignLeft.Click += OnHAlignClick;
            aligns.Children.Add(_alignLeft);
            _alignCenter = MakeSegmentToggle("中", "水平居中");
            _alignCenter.Click += OnHAlignClick;
            aligns.Children.Add(_alignCenter);
            _alignRight = MakeSegmentToggle("右", "右对齐");
            _alignRight.Click += OnHAlignClick;
            aligns.Children.Add(_alignRight);
            AddInspectorRow("水平", aligns);

            StackPanel valigns = new StackPanel();
            valigns.Orientation = Orientation.Horizontal;
            _valignTop = MakeSegmentToggle("上", "顶端对齐");
            _valignTop.Click += OnVAlignClick;
            valigns.Children.Add(_valignTop);
            _valignMiddle = MakeSegmentToggle("中", "垂直居中");
            _valignMiddle.Click += OnVAlignClick;
            valigns.Children.Add(_valignMiddle);
            _valignBottom = MakeSegmentToggle("下", "底端对齐");
            _valignBottom.Click += OnVAlignClick;
            valigns.Children.Add(_valignBottom);
            AddInspectorRow("垂直", valigns);

            SyncTextStyleControls(e);
        }

        private ToggleButton MakeGlyphToggle(string text, string tooltip, bool bold, bool italic, bool underline)
        {
            ToggleButton b = new ToggleButton();
            b.Style = Ui.ToolToggleStyle;
            b.Width = 30;
            b.Height = 28;
            b.Padding = new Thickness(0);
            b.Margin = new Thickness(0, 0, 4, 0);
            b.FontSize = 13;
            if (bold) b.FontWeight = FontWeights.Bold;
            if (italic) b.FontStyle = FontStyles.Italic;
            if (underline)
            {
                TextBlock t = new TextBlock();
                t.Text = text;
                t.TextDecorations = TextDecorations.Underline;
                t.FontWeight = FontWeights.SemiBold;
                b.Content = t;
            }
            else
            {
                b.Content = text;
            }
            ToolTipService.SetToolTip(b, tooltip);
            return b;
        }

        private ToggleButton MakeSegmentToggle(string text, string tooltip)
        {
            ToggleButton b = new ToggleButton();
            b.Content = text;
            b.Style = Ui.ToolToggleStyle;
            b.Width = 32;
            b.Height = 28;
            b.Padding = new Thickness(0);
            b.Margin = new Thickness(0, 0, 4, 0);
            ToolTipService.SetToolTip(b, tooltip);
            return b;
        }

        private void BuildLineInspector(ElementModel e)
        {
            AddInspectorSection("线条");
            _strokeColorButton = new ColorButton();
            _strokeColorButton.AllowTransparent = false;
            _strokeColorButton.SetColorSilently(e.Stroke);
            _strokeColorButton.ColorChanged += OnStrokeColorChanged;
            AddInspectorRow("颜色", _strokeColorButton);

            StackPanel widthRow = new StackPanel();
            widthRow.Orientation = Orientation.Horizontal;
            _insStrokeWidth = CreateNumberBox(delegate { return e.StrokeWidth; },
                delegate(double v) { SetElementStrokeWidth(e, v); }, 0, 50);
            _insStrokeWidth.Width = 86;
            _insStrokeWidth.Margin = new Thickness(0, 0, 6, 0);
            widthRow.Children.Add(_insStrokeWidth);
            TextBlock unit = new TextBlock();
            unit.Text = "pt";
            unit.FontSize = 11.5;
            unit.Foreground = Ui.TextSecondary;
            unit.VerticalAlignment = VerticalAlignment.Center;
            widthRow.Children.Add(unit);
            AddInspectorRow("粗细", widthRow);
        }

        private void BuildAppearanceInspector(ElementModel e)
        {
            AddInspectorSection("外观");

            _fillColorButton = new ColorButton();
            _fillColorButton.AllowTransparent = true;
            _fillColorButton.TransparentLabel = "无填充";
            _fillColorButton.SetColorSilently(e.Fill);
            _fillColorButton.ColorChanged += OnFillColorChanged;
            AddInspectorRow("填充", _fillColorButton);

            _strokeColorButton = new ColorButton();
            _strokeColorButton.AllowTransparent = false;
            _strokeColorButton.SetColorSilently(e.Stroke);
            _strokeColorButton.ColorChanged += OnStrokeColorChanged;
            AddInspectorRow("边框", _strokeColorButton);

            StackPanel widthRow = new StackPanel();
            widthRow.Orientation = Orientation.Horizontal;
            _insStrokeWidth = CreateNumberBox(delegate { return e.StrokeWidth; },
                delegate(double v) { SetElementStrokeWidth(e, v); }, 0, 50);
            _insStrokeWidth.Width = 86;
            _insStrokeWidth.Margin = new Thickness(0, 0, 6, 0);
            widthRow.Children.Add(_insStrokeWidth);
            TextBlock unit = new TextBlock();
            unit.Text = "pt（0 为无边框）";
            unit.FontSize = 11;
            unit.Foreground = Ui.TextSecondary;
            unit.VerticalAlignment = VerticalAlignment.Center;
            widthRow.Children.Add(unit);
            AddInspectorRow("粗细", widthRow);
        }

        private void BuildGeometryInspector(ElementModel e)
        {
            AddInspectorSection("位置与大小");
            AddMutedHint("单位：pt。更改后会保持对象在幻灯片范围内。", new Thickness(0, 0, 0, 6));
            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _insX = CreateNumberBox(delegate { return e.X; },
                delegate(double v) { SetElementX(e, v); }, 0, _pres.Width);
            _insY = CreateNumberBox(delegate { return e.Y; },
                delegate(double v) { SetElementY(e, v); }, 0, _pres.Height);
            _insW = CreateNumberBox(delegate { return e.W; },
                delegate(double v) { SetElementWidth(e, v); }, MinElementSize(e), _pres.Width);
            _insH = CreateNumberBox(delegate { return e.H; },
                delegate(double v) { SetElementHeight(e, v); }, MinElementSize(e), _pres.Height);

            AddGeometryCell(grid, "X", _insX, 0, 0, true);
            AddGeometryCell(grid, "Y", _insY, 1, 0, false);
            AddGeometryCell(grid, "W", _insW, 0, 1, true);
            AddGeometryCell(grid, "H", _insH, 1, 1, false);
            _inspectorStack.Children.Add(grid);
        }

        private void AddGeometryCell(Grid grid, string label, TextBox box, int column, int row, bool marginRight)
        {
            Grid cell = new Grid();
            cell.Margin = new Thickness(0, 0, marginRight ? 7 : 0, 8);
            cell.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            cell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            TextBlock lbl = new TextBlock();
            lbl.Text = label;
            lbl.FontSize = 11.5;
            lbl.Foreground = Ui.TextSecondary;
            lbl.VerticalAlignment = VerticalAlignment.Center;
            lbl.Margin = new Thickness(0, 0, 5, 0);
            Grid.SetColumn(lbl, 0);
            cell.Children.Add(lbl);
            box.Height = 28;
            box.Padding = new Thickness(6, 2, 6, 2);
            box.FontSize = 12;
            box.TextAlignment = TextAlignment.Right;
            box.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(box, 1);
            cell.Children.Add(box);
            Grid.SetColumn(cell, column);
            Grid.SetRow(cell, row);
            grid.Children.Add(cell);
        }

        private void BuildLayerInspector(ElementModel e)
        {
            AddInspectorSection("排列");
            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Button up = MakeLayerButton("上移一层");
            up.Click += delegate { MoveInspectorElementLayer(e, 1); };
            Grid.SetColumn(up, 0);
            Grid.SetRow(up, 0);
            grid.Children.Add(up);

            Button down = MakeLayerButton("下移一层");
            down.Click += delegate { MoveInspectorElementLayer(e, -1); };
            Grid.SetColumn(down, 1);
            Grid.SetRow(down, 0);
            grid.Children.Add(down);

            Button top = MakeLayerButton("置顶");
            top.Click += delegate { MoveInspectorElementLayer(e, 2); };
            Grid.SetColumn(top, 0);
            Grid.SetRow(top, 1);
            grid.Children.Add(top);

            Button bottom = MakeLayerButton("置底");
            bottom.Click += delegate { MoveInspectorElementLayer(e, -2); };
            Grid.SetColumn(bottom, 1);
            Grid.SetRow(bottom, 1);
            grid.Children.Add(bottom);

            _inspectorStack.Children.Add(grid);
            AddMutedHint("按 Delete 可删除当前对象。", new Thickness(0, 8, 0, 0));
        }

        private Button MakeLayerButton(string text)
        {
            Button b = new Button();
            b.Content = text;
            b.Style = Ui.SoftButtonStyle;
            b.Height = 28;
            b.Padding = new Thickness(6, 2, 6, 2);
            b.Margin = new Thickness(0, 0, 6, 6);
            b.FontSize = 11.5;
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            return b;
        }

        // ------------------------------------------------------------------
        // Inspector value helpers and change handlers
        // ------------------------------------------------------------------

        private static List<string> GetFontNames()
        {
            if (_cachedFontNames == null)
            {
                HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (FontFamily f in Fonts.SystemFontFamilies)
                {
                    if (f != null && !string.IsNullOrEmpty(f.Source)) set.Add(f.Source);
                }
                List<string> list = set.ToList();
                list.Sort(StringComparer.CurrentCultureIgnoreCase);
                _cachedFontNames = list;
            }
            return _cachedFontNames;
        }

        private static double MinElementSize(ElementModel e)
        {
            return e.Kind == ElementKind.Line ? 2 : 8;
        }

        private bool IsCurrentSelection(ElementModel e)
        {
            return e != null && _editor.SelectedElement == e && CurrentSlide != null &&
                   CurrentSlide.Elements.Contains(e);
        }

        private void ApplyVisualChange(ElementModel e, Action mutate)
        {
            if (!IsCurrentSelection(e)) return;
            PushUndo();
            mutate();
            MarkDirty();
            _editor.RefreshSelectedVisual();
            RefreshCurrentThumbnail();
            UpdateEmptyHint();
            UpdateStatus();
        }

        private void ApplyGeometryChange(ElementModel e, Action mutate)
        {
            if (!IsCurrentSelection(e)) return;
            PushUndo();
            mutate();
            MarkDirty();
            _editor.RefreshSelectedVisual();
            SyncInspectorGeometry();
            RefreshCurrentThumbnail();
            UpdateStatus();
        }

        private void SetElementX(ElementModel e, double v)
        {
            if (!IsCurrentSelection(e)) return;
            double max = Math.Max(0, _pres.Width - e.W);
            double nv = Math.Max(0, Math.Min(max, v));
            if (Math.Abs(nv - e.X) < 0.0001) { SyncInspectorGeometry(); return; }
            ApplyGeometryChange(e, delegate { e.X = nv; });
        }

        private void SetElementY(ElementModel e, double v)
        {
            if (!IsCurrentSelection(e)) return;
            double max = Math.Max(0, _pres.Height - e.H);
            double nv = Math.Max(0, Math.Min(max, v));
            if (Math.Abs(nv - e.Y) < 0.0001) { SyncInspectorGeometry(); return; }
            ApplyGeometryChange(e, delegate { e.Y = nv; });
        }

        private void SetElementWidth(ElementModel e, double v)
        {
            if (!IsCurrentSelection(e)) return;
            double min = MinElementSize(e);
            double nv = Math.Max(min, Math.Min(_pres.Width, v));
            if (Math.Abs(nv - e.W) < 0.0001) { SyncInspectorGeometry(); return; }
            ApplyGeometryChange(e, delegate
            {
                e.W = nv;
                e.X = Math.Max(0, Math.Min(e.X, Math.Max(0, _pres.Width - nv)));
            });
        }

        private void SetElementHeight(ElementModel e, double v)
        {
            if (!IsCurrentSelection(e)) return;
            double min = MinElementSize(e);
            double nv = Math.Max(min, Math.Min(_pres.Height, v));
            if (Math.Abs(nv - e.H) < 0.0001) { SyncInspectorGeometry(); return; }
            ApplyGeometryChange(e, delegate
            {
                e.H = nv;
                e.Y = Math.Max(0, Math.Min(e.Y, Math.Max(0, _pres.Height - nv)));
            });
        }

        private void SetElementStrokeWidth(ElementModel e, double v)
        {
            if (!IsCurrentSelection(e)) return;
            double nv = Math.Max(0, Math.Min(50, v));
            if (Math.Abs(nv - e.StrokeWidth) < 0.0001) return;
            ApplyVisualChange(e, delegate { e.StrokeWidth = nv; });
        }

        private void SyncInspectorGeometry()
        {
            if (_inspectorSyncing) return;
            ElementModel e = _inspectorElement;
            if (e == null) return;
            if (_insX != null) SetFieldText(_insX, FormatFigure(e.X));
            if (_insY != null) SetFieldText(_insY, FormatFigure(e.Y));
            if (_insW != null) SetFieldText(_insW, FormatFigure(e.W));
            if (_insH != null) SetFieldText(_insH, FormatFigure(e.H));
        }

        private static void SetFieldText(TextBox box, string text)
        {
            if (box.Text != text) box.Text = text;
        }

        private void SyncInspectorTextContent()
        {
            if (_inspectorSyncing || _insTextContent == null || _inspectorElement == null) return;
            string text = _inspectorElement.Text ?? "";
            if (_insTextContent.Text == text) return;
            _inspectorSyncing = true;
            try { _insTextContent.Text = text; }
            finally { _inspectorSyncing = false; }
        }

        private void SyncTextStyleControls(ElementModel e)
        {
            if (e == null) return;
            if (_boldToggle != null) _boldToggle.IsChecked = e.Bold;
            if (_italicToggle != null) _italicToggle.IsChecked = e.Italic;
            if (_underlineToggle != null) _underlineToggle.IsChecked = e.Underline;
            if (_textColorButton != null) _textColorButton.SetColorSilently(e.TextColor);
            if (_fillColorButton != null) _fillColorButton.SetColorSilently(e.Fill);
            if (_strokeColorButton != null) _strokeColorButton.SetColorSilently(e.Stroke);
            SyncAlignmentToggles();
        }

        private void SyncAlignmentToggles()
        {
            ElementModel e = _inspectorElement;
            if (e == null) return;
            if (_alignLeft != null) _alignLeft.IsChecked = e.HAlign == HAlign.Left;
            if (_alignCenter != null) _alignCenter.IsChecked = e.HAlign == HAlign.Center;
            if (_alignRight != null) _alignRight.IsChecked = e.HAlign == HAlign.Right;
            if (_valignTop != null) _valignTop.IsChecked = e.VAlign == VAlign.Top;
            if (_valignMiddle != null) _valignMiddle.IsChecked = e.VAlign == VAlign.Middle;
            if (_valignBottom != null) _valignBottom.IsChecked = e.VAlign == VAlign.Bottom;
        }

        private TextBox CreateNumberBox(Func<double> getter, Action<double> apply, double min, double max)
        {
            TextBox box = new TextBox();
            box.Style = Ui.TextBoxStyle;
            box.Height = 28;
            box.Padding = new Thickness(7, 2, 7, 2);
            box.FontSize = 12;
            box.Text = FormatFigure(getter());
            box.VerticalContentAlignment = VerticalAlignment.Center;
            box.GotKeyboardFocus += delegate { box.SelectAll(); };
            box.LostFocus += delegate
            {
                if (_inspectorSyncing) return;
                CommitNumber(box, getter, apply, min, max);
            };
            box.KeyDown += delegate(object s, KeyEventArgs args)
            {
                if (args.Key == Key.Enter)
                {
                    if (!_inspectorSyncing) CommitNumber(box, getter, apply, min, max);
                    args.Handled = true;
                }
                else if (args.Key == Key.Escape)
                {
                    box.Text = FormatFigure(getter());
                    box.SelectAll();
                    args.Handled = true;
                }
            };
            return box;
        }

        private static void CommitNumber(TextBox box, Func<double> getter, Action<double> apply,
            double min, double max)
        {
            double current = getter();
            double value;
            if (!TryParseNumber(box.Text, out value))
            {
                box.Text = FormatFigure(current);
                return;
            }
            value = Math.Max(min, Math.Min(max, value));
            if (Math.Abs(value - current) < 0.0001)
            {
                box.Text = FormatFigure(current);
                return;
            }
            apply(value);
        }

        private static bool TryParseNumber(string text, out double value)
        {
            value = 0;
            if (string.IsNullOrEmpty(text)) return false;
            string s = text.Trim().Replace("，", ",").Replace("。", ".");
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out value)) return true;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return true;
            return false;
        }

        private void OnInspectorTextChanged(object sender, TextChangedEventArgs e)
        {
            if (_inspectorSyncing) return;
            if (!object.ReferenceEquals(sender, _insTextContent)) return;
            ElementModel target = _inspectorElement;
            if (target == null || !IsCurrentSelection(target)) return;
            string text = _insTextContent.Text ?? "";
            if ((target.Text ?? "") == text) return;
            if (!_inspectorTextUndoPushed)
            {
                PushUndo();
                _inspectorTextUndoPushed = true;
            }
            target.Text = text;
            MarkDirty();
            _editor.RefreshSelectedVisual();
            RefreshCurrentThumbnail();
            UpdateEmptyHint();
            UpdateStatus();
        }

        private void OnInspectorTextLostFocus(object sender, RoutedEventArgs e)
        {
            if (_inspectorSyncing) return;
            if (!object.ReferenceEquals(sender, _insTextContent)) return;
            bool hadEdit = _inspectorTextUndoPushed;
            _inspectorTextUndoPushed = false;
            if (!hadEdit) return;
            ElementModel target = _inspectorElement;
            if (target == null || !IsCurrentSelection(target)) return;
            if (target.Kind == ElementKind.Text && IsInvisibleEmptyText(target))
            {
                SlideModel slide = CurrentSlide;
                if (slide != null && slide.Elements.Remove(target))
                {
                    MarkDirty();
                    _editor.Reload(_pres, slide, null);
                    RefreshCurrentThumbnail();
                    UpdateEmptyHint();
                    BuildInspector();
                    UpdateStatus();
                }
            }
        }

        private void OnInspectorFontChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_inspectorSyncing) return;
            ElementModel target = _inspectorElement;
            if (target == null || !IsCurrentSelection(target)) return;
            ComboBox cb = sender as ComboBox;
            if (cb == null) return;
            string font = cb.SelectedItem as string;
            if (string.IsNullOrEmpty(font) || font == target.FontFamily) return;
            ApplyVisualChange(target, delegate { target.FontFamily = font; });
        }

        private void OnInspectorFontSizeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_inspectorSyncing) return;
            ElementModel target = _inspectorElement;
            if (target == null || !IsCurrentSelection(target)) return;
            ComboBox cb = sender as ComboBox;
            if (cb == null) return;
            string text = cb.SelectedItem as string;
            double size;
            if (!TryParseNumber(text, out size)) return;
            size = Math.Max(4, Math.Min(400, size));
            if (Math.Abs(size - target.FontSize) < 0.0001) return;
            ApplyVisualChange(target, delegate { target.FontSize = size; });
        }

        private void OnTextStyleToggleChanged(object sender, RoutedEventArgs e)
        {
            if (_inspectorSyncing) return;
            ElementModel target = _inspectorElement;
            if (target == null || !IsCurrentSelection(target)) return;
            ToggleButton b = sender as ToggleButton;
            if (b == null) return;
            bool value = b.IsChecked == true;
            if (b == _boldToggle)
            {
                if (target.Bold == value) return;
                ApplyVisualChange(target, delegate { target.Bold = value; });
            }
            else if (b == _italicToggle)
            {
                if (target.Italic == value) return;
                ApplyVisualChange(target, delegate { target.Italic = value; });
            }
            else if (b == _underlineToggle)
            {
                if (target.Underline == value) return;
                ApplyVisualChange(target, delegate { target.Underline = value; });
            }
        }

        private void OnHAlignClick(object sender, RoutedEventArgs e)
        {
            if (_inspectorSyncing) return;
            ElementModel target = _inspectorElement;
            if (target == null || !IsCurrentSelection(target)) return;
            ToggleButton b = sender as ToggleButton;
            if (b == null) return;
            if (b.IsChecked != true)
            {
                SyncAlignmentToggles();
                return;
            }
            HAlign value = b == _alignLeft ? HAlign.Left : (b == _alignCenter ? HAlign.Center : HAlign.Right);
            if (target.HAlign != value) ApplyVisualChange(target, delegate { target.HAlign = value; });
            SyncAlignmentToggles();
        }

        private void OnVAlignClick(object sender, RoutedEventArgs e)
        {
            if (_inspectorSyncing) return;
            ElementModel target = _inspectorElement;
            if (target == null || !IsCurrentSelection(target)) return;
            ToggleButton b = sender as ToggleButton;
            if (b == null) return;
            if (b.IsChecked != true)
            {
                SyncAlignmentToggles();
                return;
            }
            VAlign value = b == _valignTop ? VAlign.Top : (b == _valignMiddle ? VAlign.Middle : VAlign.Bottom);
            if (target.VAlign != value) ApplyVisualChange(target, delegate { target.VAlign = value; });
            SyncAlignmentToggles();
        }

        private void OnTextColorChanged(object sender, EventArgs e)
        {
            if (_inspectorSyncing) return;
            ElementModel target = _inspectorElement;
            if (target == null || !IsCurrentSelection(target)) return;
            ColorButton btn = sender as ColorButton;
            if (btn == null) return;
            string color = btn.SelectedColor;
            if (string.IsNullOrEmpty(color) || color == target.TextColor) return;
            ApplyVisualChange(target, delegate { target.TextColor = color; });
        }

        private void OnFillColorChanged(object sender, EventArgs e)
        {
            if (_inspectorSyncing) return;
            ElementModel target = _inspectorElement;
            if (target == null || !IsCurrentSelection(target)) return;
            ColorButton btn = sender as ColorButton;
            if (btn == null) return;
            string color = btn.SelectedColor ?? "";
            if (color == (target.Fill ?? "")) return;
            ApplyVisualChange(target, delegate { target.Fill = color; });
        }

        private void OnStrokeColorChanged(object sender, EventArgs e)
        {
            if (_inspectorSyncing) return;
            ElementModel target = _inspectorElement;
            if (target == null || !IsCurrentSelection(target)) return;
            ColorButton btn = sender as ColorButton;
            if (btn == null) return;
            string color = btn.SelectedColor;
            if (string.IsNullOrEmpty(color) || color == target.Stroke) return;
            ApplyVisualChange(target, delegate { target.Stroke = color; });
        }

        private void OnReplaceImageClick(object sender, RoutedEventArgs e)
        {
            if (_inspectorSyncing) return;
            ElementModel target = _inspectorElement;
            if (target == null || target.Kind != ElementKind.Image || !IsCurrentSelection(target)) return;
            string path = ShowImagePicker();
            if (path == null) return;
            _lastImageDir = System.IO.Path.GetDirectoryName(path);
            byte[] bytes;
            try { bytes = System.IO.File.ReadAllBytes(path); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法读取图片：" + ex.Message, "图片", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            byte[] normalized;
            string ext;
            int w, h;
            if (!ImageUtil.TryNormalize(bytes, out normalized, out ext, out w, out h))
            {
                MessageBox.Show(this, "无法读取该图片，请选择 PNG、JPG、GIF、BMP 或 TIFF 图片。",
                    "不支持的图片", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            ApplyVisualChange(target, delegate
            {
                target.ImageData = normalized;
                target.ImageExt = ext;
            });
        }

        private void MoveInspectorElementLayer(ElementModel e, int mode)
        {
            if (!IsCurrentSelection(e)) return;
            SlideModel slide = CurrentSlide;
            if (slide == null) return;
            int index = slide.Elements.IndexOf(e);
            if (index < 0) return;
            int target;
            if (mode == 2) target = slide.Elements.Count - 1;
            else if (mode == -2) target = 0;
            else target = index + mode;
            target = Math.Max(0, Math.Min(slide.Elements.Count - 1, target));
            if (target == index) return;
            PushUndo();
            slide.Elements.RemoveAt(index);
            slide.Elements.Insert(target, e);
            MarkDirty();
            _editor.Reload(_pres, slide, e.Id);
            RefreshCurrentThumbnail();
            UpdateStatus();
        }
    }
}
