using System;
using System.Globalization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace FloatingLyrics;

public sealed class PixelCatVisual : FrameworkElement
{
    private readonly ConfigStore _configStore;
    private DateTime _jumpUntilUtc = DateTime.MinValue;

    public bool IsPlaying { get; set; }
    public double BeatEnergy { get; set; }
    public double AudioPeak { get; set; }

    public PixelCatVisual(ConfigStore configStore)
    {
        _configStore = configStore;
        SnapsToDevicePixels = true;
    }

    public void TriggerHappyJump()
    {
        _jumpUntilUtc = DateTime.UtcNow.AddMilliseconds(550);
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
        double hue = (nowSec * 90.0) % 360.0;

        var accent1 = cfg.RgbMode ? LyricsCanvas.HsvToColor(hue, 0.9, 1.0, 0xFF) : theme.Accent1;
        var accent2 = cfg.RgbMode ? LyricsCanvas.HsvToColor((hue + 140) % 360.0, 0.9, 1.0, 0xFF) : theme.Accent3;
        var pinkColor = System.Windows.Media.Color.FromRgb(0xFF, 0x99, 0xB8);

        bool jumping = DateTime.UtcNow < _jumpUntilUtc;
        double jumpFrac = jumping ? ((_jumpUntilUtc - DateTime.UtcNow).TotalMilliseconds / 550.0) : 0;
        double jumpY = jumping ? -Math.Sin(jumpFrac * Math.PI) * 9.0 : 0;

        double bobAngle = IsPlaying ? Math.Sin(nowSec * 5.6) * (4.0 + BeatEnergy * 5.5) : 0;
        double bobY = IsPlaying ? -Math.Abs(Math.Sin(nowSec * 5.6)) * (1.8 + BeatEnergy * 3.8) : Math.Sin(nowSec * 1.8) * 0.9;

        double cx = w * 0.5;
        double headCy = h * 0.56 + bobY + jumpY;

        var furFill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFA, 0xFA, 0xFC));
        var furShade = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xE6, 0xE8, 0xF2));
        var outlinePen = new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(accent1, 0xEE)), 1.8)
        {
            LineJoin = PenLineJoin.Round,
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        var darkPen = new System.Windows.Media.Pen(new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x2B, 0x2D, 0x3A)), 1.7)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        var innerEarBrush = new SolidColorBrush(pinkColor);

        // 右侧摇摆的小尾巴
        double tailWag = IsPlaying ? Math.Sin(nowSec * 7.0) * 8.0 : Math.Sin(nowSec * 1.4) * 2.0;
        var tailGeom = new StreamGeometry();
        using (var ctx = tailGeom.Open())
        {
            ctx.BeginFigure(new System.Windows.Point(cx + 22, h - 8), false, false);
            ctx.QuadraticBezierTo(new System.Windows.Point(cx + 36, h - 18), new System.Windows.Point(cx + 31 + tailWag * 0.5, h - 34 + Math.Abs(tailWag) * 0.3), true, false);
        }
        var tailPen = new System.Windows.Media.Pen(furFill, 5.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var tailOut = new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(accent1, 0xDD)), 7.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawGeometry(null, tailOut, tailGeom);
        dc.DrawGeometry(null, tailPen, tailGeom);

        // 旋转猫头（随节拍左右摇晃）
        dc.PushTransform(new RotateTransform(bobAngle, cx, headCy + 6));

        // 左耳（尖尖三角猫耳）
        DrawEar(dc, cx - 19, headCy - 9, cx - 24, headCy - 29, cx - 6, headCy - 17, furFill, outlinePen, innerEarBrush);
        // 右耳
        DrawEar(dc, cx + 19, headCy - 9, cx + 24, headCy - 29, cx + 6, headCy - 17, furFill, outlinePen, innerEarBrush);

        // 圆滚滚白色猫头
        dc.DrawEllipse(furFill, outlinePen, new System.Windows.Point(cx, headCy), 22.5, 17.5);
        // 额头可爱三道斑纹
        var stripePen = new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(accent2, 0xCC)), 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawLine(stripePen, new System.Windows.Point(cx, headCy - 16), new System.Windows.Point(cx, headCy - 11.5));
        dc.DrawLine(stripePen, new System.Windows.Point(cx - 5, headCy - 15), new System.Windows.Point(cx - 4, headCy - 11));
        dc.DrawLine(stripePen, new System.Windows.Point(cx + 5, headCy - 15), new System.Windows.Point(cx + 4, headCy - 11));

        // 腮红
        var blushBrush = new SolidColorBrush(WithAlpha(pinkColor, 0xAA));
        dc.DrawEllipse(blushBrush, null, new System.Windows.Point(cx - 12.5, headCy + 3.2), 4.0, 2.3);
        dc.DrawEllipse(blushBrush, null, new System.Windows.Point(cx + 12.5, headCy + 3.2), 4.0, 2.3);

        // 眼睛
        if (IsPlaying)
        {
            bool blink = ((int)(nowSec * 3.0) % 14 == 0);
            if (blink)
            {
                dc.DrawLine(darkPen, new System.Windows.Point(cx - 11.5, headCy - 1.5), new System.Windows.Point(cx - 5.5, headCy - 1.5));
                dc.DrawLine(darkPen, new System.Windows.Point(cx + 5.5, headCy - 1.5), new System.Windows.Point(cx + 11.5, headCy - 1.5));
            }
            else
            {
                var eyeFill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x23, 0x25, 0x33));
                dc.DrawEllipse(eyeFill, null, new System.Windows.Point(cx - 8.5, headCy - 1.8), 3.3, 3.8);
                dc.DrawEllipse(eyeFill, null, new System.Windows.Point(cx + 8.5, headCy - 1.8), 3.3, 3.8);
                // 闪亮高光
                dc.DrawEllipse(System.Windows.Media.Brushes.White, null, new System.Windows.Point(cx - 9.6, headCy - 3.2), 1.3, 1.3);
                dc.DrawEllipse(System.Windows.Media.Brushes.White, null, new System.Windows.Point(cx + 7.4, headCy - 3.2), 1.3, 1.3);
            }
        }
        else
        {
            // 闭眼睡觉弧线
            DrawSleepEye(dc, cx - 8.5, headCy - 1.0, darkPen);
            DrawSleepEye(dc, cx + 8.5, headCy - 1.0, darkPen);
        }

        // 粉色小三角鼻子 + 可爱 ω 猫嘴
        var noseGeom = new StreamGeometry();
        using (var ctx = noseGeom.Open())
        {
            ctx.BeginFigure(new System.Windows.Point(cx - 2.3, headCy + 1.2), true, true);
            ctx.LineTo(new System.Windows.Point(cx + 2.3, headCy + 1.2), true, false);
            ctx.LineTo(new System.Windows.Point(cx, headCy + 3.6), true, false);
        }
        dc.DrawGeometry(new SolidColorBrush(pinkColor), null, noseGeom);

        var mouthGeom = new StreamGeometry();
        using (var ctx = mouthGeom.Open())
        {
            ctx.BeginFigure(new System.Windows.Point(cx - 5.2, headCy + 4.4), false, false);
            ctx.QuadraticBezierTo(new System.Windows.Point(cx - 2.6, headCy + 7.2), new System.Windows.Point(cx, headCy + 4.0), true, false);
            ctx.QuadraticBezierTo(new System.Windows.Point(cx + 2.6, headCy + 7.2), new System.Windows.Point(cx + 5.2, headCy + 4.4), true, false);
        }
        dc.DrawGeometry(null, new System.Windows.Media.Pen(new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x3A, 0x3D, 0x4E)), 1.3)
        {
            StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round,
        }, mouthGeom);

        // 胡须（左右各两根）
        var wPen = new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(accent1, 0xBB)), 1.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawLine(wPen, new System.Windows.Point(cx - 17, headCy + 1.5), new System.Windows.Point(cx - 29, headCy - 1.0));
        dc.DrawLine(wPen, new System.Windows.Point(cx - 17, headCy + 4.5), new System.Windows.Point(cx - 29, headCy + 5.5));
        dc.DrawLine(wPen, new System.Windows.Point(cx + 17, headCy + 1.5), new System.Windows.Point(cx + 29, headCy - 1.0));
        dc.DrawLine(wPen, new System.Windows.Point(cx + 17, headCy + 4.5), new System.Windows.Point(cx + 29, headCy + 5.5));

        dc.Pop();

        // 趴在主窗边框上的两只小肉垫猫爪（Bongo Cat 打拍子！）
        double leftPawY = h - 7 + (IsPlaying && Math.Sin(nowSec * 9.0) > 0.25 ? -6 : 0);
        double rightPawY = h - 7 + (IsPlaying && Math.Sin(nowSec * 9.0 + Math.PI) > 0.25 ? -6 : 0);
        DrawPaw(dc, cx - 15, leftPawY, furShade, outlinePen, innerEarBrush);
        DrawPaw(dc, cx + 15, rightPawY, furShade, outlinePen, innerEarBrush);

        // 暂停冒 zZz
        if (!IsPlaying)
        {
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            double zOff = (nowSec * 12.0) % 10.0;
            var zFt = new FormattedText(
                "zZ",
                CultureInfo.CurrentUICulture,
                System.Windows.FlowDirection.LeftToRight,
                new Typeface(new System.Windows.Media.FontFamily("Consolas"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                11,
                new SolidColorBrush(WithAlpha(accent1, (byte)(220 - zOff * 15))),
                dpi);
            dc.DrawText(zFt, new System.Windows.Point(w - 22, 6 - zOff * 0.4));
        }

        // 切歌开心跳冒音符 ♪
        if (jumping)
        {
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var spFt = new FormattedText(
                "♪",
                CultureInfo.CurrentUICulture,
                System.Windows.FlowDirection.LeftToRight,
                new Typeface(new System.Windows.Media.FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                14,
                new SolidColorBrush(accent2),
                dpi);
            dc.DrawText(spFt, new System.Windows.Point(w - 22, 2));
        }
    }

    private static void DrawEar(DrawingContext dc, double x1, double y1, double tx, double ty, double x2, double y2,
        System.Windows.Media.Brush fur, System.Windows.Media.Pen outline, System.Windows.Media.Brush inner)
    {
        var outer = new StreamGeometry();
        using (var ctx = outer.Open())
        {
            ctx.BeginFigure(new System.Windows.Point(x1, y1), true, true);
            ctx.LineTo(new System.Windows.Point(tx, ty), true, false);
            ctx.LineTo(new System.Windows.Point(x2, y2), true, false);
        }
        dc.DrawGeometry(fur, outline, outer);

        double mx = (x1 + x2 + tx) / 3.0;
        double my = (y1 + y2 + ty) / 3.0;
        var inn = new StreamGeometry();
        using (var ctx = inn.Open())
        {
            ctx.BeginFigure(new System.Windows.Point(x1 * 0.55 + mx * 0.45, y1 * 0.55 + my * 0.45), true, true);
            ctx.LineTo(new System.Windows.Point(tx * 0.65 + mx * 0.35, ty * 0.65 + my * 0.35), true, false);
            ctx.LineTo(new System.Windows.Point(x2 * 0.55 + mx * 0.45, y2 * 0.55 + my * 0.45), true, false);
        }
        dc.DrawGeometry(inner, null, inn);
    }

    private static void DrawSleepEye(DrawingContext dc, double cx, double cy, System.Windows.Media.Pen pen)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new System.Windows.Point(cx - 3.6, cy), false, false);
            ctx.QuadraticBezierTo(new System.Windows.Point(cx, cy + 3.2), new System.Windows.Point(cx + 3.6, cy), true, false);
        }
        dc.DrawGeometry(null, pen, g);
    }

    private static void DrawPaw(DrawingContext dc, double cx, double cy, System.Windows.Media.Brush fur, System.Windows.Media.Pen outline, System.Windows.Media.Brush pad)
    {
        dc.DrawEllipse(fur, outline, new System.Windows.Point(cx, cy), 6.2, 5.0);
        dc.DrawEllipse(pad, null, new System.Windows.Point(cx, cy + 0.8), 2.5, 1.8);
    }

    private static System.Windows.Media.Color WithAlpha(System.Windows.Media.Color c, byte a)
        => System.Windows.Media.Color.FromArgb(a, c.R, c.G, c.B);
}

