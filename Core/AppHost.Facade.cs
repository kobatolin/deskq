namespace desq.Core;

// Facade surface consumed by DebugApi / HermesListener / TrayService: the unified push pipeline,
// bubble/TTS helpers, and config write operations.
public sealed partial class AppHost
{
    internal void SayViaBubble(string text, int? duration = null) => _bubble.Show(text, duration);
    internal void SpeakViaTts(string text) => SpeakFiltered(text);

    /// <summary>Unified push pipeline: append to push_log + marshal to the UI thread to run bubble/emotion/TTS/Lua hermes events.
    /// Callers: HermesListener (after token/rate-limit checks) and DebugApi /api/notify (loopback, token-free).</summary>
    internal void HandleNotify(string text, string? emotion, int? emotionDuration, int? duration, bool tts)
    {
        _persistence.AppendPushLog(text, emotion, tts);
        Window.Invoke(() =>
        {
            SayViaBubble(text, duration);
            if (!string.IsNullOrWhiteSpace(emotion))
                _expressions.Show(emotion!, emotionDuration);
            if (tts)
                SpeakViaTts(text);
            _lua.Emit("hermes", text, emotion ?? "", tts);
        });
    }

    // ===== Config writes (each persists via LlmConfig.Save) =====
    internal bool SetTtsVoice(string? name)
    {
        if (!_tts.SetVoice(name)) return false;
        _llmConfig.TtsVoice = string.IsNullOrWhiteSpace(name) ? null : name;
        _llmConfig.Save();
        return true;
    }

    internal void SetUserPrompt(string? prompt)
    {
        _llmConfig.UserPrompt = string.IsNullOrWhiteSpace(prompt) ? null : prompt.Trim();
        _llmConfig.Save();
    }

    internal bool SetUiTheme(string name)
    {
        if (!_themeManager.Exists(name)) return false;
        _statusCard.SetTheme(name);
        _llmConfig.UiTheme = name;
        _llmConfig.Save();
        return true;
    }

    // ===== TTS text pipeline: strip pattern -> Lua filter -> read-aloud length limit (desq.Tts.TtsTextPipeline) =====
    private void SpeakFiltered(string text)
    {
        var prepared = desq.Tts.TtsTextPipeline.Prepare(text,
            _llmConfig.TtsStripPattern, _lua.FilterTts, _llmConfig.MaxReplyChars);
        if (prepared == null) return;
        _tts.Speak(prepared);
    }
}
