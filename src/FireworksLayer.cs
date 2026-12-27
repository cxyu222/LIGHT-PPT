using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace LightPPT
{
    /// <summary>
    /// Full-window special-effect layer. "满屏烟花" fires several particle bursts
    /// across the screen; "彩纸雨" drops rotating confetti. The effect ends when
    /// its particles have faded and then raises Finished.
    /// </summary>
    public class FireworksLayer : FrameworkElement
    {
        private class Particle
        {
            public double X, Y, PrevX, PrevY, VX, VY;
            public double Life, MaxLife, Size;
            public Color Color;
            public bool Rect;
            public double Angle, Spin;
        }

        private static readonly Color[] FireworkColors = new Color[]
        {
            Color.FromRgb(253, 224, 71), Color.FromRgb(251, 113, 133), Color.FromRgb(56, 189, 248),
            Color.FromRgb(74, 222, 128), Color.FromRgb(192, 132, 252), Color.FromRgb(251, 146, 60),
            Color.FromRgb(244, 114, 182), Color.FromRgb(255, 255, 255)
        };

        private readonly List<Particle> _particles = new List<Particle>();
        private readonly Random _rng = new Random();
        private DispatcherTimer _timer;
        private AnimationEffect _effect;
        private double _durationMs;
        private double _elapsedMs;
        private double _nextBurstMs;
        private double _burstPhaseMs;
        private double _width;
        private double _height;
        private Action _finished;
        private bool _running;

        public bool IsRunning
        {
            get { return _running; }
        }

        public FireworksLayer()
        {
            IsHitTestVisible = false;
            SnapsToDevicePixels = false;
        }

        public void Play(AnimationEffect effect, int durationMs, Action finished)
        {
            StopInternal();
            _effect = effect;
            _durationMs = Math.Max(600, durationMs);
            _finished = finished;
            _elapsedMs = 0;
            _nextBurstMs = 0;
            _burstPhaseMs = effect == AnimationEffect.Confetti ? _durationMs * 0.75 : _durationMs * 0.68;
            _running = true;
            _particles.Clear();
            _width = ActualWidth;
            _height = ActualHeight;
            if (effect == AnimationEffect.Fireworks)
            {
                SpawnBurst();
                SpawnBurst();
            }
            if (_timer == null)
            {
                _timer = new DispatcherTimer();
                _timer.Interval = TimeSpan.FromMilliseconds(16);
                _timer.Tick += OnTick;
            }
            _timer.Start();
            InvalidateVisual();
        }

        public void Stop()
        {
            StopInternal();
            InvalidateVisual();
        }

        private void StopInternal()
        {
            _running = false;
            _finished = null;
            if (_timer != null) _timer.Stop();
            _particles.Clear();
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (!_running) return;
            double dt = 0.016;
            _elapsedMs += dt * 1000.0;
            if (_width <= 1 || _height <= 1)
            {
                _width = ActualWidth;
                _height = ActualHeight;
            }

            if (_effect == AnimationEffect.Fireworks)
            {
                if (_elapsedMs <= _burstPhaseMs && _elapsedMs >= _nextBurstMs)
                {
                    SpawnBurst();
                    _nextBurstMs = _elapsedMs + 260 + _rng.NextDouble() * 180;
                }
                for (int i = _particles.Count - 1; i >= 0; i--)
                {
                    Particle p = _particles[i];
                    p.PrevX = p.X;
                    p.PrevY = p.Y;
                    p.VX *= Math.Exp(-0.85 * dt);
                    p.VY = p.VY * Math.Exp(-0.55 * dt) + 82 * dt;
                    p.X += p.VX * dt;
                    p.Y += p.VY * dt;
                    p.Life -= dt;
                    if (p.Life <= 0 || p.X < -80 || p.X > _width + 80 || p.Y > _height + 100)
                        _particles.RemoveAt(i);
                }
                if ((_elapsedMs > _burstPhaseMs && _particles.Count == 0) ||
                    _elapsedMs > _durationMs + 2500)
                {
                    Finish();
                    return;
                }
            }
            else
            {
                // Confetti: spawn pieces from the top for most of the duration.
                _nextBurstMs -= dt * 1000.0;
                if (_elapsedMs <= _burstPhaseMs && _nextBurstMs <= 0)
                {
                    int count = 2 + _rng.Next(3);
                    for (int i = 0; i < count; i++) SpawnConfetti();
                    _nextBurstMs = 45 + _rng.Next(45);
                }
                for (int i = _particles.Count - 1; i >= 0; i--)
                {
                    Particle p = _particles[i];
                    p.PrevX = p.X;
                    p.PrevY = p.Y;
                    p.VY += 165 * dt;
                    p.VX += Math.Sin((_elapsedMs / 1000.0 + p.Angle) * 2.0) * 28 * dt;
                    p.X += p.VX * dt;
                    p.Y += p.VY * dt;
                    p.Angle += p.Spin * dt;
                    p.Life -= dt;
                    if (p.Life <= 0 || p.Y > _height + 40)
                        _particles.RemoveAt(i);
                }
                if ((_elapsedMs > _burstPhaseMs && _particles.Count == 0) ||
                    _elapsedMs > _durationMs + 3500)
                {
                    Finish();
                    return;
                }
            }
            InvalidateVisual();
        }

        private void SpawnBurst()
        {
            if (_width <= 1 || _height <= 1) return;
            double cx = _width * (0.14 + _rng.NextDouble() * 0.72);
            double cy = _height * (0.12 + _rng.NextDouble() * 0.46);
            int count = 22 + _rng.Next(16);
            Color main = FireworkColors[_rng.Next(FireworkColors.Length - 1)];
            bool multi = _rng.NextDouble() < 0.4;
            for (int i = 0; i < count; i++)
            {
                double angle = _rng.NextDouble() * Math.PI * 2.0;
                double speed = 85 + _rng.NextDouble() * 235;
                Particle p = new Particle();
                p.X = p.PrevX = cx;
                p.Y = p.PrevY = cy;
                p.VX = Math.Cos(angle) * speed;
                p.VY = Math.Sin(angle) * speed;
                p.MaxLife = 0.85 + _rng.NextDouble() * 0.95;
                p.Life = p.MaxLife;
                p.Size = 1.5 + _rng.NextDouble() * 1.9;
                p.Color = multi ? FireworkColors[_rng.Next(FireworkColors.Length)] : main;
                p.Rect = false;
                _particles.Add(p);
            }
        }

        private void SpawnConfetti()
        {
            if (_width <= 1 || _height <= 1) return;
            Particle p = new Particle();
            p.X = p.PrevX = _rng.NextDouble() * _width;
            p.Y = p.PrevY = -12;
            p.VX = -45 + _rng.NextDouble() * 90;
            p.VY = 90 + _rng.NextDouble() * 130;
            p.MaxLife = 4.0 + _rng.NextDouble() * 2.2;
            p.Life = p.MaxLife;
            p.Size = 5 + _rng.NextDouble() * 5;
            p.Color = FireworkColors[_rng.Next(FireworkColors.Length)];
            p.Rect = true;
            p.Angle = _rng.NextDouble() * Math.PI * 2;
            p.Spin = -5 + _rng.NextDouble() * 10;
            _particles.Add(p);
        }

        private void Finish()
        {
            Action callback = _finished;
            _running = false;
            _finished = null;
            if (_timer != null) _timer.Stop();
            _particles.Clear();
            InvalidateVisual();
            if (callback != null) callback();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (_particles.Count == 0) return;
            double w = ActualWidth;
            double h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            int dim = _effect == AnimationEffect.Fireworks ? 46 : 22;
            SolidColorBrush dimBrush = new SolidColorBrush(Color.FromArgb((byte)dim, 0, 0, 0));
            dimBrush.Freeze();
            dc.DrawRectangle(dimBrush, null, new Rect(0, 0, w, h));

            for (int i = 0; i < _particles.Count; i++)
            {
                Particle p = _particles[i];
                double alpha = Math.Max(0, Math.Min(1, p.Life / p.MaxLife));
                if (p.Rect)
                {
                    double angleDeg = p.Angle * 180.0 / Math.PI;
                    dc.PushTransform(new RotateTransform(angleDeg, p.X, p.Y));
                    SolidColorBrush b = new SolidColorBrush(Color.FromArgb((byte)(alpha * 255), p.Color.R, p.Color.G, p.Color.B));
                    b.Freeze();
                    dc.DrawRoundedRectangle(b, null, new Rect(p.X - p.Size / 2.0, p.Y - p.Size * 0.34, p.Size, p.Size * 0.68), 1, 1);
                    dc.Pop();
                }
                else
                {
                    byte glowA = (byte)Math.Max(0, Math.Min(255, alpha * 58));
                    SolidColorBrush glow = new SolidColorBrush(Color.FromArgb(glowA, p.Color.R, p.Color.G, p.Color.B));
                    glow.Freeze();
                    dc.DrawEllipse(glow, null, new Point(p.X, p.Y), p.Size * 2.5, p.Size * 2.5);
                    byte trailA = (byte)Math.Max(0, Math.Min(255, alpha * 110));
                    Pen trail = new Pen(new SolidColorBrush(Color.FromArgb(trailA, p.Color.R, p.Color.G, p.Color.B)), Math.Max(0.8, p.Size * 0.55));
                    trail.StartLineCap = PenLineCap.Round;
                    trail.EndLineCap = PenLineCap.Round;
                    trail.Freeze();
                    dc.DrawLine(trail, new Point(p.PrevX, p.PrevY), new Point(p.X, p.Y));
                    SolidColorBrush core = new SolidColorBrush(Color.FromArgb((byte)(alpha * 255), p.Color.R, p.Color.G, p.Color.B));
                    core.Freeze();
                    dc.DrawEllipse(core, null, new Point(p.X, p.Y), p.Size, p.Size);
                }
            }
        }
    }
}
