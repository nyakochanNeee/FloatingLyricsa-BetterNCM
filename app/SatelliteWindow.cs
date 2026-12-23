using System;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FloatingLyrics;

public enum SatelliteKind
{
    VinylPod,  // 左侧：专辑封面 + 歌名 + 歌手
    RadarPod,  // 右侧：整首歌播放进度圆环 + 时长
}

public sealed class SatelliteVisual : FrameworkElement
{
    private static readonly HttpClient CoverHttp = new() { Timeout = TimeSpan.FromSeconds(8) };

    private readonly ConfigStore _configStore;
    private readonly SatelliteKind _kind;

    private string _loadedCoverUrl = "";
    private BitmapImage? _coverImage;
    private double _spinAngle = 0;
    private DateTime _lastTick = DateTime.UtcNow;

    public event Action<System.Windows.Media.Color, System.Windows.Media.Color>? PaletteExtracted;

    public bool IsPlaying { get; set; }
    public double SongProgress { get; set; }
    public double CurrentTimeSec { get; set; }
    public double DurationSec { get; set; }
    public string SongName { get; set; } = "";
    public string Artists { get; set; } = "";
    public int HoverZone { get; set; } = 0; // 0=none, 1=cover, 2=prev, 3=play, 4=next, 5=list

    public Rect CoverRect { get; private set; }
    public Rect PrevRect { get; private set; }
    public Rect PlayRect { get; private set; }
    public Rect NextRect { get; private set; }
    public Rect ListRect { get; private set; }

    public SatelliteVisual(ConfigStore configStore, SatelliteKind kind)
    {
        _configStore = configStore;
        _kind = kind;
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
    }

    public void SetCoverUrl(string? url)
    {
        string next = url ?? "";
        if (next == _loadedCoverUrl) return;
        _loadedCoverUrl = next;
        _coverImage = null;

        if (string.IsNullOrWhiteSpace(next))
        {
            InvalidateVisual();
            return;
        }

        _ = LoadCoverAsync(next);
    }

    private async Task LoadCoverAsync(string url)
    {
        try
        {
            byte[] bytes = await CoverHttp.GetByteArrayAsync(url).ConfigureAwait(false);
            if (bytes.Length == 0) return;

            var bmp = new BitmapImage();
            using (var ms = new MemoryStream(bytes))
            {
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 140;
                bmp.StreamSource = ms;
                bmp.EndInit();
            }
            bmp.Freeze();

            if (_loadedCoverUrl == url)
            {
                var (c1, c2) = ExtractVibrantPalette(bmp);
                _ = Dispatcher.BeginInvoke(() =>
                {
                    _coverImage = bmp;
                    PaletteExtracted?.Invoke(c1, c2);
                    InvalidateVisual();
                });
            }
        }
        catch
        {
            // ignore cover load failures
        }
    }

