using System.Collections.Specialized;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Web;

namespace desq.Core;

/// <summary>
/// Loopback HTTP debug API (Debug build on by default; endpoint table: DBGAPI.md).
/// Routing: a route table replaces the old if-chain — each domain partial registers its
/// handlers via RegisterXxx() (Meta/State/Chat/Push/Shop/Chrome), so adding an endpoint
/// is one Map line + one handler method in the matching domain file.
/// </summary>
public sealed partial class DebugApi : IDisposable
{
    private sealed class ApiError : Exception
    {
        public int Status { get; }
        public ApiError(int status, string message) : base(message) => Status = status;
    }

    private sealed record RawResponse(string ContentType, byte[] Bytes);

    private delegate Task<object?> ApiHandler(ApiRequest req);

    /// <summary>
    /// Single request context: lazily parsed JSON body (disposed after the handler) plus
    /// query/body field helpers that collapse the TryGetProperty boilerplate.
    /// </summary>
    private sealed class ApiRequest : IDisposable
    {
        private readonly string? _rawBody;
        private JsonDocument? _doc;

        public NameValueCollection Query { get; }

        /// <summary>Tail segment after the matched prefix (prefix routes only, e.g. DELETE /api/flags/{name})</summary>
        public string PathTail { get; internal set; } = "";

        public ApiRequest(string? rawBody, NameValueCollection query)
        {
            _rawBody = rawBody;
            Query = query;
        }

        /// <summary>Parsed JSON body (lazy); 400 when the request carries no body</summary>
        public JsonElement Body
        {
            get
            {
                if (_doc == null)
                {
                    if (string.IsNullOrWhiteSpace(_rawBody))
                        throw new ApiError(400, I18n.T("api.missing_body"));
                    _doc = JsonDocument.Parse(_rawBody);
                }
                return _doc.RootElement;
            }
        }

        public string RequireString(string property)
        {
            if (!Body.TryGetProperty(property, out var v) || v.ValueKind != JsonValueKind.String)
                throw new ApiError(400, I18n.T("api.missing_field", property));
            return v.GetString()!;
        }

        public string? OptString(string property) =>
            Body.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String
                ? v.GetString() : null;

        public int? OptInt(string property) =>
            Body.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.Number
                ? v.GetInt32() : null;

        public long? OptLong(string property) =>
            Body.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.Number
                ? v.GetInt64() : null;

        /// <summary>Optional boolean; only True/False kinds count, anything else falls back</summary>
        public bool OptBool(string property, bool fallback = false) =>
            Body.TryGetProperty(property, out var v) &&
            (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.False)
                ? v.GetBoolean() : fallback;

        public int QueryInt(string name, int fallback) =>
            int.TryParse(Query[name], out var n) ? n : fallback;

        public long? QueryLong(string name) =>
            long.TryParse(Query[name], out var n) ? n : null;

        public void Dispose() => _doc?.Dispose();
    }

    private static readonly DateTime StartedAt = DateTime.Now;
    private static readonly JsonSerializerOptions JsonOut = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly HttpListener _listener = new();
    private readonly AppHost _host;
    private readonly CancellationTokenSource _cts = new();
    private readonly Dictionary<(string Method, string Path), ApiHandler> _routes = new();
    private readonly List<(string Method, string Prefix, ApiHandler Handler)> _prefixRoutes = new();
    private Task? _loop;

    public DebugApi(AppHost host, int port)
    {
        _host = host;
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        BuildRoutes();
    }

    private void BuildRoutes()
    {
        RegisterMeta();
        RegisterState();
        RegisterChat();
        RegisterPush();
        RegisterShop();
        RegisterChrome();
    }

    private void Map(string method, string path, Func<ApiRequest, object?> handler) =>
        _routes[(method, path)] = req => Task.FromResult(handler(req));

    private void Map(string method, string path, ApiHandler handler) =>
        _routes[(method, path)] = handler;

    /// <summary>Prefix route (only DELETE /api/flags/{name} and /api/store/{name}); the handler reads req.PathTail</summary>
    private void MapPrefix(string method, string prefix, Func<ApiRequest, object?> handler) =>
        _prefixRoutes.Add((method, prefix, req => Task.FromResult(handler(req))));

    private void MapPrefix(string method, string prefix, ApiHandler handler) =>
        _prefixRoutes.Add((method, prefix, handler));

    public void Start()
    {
        _listener.Start();
        _loop = Task.Run(AcceptLoop);
        DebugLog.Info("debugapi", I18n.T("log.debugapi.listening", _listener.Prefixes.First()));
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
                DebugLog.Error("debugapi", ex.Message);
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
                using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                body = await reader.ReadToEndAsync();
            }
            var url = ctx.Request.Url!;
            using var req = new ApiRequest(body, HttpUtility.ParseQueryString(url.Query));
            var data = await Route(ctx.Request.HttpMethod, url.AbsolutePath.TrimEnd('/'), req);
            if (data is RawResponse raw)
            {
                try
                {
                    ctx.Response.ContentType = raw.ContentType;
                    ctx.Response.StatusCode = 200;
                    ctx.Response.ContentLength64 = raw.Bytes.Length;
                    await ctx.Response.OutputStream.WriteAsync(raw.Bytes);
                }
                catch (Exception)
                {
                }
                ctx.Response.Close();
                return;
            }
            payload = new { ok = true, data };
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

