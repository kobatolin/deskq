using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace desq.Core;

/// <summary>
/// Push receiver endpoint of the Hermes Agent message gateway.
/// Listens on a configurable address (default 127.0.0.1; set to + to expose it on the LAN),
/// on POST /notify it marshals text/emotion/tts etc. to the UI thread and fires the Lua event hermes.
/// </summary>
public sealed class HermesListener : IDisposable
{
    private sealed class ApiError : Exception
    {
        public int Status { get; }
        public ApiError(int status, string message) : base(message) => Status = status;
    }

    private static readonly JsonSerializerOptions JsonOut = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static string Version => typeof(HermesListener).Assembly.GetName().Version?.ToString() ?? "0.0.0.0";
    private const int ProtocolVersion = 1;

    private readonly HttpListener _listener = new();
    private readonly PetWindow _host;
    private readonly string? _token;
    private readonly int _maxBodyBytes = 65536;
    private readonly int _rateLimitPerMinute = 30;
    private readonly TimeSpan _rateWindow = TimeSpan.FromMinutes(1);
    private readonly ConcurrentDictionary<string, Queue<DateTime>> _rateBuckets = new();
    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;
    private long _requestCount;

    public HermesListener(PetWindow host, string bind, int port, string? token)
    {
        _host = host;
        _token = token;
        var effectiveBind = string.IsNullOrWhiteSpace(bind) ? "127.0.0.1" : bind.Trim();
        _listener.Prefixes.Add($"http://{effectiveBind}:{port}/");
    }

    public long RequestCount => Interlocked.Read(ref _requestCount);

    public void Start()
    {
        _listener.Start();
        _loop = Task.Run(AcceptLoop);
        DebugLog.Info("hermes", I18n.T("log.hermes.listening", _listener.Prefixes.First()));
    }

