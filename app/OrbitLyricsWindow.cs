using System;
using System.Globalization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace FloatingLyrics;

public sealed class OrbitLyricsVisual : FrameworkElement
{
    private readonly ConfigStore _configStore;
    private double _orbitAngle = 0;
    private DateTime _lastTick = DateTime.UtcNow;

    public string Text { get; set; } = "";
    public string SecondaryText { get; set; } = "";
    public int ActiveOffset { get; set; } = -1;
    public int ActiveLength { get; set; } = 0;
    public bool IsPlaying { get; set; }
    public double BeatEnergy { get; set; }

    public OrbitLyricsVisual(ConfigStore configStore)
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

        var now = DateTime.UtcNow;
        double dt = Math.Clamp((now - _lastTick).TotalSeconds, 0, 0.1);
        _lastTick = now;

        _orbitAngle = (_orbitAngle + dt * (IsPlaying ? 26.0 : 8.0)) % 360.0;

        var cfg = _configStore.Snapshot();
        var theme = CodeTheme.GetEffective(cfg.CodeThemeId, cfg.ChameleonMode);
        double hue = (now.Ticks / 10_000_000.0 * 95.0) % 360.0;
        var c1 = cfg.RgbMode ? LyricsCanvas.HsvToColor(hue, 0.9, 1.0, 0xFF) : theme.Accent1;
        var c2 = cfg.RgbMode ? LyricsCanvas.HsvToColor((hue + 140) % 360.0, 0.9, 1.0, 0xFF) : theme.Accent3;

        double cx = w * 0.5;
        double cy = h * 0.5;
        double beat = IsPlaying ? BeatEnergy : 0;
        double outerR = 86 + beat * 7.0;
        double innerR = 54 + beat * 4.5;
        double starR = 40 + beat * 3.5;

