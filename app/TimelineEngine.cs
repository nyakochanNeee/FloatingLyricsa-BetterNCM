using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json.Serialization;

namespace FloatingLyrics;

public sealed class WordTimingDto
{
    [JsonPropertyName("text")]
    public string Text { get; set; } = "";

    [JsonPropertyName("start")]
    public double Start { get; set; }

    [JsonPropertyName("duration")]
    public double Duration { get; set; }
}

public sealed class LyricLineDto
{
    [JsonPropertyName("time")]
    public double Time { get; set; }

    [JsonPropertyName("text")]
    public string Text { get; set; } = "";

    [JsonPropertyName("translation")]
    public string? Translation { get; set; }

    [JsonPropertyName("words")]
    public List<WordTimingDto>? Words { get; set; }
}

public sealed class TimelinePayload
{
    [JsonPropertyName("song_id")]
    public long SongId { get; set; }

    [JsonPropertyName("song_name")]
    public string? SongName { get; set; }

    [JsonPropertyName("artists")]
    public string? Artists { get; set; }

    [JsonPropertyName("cover_url")]
    public string? CoverUrl { get; set; }

    [JsonPropertyName("has_translation")]
    public bool HasTranslation { get; set; }

    [JsonPropertyName("duration")]
    public double Duration { get; set; }

    [JsonPropertyName("lines")]
    public List<LyricLineDto> Lines { get; set; } = new();
}

public sealed class PlaybackPayload
{
    [JsonPropertyName("song_id")]
    public long SongId { get; set; }

    [JsonPropertyName("time")]
    public double Time { get; set; }

    [JsonPropertyName("playing")]
    public bool Playing { get; set; } = true;

    [JsonPropertyName("seek")]
    public bool Seek { get; set; } = false;
}

public readonly struct TimelineFrame
{
    public readonly bool HasData;
    public readonly int LineIndex;
    public readonly string Primary;
    public readonly string Secondary;
    public readonly int ActiveOffset;
    public readonly int ActiveLength;
    public readonly int ActiveProgress; // 0..1000
    public readonly double LineProgress; // 0..1
    public readonly bool IsPlaying;
    public readonly string SongName;
    public readonly string Artists;
    public readonly string CoverUrl;
    public readonly double CurrentTime;
    public readonly double Duration;
    public readonly double SongProgress; // 0..1
    public readonly string PrevLine;

    public TimelineFrame(
        bool hasData,
        int lineIndex,
        string primary,
        string secondary,
        int activeOffset,
        int activeLength,
        int activeProgress,
        double lineProgress,
        bool isPlaying,
        string songName = "",
        string artists = "",
        string coverUrl = "",
        double currentTime = 0,
        double duration = 0,
        double songProgress = 0,
        string prevLine = "")
    {
        HasData = hasData;
        LineIndex = lineIndex;
        Primary = primary;
        Secondary = secondary;
        ActiveOffset = activeOffset;
        ActiveLength = activeLength;
        ActiveProgress = activeProgress;
        LineProgress = lineProgress;
        IsPlaying = isPlaying;
        SongName = songName;
        Artists = artists;
        CoverUrl = coverUrl;
        CurrentTime = currentTime;
        Duration = duration;
        SongProgress = songProgress;
        PrevLine = prevLine;
    }
}

/// <summary>
/// 本地高精度歌词时间轴引擎。
/// 只要插件在切歌时推送一次整首歌时间轴，后续所有换句、逐字扫光、
/// 进度条与光标动画均由本地 Stopwatch 以 60fps 独立驱动，
/// 完全不受网易云（Chromium/CEF）最小化后台节流影响。
/// </summary>
public sealed class TimelineEngine
{
    private readonly object _lock = new();
    private List<LyricLineDto> _lines = new();
    private bool _hasTranslation = false;
    private double _duration = 0;
    private long _songId = 0;
    private string _songName = "";
    private string _artists = "";
    private string _coverUrl = "";

    private double _anchorTime = 0;
    private long _anchorTicks = Stopwatch.GetTimestamp();
    private bool _isPlaying = false;
    private bool _hasTimeline = false;

    public void SetTimeline(TimelinePayload payload)
    {
        lock (_lock)
        {
            _songId = payload.SongId;
            _songName = payload.SongName ?? "";
            _artists = payload.Artists ?? "";
            _coverUrl = payload.CoverUrl ?? "";
            _hasTranslation = payload.HasTranslation;
            _duration = payload.Duration > 0 ? payload.Duration : 0;
            _lines = payload.Lines ?? new List<LyricLineDto>();
            _hasTimeline = _lines.Count > 0;
        }
    }