    private async Task AcceptLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = await _listener.GetContextAsync();
            }
            catch (Exception) when (_cts.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                DebugLog.Error("hermes", ex.Message);
                continue;
            }
            _ = Task.Run(() => HandleAsync(ctx));
        }
    }

    private async Task HandleAsync(HttpListenerContext ctx)
    {
        object payload;
        var status = 200;
        try
        {
            string? body = null;
            if (ctx.Request.HasEntityBody)
            {
                if (ctx.Request.ContentLength64 > _maxBodyBytes)
                    throw new ApiError(413, I18n.T("api.body_too_large"));

                using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                body = await reader.ReadToEndAsync();
                if (Encoding.UTF8.GetByteCount(body) > _maxBodyBytes)
                    throw new ApiError(413, I18n.T("api.body_too_large"));
            }

            var path = ctx.Request.Url!.AbsolutePath.TrimEnd('/');
            if (ctx.Request.HttpMethod == "GET" && path == "/health")
            {
                payload = new
                {
                    ok = true,
                    service = "desq-hermes",
                    version = Version,
                    protocol_version = ProtocolVersion,
                    auth_required = !string.IsNullOrEmpty(_token),
                    max_text_length = _host.LlmConfigRef.MaxBubbleChars
                };
            }
            else if (ctx.Request.HttpMethod == "GET" && path == "/manifest")
            {
                payload = new { ok = true, data = await HandleManifestAsync(ctx) };
            }
            else if (ctx.Request.HttpMethod == "POST" && path == "/notify")
            {
                await HandleNotifyAsync(ctx, body);
                payload = new { ok = true };
            }
            else
            {
                throw new ApiError(404, I18n.T("api.unknown_path"));
            }
        }
        catch (ApiError ex)
        {
            status = ex.Status;
            payload = new { ok = false, error = ex.Message };
        }
        catch (JsonException)
        {
            status = 400;
            payload = new { ok = false, error = I18n.T("api.bad_json") };
        }
        catch (Exception ex)
        {
            status = 500;
            payload = new { ok = false, error = ex.Message };
        }

        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOut);
            ctx.Response.ContentType = "application/json; charset=utf-8";
            ctx.Response.StatusCode = status;
            ctx.Response.ContentLength64 = bytes.Length;
            await ctx.Response.OutputStream.WriteAsync(bytes);
        }
        catch (Exception)
        {
        }
        ctx.Response.Close();
    }

    private async Task<object> HandleManifestAsync(HttpListenerContext ctx)
    {
        RequireToken(ctx);

        var ip = ctx.Request.RemoteEndPoint?.Address?.ToString() ?? "unknown";
        if (!CheckRateLimit(ip))
            throw new ApiError(429, I18n.T("api.rate_limited"));

        Interlocked.Increment(ref _requestCount);
        DebugLog.Info("hermes", I18n.T("log.hermes.manifest"));

        // manifest data is read on the UI thread to avoid racing with loading/registration
        return _host.Invoke(BuildManifest);
    }

    private object BuildManifest()
    {
        var cfg = _host.LlmConfigRef;
        return new
        {
            version = Version,
            protocol_version = ProtocolVersion,
            server = "desq-hermes",
            max_text_length = cfg.MaxBubbleChars,
            bind = cfg.HermesBind,
            port = cfg.HermesPort,
            endpoints = new { health = "/health", manifest = "/manifest", notify = "/notify" },
            emotions = _host.ExpressionsRef.Available.Keys.ToList(),
            actions = _host.AnimatorRef.AvailableStatuses
                .Where(s => s.StartsWith("action/", StringComparison.OrdinalIgnoreCase))
                .ToList(),
            interactions = _host.InteractionsRef.All.ToDictionary(
                kv => kv.Key,
                kv => kv.Value.Select(d => new { d.Id, d.Title, d.DurationSec }).ToList())
        };
    }

    private async Task HandleNotifyAsync(HttpListenerContext ctx, string? body)
    {
        RequireToken(ctx);

        var ip = ctx.Request.RemoteEndPoint?.Address?.ToString() ?? "unknown";
        if (!CheckRateLimit(ip))
            throw new ApiError(429, I18n.T("api.rate_limited"));

        var doc = string.IsNullOrWhiteSpace(body)
            ? throw new ApiError(400, I18n.T("api.missing_body"))
            : JsonDocument.Parse(body).RootElement;

        var text = doc.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String
            ? t.GetString()
            : throw new ApiError(400, I18n.T("api.missing_text"));

        var emotion = doc.TryGetProperty("emotion", out var e) && e.ValueKind == JsonValueKind.String
            ? e.GetString()
            : null;
        var emotionDuration = doc.TryGetProperty("emotion_duration", out var ed) &&
                              ed.ValueKind == JsonValueKind.Number
            ? ed.GetInt32()
            : (int?)null;
        var duration = doc.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number
            ? d.GetInt32()
            : (int?)null;
        var tts = doc.TryGetProperty("tts", out var ttsEl) && ttsEl.ValueKind == JsonValueKind.True;

        Interlocked.Increment(ref _requestCount);
        DebugLog.Info("hermes", I18n.T("log.hermes.notify", text![..Math.Min(text!.Length, 40)] + (text!.Length > 40 ? "..." : "")));

        // all checks passed; take the unified push pipeline (persist to push_log + react on the UI thread)
        _host.HandleNotify(text!, emotion, emotionDuration, duration, tts);

        await Task.CompletedTask;
    }

    private void RequireToken(HttpListenerContext ctx)
    {
        if (string.IsNullOrEmpty(_token)) return;

        var provided = ctx.Request.Headers["X-Deskq-Token"]
                       ?? ctx.Request.Headers["Authorization"];
        if (!string.IsNullOrEmpty(provided) &&
            provided.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            provided = provided["Bearer ".Length..].Trim();

        if (!string.Equals(provided, _token, StringComparison.Ordinal))
            throw new ApiError(401, I18n.T("api.bad_token"));
    }

    private bool CheckRateLimit(string ip)
    {
        var now = DateTime.UtcNow;
        var queue = _rateBuckets.GetOrAdd(ip, _ => new Queue<DateTime>());
        lock (queue)
        {
            while (queue.Count > 0 && now - queue.Peek() > _rateWindow)
                queue.Dequeue();
            if (queue.Count >= _rateLimitPerMinute)
                return false;
            queue.Enqueue(now);
            return true;
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _listener.Stop(); } catch (Exception) { }
        _listener.Close();
    }
}