        // 1. 外圈双层魔法细环 + 12 刻度符文线
        dc.DrawEllipse(null, new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(c1, 0x55)), 1.0),
            new System.Windows.Point(cx, cy), outerR + 11, outerR + 11);
        var outerDashPen = new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(c2, 0x50)), 1.1)
        {
            DashStyle = new DashStyle(new double[] { 5, 4 }, _orbitAngle * 0.18),
        };
        dc.DrawEllipse(null, outerDashPen, new System.Windows.Point(cx, cy), outerR - 11, outerR - 11);

        // 内圈分隔细环
        dc.DrawEllipse(null, new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(c1, 0x60)), 1.0),
            new System.Windows.Point(cx, cy), starR + 3, starR + 3);
        var innerDashPen = new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(c2, 0x45)), 0.9)
        {
            DashStyle = new DashStyle(new double[] { 3, 5 }, -_orbitAngle * 0.25),
        };
        dc.DrawEllipse(null, innerDashPen, new System.Windows.Point(cx, cy), starR - 10, starR - 10);

        // 12 道径向符文刻度线
        var tickPen = new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(c1, 0x66)), 1.1);
        for (int i = 0; i < 12; i++)
        {
            double ang = (_orbitAngle * 0.6 + i * 30.0) * Math.PI / 180.0;
            double r0 = starR + 3;
            double r1 = (i % 3 == 0) ? (innerR - 6) : (starR + 8);
            dc.DrawLine(tickPen,
                new System.Windows.Point(cx + Math.Cos(ang) * r0, cy + Math.Sin(ang) * r0),
                new System.Windows.Point(cx + Math.Cos(ang) * r1, cy + Math.Sin(ang) * r1));
        }

        // 2. 中心旋转六芒星（双反向三角形 + 顶点光珠）
        DrawPolygon(dc, cx, cy, starR, 3, -_orbitAngle * 1.1, c1, 0x88, c2);
        DrawPolygon(dc, cx, cy, starR, 3, -_orbitAngle * 1.1 + 60.0, c2, 0x88, c1);

        // 中心呼吸脉冲菱形核心
        double coreR = 5.5 + beat * 4.5;
        var coreBrush = new RadialGradientBrush(WithAlpha(c2, 0xCC), WithAlpha(c1, 0x00));
        dc.DrawEllipse(coreBrush, null, new System.Windows.Point(cx, cy), coreR * 2.1, coreR * 2.1);
        var corePen = new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(theme.ActiveChar, 0xCC)), 1.1);
        dc.PushTransform(new RotateTransform(_orbitAngle * 2.2, cx, cy));
        dc.DrawRectangle(new SolidColorBrush(WithAlpha(c2, 0x99)), corePen, new Rect(cx - 3.2, cy - 3.2, 6.4, 6.4));
        dc.Pop();

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var typeface = new Typeface(
            new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
            FontStyles.Normal,
            FontWeights.SemiBold,
            FontStretches.Normal);

        // 3. 内圈反向旋转：中文翻译 / 副歌词串联魔法环
        string innerDisplay = string.IsNullOrWhiteSpace(SecondaryText) ? "✦ 音律共鸣 ✦" : SecondaryText.Trim();
        if (innerDisplay.Length > 20) innerDisplay = innerDisplay.Substring(0, 20);
        if (innerDisplay.Length > 0)
        {
            double innerStep = 360.0 / innerDisplay.Length;
            for (int i = 0; i < innerDisplay.Length; i++)
            {
                string ch = innerDisplay[i].ToString();
                if (string.IsNullOrWhiteSpace(ch)) continue;
                double angDeg = -_orbitAngle * 0.85 + i * innerStep;
                double rad = (angDeg - 90.0) * Math.PI / 180.0;
                double x = cx + Math.Cos(rad) * innerR;
                double y = cy + Math.Sin(rad) * innerR;

                var ft = new FormattedText(ch, CultureInfo.CurrentUICulture, System.Windows.FlowDirection.LeftToRight,
                    typeface, 10.0, new SolidColorBrush(WithAlpha(c2, 0xC8)), dpi);
                dc.PushTransform(new TranslateTransform(x, y));
                dc.PushTransform(new RotateTransform(angDeg));
                dc.DrawText(ft, new System.Windows.Point(-ft.Width * 0.5, -ft.Height * 0.5));
                dc.Pop();
                dc.Pop();
            }
        }

        // 4. 外圈正向旋转：主歌词文字（当前字高亮向外弹出）
        string outerDisplay = string.IsNullOrWhiteSpace(Text) ? "♪ SHUD ♪" : Text.Trim();
        if (outerDisplay.Length > 28) outerDisplay = outerDisplay.Substring(0, 28);
        if (outerDisplay.Length == 0) return;

        double stepDeg = 360.0 / outerDisplay.Length;
        for (int i = 0; i < outerDisplay.Length; i++)
        {
            string ch = outerDisplay[i].ToString();
            if (string.IsNullOrWhiteSpace(ch)) continue;

            bool isActive = ActiveOffset >= 0 && i >= ActiveOffset && i < ActiveOffset + Math.Max(1, ActiveLength);
            bool isPlayed = ActiveOffset >= 0 && i < ActiveOffset;

            double angleDeg = _orbitAngle + i * stepDeg;
            double rad = (angleDeg - 90.0) * Math.PI / 180.0;
            double r = outerR + (isActive ? 7.0 : 0.0);

            double x = cx + Math.Cos(rad) * r;
            double y = cy + Math.Sin(rad) * r;

            var color = isActive ? theme.ActiveChar : (isPlayed ? c2 : WithAlpha(c1, 0xB5));
            double size = isActive ? 15.5 : 12.0;

            var ft = new FormattedText(ch, CultureInfo.CurrentUICulture, System.Windows.FlowDirection.LeftToRight,
                typeface, size, new SolidColorBrush(color), dpi);

            dc.PushTransform(new TranslateTransform(x, y));
            dc.PushTransform(new RotateTransform(angleDeg));
            if (isActive)
            {
                var sh = new FormattedText(ch, CultureInfo.CurrentUICulture, System.Windows.FlowDirection.LeftToRight,
                    typeface, size, new SolidColorBrush(WithAlpha(c2, 0xB8)), dpi);
                dc.DrawText(sh, new System.Windows.Point(-ft.Width * 0.5, -ft.Height * 0.5 + 1.0));
            }
            dc.DrawText(ft, new System.Windows.Point(-ft.Width * 0.5, -ft.Height * 0.5));
            dc.Pop();
            dc.Pop();
        }
    }

    private static void DrawPolygon(DrawingContext dc, double cx, double cy, double r, int sides, double startAngleDeg,
        System.Windows.Media.Color strokeColor, byte alpha, System.Windows.Media.Color nodeColor)
    {
        var geom = new StreamGeometry();
        var pts = new System.Windows.Point[sides];
        using (var ctx = geom.Open())
        {
            for (int i = 0; i < sides; i++)
            {
                double rad = (startAngleDeg + i * (360.0 / sides) - 90.0) * Math.PI / 180.0;
                pts[i] = new System.Windows.Point(cx + Math.Cos(rad) * r, cy + Math.Sin(rad) * r);
                if (i == 0) ctx.BeginFigure(pts[i], false, true);
                else ctx.LineTo(pts[i], true, false);
            }
        }
        var pen = new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(strokeColor, alpha)), 1.25)
        {
            LineJoin = PenLineJoin.Round,
        };
        dc.DrawGeometry(null, pen, geom);

        var nodeBrush = new SolidColorBrush(WithAlpha(nodeColor, 0xE6));
        for (int i = 0; i < sides; i++)
        {
            dc.DrawEllipse(nodeBrush, null, pts[i], 2.2, 2.2);
        }
    }

    private static System.Windows.Media.Color WithAlpha(System.Windows.Media.Color c, byte a)
        => System.Windows.Media.Color.FromArgb(a, c.R, c.G, c.B);
}

public sealed class OrbitLyricsWindow : Window
{
    public OrbitLyricsVisual Visual { get; }
    private IntPtr _hwnd = IntPtr.Zero;
    private double _curX = -10000;
    private double _curY = -10000;

    public OrbitLyricsWindow(ConfigStore configStore)
    {
        Visual = new OrbitLyricsVisual(configStore);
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
        Width = 250;
        Height = 250;

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.SetToolWindow(_hwnd);
            NativeMethods.SetClickThrough(_hwnd, true);
        };
    }

    public void TickVisual(string text, string secondaryText, int activeOffset, int activeLength, bool isPlaying, double beatEnergy)
    {
        if (NativeMethods.GetCursorPos(out var pt))
        {
            var src = PresentationSource.FromVisual(this);
            double sx = src?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
            double sy = src?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;
            double tx = pt.X * sx - Width * 0.5;
            double ty = pt.Y * sy - Height * 0.5;

            if (_curX < -5000) { _curX = tx; _curY = ty; }
            else
            {
                _curX += (tx - _curX) * 0.28;
                _curY += (ty - _curY) * 0.28;
            }
            if (Math.Abs(Left - _curX) >= 0.5) Left = _curX;
            if (Math.Abs(Top - _curY) >= 0.5) Top = _curY;
        }

        Visual.Text = text;
        Visual.SecondaryText = secondaryText;
        Visual.ActiveOffset = activeOffset;
        Visual.ActiveLength = activeLength;
        Visual.IsPlaying = isPlaying;
        Visual.BeatEnergy = beatEnergy;
        Visual.InvalidateVisual();
    }
}
