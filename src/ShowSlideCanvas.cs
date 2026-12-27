using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LightPPT
{
    /// <summary>
    /// Slideshow slide surface. It extends the normal slide drawing with embedded
    /// media playback (video/audio) and exposes the visual for each element so the
    /// slideshow window can animate it.
    /// </summary>
    public class ShowSlideCanvas : Canvas
    {
        private class MediaInfo
        {
            public ElementModel Element;
            public Grid Container;
            public Image Poster;
            public MediaElement Player;
            public Border Badge;
            public TextBlock BadgeText;
            public TextBlock ErrorText;
            public bool IsVideo;
            public bool Playing;
            public bool Started;
            public bool Ended;
            public bool Failed;
        }

        private PresentationModel _pres;
        private SlideModel _slide;
        private readonly Dictionary<ElementModel, FrameworkElement> _visuals =
            new Dictionary<ElementModel, FrameworkElement>();
        private readonly Dictionary<ElementModel, MediaInfo> _media = new Dictionary<ElementModel, MediaInfo>();
        private bool _pendingAutoPlay;

        public ShowSlideCanvas()
        {
            ClipToBounds = true;
            Background = Brushes.White;
            PreviewMouseLeftButtonDown += OnPreviewMouseLeftButtonDown;
            Loaded += delegate
            {
                if (_pendingAutoPlay) StartAutoPlayMedia();
            };
        }

        public void SetSlide(PresentationModel pres, SlideModel slide)
        {
            StopMedia();
            Children.Clear();
            _visuals.Clear();
            _media.Clear();
            _pendingAutoPlay = false;
            _pres = pres;
            _slide = slide;
            if (pres == null || slide == null) return;
            Width = Math.Max(1, pres.Width);
            Height = Math.Max(1, pres.Height);
            Background = BrushUtil.GetBrush(string.IsNullOrEmpty(slide.Background) ? "#FFFFFF" : slide.Background);
            for (int i = 0; i < slide.Elements.Count; i++)
            {
                ElementModel e = slide.Elements[i];
                if (e.Kind == ElementKind.Video || e.Kind == ElementKind.Audio)
                {
                    MediaInfo info = CreateMediaInfo(e);
                    Canvas.SetLeft(info.Container, e.X);
                    Canvas.SetTop(info.Container, e.Y);
                    Children.Add(info.Container);
                    _media[e] = info;
                    _visuals[e] = info.Container;
                }
                else
                {
                    ElementVisual v = new ElementVisual(e);
                    Canvas.SetLeft(v, e.X);
                    Canvas.SetTop(v, e.Y);
                    Children.Add(v);
                    _visuals[e] = v;
                }
            }
        }

        public FrameworkElement GetVisual(ElementModel e)
        {
            if (e == null) return null;
            FrameworkElement v;
            return _visuals.TryGetValue(e, out v) ? v : null;
        }

        private MediaInfo CreateMediaInfo(ElementModel e)
        {
            MediaInfo info = new MediaInfo();
            info.Element = e;
            info.IsVideo = e.Kind == ElementKind.Video;

            Grid container = new Grid();
            container.Width = Math.Max(1, e.W);
            container.Height = Math.Max(1, e.H);
            container.ClipToBounds = true;
            info.Container = container;

            Image poster = new Image();
            poster.Stretch = Stretch.Fill;
            poster.IsHitTestVisible = false;
            BitmapSource source = null;
            if (e.ImageData != null && e.ImageData.Length > 0)
            {
                source = ImageUtil.GetBitmap(e.ImageData);
            }
            if (source == null)
            {
                byte[] generated = MediaCardRenderer.RenderToPng(e);
                source = ImageUtil.GetBitmap(generated);
            }
            poster.Source = source;
            container.Children.Add(poster);
            info.Poster = poster;

            MediaElement player = new MediaElement();
            player.LoadedBehavior = MediaState.Manual;
            player.UnloadedBehavior = MediaState.Manual;
            player.Stretch = Stretch.Fill;
            player.StretchDirection = StretchDirection.Both;
            player.Volume = 1.0;
            player.IsHitTestVisible = false;
            if (info.IsVideo)
            {
                player.Visibility = Visibility.Hidden;
            }
            else
            {
                // Audio-only playback must still be part of the active visual
                // tree. A transparent but Visible MediaElement is more reliable
                // than a Hidden one across WPF media stacks.
                player.Visibility = Visibility.Visible;
                player.Opacity = 0;
            }
            player.MediaEnded += delegate { OnMediaEnded(info); };
            player.MediaFailed += delegate
            {
                info.Failed = true;
                info.Playing = false;
                info.Ended = false;
                UpdateMediaVisual(info);
            };
            container.Children.Add(player);
            info.Player = player;

            Border badge = new Border();
            badge.Background = BrushUtil.GetBrush("#A6000000");
            badge.BorderBrush = new SolidColorBrush(Color.FromArgb(110, 255, 255, 255));
            badge.BorderThickness = new Thickness(1);
            badge.CornerRadius = new CornerRadius(26);
            badge.Width = info.IsVideo ? 54 : 36;
            badge.Height = info.IsVideo ? 54 : 36;
            badge.HorizontalAlignment = info.IsVideo ? HorizontalAlignment.Center : HorizontalAlignment.Right;
            badge.VerticalAlignment = info.IsVideo ? VerticalAlignment.Center : VerticalAlignment.Bottom;
            badge.Margin = info.IsVideo ? new Thickness(0) : new Thickness(0, 0, 6, 6);
            badge.IsHitTestVisible = false;
            TextBlock badgeText = new TextBlock();
            badgeText.Text = "▶";
            badgeText.Foreground = Brushes.White;
            badgeText.FontSize = info.IsVideo ? 21 : 14;
            badgeText.FontWeight = FontWeights.Bold;
            badgeText.HorizontalAlignment = HorizontalAlignment.Center;
            badgeText.VerticalAlignment = VerticalAlignment.Center;
            badge.Child = badgeText;
            container.Children.Add(badge);
            info.Badge = badge;
            info.BadgeText = badgeText;

            TextBlock error = new TextBlock();
            error.Text = "无法播放";
            error.Foreground = Brushes.White;
            error.FontSize = info.IsVideo ? 18 : 12;
            error.FontWeight = FontWeights.SemiBold;
            error.HorizontalAlignment = HorizontalAlignment.Right;
            error.VerticalAlignment = VerticalAlignment.Bottom;
            error.Margin = info.IsVideo ? new Thickness(0, 0, 14, 12) : new Thickness(0, 0, 8, 44);
            error.Visibility = Visibility.Collapsed;
            container.Children.Add(error);
            info.ErrorText = error;
            return info;
        }

        private void UpdateMediaVisual(MediaInfo info)
        {
            if (info == null) return;
            if (!info.IsVideo)
            {
                info.Poster.Visibility = Visibility.Visible;
                info.Player.Visibility = Visibility.Visible;
                info.Player.Opacity = 0;
                info.Badge.Visibility = Visibility.Visible;
                info.BadgeText.Text = info.Failed ? "!" : (info.Playing ? "❚❚" : "▶");
            }
            else if (info.Playing)
            {
                info.Poster.Visibility = Visibility.Collapsed;
                info.Player.Visibility = Visibility.Visible;
                info.Badge.Visibility = Visibility.Collapsed;
            }
            else if (info.Failed)
            {
                info.Poster.Visibility = Visibility.Visible;
                info.Player.Visibility = Visibility.Hidden;
                info.Badge.Visibility = Visibility.Collapsed;
            }
            else
            {
                info.Poster.Visibility = Visibility.Visible;
                info.Player.Visibility = Visibility.Hidden;
                info.Badge.Visibility = Visibility.Visible;
                info.BadgeText.Text = "▶";
            }
            info.ErrorText.Visibility = info.Failed ? Visibility.Visible : Visibility.Collapsed;
        }

        private void StartMedia(MediaInfo info)
        {
            if (info == null || info.Element.MediaData == null || info.Element.MediaData.Length == 0) return;
            if (info.Failed) return;
            try
            {
                if (info.Player.Source == null)
                {
                    string path = MediaUtil.GetTempMediaPath(info.Element.MediaData, info.Element.MediaExt);
                    info.Player.Source = new Uri(path, UriKind.Absolute);
                }
                info.Started = true;
                info.Ended = false;
                info.Player.Position = TimeSpan.Zero;
                info.Playing = true;
                info.Player.Play();
                UpdateMediaVisual(info);
            }
            catch
            {
                info.Failed = true;
                info.Playing = false;
                UpdateMediaVisual(info);
            }
        }

        private void PauseMedia(MediaInfo info)
        {
            if (info == null) return;
            try { info.Player.Pause(); } catch { }
            info.Playing = false;
            UpdateMediaVisual(info);
        }

        private void ResumeMedia(MediaInfo info)
        {
            if (info == null) return;
            if (info.Ended)
            {
                info.Ended = false;
                try { info.Player.Position = TimeSpan.Zero; } catch { }
            }
            info.Playing = true;
            info.Player.Play();
            UpdateMediaVisual(info);
        }

        private void ToggleMedia(MediaInfo info)
        {
            if (info == null) return;
            if (info.Failed)
            {
                // Let a click retry after a transient codec/load issue.
                info.Failed = false;
                info.ErrorText.Visibility = Visibility.Collapsed;
                info.Started = false;
                info.Player.Source = null;
                StartMedia(info);
                return;
            }
            if (!info.Started) StartMedia(info);
            else if (info.Playing) PauseMedia(info);
            else ResumeMedia(info);
        }

        private void OnMediaEnded(MediaInfo info)
        {
            if (info == null) return;
            if (info.Element.Loop)
            {
                try
                {
                    info.Player.Position = TimeSpan.Zero;
                    info.Playing = true;
                    info.Player.Play();
                    UpdateMediaVisual(info);
                }
                catch
                {
                    info.Playing = false;
                    info.Ended = true;
                    UpdateMediaVisual(info);
                }
                return;
            }
            info.Playing = false;
            info.Ended = true;
            // Keep the player frame for video, show the replay badge.
            if (info.IsVideo)
            {
                info.Player.Visibility = Visibility.Visible;
                info.Poster.Visibility = Visibility.Collapsed;
                info.Badge.Visibility = Visibility.Visible;
                info.BadgeText.Text = "▶";
            }
            else
            {
                UpdateMediaVisual(info);
            }
        }

        public void StartAutoPlayMedia()
        {
            if (!IsLoaded)
            {
                _pendingAutoPlay = true;
                return;
            }
            _pendingAutoPlay = false;
            foreach (KeyValuePair<ElementModel, MediaInfo> pair in _media)
            {
                MediaInfo info = pair.Value;
                if (!info.Element.AutoPlay || info.Started || info.Failed) continue;
                if (info.Container.Visibility != Visibility.Visible) continue;
                StartMedia(info);
            }
        }

        public void StopMedia()
        {
            foreach (KeyValuePair<ElementModel, MediaInfo> pair in _media)
            {
                MediaInfo info = pair.Value;
                try { info.Player.Stop(); } catch { }
                try { info.Player.Close(); } catch { }
                info.Playing = false;
            }
        }

        public void PauseMediaFor(ElementModel e)
        {
            if (e == null) return;
            MediaInfo info;
            if (_media.TryGetValue(e, out info)) PauseMedia(info);
        }

        public void StopMediaFor(ElementModel e)
        {
            if (e == null) return;
            MediaInfo info;
            if (!_media.TryGetValue(e, out info)) return;
            try { info.Player.Stop(); } catch { }
            info.Playing = false;
            info.Started = false;
            info.Ended = false;
            info.Player.Source = null;
            UpdateMediaVisual(info);
        }

        private void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_slide == null) return;
            Point p = e.GetPosition(this);
            for (int i = _slide.Elements.Count - 1; i >= 0; i--)
            {
                ElementModel el = _slide.Elements[i];
                if (el.Kind != ElementKind.Video && el.Kind != ElementKind.Audio) continue;
                if (p.X < el.X || p.Y < el.Y || p.X > el.X + el.W || p.Y > el.Y + el.H) continue;
                MediaInfo info;
                if (!_media.TryGetValue(el, out info)) continue;
                if (info.Container.Visibility != Visibility.Visible) continue;
                ToggleMedia(info);
                e.Handled = true;
                return;
            }
        }
    }
}
