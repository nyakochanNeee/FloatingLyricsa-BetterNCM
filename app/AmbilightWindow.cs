using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace FloatingLyrics;

public sealed class AmbilightVisual : FrameworkElement
{
    private readonly ConfigStore _configStore;
    public double BeatEnergy { get; set; }
    public double AudioPeak { get; set; }
    public bool IsPlaying { get; set; }

    public AmbilightVisual(ConfigStore configStore)
    {
        _configStore = configStore;
        IsHitTestVisible = false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 10 || h <= 10) return;

        var cfg = _configStore.Snapshot();
        var theme = CodeTheme.GetEffective(cfg.CodeThemeId, cfg.ChameleonMode);
        double nowSec = DateTime.UtcNow.Ticks / 10_000_000.0;
        double hue = (nowSec * 55.0) % 360.0;

        var c1 = cfg.RgbMode ? LyricsCanvas.HsvToColor(hue, 0.9, 1.0, 0xFF) : theme.Accent1;
        var c2 = cfg.RgbMode ? LyricsCanvas.HsvToColor((hue + 140) % 360.0, 0.9, 1.0, 0xFF) : theme.Accent3;

        double breathe = IsPlaying ? (0.65 + 0.35 * Math.Sin(nowSec * 2.2) + BeatEnergy * 0.65) : 0.35;
        byte alpha = (byte)Math.Clamp(68 * breathe, 18, 125);
        double thickness = Math.Clamp(36 + BeatEnergy * 28, 30, 80);

        // 顶部氛围光带
        var topGrad = new LinearGradientBrush(WithAlpha(c1, alpha), WithAlpha(c1, 0), new System.Windows.Point(0, 0), new System.Windows.Point(0, 1));
        dc.DrawRectangle(topGrad, null, new Rect(0, 0, w, thickness));

        // 底部氛围光带
        var botGrad = new LinearGradientBrush(WithAlpha(c2, 0), WithAlpha(c2, alpha), new System.Windows.Point(0, 0), new System.Windows.Point(0, 1));
        dc.DrawRectangle(botGrad, null, new Rect(0, h - thickness, w, thickness));

        // 左侧氛围光带
        var leftGrad = new LinearGradientBrush(WithAlpha(c1, (byte)(alpha * 0.85)), WithAlpha(c1, 0), new System.Windows.Point(0, 0), new System.Windows.Point(1, 0));
        dc.DrawRectangle(leftGrad, null, new Rect(0, 0, thickness, h));

        // 右侧氛围光带
        var rightGrad = new LinearGradientBrush(WithAlpha(c2, 0), WithAlpha(c2, (byte)(alpha * 0.85)), new System.Windows.Point(0, 0), new System.Windows.Point(1, 0));
        dc.DrawRectangle(rightGrad, null, new Rect(w - thickness, 0, thickness, h));
    }

    private static System.Windows.Media.Color WithAlpha(System.Windows.Media.Color c, byte a)
        => System.Windows.Media.Color.FromArgb(a, c.R, c.G, c.B);
}

public sealed class AmbilightWindow : Window
{
    public AmbilightVisual Visual { get; }
    private IntPtr _hwnd = IntPtr.Zero;

    public AmbilightWindow(ConfigStore configStore)
    {
        Visual = new AmbilightVisual(configStore);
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

    public void TickVisual(bool isPlaying, double beatEnergy, double audioPeak)
    {
        Visual.IsPlaying = isPlaying;
        Visual.BeatEnergy = beatEnergy;
        Visual.AudioPeak = audioPeak;
        Visual.InvalidateVisual();
    }
}
