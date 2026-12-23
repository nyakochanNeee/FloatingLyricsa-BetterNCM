using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace FloatingLyrics;

public sealed class MouseGlowVisual : FrameworkElement
{
    private readonly ConfigStore _configStore;
    public double BeatEnergy { get; set; }
    public double AudioPeak { get; set; }
    public bool IsPlaying { get; set; }

    public MouseGlowVisual(ConfigStore configStore)
    {
        _configStore = configStore;
        IsHitTestVisible = false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 2 || h <= 2) return;

        var cfg = _configStore.Snapshot();
        var theme = CodeTheme.GetEffective(cfg.CodeThemeId, cfg.ChameleonMode);
        double nowSec = DateTime.UtcNow.Ticks / 10_000_000.0;
        double hue = (nowSec * 95.0) % 360.0;

        var c1 = cfg.RgbMode ? LyricsCanvas.HsvToColor(hue, 0.9, 1.0, 0xFF) : theme.Accent1;
        var c2 = cfg.RgbMode ? LyricsCanvas.HsvToColor((hue + 120) % 360.0, 0.9, 1.0, 0xFF) : theme.Accent3;

        double cx = w * 0.5;
        double cy = h * 0.5;
        double maxR = Math.Min(w, h) * 0.48;
        double pulse = IsPlaying ? (0.48 + 0.52 * BeatEnergy + 0.16 * AudioPeak) : 0.25;
        double r = maxR * Math.Clamp(0.55 + pulse * 0.45, 0.45, 1.0);
        byte alpha = (byte)Math.Clamp(95 * pulse, 20, 115);

        var radGrad = new RadialGradientBrush
        {
            Center = new System.Windows.Point(0.5, 0.5),
            GradientOrigin = new System.Windows.Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5,
        };
        radGrad.GradientStops.Add(new GradientStop(WithAlpha(c1, alpha), 0.0));
        radGrad.GradientStops.Add(new GradientStop(WithAlpha(c2, (byte)(alpha * 0.45)), 0.52));
        radGrad.GradientStops.Add(new GradientStop(WithAlpha(c2, 0), 1.0));

        dc.DrawEllipse(radGrad, null, new System.Windows.Point(cx, cy), r, r);

        // 节拍冲击细环
        if (IsPlaying && BeatEnergy > 0.22)
        {
            byte ringAlpha = (byte)Math.Clamp(BeatEnergy * 165, 0, 180);
            var ringPen = new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(c2, ringAlpha)), 1.4);
            dc.DrawEllipse(null, ringPen, new System.Windows.Point(cx, cy), r * 0.52, r * 0.52);
        }
    }

    private static System.Windows.Media.Color WithAlpha(System.Windows.Media.Color c, byte a)
        => System.Windows.Media.Color.FromArgb(a, c.R, c.G, c.B);
}

public sealed class MouseGlowWindow : Window
{
    public MouseGlowVisual Visual { get; }
    private IntPtr _hwnd = IntPtr.Zero;
    private double _curX = -1;
    private double _curY = -1;

    public MouseGlowWindow(ConfigStore configStore)
    {
        Visual = new MouseGlowVisual(configStore);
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
        Width = 144;
        Height = 144;

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.SetToolWindow(_hwnd);
            NativeMethods.SetClickThrough(_hwnd, true);
        };
    }

    public void TickVisual(bool isPlaying, double beatEnergy, double audioPeak)
    {
        if (NativeMethods.GetCursorPos(out var pt))
        {
            var source = PresentationSource.FromVisual(this);
            double scaleX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
            double scaleY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;
            double targetX = pt.X * scaleX - Width * 0.5;
            double targetY = pt.Y * scaleY - Height * 0.5;

            if (_curX < -5000) { _curX = targetX; _curY = targetY; }
            else
            {
                _curX += (targetX - _curX) * 0.36;
                _curY += (targetY - _curY) * 0.36;
            }
            Left = _curX;
            Top = _curY;
        }

        Visual.IsPlaying = isPlaying;
        Visual.BeatEnergy = beatEnergy;
        Visual.AudioPeak = audioPeak;
        Visual.InvalidateVisual();
    }
}
