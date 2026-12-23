using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace FloatingLyrics;

public partial class MainWindow : Window
{
    private readonly ConfigStore _configStore = new();
    private readonly LyricsCanvas _canvas;
    private readonly TimelineEngine _timeline = new();
    private readonly LocalServer _server = new();

    private WinForms.NotifyIcon? _trayIcon;
    private WinForms.ToolStripMenuItem? _menuLock;
    private WinForms.ToolStripMenuItem? _menuTopmost;
    private WinForms.ToolStripMenuItem? _menuBg;
    private WinForms.ToolStripMenuItem? _menuDemo;
    private WinForms.ToolStripMenuItem? _menuVisible;
    private readonly Dictionary<string, WinForms.ToolStripMenuItem> _themeMenus = new();
    private readonly Dictionary<string, WinForms.ToolStripMenuItem> _fxMenus = new();
    private readonly Dictionary<string, WinForms.ToolStripMenuItem> _kfxMenus = new();

    private IntPtr _hwnd = IntPtr.Zero;
    private bool _isHovered = false;
    private bool _hasReceivedLyrics = false;
    private bool _demoActive = false;
    private DateTime _lastConnectedUtc = DateTime.MinValue;
    private DateTime _lastBadgeResetUtc = DateTime.MinValue;
    private bool _renderingHooked = false;

    // 演示模式定时器
    private DispatcherTimer? _demoTimer;
    private int _demoLineIndex = 0;
    private int _demoTick = 0;
    private static readonly (string P, string S)[] DemoLines =
    {
        ("const lyrics = await stream.next()", "本地 60fps 时间轴引擎 · 网易云最小化不卡顿"),
        ("你是我今生最美丽的相遇", "支持乱码解密 / 打字机 / 滑入淡出特效"),
        ("git commit -m \"feel the rhythm\"", "右键托盘或点击 [theme] / [fx] 自由切换风格"),
    };

    public MainWindow()
    {
        InitializeComponent();
        _canvas = new LyricsCanvas(_configStore);
        LyricsHost.Content = _canvas;

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closing += OnClosing;
        LocationChanged += OnWindowBoundsChanged;
        SizeChanged += OnWindowBoundsChanged;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        NativeMethods.SetToolWindow(_hwnd);
        ApplyWindowStateFromConfig();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ApplyBoundsFromConfig();
        SetupTrayIcon();
        SetupServer();
        UpdateHoverChrome();
        HookRenderLoop();
    }

    private void HookRenderLoop()
    {
        if (!_renderingHooked)
        {
            _renderingHooked = true;
            CompositionTarget.Rendering += OnRenderTick;
        }
    }

    private void UnhookRenderLoop()
    {
        if (_renderingHooked)
        {
            _renderingHooked = false;
            CompositionTarget.Rendering -= OnRenderTick;
        }
    }

    private void OnRenderTick(object? sender, EventArgs e)
    {
        // 如果本地时间轴已加载（方案 B），全程 60fps 由本地 Stopwatch 驱动，不受网易云后台节流影响
        if (!_demoActive && _timeline.HasTimeline)
        {
            var frame = _timeline.Sample();
            if (frame.HasData)
            {
                _canvas.SetLyrics(
                    frame.Primary,
                    frame.Secondary,
                    frame.ActiveOffset,
                    frame.ActiveLength,
                    frame.ActiveProgress,
                    frame.LineProgress,
                    frame.LineIndex);

                if (DateTime.UtcNow > _lastBadgeResetUtc)
                {
                    var theme = CodeTheme.GetById(_configStore.Snapshot().CodeThemeId);
                    if (frame.IsPlaying)
                        SetLiveBadge("STREAMING", theme.Accent3);
                    else
                        SetLiveBadge("PAUSED", System.Windows.Media.Color.FromRgb(0xFF, 0xBD, 0x2E));
                }
                UpdateProgressBar();
                return;
            }
        }

        // 即使没有时间轴，如果处于行出场动画或演示模式，也保持顺畅刷新
        if (_canvas.IsAnimating)
        {
            _canvas.InvalidateVisual();
        }
    }

