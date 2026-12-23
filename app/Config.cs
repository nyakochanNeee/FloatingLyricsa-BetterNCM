using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;

namespace FloatingLyrics;

public sealed class LyricsConfig
{
    // ---- 字体与通用布局 ----
    [JsonPropertyName("font_family")]
    public string FontFamily { get; set; } = "Microsoft YaHei UI";

    [JsonPropertyName("line_spacing")]
    public int LineSpacing { get; set; } = 4;

    /// <summary>0=无, 2=渐变覆盖, 3=描边逐字, 4=描边覆盖, 5=放大阴影逐字, 6=放大阴影覆盖</summary>
    [JsonPropertyName("karaoke_effect")]
    public int KaraokeEffect { get; set; } = 2;

    [JsonPropertyName("code_theme")]
    public string CodeThemeId { get; set; } = "tokyo";

    [JsonPropertyName("intro_effect")]
    public string IntroEffectId { get; set; } = IntroEffects.Scramble;

    [JsonPropertyName("karaoke_style")]
    public string KaraokeStyleId { get; set; } = KaraokeStyles.Bounce;

    [JsonPropertyName("ui_layout")]
    public string UiLayoutId { get; set; } = UiLayouts.Card;

    // ---- 可选酷炫组件（默认不强制开启，可随时开关） ----
    [JsonPropertyName("show_visualizer")]
    public bool ShowVisualizer { get; set; } = false;

    [JsonPropertyName("rgb_mode")]
    public bool RgbMode { get; set; } = false;

    [JsonPropertyName("show_hud")]
    public bool ShowHud { get; set; } = false;

    [JsonPropertyName("show_vinyl_pod")]
    public bool ShowVinylPod { get; set; } = true;

    [JsonPropertyName("show_radar_pod")]
    public bool ShowRadarPod { get; set; } = true;

    [JsonPropertyName("show_cat_pod")]
    public bool ShowCatPod { get; set; } = true;

    [JsonPropertyName("show_particles")]
    public bool ShowParticles { get; set; } = true;

    [JsonPropertyName("three_line_mode")]
    public bool ThreeLineMode { get; set; } = true;

    [JsonPropertyName("auto_collapse")]
    public bool AutoCollapse { get; set; } = false;

    [JsonPropertyName("real_audio_fft")]
    public bool RealAudioFft { get; set; } = true;

    [JsonPropertyName("chameleon_mode")]
    public bool ChameleonMode { get; set; } = true;

    [JsonPropertyName("show_ambilight")]
    public bool ShowAmbilight { get; set; } = false;

    [JsonPropertyName("show_mouse_glow")]
    public bool ShowMouseGlow { get; set; } = false;

    // ---- 桌面氛围特效（全部默认关闭，按需开启） ----
    [JsonPropertyName("fx_snow")]
    public bool FxSnow { get; set; } = false;

    [JsonPropertyName("fx_rain")]
    public bool FxRain { get; set; } = false;

    [JsonPropertyName("fx_mouse_trail")]
    public bool FxMouseTrail { get; set; } = false;

    [JsonPropertyName("fx_click_burst")]
    public bool FxClickBurst { get; set; } = false;

    [JsonPropertyName("show_orbit_lyrics")]
    public bool ShowOrbitLyrics { get; set; } = false;

    // ---- 悬浮窗特有配置 ----
    [JsonPropertyName("window_x")]
    public double WindowX { get; set; } = -1;

    [JsonPropertyName("window_y")]
    public double WindowY { get; set; } = -1;

    [JsonPropertyName("window_width")]
    public double WindowWidth { get; set; } = 760;

    [JsonPropertyName("window_height")]
    public double WindowHeight { get; set; } = 112;

    [JsonPropertyName("locked")]
    public bool Locked { get; set; } = false;

    [JsonPropertyName("always_on_top")]
    public bool AlwaysOnTop { get; set; } = true;

    [JsonPropertyName("bg_color")]
    public uint BgColor { get; set; } = 0x7A18181C;

    [JsonPropertyName("bg_radius")]
    public double BgRadius { get; set; } = 16;

    [JsonPropertyName("show_background")]
    public bool ShowBackground { get; set; } = true;

    [JsonPropertyName("text_shadow")]
    public bool TextShadow { get; set; } = true;

    [JsonPropertyName("padding_x")]
    public int PaddingX { get; set; } = 24;

    [JsonPropertyName("padding_y")]
    public int PaddingY { get; set; } = 12;

    // ---- 主要歌词样式 ----
    [JsonPropertyName("color_primary")]
    public uint ColorPrimary { get; set; } = 0xFFFFFFFF;

    [JsonPropertyName("size_primary")]
    public int SizePrimary { get; set; } = 24;

    [JsonPropertyName("underline_primary")]
    public bool UnderlinePrimary { get; set; } = false;

    [JsonPropertyName("strikethrough_primary")]
    public bool StrikethroughPrimary { get; set; } = false;

    [JsonPropertyName("weight_primary")]
    public int WeightPrimary { get; set; } = 600;

