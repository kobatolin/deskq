using System.Text.Json;

namespace desq.Core;

/// <summary>Meta endpoints: process info, config view, logs, i18n audit, system probe, Lua hooks.</summary>
public sealed partial class DebugApi
{
    private void RegisterMeta()
    {
        Map("GET", "/api/health", Health);
        Map("GET", "/api/config", Config);
        Map("GET", "/api/logs", Logs);
        Map("GET", "/api/i18n", I18nAudit);
        Map("GET", "/api/sysinfo", SysInfo);
        Map("POST", "/api/lua/event", LuaEvent);
        Map("POST", "/api/lua/eval", LuaEval);
    }

    private object Health(ApiRequest _) => new
    {
        version = typeof(DebugApi).Assembly.GetName().Version?.ToString(),
        uptime_sec = (int)(DateTime.Now - StartedAt).TotalSeconds
    };

    // plain config view (no UI marshal: LlmConfig is a thread-safe snapshot object)
    private object Config(ApiRequest _)
    {
        var cfg = _host.LlmConfig;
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
            chat_window_x = cfg.ChatWindowX,
            chat_window_y = cfg.ChatWindowY,
            chat_window_w = cfg.ChatWindowW,
            chat_window_h = cfg.ChatWindowH,
            push_window_x = cfg.PushLogWindowX,
            push_window_y = cfg.PushLogWindowY,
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

    private object Logs(ApiRequest req) => DebugLog.Snapshot(req.QueryInt("limit", 100));

    // i18n audit: current language, loaded language layers, missing-key list (empty = no missing translations)
    private object I18nAudit(ApiRequest _) => new
    {
        lang = I18n.Lang,
        configured = _host.LlmConfig.UiLanguage,
        available = I18n.AvailableLanguages,
        missing_keys = I18n.MissingKeys
    };

    // SystemProbe cached snapshot (thread-safe read, no UI marshal needed)
    private object SysInfo(ApiRequest _)
    {
        var s = _host.SysProbe?.Current ?? default;
        return new { cpu = s.Cpu, ram = s.Ram, ts = s.Ts };
    }

    private object LuaEvent(ApiRequest req)
    {
        var doc = req.Body;
        var name = req.RequireString("name");
        var args = doc.TryGetProperty("args", out var a) &&
                   a.ValueKind == JsonValueKind.Array
            ? a.EnumerateArray().Select(ToClr).ToArray()
            : Array.Empty<object>();
        return Ui(() =>
        {
            _host.Lua.Emit(name, args);
            return new { emitted = name, args = args.Length };
        });
    }

    // debug-only Lua chunk eval: verifies pet.* APIs without a temporary plugin; runs on the UI thread
    private object LuaEval(ApiRequest req)
    {
        var code = req.RequireString("code");
        return Ui(() => _host.Lua.Eval(code));
    }

    private static object ToClr(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.String => el.GetString()!,
        JsonValueKind.Number => el.TryGetInt64(out var l) ? l : el.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => el.ToString()
    };
}
