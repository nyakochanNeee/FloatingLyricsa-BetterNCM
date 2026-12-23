using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace FloatingLyrics;

public sealed class LyricPayload
{
    [JsonPropertyName("primary")]
    public string Primary { get; set; } = "";

    [JsonPropertyName("secondary")]
    public string Secondary { get; set; } = "";

    [JsonPropertyName("active_offset")]
    public int ActiveOffset { get; set; } = -1;

    [JsonPropertyName("active_length")]
    public int ActiveLength { get; set; } = 0;

    /// <summary>0~1000</summary>
    [JsonPropertyName("active_progress")]
    public int ActiveProgress { get; set; } = 0;
}

public sealed class ConfigPayload
{
    [JsonPropertyName("key")]
    public string? Key { get; set; }

    [JsonPropertyName("value")]
    public JsonElement? Value { get; set; }

    [JsonPropertyName("items")]
    public Dictionary<string, JsonElement>? Items { get; set; }
}

public sealed class QueueItemDto
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("artists")]
    public string Artists { get; set; } = "";
}

public sealed class MediaCommand
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "";

    [JsonPropertyName("song_id")]
    public long? SongId { get; set; }
}

public sealed class LocalServer : IDisposable
{
    public const string DefaultPrefix = "http://127.0.0.1:47321/";

    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly object _cmdLock = new();
    private readonly Queue<MediaCommand> _commandQueue = new();
    private Task? _serverTask;

    public void EnqueueCommand(MediaCommand cmd)
    {
        lock (_cmdLock)
        {
            if (_commandQueue.Count > 20) _commandQueue.Dequeue();
            _commandQueue.Enqueue(cmd);
        }
    }

    private List<MediaCommand> DrainCommands()
    {
        lock (_cmdLock)
        {
            var list = new List<MediaCommand>(_commandQueue);
            _commandQueue.Clear();
            return list;
        }
    }

    public event Action<LyricPayload>? LyricsReceived;
    public event Action<TimelinePayload>? TimelineReceived;
    public event Action<PlaybackPayload>? PlaybackReceived;
    public event Action<List<QueueItemDto>>? QueueReceived;
    public event Action<Dictionary<string, string>>? ConfigReceived;
    public event Action<string>? WindowCommandReceived;
    public event Func<object>? StatusRequested;

    public string Prefix { get; }

    public LocalServer(string prefix = DefaultPrefix)
    {
        Prefix = prefix;
        _listener.Prefixes.Add(prefix);
    }

