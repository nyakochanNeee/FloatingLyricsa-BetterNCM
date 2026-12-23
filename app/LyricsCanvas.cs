using System;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace FloatingLyrics;

public sealed class LyricsCanvas : FrameworkElement
{
    private readonly ConfigStore _configStore;

    private string _prevPrimary = "";
    private string _prevSecondary = "";
    private string _prevContextLine = "";
    private string _curPrimary = "SHUD.start()";
    private string _curSecondary = "waiting for NetEase Cloud Music stream...";

    private int _lineNumber = 1;
    private int _activeOffset = -1;
    private int _activeLength = 0;
    private int _activeProgress = 0;
    private bool _isPlayingVisual = false;
    private double _audioPeak = 0;
    private double _beatEnergy = 0;

    // 星空粒子系统（26 颗微粒）
    private struct Particle { public double X, Y, Vx, Vy, R, Alpha, Phase; }
    private readonly Particle[] _particles = new Particle[26];
    private bool _particlesInit = false;
    private DateTime _lastParticleTick = DateTime.UtcNow;

    // 黑胶唱片旋转角度（度）
    private double _vinylAngle = 0;
    private DateTime _lastVinylTick = DateTime.UtcNow;

    // 频谱律动条平滑状态（20 根柱 + 峰值保持帽）
    private const int VizBarCount = 20;
    private readonly double[] _vizLevels = new double[VizBarCount];
    private readonly double[] _vizPeaks = new double[VizBarCount];

    private DateTime _lineChangedAt = DateTime.UtcNow;
    private int _scrambleSeed = 1;
    private bool _lineAnimating = false;

    private static readonly TimeSpan SlideDuration = TimeSpan.FromMilliseconds(240);
    private static readonly TimeSpan ScrambleDuration = TimeSpan.FromMilliseconds(460);
    private static readonly TimeSpan TypewriterDuration = TimeSpan.FromMilliseconds(420);
    private const double SlideDistance = 12.0;

    private const string GlitchAlphabet = "0123456789ABCDEF#$%&*+?/=<>~_[]{}";

    public LyricsCanvas(ConfigStore configStore)
    {
        _configStore = configStore;
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
    }

    public double CurrentLineProgress { get; private set; } = 0.0;
    public bool IsAnimating => _lineAnimating;

    public void SetAudioMetrics(double peak, double beatEnergy)
    {
        _audioPeak = peak;
        _beatEnergy = beatEnergy;
    }

    public void SetLyrics(string primary, string secondary, int activeOffset, int activeLength, int activeProgress, double? lineProgressOverride = null, int? lineNumberOverride = null, bool isPlaying = true, string prevContextLine = "")
    {
        _isPlayingVisual = isPlaying;
        _prevContextLine = prevContextLine ?? "";
        string nextP = string.IsNullOrEmpty(primary) ? " " : primary;
        string nextS = string.IsNullOrEmpty(secondary) ? " " : secondary;

        bool lineChanged = nextP != _curPrimary || nextS != _curSecondary;
        _activeOffset = activeOffset;
        _activeLength = activeLength;
        _activeProgress = Math.Clamp(activeProgress, 0, 1000);

        if (lineProgressOverride.HasValue)
        {
            CurrentLineProgress = Math.Clamp(lineProgressOverride.Value, 0.0, 1.0);
        }
        else if (nextP.Length > 0 && activeOffset >= 0)
        {
            double frac = (activeOffset + (_activeProgress / 1000.0) * Math.Max(1, activeLength)) / nextP.Length;
            CurrentLineProgress = Math.Clamp(frac, 0.0, 1.0);
        }
        else if (lineChanged)
        {
            CurrentLineProgress = 0.0;
        }

        if (lineChanged)
        {
            _prevPrimary = _curPrimary;
            _prevSecondary = _curSecondary;
            _curPrimary = nextP;
            _curSecondary = nextS;
            _lineNumber = lineNumberOverride.HasValue
                ? (Math.Max(1, lineNumberOverride.Value + 1))
                : ((_lineNumber % 999) + 1);
            _lineChangedAt = DateTime.UtcNow;
            _scrambleSeed = Environment.TickCount;
            _lineAnimating = true;
        }

        InvalidateVisual();
    }

    public void ReplayIntroEffect()
    {
        _lineChangedAt = DateTime.UtcNow;
        _scrambleSeed = Environment.TickCount;
        _lineAnimating = true;
        InvalidateVisual();
    }

    public void RefreshStyle()
    {
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 1 || height <= 1) return;

        var cfg = _configStore.Snapshot();
        var theme = CodeTheme.GetEffective(cfg.CodeThemeId, cfg.ChameleonMode);
        string intro = cfg.IntroEffectId ?? IntroEffects.Scramble;
        string layout = cfg.UiLayoutId ?? UiLayouts.Card;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        double leftReserve = 0;
        double rightReserve = 0;

        if (layout == UiLayouts.Vinyl)
        {
            leftReserve = DrawVinylChrome(dc, theme, cfg.RgbMode, width, height);
        }
        else if (layout == UiLayouts.Island)
        {
            DrawIslandChrome(dc, theme, cfg.RgbMode, width, height, out leftReserve, out rightReserve);
        }
        else if (layout == UiLayouts.CyberHud)
        {
            DrawCyberHudChrome(dc, theme, cfg.RgbMode, width, height);
            leftReserve = 16;
            rightReserve = 16;
        }
        else if (layout == UiLayouts.Minimal)
        {
            DrawMinimalProgress(dc, theme, cfg.RgbMode, width, height);
        }

