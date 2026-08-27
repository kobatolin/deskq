using System.Collections.Specialized;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Web;

namespace desq.Core;

public sealed class DebugApi : IDisposable
{
    private sealed class ApiError : Exception
    {
        public int Status { get; }
        public ApiError(int status, string message) : base(message) => Status = status;
    }

    private sealed record RawResponse(string ContentType, byte[] Bytes);

    private static readonly DateTime StartedAt = DateTime.Now;
    private static readonly JsonSerializerOptions JsonOut = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly HttpListener _listener = new();
    private readonly PetWindow _host;
    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;

    public DebugApi(PetWindow host, int port)
    {
        _host = host;
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
    }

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
            var data = await Route(ctx.Request.HttpMethod,
                ctx.Request.Url!.AbsolutePath.TrimEnd('/'),
                body,
                HttpUtility.ParseQueryString(ctx.Request.Url.Query));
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

    private async Task<object?> Route(string method, string path, string? body, NameValueCollection query)
    {
        if (method == "GET" && path == "/api/health")
            return new
            {
                version = typeof(DebugApi).Assembly.GetName().Version?.ToString(),
                uptime_sec = (int)(DateTime.Now - StartedAt).TotalSeconds
            };

        if (method == "GET" && path == "/api/state")
            return Ui(() => new
            {
                stats = _host.StatsRef.Snapshot(),
                flags = _host.FlagsRef,
                status = _host.AnimatorRef.CurrentStatus,
                transform = new
                {
                    flip_x = _host.AnimatorRef.FlipX,
                    flip_y = _host.AnimatorRef.FlipY,
                    rotate = _host.AnimatorRef.RotationDeg,
                    scale = _host.AnimatorRef.Scale
                },
                tts = new
                {
                    enabled = _host.LlmConfigRef.TtsEnabled,
                    voice = _host.TtsRef.CurrentVoice,
                    configured_voice = _host.LlmConfigRef.TtsVoice,
                    strip_pattern = _host.LlmConfigRef.TtsStripPattern
                },
                window = new
                {
                    x = _host.Location.X,
                    y = _host.Location.Y,
                    width = _host.Width,
                    height = _host.Height,
                    visible = _host.Visible,
                    topmost = _host.TopMostCurrent
                },
                expression = _host.ExpressionsRef.Current,
                hermes = new
                {
                    enabled = _host.LlmConfigRef.HermesEnabled ?? true,
                    bind = _host.LlmConfigRef.HermesBind,
                    port = _host.LlmConfigRef.HermesPort,
                    listening = _host.HermesListenerRef != null,
                    requests = _host.HermesListenerRef?.RequestCount ?? 0
                },
                mcp = new
                {
                    enabled = _host.LlmConfigRef.McpEnabled ?? true,
                    bind = _host.LlmConfigRef.McpBind,
                    port = _host.LlmConfigRef.McpPort,
                    running = _host.McpSidecarRef?.Running ?? false,
                    pid = _host.McpSidecarRef?.Pid
                },
                shop_window = ShopWindowState(),
                inventory_window = InventoryWindowState(),
                chat_window = ChatWindowState(),
                push_window = PushLogWindowState()
            });

        if (method == "GET" && path == "/api/expressions")
            return Ui(() => _host.ExpressionsRef.Available.Select(kv => new
            {
                key = kv.Key,
                desc = kv.Value,
                has_icon = _host.ExpressionsRef.HasIcon(kv.Key)
            }).ToList());

        if (method == "POST" && path == "/api/expression")
        {
            var doc = RequireBody(body);
            var key = RequireString(doc, "key");
            int? duration = doc.TryGetProperty("duration", out var d) &&
                d.ValueKind == JsonValueKind.Number ? d.GetInt32() : null;
            return Ui(() =>
            {
                _host.ExpressionsRef.Show(key, duration);
                return new
                {
                    shown = _host.ExpressionsRef.Current,
                    duration = duration ?? _host.ExpressionsRef.DefaultDurationSec
                };
            });
        }

        if (method == "GET" && path == "/api/stats")
            return Ui(() => _host.StatsRef.Snapshot());

        if (method == "POST" && path == "/api/stats")
        {
            var doc = RequireBody(body);
            return Ui(() =>
            {
                var s = _host.StatsRef;
                if (doc.TryGetProperty("energy", out var e)) s.Energy = e.GetInt32();
                if (doc.TryGetProperty("mood", out var m)) s.Mood = m.GetInt32();
                if (doc.TryGetProperty("favorability", out var f)) s.Favorability = f.GetInt32();
                if (doc.TryGetProperty("level", out var lv)) s.Level = lv.GetInt32();
                if (doc.TryGetProperty("exp", out var exp)) s.Exp = exp.GetInt32();
                if (doc.TryGetProperty("money", out var money)) s.Money = money.GetInt32();
                return s.Snapshot();
            });
        }

        if (method == "GET" && path == "/api/flags")
            return Ui(() => _host.FlagsRef.ToDictionary(kv => kv.Key, kv => kv.Value));

        if (method == "POST" && path == "/api/flags")
        {
            var doc = RequireBody(body);
            var name = RequireString(doc, "name");
            var value = doc.TryGetProperty("value", out var v) && v.GetBoolean();
            return Ui(() =>
            {
                _host.FlagsRef[name] = value;
                return new { name, value };
            });
        }

        if (method == "DELETE" && path.StartsWith("/api/flags/"))
        {
            var name = path["/api/flags/".Length..];
            return Ui(() => new { removed = _host.FlagsRef.Remove(name) });
        }

        if (method == "GET" && path == "/api/store")
            return Ui(() => _host.StoreRef.ToDictionary(
                kv => kv.Key, kv => Scripting.LuaHost.DecodeStoreRaw(kv.Value)));

        if (method == "POST" && path == "/api/store")
        {
            var doc = RequireBody(body);
            var name = RequireString(doc, "name");
            if (name.Length > 64)
                throw new ApiError(400, I18n.T("api.name_too_long"));
            if (!doc.TryGetProperty("value", out var v) ||
                (v.ValueKind != JsonValueKind.Number && v.ValueKind != JsonValueKind.String))
                throw new ApiError(400, I18n.T("api.missing_value"));
            var raw = v.ValueKind == JsonValueKind.Number
                ? Scripting.LuaHost.EncodeStoreNumber(v.GetDouble())
                : "s:" + (v.GetString() ?? "");
            if (raw.Length > 4098)
                throw new ApiError(400, I18n.T("api.value_too_long"));
            return Ui(() =>
            {
                _host.StoreRef[name] = raw;
                return new { name, value = Scripting.LuaHost.DecodeStoreRaw(raw) };
            });
        }

        if (method == "DELETE" && path.StartsWith("/api/store/"))
        {
            var name = path["/api/store/".Length..];
            return Ui(() => new { removed = _host.StoreRef.Remove(name) });
        }

        if (method == "GET" && path == "/api/animations")
            return _host.AnimatorRef.AvailableStatuses;

        if (method == "POST" && path == "/api/animation")
        {
            var doc = RequireBody(body);
            var status = RequireString(doc, "status");
            return Ui(() => new
            {
                applied = _host.AnimatorRef.SetStatus(status),
                current = _host.AnimatorRef.CurrentStatus
            });
        }

        if (method == "POST" && path == "/api/say")
        {
            var text = RequireString(RequireBody(body), "text");
            return Ui(() =>
            {
                _host.SayViaBubble(text);
                return new { shown = true, text };
            });
        }

        // Push entry point for the MCP sidecar: same pipeline as hermes /notify (push_log + bubble/expression/TTS/Lua);
        // loopback is token-free (same trust level as the other debug endpoints)
        if (method == "POST" && path == "/api/notify")
        {
            var doc = RequireBody(body);
            var text = RequireString(doc, "text");
            var emotion = doc.TryGetProperty("emotion", out var e) &&
                e.ValueKind == JsonValueKind.String ? e.GetString() : null;
            int? emotionDuration = doc.TryGetProperty("emotion_duration", out var ed) &&
                ed.ValueKind == JsonValueKind.Number ? ed.GetInt32() : null;
            int? duration = doc.TryGetProperty("duration", out var d) &&
                d.ValueKind == JsonValueKind.Number ? d.GetInt32() : null;
            var tts = doc.TryGetProperty("tts", out var t) && t.ValueKind == JsonValueKind.True;
            _host.HandleNotify(text, emotion, emotionDuration, duration, tts);
            return new { accepted = true };
        }

        if (method == "POST" && path == "/api/tts")
        {
            var text = RequireString(RequireBody(body), "text");
            return Ui(() =>
            {
                _host.SpeakViaTts(text);
                return new { spoken = true, text };
            });
        }

        if (method == "GET" && path == "/api/tts/voices")
            return Ui(() => new
            {
                voices = _host.TtsRef.GetVoices(),
                current = _host.TtsRef.CurrentVoice,
                configured = _host.LlmConfigRef.TtsVoice
            });

        if (method == "POST" && path == "/api/tts/voice")
        {
            var doc = RequireBody(body);
            var voice = doc.TryGetProperty("voice", out var v) &&
                        v.ValueKind == JsonValueKind.String
                ? v.GetString()
                : null;
            return Ui(() =>
            {
                if (!string.IsNullOrWhiteSpace(voice) &&
                    !_host.TtsRef.GetVoices().Contains(voice, StringComparer.OrdinalIgnoreCase))
                    throw new ApiError(400, I18n.T("api.unknown_voice", voice));
                var applied = _host.SetTtsVoice(voice);
                return new { applied, current = _host.TtsRef.CurrentVoice };
            });
        }

        if (method == "POST" && path == "/api/chat")
        {
            var doc = RequireBody(body);
            var text = RequireString(doc, "text");
            var mode = doc.TryGetProperty("mode", out var m) ? m.GetString() ?? "dry" : "dry";
            if (mode is not ("dry" or "real"))
                throw new ApiError(400, I18n.T("api.bad_mode"));
            return await _host.ApiChatAsync(text, mode);
        }

        if (method == "GET" && path == "/api/chat/cache")
            return _host.ChatCacheRef.Messages;

        if (method == "GET" && path == "/api/prompt")
            return Ui(() => new
            {
                user_prompt = _host.LlmConfigRef.UserPrompt,
                effective = _host.EffectiveSystemPrompt()
            });

        if (method == "POST" && path == "/api/prompt")
        {
            var doc = RequireBody(body);
            var prompt = doc.TryGetProperty("prompt", out var p) &&
                         p.ValueKind == JsonValueKind.String
                ? p.GetString()
                : null;
            return Ui(() =>
            {
                _host.SetUserPrompt(prompt);
                return new { applied = true, user_prompt = _host.LlmConfigRef.UserPrompt };
            });
        }

        if (method == "GET" && path == "/api/hover-card")
            return Ui(() =>
            {
                var bounds = _host.StatusCardRef.CardBounds;
                return new
                {
                    visible = _host.StatusCardRef.Visible,
                    bounds = bounds == null
                        ? null
                        : new { x = bounds.Value.X, y = bounds.Value.Y,
                                width = bounds.Value.Width, height = bounds.Value.Height },
                    theme = _host.StatusCardRef.ThemeName,
                    data = _host.StatusCardRef.CurrentData()
                };
            });

        if (method == "POST" && path == "/api/hover-card")
        {
            var doc = RequireBody(body);
            var visible = doc.TryGetProperty("visible", out var v) && v.GetBoolean();
            return Ui(() =>
            {
                if (visible) _host.StatusCardRef.Show();
                else _host.StatusCardRef.Hide();
                return new { visible = _host.StatusCardRef.Visible };
            });
        }

        if (method == "GET" && path == "/api/hover-card/snapshot")
            return new RawResponse("image/png",
                Ui(() => _host.StatusCardRef.RenderSnapshotPng()));

        if (method == "GET" && path == "/api/theme")
            return Ui(() => new
            {
                themes = _host.StatusCardRef.AvailableThemes,
                current = _host.StatusCardRef.ThemeName
            });

        if (method == "POST" && path == "/api/theme")
        {
            var name = RequireString(RequireBody(body), "name");
            return Ui(() =>
            {
                if (!_host.SetUiTheme(name))
                    throw new ApiError(400, I18n.T("api.unknown_theme", name));
                return new { applied = true, current = _host.StatusCardRef.ThemeName };
            });
        }

        if (method == "GET" && path == "/api/inventory")
            return Ui(() => _host.InventoryRef.Items);

        if (method == "POST" && path == "/api/inventory")
        {
            var doc = RequireBody(body);
            var item = RequireString(doc, "item");
            var count = doc.TryGetProperty("count", out var c) ? c.GetInt32() : 0;
            return Ui(() =>
            {
                _host.InventoryRef.Set(item, count);
                return _host.InventoryRef.Items;
            });
        }

        if (method == "POST" && path == "/api/inventory/use")
        {
            var item = RequireString(RequireBody(body), "item");
            return Ui(() =>
            {
                var (ok, reason) = _host.ShopRef.UseItem(item);
                if (!ok) throw new ApiError(400, reason!);
                _host.InventoryWindowRef?.RefreshView();
                return new { used = item, inventory = _host.InventoryRef.Items };
            });
        }

        if (method == "POST" && path == "/api/inventory-window")
        {
            var doc = RequireBody(body);
            var action = RequireString(doc, "action");
            return Ui(() =>
            {
                switch (action)
                {
                    case "open":
                        _host.OpenInventoryWindow();
                        break;
                    case "close":
                        _host.CloseInventoryWindow();
                        break;
                    case "tab":
                    {
                        var win = RequireInventoryWindow();
                        var tab = RequireString(doc, "tab");
                        if (!win.SelectTab(tab)) throw new ApiError(400, I18n.T("api.unknown_tab", tab));
                        break;
                    }
                    case "select":
                    {
                        var win = RequireInventoryWindow();
                        var id = RequireString(doc, "id");
                        if (!win.SelectItem(id)) throw new ApiError(400, I18n.T("api.item_not_in_inventory", id));
                        break;
                    }
                    case "scroll":
                    {
                        var win = RequireInventoryWindow();
                        var delta = doc.TryGetProperty("delta", out var dv) &&
                            dv.ValueKind == JsonValueKind.Number ? dv.GetInt32() : 0;
                        win.ScrollBy(delta);
                        break;
                    }
                    case "move":
                        RequireInventoryWindow().Location = MoveTo(doc);
                        break;
                    default:
                        throw new ApiError(400, I18n.T("api.unknown_action_grid", action));
                }
                return InventoryWindowState();
            });
        }

        if (method == "GET" && path == "/api/shop")
            return Ui(() => _host.ShopRef.Items.Select(i => new
            {
                i.Id,
                i.Title,
                i.Kind,
                i.Price,
                effects = i.Effects,
                i.Emotion,
                desc = i.Description,
                has_icon = i.IconPath != null
            }).ToList());

        if (method == "POST" && path == "/api/shop/buy")
        {
            var id = RequireString(RequireBody(body), "id");
            return Ui(() =>
            {
                var r = _host.ShopRef.Buy(id);
                if (!r.Ok) throw new ApiError(400, r.Reason!);
                _host.ShopWindowRef?.RefreshView();
                return new { bought = id, r.Price, r.MoneyLeft };
            });
        }

        if (method == "POST" && path == "/api/shop-window")
        {
            var doc = RequireBody(body);
            var action = RequireString(doc, "action");
            return Ui(() =>
            {
                switch (action)
                {
                    case "open":
                        _host.OpenShopWindow();
                        break;
                    case "close":
                        _host.CloseShopWindow();
                        break;
                    case "tab":
                    {
                        var win = RequireShopWindow();
                        var tab = RequireString(doc, "tab");
                        if (!win.SelectTab(tab)) throw new ApiError(400, I18n.T("api.unknown_tab", tab));
                        break;
                    }
                    case "select":
                    {
                        var win = RequireShopWindow();
                        var id = RequireString(doc, "id");
                        if (!win.SelectItem(id)) throw new ApiError(400, I18n.T("shop.error_not_found", id));
                        break;
                    }
                    case "scroll":
                    {
                        var win = RequireShopWindow();
                        var delta = doc.TryGetProperty("delta", out var dv) &&
                            dv.ValueKind == JsonValueKind.Number ? dv.GetInt32() : 0;
                        win.ScrollBy(delta);
                        break;
                    }
                    case "move":
                        RequireShopWindow().Location = MoveTo(doc);
                        break;
                    default:
                        throw new ApiError(400, I18n.T("api.unknown_action_grid", action));
                }
                return ShopWindowState();
            });
        }

        if (method == "GET" && path == "/api/interactions")
            return Ui(() => new
            {
                categories = _host.InteractionsRef.All.ToDictionary(
                    kv => kv.Key,
                    kv => kv.Value.Select(d => new
                    {
                        d.Id,
                        d.Title,
                        d.DurationSec,
                        d.Interruptible,
                        effects = d.Effects,
                        require_level = d.RequireLevel,
                        require_item = d.RequireItem,
                        require_status = d.RequireStatus
                    }).ToList()),
                active = _host.InteractionsRef.ActiveInfo
            });

        if (method == "POST" && path == "/api/interaction")
        {
            var doc = RequireBody(body);
            var category = RequireString(doc, "category");
            var id = RequireString(doc, "id");
            return Ui(() =>
            {
                var r = _host.InteractionsRef.Start(category, id);
                if (!r.Ok) throw new ApiError(400, r.Reason!);
                return new { started = true, duration = r.DurationSec };
            });
        }

        if (method == "POST" && path == "/api/interaction/cancel")
        {
            RequireBody(body);
            return Ui(() =>
            {
                // No active interaction → 400; active but not interruptible → 200 with reason (preserves original semantics; do not compare message text)
                if (!_host.InteractionsRef.IsBusy)
                    throw new ApiError(400, I18n.T("interaction.none_active"));
                var r = _host.InteractionsRef.Cancel();
                return new
                {
                    cancelled = r.Cancelled,
                    reason = r.Reason,
                    ratio = r.Ratio,
                    settled = r.Settled,
                    penalty = r.Penalty
                };
            });
        }

        if (method == "GET" && path == "/api/dialogue")        {
            var limit = int.TryParse(query["limit"], out var n) ? n : 50;
            long? beforeId = long.TryParse(query["before_id"], out var b) ? b : null;
            return _host.PersistenceRef.ReadDialogue(limit, beforeId);
        }

        if (method == "POST" && path == "/api/chat-window")
        {
            var doc = RequireBody(body);
            var action = RequireString(doc, "action");
            Ui.ChatWindow RequireChat() =>
                _host.ChatWindowRef ?? throw new ApiError(400, I18n.T("api.chat_window_not_open"));
            switch (action)
            {
                case "open":
                    return Ui(() => { _host.OpenChatWindow(); return ChatWindowState(); });
                case "close":
                    return Ui(() => { _host.CloseChatWindow(); return ChatWindowState(); });
                case "scroll":
                {
                    var delta = doc.TryGetProperty("delta", out var dv) &&
                        dv.ValueKind == JsonValueKind.Number ? dv.GetInt32() : 0;
                    return Ui(() => { RequireChat().ScrollBy(delta); return ChatWindowState(); });
                }
                case "older":
                    return Ui(() => { RequireChat().LoadOlder(); return ChatWindowState(); });
                case "move":
                    return Ui(() => { RequireChat().Location = MoveTo(doc); return ChatWindowState(); });
                case "resize":
                {
                    if (!(doc.TryGetProperty("width", out var wv) && wv.ValueKind == JsonValueKind.Number &&
                          doc.TryGetProperty("height", out var hv) && hv.ValueKind == JsonValueKind.Number))
                        throw new ApiError(400, I18n.T("api.resize_needs_wh"));
                    return Ui(() =>
                    {
                        RequireChat().Size = new Size(wv.GetInt32(), hv.GetInt32());
                        return ChatWindowState();
                    });
                }
                case "input":
                {
                    var text = RequireString(doc, "text");
                    return Ui(() => { RequireChat().SetInput(text); return ChatWindowState(); });
                }
                case "send":
                {
                    var text = doc.TryGetProperty("text", out var t) &&
                        t.ValueKind == JsonValueKind.String ? t.GetString() : null;
                    var mode = doc.TryGetProperty("mode", out var m) &&
                        m.ValueKind == JsonValueKind.String ? m.GetString() ?? "real" : "real";
                    if (mode is not ("dry" or "real"))
                        throw new ApiError(400, I18n.T("api.bad_mode"));
                    Ui(() => RequireChat());
                    return await _host.ApiChatWindowSendAsync(text, mode);
                }
                default:
                    throw new ApiError(400, I18n.T("api.unknown_action_chat", action));
            }
        }

        if (method == "GET" && path == "/api/pushlog")
        {
            var limit = int.TryParse(query["limit"], out var n) ? n : 50;
            long? beforeId = long.TryParse(query["before_id"], out var b) ? b : null;
            return _host.PersistenceRef.ReadPushLog(limit, beforeId);
        }

        if (method == "POST" && path == "/api/push-window")
        {
            var doc = RequireBody(body);
            var action = RequireString(doc, "action");
            return Ui(() => HandleLogWindow(action, doc,
                _host.OpenPushLogWindow, _host.ClosePushLogWindow,
                () => _host.PushLogWindowRef, I18n.T("chatlog.title_push")));
        }

        if (method == "GET" && path == "/api/menu")
            return Ui(() => _host.TrayRef.ListMenuTitles());

        if (method == "POST" && path == "/api/menu")
        {
            var title = RequireString(RequireBody(body), "title");
            return Ui(() => new { clicked = _host.TrayRef.ClickMenuItem(title) });
        }

        if (method == "GET" && path == "/api/avatar-menu")
        {
            var menu = _host.AvatarMenuRef;
            if (menu == null) return Ui(() => Array.Empty<object>());
            return Ui(() => menu.List());
        }

        if (method == "POST" && path == "/api/avatar-menu/click")
        {
            var doc = RequireBody(body);
            var pathList = doc.TryGetProperty("path", out var p) && p.ValueKind == JsonValueKind.Array
                ? p.EnumerateArray().Select(e => e.GetString()!).Where(s => s != null).ToList()
                : new List<string>();
            if (pathList.Count == 0 && doc.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String)
                pathList.Add(t.GetString()!);

            return Ui(() =>
            {
                var menu = _host.AvatarMenuRef;
                if (menu == null) throw new ApiError(400, I18n.T("api.avatar_menu_not_ready"));
                var ok = menu.Click(pathList, out var reason);
                if (!ok) throw new ApiError(400, reason ?? I18n.T("api.click_failed"));
                return new { clicked = true };
            });
        }

        if (method == "GET" && path == "/api/overlays")
        {
            return Ui(() =>
            {
                static object? Bounds(Rectangle? r) => r == null
                    ? null
                    : new { x = r.Value.X, y = r.Value.Y, width = r.Value.Width, height = r.Value.Height };
                return new
                {
                    bubble = Bounds(_host.BubbleRef.CurrentBounds),
                    expression = Bounds(_host.ExpressionsRef.CurrentBounds),
                    status_card = Bounds(_host.StatusCardRef.CardBounds),
                    progress = Bounds(_host.InteractionsRef.ProgressBounds)
                };
            });
        }

        if (method == "POST" && path == "/api/lua/event")
        {
            var doc = RequireBody(body);
            var name = RequireString(doc, "name");
            var args = doc.TryGetProperty("args", out var a) &&
                       a.ValueKind == JsonValueKind.Array
                ? a.EnumerateArray().Select(ToClr).ToArray()
                : Array.Empty<object>();
            return Ui(() =>
            {
                _host.LuaRef.Emit(name, args);
                return new { emitted = name, args = args.Length };
            });
        }

        if (method == "POST" && path == "/api/window")
        {
            var doc = RequireBody(body);
            return Ui(() =>
            {
                if (doc.TryGetProperty("x", out var x) || doc.TryGetProperty("y", out var y))
                    _host.Location = new Point(
                        doc.TryGetProperty("x", out var xv) ? xv.GetInt32() : _host.Location.X,
                        doc.TryGetProperty("y", out var yv) ? yv.GetInt32() : _host.Location.Y);
                if (doc.TryGetProperty("visible", out var vis)) _host.Visible = vis.GetBoolean();
                if (doc.TryGetProperty("topmost", out var top)) _host.SetTopMost(top.GetBoolean());
                return new
                {
                    x = _host.Location.X,
                    y = _host.Location.Y,
                    visible = _host.Visible,
                    topmost = _host.TopMostCurrent
                };
            });
        }

        if (method == "POST" && path == "/api/state/eval")
            return Ui(() =>
            {
                var (status, mood, say) = _host.StateMachineRef.PeekStatus();
                _host.StateMachineRef.Evaluate();
                return new { evaluated = status, current = _host.AnimatorRef.CurrentStatus, mood, say };
            });

        if (method == "GET" && path == "/api/logs")
        {
            var limit = int.TryParse(query["limit"], out var n) ? n : 100;
            return DebugLog.Snapshot(limit);
        }

        if (method == "GET" && path == "/api/config")
        {
            var cfg = _host.LlmConfigRef;
            return new
            {
                base_url = cfg.BaseUrl,
                model = cfg.Model,
                api_mode = cfg.ApiMode,
                conversation = cfg.Conversation,
                max_reply_chars = cfg.MaxReplyChars,
                tts_enabled = cfg.TtsEnabled,
                tts_engine = cfg.TtsEngine,
                tts_voice = cfg.TtsVoice,
                tts_strip_pattern = cfg.TtsStripPattern,
                user_prompt = cfg.UserPrompt,
                ui_theme = cfg.UiTheme,
                avatar_pack = cfg.AvatarPack,
                window_x = cfg.WindowX,
                window_y = cfg.WindowY,
                hover_card_delay_ms = cfg.HoverCardDelayMs,
                interaction_llm_ratio = cfg.InteractionLlmRatio,
                state_sticky = cfg.StateSticky,
                state_jitter = cfg.StateJitter,
                state_say_chance = cfg.StateSayChance,
                state_idle_say_chance = cfg.StateIdleSayChance,
                state_idle_say_cooldown_sec = cfg.StateIdleSayCooldownSec,
                autonomy_cooldown_sec = cfg.AutonomyCooldownSec,
                state_switch_cooldown_sec = cfg.StateSwitchCooldownSec,
                sys_probe_interval_ms = cfg.SysProbeIntervalMs,
                bubble_duration_scale = cfg.BubbleDurationScale,
                bubble_duration_min = cfg.BubbleDurationMinSec,
                bubble_duration_max = cfg.BubbleDurationMaxSec,
                expression_duration_sec = cfg.ExpressionDurationSec,
                has_api_key = cfg.HasApiKey,
                debug_api_enabled = cfg.DebugApiEnabled,
                debug_api_port = cfg.DebugApiPort,
                hermes_enabled = cfg.HermesEnabled,
                hermes_bind = cfg.HermesBind,
                hermes_port = cfg.HermesPort,
                hermes_token_configured = !string.IsNullOrEmpty(cfg.HermesToken),
                max_bubble_chars = cfg.MaxBubbleChars,
                mcp_enabled = cfg.McpEnabled,
                mcp_bind = cfg.McpBind,
                mcp_port = cfg.McpPort,
                chat_send_shortcut = cfg.ChatSendShortcut,
                ui_language = cfg.UiLanguage
            };
        }

        // i18n audit: current language, loaded language layers, missing-key list (empty = no missing translations)
        if (method == "GET" && path == "/api/i18n")
        {
            return new
            {
                lang = I18n.Lang,
                configured = _host.LlmConfigRef.UiLanguage,
                available = I18n.AvailableLanguages,
                missing_keys = I18n.MissingKeys
            };
        }

        // debug-only Lua chunk eval: verifies pet.* APIs without a temporary plugin; runs on the UI thread
        if (method == "POST" && path == "/api/lua/eval")
        {
            var doc = RequireBody(body);
            var code = RequireString(doc, "code");
            return Ui(() => _host.LuaRef.Eval(code));
        }

        // SystemProbe cached snapshot (thread-safe read, no UI marshal needed)
        if (method == "GET" && path == "/api/sysinfo")
        {
            var s = _host.SysProbeRef?.Current ?? default;
            return new { cpu = s.Cpu, ram = s.Ram, ts = s.Ts };
        }

        throw new ApiError(404, I18n.T("api.not_found", method, path));
    }

