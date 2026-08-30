using System.Text.Json;

namespace desq.Core;

/// <summary>Push &amp; voice endpoints: bubble say, agent notify, TTS, expressions, push log and its viewer window.</summary>
public sealed partial class DebugApi
{
    private void RegisterPush()
    {
        Map("POST", "/api/say", Say);
        Map("POST", "/api/notify", Notify);
        Map("POST", "/api/tts", TtsSpeak);
        Map("GET", "/api/tts/voices", TtsVoices);
        Map("POST", "/api/tts/voice", TtsVoiceSet);
        Map("GET", "/api/expressions", Expressions);
        Map("POST", "/api/expression", ExpressionShow);
        Map("GET", "/api/pushlog", PushLog);
        Map("POST", "/api/push-window", PushWindowAction);
    }

    private object Say(ApiRequest req)
    {
        var text = req.RequireString("text");
        return Ui(() =>
        {
            _host.SayViaBubble(text);
            return new { shown = true, text };
        });
    }

    // Push entry point for the MCP sidecar: same pipeline as hermes /notify (push_log + bubble/expression/TTS/Lua);
    // loopback is token-free (same trust level as the other debug endpoints).
    // No Ui() wrapper here: AppHost.HandleNotify marshals onto the UI thread internally.
    private object Notify(ApiRequest req)
    {
        var doc = req.Body;
        var text = req.RequireString("text");
        var emotion = req.OptString("emotion");
        int? emotionDuration = req.OptInt("emotion_duration");
        int? duration = req.OptInt("duration");
        var tts = doc.TryGetProperty("tts", out var t) && t.ValueKind == JsonValueKind.True;
        _host.HandleNotify(text, emotion, emotionDuration, duration, tts);
        return new { accepted = true };
    }

    private object TtsSpeak(ApiRequest req)
    {
        var text = req.RequireString("text");
        return Ui(() =>
        {
            _host.SpeakViaTts(text);
            return new { spoken = true, text };
        });
    }

    private object TtsVoices(ApiRequest _) => Ui(() => new
    {
        voices = _host.Tts.GetVoices(),
        current = _host.Tts.CurrentVoice,
        configured = _host.LlmConfig.TtsVoice
    });

    private object TtsVoiceSet(ApiRequest req)
    {
        var voice = req.OptString("voice");
        return Ui(() =>
        {
            if (!string.IsNullOrWhiteSpace(voice) &&
                !_host.Tts.GetVoices().Contains(voice, StringComparer.OrdinalIgnoreCase))
                throw new ApiError(400, I18n.T("api.unknown_voice", voice));
            var applied = _host.SetTtsVoice(voice);
            return new { applied, current = _host.Tts.CurrentVoice };
        });
    }

    private object Expressions(ApiRequest _) => Ui(() => _host.Expressions.Available.Select(kv => new
    {
        key = kv.Key,
        desc = kv.Value,
        has_icon = _host.Expressions.HasIcon(kv.Key)
    }).ToList());

    private object ExpressionShow(ApiRequest req)
    {
        var key = req.RequireString("key");
        int? duration = req.OptInt("duration");
        return Ui(() =>
        {
            _host.Expressions.Show(key, duration);
            return new
            {
                shown = _host.Expressions.Current,
                duration = duration ?? _host.Expressions.DefaultDurationSec
            };
        });
    }

    private object PushLog(ApiRequest req) =>
        _host.Persistence.ReadPushLog(req.QueryInt("limit", 50), req.QueryLong("before_id"));

    /// <summary>Push log window state snapshot (must be called on the UI thread)</summary>
    private object PushLogWindowState() => LogWindowState(_host.PushLogWindow);

    private object PushWindowAction(ApiRequest req)
    {
        var action = req.RequireString("action");
        return Ui(() => HandleLogWindow(action, req,
            _host.OpenPushLogWindow, _host.ClosePushLogWindow, () => _host.PushLogWindow,
            I18n.T("api.log_window_not_open", I18n.T("chatlog.title_push")),
            PushLogWindowState, "api.unknown_action_log"));
    }
}