    [JsonPropertyName("slope_primary")]
    public int SlopePrimary { get; set; } = 0;

    /// <summary>0=左, 1=右, 2=居中, 3=两端</summary>
    [JsonPropertyName("align_primary")]
    public int AlignPrimary { get; set; } = 2;

    // ---- 次要歌词样式 ----
    [JsonPropertyName("color_secondary")]
    public uint ColorSecondary { get; set; } = 0xCCFFFFFF;

    [JsonPropertyName("size_secondary")]
    public int SizeSecondary { get; set; } = 16;

    [JsonPropertyName("underline_secondary")]
    public bool UnderlineSecondary { get; set; } = false;

    [JsonPropertyName("strikethrough_secondary")]
    public bool StrikethroughSecondary { get; set; } = false;

    [JsonPropertyName("weight_secondary")]
    public int WeightSecondary { get; set; } = 400;

    [JsonPropertyName("slope_secondary")]
    public int SlopeSecondary { get; set; } = 0;

    [JsonPropertyName("align_secondary")]
    public int AlignSecondary { get; set; } = 2;

    public LyricsConfig Clone() => (LyricsConfig)MemberwiseClone();

    public static System.Windows.Media.Color ArgbToColor(uint argb, float opacityMultiplier = 1f)
    {
        byte a = (byte)Math.Clamp(((argb >> 24) & 0xFF) * opacityMultiplier, 0f, 255f);
        byte r = (byte)((argb >> 16) & 0xFF);
        byte g = (byte)((argb >> 8) & 0xFF);
        byte b = (byte)(argb & 0xFF);
        return System.Windows.Media.Color.FromArgb(a, r, g, b);
    }

    public static FontWeight ToFontWeight(int dwriteWeight)
    {
        int clamped = Math.Clamp(dwriteWeight, 100, 999);
        return FontWeight.FromOpenTypeWeight(clamped);
    }

    public static System.Windows.FontStyle ToFontStyle(int dwriteSlope) => dwriteSlope switch
    {
        1 => FontStyles.Oblique,
        2 => FontStyles.Italic,
        _ => FontStyles.Normal,
    };

    public static TextAlignment ToTextAlignment(int align) => align switch
    {
        0 => TextAlignment.Left,
        1 => TextAlignment.Right,
        3 => TextAlignment.Justify,
        _ => TextAlignment.Center,
    };
}

