using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace FloatingLyrics;

public sealed record CodeTheme(
    string Id,
    string DisplayName,
    string TabName,
    string Prompt,
    System.Windows.Media.Color BgCard,
    System.Windows.Media.Color BgTopBar,
    System.Windows.Media.Color Accent1,
    System.Windows.Media.Color Accent2,
    System.Windows.Media.Color Accent3,
    System.Windows.Media.Color Comment,
    System.Windows.Media.Color Gutter,
    System.Windows.Media.Color DimText,
    System.Windows.Media.Color ActiveChar,
    System.Windows.Media.Color CursorColor,
    bool HasScanlines,
    bool IsCodeStyle = true
)
{
    public static readonly IReadOnlyList<CodeTheme> All = new[]
    {
        // ---- 编程 / 终端风格 ----
        new CodeTheme(
            Id: "tokyo",
            DisplayName: "Tokyo Cyber（代码）",
            TabName: "lyrics.live.ts",
            Prompt: "❯ ",
            BgCard: C(0xE2, 0x10, 0x12, 0x1B),
            BgTopBar: C(0x45, 0x0A, 0x0C, 0x12),
            Accent1: C(0xFF, 0x5C, 0xE1, 0xE6),
            Accent2: C(0xFF, 0xA7, 0x8B, 0xFA),
            Accent3: C(0xFF, 0x7C, 0xFF, 0xB2),
            Comment: C(0xFF, 0x6D, 0xA3, 0x6E),
            Gutter: C(0xFF, 0x4F, 0x5B, 0x7A),
            DimText: C(0xFF, 0x6E, 0x7A, 0x99),
            ActiveChar: C(0xFF, 0xFF, 0xFF, 0xFF),
            CursorColor: C(0xFF, 0x7C, 0xFF, 0xB2),
            HasScanlines: true,
            IsCodeStyle: true),
        new CodeTheme(
            Id: "matrix",
            DisplayName: "Matrix 黑客终端（代码）",
            TabName: "stream.sh",
            Prompt: "$ ",
            BgCard: C(0xE8, 0x05, 0x0C, 0x07),
            BgTopBar: C(0x55, 0x02, 0x08, 0x04),
            Accent1: C(0xFF, 0x00, 0xFF, 0x6A),
            Accent2: C(0xFF, 0x39, 0xE5, 0x5F),
            Accent3: C(0xFF, 0xA8, 0xFF, 0x60),
            Comment: C(0xFF, 0x2F, 0x8A, 0x4B),
            Gutter: C(0xFF, 0x26, 0x64, 0x38),
            DimText: C(0xFF, 0x2D, 0x7A, 0x46),
            ActiveChar: C(0xFF, 0xD9, 0xFF, 0xE3),
            CursorColor: C(0xFF, 0x00, 0xFF, 0x6A),
            HasScanlines: true,
            IsCodeStyle: true),
        new CodeTheme(
            Id: "dracula",
            DisplayName: "Dracula IDE（代码）",
            TabName: "music.tsx",
            Prompt: "⇒ ",
            BgCard: C(0xE4, 0x1E, 0x1F, 0x29),
            BgTopBar: C(0x50, 0x16, 0x17, 0x1F),
            Accent1: C(0xFF, 0xFF, 0x79, 0xC6),
            Accent2: C(0xFF, 0xBD, 0x93, 0xF9),
            Accent3: C(0xFF, 0x8B, 0xE9, 0xFD),
            Comment: C(0xFF, 0x7A, 0x88, 0xB8),
            Gutter: C(0xFF, 0x55, 0x5E, 0x7A),
            DimText: C(0xFF, 0x70, 0x76, 0x94),
            ActiveChar: C(0xFF, 0xFF, 0xF5, 0xFE),
            CursorColor: C(0xFF, 0xFF, 0x79, 0xC6),
            HasScanlines: false,
            IsCodeStyle: true),
        new CodeTheme(
            Id: "amber",
            DisplayName: "Amber 复古终端（代码）",
            TabName: "ncm.asm",
            Prompt: "> ",
            BgCard: C(0xE6, 0x14, 0x0F, 0x08),
            BgTopBar: C(0x55, 0x0E, 0x0A, 0x05),
            Accent1: C(0xFF, 0xFF, 0xC8, 0x57),
            Accent2: C(0xFF, 0xFF, 0x9A, 0x3C),
            Accent3: C(0xFF, 0xFF, 0x6F, 0x3C),
            Comment: C(0xFF, 0x9E, 0x7D, 0x54),
            Gutter: C(0xFF, 0x6E, 0x57, 0x3A),
            DimText: C(0xFF, 0x87, 0x69, 0x45),
            ActiveChar: C(0xFF, 0xFF, 0xF3, 0xD1),
            CursorColor: C(0xFF, 0xFF, 0xB8, 0x4D),
            HasScanlines: true,
            IsCodeStyle: true),
        new CodeTheme(
            Id: "vscode",
            DisplayName: "VS Code Dark+（代码）",
            TabName: "lyrics.cs",
            Prompt: "▸ ",
            BgCard: C(0xE4, 0x18, 0x18, 0x1A),
            BgTopBar: C(0x50, 0x12, 0x12, 0x14),
            Accent1: C(0xFF, 0x56, 0x9C, 0xD6),
            Accent2: C(0xFF, 0x4E, 0xC9, 0xB0),
            Accent3: C(0xFF, 0xDC, 0xDC, 0xAA),
            Comment: C(0xFF, 0x6A, 0x99, 0x55),
            Gutter: C(0xFF, 0x6E, 0x76, 0x81),
            DimText: C(0xFF, 0x7A, 0x82, 0x8E),
            ActiveChar: C(0xFF, 0xF0, 0xF6, 0xFF),
            CursorColor: C(0xFF, 0x56, 0x9C, 0xD6),
            HasScanlines: false,
            IsCodeStyle: true),

        // ---- 极简 / 氛围 / 音乐风格 ----
        new CodeTheme(
            Id: "apple",
            DisplayName: "Apple Glass 极简",
            TabName: "Now Playing",
            Prompt: "",
            BgCard: C(0xBC, 0x14, 0x14, 0x18),
            BgTopBar: C(0x28, 0xFF, 0xFF, 0xFF),
            Accent1: C(0xFF, 0xFF, 0xFF, 0xFF),
            Accent2: C(0xFF, 0xD6, 0xE4, 0xFF),
            Accent3: C(0xFF, 0x93, 0xC5, 0xFD),
            Comment: C(0xFF, 0xB8, 0xC0, 0xD0),
            Gutter: C(0xFF, 0x6B, 0x72, 0x80),
            DimText: C(0xFF, 0x88, 0x90, 0xA0),
            ActiveChar: C(0xFF, 0xFF, 0xFF, 0xFF),
            CursorColor: C(0xFF, 0xFF, 0xFF, 0xFF),
            HasScanlines: false,
            IsCodeStyle: false),
        new CodeTheme(
            Id: "netease",
            DisplayName: "NetEase 黑胶红",
            TabName: "网易云音乐",
            Prompt: "",
            BgCard: C(0xD8, 0x18, 0x0B, 0x0E),
            BgTopBar: C(0x45, 0x0F, 0x06, 0x08),
            Accent1: C(0xFF, 0xFF, 0x4D, 0x5E),
            Accent2: C(0xFF, 0xFF, 0x85, 0x85),
            Accent3: C(0xFF, 0xFF, 0xD6, 0x8A),
            Comment: C(0xFF, 0xE0, 0xB8, 0xBE),
            Gutter: C(0xFF, 0x7A, 0x4E, 0x54),
            DimText: C(0xFF, 0x9A, 0x70, 0x76),
            ActiveChar: C(0xFF, 0xFF, 0xF5, 0xF5),
            CursorColor: C(0xFF, 0xFF, 0x4D, 0x5E),
            HasScanlines: false,
            IsCodeStyle: false),
        new CodeTheme(
            Id: "sakura",
            DisplayName: "Sakura 樱花粉夜",
            TabName: "Sakura Night",
            Prompt: "",
            BgCard: C(0xD8, 0x1B, 0x10, 0x1E),
            BgTopBar: C(0x40, 0x12, 0x09, 0x15),
            Accent1: C(0xFF, 0xFF, 0x85, 0xB3),
            Accent2: C(0xFF, 0xFF, 0xC3, 0xA0),
            Accent3: C(0xFF, 0xC9, 0xA7, 0xFF),
            Comment: C(0xFF, 0xDF, 0xC0, 0xD8),
            Gutter: C(0xFF, 0x7A, 0x58, 0x74),
            DimText: C(0xFF, 0x9E, 0x7A, 0x98),
            ActiveChar: C(0xFF, 0xFF, 0xF2, 0xF7),
            CursorColor: C(0xFF, 0xFF, 0x85, 0xB3),
            HasScanlines: false,
            IsCodeStyle: false),
        new CodeTheme(
            Id: "aurora",
            DisplayName: "Aurora 北极光",
            TabName: "Aurora Borealis",
            Prompt: "",
            BgCard: C(0xD4, 0x0A, 0x14, 0x20),
            BgTopBar: C(0x40, 0x06, 0x0D, 0x16),
            Accent1: C(0xFF, 0x4F, 0xFF, 0xB0),
            Accent2: C(0xFF, 0x38, 0xBD, 0xF8),
            Accent3: C(0xFF, 0x81, 0x8C, 0xF8),
            Comment: C(0xFF, 0xA7, 0xD7, 0xE8),
            Gutter: C(0xFF, 0x4E, 0x6A, 0x82),
            DimText: C(0xFF, 0x6C, 0x8C, 0xA6),
            ActiveChar: C(0xFF, 0xF0, 0xFD, 0xFF),
            CursorColor: C(0xFF, 0x4F, 0xFF, 0xB0),
            HasScanlines: false,
            IsCodeStyle: false),
        new CodeTheme(
            Id: "sunset",
            DisplayName: "Sunset 日落蒸汽波",
            TabName: "Synthwave FM",
            Prompt: "",
            BgCard: C(0xDC, 0x1A, 0x0D, 0x24),
            BgTopBar: C(0x45, 0x12, 0x08, 0x1A),
            Accent1: C(0xFF, 0xFF, 0x5E, 0x7E),
            Accent2: C(0xFF, 0xFF, 0x9A, 0x44),
            Accent3: C(0xFF, 0xFF, 0xE0, 0x66),
            Comment: C(0xFF, 0xE6, 0xB8, 0xCC),
            Gutter: C(0xFF, 0x7C, 0x52, 0x78),
            DimText: C(0xFF, 0x9E, 0x6D, 0x94),
            ActiveChar: C(0xFF, 0xFF, 0xFA, 0xEC),
            CursorColor: C(0xFF, 0xFF, 0x9A, 0x44),
            HasScanlines: true,
            IsCodeStyle: false),
    };

    public static System.Windows.Media.Color? ChameleonAccent1 { get; set; }
    public static System.Windows.Media.Color? ChameleonAccent2 { get; set; }
    public static bool ChameleonActive { get; set; }

    public static CodeTheme GetEffective(string? id, bool chameleonEnabled)
    {
        var t = GetById(id);
        if (!chameleonEnabled || !ChameleonActive || !ChameleonAccent1.HasValue || !ChameleonAccent2.HasValue)
            return t;
        var a1 = ChameleonAccent1.Value;
        var a3 = ChameleonAccent2.Value;
        var a2 = System.Windows.Media.Color.FromRgb(
            (byte)((a1.R + a3.R) / 2),
            (byte)((a1.G + a3.G) / 2),
            (byte)((a1.B + a3.B) / 2));
        return t with
        {
            Accent1 = a1,
            Accent2 = a2,
            Accent3 = a3,
            CursorColor = a3,
        };
    }

    public static CodeTheme GetById(string? id)
    {
        if (!string.IsNullOrWhiteSpace(id))
        {
            foreach (var t in All)
            {
                if (string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase))
                    return t;
            }
        }
        return All[0];
    }

    public static CodeTheme Next(string? currentId)
    {
        for (int i = 0; i < All.Count; i++)
        {
            if (string.Equals(All[i].Id, currentId, StringComparison.OrdinalIgnoreCase))
                return All[(i + 1) % All.Count];
        }
        return All[0];
    }

    private static System.Windows.Media.Color C(byte a, byte r, byte g, byte b)
        => System.Windows.Media.Color.FromArgb(a, r, g, b);
}