    private static (System.Windows.Media.Color, System.Windows.Media.Color) ExtractVibrantPalette(BitmapSource src)
    {
        try
        {
            var scaled = new TransformedBitmap(src, new ScaleTransform(24.0 / Math.Max(1, src.PixelWidth), 24.0 / Math.Max(1, src.PixelHeight)));
            var bgra = new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth;
            int h = bgra.PixelHeight;
            int stride = w * 4;
            byte[] pixels = new byte[stride * h];
            bgra.CopyPixels(pixels, stride, 0);

            double sumR = 0, sumG = 0, sumB = 0, weight = 0;
            double bestSat = -1;
            byte br = 0x5C, bg = 0xE1, bb = 0xE6;

            for (int i = 0; i < pixels.Length; i += 4)
            {
                byte b = pixels[i];
                byte g = pixels[i + 1];
                byte r = pixels[i + 2];
                double max = Math.Max(r, Math.Max(g, b)) / 255.0;
                double min = Math.Min(r, Math.Min(g, b)) / 255.0;
                double sat = max > 0.001 ? (max - min) / max : 0;
                double lum = (max + min) * 0.5;
                if (lum < 0.12 || lum > 0.92) continue;

                double pw = 0.2 + sat * 1.8;
                sumR += r * pw;
                sumG += g * pw;
                sumB += b * pw;
                weight += pw;

                if (sat > bestSat && max > 0.35)
                {
                    bestSat = sat;
                    br = r; bg = g; bb = b;
                }
            }

            if (weight > 0.1)
            {
                byte ar = (byte)Math.Clamp(sumR / weight * 1.25 + 35, 70, 255);
                byte ag = (byte)Math.Clamp(sumG / weight * 1.25 + 35, 70, 255);
                byte ab = (byte)Math.Clamp(sumB / weight * 1.25 + 35, 70, 255);
                byte vr = (byte)Math.Clamp(br * 1.15 + 30, 80, 255);
                byte vg = (byte)Math.Clamp(bg * 1.15 + 30, 80, 255);
                byte vb = (byte)Math.Clamp(bb * 1.15 + 30, 80, 255);
                return (System.Windows.Media.Color.FromRgb(ar, ag, ab), System.Windows.Media.Color.FromRgb(vr, vg, vb));
            }
        }
        catch
        {
            // fallback
        }
        return (System.Windows.Media.Color.FromRgb(0x5C, 0xE1, 0xE6), System.Windows.Media.Color.FromRgb(0x7C, 0xFF, 0xB2));
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 2 || h <= 2) return;

        var now = DateTime.UtcNow;
        double dt = Math.Clamp((now - _lastTick).TotalSeconds, 0, 0.1);
        _lastTick = now;

        var cfg = _configStore.Snapshot();
        var theme = CodeTheme.GetEffective(cfg.CodeThemeId, cfg.ChameleonMode);
        double hue = (now.Ticks / 10_000_000.0 * 90.0) % 360.0;

        var c1 = cfg.RgbMode ? LyricsCanvas.HsvToColor(hue, 0.9, 1.0, 0xFF) : theme.Accent1;
        var c2 = cfg.RgbMode ? LyricsCanvas.HsvToColor((hue + 140) % 360.0, 0.9, 1.0, 0xFF) : theme.Accent3;

