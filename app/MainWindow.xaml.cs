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
    private readonly AudioMeterService _audioMeter = new();

    private WinForms.NotifyIcon? _trayIcon;
    private WinForms.ToolStripMenuItem? _menuLock;
    private WinForms.ToolStripMenuItem? _menuTopmost;
    private WinForms.ToolStripMenuItem? _menuBg;
    private WinForms.ToolStripMenuItem? _menuDemo;
    private WinForms.ToolStripMenuItem? _menuVisible;
    private WinForms.ToolStripMenuItem? _menuViz;
    private WinForms.ToolStripMenuItem? _menuRgb;
    private WinForms.ToolStripMenuItem? _menuHud;
    private WinForms.ToolStripMenuItem? _menuVinylPod;
    private WinForms.ToolStripMenuItem? _menuRadarPod;
    private WinForms.ToolStripMenuItem? _menuCatPod;
    private WinForms.ToolStripMenuItem? _menuParticles;
    private WinForms.ToolStripMenuItem? _menuThreeLine;
    private WinForms.ToolStripMenuItem? _menuAutoCollapse;
    private WinForms.ToolStripMenuItem? _menuRealAudio;
    private WinForms.ToolStripMenuItem? _menuChameleon;
    private WinForms.ToolStripMenuItem? _menuAmbilight;
    private WinForms.ToolStripMenuItem? _menuMouseGlow;
    private WinForms.ToolStripMenuItem? _menuSnow;
    private WinForms.ToolStripMenuItem? _menuRain;
    private WinForms.ToolStripMenuItem? _menuTrail;
    private WinForms.ToolStripMenuItem? _menuBurst;
    private WinForms.ToolStripMenuItem? _menuOrbitLyrics;
    private SatelliteWindow? _vinylPod;
    private SatelliteWindow? _radarPod;
    private PixelCatWindow? _catPod;
    private AmbilightWindow? _ambilight;
    private MouseGlowWindow? _mouseGlow;
    private DesktopFxWindow? _desktopFx;
    private OrbitLyricsWindow? _orbitLyrics;
    private readonly List<(long Id, string Name, string Artists)> _songHistory = new();
    private List<QueueItemDto> _playQueue = new();
    private DateTime _pausedSinceUtc = DateTime.MinValue;
    private bool _isCollapsed = false;
    private double _expandedWidth = 820;
    private readonly Dictionary<string, WinForms.ToolStripMenuItem> _themeMenus = new();
    private readonly Dictionary<string, WinForms.ToolStripMenuItem> _fxMenus = new();
    private readonly Dictionary<string, WinForms.ToolStripMenuItem> _kfxMenus = new();
    private readonly Dictionary<string, WinForms.ToolStripMenuItem> _uiMenus = new();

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
        ("const shud = await stream.next()", "本地 60fps 时间轴引擎 · 网易云最小化不卡顿"),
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
        InitSatellites();
        SetupTrayIcon();
        SetupServer();
        UpdateHoverChrome();
        HookRenderLoop();
    }

    private void InitSatellites()
    {
        _vinylPod = new SatelliteWindow(_configStore, SatelliteKind.VinylPod);
        _radarPod = new SatelliteWindow(_configStore, SatelliteKind.RadarPod);
        _catPod = new PixelCatWindow(_configStore);
        _ambilight = new AmbilightWindow(_configStore);
        _mouseGlow = new MouseGlowWindow(_configStore);
        _desktopFx = new DesktopFxWindow(_configStore);
        _orbitLyrics = new OrbitLyricsWindow(_configStore);
        _vinylPod.CoverClicked += () => OpenQueueMenu(_vinylPod);
        _vinylPod.QueueClicked += () => OpenQueueMenu(_vinylPod);
        _vinylPod.PrevClicked += () => NativeMethods.SendMediaKey(NativeMethods.VK_MEDIA_PREV_TRACK);
        _vinylPod.PlayPauseClicked += () => NativeMethods.SendMediaKey(NativeMethods.VK_MEDIA_PLAY_PAUSE);
        _vinylPod.NextClicked += () => NativeMethods.SendMediaKey(NativeMethods.VK_MEDIA_NEXT_TRACK);
        _vinylPod.Visual.PaletteExtracted += (c1, c2) =>
        {
            CodeTheme.ChameleonAccent1 = c1;
            CodeTheme.ChameleonAccent2 = c2;
            CodeTheme.ChameleonActive = true;
            if (_configStore.Snapshot().ChameleonMode)
            {
                ApplyBackgroundFromConfig();
                _canvas.RefreshStyle();
            }
        };
        SyncSatellitesStateAndPosition();
    }

    private void SyncSatellitesStateAndPosition()
    {
        if (!IsLoaded) return;
        var cfg = _configStore.Snapshot();
        var wa = SystemParameters.WorkArea;
        double bob = Math.Sin(DateTime.UtcNow.Ticks / 10_000_000.0 * 1.8) * 3.0;
        double gap = 10;

        if (_vinylPod != null)
        {
            bool show = IsVisible && cfg.ShowVinylPod;
            if (show)
            {
                double targetLeft = Left - _vinylPod.Width - gap;
                if (targetLeft < wa.Left + 4) targetLeft = Left + Width + gap;
                double targetTop = Top + (Height - _vinylPod.Height) * 0.5 + bob;
                if (Math.Abs(_vinylPod.Left - targetLeft) >= 0.5) _vinylPod.Left = targetLeft;
                if (Math.Abs(_vinylPod.Top - targetTop) >= 0.5) _vinylPod.Top = targetTop;
                if (!_vinylPod.IsVisible) _vinylPod.Show();
                _vinylPod.SyncState(cfg.AlwaysOnTop, cfg.Locked);
            }
            else if (_vinylPod.IsVisible)
            {
                _vinylPod.Hide();
            }
        }

        if (_radarPod != null)
        {
            bool show = IsVisible && cfg.ShowRadarPod;
            if (show)
            {
                double targetLeft = Left + Width + gap;
                if (targetLeft + _radarPod.Width > wa.Right - 4) targetLeft = Left - _radarPod.Width - gap;
                double targetTop = Top + (Height - _radarPod.Height) * 0.5 - bob * 0.7;
                if (Math.Abs(_radarPod.Left - targetLeft) >= 0.5) _radarPod.Left = targetLeft;
                if (Math.Abs(_radarPod.Top - targetTop) >= 0.5) _radarPod.Top = targetTop;
                if (!_radarPod.IsVisible) _radarPod.Show();
                _radarPod.SyncState(cfg.AlwaysOnTop, cfg.Locked);
            }
            else if (_radarPod.IsVisible)
            {
                _radarPod.Hide();
            }
        }

        if (_catPod != null)
        {
            bool show = IsVisible && cfg.ShowCatPod;
            if (show)
            {
                // 放在主窗口右下角，微微探出边框，灵动不遮挡歌词
                double targetLeft = Left + Width - _catPod.Width + 10;
                double targetTop = Top + Height - _catPod.Height + 6;
                if (targetLeft + _catPod.Width > wa.Right) targetLeft = wa.Right - _catPod.Width - 2;
                if (targetTop + _catPod.Height > wa.Bottom) targetTop = wa.Bottom - _catPod.Height - 2;
                if (Math.Abs(_catPod.Left - targetLeft) >= 0.5) _catPod.Left = targetLeft;
                if (Math.Abs(_catPod.Top - targetTop) >= 0.5) _catPod.Top = targetTop;
                if (!_catPod.IsVisible) _catPod.Show();
                _catPod.SyncState(cfg.AlwaysOnTop, cfg.Locked);
            }
            else if (_catPod.IsVisible)
            {
                _catPod.Hide();
            }
        }

        if (_ambilight != null)
        {
            bool showAmb = IsVisible && cfg.ShowAmbilight;
            if (showAmb && !_ambilight.IsVisible) _ambilight.Show();
            else if (!showAmb && _ambilight.IsVisible) _ambilight.Hide();
        }

        if (_mouseGlow != null)
        {
            bool showMg = IsVisible && cfg.ShowMouseGlow;
            if (showMg && !_mouseGlow.IsVisible) _mouseGlow.Show();
            else if (!showMg && _mouseGlow.IsVisible) _mouseGlow.Hide();
        }

        if (_desktopFx != null)
        {
            bool showFx = cfg.FxSnow || cfg.FxRain || cfg.FxMouseTrail || cfg.FxClickBurst;
            if (showFx && !_desktopFx.IsVisible) _desktopFx.Show();
            else if (!showFx && _desktopFx.IsVisible) _desktopFx.Hide();
        }

        if (_orbitLyrics != null)
        {
            bool showOrbit = IsVisible && cfg.ShowOrbitLyrics;
            if (showOrbit && !_orbitLyrics.IsVisible) _orbitLyrics.Show();
            else if (!showOrbit && _orbitLyrics.IsVisible) _orbitLyrics.Hide();
        }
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
        var cfg = _configStore.Snapshot();
        _audioMeter.Sample(cfg.RealAudioFft);
        _canvas.SetAudioMetrics(_audioMeter.SmoothedPeak, _audioMeter.BeatEnergy);

        if (cfg.RgbMode && (cfg.ShowBackground || (_isHovered && !cfg.Locked)))
        {
            ApplyRgbFrameChrome(cfg);
        }

        // 如果本地时间轴已加载（方案 B），全程 60fps 由本地 Stopwatch 驱动，不受网易云后台节流影响
        if (!_demoActive && _timeline.HasTimeline)
        {
            var frame = _timeline.Sample();
            if (frame.HasData)
            {
                UpdateAutoCollapse(cfg, frame.IsPlaying);
                _canvas.SetLyrics(
                    frame.Primary,
                    frame.Secondary,
                    frame.ActiveOffset,
                    frame.ActiveLength,
                    frame.ActiveProgress,
                    frame.LineProgress,
                    frame.LineIndex,
                    frame.IsPlaying,
                    frame.PrevLine);

                if (cfg.ShowHud)
                {
                    HudText.Visibility = Visibility.Visible;
                    int pct = (int)Math.Round(frame.LineProgress * 100);
                    HudText.Text = $"LN {frame.LineIndex + 1:00}  ·  {pct,3}%  ·  60FPS";
                }
                else if (HudText.Visibility != Visibility.Collapsed)
                {
                    HudText.Visibility = Visibility.Collapsed;
                }

                if (DateTime.UtcNow > _lastBadgeResetUtc)
                {
                    var theme = CodeTheme.GetById(cfg.CodeThemeId);
                    if (frame.IsPlaying)
                        SetLiveBadge("STREAMING", theme.Accent3);
                    else
                        SetLiveBadge("PAUSED", System.Windows.Media.Color.FromRgb(0xFF, 0xBD, 0x2E));
                }
                UpdateProgressBar();
                UpdateSatellitesFromFrame(cfg, frame.IsPlaying, frame.SongProgress, frame.CurrentTime, frame.Duration, frame.SongName, frame.Artists, frame.CoverUrl);
                return;
            }
        }

        if (cfg.ShowHud && _demoActive)
        {
            HudText.Visibility = Visibility.Visible;
            HudText.Text = $"DEMO LN {_demoLineIndex + 1:00}/{DemoLines.Length:00}  ·  60FPS";
        }
        else if (!cfg.ShowHud && HudText.Visibility != Visibility.Collapsed)
        {
            HudText.Visibility = Visibility.Collapsed;
        }

        if (_demoActive)
        {
            double dur = 180;
            double cur = (DateTime.UtcNow.Ticks / 10_000_000.0) % dur;
            UpdateSatellitesFromFrame(cfg, true, cur / dur, cur, dur, "FloatingLyrics Demo", "酷炫猫音乐实验室", "");
        }
        else
        {
            UpdateSatellitesFromFrame(cfg, false, 0, 0, 0, "", "", "");
        }

        // 即使没有时间轴，如果开启了频谱条/RGB/黑胶/灵动岛/动画，也保持顺畅刷新
        bool animatedLayout = cfg.UiLayoutId is UiLayouts.Vinyl or UiLayouts.Island;
        if (_canvas.IsAnimating || cfg.ShowVisualizer || cfg.RgbMode || animatedLayout)
        {
            _canvas.InvalidateVisual();
        }
    }

    private void UpdateAutoCollapse(LyricsConfig cfg, bool isPlaying)
    {
        if (!cfg.AutoCollapse || isPlaying || _isHovered)
        {
            if (!isPlaying) _pausedSinceUtc = DateTime.MinValue;
            if (_isCollapsed)
            {
                _isCollapsed = false;
                double cx = Left + Width * 0.5;
                Width = _expandedWidth;
                Left = cx - Width * 0.5;
            }
            return;
        }

        if (_pausedSinceUtc == DateTime.MinValue)
        {
            _pausedSinceUtc = DateTime.UtcNow;
            return;
        }

        if (!_isCollapsed && (DateTime.UtcNow - _pausedSinceUtc).TotalSeconds >= 2.5)
        {
            _expandedWidth = Math.Max(320, Width);
            _isCollapsed = true;
            double cx = Left + Width * 0.5;
            Width = 300;
            Left = cx - Width * 0.5;
        }
    }

    private void UpdateSatellitesFromFrame(LyricsConfig cfg, bool isPlaying, double songProgress, double currentSec, double durationSec, string songName, string artists, string coverUrl)
    {
        if (!string.IsNullOrEmpty(songName) || !string.IsNullOrEmpty(artists))
        {
            _vinylPod?.UpdateSongInfo(songName, artists, coverUrl);
        }
        if (_vinylPod != null && _vinylPod.IsVisible)
        {
            _vinylPod.TickVisual(isPlaying, songProgress, currentSec, durationSec);
        }
        if (_radarPod != null && _radarPod.IsVisible)
        {
            _radarPod.TickVisual(isPlaying, songProgress, currentSec, durationSec);
        }
        if (_catPod != null && _catPod.IsVisible)
        {
            _catPod.TickVisual(isPlaying, _audioMeter.BeatEnergy, _audioMeter.SmoothedPeak);
        }
        if (_ambilight != null && _ambilight.IsVisible)
        {
            _ambilight.TickVisual(isPlaying, _audioMeter.BeatEnergy, _audioMeter.SmoothedPeak);
        }
        if (_mouseGlow != null && _mouseGlow.IsVisible)
        {
            _mouseGlow.TickVisual(isPlaying, _audioMeter.BeatEnergy, _audioMeter.SmoothedPeak);
        }
        if (_desktopFx != null && _desktopFx.IsVisible)
        {
            _desktopFx.TickVisual();
        }
        if (_orbitLyrics != null && _orbitLyrics.IsVisible)
        {
            string orbitText = "";
            string orbitSub = "";
            int oOff = -1, oLen = 0;
            if (!_demoActive && _timeline.HasTimeline)
            {
                var of = _timeline.Sample();
                if (of.HasData) { orbitText = of.Primary; orbitSub = of.Secondary; oOff = of.ActiveOffset; oLen = of.ActiveLength; }
            }
            else if (_demoActive)
            {
                orbitText = DemoLines[_demoLineIndex].P;
                orbitSub = DemoLines[_demoLineIndex].S;
            }
            _orbitLyrics.TickVisual(orbitText, orbitSub, oOff, oLen, isPlaying, _audioMeter.BeatEnergy);
        }
        if ((cfg.ShowVinylPod || cfg.ShowRadarPod || cfg.ShowCatPod) && IsVisible)
        {
            SyncSatellitesStateAndPosition();
        }
    }

    private void ApplyRgbFrameChrome(LyricsConfig cfg)
    {
        double hue = (DateTime.UtcNow.Ticks / 10_000_000.0 * 90.0) % 360.0;
        var c1 = LyricsCanvas.HsvToColor(hue, 0.9, 1.0, (byte)(_isHovered && !cfg.Locked ? 0xDD : 0xAA));
        var c2 = LyricsCanvas.HsvToColor((hue + 110) % 360.0, 0.9, 1.0, 0x99);
        var c3 = LyricsCanvas.HsvToColor((hue + 220) % 360.0, 0.9, 1.0, 0xBB);

        var borderGrad = new LinearGradientBrush
        {
            StartPoint = new System.Windows.Point(0, 0),
            EndPoint = new System.Windows.Point(1, 1),
        };
        borderGrad.GradientStops.Add(new GradientStop(c1, 0.0));
        borderGrad.GradientStops.Add(new GradientStop(c2, 0.5));
        borderGrad.GradientStops.Add(new GradientStop(c3, 1.0));
        RootBorder.BorderBrush = borderGrad;

        var barGrad = new LinearGradientBrush
        {
            StartPoint = new System.Windows.Point(0, 0),
            EndPoint = new System.Windows.Point(1, 0),
        };
        barGrad.GradientStops.Add(new GradientStop(c1, 0.0));
        barGrad.GradientStops.Add(new GradientStop(c2, 0.5));
        barGrad.GradientStops.Add(new GradientStop(c3, 1.0));
        ProgressBarFill.Background = barGrad;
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
                if (payload.SongId > 0 && !string.IsNullOrWhiteSpace(payload.SongName))
                {
                    _songHistory.RemoveAll(s => s.Id == payload.SongId);
                    _songHistory.Insert(0, (payload.SongId, payload.SongName!, payload.Artists ?? ""));
                    if (_songHistory.Count > 15) _songHistory.RemoveAt(_songHistory.Count - 1);
                }
                _catPod?.TriggerHappyJump();
                var theme = CodeTheme.GetById(_configStore.Snapshot().CodeThemeId);
                SetLiveBadge("STREAMING", theme.Accent3);
            }, DispatcherPriority.Render);
        };

        _server.QueueReceived += items =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                _playQueue = items ?? new List<QueueItemDto>();
            });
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
                app = "SHUD",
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

        var uiRoot = new WinForms.ToolStripMenuItem("界面布局 (UI Layout)");
        foreach (var ui in UiLayouts.All)
        {
            string id = ui.Id;
            var item = new WinForms.ToolStripMenuItem(ui.DisplayName, null, (_, _) =>
            {
                SetUiLayout(id);
            });
            _uiMenus[id] = item;
            uiRoot.DropDownItems.Add(item);
        }

        var themeRoot = new WinForms.ToolStripMenuItem("主题样式");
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

        var extrasRoot = new WinForms.ToolStripMenuItem("酷炫小组件（可选）");
        _menuViz = new WinForms.ToolStripMenuItem("律动频谱条 (Visualizer)", null, (_, _) => ToggleVisualizer());
        _menuRgb = new WinForms.ToolStripMenuItem("流光 RGB 边框/灯带", null, (_, _) => ToggleRgbMode());
        _menuHud = new WinForms.ToolStripMenuItem("HUD 遥测指示器", null, (_, _) => ToggleHud());
        _menuVinylPod = new WinForms.ToolStripMenuItem("左侧歌曲信息舱（封面/歌名/歌手）", null, (_, _) => ToggleVinylPod());
        _menuRadarPod = new WinForms.ToolStripMenuItem("右侧播放进度圆环舱", null, (_, _) => ToggleRadarPod());
        _menuCatPod = new WinForms.ToolStripMenuItem("像素律动猫小桌宠 (=^･ω･^=)", null, (_, _) => ToggleConfigBool(c => c.ShowCatPod = !c.ShowCatPod));
        _menuParticles = new WinForms.ToolStripMenuItem("背景星尘粒子特效", null, (_, _) => ToggleConfigBool(c => c.ShowParticles = !c.ShowParticles));
        _menuThreeLine = new WinForms.ToolStripMenuItem("3D 景深三行歌词", null, (_, _) => ToggleConfigBool(c => c.ThreeLineMode = !c.ThreeLineMode));
        _menuAutoCollapse = new WinForms.ToolStripMenuItem("暂停自动收起（灵动岛模式）", null, (_, _) => ToggleConfigBool(c => c.AutoCollapse = !c.AutoCollapse));
        _menuRealAudio = new WinForms.ToolStripMenuItem("真实音频驱动频谱 / 节拍", null, (_, _) => ToggleConfigBool(c => c.RealAudioFft = !c.RealAudioFft));
        _menuChameleon = new WinForms.ToolStripMenuItem("变色龙封面取色 (Chameleon)", null, (_, _) =>
        {
            ToggleConfigBool(c => c.ChameleonMode = !c.ChameleonMode);
            ApplyBackgroundFromConfig();
        });
        _menuAmbilight = new WinForms.ToolStripMenuItem("屏幕四边氛围光 (Ambilight)", null, (_, _) =>
        {
            ToggleConfigBool(c => c.ShowAmbilight = !c.ShowAmbilight);
        });
        _menuMouseGlow = new WinForms.ToolStripMenuItem("鼠标节奏跟随光环 (Cursor Glow)", null, (_, _) =>
        {
            ToggleConfigBool(c => c.ShowMouseGlow = !c.ShowMouseGlow);
        });
        _menuOrbitLyrics = new WinForms.ToolStripMenuItem("鼠标环绕歌词魔法阵 (Orbit Lyrics)", null, (_, _) =>
        {
            ToggleConfigBool(c => c.ShowOrbitLyrics = !c.ShowOrbitLyrics);
        });
        extrasRoot.DropDownItems.Add(_menuViz);
        extrasRoot.DropDownItems.Add(_menuRgb);
        extrasRoot.DropDownItems.Add(_menuHud);
        extrasRoot.DropDownItems.Add(new WinForms.ToolStripSeparator());
        extrasRoot.DropDownItems.Add(_menuVinylPod);
        extrasRoot.DropDownItems.Add(_menuRadarPod);
        extrasRoot.DropDownItems.Add(_menuCatPod);
        extrasRoot.DropDownItems.Add(new WinForms.ToolStripSeparator());
        extrasRoot.DropDownItems.Add(_menuParticles);
        extrasRoot.DropDownItems.Add(_menuThreeLine);
        extrasRoot.DropDownItems.Add(_menuAutoCollapse);
        extrasRoot.DropDownItems.Add(_menuRealAudio);
        extrasRoot.DropDownItems.Add(_menuChameleon);
        extrasRoot.DropDownItems.Add(_menuAmbilight);
        extrasRoot.DropDownItems.Add(_menuMouseGlow);
        extrasRoot.DropDownItems.Add(_menuOrbitLyrics);

        var fxDesktopRoot = new WinForms.ToolStripMenuItem("桌面氛围特效（与歌词无关x）");
        _menuSnow = new WinForms.ToolStripMenuItem("下雪动画 (Snowfall)", null, (_, _) => ToggleConfigBool(c => c.FxSnow = !c.FxSnow));
        _menuRain = new WinForms.ToolStripMenuItem("下雨动画 (Rain)", null, (_, _) => ToggleConfigBool(c => c.FxRain = !c.FxRain));
        _menuTrail = new WinForms.ToolStripMenuItem("鼠标流光拖拽轨迹", null, (_, _) => ToggleConfigBool(c => c.FxMouseTrail = !c.FxMouseTrail));
        _menuBurst = new WinForms.ToolStripMenuItem("鼠标点击波纹星芒", null, (_, _) => ToggleConfigBool(c => c.FxClickBurst = !c.FxClickBurst));
        fxDesktopRoot.DropDownItems.Add(_menuSnow);
        fxDesktopRoot.DropDownItems.Add(_menuRain);
        fxDesktopRoot.DropDownItems.Add(_menuTrail);
        fxDesktopRoot.DropDownItems.Add(_menuBurst);

        var snapRoot = new WinForms.ToolStripMenuItem("一键定位");
        snapRoot.DropDownItems.Add(new WinForms.ToolStripMenuItem("屏幕最上方居中", null, (_, _) => SnapToTopCenter()));
        snapRoot.DropDownItems.Add(new WinForms.ToolStripMenuItem("屏幕最下方居中", null, (_, _) => SnapToBottomCenter()));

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
        var menuExit = new WinForms.ToolStripMenuItem("退出 SHUD", null, (_, _) =>
        {
            ExitApplication();
        });

        menu.Items.Add(_menuVisible);
        menu.Items.Add(_menuLock);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(uiRoot);
        menu.Items.Add(themeRoot);
        menu.Items.Add(fxRoot);
        menu.Items.Add(kfxRoot);
        menu.Items.Add(extrasRoot);
        menu.Items.Add(fxDesktopRoot);
        menu.Items.Add(snapRoot);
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
            Text = "SHUD · 桌面音乐魔法座舱\n双击锁定/解锁鼠标穿透",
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
        if (_menuViz != null) _menuViz.Checked = cfg.ShowVisualizer;
        if (_menuRgb != null) _menuRgb.Checked = cfg.RgbMode;
        if (_menuHud != null) _menuHud.Checked = cfg.ShowHud;
        if (_menuVinylPod != null) _menuVinylPod.Checked = cfg.ShowVinylPod;
        if (_menuRadarPod != null) _menuRadarPod.Checked = cfg.ShowRadarPod;
        if (_menuCatPod != null) _menuCatPod.Checked = cfg.ShowCatPod;
        if (_menuParticles != null) _menuParticles.Checked = cfg.ShowParticles;
        if (_menuThreeLine != null) _menuThreeLine.Checked = cfg.ThreeLineMode;
        if (_menuAutoCollapse != null) _menuAutoCollapse.Checked = cfg.AutoCollapse;
        if (_menuRealAudio != null) _menuRealAudio.Checked = cfg.RealAudioFft;
        if (_menuChameleon != null) _menuChameleon.Checked = cfg.ChameleonMode;
        if (_menuAmbilight != null) _menuAmbilight.Checked = cfg.ShowAmbilight;
        if (_menuMouseGlow != null) _menuMouseGlow.Checked = cfg.ShowMouseGlow;
        if (_menuSnow != null) _menuSnow.Checked = cfg.FxSnow;
        if (_menuRain != null) _menuRain.Checked = cfg.FxRain;
        if (_menuTrail != null) _menuTrail.Checked = cfg.FxMouseTrail;
        if (_menuBurst != null) _menuBurst.Checked = cfg.FxClickBurst;
        if (_menuOrbitLyrics != null) _menuOrbitLyrics.Checked = cfg.ShowOrbitLyrics;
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
        foreach (var kv in _uiMenus)
        {
            kv.Value.Checked = string.Equals(kv.Key, cfg.UiLayoutId, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void SetUiLayout(string layoutId)
    {
        _configStore.Update(c => c.UiLayoutId = layoutId);
        ApplyBackgroundFromConfig();
        var theme = CodeTheme.GetById(_configStore.Snapshot().CodeThemeId);
        ShowTempBadge($"UI: {layoutId.ToUpperInvariant()}", theme.Accent1);
        _canvas.RefreshStyle();
        UpdateTrayCheckStates();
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
        var theme = CodeTheme.GetEffective(cfg.CodeThemeId, cfg.ChameleonMode);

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

        string layout = cfg.UiLayoutId ?? UiLayouts.Card;
        bool isIsland = layout == UiLayouts.Island;
        bool isCyberHud = layout == UiLayouts.CyberHud;
        bool isMinimal = layout == UiLayouts.Minimal;

        double targetRadius = isIsland
            ? Math.Max(28, (ActualHeight - 8) * 0.5)
            : (cfg.BgRadius > 0 ? Math.Min(18, cfg.BgRadius) : 12);
        RootBorder.CornerRadius = new CornerRadius(targetRadius);

        bool hoverOpen = _isHovered && !cfg.Locked;
        bool showCard = (isMinimal || isCyberHud) ? hoverOpen : (cfg.ShowBackground || hoverOpen);
        bool showTopBar = isIsland || isMinimal || isCyberHud ? hoverOpen : showCard;

        if (showCard)
        {
            byte bgAlpha = isCyberHud ? (byte)0xB8 : (isMinimal ? (byte)0x88 : (cfg.ShowBackground ? theme.BgCard.A : (byte)0xB0));
            var bg = System.Windows.Media.Color.FromArgb(bgAlpha, theme.BgCard.R, theme.BgCard.G, theme.BgCard.B);
            RootBorder.Background = new SolidColorBrush(bg);
            TopBar.Background = new SolidColorBrush(theme.BgTopBar);

            if (isMinimal)
            {
                RootBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x44, theme.Accent1.R, theme.Accent1.G, theme.Accent1.B));
            }
            else
            {
                var borderGrad = new LinearGradientBrush
                {
                    StartPoint = new System.Windows.Point(0, 0),
                    EndPoint = new System.Windows.Point(1, 1),
                };
                byte a1 = (byte)(hoverOpen ? 0xCC : 0x70);
                borderGrad.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(a1, theme.Accent1.R, theme.Accent1.G, theme.Accent1.B), 0.0));
                borderGrad.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0x48, theme.Accent2.R, theme.Accent2.G, theme.Accent2.B), 0.5));
                borderGrad.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0x6E, theme.Accent3.R, theme.Accent3.G, theme.Accent3.B), 1.0));
                RootBorder.BorderBrush = borderGrad;
            }
        }
        else
        {
            RootBorder.Background = isCyberHud
                ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x8A, theme.BgCard.R, theme.BgCard.G, theme.BgCard.B))
                : System.Windows.Media.Brushes.Transparent;
            RootBorder.BorderBrush = System.Windows.Media.Brushes.Transparent;
        }

        TopBar.Visibility = showTopBar ? Visibility.Visible : Visibility.Collapsed;
        TopBarRow.Height = showTopBar ? new GridLength(24) : new GridLength(0);
        // 卡片布局外其余布局自带进度弧/刻度条，隐藏底部直条避免重复
        ProgressBarFill.Visibility = (layout == UiLayouts.Card) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetLocked(bool locked)
    {
        _configStore.Update(c => c.Locked = locked);
        if (locked) _isHovered = false;
        ApplyWindowStateFromConfig();
        SyncSatellitesStateAndPosition();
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
        SyncSatellitesStateAndPosition();
    }

    private void BtnPrev_Click(object sender, RoutedEventArgs e)
    {
        NativeMethods.SendMediaKey(NativeMethods.VK_MEDIA_PREV_TRACK);
    }

    private void BtnPlayPause_Click(object sender, RoutedEventArgs e)
    {
        NativeMethods.SendMediaKey(NativeMethods.VK_MEDIA_PLAY_PAUSE);
    }

    private void BtnNext_Click(object sender, RoutedEventArgs e)
    {
        NativeMethods.SendMediaKey(NativeMethods.VK_MEDIA_NEXT_TRACK);
    }

    private void BtnQueue_Click(object sender, RoutedEventArgs e) => OpenQueueMenu(BtnQueue);

    private void OpenQueueMenu(UIElement target)
    {
        var menu = new System.Windows.Controls.ContextMenu
        {
            PlacementTarget = target,
            Placement = PlacementMode.Bottom,
            Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x16, 0x18, 0x22)),
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x5C, 0xE1, 0xE6)),
            Foreground = System.Windows.Media.Brushes.White,
        };

        var prevItem = new System.Windows.Controls.MenuItem { Header = "⏮  上一首" };
        prevItem.Click += (_, _) => NativeMethods.SendMediaKey(NativeMethods.VK_MEDIA_PREV_TRACK);
        menu.Items.Add(prevItem);

        var nextItem = new System.Windows.Controls.MenuItem { Header = "⏭  下一首" };
        nextItem.Click += (_, _) => NativeMethods.SendMediaKey(NativeMethods.VK_MEDIA_NEXT_TRACK);
        menu.Items.Add(nextItem);

        menu.Items.Add(new System.Windows.Controls.Separator());

        if (_playQueue.Count > 0)
        {
            var header = new System.Windows.Controls.MenuItem { Header = $"── 当前播放队列 ({_playQueue.Count}) ──", IsEnabled = false };
            menu.Items.Add(header);
            foreach (var q in _playQueue)
            {
                long targetId = q.Id;
                string label = string.IsNullOrWhiteSpace(q.Artists) ? q.Name : $"{q.Name}  —  {q.Artists}";
                var item = new System.Windows.Controls.MenuItem { Header = $"♪  {label}" };
                item.Click += (_, _) =>
                {
                    _server.EnqueueCommand(new MediaCommand { Type = "play_song", SongId = targetId });
                };
                menu.Items.Add(item);
            }
        }
        else if (_songHistory.Count == 0)
        {
            menu.Items.Add(new System.Windows.Controls.MenuItem { Header = "（播放几首歌或重启网易云同步队列）", IsEnabled = false });
        }
        else
        {
            var header = new System.Windows.Controls.MenuItem { Header = "── 最近播放历史 ──", IsEnabled = false };
            menu.Items.Add(header);
            foreach (var (id, name, artists) in _songHistory)
            {
                long targetId = id;
                string label = string.IsNullOrWhiteSpace(artists) ? name : $"{name}  —  {artists}";
                var item = new System.Windows.Controls.MenuItem { Header = $"♪  {label}" };
                item.Click += (_, _) =>
                {
                    _server.EnqueueCommand(new MediaCommand { Type = "play_song", SongId = targetId });
                };
                menu.Items.Add(item);
            }
        }

        menu.IsOpen = true;
    }

    private void BtnUi_Click(object sender, RoutedEventArgs e)
    {
        var next = UiLayouts.Next(_configStore.Snapshot().UiLayoutId);
        SetUiLayout(next);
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

    private void ToggleVisualizer()
    {
        bool next = !_configStore.Snapshot().ShowVisualizer;
        _configStore.Update(c => c.ShowVisualizer = next);
        var theme = CodeTheme.GetById(_configStore.Snapshot().CodeThemeId);
        ShowTempBadge(next ? "VIZ: ON" : "VIZ: OFF", theme.Accent1);
        _canvas.RefreshStyle();
        UpdateTrayCheckStates();
    }

    private void ToggleRgbMode()
    {
        bool next = !_configStore.Snapshot().RgbMode;
        _configStore.Update(c => c.RgbMode = next);
        ApplyBackgroundFromConfig();
        ShowTempBadge(next ? "RGB: ON" : "RGB: OFF", System.Windows.Media.Color.FromRgb(0xFF, 0x79, 0xC6));
        _canvas.RefreshStyle();
        UpdateTrayCheckStates();
    }

    private void ToggleHud()
    {
        bool next = !_configStore.Snapshot().ShowHud;
        _configStore.Update(c => c.ShowHud = next);
        HudText.Visibility = next ? Visibility.Visible : Visibility.Collapsed;
        UpdateTrayCheckStates();
    }

    private void SnapToTopCenter()
    {
        var wa = SystemParameters.WorkArea;
        Left = wa.Left + (wa.Width - Width) / 2.0;
        Top = wa.Top + 16;
        _configStore.Update(c => { c.WindowX = Left; c.WindowY = Top; });
        Show();
        SyncSatellitesStateAndPosition();
        UpdateTrayCheckStates();
    }

    private void SnapToBottomCenter()
    {
        var wa = SystemParameters.WorkArea;
        Left = wa.Left + (wa.Width - Width) / 2.0;
        Top = wa.Bottom - Height - 32;
        _configStore.Update(c => { c.WindowX = Left; c.WindowY = Top; });
        Show();
        SyncSatellitesStateAndPosition();
        UpdateTrayCheckStates();
    }

    private void ToggleConfigBool(Action<LyricsConfig> mutator)
    {
        _configStore.Update(mutator);
        SyncSatellitesStateAndPosition();
        _canvas.RefreshStyle();
        UpdateTrayCheckStates();
    }

    private void ToggleVinylPod()
    {
        bool next = !_configStore.Snapshot().ShowVinylPod;
        _configStore.Update(c => c.ShowVinylPod = next);
        SyncSatellitesStateAndPosition();
        UpdateTrayCheckStates();
    }

    private void ToggleRadarPod()
    {
        bool next = !_configStore.Snapshot().ShowRadarPod;
        _configStore.Update(c => c.ShowRadarPod = next);
        SyncSatellitesStateAndPosition();
        UpdateTrayCheckStates();
    }

    private void ToggleAllSatellites()
    {
        var cfg = _configStore.Snapshot();
        bool next = !(cfg.ShowVinylPod || cfg.ShowRadarPod);
        _configStore.Update(c => { c.ShowVinylPod = next; c.ShowRadarPod = next; });
        SyncSatellitesStateAndPosition();
        UpdateTrayCheckStates();
    }

    private void BtnSat_Click(object sender, RoutedEventArgs e) => ToggleAllSatellites();
    private void BtnSnapTop_Click(object sender, RoutedEventArgs e) => SnapToTopCenter();
    private void BtnSnapBottom_Click(object sender, RoutedEventArgs e) => SnapToBottomCenter();

    private void BtnViz_Click(object sender, RoutedEventArgs e) => ToggleVisualizer();
    private void BtnRgb_Click(object sender, RoutedEventArgs e) => ToggleRgbMode();
    private void BtnBg_Click(object sender, RoutedEventArgs e) => ToggleBackground();
    private void BtnDemo_Click(object sender, RoutedEventArgs e) => ToggleDemoMode();
    private void BtnLock_Click(object sender, RoutedEventArgs e) => SetLocked(true);
    private void BtnHide_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        SyncSatellitesStateAndPosition();
        UpdateTrayCheckStates();
    }

    private void ExitApplication()
    {
        UnhookRenderLoop();
        StopDemoMode();
        _vinylPod?.Close();
        _radarPod?.Close();
        _catPod?.Close();
        _ambilight?.Close();
        _mouseGlow?.Close();
        _desktopFx?.Close();
        _orbitLyrics?.Close();
        _audioMeter.Dispose();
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
