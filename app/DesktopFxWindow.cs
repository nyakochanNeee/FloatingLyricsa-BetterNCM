using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace FloatingLyrics;

public sealed class DesktopFxVisual : FrameworkElement
{
    private readonly ConfigStore _configStore;
    private readonly Random _rng = new();

    private struct Flake { public double X, Y, Vy, Vx, R, Phase; }
    private struct RainDrop { public double X, Y, Len, Speed; }
    private struct TrailDot { public double X, Y, Life; public System.Windows.Media.Color Color; }
    private struct Burst { public double X, Y, Life; public System.Windows.Media.Color Color; }

    private readonly Flake[] _snow = new Flake[48];
    private readonly RainDrop[] _rain = new RainDrop[52];
    private readonly List<TrailDot> _trail = new(40);
    private readonly List<Burst> _bursts = new(16);
    private bool _init = false;
    private bool _wasMouseDown = false;
    private double _lastCursorX = -1;
    private double _lastCursorY = -1;
    private DateTime _lastTick = DateTime.UtcNow;

    public DesktopFxVisual(ConfigStore configStore)
    {
        _configStore = configStore;
        IsHitTestVisible = false;
    }

    private void EnsureInit(double w, double h)
    {
        if (_init) return;
        _init = true;
        for (int i = 0; i < _snow.Length; i++)
        {
            _snow[i] = new Flake
            {
                X = _rng.NextDouble() * w,
                Y = _rng.NextDouble() * h,
                Vy = 28 + _rng.NextDouble() * 44,
                Vx = (_rng.NextDouble() - 0.5) * 18,
                R = 1.6 + _rng.NextDouble() * 2.8,
                Phase = _rng.NextDouble() * Math.PI * 2,
            };
        }
        for (int i = 0; i < _rain.Length; i++)
        {
            _rain[i] = new RainDrop
            {
                X = _rng.NextDouble() * w,
                Y = _rng.NextDouble() * h,
                Len = 14 + _rng.NextDouble() * 20,
                Speed = 520 + _rng.NextDouble() * 260,
            };
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 10 || h <= 10) return;

        var cfg = _configStore.Snapshot();
        if (!cfg.FxSnow && !cfg.FxRain && !cfg.FxMouseTrail && !cfg.FxClickBurst) return;

        EnsureInit(w, h);
        var now = DateTime.UtcNow;
        double dt = Math.Clamp((now - _lastTick).TotalSeconds, 0.001, 0.05);
        _lastTick = now;

        double nowSec = now.Ticks / 10_000_000.0;
        var theme = CodeTheme.GetEffective(cfg.CodeThemeId, cfg.ChameleonMode);
        double hue = (nowSec * 120.0) % 360.0;
        var c1 = cfg.RgbMode ? LyricsCanvas.HsvToColor(hue, 0.9, 1.0, 0xFF) : theme.Accent1;
        var c2 = cfg.RgbMode ? LyricsCanvas.HsvToColor((hue + 140) % 360.0, 0.9, 1.0, 0xFF) : theme.Accent3;

        // 1. 下雪动画
        if (cfg.FxSnow)
        {
            for (int i = 0; i < _snow.Length; i++)
            {
                ref var f = ref _snow[i];
                f.Y += f.Vy * dt;
                f.X += (f.Vx + Math.Sin(nowSec * 1.4 + f.Phase) * 16) * dt;
                if (f.Y > h + 8) { f.Y = -8; f.X = _rng.NextDouble() * w; }
                if (f.X < -8) f.X = w + 8;
                if (f.X > w + 8) f.X = -8;
                var b = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xC8, 0xF2, 0xF7, 0xFF));
                dc.DrawEllipse(b, null, new System.Windows.Point(f.X, f.Y), f.R, f.R);
            }
        }

        // 2. 下雨动画
        if (cfg.FxRain)
        {
            var rainPen = new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(c1, 0x88)), 1.3)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
            };
            for (int i = 0; i < _rain.Length; i++)
            {
                ref var r = ref _rain[i];
                r.Y += r.Speed * dt;
                r.X -= r.Speed * 0.16 * dt;
                if (r.Y > h + 24) { r.Y = -20; r.X = _rng.NextDouble() * (w + 180); }
                if (r.X < -24) r.X = w + 10;
                dc.DrawLine(rainPen, new System.Windows.Point(r.X, r.Y), new System.Windows.Point(r.X - r.Len * 0.16, r.Y + r.Len));
            }
        }

        // 读取鼠标位置与点击边缘
        if (cfg.FxMouseTrail || cfg.FxClickBurst)
        {
            if (NativeMethods.GetCursorPos(out var pt))
            {
                var src = PresentationSource.FromVisual(this);
                double sx = src?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
                double sy = src?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
                double mx = pt.X * sx;
                double my = pt.Y * sy;

                if (cfg.FxMouseTrail && (Math.Abs(mx - _lastCursorX) > 2 || Math.Abs(my - _lastCursorY) > 2))
                {
                    _lastCursorX = mx;
                    _lastCursorY = my;
                    if (_trail.Count >= 36) _trail.RemoveAt(0);
                    _trail.Add(new TrailDot { X = mx, Y = my, Life = 1.0, Color = c1 });
                }

                bool down = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_LBUTTON) & 0x8000) != 0;
                if (cfg.FxClickBurst && down && !_wasMouseDown)
                {
                    if (_bursts.Count >= 12) _bursts.RemoveAt(0);
                    _bursts.Add(new Burst { X = mx, Y = my, Life = 1.0, Color = c2 });
                }
                _wasMouseDown = down;
            }
        }

        // 3. 鼠标拖拽/移动流光轨迹
        if (cfg.FxMouseTrail && _trail.Count > 1)
        {
            for (int i = _trail.Count - 1; i >= 0; i--)
            {
                var t = _trail[i];
                t.Life -= dt * 2.8;
                if (t.Life <= 0) _trail.RemoveAt(i);
                else _trail[i] = t;
            }
            for (int i = 1; i < _trail.Count; i++)
            {
                var p0 = _trail[i - 1];
                var p1 = _trail[i];
                byte a = (byte)Math.Clamp(p1.Life * 195, 0, 220);
                double thick = 1.2 + p1.Life * 4.2;
                var pen = new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(p1.Color, a)), thick)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                };
                dc.DrawLine(pen, new System.Windows.Point(p0.X, p0.Y), new System.Windows.Point(p1.X, p1.Y));
            }
        }

        // 4. 鼠标点击扩散波纹 + 星芒粒子
        if (cfg.FxClickBurst && _bursts.Count > 0)
        {
            for (int i = _bursts.Count - 1; i >= 0; i--)
            {
                var b = _bursts[i];
                b.Life -= dt * 2.4;
                if (b.Life <= 0)
                {
                    _bursts.RemoveAt(i);
                    continue;
                }
                _bursts[i] = b;

                double prog = 1.0 - b.Life;
                double radius = 6 + prog * 36;
                byte a = (byte)Math.Clamp(b.Life * 210, 0, 220);
                var pen = new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(b.Color, a)), 2.2 * b.Life);
                dc.DrawEllipse(null, pen, new System.Windows.Point(b.X, b.Y), radius, radius);

                // 6 颗向外散开的小星点
                var spBrush = new SolidColorBrush(WithAlpha(c1, a));
                for (int k = 0; k < 6; k++)
                {
                    double ang = k * Math.PI / 3.0 + prog * 0.6;
                    double dist = 4 + prog * 28;
                    dc.DrawEllipse(spBrush, null,
                        new System.Windows.Point(b.X + Math.Cos(ang) * dist, b.Y + Math.Sin(ang) * dist),
                        2.2 * b.Life, 2.2 * b.Life);
                }
            }
        }
    }

    private static System.Windows.Media.Color WithAlpha(System.Windows.Media.Color c, byte a)
        => System.Windows.Media.Color.FromArgb(a, c.R, c.G, c.B);
}

public sealed class DesktopFxWindow : Window
{
    public DesktopFxVisual Visual { get; }
    private IntPtr _hwnd = IntPtr.Zero;

    public DesktopFxWindow(ConfigStore configStore)
    {
        Visual = new DesktopFxVisual(configStore);
        Content = Visual;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        Focusable = false;
        ShowActivated = false;
        IsHitTestVisible = false;

        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.PrimaryScreenWidth;
        Height = SystemParameters.PrimaryScreenHeight;

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.SetToolWindow(_hwnd);
            NativeMethods.SetClickThrough(_hwnd, true);
        };
    }

    public void TickVisual() => Visual.InvalidateVisual();
}