        if (_kind == SatelliteKind.VinylPod)
        {
            RenderSongInfoPod(dc, theme, c1, c2, w, h, dt);
        }
        else
        {
            RenderProgressPod(dc, theme, c1, c2, w, h);
        }
    }

    private void RenderSongInfoPod(DrawingContext dc, CodeTheme theme, System.Windows.Media.Color c1, System.Windows.Media.Color c2, double w, double h, double dt)
    {
        double m = 3;
        var cardRect = new Rect(m, m, w - m * 2, h - m * 2);
        var bg = System.Windows.Media.Color.FromArgb(0xDC, theme.BgCard.R, theme.BgCard.G, theme.BgCard.B);
        var borderGrad = new LinearGradientBrush(WithAlpha(c1, 0xAA), WithAlpha(c2, 0xAA), 0);
        dc.DrawRoundedRectangle(new SolidColorBrush(bg), new System.Windows.Media.Pen(borderGrad, 1.2), cardRect, 14, 14);

        // 专辑封面区域
        double coverSize = h - 18;
        double coverX = 10;
        double coverY = (h - coverSize) * 0.5;
        var coverRect = new Rect(coverX, coverY, coverSize, coverSize);
        CoverRect = coverRect;

        if (_coverImage != null)
        {
            var clip = new RectangleGeometry(coverRect, 9, 9);
            dc.PushClip(clip);
            dc.DrawImage(_coverImage, coverRect);
            dc.Pop();
            if (HoverZone == 1)
            {
                dc.DrawRoundedRectangle(new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x66, 0x00, 0x00, 0x00)), null, coverRect, 9, 9);
                var hoverDpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                var iconFt = new FormattedText("▾", CultureInfo.CurrentUICulture, System.Windows.FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"), 20, System.Windows.Media.Brushes.White, hoverDpi);
                dc.DrawText(iconFt, new System.Windows.Point(coverX + (coverSize - iconFt.Width) * 0.5, coverY + (coverSize - iconFt.Height) * 0.5));
            }
            dc.DrawRoundedRectangle(null, new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(c1, HoverZone == 1 ? (byte)0xFF : (byte)0x88)), HoverZone == 1 ? 1.8 : 1.0), coverRect, 9, 9);
        }
        else
        {
            // 无封面时显示旋转迷你唱片占位图标
            if (IsPlaying) _spinAngle = (_spinAngle + dt * 54.0) % 360.0;
            double cx = coverX + coverSize * 0.5;
            double cy = coverY + coverSize * 0.5;
            double r = coverSize * 0.46;
            dc.PushTransform(new RotateTransform(_spinAngle, cx, cy));
            dc.DrawEllipse(new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x16, 0x18, 0x20)),
                new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(c1, 0x77)), 1.0),
                new System.Windows.Point(cx, cy), r, r);
            dc.DrawEllipse(new LinearGradientBrush(c1, c2, 45), null, new System.Windows.Point(cx, cy), r * 0.36, r * 0.36);
            dc.DrawEllipse(System.Windows.Media.Brushes.Black, null, new System.Windows.Point(cx, cy), r * 0.12, r * 0.12);
            dc.Pop();
        }

        // 右侧歌名 + 歌手
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double textX = coverX + coverSize + 10;
        double textMaxW = Math.Max(40, w - textX - 12);

        string displayTitle = string.IsNullOrWhiteSpace(SongName) ? "等待播放歌曲" : SongName;
        string displayArtist = string.IsNullOrWhiteSpace(Artists) ? "NetEase Cloud Music" : Artists;

        var titleFt = new FormattedText(
            displayTitle,
            CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            new Typeface(new System.Windows.Media.FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            13.5,
            new SolidColorBrush(WithAlpha(theme.ActiveChar, 0xFA)),
            dpi)
        {
            MaxTextWidth = textMaxW,
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
        };

        var artistFt = new FormattedText(
            displayArtist,
            CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            new Typeface(new System.Windows.Media.FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            11.0,
            new SolidColorBrush(WithAlpha(c1, 0xD8)),
            dpi)
        {
            MaxTextWidth = textMaxW,
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
        };

        double ctrlY = h - 25;
        double totalH = titleFt.Height + 1 + artistFt.Height;
        double ty = Math.Max(9, (ctrlY - totalH) * 0.5 + 1);
        dc.DrawText(titleFt, new System.Windows.Point(textX, ty));
        dc.DrawText(artistFt, new System.Windows.Point(textX, ty + titleFt.Height + 1));

        // 底部迷你控制条：⏮  ⏯  ⏭  ▾ 切歌
        double btnH = 18;
        PrevRect = new Rect(textX - 2, ctrlY, 22, btnH);
        PlayRect = new Rect(textX + 22, ctrlY, 22, btnH);
        NextRect = new Rect(textX + 46, ctrlY, 22, btnH);
        ListRect = new Rect(textX + 72, ctrlY, Math.Max(46, w - (textX + 72) - 10), btnH);

        DrawMiniBtn(dc, PrevRect, "⏮", HoverZone == 2, theme.ActiveChar, c1, dpi);
        DrawMiniBtn(dc, PlayRect, IsPlaying ? "❚❚" : "▶", HoverZone == 3, c2, c1, dpi);
        DrawMiniBtn(dc, NextRect, "⏭", HoverZone == 4, theme.ActiveChar, c1, dpi);
        DrawMiniBtn(dc, ListRect, "▾ 切歌", HoverZone == 5, c1, c2, dpi, fontSize: 9.5);
    }

    private static void DrawMiniBtn(DrawingContext dc, Rect rect, string label, bool hovered, System.Windows.Media.Color fg, System.Windows.Media.Color accent, double dpi, double fontSize = 10.0)
    {
        if (hovered)
        {
            dc.DrawRoundedRectangle(new SolidColorBrush(WithAlpha(accent, 0x38)),
                new System.Windows.Media.Pen(new SolidColorBrush(WithAlpha(accent, 0x88)), 0.8),
                rect, 5, 5);
        }
        var ft = new FormattedText(
            label,
            CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            new Typeface(new System.Windows.Media.FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            fontSize,
            new SolidColorBrush(WithAlpha(fg, hovered ? (byte)0xFF : (byte)0xD8)),
            dpi);
        dc.DrawText(ft, new System.Windows.Point(rect.X + (rect.Width - ft.Width) * 0.5, rect.Y + (rect.Height - ft.Height) * 0.5));
    }

    private void RenderProgressPod(DrawingContext dc, CodeTheme theme, System.Windows.Media.Color c1, System.Windows.Media.Color c2, double w, double h)
    {
        double m = 3;
        var cardRect = new Rect(m, m, w - m * 2, h - m * 2);
        var bg = System.Windows.Media.Color.FromArgb(0xDC, theme.BgCard.R, theme.BgCard.G, theme.BgCard.B);
        var borderGrad = new LinearGradientBrush(WithAlpha(c1, 0xAA), WithAlpha(c2, 0xAA), 0);
        dc.DrawRoundedRectangle(new SolidColorBrush(bg), new System.Windows.Media.Pen(borderGrad, 1.2), cardRect, 14, 14);

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        // 整首歌播放进度圆环（满环 = 歌曲结束）
        double ringCx = 34;
        double ringCy = h * 0.5;
        double ringR = 20;
        dc.DrawEllipse(null,
            new System.Windows.Media.Pen(new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x34, 0xFF, 0xFF, 0xFF)), 3.2),
            new System.Windows.Point(ringCx, ringCy), ringR, ringR);

        double clamped = Math.Clamp(SongProgress, 0.0, 1.0);
        if (clamped >= 0.999)
        {
            dc.DrawEllipse(null, new System.Windows.Media.Pen(new SolidColorBrush(c2), 3.4),
                new System.Windows.Point(ringCx, ringCy), ringR, ringR);
        }
        else if (clamped > 0.002)
        {
            DrawArc(dc, ringCx, ringCy, ringR, clamped, c1, c2, 3.4);
        }

        int pct = (int)Math.Round(clamped * 100);
        var pctText = new FormattedText(
            $"{pct}%",
            CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            new Typeface(new System.Windows.Media.FontFamily("Consolas"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            10.5,
            new SolidColorBrush(WithAlpha(theme.ActiveChar, 0xF5)),
            dpi);
        dc.DrawText(pctText, new System.Windows.Point(ringCx - pctText.Width * 0.5, ringCy - pctText.Height * 0.5));

        // 右侧：当前时间 / 总时长 + 状态
        double tx = 64;
        string curStr = FormatTime(CurrentTimeSec);
        string durStr = DurationSec > 0 ? FormatTime(DurationSec) : "--:--";
        string stateStr = IsPlaying ? "● PLAY" : "❚❚ PAUSE";

        var timeFt = new FormattedText(
            curStr,
            CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            new Typeface(new System.Windows.Media.FontFamily("Consolas"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            13.5,
            new SolidColorBrush(WithAlpha(theme.ActiveChar, 0xFA)),
            dpi);

        var durFt = new FormattedText(
            $"/ {durStr}",
            CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            new Typeface(new System.Windows.Media.FontFamily("Consolas"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            10.0,
            new SolidColorBrush(WithAlpha(theme.Comment, 0xD8)),
            dpi);

        var stFt = new FormattedText(
            stateStr,
            CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            new Typeface(new System.Windows.Media.FontFamily("Consolas"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            9.0,
            new SolidColorBrush(IsPlaying ? c2 : System.Windows.Media.Color.FromRgb(0xFF, 0xBD, 0x2E)),
            dpi);

        double blockH = timeFt.Height + 1 + durFt.Height + 2 + stFt.Height;
        double ty = (h - blockH) * 0.5;
        dc.DrawText(timeFt, new System.Windows.Point(tx, ty));
        dc.DrawText(durFt, new System.Windows.Point(tx, ty + timeFt.Height + 1));
        dc.DrawText(stFt, new System.Windows.Point(tx, ty + timeFt.Height + 1 + durFt.Height + 2));
    }

    private static string FormatTime(double sec)
    {
        if (double.IsNaN(sec) || sec < 0) sec = 0;
        var ts = TimeSpan.FromSeconds(sec);
        return $"{(int)ts.TotalMinutes:00}:{ts.Seconds:00}";
    }

    private static void DrawArc(DrawingContext dc, double cx, double cy, double r, double progress, System.Windows.Media.Color c1, System.Windows.Media.Color c2, double thickness)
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
        var pen = new System.Windows.Media.Pen(new LinearGradientBrush(c1, c2, 90), thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        dc.DrawGeometry(null, pen, geom);
    }

    private static System.Windows.Media.Color WithAlpha(System.Windows.Media.Color c, byte a)
        => System.Windows.Media.Color.FromArgb(a, c.R, c.G, c.B);
}

public sealed class SatelliteWindow : Window
{
    public SatelliteVisual Visual { get; }
    private IntPtr _hwnd = IntPtr.Zero;
    private bool _lastTopmost = true;
    private bool _lastLocked = false;
    private bool _stateApplied = false;

    public event Action? CoverClicked;
    public event Action? PrevClicked;
    public event Action? PlayPauseClicked;
    public event Action? NextClicked;
    public event Action? QueueClicked;

    public SatelliteWindow(ConfigStore configStore, SatelliteKind kind)
    {
        Visual = new SatelliteVisual(configStore, kind);
        Content = Visual;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        Focusable = false;
        ShowActivated = false;

        if (kind == SatelliteKind.VinylPod)
        {
            Width = 236;
            Height = 84;
            Cursor = System.Windows.Input.Cursors.Hand;
            MouseMove += OnPodMouseMove;
            MouseLeave += (_, _) => { Visual.HoverZone = 0; Visual.InvalidateVisual(); };
            MouseLeftButtonDown += OnPodMouseDown;
        }
        else
        {
            Width = 132;
            Height = 72;
        }

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.SetToolWindow(_hwnd);
        };
    }

    private int HitZone(System.Windows.Point pt)
    {
        if (Visual.CoverRect.Contains(pt)) return 1;
        if (Visual.PrevRect.Contains(pt)) return 2;
        if (Visual.PlayRect.Contains(pt)) return 3;
        if (Visual.NextRect.Contains(pt)) return 4;
        if (Visual.ListRect.Contains(pt)) return 5;
        return 0;
    }

    private void OnPodMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        int z = HitZone(e.GetPosition(Visual));
        if (z != Visual.HoverZone)
        {
            Visual.HoverZone = z;
            Visual.InvalidateVisual();
        }
    }

    private void OnPodMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        int z = HitZone(e.GetPosition(Visual));
        switch (z)
        {
            case 1: CoverClicked?.Invoke(); break;
            case 2: PrevClicked?.Invoke(); break;
            case 3: PlayPauseClicked?.Invoke(); break;
            case 4: NextClicked?.Invoke(); break;
            case 5: QueueClicked?.Invoke(); break;
        }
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

    public void UpdateSongInfo(string name, string artists, string coverUrl)
    {
        Visual.SongName = name;
        Visual.Artists = artists;
        Visual.SetCoverUrl(coverUrl);
    }

    public void TickVisual(bool isPlaying, double songProgress, double currentSec, double durationSec)
    {
        Visual.IsPlaying = isPlaying;
        Visual.SongProgress = songProgress;
        Visual.CurrentTimeSec = currentSec;
        Visual.DurationSec = durationSec;
        Visual.InvalidateVisual();
    }
}