public sealed class PixelCatWindow : Window
{
    public PixelCatVisual Visual { get; }
    private IntPtr _hwnd = IntPtr.Zero;
    private bool _lastTopmost = true;
    private bool _lastLocked = false;
    private bool _stateApplied = false;

    public PixelCatWindow(ConfigStore configStore)
    {
        Visual = new PixelCatVisual(configStore);
        Content = Visual;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        Focusable = false;
        ShowActivated = false;
        Width = 88;
        Height = 66;

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.SetToolWindow(_hwnd);
        };
    }

    public void SyncState(bool topmost, bool locked)
    {
        if (_stateApplied && _lastTopmost == topmost && _lastLocked == locked) return;
        _stateApplied = true;
        _lastTopmost = topmost;
        _lastLocked = locked;
        Topmost = topmost;
        if (_hwnd != IntPtr.Zero)
        {
            NativeMethods.SetTopmost(_hwnd, topmost);
            NativeMethods.SetClickThrough(_hwnd, locked);
        }
    }

    public void TickVisual(bool isPlaying, double beatEnergy, double audioPeak)
    {
        Visual.IsPlaying = isPlaying;
        Visual.BeatEnergy = beatEnergy;
        Visual.AudioPeak = audioPeak;
        Visual.InvalidateVisual();
    }

    public void TriggerHappyJump() => Visual.TriggerHappyJump();
}