    public void SyncPlayback(PlaybackPayload payload)
    {
        lock (_lock)
        {
            double nowTime = GetCurrentTimeUnlocked();
            long nowTicks = Stopwatch.GetTimestamp();
            double target = Math.Max(0, payload.Time);

            if (payload.Seek || !_hasTimeline || payload.SongId != _songId)
            {
                _anchorTime = target;
                _anchorTicks = nowTicks;
            }
            else if (!payload.Playing)
            {
                _anchorTime = target;
                _anchorTicks = nowTicks;
            }
            else
            {
                double drift = target - nowTime;
                // 小于 80ms 抖动忽略，避免光标来回抽动
                if (Math.Abs(drift) > 0.45 || !_isPlaying)
                {
                    _anchorTime = target;
                    _anchorTicks = nowTicks;
                }
                else if (Math.Abs(drift) > 0.08)
                {
                    // 温和校准：每次拉回 50% 偏差，丝滑无跳跃
                    _anchorTime = nowTime + drift * 0.5;
                    _anchorTicks = nowTicks;
                }
            }

            _isPlaying = payload.Playing;
        }
    }

    public bool HasTimeline
    {
        get { lock (_lock) return _hasTimeline; }
    }

    public bool IsPlaying
    {
        get { lock (_lock) return _isPlaying; }
    }

    private double GetCurrentTimeUnlocked()
    {
        if (!_isPlaying)
            return _anchorTime;
        double elapsed = (Stopwatch.GetTimestamp() - _anchorTicks) / (double)Stopwatch.Frequency;
        double t = _anchorTime + Math.Max(0, elapsed);
        if (_duration > 0 && t > _duration)
            t = _duration;
        return t;
    }

    public TimelineFrame Sample()
    {
        lock (_lock)
        {
            if (!_hasTimeline || _lines.Count == 0)
            {
                return new TimelineFrame(false, -1, "", "", -1, 0, 0, 0, _isPlaying);
            }

            double t = GetCurrentTimeUnlocked();

            // 二分查找当前歌词行
            int lo = 0, hi = _lines.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (_lines[mid].Time <= t) lo = mid + 1;
                else hi = mid;
            }
            int idx = Math.Max(0, lo - 1);
            var line = _lines[idx];
            string primary = string.IsNullOrEmpty(line.Text) ? " " : line.Text;
            // 始终尽量保持双行显示：有翻译显示翻译，该行无翻译则自动补下一句
            string secondary = "";
            if (_hasTranslation && !string.IsNullOrWhiteSpace(line.Translation))
            {
                secondary = line.Translation.Trim();
            }
            else if (idx + 1 < _lines.Count && !string.IsNullOrWhiteSpace(_lines[idx + 1].Text))
            {
                secondary = _lines[idx + 1].Text.Trim();
            }

            int activeOffset = -1;
            int activeLength = 0;
            int activeProgress = 0;
            double lineProgress = 0;

            if (line.Words != null && line.Words.Count > 0 && primary.Length > 0)
            {
                var words = line.Words;
                int wlo = 0, whi = words.Count;
                while (wlo < whi)
                {
                    int mid = (wlo + whi) >> 1;
                    if (words[mid].Start <= t) wlo = mid + 1;
                    else whi = mid;
                }
                int wIdx = Math.Max(0, wlo - 1);
                var w = words[wIdx];
                double nextStart = wIdx + 1 < words.Count ? words[wIdx + 1].Start : (w.Start + 0.5);
                double dur = w.Duration > 0 ? w.Duration : (nextStart - w.Start);
                double p = dur > 0 ? Math.Clamp((t - w.Start) / dur, 0.0, 1.0) : 1.0;

                // 计算 UTF-16 偏移
                int offset = 0;
                for (int i = 0; i < wIdx; i++)
                {
                    offset += Math.Max(1, words[i].Text.Length);
                }
                int len = Math.Max(1, w.Text.Length);
                if (offset + len <= primary.Length)
                {
                    activeOffset = offset;
                    activeLength = len;
                    activeProgress = (int)Math.Round(p * 1000.0);
                    lineProgress = Math.Clamp((offset + len * p) / primary.Length, 0.0, 1.0);
                }
                else
                {
                    // 按词索引 fallback 定位
                    int found = primary.IndexOf(w.Text.Trim(), StringComparison.Ordinal);
                    if (found >= 0)
                    {
                        activeOffset = found;
                        activeLength = Math.Max(1, w.Text.Trim().Length);
                        activeProgress = (int)Math.Round(p * 1000.0);
                        lineProgress = Math.Clamp((found + activeLength * p) / primary.Length, 0.0, 1.0);
                    }
                }
            }
            else if (idx + 1 < _lines.Count)
            {
                double start = Math.Max(0, line.Time);
                double end = Math.Max(start + 0.5, _lines[idx + 1].Time);
                lineProgress = Math.Clamp((t - start) / (end - start), 0.0, 1.0);
            }

            string prevLine = (idx > 0 && !string.IsNullOrWhiteSpace(_lines[idx - 1].Text))
                ? _lines[idx - 1].Text.Trim()
                : "";

            double effectiveDur = _duration > 0 ? _duration : (_lines.Count > 0 ? Math.Max(1, _lines[^1].Time + 5.0) : 0);
            double songProgress = effectiveDur > 0 ? Math.Clamp(t / effectiveDur, 0.0, 1.0) : 0.0;

            return new TimelineFrame(
                true, idx, primary, secondary,
                activeOffset, activeLength, activeProgress,
                lineProgress, _isPlaying,
                _songName, _artists, _coverUrl, t, effectiveDur, songProgress, prevLine);
        }
    }
}