        double gutterWidth = (layout == UiLayouts.Card && theme.IsCodeStyle) ? 42 : 0;
        if (layout == UiLayouts.Card && cfg.ShowBackground)
        {
            if (theme.HasScanlines)
            {
                DrawSubtleGrid(dc, width, height);
            }
            if (theme.IsCodeStyle)
            {
                var sepPen = new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(theme.Accent1, 0x2A)), 1.0);
                dc.DrawLine(sepPen, new System.Windows.Point(gutterWidth, 4), new System.Windows.Point(gutterWidth, height - 4));
            }
        }

        // 可选：背景星尘粒子特效（随音频节拍加速泛光）
        if (cfg.ShowParticles)
        {
            DrawParticles(dc, theme, cfg.RgbMode, width, height);
        }

        // 可选：律动频谱条（右下角/底部装饰，不遮挡歌词）
        if (cfg.ShowVisualizer)
        {
            DrawVisualizerBars(dc, theme, cfg.RgbMode, cfg.RealAudioFft, width, height);
        }

        double effectiveLeft = leftReserve > 0 ? leftReserve : gutterWidth;
        double effectiveRight = rightReserve;
        double contentSpanW = Math.Max(80, width - effectiveLeft - effectiveRight);

        double elapsedMs = (DateTime.UtcNow - _lineChangedAt).TotalMilliseconds;

        if (intro == IntroEffects.Slide && _lineAnimating)
        {
            double progress = elapsedMs / SlideDuration.TotalMilliseconds;
            if (progress >= 1.0)
            {
                progress = 1.0;
                _lineAnimating = false;
            }
            double rem = 1.0 - progress;
            double eased = 1.0 - rem * rem * rem;

            DrawCodePair(
                dc, cfg, theme, layout, dpi, contentSpanW, height, effectiveLeft,
                _prevPrimary, _prevSecondary, Math.Max(1, _lineNumber - 1),
                (float)(1.0 - eased), -SlideDistance * eased,
                allowKaraoke: false, forceCursorAtEnd: false);

            DrawCodePair(
                dc, cfg, theme, layout, dpi, contentSpanW, height, effectiveLeft,
                _curPrimary, _curSecondary, _lineNumber,
                (float)eased, SlideDistance * (1.0 - eased),
                allowKaraoke: true, forceCursorAtEnd: false);
            return;
        }

        if (intro == IntroEffects.Scramble && _lineAnimating)
        {
            double progress = elapsedMs / ScrambleDuration.TotalMilliseconds;
            if (progress >= 1.0)
            {
                _lineAnimating = false;
            }
            else
            {
                int tickFrame = (int)(elapsedMs / 32.0);
                string scrambledP = BuildScrambledText(_curPrimary, progress, _scrambleSeed + tickFrame * 31);
                string scrambledS = BuildScrambledText(_curSecondary, Math.Min(1.0, progress * 1.15), _scrambleSeed + tickFrame * 17 + 7);
                DrawCodePair(
                    dc, cfg, theme, layout, dpi, contentSpanW, height, effectiveLeft,
                    scrambledP, scrambledS, _lineNumber,
                    1f, 0,
                    allowKaraoke: false, forceCursorAtEnd: false, isGlitchFrame: true);
                return;
            }
        }

        if (intro == IntroEffects.Typewriter && _lineAnimating)
        {
            double progress = elapsedMs / TypewriterDuration.TotalMilliseconds;
            if (progress >= 1.0)
            {
                _lineAnimating = false;
            }
            else
            {
                int pLen = Math.Max(1, (int)Math.Ceiling(_curPrimary.Length * progress));
                int sLen = (int)Math.Ceiling(_curSecondary.Length * Math.Clamp((progress - 0.15) / 0.85, 0.0, 1.0));
                string typedP = _curPrimary.Substring(0, Math.Min(_curPrimary.Length, pLen));
                string typedS = _curSecondary.Substring(0, Math.Min(_curSecondary.Length, sLen));
                DrawCodePair(
                    dc, cfg, theme, layout, dpi, contentSpanW, height, effectiveLeft,
                    typedP, typedS, _lineNumber,
                    1f, 0,
                    allowKaraoke: false, forceCursorAtEnd: true);
                return;
            }
        }

        _lineAnimating = false;
        DrawCodePair(
            dc, cfg, theme, layout, dpi, contentSpanW, height, effectiveLeft,
            _curPrimary, _curSecondary, _lineNumber,
            1f, 0,
            allowKaraoke: true, forceCursorAtEnd: false);
    }

    private static string BuildScrambledText(string source, double progress, int seed)
    {
        if (string.IsNullOrEmpty(source)) return source;
        int len = source.Length;
        int lockedCount = (int)Math.Floor(len * Math.Clamp(progress, 0.0, 1.0));
        var sb = new StringBuilder(len);
        for (int i = 0; i < len; i++)
        {
            char c = source[i];
            if (i < lockedCount || char.IsWhiteSpace(c))
            {
                sb.Append(c);
            }
            else
            {
                int hash = Math.Abs(seed ^ (i * 7919) ^ (c * 104729));
                sb.Append(GlitchAlphabet[hash % GlitchAlphabet.Length]);
            }
        }
        return sb.ToString();
    }

    private void DrawParticles(DrawingContext dc, CodeTheme theme, bool rgbMode, double width, double height)
    {
        if (!_particlesInit)
        {
            _particlesInit = true;
            var rng = new Random(42);
            for (int i = 0; i < _particles.Length; i++)
            {
                _particles[i] = new Particle
                {
                    X = rng.NextDouble(),
                    Y = rng.NextDouble(),
                    Vx = (rng.NextDouble() - 0.5) * 0.045,
                    Vy = -(0.04 + rng.NextDouble() * 0.08),
                    R = 1.0 + rng.NextDouble() * 1.9,
                    Alpha = 0.25 + rng.NextDouble() * 0.55,
                    Phase = rng.NextDouble() * Math.PI * 2,
                };
            }
        }

        var now = DateTime.UtcNow;
        double dt = Math.Clamp((now - _lastParticleTick).TotalSeconds, 0, 0.1);
        _lastParticleTick = now;
        double nowSec = now.Ticks / 10_000_000.0;
        double speedBoost = _isPlayingVisual ? (1.0 + _beatEnergy * 2.2) : 0.3;
        double hueBase = (nowSec * 90.0) % 360.0;

        for (int i = 0; i < _particles.Length; i++)
        {
            ref var p = ref _particles[i];
            p.X += p.Vx * dt * speedBoost;
            p.Y += p.Vy * dt * speedBoost;
            if (p.Y < -0.05) { p.Y = 1.05; p.X = (p.X + 0.37) % 1.0; }
            if (p.X < -0.05) p.X = 1.05;
            if (p.X > 1.05) p.X = -0.05;

            double twinkle = 0.65 + 0.35 * Math.Sin(nowSec * 3.8 + p.Phase);
            byte a = (byte)Math.Clamp((p.Alpha * twinkle + _beatEnergy * 0.22) * 255, 18, 220);
            var col = rgbMode
                ? HsvToColor((hueBase + i * 19.0) % 360.0, 0.85, 1.0, a)
                : WithAlpha(i % 2 == 0 ? theme.Accent1 : theme.Accent3, a);
            double r = p.R * (1.0 + _beatEnergy * 0.45);
            dc.DrawEllipse(new SolidColorBrush(col), null, new System.Windows.Point(p.X * width, p.Y * height), r, r);
        }
    }

    private void DrawVisualizerBars(DrawingContext dc, CodeTheme theme, bool rgbMode, bool realAudio, double width, double height)
    {
        double nowSec = DateTime.UtcNow.Ticks / 10_000_000.0;
        double barW = 3.5;
        double gap = 3.0;
        double totalW = VizBarCount * barW + (VizBarCount - 1) * gap;
        double startX = width - totalW - 14;
        double baseY = height - 6;
        double maxH = Math.Min(38, height * 0.45);
        double hueBase = (nowSec * 90.0) % 360.0;

        for (int i = 0; i < VizBarCount; i++)
        {
            double target;
            if (realAudio && _audioPeak > 0.005)
            {
                double env = 0.50 + 0.50 * Math.Sin((i / (double)(VizBarCount - 1)) * Math.PI);
                double harm = 0.62 + 0.24 * Math.Sin(nowSec * 12.0 + i * 0.85) + 0.14 * Math.Cos(nowSec * 7.5 - i * 1.1);
                target = Math.Clamp((_audioPeak * 1.15 + _beatEnergy * 0.35) * env * harm, 0.05, 1.0);
            }
            else if (_isPlayingVisual)
            {
                double wave1 = Math.Sin(nowSec * 7.2 + i * 0.65);
                double wave2 = Math.Sin(nowSec * 11.5 - i * 1.12);
                double wave3 = Math.Cos(nowSec * 4.3 + i * 0.42);
                double env = 0.55 + 0.45 * Math.Sin((i / (double)(VizBarCount - 1)) * Math.PI);
                target = Math.Clamp((0.46 + 0.28 * wave1 + 0.18 * wave2 + 0.16 * wave3) * env, 0.08, 1.0);
            }
            else
            {
                target = 0.06 + 0.04 * Math.Sin(nowSec * 1.8 + i * 0.5);
            }

            _vizLevels[i] += (target - _vizLevels[i]) * 0.26;
            if (_vizLevels[i] >= _vizPeaks[i])
            {
                _vizPeaks[i] = _vizLevels[i];
            }
            else
            {
                _vizPeaks[i] = Math.Max(_vizLevels[i], _vizPeaks[i] - 0.014);
            }

            double h = Math.Max(2.5, maxH * _vizLevels[i]);
            double x = startX + i * (barW + gap);
            double y = baseY - h;

            System.Windows.Media.Color barColor = rgbMode
                ? HsvToColor((hueBase + i * 14.0) % 360.0, 0.85, 1.0, 0xCC)
                : LerpColor(theme.Accent1, theme.Accent3, i / (double)(VizBarCount - 1), 0xB8);

            var brush = new SolidColorBrush(barColor);
            dc.DrawRoundedRectangle(brush, null, new Rect(x, y, barW, h), 1.5, 1.5);

            // 峰值保持小圆帽
            double peakY = baseY - Math.Max(3.0, maxH * _vizPeaks[i]) - 2.5;
            var peakColor = rgbMode
                ? HsvToColor((hueBase + i * 14.0 + 40.0) % 360.0, 0.9, 1.0, 0xE6)
                : WithAlpha(theme.ActiveChar, 0xC8);
            dc.DrawRoundedRectangle(new SolidColorBrush(peakColor), null, new Rect(x, peakY, barW, 1.8), 0.9, 0.9);
        }
    }

    public static System.Windows.Media.Color HsvToColor(double h, double s, double v, byte alpha = 255)
    {
        h = ((h % 360) + 360) % 360;
        double c = v * s;
        double x = c * (1 - Math.Abs((h / 60.0) % 2 - 1));
        double m = v - c;
        double r = 0, g = 0, b = 0;
        if (h < 60) { r = c; g = x; }
        else if (h < 120) { r = x; g = c; }
        else if (h < 180) { g = c; b = x; }
        else if (h < 240) { g = x; b = c; }
        else if (h < 300) { r = x; b = c; }
        else { r = c; b = x; }
        return System.Windows.Media.Color.FromArgb(
            alpha,
            (byte)Math.Round((r + m) * 255),
            (byte)Math.Round((g + m) * 255),
            (byte)Math.Round((b + m) * 255));
    }

    private static System.Windows.Media.Color LerpColor(System.Windows.Media.Color a, System.Windows.Media.Color b, double t, byte alpha)
    {
        t = Math.Clamp(t, 0, 1);
        return System.Windows.Media.Color.FromArgb(
            alpha,
            (byte)Math.Round(a.R + (b.R - a.R) * t),
            (byte)Math.Round(a.G + (b.G - a.G) * t),
            (byte)Math.Round(a.B + (b.B - a.B) * t));
    }

    private static void DrawSubtleGrid(DrawingContext dc, double width, double height)
    {
        var scanPen = new System.Windows.Media.Pen(new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x09, 0xFF, 0xFF, 0xFF)), 1.0);
        for (double y = 4; y < height; y += 6)
        {
            dc.DrawLine(scanPen, new System.Windows.Point(0, y), new System.Windows.Point(width, y));
        }
    }

    private double DrawVinylChrome(DrawingContext dc, CodeTheme theme, bool rgbMode, double width, double height)
    {
        var now = DateTime.UtcNow;
        double dt = Math.Clamp((now - _lastVinylTick).TotalSeconds, 0, 0.1);
        _lastVinylTick = now;
        if (_isPlayingVisual)
        {
            _vinylAngle = (_vinylAngle + dt * 58.0) % 360.0;
        }

        double hue = (now.Ticks / 10_000_000.0 * 90.0) % 360.0;
        var accentA = rgbMode ? HsvToColor(hue, 0.9, 1.0, 0xFF) : theme.Accent1;
        var accentB = rgbMode ? HsvToColor((hue + 140) % 360.0, 0.9, 1.0, 0xFF) : theme.Accent3;

        double r = Math.Clamp(height * 0.40, 22, 42);
        double cx = r + 18;
        double cy = height * 0.5;

        // 外发光环
        dc.DrawEllipse(null, new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(accentA, 0x55)), 2.0), new System.Windows.Point(cx, cy), r + 3.5, r + 3.5);

        // 旋转唱片本体
        dc.PushTransform(new RotateTransform(_vinylAngle, cx, cy));
        dc.DrawEllipse(new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x14, 0x15, 0x1B)),
            new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(accentA, 0x66)), 1.2),
            new System.Windows.Point(cx, cy), r, r);

        // 唱片同心纹路
        var groovePen = new System.Windows.Media.Pen(new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)), 0.8);
        dc.DrawEllipse(null, groovePen, new System.Windows.Point(cx, cy), r * 0.82, r * 0.82);
        dc.DrawEllipse(null, groovePen, new System.Windows.Point(cx, cy), r * 0.66, r * 0.66);

        // 旋转高光扇区（让人一眼看出唱片在转动）
        var sheenPen = new System.Windows.Media.Pen(new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), 2.2)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        dc.DrawLine(sheenPen, new System.Windows.Point(cx + r * 0.42, cy - r * 0.25), new System.Windows.Point(cx + r * 0.78, cy - r * 0.45));
        dc.DrawLine(sheenPen, new System.Windows.Point(cx - r * 0.42, cy + r * 0.25), new System.Windows.Point(cx - r * 0.78, cy + r * 0.45));

        // 中心彩色贴标 + 转轴小孔
        var labelGrad = new LinearGradientBrush(accentA, accentB, 45);
        dc.DrawEllipse(labelGrad, null, new System.Windows.Point(cx, cy), r * 0.36, r * 0.36);
        dc.DrawEllipse(new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x0F, 0x10, 0x16)), null, new System.Windows.Point(cx, cy), r * 0.11, r * 0.11);
        // 小白点方便观察旋转速度
        dc.DrawEllipse(System.Windows.Media.Brushes.White, null, new System.Windows.Point(cx + r * 0.22, cy), 1.8, 1.8);
        dc.Pop();

        // 唱片外圈进度弧
        if (CurrentLineProgress > 0.01)
        {
            DrawArc(dc, cx, cy, r + 3.5, CurrentLineProgress, accentB, 2.2);
        }

        return cx + r + 14;
    }

    private void DrawIslandChrome(DrawingContext dc, CodeTheme theme, bool rgbMode, double width, double height, out double leftReserve, out double rightReserve)
    {
        double nowSec = DateTime.UtcNow.Ticks / 10_000_000.0;
        double hue = (nowSec * 90.0) % 360.0;
        var accent = rgbMode ? HsvToColor(hue, 0.9, 1.0, 0xFF) : theme.Accent1;
        var accent2 = rgbMode ? HsvToColor((hue + 140) % 360.0, 0.9, 1.0, 0xFF) : theme.Accent3;

        // 左侧 4 根迷你律动条
        double lx = 22;
        double cy = height * 0.5;
        for (int i = 0; i < 4; i++)
        {
            double wave = _isPlayingVisual
                ? 0.35 + 0.65 * Math.Abs(Math.Sin(nowSec * (5.5 + i * 1.1) + i * 0.9))
                : 0.28;
            double bh = Math.Max(4, 24 * wave);
            var b = new SolidColorBrush(i % 2 == 0 ? accent : accent2);
            dc.DrawRoundedRectangle(b, null, new Rect(lx + i * 6.5, cy - bh * 0.5, 3.6, bh), 1.8, 1.8);
        }

        // 右侧迷你环形进度条
        double r = 13;
        double rx = width - 30;
        dc.DrawEllipse(null, new System.Windows.Media.Pen(new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)), 2.2),
            new System.Windows.Point(rx, cy), r, r);
        DrawArc(dc, rx, cy, r, Math.Max(0.03, CurrentLineProgress), accent2, 2.4);
        dc.DrawEllipse(new SolidColorBrush(accent), null, new System.Windows.Point(rx, cy), 3.0, 3.0);

        leftReserve = 52;
        rightReserve = 52;
    }

    private void DrawCyberHudChrome(DrawingContext dc, CodeTheme theme, bool rgbMode, double width, double height)
    {
        double nowSec = DateTime.UtcNow.Ticks / 10_000_000.0;
        double hue = (nowSec * 90.0) % 360.0;
        var c1 = rgbMode ? HsvToColor(hue, 0.9, 1.0, 0xEE) : WithAlpha(theme.Accent1, 0xDD);
        var c2 = rgbMode ? HsvToColor((hue + 150) % 360.0, 0.9, 1.0, 0xEE) : WithAlpha(theme.Accent3, 0xCC);
        var p1 = new System.Windows.Media.Pen(new SolidColorBrush(c1), 2.2);
        var p2 = new System.Windows.Media.Pen(new SolidColorBrush(c2), 1.5);

        double m = 6;
        double L = 18;
        // 四个机甲 L 型瞄准角框
        dc.DrawLine(p1, new System.Windows.Point(m, m + L), new System.Windows.Point(m, m));
        dc.DrawLine(p1, new System.Windows.Point(m, m), new System.Windows.Point(m + L, m));

        dc.DrawLine(p1, new System.Windows.Point(width - m - L, m), new System.Windows.Point(width - m, m));
        dc.DrawLine(p1, new System.Windows.Point(width - m, m), new System.Windows.Point(width - m, m + L));

        dc.DrawLine(p2, new System.Windows.Point(m, height - m - L), new System.Windows.Point(m, height - m));
        dc.DrawLine(p2, new System.Windows.Point(m, height - m), new System.Windows.Point(m + L, height - m));

        dc.DrawLine(p2, new System.Windows.Point(width - m - L, height - m), new System.Windows.Point(width - m, height - m));
        dc.DrawLine(p2, new System.Windows.Point(width - m, height - m), new System.Windows.Point(width - m, height - m - L));

        // 顶部细刻度线 + 扫描亮点
        var tickPen = new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(c1, 0x44)), 1.0);
        for (double x = m + 30; x < width - m - 30; x += 22)
        {
            double th = ((int)((x - m) / 22) % 4 == 0) ? 5.5 : 3.0;
            dc.DrawLine(tickPen, new System.Windows.Point(x, m + 1), new System.Windows.Point(x, m + 1 + th));
        }

        // 底部 HUD 进度细条
        double barW = width - m * 2 - 44;
        double barX = m + 22;
        double barY = height - m - 2;
        dc.DrawLine(new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(c1, 0x33)), 1.6),
            new System.Windows.Point(barX, barY), new System.Windows.Point(barX + barW, barY));
        dc.DrawLine(new System.Windows.Media.Pen(new SolidColorBrush(c2), 2.4),
            new System.Windows.Point(barX, barY), new System.Windows.Point(barX + barW * Math.Clamp(CurrentLineProgress, 0, 1), barY));
    }

    private void DrawMinimalProgress(DrawingContext dc, CodeTheme theme, bool rgbMode, double width, double height)
    {
        double hue = (DateTime.UtcNow.Ticks / 10_000_000.0 * 90.0) % 360.0;
        var c1 = rgbMode ? HsvToColor(hue, 0.9, 1.0, 0xEE) : WithAlpha(theme.Accent1, 0xDD);
        var c2 = rgbMode ? HsvToColor((hue + 140) % 360.0, 0.9, 1.0, 0xEE) : WithAlpha(theme.Accent3, 0xEE);

        double barW = Math.Min(360, width * 0.45);
        double x0 = (width - barW) * 0.5;
        double y = height - 8;
        dc.DrawRoundedRectangle(new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), null, new Rect(x0, y, barW, 2.2), 1.1, 1.1);
        double fillW = barW * Math.Clamp(CurrentLineProgress, 0, 1);
        if (fillW > 1)
        {
            dc.DrawRoundedRectangle(new LinearGradientBrush(c1, c2, 0), null, new Rect(x0, y, fillW, 2.2), 1.1, 1.1);
        }
    }

    private static void DrawArc(DrawingContext dc, double cx, double cy, double r, double progress, System.Windows.Media.Color color, double thickness)
    {
        double angle = Math.Clamp(progress, 0.001, 0.999) * 360.0;
        double startRad = -Math.PI / 2.0;
        double endRad = startRad + angle * Math.PI / 180.0;
        var startPt = new System.Windows.Point(cx + r * Math.Cos(startRad), cy + r * Math.Sin(startRad));
        var endPt = new System.Windows.Point(cx + r * Math.Cos(endRad), cy + r * Math.Sin(endRad));
        bool isLarge = angle > 180.0;

        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(startPt, false, false);
            ctx.ArcTo(endPt, new System.Windows.Size(r, r), 0, isLarge, SweepDirection.Clockwise, true, false);
        }
        var pen = new System.Windows.Media.Pen(new SolidColorBrush(color), thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        dc.DrawGeometry(null, pen, geom);
    }

    private void DrawCodePair(
        DrawingContext dc,
        LyricsConfig cfg,
        CodeTheme theme,
        string layout,
        double dpi,
        double width,
        double height,
        double gutterWidth,
        string primaryText,
        string secondaryText,
        int lineNo,
        float opacity,
        double offsetY,
        bool allowKaraoke,
        bool forceCursorAtEnd,
        bool isGlitchFrame = false)
    {
        if (opacity <= 0.01f) return;

        bool isCodeVisual = layout == UiLayouts.Card && theme.IsCodeStyle;
        double padX = Math.Max(10, cfg.PaddingX * 0.55);
        double contentX = gutterWidth + padX;
        double usableWidth = Math.Max(60, width - padX * 2);

        string monoFont = "JetBrains Mono, Cascadia Mono, Consolas, Microsoft YaHei UI";
        string primaryFont = isCodeVisual
            ? (string.IsNullOrWhiteSpace(cfg.FontFamily) || cfg.FontFamily == "Microsoft YaHei UI"
                ? monoFont
                : $"{cfg.FontFamily}, JetBrains Mono, Consolas, Microsoft YaHei UI")
            : (string.IsNullOrWhiteSpace(cfg.FontFamily) ? "Microsoft YaHei UI" : cfg.FontFamily);

        int pSize = Math.Clamp(cfg.SizePrimary, 12, 48);
        int sSize = Math.Clamp(cfg.SizeSecondary, 11, 34);
        // 避免副行过小导致留白过多
        if (sSize < pSize * 0.62)
        {
            sSize = Math.Max(sSize, (int)Math.Round(pSize * 0.66));
        }

        int textAlign = (isCodeVisual || layout == UiLayouts.Vinyl) ? 0 : 2;

        // 主行提示符（仅代码卡片风格）
        string promptStr = isCodeVisual ? theme.Prompt : "";
        double promptW = 0;
        FormattedText? ftPrompt = null;
        if (!string.IsNullOrEmpty(promptStr))
        {
            var promptBrush = new SolidColorBrush(WithAlpha(theme.Accent1, (byte)(235 * opacity)));
            ftPrompt = BuildFormattedText(promptStr, monoFont, pSize, 700, 0, false, false, 0, 80, dpi, promptBrush);
            promptW = ftPrompt.WidthIncludingTrailingWhitespace;
        }
        double lyricWidth = Math.Max(40, usableWidth - promptW);

        var ftMainMeasure = BuildFormattedText(
            primaryText, primaryFont, pSize, cfg.WeightPrimary, cfg.SlopePrimary,
            cfg.UnderlinePrimary, cfg.StrikethroughPrimary, textAlign, lyricWidth, dpi,
            new SolidColorBrush(WithAlpha(theme.ActiveChar, (byte)(255 * opacity))));

        // 副歌词（代码风加 "// " 斜体，非代码风纯净居中）
        bool hasSecondary = !string.IsNullOrWhiteSpace(secondaryText);
        string commentText = hasSecondary
            ? (isCodeVisual ? $"// {secondaryText.Trim()}" : secondaryText.Trim())
            : "";
        var commentBrush = new SolidColorBrush(WithAlpha(theme.Comment, (byte)(210 * opacity)));
        string secondaryFont = isCodeVisual ? monoFont : primaryFont;
        int secondarySlope = isCodeVisual ? 2 : cfg.SlopeSecondary;
        var ftComment = hasSecondary
            ? BuildFormattedText(commentText, secondaryFont, sSize, 400, secondarySlope, cfg.UnderlineSecondary, cfg.StrikethroughSecondary, textAlign, usableWidth, dpi, commentBrush)
            : null;

        // 3D 景深三行歌词：当开启 three_line_mode 且高度足够、有上一句时绘制退后虚化的上一句
        bool drawThreeLine = cfg.ThreeLineMode && !string.IsNullOrWhiteSpace(_prevContextLine) && height >= 82;
        FormattedText? ftPrev = null;
        if (drawThreeLine)
        {
            int prevSize = Math.Max(10, (int)Math.Round(pSize * 0.56));
            var prevBrush = new SolidColorBrush(WithAlpha(theme.DimText, (byte)(120 * opacity)));
            ftPrev = BuildFormattedText(
                _prevContextLine, primaryFont, prevSize, 400, 0, false, false, textAlign, usableWidth, dpi, prevBrush);
        }

        double spacing = ftComment != null ? Math.Max(2, cfg.LineSpacing) : 0;
        double prevGap = ftPrev != null ? 2 : 0;
        double totalH = (ftPrev != null ? ftPrev.Height + prevGap : 0) + ftMainMeasure.Height + (ftComment != null ? spacing + ftComment.Height : 0);
        double prevY = Math.Max(4, (height - totalH) / 2.0) + offsetY;
        double topY = prevY + (ftPrev != null ? ftPrev.Height + prevGap : 0);
        double commentY = topY + ftMainMeasure.Height + spacing;

        if (ftPrev != null)
        {
            dc.DrawText(ftPrev, new System.Windows.Point(contentX, prevY));
        }

        // 左侧行号 Gutter（仅代码卡片风格）
        if (isCodeVisual)
        {
            var activeNumBrush = new SolidColorBrush(WithAlpha(theme.Accent1, (byte)(220 * opacity)));
            var ftLineNo1 = BuildFormattedText($"{lineNo:00}", monoFont, Math.Max(10, pSize - 8), 600, 0, false, false, 1, gutterWidth - 10, dpi, activeNumBrush);
            dc.DrawText(ftLineNo1, new System.Windows.Point(0, topY + (ftMainMeasure.Height - ftLineNo1.Height) * 0.5));

            if (ftComment != null)
            {
                var dimNumBrush = new SolidColorBrush(WithAlpha(theme.Gutter, (byte)(170 * opacity)));
                var ftLineNo2 = BuildFormattedText($"{((lineNo % 999) + 1):00}", monoFont, Math.Max(9, sSize - 3), 400, 0, false, false, 1, gutterWidth - 10, dpi, dimNumBrush);
                dc.DrawText(ftLineNo2, new System.Windows.Point(0, commentY + (ftComment.Height - ftLineNo2.Height) * 0.5));
            }

            if (cfg.ShowBackground)
            {
                var lineHighlightBrush = new SolidColorBrush(WithAlpha(theme.Accent1, (byte)(22 * opacity)));
                dc.DrawRoundedRectangle(lineHighlightBrush, null, new Rect(gutterWidth + 4, topY - 2, width - 12, ftMainMeasure.Height + 4), 4, 4);
            }
        }

        // 计算实际文字起始 X（非代码风居中需要对齐实际行宽）
        double actualLineW = Math.Min(lyricWidth, ftMainMeasure.WidthIncludingTrailingWhitespace);
        double textStartX = (isCodeVisual || layout == UiLayouts.Vinyl)
            ? (contentX + promptW)
            : (contentX + (lyricWidth - actualLineW) * 0.5);

        if (ftPrompt != null)
        {
            dc.DrawText(ftPrompt, new System.Windows.Point(contentX, topY));
        }

        var textOrigin = new System.Windows.Point(textStartX, topY);
        var fullOrigin = new System.Windows.Point((isCodeVisual || layout == UiLayouts.Vinyl) ? (contentX + promptW) : contentX, topY);

        bool hasActive = allowKaraoke &&
            cfg.KaraokeEffect > 0 &&
            (cfg.KaraokeStyleId ?? KaraokeStyles.Bounce) != KaraokeStyles.None &&
            _activeOffset >= 0 &&
            _activeLength > 0 &&
            _activeOffset + _activeLength <= primaryText.Length;

        if (!hasActive)
        {
            DrawTextWithGradient(dc, theme, primaryText, primaryFont, pSize, cfg, lyricWidth, dpi, fullOrigin, textAlign, opacity, isGlitchFrame);
            if (forceCursorAtEnd && isCodeVisual)
            {
                DrawCursor(dc, theme, textStartX + actualLineW + 2, topY, ftMainMeasure.Height, opacity, alwaysBright: true);
            }
        }
        else
        {
            DrawCyberKaraokeLine(dc, cfg, theme, dpi, primaryText, primaryFont, pSize, lyricWidth, textOrigin, fullOrigin, textAlign, opacity);
        }

        if (ftComment != null)
        {
            var shadowBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb((byte)(110 * opacity), 0, 0, 0));
            var ftCommentShadow = BuildFormattedText(commentText, secondaryFont, sSize, 400, secondarySlope, false, false, textAlign, usableWidth, dpi, shadowBrush);
            dc.DrawText(ftCommentShadow, new System.Windows.Point(contentX, commentY + 1));
            dc.DrawText(ftComment, new System.Windows.Point(contentX, commentY));
        }
    }

    private void DrawTextWithGradient(
        DrawingContext dc,
        CodeTheme theme,
        string text,
        string fontFamily,
        int fontSize,
        LyricsConfig cfg,
        double maxWidth,
        double dpi,
        System.Windows.Point origin,
        int textAlign,
        float opacity,
        bool isGlitchFrame)
    {
        if (cfg.TextShadow)
        {
            var shadowBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb((byte)(155 * opacity), 0, 0, 0));
            var ftShadow = BuildFormattedText(text, fontFamily, fontSize, cfg.WeightPrimary, cfg.SlopePrimary, cfg.UnderlinePrimary, cfg.StrikethroughPrimary, textAlign, maxWidth, dpi, shadowBrush);
            dc.DrawText(ftShadow, new System.Windows.Point(origin.X, origin.Y + 1.5));
        }

        System.Windows.Media.Brush brush;
        if (isGlitchFrame)
        {
            brush = new LinearGradientBrush(
                WithAlpha(theme.Accent3, (byte)(245 * opacity)),
                WithAlpha(theme.Accent1, (byte)(220 * opacity)),
                0);
        }
        else
        {
            brush = new LinearGradientBrush(
                WithAlpha(theme.ActiveChar, (byte)(255 * opacity)),
                WithAlpha(theme.Accent1, (byte)(255 * opacity)),
                0);
        }

        var ft = BuildFormattedText(text, fontFamily, fontSize, cfg.WeightPrimary, cfg.SlopePrimary, cfg.UnderlinePrimary, cfg.StrikethroughPrimary, textAlign, maxWidth, dpi, brush);
        dc.DrawText(ft, origin);
    }

    private void DrawCyberKaraokeLine(
        DrawingContext dc,
        LyricsConfig cfg,
        CodeTheme theme,
        double dpi,
        string text,
        string fontFamily,
        int fontSize,
        double maxWidth,
        System.Windows.Point textOrigin,
        System.Windows.Point fullOrigin,
        int textAlign,
        float opacity)
    {
        var shadowBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb((byte)(150 * opacity), 0, 0, 0));
        var dimBrush = new SolidColorBrush(WithAlpha(theme.DimText, (byte)(185 * opacity)));

        var ftShadow = BuildFormattedText(text, fontFamily, fontSize, cfg.WeightPrimary, cfg.SlopePrimary, cfg.UnderlinePrimary, cfg.StrikethroughPrimary, textAlign, maxWidth, dpi, shadowBrush);
        var ftDim = BuildFormattedText(text, fontFamily, fontSize, cfg.WeightPrimary, cfg.SlopePrimary, cfg.UnderlinePrimary, cfg.StrikethroughPrimary, textAlign, maxWidth, dpi, dimBrush);

        string style = cfg.KaraokeStyleId ?? KaraokeStyles.Bounce;

        // 1. 准备渐变画刷（已唱部分）
        double lineHeight = ftDim.Height;
        var neonGrad = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = new System.Windows.Point(textOrigin.X, fullOrigin.Y),
            EndPoint = new System.Windows.Point(textOrigin.X + Math.Max(40, maxWidth * 0.8), fullOrigin.Y),
        };
        neonGrad.GradientStops.Add(new GradientStop(WithAlpha(theme.Accent1, (byte)(255 * opacity)), 0.0));
        neonGrad.GradientStops.Add(new GradientStop(WithAlpha(theme.Accent2, (byte)(255 * opacity)), 0.55));
        neonGrad.GradientStops.Add(new GradientStop(WithAlpha(theme.Accent3, (byte)(255 * opacity)), 1.0));

        // 2. 波浪律动模式（Wave）：整句逐字形成柔和起伏波浪
        if (style == KaraokeStyles.Wave)
        {
            double x = textOrigin.X;
            double activeCenter = _activeOffset + Math.Max(1, _activeLength) * Math.Clamp(_activeProgress / 1000.0, 0.0, 1.0);
            for (int i = 0; i < text.Length; i++)
            {
                string ch = text[i].ToString();
                double cw = MeasureWidth(ch, fontFamily, fontSize, cfg.WeightPrimary, cfg.SlopePrimary, dpi);
                double dist = i - activeCenter;
                double wave = Math.Exp(-(dist * dist) / 2.2);
                double wLiftY = -8.5 * wave;
                double wScale = 1.0 + 0.14 * wave;
                bool isPlayed = i < _activeOffset + _activeLength;
                var chBrush = isPlayed
                    ? (wave > 0.35 ? (System.Windows.Media.Brush)new SolidColorBrush(WithAlpha(theme.ActiveChar, (byte)(255 * opacity))) : neonGrad)
                    : dimBrush;

                var ftCh = BuildFormattedText(ch, fontFamily, fontSize,
                    wave > 0.4 ? Math.Min(800, cfg.WeightPrimary + 150) : cfg.WeightPrimary,
                    cfg.SlopePrimary, false, false, 0, Math.Max(20, cw + 20), dpi, chBrush);
                double cx = x + cw * 0.5;
                double cy = fullOrigin.Y + lineHeight * 0.5 + wLiftY;
                dc.PushTransform(new ScaleTransform(wScale, wScale, cx, cy));
                dc.DrawText(ftCh, new System.Windows.Point(x, fullOrigin.Y + wLiftY));
                dc.Pop();
                x += cw;
            }
            if (theme.IsCodeStyle)
            {
                double pW = _activeOffset > 0 ? MeasureWidth(text.Substring(0, _activeOffset), fontFamily, fontSize, cfg.WeightPrimary, cfg.SlopePrimary, dpi) : 0;
                double aW = MeasureWidth(text.Substring(_activeOffset, _activeLength), fontFamily, fontSize, cfg.WeightPrimary, cfg.SlopePrimary, dpi);
                DrawCursor(dc, theme, textOrigin.X + pW + aW * Math.Clamp(_activeProgress / 1000.0, 0.0, 1.0) + 2, fullOrigin.Y, lineHeight, opacity, alwaysBright: false);
            }
            return;
        }

        // 其他模式：先画暗色底字
        if (cfg.TextShadow)
        {
            dc.DrawText(ftShadow, new System.Windows.Point(fullOrigin.X, fullOrigin.Y + 1.5));
        }
        dc.DrawText(ftDim, fullOrigin);

        string prefixStr = text.Substring(0, _activeOffset);
        string activeStr = text.Substring(_activeOffset, _activeLength);

        double prefixW = prefixStr.Length > 0 ? MeasureWidth(prefixStr, fontFamily, fontSize, cfg.WeightPrimary, cfg.SlopePrimary, dpi) : 0;
        double activeW = MeasureWidth(activeStr, fontFamily, fontSize, cfg.WeightPrimary, cfg.SlopePrimary, dpi);

        double charX = textOrigin.X + prefixW;
        double progress = Math.Clamp(_activeProgress / 1000.0, 0.0, 1.0);
        double boundaryX = charX + activeW * progress;

        // 已唱部分裁剪高亮（bounce/float/pulse 模式隐藏当前字本身以免重影）
        double clipEnd = (style == KaraokeStyles.Sweep) ? boundaryX : charX;
        if (clipEnd > textOrigin.X)
        {
            var playedRect = new Rect(textOrigin.X - 2, fullOrigin.Y - 4, Math.Max(0, clipEnd - textOrigin.X + 2), lineHeight + 8);
            var ftPlayed = BuildFormattedText(text, fontFamily, fontSize, cfg.WeightPrimary, cfg.SlopePrimary, cfg.UnderlinePrimary, cfg.StrikethroughPrimary, textAlign, maxWidth, dpi, neonGrad);
            dc.PushClip(new RectangleGeometry(playedRect));
            var glowBrush = new SolidColorBrush(WithAlpha(theme.Accent1, (byte)(52 * opacity)));
            var ftGlow = BuildFormattedText(text, fontFamily, fontSize, cfg.WeightPrimary, cfg.SlopePrimary, false, false, textAlign, maxWidth, dpi, glowBrush);
            dc.DrawText(ftGlow, new System.Windows.Point(fullOrigin.X - 0.8, fullOrigin.Y));
            dc.DrawText(ftGlow, new System.Windows.Point(fullOrigin.X + 0.8, fullOrigin.Y));
            dc.DrawText(ftPlayed, fullOrigin);
            dc.Pop();
        }

        // 当前字动态效果
        double bounceSin = Math.Sin(progress * Math.PI);
        double liftY = 0;
        double scale = 1.0;
        if (style == KaraokeStyles.Bounce)
        {
            liftY = -9.0 * bounceSin;
            scale = 1.0 + 0.20 * bounceSin;
        }
        else if (style == KaraokeStyles.Float)
        {
            liftY = -4.5 * bounceSin;
            scale = 1.0 + 0.08 * bounceSin;
        }
        else if (style == KaraokeStyles.Pulse)
        {
            liftY = 0;
            scale = 1.0 + 0.26 * bounceSin;
        }
        else // Sweep
        {
            liftY = -1.5 * bounceSin;
            scale = 1.0 + 0.06 * bounceSin;
        }

        var activeBrush = new SolidColorBrush(WithAlpha(theme.ActiveChar, (byte)(255 * opacity)));
        var ftActive = BuildFormattedText(activeStr, fontFamily, fontSize, Math.Min(800, cfg.WeightPrimary + 150), cfg.SlopePrimary, false, false, 0, Math.Max(20, activeW + 24), dpi, activeBrush);

        double acx = charX + activeW * 0.5;
        double acy = fullOrigin.Y + lineHeight * 0.5 + liftY;
        dc.PushTransform(new ScaleTransform(scale, scale, acx, acy));
        if (style is KaraokeStyles.Bounce or KaraokeStyles.Pulse)
        {
            var haloBrush = new SolidColorBrush(WithAlpha(theme.Accent1, (byte)(95 * opacity * bounceSin)));
            var ftHalo = BuildFormattedText(activeStr, fontFamily, fontSize, Math.Min(800, cfg.WeightPrimary + 150), cfg.SlopePrimary, false, false, 0, Math.Max(20, activeW + 24), dpi, haloBrush);
            dc.DrawText(ftHalo, new System.Windows.Point(charX - 1.2, fullOrigin.Y + liftY));
            dc.DrawText(ftHalo, new System.Windows.Point(charX + 1.2, fullOrigin.Y + liftY));
        }
        dc.DrawText(ftActive, new System.Windows.Point(charX, fullOrigin.Y + liftY));
        dc.Pop();

        // 跳跃模式下在当前字下方画一颗小发光圆点
        if (style == KaraokeStyles.Bounce && activeStr.Trim().Length > 0)
        {
            var dotBrush = new SolidColorBrush(WithAlpha(theme.Accent3, (byte)(230 * opacity * bounceSin)));
            dc.DrawEllipse(dotBrush, null, new System.Windows.Point(charX + activeW * 0.5, fullOrigin.Y + lineHeight + 1.5), 2.8, 2.8);
        }

        if (theme.IsCodeStyle)
        {
            DrawCursor(dc, theme, boundaryX + 2, fullOrigin.Y, lineHeight, opacity, alwaysBright: false);
        }
    }

    private static void DrawCursor(DrawingContext dc, CodeTheme theme, double x, double topY, double lineHeight, float opacity, bool alwaysBright)
    {
        double alphaFactor = alwaysBright ? 0.95 : (0.52 + 0.45 * ((Math.Sin(DateTime.UtcNow.Ticks / 1_600_000.0) + 1.0) * 0.5));
        byte cursorAlpha = (byte)(255 * alphaFactor * opacity);
        var cursorBrush = new SolidColorBrush(WithAlpha(theme.CursorColor, cursorAlpha));
        double cursorH = Math.Max(10, lineHeight * 0.78);
        double cursorY = topY + (lineHeight - cursorH) * 0.5;
        dc.DrawRoundedRectangle(cursorBrush, null, new Rect(x, cursorY, 3.0, cursorH), 1.2, 1.2);
    }

    private static System.Windows.Media.Color WithAlpha(System.Windows.Media.Color c, byte alpha)
        => System.Windows.Media.Color.FromArgb(alpha, c.R, c.G, c.B);

    private static double MeasureWidth(string text, string fontFamily, int fontSize, int weight, int slope, double dpi)
    {
        var ft = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            CreateTypeface(fontFamily, weight, slope),
            Math.Max(1, fontSize),
            System.Windows.Media.Brushes.White,
            dpi);
        return ft.WidthIncludingTrailingWhitespace;
    }

    private static Typeface CreateTypeface(string familyName, int weight, int slope)
    {
        System.Windows.Media.FontFamily family;
        try
        {
            family = new System.Windows.Media.FontFamily(familyName);
        }
        catch
        {
            family = new System.Windows.Media.FontFamily("Consolas, Microsoft YaHei UI");
        }
        return new Typeface(
            family,
            LyricsConfig.ToFontStyle(slope),
            LyricsConfig.ToFontWeight(weight),
            FontStretches.Normal);
    }

    private static FormattedText BuildFormattedText(
        string text,
        string fontFamily,
        int fontSize,
        int weight,
        int slope,
        bool underline,
        bool strikethrough,
        int align,
        double maxTextWidth,
        double dpi,
        System.Windows.Media.Brush brush)
    {
        var ft = new FormattedText(
            string.IsNullOrEmpty(text) ? " " : text,
            CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            CreateTypeface(fontFamily, weight, slope),
            Math.Max(1, fontSize),
            brush,
            dpi)
        {
            MaxTextWidth = Math.Max(1, maxTextWidth),
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
            TextAlignment = LyricsConfig.ToTextAlignment(align),
        };

        var decorations = new TextDecorationCollection();
        if (underline)
        {
            foreach (var d in TextDecorations.Underline) decorations.Add(d);
        }
        if (strikethrough)
        {
            foreach (var d in TextDecorations.Strikethrough) decorations.Add(d);
        }
        if (decorations.Count > 0)
        {
            ft.SetTextDecorations(decorations);
        }
        return ft;
    }
}