    private T Ui<T>(Func<T> action) => (T)_host.Invoke(action);

    /// <summary>Shop window state snapshot (must be called on the UI thread)</summary>
    private object ShopWindowState()
    {
        var win = _host.ShopWindowRef;
        return new
        {
            open = win != null,
            tab = win?.CurrentTab,
            selected = win?.SelectedId,
            selected_inventory = win?.SelectedInventoryCount,
            scroll = win?.ScrollOffset ?? 0,
            hint = win?.Hint
        };
    }

    private Ui.ShopWindow RequireShopWindow() =>
        _host.ShopWindowRef ?? throw new ApiError(400, I18n.T("api.shop_window_not_open"));

    /// <summary>Inventory window state snapshot (must be called on the UI thread)</summary>
    private object InventoryWindowState()
    {
        var win = _host.InventoryWindowRef;
        return new
        {
            open = win != null,
            tab = win?.CurrentTab,
            selected = win?.SelectedId,
            selected_count = win?.SelectedCount,
            scroll = win?.ScrollOffset ?? 0,
            hint = win?.Hint
        };
    }

    private Ui.InventoryWindow RequireInventoryWindow() =>
        _host.InventoryWindowRef ?? throw new ApiError(400, I18n.T("api.inventory_window_not_open"));

    /// <summary>Chat window state snapshot (must be called on the UI thread)</summary>
    private object ChatWindowState()
    {
        var w = _host.ChatWindowRef;
        return new
        {
            open = w != null,
            loaded = w?.LoadedCount ?? 0,
            has_older = w?.HasOlder ?? false,
            scroll = w?.ScrollOffset ?? 0,
            thinking = w?.IsThinking ?? false,
            input_chars = w?.InputText.Length ?? 0,
            width = w?.Width ?? 0,
            height = w?.Height ?? 0
        };
    }