public static class IntroEffects
{
    public const string Scramble = "scramble";
    public const string Typewriter = "typewriter";
    public const string Slide = "slide";
    public const string None = "none";

    public static readonly IReadOnlyList<(string Id, string DisplayName)> All = new[]
    {
        (Scramble, "乱码解密 (Glitch)"),
        (Typewriter, "打字机 (Typewriter)"),
        (Slide, "滑入淡出 (Slide)"),
        (None, "无特效 (Instant)"),
    };

    public static string GetDisplayName(string? id)
    {
        foreach (var item in All)
        {
            if (string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase))
                return item.DisplayName;
        }
        return All[0].DisplayName;
    }

    public static string Next(string? currentId)
    {
        for (int i = 0; i < All.Count; i++)
        {
            if (string.Equals(All[i].Id, currentId, StringComparison.OrdinalIgnoreCase))
                return All[(i + 1) % All.Count].Id;
        }
        return All[0].Id;
    }
}

public static class KaraokeStyles
{
    public const string Bounce = "bounce";
    public const string Wave = "wave";
    public const string Sweep = "sweep";
    public const string Float = "float";
    public const string Pulse = "pulse";
    public const string None = "none";

    public static readonly IReadOnlyList<(string Id, string DisplayName)> All = new[]
    {
        (Bounce, "歌词跳跃 (Bounce)"),
        (Wave, "波浪律动 (Wave)"),
        (Sweep, "霓虹扫光 (Sweep)"),
        (Float, "上浮渐变 (Float)"),
        (Pulse, "缩放脉冲 (Pulse)"),
        (None, "纯净静态 (Static)"),
    };