    private void SetupServer()
    {
        _server.TimelineReceived += payload =>
        {
            _hasReceivedLyrics = true;
            _lastConnectedUtc = DateTime.UtcNow;
            _timeline.SetTimeline(payload);
            Dispatcher.BeginInvoke(() =>
            {
                StopDemoMode();
                var theme = CodeTheme.GetById(_configStore.Snapshot().CodeThemeId);
                SetLiveBadge("STREAMING", theme.Accent3);
            }, DispatcherPriority.Render);
        };

        _server.PlaybackReceived += payload =>
        {
            _lastConnectedUtc = DateTime.UtcNow;
            _timeline.SyncPlayback(payload);
        };

        _server.LyricsReceived += payload =>
        {
            _hasReceivedLyrics = true;
            _lastConnectedUtc = DateTime.UtcNow;
            // 若已启用本地时间轴，仅当尚未有时间轴数据时才走旧逐句通道
            if (_timeline.HasTimeline) return;

            Dispatcher.BeginInvoke(() =>
            {
                StopDemoMode();
                var theme = CodeTheme.GetById(_configStore.Snapshot().CodeThemeId);
                SetLiveBadge("LEGACY", theme.Accent1);
                _canvas.SetLyrics(
                    payload.Primary ?? "",
                    payload.Secondary ?? "",
                    payload.ActiveOffset,
                    payload.ActiveLength,
                    payload.ActiveProgress);
                UpdateProgressBar();
            }, DispatcherPriority.Render);
        };

        _server.ConfigReceived += map =>
        {
            _lastConnectedUtc = DateTime.UtcNow;
            bool windowChanged = false;
            foreach (var kv in map)
            {
                if (_configStore.ApplyKeyValue(kv.Key, kv.Value, out bool wc) && wc)
                {
                    windowChanged = true;
                }
            }
            Dispatcher.BeginInvoke(() =>
            {
                if (windowChanged)
                {
                    ApplyWindowStateFromConfig();
                    UpdateTrayCheckStates();
                }
                _canvas.RefreshStyle();
            });
        };

        _server.WindowCommandReceived += action =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                switch (action.ToLowerInvariant())
                {
                    case "show":
                        Show();
                        UpdateTrayCheckStates();
                        break;
                    case "hide":
                        Hide();
                        UpdateTrayCheckStates();
                        break;
                    case "toggle":
                        if (IsVisible) Hide(); else Show();
                        UpdateTrayCheckStates();
                        break;
                    case "lock":
                        SetLocked(true);
                        break;
                    case "unlock":
                        SetLocked(false);
                        break;
                    case "toggle_lock":
                        SetLocked(!_configStore.Snapshot().Locked);
                        break;
                    case "reset_position":
                        ResetPositionToDefault();
                        break;
                    case "quit":
                        ExitApplication();
                        break;
                }
            });
        };

        _server.StatusRequested += () =>
        {
            var cfg = _configStore.Snapshot();
            return new
            {
                ok = true,
                app = "FloatingLyrics",
                version = "0.2.0",
                locked = cfg.Locked,
                visible = IsVisible,
                hasLyrics = _hasReceivedLyrics,
                hasTimeline = _timeline.HasTimeline,
                theme = cfg.CodeThemeId,
                introEffect = cfg.IntroEffectId,
                lastConnectedUtc = _lastConnectedUtc == DateTime.MinValue ? null : _lastConnectedUtc.ToString("O"),
            };
        };

        _server.Start();
    }

    private void SetupTrayIcon()
    {
        var menu = new WinForms.ContextMenuStrip();

        _menuVisible = new WinForms.ToolStripMenuItem("显示悬浮窗", null, (_, _) =>
        {
            if (IsVisible) Hide(); else Show();
            UpdateTrayCheckStates();
        });
        _menuLock = new WinForms.ToolStripMenuItem("锁定（鼠标穿透）", null, (_, _) =>
        {
            SetLocked(!_configStore.Snapshot().Locked);
        });

        var themeRoot = new WinForms.ToolStripMenuItem("代码主题");
        foreach (var t in CodeTheme.All)
        {
            string id = t.Id;
            var item = new WinForms.ToolStripMenuItem(t.DisplayName, null, (_, _) =>
            {
                SetTheme(id);
            });
            _themeMenus[id] = item;
            themeRoot.DropDownItems.Add(item);
        }

        var fxRoot = new WinForms.ToolStripMenuItem("出场特效");
        foreach (var fx in IntroEffects.All)
        {
            string id = fx.Id;
            var item = new WinForms.ToolStripMenuItem(fx.DisplayName, null, (_, _) =>
            {
                SetIntroEffect(id);
            });
            _fxMenus[id] = item;
            fxRoot.DropDownItems.Add(item);
        }

        var kfxRoot = new WinForms.ToolStripMenuItem("高亮模式（跳跃/波浪等）");
        foreach (var kfx in KaraokeStyles.All)
        {
            string id = kfx.Id;
            var item = new WinForms.ToolStripMenuItem(kfx.DisplayName, null, (_, _) =>
            {
                SetKaraokeStyle(id);
            });
            _kfxMenus[id] = item;
            kfxRoot.DropDownItems.Add(item);
        }

        _menuTopmost = new WinForms.ToolStripMenuItem("置顶显示", null, (_, _) =>
        {
            bool next = !_configStore.Snapshot().AlwaysOnTop;
            _configStore.Update(c => c.AlwaysOnTop = next);
            ApplyWindowStateFromConfig();
            UpdateTrayCheckStates();
        });
        _menuBg = new WinForms.ToolStripMenuItem("显示背景", null, (_, _) =>
        {
            ToggleBackground();
        });
        _menuDemo = new WinForms.ToolStripMenuItem("演示歌词模式", null, (_, _) =>
        {
            ToggleDemoMode();
        });

        var menuReset = new WinForms.ToolStripMenuItem("重置位置（底部居中）", null, (_, _) =>
        {
            ResetPositionToDefault();
        });
        var menuExit = new WinForms.ToolStripMenuItem("退出 FloatingLyrics", null, (_, _) =>
        {
            ExitApplication();
        });

        menu.Items.Add(_menuVisible);
        menu.Items.Add(_menuLock);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(themeRoot);
        menu.Items.Add(fxRoot);
        menu.Items.Add(kfxRoot);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(_menuTopmost);
        menu.Items.Add(_menuBg);
        menu.Items.Add(_menuDemo);
        menu.Items.Add(menuReset);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(menuExit);

        _trayIcon = new WinForms.NotifyIcon
        {
            Icon = CreateTrayIcon(),
            Text = "FloatingLyrics 代码悬浮歌词\n双击锁定/解锁鼠标穿透",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _trayIcon.DoubleClick += (_, _) =>
        {
            Dispatcher.BeginInvoke(() => SetLocked(!_configStore.Snapshot().Locked));
        };

        UpdateTrayCheckStates();
    }

    private static Icon CreateTrayIcon()
    {
        var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(System.Drawing.Color.Transparent);
            using var bgBrush = new SolidBrush(System.Drawing.Color.FromArgb(240, 16, 18, 27));
            g.FillEllipse(bgBrush, 1, 1, 30, 30);
            using var pen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(255, 92, 225, 230), 2f);
            g.DrawEllipse(pen, 2, 2, 28, 28);
            using var font = new Font("Consolas", 13, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
            using var textBrush = new SolidBrush(System.Drawing.Color.FromArgb(255, 124, 255, 178));
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("❯_", font, textBrush, new RectangleF(0, 1, 32, 30), sf);
        }
        return System.Drawing.Icon.FromHandle(bmp.GetHicon());
    }

    private void UpdateTrayCheckStates()
    {
        var cfg = _configStore.Snapshot();
        if (_menuVisible != null) _menuVisible.Checked = IsVisible;
        if (_menuLock != null) _menuLock.Checked = cfg.Locked;
        if (_menuTopmost != null) _menuTopmost.Checked = cfg.AlwaysOnTop;
        if (_menuBg != null) _menuBg.Checked = cfg.ShowBackground;
        if (_menuDemo != null) _menuDemo.Checked = _demoActive;
        foreach (var kv in _themeMenus)
        {
            kv.Value.Checked = string.Equals(kv.Key, cfg.CodeThemeId, StringComparison.OrdinalIgnoreCase);
        }
        foreach (var kv in _fxMenus)
        {
            kv.Value.Checked = string.Equals(kv.Key, cfg.IntroEffectId, StringComparison.OrdinalIgnoreCase);
        }
        foreach (var kv in _kfxMenus)
        {
            kv.Value.Checked = string.Equals(kv.Key, cfg.KaraokeStyleId, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void SetTheme(string themeId)
    {
        var theme = CodeTheme.GetById(themeId);
        _configStore.Update(c => c.CodeThemeId = theme.Id);
        ApplyBackgroundFromConfig();
        ShowTempBadge($"THEME: {theme.DisplayName.ToUpperInvariant()}", theme.Accent1);
        _canvas.RefreshStyle();
        UpdateTrayCheckStates();
    }

    private void SetIntroEffect(string fxId)
    {
        _configStore.Update(c => c.IntroEffectId = fxId);
        var theme = CodeTheme.GetById(_configStore.Snapshot().CodeThemeId);
        ShowTempBadge($"FX: {fxId.ToUpperInvariant()}", theme.Accent2);
        _canvas.ReplayIntroEffect();
        UpdateTrayCheckStates();
    }

    private void SetKaraokeStyle(string styleId)
    {
        _configStore.Update(c => c.KaraokeStyleId = styleId);
        var theme = CodeTheme.GetById(_configStore.Snapshot().CodeThemeId);
        ShowTempBadge($"KFX: {styleId.ToUpperInvariant()}", theme.Accent3);
        _canvas.RefreshStyle();
        UpdateTrayCheckStates();
    }

    private void ShowTempBadge(string text, System.Windows.Media.Color color)
    {
        SetLiveBadge(text, color);
        _lastBadgeResetUtc = DateTime.UtcNow.AddSeconds(1.8);
    }

    private void SetLiveBadge(string text, System.Windows.Media.Color color)
    {
        LiveText.Text = text;
        var brush = new SolidColorBrush(color);
        LiveText.Foreground = brush;
        LiveDot.Fill = brush;
    }

    private void UpdateProgressBar()
    {
        double hostW = RootBorder.ActualWidth > 0 ? RootBorder.ActualWidth : Width - 8;
        ProgressBarFill.Width = Math.Clamp(hostW * _canvas.CurrentLineProgress, 0, Math.Max(0, hostW));
    }

    private void ApplyBoundsFromConfig()
    {
        var cfg = _configStore.Snapshot();
        Width = Math.Clamp(cfg.WindowWidth, MinWidth, 2400);
        Height = Math.Clamp(cfg.WindowHeight, MinHeight, 400);

        var workArea = SystemParameters.WorkArea;
        if (cfg.WindowX < -10000 || cfg.WindowY < -10000 || (cfg.WindowX < 0 && cfg.WindowY < 0))
        {
            Left = workArea.Left + (workArea.Width - Width) / 2.0;
            Top = workArea.Bottom - Height - 48;
        }
        else
        {
            Left = Math.Clamp(cfg.WindowX, workArea.Left - Width + 80, workArea.Right - 80);
            Top = Math.Clamp(cfg.WindowY, workArea.Top - 20, workArea.Bottom - 40);
        }

        ApplyBackgroundFromConfig();
    }

    private void ResetPositionToDefault()
    {
        var workArea = SystemParameters.WorkArea;
        Width = 820;
        Height = 128;
        Left = workArea.Left + (workArea.Width - Width) / 2.0;
        Top = workArea.Bottom - Height - 48;
        _configStore.Update(c =>
        {
            c.WindowX = Left;
            c.WindowY = Top;
            c.WindowWidth = Width;
            c.WindowHeight = Height;
        });
        Show();
        UpdateTrayCheckStates();
    }

    private void ApplyWindowStateFromConfig()
    {
        var cfg = _configStore.Snapshot();
        Topmost = cfg.AlwaysOnTop;
        if (_hwnd != IntPtr.Zero)
        {
            NativeMethods.SetTopmost(_hwnd, cfg.AlwaysOnTop);
            NativeMethods.SetClickThrough(_hwnd, cfg.Locked);
        }
        ApplyBackgroundFromConfig();
        UpdateHoverChrome();
    }

    private void ApplyBackgroundFromConfig()
    {
        var cfg = _configStore.Snapshot();
        var theme = CodeTheme.GetById(cfg.CodeThemeId);

        TabLabel.Text = theme.TabName;
        BtnTheme.Foreground = new SolidColorBrush(theme.Accent1);
        BtnFx.Foreground = new SolidColorBrush(theme.Accent2);
        BtnKfx.Foreground = new SolidColorBrush(theme.Accent3);

        var barGrad = new LinearGradientBrush
        {
            StartPoint = new System.Windows.Point(0, 0),
            EndPoint = new System.Windows.Point(1, 0),
        };
        barGrad.GradientStops.Add(new GradientStop(theme.Accent1, 0.0));
        barGrad.GradientStops.Add(new GradientStop(theme.Accent2, 0.55));
        barGrad.GradientStops.Add(new GradientStop(theme.Accent3, 1.0));
        ProgressBarFill.Background = barGrad;

        RootBorder.CornerRadius = new CornerRadius(cfg.BgRadius > 0 ? Math.Min(18, cfg.BgRadius) : 12);
        bool showCard = cfg.ShowBackground || (_isHovered && !cfg.Locked);
        if (showCard)
        {
            var bg = cfg.ShowBackground
                ? theme.BgCard
                : System.Windows.Media.Color.FromArgb(0xB0, theme.BgCard.R, theme.BgCard.G, theme.BgCard.B);
            RootBorder.Background = new SolidColorBrush(bg);
            TopBar.Background = new SolidColorBrush(theme.BgTopBar);

            var borderGrad = new LinearGradientBrush
            {
                StartPoint = new System.Windows.Point(0, 0),
                EndPoint = new System.Windows.Point(1, 1),
            };
            byte a1 = (byte)(_isHovered && !cfg.Locked ? 0xCC : 0x70);
            borderGrad.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(a1, theme.Accent1.R, theme.Accent1.G, theme.Accent1.B), 0.0));
            borderGrad.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0x48, theme.Accent2.R, theme.Accent2.G, theme.Accent2.B), 0.5));
            borderGrad.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0x6E, theme.Accent3.R, theme.Accent3.G, theme.Accent3.B), 1.0));
            RootBorder.BorderBrush = borderGrad;
            TopBar.Visibility = Visibility.Visible;
            TopBarRow.Height = new GridLength(24);
        }
        else
        {
            RootBorder.Background = System.Windows.Media.Brushes.Transparent;
            RootBorder.BorderBrush = System.Windows.Media.Brushes.Transparent;
            TopBar.Visibility = Visibility.Collapsed;
            TopBarRow.Height = new GridLength(0);
        }
    }

    private void SetLocked(bool locked)
    {
        _configStore.Update(c => c.Locked = locked);
        if (locked) _isHovered = false;
        ApplyWindowStateFromConfig();
        UpdateTrayCheckStates();
    }

    private void ToggleBackground()
    {
        _configStore.Update(c => c.ShowBackground = !c.ShowBackground);
        ApplyBackgroundFromConfig();
        UpdateTrayCheckStates();
    }

    private void ToggleDemoMode()
    {
        if (_demoActive) StopDemoMode();
        else StartDemoMode();
        UpdateTrayCheckStates();
    }

    private void StartDemoMode()
    {
        _demoActive = true;
        _demoLineIndex = 0;
        _demoTick = 0;
        _demoTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(75) };
        _demoTimer.Tick -= DemoTimer_Tick;
        _demoTimer.Tick += DemoTimer_Tick;
        _demoTimer.Start();
        DemoTimer_Tick(null, EventArgs.Empty);
    }

    private void StopDemoMode()
    {
        _demoActive = false;
        _demoTimer?.Stop();
    }

    private void DemoTimer_Tick(object? sender, EventArgs e)
    {
        var (p, s) = DemoLines[_demoLineIndex];
        int charCount = Math.Max(1, p.Length);
        int ticksPerChar = 3;
        int totalTicks = charCount * ticksPerChar + 14;

        int offset = Math.Min(charCount - 1, _demoTick / ticksPerChar);
        int progress = (_demoTick / ticksPerChar >= charCount)
            ? 1000
            : (int)((_demoTick % ticksPerChar) / (double)ticksPerChar * 1000);

        _canvas.SetLyrics(p, s, offset, 1, progress, lineNumberOverride: _demoLineIndex);
        if (DateTime.UtcNow > _lastBadgeResetUtc)
            SetLiveBadge("DEMO", System.Windows.Media.Color.FromRgb(0xFF, 0xBD, 0x2E));
        UpdateProgressBar();

        _demoTick++;
        if (_demoTick >= totalTicks)
        {
            _demoTick = 0;
            _demoLineIndex = (_demoLineIndex + 1) % DemoLines.Length;
        }
    }

    private void UpdateHoverChrome()
    {
        bool showChrome = _isHovered && !_configStore.Snapshot().Locked;
        if (showChrome)
        {
            HoverToolbar.Visibility = Visibility.Visible;
            ResizeThumb.Visibility = Visibility.Visible;
            HoverToolbar.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(120)));
            ResizeThumb.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(120)));
        }
        else
        {
            var fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(120));
            fade.Completed += (_, _) =>
            {
                if (!_isHovered || _configStore.Snapshot().Locked)
                {
                    HoverToolbar.Visibility = Visibility.Collapsed;
                    ResizeThumb.Visibility = Visibility.Collapsed;
                }
            };
            HoverToolbar.BeginAnimation(OpacityProperty, fade);
            ResizeThumb.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(120)));
        }
    }

    private void Window_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_configStore.Snapshot().Locked) return;
        _isHovered = true;
        ApplyBackgroundFromConfig();
        UpdateHoverChrome();
    }

    private void Window_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _isHovered = false;
        ApplyBackgroundFromConfig();
        UpdateHoverChrome();
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_configStore.Snapshot().Locked) return;
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    private void ResizeThumb_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (_configStore.Snapshot().Locked) return;
        Width = Math.Clamp(Width + e.HorizontalChange, MinWidth, 2400);
        Height = Math.Clamp(Height + e.VerticalChange, MinHeight, 400);
    }

    private void OnWindowBoundsChanged(object? sender, EventArgs e)
    {
        if (!IsLoaded) return;
        _configStore.Update(c =>
        {
            c.WindowX = Left;
            c.WindowY = Top;
            c.WindowWidth = Width;
            c.WindowHeight = Height;
        });
    }

    private void BtnTheme_Click(object sender, RoutedEventArgs e)
    {
        var next = CodeTheme.Next(_configStore.Snapshot().CodeThemeId);
        SetTheme(next.Id);
    }

    private void BtnFx_Click(object sender, RoutedEventArgs e)
    {
        var next = IntroEffects.Next(_configStore.Snapshot().IntroEffectId);
        SetIntroEffect(next);
    }

    private void BtnKfx_Click(object sender, RoutedEventArgs e)
    {
        var next = KaraokeStyles.Next(_configStore.Snapshot().KaraokeStyleId);
        SetKaraokeStyle(next);
    }

    private void BtnBg_Click(object sender, RoutedEventArgs e) => ToggleBackground();
    private void BtnDemo_Click(object sender, RoutedEventArgs e) => ToggleDemoMode();
    private void BtnLock_Click(object sender, RoutedEventArgs e) => SetLocked(true);
    private void BtnHide_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        UpdateTrayCheckStates();
    }

    private void ExitApplication()
    {
        UnhookRenderLoop();
        StopDemoMode();
        _server.Dispose();
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
        System.Windows.Application.Current.Shutdown();
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        UnhookRenderLoop();
        _server.Dispose();
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
    }
}
