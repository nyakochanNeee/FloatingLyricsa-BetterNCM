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
    private string _curPrimary = "FloatingLyrics.start()";
    private string _curSecondary = "waiting for NetEase Cloud Music stream...";

    private int _lineNumber = 1;
    private int _activeOffset = -1;
    private int _activeLength = 0;
    private int _activeProgress = 0;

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

    public void SetLyrics(string primary, string secondary, int activeOffset, int activeLength, int activeProgress, double? lineProgressOverride = null, int? lineNumberOverride = null)
    {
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
        var theme = CodeTheme.GetById(cfg.CodeThemeId);
        string intro = cfg.IntroEffectId ?? IntroEffects.Scramble;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        double gutterWidth = theme.IsCodeStyle ? 42 : 0;
        if (cfg.ShowBackground)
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
                dc, cfg, theme, dpi, width, height, gutterWidth,
                _prevPrimary, _prevSecondary, Math.Max(1, _lineNumber - 1),
                (float)(1.0 - eased), -SlideDistance * eased,
                allowKaraoke: false, forceCursorAtEnd: false);

            DrawCodePair(
                dc, cfg, theme, dpi, width, height, gutterWidth,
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
                    dc, cfg, theme, dpi, width, height, gutterWidth,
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
                    dc, cfg, theme, dpi, width, height, gutterWidth,
                    typedP, typedS, _lineNumber,
                    1f, 0,
                    allowKaraoke: false, forceCursorAtEnd: true);
                return;
            }
        }

        _lineAnimating = false;
        DrawCodePair(
            dc, cfg, theme, dpi, width, height, gutterWidth,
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

    private static void DrawSubtleGrid(DrawingContext dc, double width, double height)
    {
        var scanPen = new System.Windows.Media.Pen(new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x09, 0xFF, 0xFF, 0xFF)), 1.0);
        for (double y = 4; y < height; y += 6)
        {
            dc.DrawLine(scanPen, new System.Windows.Point(0, y), new System.Windows.Point(width, y));
        }
    }

    private void DrawCodePair(
        DrawingContext dc,
        LyricsConfig cfg,
        CodeTheme theme,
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

        double padX = Math.Max(16, cfg.PaddingX * 0.75);
        double contentX = theme.IsCodeStyle ? (gutterWidth + padX) : padX;
        double usableWidth = Math.Max(60, width - contentX - padX);

        string monoFont = "JetBrains Mono, Cascadia Mono, Consolas, Microsoft YaHei UI";
        string primaryFont = theme.IsCodeStyle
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

        int textAlign = theme.IsCodeStyle ? 0 : 2; // 代码风左对齐，非代码风居中

        // 主行提示符（仅代码风格）
        string promptStr = theme.IsCodeStyle ? theme.Prompt : "";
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
            ? (theme.IsCodeStyle ? $"// {secondaryText.Trim()}" : secondaryText.Trim())
            : "";
        var commentBrush = new SolidColorBrush(WithAlpha(theme.Comment, (byte)(210 * opacity)));
        string secondaryFont = theme.IsCodeStyle ? monoFont : primaryFont;
        int secondarySlope = theme.IsCodeStyle ? 2 : cfg.SlopeSecondary;
        var ftComment = hasSecondary
            ? BuildFormattedText(commentText, secondaryFont, sSize, 400, secondarySlope, cfg.UnderlineSecondary, cfg.StrikethroughSecondary, textAlign, usableWidth, dpi, commentBrush)
            : null;

        double spacing = ftComment != null ? Math.Max(2, cfg.LineSpacing) : 0;
        double totalH = ftMainMeasure.Height + (ftComment != null ? spacing + ftComment.Height : 0);
        double topY = Math.Max(6, (height - totalH) / 2.0) + offsetY;
        double commentY = topY + ftMainMeasure.Height + spacing;

        // 左侧行号 Gutter（仅代码风格）
        if (theme.IsCodeStyle)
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
                dc.DrawRoundedRectangle(lineHighlightBrush, null, new Rect(gutterWidth + 4, topY - 2, width - gutterWidth - 12, ftMainMeasure.Height + 4), 4, 4);
            }
        }

        // 计算实际文字起始 X（非代码风居中需要对齐实际行宽）
        double actualLineW = Math.Min(lyricWidth, ftMainMeasure.WidthIncludingTrailingWhitespace);
        double textStartX = theme.IsCodeStyle
            ? (contentX + promptW)
            : (contentX + (lyricWidth - actualLineW) * 0.5);

        if (ftPrompt != null)
        {
            dc.DrawText(ftPrompt, new System.Windows.Point(contentX, topY));
        }

        var textOrigin = new System.Windows.Point(textStartX, topY);
        var fullOrigin = new System.Windows.Point(theme.IsCodeStyle ? (contentX + promptW) : contentX, topY);

        bool hasActive = allowKaraoke &&
            cfg.KaraokeEffect > 0 &&
            (cfg.KaraokeStyleId ?? KaraokeStyles.Bounce) != KaraokeStyles.None &&
            _activeOffset >= 0 &&
            _activeLength > 0 &&
            _activeOffset + _activeLength <= primaryText.Length;

        if (!hasActive)
        {
            DrawTextWithGradient(dc, theme, primaryText, primaryFont, pSize, cfg, lyricWidth, dpi, fullOrigin, textAlign, opacity, isGlitchFrame);
            if (forceCursorAtEnd && theme.IsCodeStyle)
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
