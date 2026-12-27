using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace LightPPT
{
    public partial class MainWindow
    {
        private class SlideCard
        {
            public Border Root;
            public SlidePreview Preview;
            public Border ThumbnailHost;
            public Border NumberBadge;
            public TextBlock NumberText;
            public bool Selected;
        }

        private FrameworkElement BuildSlidePanel()
        {
            Border panel = new Border();
            panel.Background = BrushUtil.GetBrush("#FBFCFE");
            panel.BorderBrush = BrushUtil.GetBrush("#E4E9F2");
            panel.BorderThickness = new Thickness(0, 0, 1, 0);

            Grid grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) });

            Border header = new Border();
            header.Padding = new Thickness(14, 8, 10, 8);
            Grid headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel headerLeft = new StackPanel();
            headerLeft.Orientation = Orientation.Horizontal;
            headerLeft.VerticalAlignment = VerticalAlignment.Center;
            TextBlock title = new TextBlock();
            title.Text = "幻灯片";
            title.FontSize = 14;
            title.FontWeight = FontWeights.Bold;
            title.Foreground = Ui.TextPrimary;
            _slideCountText = new TextBlock();
            _slideCountText.FontSize = 11.5;
            _slideCountText.Foreground = Ui.TextSecondary;
            _slideCountText.VerticalAlignment = VerticalAlignment.Center;
            _slideCountText.Margin = new Thickness(8, 0, 0, 1);
            headerLeft.Children.Add(title);
            headerLeft.Children.Add(_slideCountText);
            Grid.SetColumn(headerLeft, 0);
            headerGrid.Children.Add(headerLeft);

            Button add = new Button();
            add.Content = "＋ 新建";
            add.Style = Ui.SoftButtonStyle;
            add.Height = 28;
            add.Padding = new Thickness(9, 2, 9, 2);
            add.FontSize = 11.5;
            ToolTipService.SetToolTip(add, "在当前页后新建空白幻灯片");
            add.Click += delegate { AddSlide(); };
            Grid.SetColumn(add, 1);
            headerGrid.Children.Add(add);

            header.Child = headerGrid;
            Grid.SetRow(header, 0);
            grid.Children.Add(header);

            _slideScroll = new ScrollViewer();
            _slideScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _slideScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _slideScroll.Padding = new Thickness(10, 2, 10, 4);
            _slideScroll.Background = Brushes.Transparent;
            _slideScroll.Focusable = false;
            _slideListPanel = new StackPanel();
            _slideListPanel.Margin = new Thickness(0, 2, 0, 4);
            _slideScroll.Content = _slideListPanel;
            Grid.SetRow(_slideScroll, 1);
            grid.Children.Add(_slideScroll);

            Border footer = new Border();
            footer.BorderBrush = BrushUtil.GetBrush("#EEF1F7");
            footer.BorderThickness = new Thickness(0, 1, 0, 0);
            footer.Padding = new Thickness(6, 6, 6, 6);
            UniformGrid buttons = new UniformGrid();
            buttons.Rows = 1;
            buttons.Columns = 4;

            _slideUpButton = MakeSlideFooterButton("↑ 上移", "上移当前幻灯片", delegate { MoveSlide(-1); });
            _slideDownButton = MakeSlideFooterButton("↓ 下移", "下移当前幻灯片", delegate { MoveSlide(1); });
            _slideCopyButton = MakeSlideFooterButton("复制", "复制当前幻灯片", delegate { DuplicateSlide(); });
            _slideDeleteButton = MakeSlideFooterButton("删除", "删除当前幻灯片", delegate { DeleteSlide(); });
            buttons.Children.Add(_slideUpButton);
            buttons.Children.Add(_slideDownButton);
            buttons.Children.Add(_slideCopyButton);
            buttons.Children.Add(_slideDeleteButton);
            footer.Child = buttons;
            Grid.SetRow(footer, 2);
            grid.Children.Add(footer);

            panel.Child = grid;
            return panel;
        }

        private Button MakeSlideFooterButton(string text, string tooltip, RoutedEventHandler click)
        {
            Button b = new Button();
            b.Content = text;
            b.Style = Ui.GhostButtonStyle;
            b.Height = 28;
            b.Padding = new Thickness(2, 2, 2, 2);
            b.Margin = new Thickness(2, 0, 2, 0);
            b.FontSize = 11.5;
            ToolTipService.SetToolTip(b, tooltip);
            b.Click += click;
            return b;
        }

        private void RebuildSlideList()
        {
            if (_slideListPanel == null || _pres == null) return;
            _slideCards.Clear();
            _slideListPanel.Children.Clear();
            for (int i = 0; i < _pres.Slides.Count; i++)
            {
                SlideModel slide = _pres.Slides[i];
                SlideCard card = new SlideCard();
                card.Root = new Border();
                card.Root.Padding = new Thickness(6);
                card.Root.Margin = new Thickness(0, 0, 0, 10);
                card.Root.CornerRadius = new CornerRadius(9);
                card.Root.BorderThickness = new Thickness(1.5);
                card.Root.Background = Brushes.Transparent;
                card.Root.BorderBrush = Brushes.Transparent;
                card.Root.Cursor = Cursors.Hand;

                Grid cardGrid = new Grid();
                card.ThumbnailHost = new Border();
                card.ThumbnailHost.Height = 104;
                card.ThumbnailHost.CornerRadius = new CornerRadius(6);
                card.ThumbnailHost.ClipToBounds = true;
                card.ThumbnailHost.BorderBrush = BrushUtil.GetBrush("#E1E7F0");
                card.ThumbnailHost.BorderThickness = new Thickness(1);
                card.ThumbnailHost.Background = BrushUtil.GetBrush(string.IsNullOrEmpty(slide.Background) ? "#FFFFFF" : slide.Background);

                card.Preview = new SlidePreview();
                card.Preview.SetSlide(slide, _pres.Width, _pres.Height);
                Viewbox vb = new Viewbox();
                vb.Stretch = Stretch.Uniform;
                vb.Child = card.Preview;

                Grid thumbGrid = new Grid();
                thumbGrid.Children.Add(vb);
                card.NumberBadge = new Border();
                card.NumberBadge.Background = BrushUtil.GetBrush("#B30F172A");
                card.NumberBadge.CornerRadius = new CornerRadius(4);
                card.NumberBadge.Padding = new Thickness(5, 1, 5, 1);
                card.NumberBadge.Margin = new Thickness(6);
                card.NumberBadge.HorizontalAlignment = HorizontalAlignment.Left;
                card.NumberBadge.VerticalAlignment = VerticalAlignment.Bottom;
                card.NumberText = new TextBlock();
                card.NumberText.Text = (i + 1).ToString();
                card.NumberText.FontSize = 10;
                card.NumberText.FontWeight = FontWeights.SemiBold;
                card.NumberText.Foreground = Brushes.White;
                card.NumberBadge.Child = card.NumberText;
                thumbGrid.Children.Add(card.NumberBadge);
                card.ThumbnailHost.Child = thumbGrid;

                cardGrid.Children.Add(card.ThumbnailHost);
                card.Root.Child = cardGrid;

                SlideCard captured = card;
                card.Root.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs args)
                {
                    int idx = _slideCards.IndexOf(captured);
                    if (idx >= 0) SelectSlide(idx);
                };
                card.Root.MouseEnter += delegate
                {
                    if (!captured.Selected) captured.Root.Background = BrushUtil.GetBrush("#F3F6FB");
                };
                card.Root.MouseLeave += delegate
                {
                    if (!captured.Selected) captured.Root.Background = Brushes.Transparent;
                };

                _slideCards.Add(card);
                _slideListPanel.Children.Add(card.Root);
            }

            _slideCountText.Text = string.Format("共 {0} 张", _pres.Slides.Count);
            UpdateSlideCardSelection();
            UpdateSlideFooterButtons();
            BringCurrentSlideIntoView();
        }

        private void UpdateSlideCardSelection()
        {
            for (int i = 0; i < _slideCards.Count; i++)
            {
                SlideCard card = _slideCards[i];
                bool selected = i == _slideIndex;
                card.Selected = selected;
                card.Root.Background = selected ? BrushUtil.GetBrush("#EDF4FF") : Brushes.Transparent;
                card.Root.BorderBrush = selected ? Ui.Accent : Brushes.Transparent;
            }
        }

        private void UpdateSlideFooterButtons()
        {
            if (_slideUpButton == null || _pres == null) return;
            _slideUpButton.IsEnabled = _slideIndex > 0;
            _slideDownButton.IsEnabled = _slideIndex < _pres.Slides.Count - 1;
            _slideCopyButton.IsEnabled = _pres.Slides.Count > 0;
            _slideDeleteButton.IsEnabled = _pres.Slides.Count > 1;
        }

        private void RefreshCurrentThumbnail()
        {
            if (_pres == null || _slideCards.Count != _pres.Slides.Count) return;
            if (_slideIndex < 0 || _slideIndex >= _slideCards.Count) return;
            SlideModel slide = CurrentSlide;
            SlideCard card = _slideCards[_slideIndex];
            card.Preview.SetSlide(slide, _pres.Width, _pres.Height);
            card.ThumbnailHost.Background = BrushUtil.GetBrush(string.IsNullOrEmpty(slide.Background) ? "#FFFFFF" : slide.Background);
        }

        private void BringCurrentSlideIntoView()
        {
            if (_slideIndex < 0 || _slideIndex >= _slideCards.Count) return;
            SlideCard card = _slideCards[_slideIndex];
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_slideCards.Count > _slideIndex) card.Root.BringIntoView();
            }), DispatcherPriority.Loaded);
        }

        private void SelectSlide(int index)
        {
            if (_pres == null || index < 0 || index >= _pres.Slides.Count) return;
            if (_editor.IsEditingText) _editor.CommitTextEdit();
            if (index == _slideIndex)
            {
                BringCurrentSlideIntoView();
                return;
            }
            _slideIndex = index;
            _freshTextId = null;
            _currentTool = EditorTool.Select;
            _editor.Reload(_pres, CurrentSlide, null);
            _editor.SetTool(EditorTool.Select);
            SyncToolButtons();
            UpdateToolHint();
            UpdateSlideCardSelection();
            UpdateSlideFooterButtons();
            BuildInspector();
            UpdateEmptyHint();
            UpdateStatus();
            BringCurrentSlideIntoView();
        }

        private void AfterSlideStructureChange()
        {
            _freshTextId = null;
            _currentTool = EditorTool.Select;
            _editor.Reload(_pres, CurrentSlide, null);
            _editor.SetTool(EditorTool.Select);
            SyncToolButtons();
            UpdateToolHint();
            RebuildSlideList();
            BuildInspector();
            UpdateEmptyHint();
            UpdateStatus();
        }

        private void AddSlide()
        {
            if (_editor.IsEditingText) _editor.CommitTextEdit();
            PushUndo();
            int insertAt = Math.Min(_pres.Slides.Count, _slideIndex + 1);
            _pres.Slides.Insert(insertAt, new SlideModel());
            _slideIndex = insertAt;
            MarkDirty();
            AfterSlideStructureChange();
        }

        private void DuplicateSlide()
        {
            if (_editor.IsEditingText) _editor.CommitTextEdit();
            if (CurrentSlide == null) return;
            PushUndo();
            int insertAt = _slideIndex + 1;
            SlideModel copy = CurrentSlide.Clone(true);
            _pres.Slides.Insert(insertAt, copy);
            _slideIndex = insertAt;
            MarkDirty();
            AfterSlideStructureChange();
        }

        private void DeleteSlide()
        {
            if (_editor.IsEditingText) _editor.CommitTextEdit();
            if (_pres.Slides.Count <= 1)
            {
                MessageBox.Show(this, "演示文稿至少需要保留一张幻灯片。", "轻PPT",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            PushUndo();
            _pres.Slides.RemoveAt(_slideIndex);
            if (_slideIndex >= _pres.Slides.Count) _slideIndex = _pres.Slides.Count - 1;
            MarkDirty();
            AfterSlideStructureChange();
        }

        private void MoveSlide(int delta)
        {
            if (_editor.IsEditingText) _editor.CommitTextEdit();
            int target = _slideIndex + delta;
            if (target < 0 || target >= _pres.Slides.Count) return;
            PushUndo();
            SlideModel s = _pres.Slides[_slideIndex];
            _pres.Slides.RemoveAt(_slideIndex);
            _pres.Slides.Insert(target, s);
            _slideIndex = target;
            MarkDirty();
            AfterSlideStructureChange();
        }
    }
}