    private Task<object?> Route(string method, string path, ApiRequest req)
    {
        if (_routes.TryGetValue((method, path), out var handler))
            return handler(req);
        foreach (var (m, prefix, h) in _prefixRoutes)
        {
            if (method != m || !path.StartsWith(prefix, StringComparison.Ordinal)) continue;
            req.PathTail = path[prefix.Length..];
            return h(req);
        }
        throw new ApiError(404, I18n.T("api.not_found", method, path));
    }

    /// <summary>Marshal onto the UI thread (all stats/animator/tray/window access must go through this)</summary>
    private T Ui<T>(Func<T> action) => (T)_host.Window.Invoke(action);

    /// <summary>Action handling shared by the log viewer windows (chat window / push log) (must be called on the UI thread)</summary>
    private static object HandleLogWindow(string action, ApiRequest req,
        Action open, Action close, Func<Ui.ChatLogWindow?> get,
        string notOpenMessage, Func<object> state, string unknownActionKey)
    {
        Ui.ChatLogWindow Require() =>
            get() ?? throw new ApiError(400, notOpenMessage);
        switch (action)
        {
            case "open":
                open();
                break;
            case "close":
                close();
                break;
            case "scroll":
                Require().ScrollBy(req.OptInt("delta") ?? 0);
                break;
            case "older":
                Require().LoadOlder();
                break;
            case "move":
                Require().Location = MoveTo(req.Body);
                break;
            case "minimize":
                Require().WindowState = FormWindowState.Minimized;
                break;
            case "restore":
            {
                var w = Require();
                if (w.WindowState == FormWindowState.Minimized)
                    w.WindowState = FormWindowState.Normal;
                w.Activate();
                break;
            }
            case "to_bottom":
                Require().ScrollToBottom();
                break;
            case "copy":
            {
                var id = req.OptLong("id") ??
                    throw new ApiError(400, I18n.T("api.copy_needs_id"));
                if (!Require().CopyMessage(id, out var chars))
                    throw new ApiError(400, I18n.T("api.msg_not_loaded", id));
                return new { copied = true, chars, state = state() };
            }
            default:
                throw new ApiError(400, I18n.T(unknownActionKey, action));
        }
        return state();
    }

    private static object LogWindowState(Ui.ChatLogWindow? win) => new
    {
        open = win != null,
        loaded = win?.LoadedCount ?? 0,
        has_older = win?.HasOlder ?? false,
        scroll = win?.ScrollOffset ?? 0,
        bubble_max_w = win?.BubbleMaxWidth ?? 0,
        minimized = win?.WindowState == FormWindowState.Minimized,
        x = win?.Location.X ?? 0,
        y = win?.Location.Y ?? 0,
        width = win?.Width ?? 0,
        height = win?.Height ?? 0
    };

    /// <summary>Action handling shared by the item-grid windows (shop / inventory) (must be called on the UI thread)</summary>
    private static object GridWindowAction(string action, ApiRequest req,
        Action open, Action close, Func<Ui.ItemGridWindow?> get,
        string notOpenKey, Func<string, string> selectError, Func<object> state)
    {
        Ui.ItemGridWindow Require() =>
            get() ?? throw new ApiError(400, I18n.T(notOpenKey));
        switch (action)
        {
            case "open":
                open();
                break;
            case "close":
                close();
                break;
            case "tab":
            {
                var tab = req.RequireString("tab");
                if (!Require().SelectTab(tab))
                    throw new ApiError(400, I18n.T("api.unknown_tab", tab));
                break;
            }
            case "select":
            {
                var id = req.RequireString("id");
                if (!Require().SelectItem(id))
                    throw new ApiError(400, selectError(id));
                break;
            }
            case "scroll":
                Require().ScrollBy(req.OptInt("delta") ?? 0);
                break;
            case "move":
                Require().Location = MoveTo(req.Body);
                break;
            default:
                throw new ApiError(400, I18n.T("api.unknown_action_grid", action));
        }
        return state();
    }

    /// <summary>Target coordinates for the window move action (both x and y are required, to avoid ambiguity with a default axis)</summary>
    private static Point MoveTo(JsonElement doc)
    {
        if (!(doc.TryGetProperty("x", out var xv) && xv.ValueKind == JsonValueKind.Number &&
              doc.TryGetProperty("y", out var yv) && yv.ValueKind == JsonValueKind.Number))
            throw new ApiError(400, I18n.T("api.move_needs_xy"));
        return new Point(xv.GetInt32(), yv.GetInt32());
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _listener.Stop(); } catch (Exception) { }
        _listener.Close();
    }
}
