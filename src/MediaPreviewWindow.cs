using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LightPPT
{
    /// <summary>
    /// Modal preview player for a Video or Audio element. Video is played with
    /// WPF MediaElement; the actual decoding support depends on installed
    /// Windows media codecs.
    /// </summary>
    public class MediaPreviewWindow : Window
    {
        private readonly ElementModel _element;
        private MediaElement _media;
        private Button _playButton;
        private TextBlock _statusText;
        private bool _started;
        private bool _isPlaying;

        public MediaPreviewWindow(ElementModel element)
        {
            _element = element;
            bool video = element.Kind == ElementKind.Video;
            Title = (video ? "视频预览" : "音频预览") + " - 轻PPT";
            Width = video ? 720 : 440;
            Height = video ? 520 : 270;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Background = BrushUtil.GetBrush("#0F172A");
            FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
            UseLayoutRounding = true;

            Grid root = new Grid();
            root.Background = BrushUtil.GetBrush("#0F172A");
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(54) });

            Grid mediaArea = new Grid();
            mediaArea.Background = Brushes.Black;
            if (!video)
            {
                if (element.ImageData != null && element.ImageData.Length > 0)
                {
                    Image poster = new Image();
                    poster.Source = ImageUtil.GetBitmap(element.ImageData);
                    poster.Stretch = Stretch.Uniform;
                    poster.Margin = new Thickness(18);
                    mediaArea.Children.Add(poster);
                }
                else
                {
                    TextBlock audioLabel = new TextBlock();
                    audioLabel.Text = "♪  音频";
                    audioLabel.Foreground = Brushes.White;
                    audioLabel.FontSize = 34;
                    audioLabel.HorizontalAlignment = HorizontalAlignment.Center;
                    audioLabel.VerticalAlignment = VerticalAlignment.Center;
                    mediaArea.Children.Add(audioLabel);
                }
            }

            _media = new MediaElement();
            _media.LoadedBehavior = MediaState.Manual;
            _media.UnloadedBehavior = MediaState.Manual;
            _media.Stretch = Stretch.Uniform;
            _media.Volume = 1.0;
            _media.Visibility = Visibility.Visible;
            _media.Opacity = video ? 1.0 : 0.0;
            mediaArea.Children.Add(_media);

            _statusText = new TextBlock();
            _statusText.Foreground = Brushes.White;
            _statusText.FontSize = 14;
            _statusText.TextAlignment = TextAlignment.Center;
            _statusText.TextWrapping = TextWrapping.Wrap;
            _statusText.VerticalAlignment = VerticalAlignment.Center;
            _statusText.HorizontalAlignment = HorizontalAlignment.Center;
            _statusText.Margin = new Thickness(20);
            _statusText.Visibility = Visibility.Collapsed;
            mediaArea.Children.Add(_statusText);

            Grid.SetRow(mediaArea, 0);
            root.Children.Add(mediaArea);

            Border bar = new Border();
            bar.Background = BrushUtil.GetBrush("#111827");
            bar.Padding = new Thickness(16, 0, 16, 0);
            Grid barGrid = new Grid();
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.VerticalAlignment = VerticalAlignment.Center;
            _playButton = new Button();
            _playButton.Content = "暂停";
            _playButton.Style = Ui.PrimaryButtonStyle;
            _playButton.Foreground = Brushes.White;
            _playButton.Height = 34;
            _playButton.Width = 88;
            _playButton.Margin = new Thickness(0, 0, 8, 0);
            _playButton.Click += delegate { TogglePlay(); };
            buttons.Children.Add(_playButton);
            Button close = new Button();
            close.Content = "关闭";
            close.Style = Ui.SecondaryButtonStyle;
            close.Height = 34;
            close.Width = 76;
            close.Click += delegate { Close(); };
            buttons.Children.Add(close);
            Grid.SetColumn(buttons, 0);
            barGrid.Children.Add(buttons);

            TextBlock name = new TextBlock();
            name.Text = string.IsNullOrEmpty(element.MediaName) ? (video ? "视频" : "音频") : element.MediaName;
            name.Foreground = BrushUtil.GetBrush("#CBD5E1");
            name.FontSize = 12;
            name.VerticalAlignment = VerticalAlignment.Center;
            name.HorizontalAlignment = HorizontalAlignment.Center;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.Margin = new Thickness(14, 0, 14, 0);
            Grid.SetColumn(name, 1);
            barGrid.Children.Add(name);

            TextBlock tip = new TextBlock();
            tip.Text = "空格：播放 / 暂停   Esc：关闭";
            tip.Foreground = BrushUtil.GetBrush("#64748B");
            tip.FontSize = 11.5;
            tip.VerticalAlignment = VerticalAlignment.Center;
            tip.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(tip, 2);
            barGrid.Children.Add(tip);

            bar.Child = barGrid;
            Grid.SetRow(bar, 1);
            root.Children.Add(bar);
            Content = root;

            _media.MediaEnded += delegate
            {
                _isPlaying = false;
                _playButton.Content = "重播";
            };
            _media.MediaFailed += delegate(object s, ExceptionRoutedEventArgs args)
            {
                _isPlaying = false;
                _statusText.Text = "无法播放此文件。\n当前系统可能缺少对应解码器、音频设备不可用，或文件格式不受支持。";
                _statusText.Visibility = Visibility.Visible;
                if (video) _media.Visibility = Visibility.Hidden;
                _playButton.Content = "重试";
            };
            Loaded += OnLoaded;
            Closed += delegate
            {
                try { _media.Stop(); _media.Close(); } catch { }
            };
            PreviewKeyDown += delegate(object s, KeyEventArgs args)
            {
                if (args.Key == Key.Escape) { Close(); args.Handled = true; }
                else if (args.Key == Key.Space) { TogglePlay(); args.Handled = true; }
            };
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_started) return;
            _started = true;
            if (_element.MediaData == null || _element.MediaData.Length == 0)
            {
                _statusText.Text = "没有可播放的媒体数据。";
                _statusText.Visibility = Visibility.Visible;
                return;
            }
            try
            {
                string path = MediaUtil.GetTempMediaPath(_element.MediaData, _element.MediaExt);
                _media.Source = new Uri(path, UriKind.Absolute);
                _media.Play();
                _isPlaying = true;
            }
            catch (Exception ex)
            {
                _statusText.Text = "无法播放：" + ex.Message;
                _statusText.Visibility = Visibility.Visible;
            }
        }

        private void TogglePlay()
        {
            if (_media.Source == null) return;
            if (_playButton.Content as string == "重播" || _playButton.Content as string == "重试")
            {
                try { _media.Position = TimeSpan.Zero; _media.Play(); _isPlaying = true; } catch { }
                _statusText.Visibility = Visibility.Collapsed;
                _playButton.Content = "暂停";
                return;
            }
            if (_isPlaying)
            {
                _media.Pause();
                _isPlaying = false;
                _playButton.Content = "播放";
            }
            else
            {
                _media.Play();
                _isPlaying = true;
                _playButton.Content = "暂停";
            }
        }
    }
}