public sealed class ConfigStore
{
    private readonly object _lock = new();
    private readonly string _configPath;
    private LyricsConfig _config;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    public ConfigStore()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string dir = Path.Combine(appData, "FloatingLyrics");
        Directory.CreateDirectory(dir);
        _configPath = Path.Combine(dir, "config.json");
        _config = LoadInternal();
    }

    public LyricsConfig Snapshot()
    {
        lock (_lock)
        {
            return _config.Clone();
        }
    }

    public void Update(Action<LyricsConfig> mutator, bool save = true)
    {
        lock (_lock)
        {
            mutator(_config);
            if (save)
            {
                SaveInternal(_config);
            }
        }
    }

    public bool ApplyKeyValue(string key, string value, out bool windowChanged)
    {
        windowChanged = false;
        lock (_lock)
        {
            try
            {
                switch (key)
                {
                    case "font_family":
                        if (!string.IsNullOrWhiteSpace(value)) _config.FontFamily = value;
                        break;
                    case "line_spacing":
                        _config.LineSpacing = Math.Clamp(int.Parse(value), -10, 30);
                        break;
                    case "karaoke_effect":
                        _config.KaraokeEffect = int.Parse(value);
                        break;
                    case "code_theme":
                        _config.CodeThemeId = CodeTheme.GetById(value).Id;
                        windowChanged = true;
                        break;
                    case "intro_effect":
                        _config.IntroEffectId = value;
                        break;
                    case "karaoke_style":
                        _config.KaraokeStyleId = value;
                        break;
                    case "ui_layout":
                        _config.UiLayoutId = value;
                        windowChanged = true;
                        break;
                    case "show_visualizer":
                        _config.ShowVisualizer = value == "true" || value == "1";
                        break;
                    case "rgb_mode":
                        _config.RgbMode = value == "true" || value == "1";
                        windowChanged = true;
                        break;
                    case "show_hud":
                        _config.ShowHud = value == "true" || value == "1";
                        windowChanged = true;
                        break;
                    case "show_vinyl_pod":
                        _config.ShowVinylPod = value == "true" || value == "1";
                        windowChanged = true;
                        break;
                    case "show_radar_pod":
                        _config.ShowRadarPod = value == "true" || value == "1";
                        windowChanged = true;
                        break;
                    case "show_cat_pod":
                        _config.ShowCatPod = value == "true" || value == "1";
                        windowChanged = true;
                        break;
                    case "show_particles":
                        _config.ShowParticles = value == "true" || value == "1";
                        break;
                    case "three_line_mode":
                        _config.ThreeLineMode = value == "true" || value == "1";
                        break;
                    case "auto_collapse":
                        _config.AutoCollapse = value == "true" || value == "1";
                        windowChanged = true;
                        break;
                    case "real_audio_fft":
                        _config.RealAudioFft = value == "true" || value == "1";
                        break;
                    case "chameleon_mode":
                        _config.ChameleonMode = value == "true" || value == "1";
                        windowChanged = true;
                        break;
                    case "show_ambilight":
                        _config.ShowAmbilight = value == "true" || value == "1";
                        windowChanged = true;
                        break;
                    case "show_mouse_glow":
                        _config.ShowMouseGlow = value == "true" || value == "1";
                        windowChanged = true;
                        break;
                    case "fx_snow":
                        _config.FxSnow = value == "true" || value == "1";
                        windowChanged = true;
                        break;
                    case "fx_rain":
                        _config.FxRain = value == "true" || value == "1";
                        windowChanged = true;
                        break;
                    case "fx_mouse_trail":
                        _config.FxMouseTrail = value == "true" || value == "1";
                        windowChanged = true;
                        break;
                    case "fx_click_burst":
                        _config.FxClickBurst = value == "true" || value == "1";
                        windowChanged = true;
                        break;
                    case "show_orbit_lyrics":
                        _config.ShowOrbitLyrics = value == "true" || value == "1";
                        windowChanged = true;
                        break;
                    case "locked":
                        _config.Locked = value == "true" || value == "1";
                        windowChanged = true;
                        break;
                    case "always_on_top":
                        _config.AlwaysOnTop = value == "true" || value == "1";
                        windowChanged = true;
                        break;
                    case "show_background":
                        _config.ShowBackground = value == "true" || value == "1";
                        windowChanged = true;
                        break;
                    case "bg_color":
                        _config.BgColor = ParseUInt(value);
                        windowChanged = true;
                        break;
                    case "bg_radius":
                        _config.BgRadius = Math.Clamp(double.Parse(value), 0, 48);
                        windowChanged = true;
                        break;
                    case "text_shadow":
                        _config.TextShadow = value == "true" || value == "1";
                        break;
                    case "padding_x":
                        _config.PaddingX = Math.Clamp(int.Parse(value), 0, 80);
                        break;
                    case "padding_y":
                        _config.PaddingY = Math.Clamp(int.Parse(value), 0, 60);
                        break;
                    case "window_width":
                        _config.WindowWidth = Math.Clamp(double.Parse(value), 260, 2400);
                        windowChanged = true;
                        break;
                    case "window_height":
                        _config.WindowHeight = Math.Clamp(double.Parse(value), 60, 400);
                        windowChanged = true;
                        break;
                    case "color_primary":
                        _config.ColorPrimary = ParseUInt(value);
                        break;
                    case "size_primary":
                        _config.SizePrimary = Math.Clamp(int.Parse(value), 10, 72);
                        break;
                    case "underline_primary":
                        _config.UnderlinePrimary = value == "true" || value == "1";
                        break;
                    case "strikethrough_primary":
                        _config.StrikethroughPrimary = value == "true" || value == "1";
                        break;
                    case "weight_primary":
                        _config.WeightPrimary = int.Parse(value);
                        break;
                    case "slope_primary":
                        _config.SlopePrimary = int.Parse(value);
                        break;
                    case "align_primary":
                        _config.AlignPrimary = int.Parse(value);
                        break;
                    case "color_secondary":
                        _config.ColorSecondary = ParseUInt(value);
                        break;
                    case "size_secondary":
                        _config.SizeSecondary = Math.Clamp(int.Parse(value), 8, 56);
                        break;
                    case "underline_secondary":
                        _config.UnderlineSecondary = value == "true" || value == "1";
                        break;
                    case "strikethrough_secondary":
                        _config.StrikethroughSecondary = value == "true" || value == "1";
                        break;
                    case "weight_secondary":
                        _config.WeightSecondary = int.Parse(value);
                        break;
                    case "slope_secondary":
                        _config.SlopeSecondary = int.Parse(value);
                        break;
                    case "align_secondary":
                        _config.AlignSecondary = int.Parse(value);
                        break;
                    default:
                        return false;
                }
                SaveInternal(_config);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    private static uint ParseUInt(string value)
    {
        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return Convert.ToUInt32(value[2..], 16);
        }
        return unchecked((uint)long.Parse(value));
    }

    public void Save()
    {
        lock (_lock)
        {
            SaveInternal(_config);
        }
    }

    private LyricsConfig LoadInternal()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                string json = File.ReadAllText(_configPath);
                var loaded = JsonSerializer.Deserialize<LyricsConfig>(json, JsonOptions);
                if (loaded != null)
                {
                    return loaded;
                }
            }
        }
        catch
        {
            // 使用默认配置
        }
        return new LyricsConfig();
    }

    private void SaveInternal(LyricsConfig cfg)
    {
        try
        {
            string json = JsonSerializer.Serialize(cfg, JsonOptions);
            File.WriteAllText(_configPath, json);
        }
        catch
        {
            // 忽略写入错误
        }
    }
}