    /// <summary>Push log window state snapshot (must be called on the UI thread)</summary>
    private object PushLogWindowState() => LogWindowState(_host.PushLogWindowRef);

    private static object LogWindowState(Ui.ChatLogWindow? win) => new
    {
        open = win != null,
        loaded = win?.LoadedCount ?? 0,
        has_older = win?.HasOlder ?? false,
        scroll = win?.ScrollOffset ?? 0
    };

    /// <summary>Action handling shared by the log viewer windows (chat log / push log) (must be called on the UI thread)</summary>
    private static object HandleLogWindow(string action, JsonElement doc,
        Action open, Action close, Func<Ui.ChatLogWindow?> get, string name)
    {
        Ui.ChatLogWindow Require() =>
            get() ?? throw new ApiError(400, I18n.T("api.log_window_not_open", name));
        switch (action)
        {
            case "open":
                open();
                break;
            case "close":
                close();
                break;
            case "scroll":
            {
                var delta = doc.TryGetProperty("delta", out var dv) &&
                    dv.ValueKind == JsonValueKind.Number ? dv.GetInt32() : 0;
                Require().ScrollBy(delta);
                break;
            }
            case "older":
                Require().LoadOlder();
                break;
            case "move":
                Require().Location = MoveTo(doc);
                break;
            default:
                throw new ApiError(400, I18n.T("api.unknown_action_log", action));
        }
        return LogWindowState(get());
    }

