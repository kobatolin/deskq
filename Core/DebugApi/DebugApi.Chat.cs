namespace desq.Core;

/// <summary>Chat endpoints: LLM chat, prompt, dialogue log, and the interactive chat window.</summary>
public sealed partial class DebugApi
{
    private void RegisterChat()
    {
        Map("POST", "/api/chat", Chat);
        Map("GET", "/api/chat/cache", ChatCache);
        Map("GET", "/api/prompt", PromptGet);
        Map("POST", "/api/prompt", PromptPost);
        Map("GET", "/api/dialogue", Dialogue);
        Map("POST", "/api/chat-window", ChatWindowAction);
    }

    private async Task<object?> Chat(ApiRequest req)
    {
        var doc = req.Body;
        var text = req.RequireString("text");
        var mode = doc.TryGetProperty("mode", out var m) ? m.GetString() ?? "dry" : "dry";
        if (mode is not ("dry" or "real"))
            throw new ApiError(400, I18n.T("api.bad_mode"));
        return await _host.ApiChatAsync(text, mode);
    }

    private object ChatCache(ApiRequest _) => _host.ChatCache.Messages;

    private object PromptGet(ApiRequest _) => Ui(() => new
    {
        user_prompt = _host.LlmConfig.UserPrompt,
        effective = _host.EffectiveSystemPrompt()
    });

    private object PromptPost(ApiRequest req)
    {
        var prompt = req.OptString("prompt");
        return Ui(() =>
        {
            _host.SetUserPrompt(prompt);
            return new { applied = true, user_prompt = _host.LlmConfig.UserPrompt };
        });
    }

    private object Dialogue(ApiRequest req) =>
        _host.Persistence.ReadDialogue(req.QueryInt("limit", 50), req.QueryLong("before_id"));

    /// <summary>Chat window state snapshot (must be called on the UI thread)</summary>
    private object ChatWindowState()
    {
        var w = _host.ChatWindow;
        return new
        {
            open = w != null,
            loaded = w?.LoadedCount ?? 0,
            has_older = w?.HasOlder ?? false,
            scroll = w?.ScrollOffset ?? 0,
            thinking = w?.IsThinking ?? false,
            input_chars = w?.InputText.Length ?? 0,
            width = w?.Width ?? 0,
            height = w?.Height ?? 0,
            bubble_max_w = w?.BubbleMaxWidth ?? 0,
            minimized = w?.WindowState == FormWindowState.Minimized,
            x = w?.Location.X ?? 0,
            y = w?.Location.Y ?? 0
        };
    }

    private Ui.ChatWindow RequireChatWindow() =>
        _host.ChatWindow ?? throw new ApiError(400, I18n.T("api.chat_window_not_open"));

    private async Task<object?> ChatWindowAction(ApiRequest req)
    {
        var action = req.RequireString("action");
        switch (action)
        {
            case "resize":
            {
                var w = req.OptInt("width");
                var h = req.OptInt("height");
                if (w == null || h == null)
                    throw new ApiError(400, I18n.T("api.resize_needs_wh"));
                return Ui(() =>
                {
                    RequireChatWindow().Size = new Size(w.Value, h.Value);
                    return ChatWindowState();
                });
            }
            case "input":
            {
                var text = req.RequireString("text");
                return Ui(() => { RequireChatWindow().SetInput(text); return ChatWindowState(); });
            }
            case "send":
            {
                var text = req.OptString("text");
                var mode = req.OptString("mode") ?? "real";
                if (mode is not ("dry" or "real"))
                    throw new ApiError(400, I18n.T("api.bad_mode"));
                Ui(() => RequireChatWindow());
                return await _host.ApiChatWindowSendAsync(text, mode);
            }
            // open/close/scroll/older/move share the log-window handling with /api/push-window
            default:
                return Ui(() => HandleLogWindow(action, req,
                    _host.OpenChatWindow, _host.CloseChatWindow, () => _host.ChatWindow,
                    I18n.T("api.chat_window_not_open"), ChatWindowState,
                    "api.unknown_action_chat"));
        }
    }
}