    public static string GetDisplayName(string? id)
    {
        foreach (var item in All)
        {
            if (string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase))
                return item.DisplayName;
        }
        return All[0].DisplayName;
    }

    public static string Next(string? currentId)
    {
        for (int i = 0; i < All.Count; i++)
        {
            if (string.Equals(All[i].Id, currentId, StringComparison.OrdinalIgnoreCase))
                return All[(i + 1) % All.Count].Id;
        }
        return All[0].Id;
    }
}

public static class UiLayouts
{
    public const string Card = "card";
    public const string Vinyl = "vinyl";
    public const string Island = "island";
    public const string CyberHud = "cyberhud";
    public const string Minimal = "minimal";

    public static readonly IReadOnlyList<(string Id, string DisplayName)> All = new[]
    {
        (Card, "经典卡片 / IDE (Card)"),
        (Vinyl, "黑胶唱片 (Vinyl Disc)"),
        (Island, "灵动岛胶囊 (Island)"),
        (CyberHud, "赛博机甲 HUD (CyberHUD)"),
        (Minimal, "纯净漂浮 (Minimal)"),
    };

    public static string GetDisplayName(string? id)
    {
        foreach (var item in All)
        {
            if (string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase))
                return item.DisplayName;
        }
        return All[0].DisplayName;
    }

    public static string Next(string? currentId)
    {
        for (int i = 0; i < All.Count; i++)
        {
            if (string.Equals(All[i].Id, currentId, StringComparison.OrdinalIgnoreCase))
                return All[(i + 1) % All.Count].Id;
        }
        return All[0].Id;
    }
}