    /// <summary>Target coordinates for the window move action (both x and y are required, to avoid ambiguity with a default axis)</summary>
    private static Point MoveTo(JsonElement doc)
    {
        if (!(doc.TryGetProperty("x", out var xv) && xv.ValueKind == JsonValueKind.Number &&
              doc.TryGetProperty("y", out var yv) && yv.ValueKind == JsonValueKind.Number))
            throw new ApiError(400, I18n.T("api.move_needs_xy"));
        return new Point(xv.GetInt32(), yv.GetInt32());
    }

    private static JsonElement RequireBody(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            throw new ApiError(400, I18n.T("api.missing_body"));
        return JsonDocument.Parse(body).RootElement;
    }

    private static string RequireString(JsonElement doc, string property)
    {
        if (!doc.TryGetProperty(property, out var v) || v.ValueKind != JsonValueKind.String)
            throw new ApiError(400, I18n.T("api.missing_field", property));
        return v.GetString()!;
    }

    private static object ToClr(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.String => el.GetString()!,
        JsonValueKind.Number => el.TryGetInt64(out var l) ? l : el.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => el.ToString()
    };

    public void Dispose()
    {
        _cts.Cancel();
        try { _listener.Stop(); } catch (Exception) { }
        _listener.Close();
    }
}
