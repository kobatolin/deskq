using System.Text.Json;

namespace desq.Core;

/// <summary>Pet state endpoints: full state snapshot, stats, flags, Lua store, animations, state machine eval.</summary>
public sealed partial class DebugApi
{
    private void RegisterState()
    {
        Map("GET", "/api/state", State);
        Map("GET", "/api/stats", StatsGet);
        Map("POST", "/api/stats", StatsPost);
        Map("GET", "/api/flags", FlagsGet);
        Map("POST", "/api/flags", FlagsPost);
        MapPrefix("DELETE", "/api/flags/", FlagsDelete);
        Map("GET", "/api/store", StoreGet);
        Map("POST", "/api/store", StorePost);
        MapPrefix("DELETE", "/api/store/", StoreDelete);
        Map("GET", "/api/animations", Animations);
        Map("POST", "/api/animation", AnimationSet);
        Map("POST", "/api/state/eval", StateEval);
    }

    private object State(ApiRequest _) => Ui(() => new
    {
        stats = _host.Stats.Snapshot(),
        flags = _host.Flags,
        status = _host.Animator.CurrentStatus,
        transform = new
        {
            flip_x = _host.Animator.FlipX,
            flip_y = _host.Animator.FlipY,
            rotate = _host.Animator.RotationDeg,
            scale = _host.Animator.Scale
        },
        tts = new
        {
            enabled = _host.LlmConfig.TtsEnabled,
            voice = _host.Tts.CurrentVoice,
            configured_voice = _host.LlmConfig.TtsVoice,
            strip_pattern = _host.LlmConfig.TtsStripPattern
        },
        window = new
        {
            x = _host.Window.Location.X,
            y = _host.Window.Location.Y,
            width = _host.Window.Width,
            height = _host.Window.Height,
            visible = _host.Window.Visible,
            topmost = _host.Window.TopMostCurrent
        },
        expression = _host.Expressions.Current,
        hermes = new
        {
            enabled = _host.LlmConfig.HermesEnabled ?? true,
            bind = _host.LlmConfig.HermesBind,
            port = _host.LlmConfig.HermesPort,
            listening = _host.HermesListener != null,
            requests = _host.HermesListener?.RequestCount ?? 0
        },
        mcp = new
        {
            enabled = _host.LlmConfig.McpEnabled ?? true,
            bind = _host.LlmConfig.McpBind,
            port = _host.LlmConfig.McpPort,
            running = _host.McpSidecar?.Running ?? false,
            pid = _host.McpSidecar?.Pid
        },
        shop_window = ShopWindowState(),
        inventory_window = InventoryWindowState(),
        chat_window = ChatWindowState(),
        push_window = PushLogWindowState()
    });

    private object StatsGet(ApiRequest _) => Ui(() => _host.Stats.Snapshot());

    private object StatsPost(ApiRequest req)
    {
        var doc = req.Body;
        return Ui(() =>
        {
            var s = _host.Stats;
            if (doc.TryGetProperty("energy", out var e)) s.Energy = e.GetInt32();
            if (doc.TryGetProperty("hunger", out var h)) s.Hunger = h.GetInt32();
            if (doc.TryGetProperty("thirst", out var t)) s.Thirst = t.GetInt32();
            if (doc.TryGetProperty("mood", out var m)) s.Mood = m.GetInt32();
            if (doc.TryGetProperty("favorability", out var f)) s.Favorability = f.GetInt32();
            if (doc.TryGetProperty("level", out var lv)) s.Level = lv.GetInt32();
            if (doc.TryGetProperty("exp", out var exp)) s.Exp = exp.GetInt32();
            if (doc.TryGetProperty("money", out var money)) s.Money = money.GetInt32();
            return s.Snapshot();
        });
    }

    private object FlagsGet(ApiRequest _) =>
        Ui(() => _host.Flags.ToDictionary(kv => kv.Key, kv => kv.Value));

    private object FlagsPost(ApiRequest req)
    {
        var doc = req.Body;
        var name = req.RequireString("name");
        var value = doc.TryGetProperty("value", out var v) && v.GetBoolean();
        return Ui(() =>
        {
            _host.Flags[name] = value;
            return new { name, value };
        });
    }

    private object FlagsDelete(ApiRequest req) =>
        Ui(() => new { removed = _host.Flags.Remove(req.PathTail) });

    private object StoreGet(ApiRequest _) => Ui(() => _host.Store.ToDictionary(
        kv => kv.Key, kv => Scripting.LuaHost.DecodeStoreRaw(kv.Value)));

    private object StorePost(ApiRequest req)
    {
        var doc = req.Body;
        var name = req.RequireString("name");
        if (name.Length > 64)
            throw new ApiError(400, I18n.T("api.name_too_long"));
        if (!doc.TryGetProperty("value", out var v) ||
            (v.ValueKind != JsonValueKind.Number &&
             v.ValueKind != JsonValueKind.String))
            throw new ApiError(400, I18n.T("api.missing_value"));
        var raw = v.ValueKind == JsonValueKind.Number
            ? Scripting.LuaHost.EncodeStoreNumber(v.GetDouble())
            : "s:" + (v.GetString() ?? "");
        if (raw.Length > 4098)
            throw new ApiError(400, I18n.T("api.value_too_long"));
        return Ui(() =>
        {
            _host.Store[name] = raw;
            return new { name, value = Scripting.LuaHost.DecodeStoreRaw(raw) };
        });
    }

    private object StoreDelete(ApiRequest req) =>
        Ui(() => new { removed = _host.Store.Remove(req.PathTail) });

    private object Animations(ApiRequest _) => _host.Animator.AvailableStatuses;

    private object AnimationSet(ApiRequest req)
    {
        var status = req.RequireString("status");
        return Ui(() => new
        {
            applied = _host.Animator.SetStatus(status),
            current = _host.Animator.CurrentStatus
        });
    }

    private object StateEval(ApiRequest _) => Ui(() =>
    {
        var (status, mood, say) = _host.StateMachine.PeekStatus();
        _host.StateMachine.Evaluate();
        return new { evaluated = status, current = _host.Animator.CurrentStatus, mood, say };
    });
}
