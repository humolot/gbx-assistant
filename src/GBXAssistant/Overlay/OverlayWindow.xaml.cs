using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using GBXAssistant.Core;
using GBXAssistant.Native;

namespace GBXAssistant.Overlay
{
    /// <summary>
    /// Small always-on-top, click-through window that carries the companion
    /// next to the cursor and flies it to the points where the agent acts.
    /// </summary>
    public partial class OverlayWindow : Window
    {
        // Companion tip inside this window (DIP). Must match the XAML layout.
        private const double TipX = 100, TipY = 50;
        private const double PillCenterX = 118;
        private const double CursorOffsetX = 14, CursorOffsetY = 16; // DIP from the mouse hotspot
        private const double TrailLife = 0.35; // seconds

        private static readonly Color BaseA = Color.FromRgb(0x38, 0xBD, 0xF8);
        private static readonly Color BaseB = Color.FromRgb(0x6D, 0x28, 0xD9);
        private static readonly Color BaseGlow = Color.FromRgb(0x63, 0x66, 0xF1);
        private static readonly Color AmberA = Color.FromRgb(0xFC, 0xD3, 0x4D);
        private static readonly Color AmberB = Color.FromRgb(0xF5, 0x9E, 0x0B);
        private static readonly Color RoseA = Color.FromRgb(0xFB, 0x71, 0x85);
        private static readonly Color RoseB = Color.FromRgb(0xE1, 0x1D, 0x48);
        private static readonly Color Green = Color.FromRgb(0x34, 0xD3, 0x99);

