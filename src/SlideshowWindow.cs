using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace LightPPT
{
    /// <summary>
    /// Borderless full-screen show. It plays slide animations, special effects and
    /// embedded media. A click triggers the next animation while any remain; once
    /// the slide's animation list is finished, it advances to the next slide.
    /// </summary>
    public class SlideshowWindow : Window
    {
        private readonly PresentationModel _pres;
        private int _index;
        private ShowSlideCanvas _slideCanvas;
        private TextBlock _pageText;
        private TextBlock _hintText;
        private Border _overlay;
        private DispatcherTimer _hideTimer;
        private FireworksLayer _fx;

        private sealed class ShowBeat
        {
            public List<AnimationModel> Animations = new List<AnimationModel>();
        }

        private sealed class ShowStep
        {
            public bool StartOnClick;
            public List<ShowBeat> Beats = new List<ShowBeat>();
        }

        private int _generation;
        private readonly List<DispatcherTimer> _animTimers = new List<DispatcherTimer>();
        private List<ShowStep> _showSteps = new List<ShowStep>();
        private int _stepIndex;
        private bool _stepRunning;
        private bool _transitionRunning;
        private DispatcherTimer _transitionTimer;

        public SlideshowWindow(PresentationModel pres, int startIndex)
        {
            _pres = pres;
            _index = Math.Max(0, Math.Min(pres.Slides.Count - 1, startIndex));

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Background = Brushes.Black;
            Topmost = true;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Cursor = Cursors.Arrow;
            UseLayoutRounding = true;

            Grid root = new Grid();
            root.Background = Brushes.Black;

            _slideCanvas = new ShowSlideCanvas();
            Viewbox viewbox = new Viewbox();
            viewbox.ClipToBounds = true;
            viewbox.Stretch = Stretch.Uniform;
            viewbox.HorizontalAlignment = HorizontalAlignment.Stretch;
            viewbox.VerticalAlignment = VerticalAlignment.Stretch;
            viewbox.Child = _slideCanvas;
            root.Children.Add(viewbox);

            _overlay = new Border();
            _overlay.Background = BrushUtil.GetBrush("#A6000000");
            _overlay.CornerRadius = new CornerRadius(18);
            _overlay.Padding = new Thickness(16, 7, 16, 7);
            _overlay.HorizontalAlignment = HorizontalAlignment.Center;
            _overlay.VerticalAlignment = VerticalAlignment.Bottom;
            _overlay.Margin = new Thickness(0, 0, 0, 26);
            _overlay.IsHitTestVisible = false;

            StackPanel panel = new StackPanel();
            panel.Orientation = Orientation.Horizontal;
            _pageText = new TextBlock();
            _pageText.Foreground = Brushes.White;
            _pageText.FontSize = 13;
            _pageText.FontWeight = FontWeights.SemiBold;
            _pageText.VerticalAlignment = VerticalAlignment.Center;
            _hintText = new TextBlock();
            _hintText.Foreground = BrushUtil.GetBrush("#D7DEEA");
            _hintText.FontSize = 12;
            _hintText.VerticalAlignment = VerticalAlignment.Center;
            _hintText.Margin = new Thickness(18, 0, 0, 0);
            panel.Children.Add(_pageText);
            panel.Children.Add(_hintText);
            _overlay.Child = panel;
            root.Children.Add(_overlay);

            _fx = new FireworksLayer();
            root.Children.Add(_fx);

            Content = root;

            _hideTimer = new DispatcherTimer();
            _hideTimer.Interval = TimeSpan.FromSeconds(2.8);
            _hideTimer.Tick += delegate
            {
                _hideTimer.Stop();
                if (_overlay != null) _overlay.Visibility = Visibility.Hidden;
            };

            Loaded += OnLoaded;
            Closed += delegate
            {
                if (_hideTimer != null) _hideTimer.Stop();
                StopPlayback();
                if (_slideCanvas != null) _slideCanvas.StopMedia();
            };
            PreviewKeyDown += OnPreviewKeyDown;
            MouseMove += delegate { ShowOverlay(); };
            MouseLeftButtonDown += delegate
            {
                ShowOverlay();
                Advance();
            };
            MouseRightButtonDown += delegate
            {
                ShowOverlay();
                Previous();
            };

            ShowSlide(_index);
        }

        private SlideModel CurrentSlide
        {
            get
            {
                if (_pres == null || _pres.Slides.Count == 0) return null;
                return _pres.Slides[_index];
            }
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Maximized;
            Activate();
            Focus();
            Keyboard.Focus(this);
            ShowOverlay();
        }

        private void ShowOverlay()
        {
            if (_overlay == null) return;
            _overlay.Visibility = Visibility.Visible;
            if (_hideTimer != null)
            {
                _hideTimer.Stop();
                _hideTimer.Start();
            }
        }

        private void StopPlayback()
        {
            _generation++;
            _stepRunning = false;
            _stepIndex = 0;
            _transitionRunning = false;
            if (_transitionTimer != null)
            {
                _transitionTimer.Stop();
                _transitionTimer = null;
            }
            _showSteps = new List<ShowStep>();
            for (int i = 0; i < _animTimers.Count; i++)
            {
                if (_animTimers[i] != null) _animTimers[i].Stop();
            }
            _animTimers.Clear();
            ResetTransitionVisual();
            if (_fx != null) _fx.Stop();
        }

        private void ShowSlide(int newIndex)
        {
            if (_pres == null || _pres.Slides.Count == 0) return;
            StopPlayback();
            _index = Math.Max(0, Math.Min(_pres.Slides.Count - 1, newIndex));
            SlideModel slide = CurrentSlide;
            _stepIndex = 0;
            _showSteps = BuildShowSteps(slide);

            _slideCanvas.SetSlide(_pres, slide);
            ApplyInitialVisibility(slide);
            _pageText.Text = string.Format("第 {0} / {1} 页", _index + 1, _pres.Slides.Count);
            _hintText.Text = slide.Animations.Count > 0
                ? "单击 / → 播放动画 · 动画完后翻页 · Esc 退出"
                : "单击 / → 翻页 · Esc 退出";

            BeginSlidePlayback(slide);
            ShowOverlay();
        }

        private void ApplyInitialVisibility(SlideModel slide)
        {
            if (slide == null) return;
            for (int i = 0; i < slide.Elements.Count; i++)
            {
                ElementModel e = slide.Elements[i];
                AnimationModel first = null;
                for (int j = 0; j < slide.Animations.Count; j++)
                {
                    AnimationModel a = slide.Animations[j];
                    if (!string.IsNullOrEmpty(a.TargetElementId) && a.TargetElementId == e.Id)
                    {
                        first = a;
                        break;
                    }
                }
                if (first != null && AnimationModel.IsEntrance(first.Effect))
                {
                    FrameworkElement v = _slideCanvas.GetVisual(e);
                    if (v != null)
                    {
                        v.Visibility = Visibility.Hidden;
                        v.Opacity = 1;
                        v.RenderTransform = Transform.Identity;
                    }
                }
            }
        }

        // ------------------------------------------------------------------
        // Slide transitions and animation sequencing
        // ------------------------------------------------------------------

        private void BeginSlidePlayback(SlideModel slide)
        {
            if (slide == null) return;
            string effect = slide.TransitionEffect ?? "";
            int duration = slide.TransitionDurationMs;
            if (string.IsNullOrEmpty(effect) || duration <= 0 ||
                string.Equals(effect, "cut", StringComparison.OrdinalIgnoreCase))
            {
                BeginSlideAnimations();
                return;
            }
            StartSlideTransition(effect, duration, _generation, BeginSlideAnimations);
        }

        private void BeginSlideAnimations()
        {
            if (_slideCanvas != null) _slideCanvas.StartAutoPlayMedia();
            if (_showSteps.Count > 0 && !_showSteps[0].StartOnClick) StartShowStep(0);
        }

        private void ResetTransitionVisual()
        {
            if (_slideCanvas == null) return;
            _slideCanvas.BeginAnimation(UIElement.OpacityProperty, null);
            _slideCanvas.Opacity = 1;
            _slideCanvas.RenderTransform = Transform.Identity;
            _slideCanvas.RenderTransformOrigin = new Point(0, 0);
            _slideCanvas.Clip = null;
        }

        private void StartSlideTransition(string effect, int durationMs, int gen, Action completed)
        {
            _transitionRunning = true;
            _transitionTimer = null;
            ResetTransitionVisual();
            string key = (effect ?? "").ToLowerInvariant();
            TimeSpan dur = TimeSpan.FromMilliseconds(Math.Max(1, durationMs));
            double w = Math.Max(1, _pres.Width);
            double h = Math.Max(1, _pres.Height);
            bool handled = true;

            if (key == "fade" || key == "fade-black" || key == "dissolve" ||
                key.StartsWith("split-", StringComparison.Ordinal) ||
                key == "other" || key == "random")
            {
                _slideCanvas.Opacity = 0;
                _slideCanvas.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, dur));
            }
            else if (key.StartsWith("push-", StringComparison.Ordinal) ||
                     key.StartsWith("cover-", StringComparison.Ordinal) ||
                     key.StartsWith("reveal-", StringComparison.Ordinal))
            {
                string dir = key.Substring(key.IndexOf('-') + 1);
                double startX = 0, startY = 0;
                if (dir == "left") startX = -w;
                else if (dir == "right") startX = w;
                else if (dir == "up") startY = -h;
                else if (dir == "down") startY = h;
                else handled = false;
                if (handled)
                {
                    TranslateTransform tt = new TranslateTransform(startX, startY);
                    _slideCanvas.RenderTransform = tt;
                    if (startX != 0)
                        tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(startX, 0, dur));
                    if (startY != 0)
                        tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(startY, 0, dur));
                }
            }
            else if (key.StartsWith("wipe-", StringComparison.Ordinal))
            {
                string dir = key.Substring(key.IndexOf('-') + 1);
                Rect startRect;
                if (dir == "left") startRect = new Rect(0, 0, 0, h);
                else if (dir == "right") startRect = new Rect(w, 0, 0, h);
                else if (dir == "up") startRect = new Rect(0, 0, w, 0);
                else if (dir == "down") startRect = new Rect(0, h, w, 0);
                else
                {
                    handled = false;
                    startRect = new Rect(0, 0, w, h);
                }
                if (handled)
                {
                    Rect fullRect = new Rect(0, 0, w, h);
                    RectangleGeometry clip = new RectangleGeometry(startRect);
                    clip.BeginAnimation(RectangleGeometry.RectProperty, new RectAnimation(startRect, fullRect, dur));
                    _slideCanvas.Clip = clip;
                }
            }
            else if (key == "zoom-in" || key == "zoom-out")
            {
                double startScale = key == "zoom-in" ? 0.82 : 1.18;
                _slideCanvas.RenderTransformOrigin = new Point(0.5, 0.5);
                ScaleTransform st = new ScaleTransform(startScale, startScale);
                _slideCanvas.RenderTransform = st;
                st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(startScale, 1, dur));
                st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(startScale, 1, dur));
            }
            else
            {
                handled = false;
            }

            if (!handled)
            {
                _slideCanvas.Opacity = 0;
                _slideCanvas.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, dur));
            }

            DispatcherTimer timer = new DispatcherTimer();
            timer.Interval = dur;
            _transitionTimer = timer;
            timer.Tick += delegate
            {
                timer.Stop();
                if (gen != _generation) return;
                if (_transitionTimer == timer) _transitionTimer = null;
                _transitionRunning = false;
                ResetTransitionVisual();
                if (completed != null) completed();
            };
            timer.Start();
        }

        private List<ShowStep> BuildShowSteps(SlideModel slide)
        {
            List<ShowStep> steps = new List<ShowStep>();
            if (slide == null) return steps;
            ShowStep current = null;
            for (int i = 0; i < slide.Animations.Count; i++)
            {
                AnimationModel a = slide.Animations[i];
                if (a == null) continue;
                bool special = a.IsSlideEffect || AnimationModel.IsSpecialEffect(a.Effect);
                if (current == null || a.Trigger == AnimationTrigger.OnClick)
                {
                    current = new ShowStep();
                    current.StartOnClick = a.Trigger == AnimationTrigger.OnClick;
                    steps.Add(current);
                    ShowBeat firstBeat = new ShowBeat();
                    firstBeat.Animations.Add(a);
                    current.Beats.Add(firstBeat);
                    continue;
                }
                ShowBeat lastBeat = current.Beats.Count > 0 ? current.Beats[current.Beats.Count - 1] : null;
                if (a.Trigger == AnimationTrigger.WithPrevious && lastBeat != null && !special)
                {
                    lastBeat.Animations.Add(a);
                }
                else
                {
                    ShowBeat beat = new ShowBeat();
                    beat.Animations.Add(a);
                    current.Beats.Add(beat);
                }
            }
            return steps;
        }

        private void StartShowStep(int index)
        {
            if (_stepRunning || index < 0 || index >= _showSteps.Count) return;
            _stepRunning = true;
            _stepIndex = index;
            StartShowBeat(index, 0, _generation);
        }

        private void StartShowBeat(int stepIndex, int beatIndex, int gen)
        {
            if (gen != _generation || !_stepRunning) return;
            if (stepIndex < 0 || stepIndex >= _showSteps.Count)
            {
                FinishShowStep(gen);
                return;
            }
            ShowStep step = _showSteps[stepIndex];
            if (beatIndex >= step.Beats.Count)
            {
                FinishShowStep(gen);
                return;
            }
            ShowBeat beat = step.Beats[beatIndex];
            if (beat.Animations.Count == 0)
            {
                StartShowBeat(stepIndex, beatIndex + 1, gen);
                return;
            }
            int remaining = beat.Animations.Count;
            for (int i = 0; i < beat.Animations.Count; i++)
            {
                AnimationModel a = beat.Animations[i];
                StartAnimation(a, gen, delegate
                {
                    if (gen != _generation) return;
                    remaining--;
                    if (remaining == 0) StartShowBeat(stepIndex, beatIndex + 1, gen);
                });
            }
        }

        private void FinishShowStep(int gen)
        {
            if (gen != _generation || !_stepRunning) return;
            _stepRunning = false;
            _stepIndex++;
            if (_stepIndex < _showSteps.Count && !_showSteps[_stepIndex].StartOnClick)
            {
                StartShowStep(_stepIndex);
            }
        }

        private void StartAnimation(AnimationModel a, int gen, Action completed)
        {
            SlideModel slide = CurrentSlide;
            if (a == null || slide == null)
            {
                if (completed != null) completed();
                return;
            }

            if (a.IsSlideEffect || string.IsNullOrEmpty(a.TargetElementId))
            {
                if (a.Effect == AnimationEffect.Fireworks || a.Effect == AnimationEffect.Confetti)
                {
                    if (_fx == null)
                    {
                        if (completed != null) completed();
                        return;
                    }
                    _fx.Play(a.Effect, Math.Max(600, a.DurationMs), delegate
                    {
                        if (gen == _generation && completed != null) completed();
                    });
                    return;
                }
                if (completed != null) completed();
                return;
            }

            ElementModel e = slide.FindById(a.TargetElementId);
            FrameworkElement visual = e == null ? null : _slideCanvas.GetVisual(e);
            if (e == null || visual == null)
            {
                if (completed != null) completed();
                return;
            }

            int duration = Math.Max(1, Math.Min(60000, a.DurationMs));
            bool entrance = AnimationModel.IsEntrance(a.Effect);
            bool exit = AnimationModel.IsExit(a.Effect);

            if (a.Effect == AnimationEffect.Appear)
            {
                visual.Visibility = Visibility.Visible;
                visual.Opacity = 1;
                visual.RenderTransform = Transform.Identity;
                if (entrance) _slideCanvas.StartAutoPlayMedia();
                if (completed != null) completed();
                return;
            }

            TranslateTransform translate = null;
            ScaleTransform scale = null;
            RotateTransform rotate = null;
            if (a.Effect != AnimationEffect.FadeIn && a.Effect != AnimationEffect.FadeOut)
            {
                TransformGroup group = new TransformGroup();
                scale = new ScaleTransform(1, 1);
                rotate = new RotateTransform(0);
                translate = new TranslateTransform(0, 0);
                group.Children.Add(scale);
                group.Children.Add(rotate);
                group.Children.Add(translate);
                visual.RenderTransformOrigin = new Point(0.5, 0.5);
                visual.RenderTransform = group;
            }
            else
            {
                visual.RenderTransform = Transform.Identity;
            }

            if (entrance)
            {
                visual.Visibility = Visibility.Visible;
                _slideCanvas.StartAutoPlayMedia();
            }
            TimeSpan dur = TimeSpan.FromMilliseconds(duration);
            double slideW = _pres.Width;
            double slideH = _pres.Height;
            double startX = 0, startY = 0, startScale = 1;
            bool holdMotionPath = false;
            Point motionEnd = new Point(0, 0);

            if (a.Effect == AnimationEffect.FadeIn)
            {
                visual.Opacity = 0;
                DoubleAnimation fade = new DoubleAnimation(0, 1, dur);
                visual.BeginAnimation(UIElement.OpacityProperty, fade);
            }
            else if (a.Effect == AnimationEffect.FlyInLeft || a.Effect == AnimationEffect.FlyInRight ||
                     a.Effect == AnimationEffect.FlyInTop || a.Effect == AnimationEffect.FlyInBottom)
            {
                visual.Opacity = 1;
                if (a.Effect == AnimationEffect.FlyInLeft) startX = -(e.X + e.W + 40);
                else if (a.Effect == AnimationEffect.FlyInRight) startX = slideW - e.X + 40;
                else if (a.Effect == AnimationEffect.FlyInTop) startY = -(e.Y + e.H + 40);
                else startY = slideH - e.Y + 40;
                translate.X = startX;
                translate.Y = startY;
                if (startX != 0) translate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(startX, 0, dur));
                if (startY != 0) translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(startY, 0, dur));
            }
            else if (a.Effect == AnimationEffect.ZoomIn)
            {
                startScale = 0.35;
                visual.Opacity = 0;
                scale.ScaleX = scale.ScaleY = startScale;
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(startScale, 1, dur));
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(startScale, 1, dur));
                visual.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, dur));
            }
            else if (a.Effect == AnimationEffect.ZoomOut)
            {
                visual.Opacity = 1;
                scale.ScaleX = scale.ScaleY = 1;
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 0.35, dur));
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, 0.35, dur));
                visual.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, dur));
            }
            else if (a.Effect == AnimationEffect.Pulse)
            {
                visual.Opacity = 1;
                scale.ScaleX = scale.ScaleY = 1;
                DoubleAnimationUsingKeyFrames sx = new DoubleAnimationUsingKeyFrames();
                sx.Duration = dur;
                sx.KeyFrames.Add(new EasingDoubleKeyFrame(1.14, KeyTime.FromPercent(0.45)));
                sx.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromPercent(1.0)));
                DoubleAnimationUsingKeyFrames sy = new DoubleAnimationUsingKeyFrames();
                sy.Duration = dur;
                sy.KeyFrames.Add(new EasingDoubleKeyFrame(1.14, KeyTime.FromPercent(0.45)));
                sy.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromPercent(1.0)));
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
            }
            else if (a.Effect == AnimationEffect.Spin)
            {
                visual.Opacity = 1;
                rotate.Angle = 0;
                rotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, dur));
            }
            else if (a.Effect == AnimationEffect.FadeOut)
            {
                visual.Opacity = 1;
                visual.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, dur));
            }
            else if (a.Effect == AnimationEffect.MotionPath)
            {
                PathGeometry motionPath = ParseMotionPath(a.MotionPath, _pres.Width, _pres.Height);
                if (motionPath == null)
                {
                    if (completed != null) completed();
                    return;
                }
                visual.Opacity = 1;
                translate.X = 0;
                translate.Y = 0;
                DoubleAnimationUsingPath pathX = new DoubleAnimationUsingPath();
                pathX.PathGeometry = motionPath;
                pathX.Source = PathAnimationSource.X;
                pathX.Duration = dur;
                DoubleAnimationUsingPath pathY = new DoubleAnimationUsingPath();
                pathY.PathGeometry = motionPath;
                pathY.Source = PathAnimationSource.Y;
                pathY.Duration = dur;
                translate.BeginAnimation(TranslateTransform.XProperty, pathX);
                translate.BeginAnimation(TranslateTransform.YProperty, pathY);
                motionEnd = GetMotionPathEnd(motionPath);
                holdMotionPath = true;
            }
            else
            {
                if (completed != null) completed();
                return;
            }

            DispatcherTimer timer = new DispatcherTimer();
            timer.Interval = dur;
            _animTimers.Add(timer);
            bool hideAtEnd = exit;
            timer.Tick += delegate
            {
                timer.Stop();
                _animTimers.Remove(timer);
                if (gen != _generation) return;
                if (holdMotionPath)
                {
                    double left = Canvas.GetLeft(visual);
                    double top = Canvas.GetTop(visual);
                    if (!double.IsNaN(left)) Canvas.SetLeft(visual, left + motionEnd.X);
                    if (!double.IsNaN(top)) Canvas.SetTop(visual, top + motionEnd.Y);
                }
                visual.BeginAnimation(UIElement.OpacityProperty, null);
                visual.Opacity = 1;
                visual.RenderTransform = Transform.Identity;
                if (hideAtEnd)
                {
                    visual.Visibility = Visibility.Hidden;
                    if (e.IsMedia) _slideCanvas.StopMediaFor(e);
                }
                else if (entrance)
                {
                    _slideCanvas.StartAutoPlayMedia();
                }
                if (completed != null) completed();
            };
            timer.Start();
        }

        private static Point GetMotionPathEnd(PathGeometry geometry)
        {
            if (geometry == null || geometry.Figures.Count == 0) return new Point(0, 0);
            PathFigure figure = geometry.Figures[geometry.Figures.Count - 1];
            if (figure.IsClosed) return figure.StartPoint;
            if (figure.Segments.Count == 0) return figure.StartPoint;
            PathSegment segment = figure.Segments[figure.Segments.Count - 1];
            LineSegment line = segment as LineSegment;
            if (line != null) return line.Point;
            BezierSegment bezier = segment as BezierSegment;
            if (bezier != null) return bezier.Point3;
            return figure.StartPoint;
        }

        private static bool IsMotionCommandToken(string token)
        {
            return token != null && token.Length == 1 && char.IsLetter(token[0]);
        }

        private static bool TryReadMotionPoint(MatchCollection matches, ref int index,
            double slideWidth, double slideHeight, out Point point)
        {
            point = new Point(0, 0);
            if (index + 1 >= matches.Count) return false;
            string sx = matches[index].Value;
            string sy = matches[index + 1].Value;
            if (IsMotionCommandToken(sx) || IsMotionCommandToken(sy)) return false;
            double x, y;
            if (!double.TryParse(sx, NumberStyles.Float, CultureInfo.InvariantCulture, out x)) return false;
            if (!double.TryParse(sy, NumberStyles.Float, CultureInfo.InvariantCulture, out y)) return false;
            point = new Point(x * slideWidth, y * slideHeight);
            index += 2;
            return true;
        }

        private static PathGeometry ParseMotionPath(string data, double slideWidth, double slideHeight)
        {
            if (string.IsNullOrEmpty(data)) return null;
            MatchCollection matches = Regex.Matches(data,
                @"[A-Za-z]|[+-]?(?:(?:\d+(?:\.\d*)?)|(?:\.\d+))(?:[eE][+-]?\d+)?");
            if (matches.Count == 0) return null;

            PathGeometry geometry = new PathGeometry();
            PathFigure figure = null;
            char command = '\0';
            Point current = new Point(0, 0);
            int index = 0;
            while (index < matches.Count)
            {
                string token = matches[index].Value;
                if (IsMotionCommandToken(token))
                {
                    char c = token[0];
                    index++;
                    if (c == 'E') break;
                    if (c == 'Z' || c == 'z')
                    {
                        if (figure != null)
                        {
                            figure.IsClosed = true;
                            current = figure.StartPoint;
                        }
                        command = '\0';
                        continue;
                    }
                    if (c == 'M' || c == 'L' || c == 'C' || c == 'm' || c == 'l' || c == 'c')
                    {
                        command = c;
                        continue;
                    }
                    return null;
                }

                Point p;
                bool relative = command == 'm' || command == 'l' || command == 'c';
                char upper = char.ToUpperInvariant(command);
                if (upper == 'M')
                {
                    if (!TryReadMotionPoint(matches, ref index, slideWidth, slideHeight, out p)) return null;
                    Point start = relative ? new Point(current.X + p.X, current.Y + p.Y) : p;
                    figure = new PathFigure();
                    figure.StartPoint = start;
                    geometry.Figures.Add(figure);
                    current = start;
                    command = relative ? 'l' : 'L';
                }
                else if (upper == 'L')
                {
                    if (figure == null) return null;
                    if (!TryReadMotionPoint(matches, ref index, slideWidth, slideHeight, out p)) return null;
                    Point target = relative ? new Point(current.X + p.X, current.Y + p.Y) : p;
                    figure.Segments.Add(new LineSegment(target, true));
                    current = target;
                }
                else if (upper == 'C')
                {
                    if (figure == null) return null;
                    Point c1, c2, end;
                    if (!TryReadMotionPoint(matches, ref index, slideWidth, slideHeight, out c1)) return null;
                    if (!TryReadMotionPoint(matches, ref index, slideWidth, slideHeight, out c2)) return null;
                    if (!TryReadMotionPoint(matches, ref index, slideWidth, slideHeight, out end)) return null;
                    if (relative)
                    {
                        c1 = new Point(current.X + c1.X, current.Y + c1.Y);
                        c2 = new Point(current.X + c2.X, current.Y + c2.Y);
                        end = new Point(current.X + end.X, current.Y + end.Y);
                    }
                    figure.Segments.Add(new BezierSegment(c1, c2, end, true));
                    current = end;
                }
                else
                {
                    return null;
                }
            }
            return geometry.Figures.Count > 0 ? geometry : null;
        }

        private void Advance()
        {
            if (_transitionRunning || _stepRunning) return;
            SlideModel slide = CurrentSlide;
            if (slide == null) return;
            if (_stepIndex < _showSteps.Count)
            {
                StartShowStep(_stepIndex);
                return;
            }
            if (_index < _pres.Slides.Count - 1)
            {
                ShowSlide(_index + 1);
            }
        }

        private void Previous()
        {
            if (_index > 0) ShowSlide(_index - 1);
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
            else if (key == Key.Right || key == Key.Down || key == Key.Space ||
                     key == Key.PageDown || key == Key.Enter)
            {
                e.Handled = true;
                Advance();
                ShowOverlay();
            }
            else if (key == Key.Left || key == Key.Up || key == Key.PageUp || key == Key.Back)
            {
                e.Handled = true;
                Previous();
                ShowOverlay();
            }
            else if (key == Key.Home)
            {
                e.Handled = true;
                ShowSlide(0);
            }
            else if (key == Key.End)
            {
                e.Handled = true;
                ShowSlide(_pres.Slides.Count - 1);
            }
        }
    }
}