    private static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "FloatingLyrics",
        "bridge.log");

    private static void Log(string msg)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, $"[{DateTime.Now:HH:mm:ss}] {msg}{Environment.NewLine}");
        }
        catch
        {
            // ignore
        }
    }

    public void Start()
    {
        try
        {
            _listener.Start();
            Log($"Server listening on {Prefix}");
            _serverTask = Task.Run(() => ListenLoopAsync(_cts.Token));
        }
        catch (Exception ex)
        {
            Log($"Server FAILED to start on {Prefix}: {ex.Message}");
            System.Diagnostics.Debug.WriteLine($"[FloatingLyrics] 启动本地服务失败: {ex.Message}");
        }
    }

    private async Task ListenLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener.IsListening)
        {
            HttpListenerContext? context = null;
            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (HttpListenerException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch
            {
                continue;
            }

            _ = Task.Run(() => HandleRequestAsync(context), ct);
        }
    }

    private async Task HandleRequestAsync(HttpListenerContext context)
    {
        var req = context.Request;
        var resp = context.Response;

        // 允许 BetterNCM (Chromium/CEF) 跨域访问 localhost
        resp.Headers["Access-Control-Allow-Origin"] = "*";
        resp.Headers["Access-Control-Allow-Methods"] = "GET, POST, OPTIONS";
        resp.Headers["Access-Control-Allow-Headers"] = "Content-Type";
        resp.Headers["Access-Control-Allow-Private-Network"] = "true";

        try
        {
            if (req.HttpMethod.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase))
            {
                resp.StatusCode = 204;
                resp.Close();
                return;
            }

            string path = req.Url?.AbsolutePath.TrimEnd('/').ToLowerInvariant() ?? "";

            if (path == "/api/queue" && req.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase))
            {
                string body = await ReadBodyAsync(req).ConfigureAwait(false);
                var items = JsonSerializer.Deserialize<List<QueueItemDto>>(body);
                if (items != null)
                {
                    Log($"QUEUE: count={items.Count}");
                    QueueReceived?.Invoke(items);
                }
                await WriteJsonAsync(resp, 200, new { ok = true }).ConfigureAwait(false);
                return;
            }

            if (path == "/api/commands" && req.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase))
            {
                var cmds = DrainCommands();
                await WriteJsonAsync(resp, 200, new { ok = true, commands = cmds }).ConfigureAwait(false);
                return;
            }

            if (path == "/api/health" || path == "")
            {
                var status = StatusRequested?.Invoke() ?? new { ok = true };
                await WriteJsonAsync(resp, 200, status).ConfigureAwait(false);
                return;
            }

            if (path == "/api/log" && req.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase))
            {
                string body = await ReadBodyAsync(req).ConfigureAwait(false);
                Log($"PLUGIN: {body}");
                await WriteJsonAsync(resp, 200, new { ok = true }).ConfigureAwait(false);
                return;
            }

            if (path == "/api/timeline" && req.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase))
            {
                string body = await ReadBodyAsync(req).ConfigureAwait(false);
                var payload = JsonSerializer.Deserialize<TimelinePayload>(body);
                if (payload != null)
                {
                    Log($"TIMELINE: song={payload.SongId} name={payload.SongName} dur={payload.Duration:F1} cover={(string.IsNullOrEmpty(payload.CoverUrl) ? "NO" : "YES")} lines={payload.Lines?.Count ?? 0}");
                    TimelineReceived?.Invoke(payload);
                }
                await WriteJsonAsync(resp, 200, new { ok = true }).ConfigureAwait(false);
                return;
            }

            if (path == "/api/playback" && req.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase))
            {
                string body = await ReadBodyAsync(req).ConfigureAwait(false);
                var payload = JsonSerializer.Deserialize<PlaybackPayload>(body);
                if (payload != null)
                {
                    PlaybackReceived?.Invoke(payload);
                }
                await WriteJsonAsync(resp, 200, new { ok = true }).ConfigureAwait(false);
                return;
            }

            if (path == "/api/lyrics" && req.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase))
            {
                string body = await ReadBodyAsync(req).ConfigureAwait(false);
                var payload = JsonSerializer.Deserialize<LyricPayload>(body);
                if (payload != null)
                {
                    Log($"LYRICS: {payload.Primary}");
                    LyricsReceived?.Invoke(payload);
                }
                await WriteJsonAsync(resp, 200, new { ok = true }).ConfigureAwait(false);
                return;
            }

            if (path == "/api/config" && req.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase))
            {
                string body = await ReadBodyAsync(req).ConfigureAwait(false);
                var map = ParseConfigBody(body);
                if (map.Count > 0)
                {
                    ConfigReceived?.Invoke(map);
                }
                await WriteJsonAsync(resp, 200, new { ok = true, updated = map.Count }).ConfigureAwait(false);
                return;
            }

            if (path == "/api/window" && req.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase))
            {
                string body = await ReadBodyAsync(req).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("action", out var actionEl))
                {
                    string? action = actionEl.GetString();
                    if (!string.IsNullOrWhiteSpace(action))
                    {
                        WindowCommandReceived?.Invoke(action);
                    }
                }
                await WriteJsonAsync(resp, 200, new { ok = true }).ConfigureAwait(false);
                return;
            }

            await WriteJsonAsync(resp, 404, new { ok = false, error = "not_found" }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            try
            {
                await WriteJsonAsync(resp, 400, new { ok = false, error = ex.Message }).ConfigureAwait(false);
            }
            catch
            {
                // ignore
            }
        }
    }

    private static Dictionary<string, string> ParseConfigBody(string body)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return result;
        }

        if (root.TryGetProperty("key", out var keyEl) && root.TryGetProperty("value", out var valEl))
        {
            string? key = keyEl.GetString();
            if (!string.IsNullOrWhiteSpace(key))
            {
                result[key] = JsonElementToString(valEl);
            }
            return result;
        }

        if (root.TryGetProperty("items", out var itemsEl) && itemsEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in itemsEl.EnumerateObject())
            {
                result[prop.Name] = JsonElementToString(prop.Value);
            }
            return result;
        }

        foreach (var prop in root.EnumerateObject())
        {
            result[prop.Name] = JsonElementToString(prop.Value);
        }
        return result;
    }

    private static string JsonElementToString(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.String => el.GetString() ?? "",
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Number => el.GetRawText(),
        _ => el.GetRawText(),
    };

    private static async Task<string> ReadBodyAsync(HttpListenerRequest req)
    {
        using var reader = new StreamReader(req.InputStream, Encoding.UTF8);
        return await reader.ReadToEndAsync().ConfigureAwait(false);
    }

    private static async Task WriteJsonAsync(HttpListenerResponse resp, int statusCode, object data)
    {
        byte[] buffer = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(data));
        resp.StatusCode = statusCode;
        resp.ContentType = "application/json; charset=utf-8";
        resp.ContentLength64 = buffer.Length;
        await resp.OutputStream.WriteAsync(buffer, 0, buffer.Length).ConfigureAwait(false);
        resp.Close();
    }

    public void Dispose()
    {
        _cts.Cancel();
        try
        {
            if (_listener.IsListening)
            {
                _listener.Stop();
            }
            _listener.Close();
        }
        catch
        {
            // ignore
        }
        _cts.Dispose();
    }
}