        private readonly AssistantController _c;
        private readonly AppSettings _settings;
        private readonly Ellipse[] _ghosts = new Ellipse[16];
        private readonly List<(double X, double Y, double T)> _trail = new();
        private readonly SolidColorBrush _ghostBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0x7D, 0xD3, 0xFC));

        private IntPtr _hwnd;
        private bool _clickThrough = true;

        // Tip position on screen, physical pixels
        private double _x, _y;
        private bool _hasPos;
        private int _lastWx = int.MinValue, _lastWy = int.MinValue;

        // Clock
        private double _now, _lastFrame = -1;

        // Flight
        private bool _flying;
        private double _fx0, _fy0, _fx1, _fy1, _fStart, _fDur;

        public OverlayWindow(AssistantController controller, AppSettings settings)
        {
            InitializeComponent();
            _c = controller;
            _settings = settings;

            for (int i = 0; i < _ghosts.Length; i++)
            {
                var g = new Ellipse { Fill = _ghostBrush, Opacity = 0, IsHitTestVisible = false };
                _ghosts[i] = g;
                TrailLayer.Children.Add(g);
            }

            Pill.SizeChanged += (_, _) => Canvas.SetLeft(Pill, PillCenterX - Pill.ActualWidth / 2);

            _c.StateChanged += ApplyState;
            _c.LabelChanged += OnLabelChanged;
            _c.FlyRequested += StartFlight;
            _c.VoiceLevel += OnVoiceLevel;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            _hwnd = new WindowInteropHelper(this).Handle;
            long ex = Win32.GetExStyle(_hwnd);
            ex |= Win32.WS_EX_LAYERED | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE;
            Win32.SetExStyle(_hwnd, ex);
            Win32.SetWindowDisplayAffinity(_hwnd, Win32.WDA_EXCLUDEFROMCAPTURE); // never shows up in screenshots

            CompositionTarget.Rendering += OnFrame;
            ApplyState();
        }

        protected override void OnClosed(EventArgs e)
        {
            CompositionTarget.Rendering -= OnFrame;
            _c.StateChanged -= ApplyState;
            _c.LabelChanged -= OnLabelChanged;
            _c.FlyRequested -= StartFlight;
            _c.VoiceLevel -= OnVoiceLevel;
            base.OnClosed(e);
        }

        // ------------------------------------------------------------------ frame loop

        private void OnFrame(object? sender, EventArgs e)
        {
            double t = e is RenderingEventArgs re ? re.RenderingTime.TotalSeconds : Environment.TickCount64 / 1000.0;
            if (t == _lastFrame) return;
            double dt = _lastFrame < 0 ? 0.016 : Math.Min(0.05, t - _lastFrame);
            _lastFrame = t;
            _now = t;

            if (_hwnd == IntPtr.Zero) return;

            Win32.GetCursorPos(out var p);
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;

            if (!_hasPos)
            {
                _x = p.X + CursorOffsetX * scale;
                _y = p.Y + CursorOffsetY * scale;
                _hasPos = true;
            }

            if (_flying)
            {
                double k = (_now - _fStart) / _fDur;
                if (k >= 1) { k = 1; _flying = false; }
                double ease = k < 0.5 ? 4 * k * k * k : 1 - Math.Pow(-2 * k + 2, 3) / 2;
                _x = _fx0 + (_fx1 - _fx0) * ease;
                _y = _fy0 + (_fy1 - _fy0) * ease;
                RecordTrail(scale);
            }
            else if (_c.State == AgentState.Idle)
            {
                double tx = p.X + CursorOffsetX * scale;
                double ty = p.Y + CursorOffsetY * scale;
                double a = 1 - Math.Exp(-dt * 16);
                _x += (tx - _x) * a;
                _y += (ty - _y) * a;
            }

            int wx = (int)Math.Round(_x - TipX * scale);
            int wy = (int)Math.Round(_y - TipY * scale);
            if (wx != _lastWx || wy != _lastWy)
            {
                Win32.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, wx, wy, 0, 0,
                    Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE | Win32.SWP_NOOWNERZORDER);
                _lastWx = wx;
                _lastWy = wy;
            }

            RenderTrail(scale, wx, wy);
            UpdateHitTest(p);
        }

        // ------------------------------------------------------------------ flight + trail

        private void StartFlight(double screenX, double screenY)
        {
            if (!_hasPos)
            {
                Win32.GetCursorPos(out var p);
                _x = p.X; _y = p.Y; _hasPos = true;
            }
            _fx0 = _x; _fy0 = _y;
            _fx1 = screenX; _fy1 = screenY;
            double dist = Math.Sqrt((_fx1 - _fx0) * (_fx1 - _fx0) + (_fy1 - _fy0) * (_fy1 - _fy0));
            _fDur = Math.Clamp(dist / 2200.0, 0.28, 0.75);
            _fStart = _now;
            _flying = true;
        }

        private void RecordTrail(double scale)
        {
            double cx = _x + 18 * scale, cy = _y + 18 * scale;
            if (_trail.Count > 0)
            {
                var last = _trail[_trail.Count - 1];
                double dx = cx - last.X, dy = cy - last.Y;
                if (dx * dx + dy * dy < 36 * scale * scale) return;
            }
            _trail.Add((cx, cy, _now));
        }

        private void RenderTrail(double scale, int wx, int wy)
        {
            while (_trail.Count > 0 && _now - _trail[0].T > TrailLife)
                _trail.RemoveAt(0);

            int gi = 0;
            for (int i = _trail.Count - 1; i >= 0 && gi < _ghosts.Length; i--, gi++)
            {
                var (x, y, t) = _trail[i];
                double life = 1 - (_now - t) / TrailLife;
                double size = 4 + 12 * life;
                double lx = (x - wx) / scale, ly = (y - wy) / scale;
                var g = _ghosts[gi];
                g.Width = size;
                g.Height = size;
                Canvas.SetLeft(g, lx - size / 2);
                Canvas.SetTop(g, ly - size / 2);
                g.Opacity = 0.5 * life;
            }
            for (; gi < _ghosts.Length; gi++)
                if (_ghosts[gi].Opacity != 0) _ghosts[gi].Opacity = 0;
        }

        // ------------------------------------------------------------------ click-through

        private void UpdateHitTest(Win32.POINT p)
        {
            bool through = true;
            if (_c.State != AgentState.Idle && Pill.Opacity > 0.5 && Pill.ActualWidth > 0)
            {
                var tl = Pill.PointToScreen(new Point(0, 0));
                var br = Pill.PointToScreen(new Point(Pill.ActualWidth, Pill.ActualHeight));
                if (p.X >= tl.X && p.X <= br.X && p.Y >= tl.Y && p.Y <= br.Y)
                    through = false;
            }

            if (through == _clickThrough) return;
            long ex = Win32.GetExStyle(_hwnd);
            ex = through ? ex | Win32.WS_EX_TRANSPARENT : ex & ~Win32.WS_EX_TRANSPARENT;
            Win32.SetExStyle(_hwnd, ex);
            _clickThrough = through;
        }

        private void Stop_Click(object sender, RoutedEventArgs e) => _c.Stop();

        private void OnLabelChanged() => PillText.Text = _c.Label;

        // ------------------------------------------------------------------ states

        private void ApplyState()
        {
            var s = _c.State;
            ResetEffects();

            Color a = BaseA, b = BaseB, glow = BaseGlow;
            if (s == AgentState.Paused) { a = AmberA; b = AmberB; glow = AmberB; }
            else if (s == AgentState.Error) { a = RoseA; b = RoseB; glow = RoseB; }

            StopA.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(a, Dur(0.25)));
            StopB.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(b, Dur(0.25)));
            GlowFx.BeginAnimation(DropShadowEffect.ColorProperty, new ColorAnimation(glow, Dur(0.25)));

            Dot.Fill = new SolidColorBrush(s switch
            {
                AgentState.Paused => AmberA,
                AgentState.Error => RoseA,
                AgentState.Done => Green,
                _ => BaseA
            });

            PillText.Text = _c.Label;
            PillText.Foreground = Brushes.White;

            bool showPill = s != AgentState.Idle;
            Pill.BeginAnimation(OpacityProperty, Anim(Pill.Opacity, showPill ? 1 : 0, 0.18));
            if (showPill)
                PillShift.BeginAnimation(TranslateTransform.YProperty, Anim(6, 0, 0.22, new CubicEase { EasingMode = EasingMode.EaseOut }));

            PauseGlyph.Visibility = s == AgentState.Paused ? Visibility.Visible : Visibility.Collapsed;
            AlertGlyph.Visibility = s == AgentState.Error ? Visibility.Visible : Visibility.Collapsed;
            CheckGlyph.Visibility = s == AgentState.Done ? Visibility.Visible : Visibility.Collapsed;

            switch (s)
            {
                case AgentState.Idle:
                    Breathe(1.05, 1.6);
                    break;

                case AgentState.Listening:
                    StartRings();
                    break;

                case AgentState.Thinking:
                    StartShimmer();
                    break;

                case AgentState.Working:
                    Breathe(1.03, 0.6);
                    break;

                case AgentState.Paused:
                    break;

                case AgentState.Error:
                    Shake();
                    break;

                case AgentState.Done:
                    CheckScale.BeginAnimation(ScaleTransform.ScaleXProperty, Anim(0.3, 1, 0.35, new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseOut }));
                    CheckScale.BeginAnimation(ScaleTransform.ScaleYProperty, Anim(0.3, 1, 0.35, new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseOut }));
                    break;
            }

            RefreshIdleVisibility();
        }

        public void RefreshIdleVisibility()
        {
            double target = _c.State == AgentState.Idle && !_settings.ShowCompanionWhenIdle ? 0 : 1;
            Root.BeginAnimation(OpacityProperty, Anim(Root.Opacity, target, 0.2));
        }

        private void ResetEffects()
        {
            CompScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            CompScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            CompScale.ScaleX = CompScale.ScaleY = 1;

            CompShake.BeginAnimation(TranslateTransform.XProperty, null);
            CompShake.X = 0;

            foreach (var (ring, sc) in new[] { (Ring1, Ring1Scale), (Ring2, Ring2Scale) })
            {
                ring.BeginAnimation(OpacityProperty, null);
                sc.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                sc.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                ring.Opacity = 0;
                ring.StrokeThickness = 3;
            }

            ShimmerShift.BeginAnimation(TranslateTransform.XProperty, null);
            ShimmerPath.Opacity = 0;
        }

        private void Breathe(double to, double seconds)
        {
            var anim = new DoubleAnimation(1, to, Dur(seconds))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            CompScale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
            CompScale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
        }

        private void StartRings()
        {
            Ring1Brush.Color = BaseA;
            Ring2Brush.Color = BaseA;
            StartRing(Ring1, Ring1Scale, TimeSpan.Zero);
            StartRing(Ring2, Ring2Scale, TimeSpan.FromSeconds(0.7));
        }

        private static void StartRing(Ellipse ring, ScaleTransform sc, TimeSpan delay)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var grow = new DoubleAnimation(1, 2.2, Dur(1.4)) { BeginTime = delay, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease };
            var fade = new DoubleAnimation(0.75, 0, Dur(1.4)) { BeginTime = delay, RepeatBehavior = RepeatBehavior.Forever };
            sc.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            sc.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
            ring.BeginAnimation(OpacityProperty, fade);
        }

        private void StartShimmer()
        {
            ShimmerPath.Opacity = 1;
            ShimmerShift.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(-1, 1, Dur(1.1)) { RepeatBehavior = RepeatBehavior.Forever });

            var textBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0.5),
                EndPoint = new Point(1, 0.5),
                GradientStops =
                {
                    new GradientStop(Colors.White, 0.0),
                    new GradientStop(Colors.White, 0.35),
                    new GradientStop(Color.FromRgb(0x93, 0xC5, 0xFD), 0.5),
                    new GradientStop(Colors.White, 0.65),
                    new GradientStop(Colors.White, 1.0)
                }
            };
            var shift = new TranslateTransform(-1, 0);
            textBrush.RelativeTransform = shift;
            PillText.Foreground = textBrush;
            shift.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(-1, 1, Dur(1.3)) { RepeatBehavior = RepeatBehavior.Forever });
        }

        private void Shake()
        {
            var k = new DoubleAnimationUsingKeyFrames { Duration = Dur(0.45) };
            double[] values = { 0, -5, 5, -4, 4, -2, 2, 0 };
            for (int i = 0; i < values.Length; i++)
                k.KeyFrames.Add(new LinearDoubleKeyFrame(values[i], KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.45 * i / (values.Length - 1)))));
            CompShake.BeginAnimation(TranslateTransform.XProperty, k);
        }

        private void OnVoiceLevel(double level)
        {
            if (_c.State != AgentState.Listening) return;
            CompScale.ScaleX = CompScale.ScaleY = 1 + level * 0.12;
            Ring1.StrokeThickness = Ring2.StrokeThickness = 2 + level * 3;
        }

        // ------------------------------------------------------------------ helpers

        private static Duration Dur(double seconds) => new Duration(TimeSpan.FromSeconds(seconds));

        private static DoubleAnimation Anim(double from, double to, double seconds, IEasingFunction? ease = null) =>
            new DoubleAnimation(from, to, Dur(seconds)) { EasingFunction = ease };
    }
}
