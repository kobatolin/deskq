using desq.Llm;

namespace desq.Core;

// Chat pipeline (user message -> LLM -> reply landing) and LLM prompt assembly.
// mode=dry burns no token (fake reply + 600ms delay) for debug verification.
public sealed partial class AppHost
{
    private bool _chatBusy;
    internal bool ChatBusy => _chatBusy;

    /// <summary>Chat request started/finished (raised on the UI thread; the chat window shows a "thinking" placeholder)</summary>
    internal event Action<bool>? ChatThinkingChanged;

    /// <summary>Chat request failed (raised on the UI thread; the chat window shows a temporary error message)</summary>
    internal event Action? ChatFailed;

    // ===== Prompt assembly =====
    internal string EffectiveSystemPrompt() =>
        _llmClient.BuildSystemPrompt(
            _animator.AvailableStatuses
                .Where(s => s.StartsWith("action/", StringComparison.OrdinalIgnoreCase))
                .ToList(),
            strict: false, BuildStatusContext());

    private PetStatusContext BuildStatusContext() =>
        new(_animator.CurrentStatus,
            _stats.Snapshot(),
            _stats.ExpToNext,
            _lua.StatusDescriptions,
            _expressions.Available.Count > 0 ? _expressions.Available : null);

    // LLM emotion/status_hint keys are matched tolerantly via desq.Llm.LlmReplyKeyMatcher (see ISSUE.md)
    private IReadOnlyList<string> GetActionStatuses() =>
        _animator.AvailableStatuses
            .Where(s => s.StartsWith("action/", StringComparison.OrdinalIgnoreCase))
            .ToList();

    // ===== Interaction end-say via LLM (wired to InteractionService.LlmSayHandler) =====
    private async Task<bool> InteractionLlmSayAsync(InteractionDef def)
    {
        if (!_llmConfig.HasApiKey) return false;
        var reply = await _llmClient.ChatAsync(Array.Empty<ChatMessage>(),
            I18n.T("prompt.interaction_feeling", def.Title),
            GetActionStatuses(), BuildStatusContext());
        if (reply == null) return false;
        Window.BeginInvoke(() =>
        {
            _bubble.Show(reply.Reply);
            if (_llmConfig.TtsEnabled) SpeakFiltered(reply.Reply);
            var emotion = LlmReplyKeyMatcher.Match(reply.Emotion, _expressions.Available.Keys);
            if (emotion != null) _expressions.Show(emotion);
            var hint = LlmReplyKeyMatcher.Match(reply.StatusHint, GetActionStatuses());
            if (hint != null)
            {
                _stateMachine.SuppressFor(TimeSpan.FromSeconds(30));
                _animator.SetStatus(hint);
            }
        });
        return true;
    }

    private void SetApiKey()
    {
        var key = InputDialog.Show(I18n.T("dialog.apikey_title"),
            I18n.T("dialog.apikey_prompt", new Uri(_llmConfig.BaseUrl).Host), Window);
        if (key != null)
        {
            _llmConfig.SetApiKey(key);
            _tray.ShowBalloon(I18n.T("balloon.apikey_saved"));
        }
    }

    /// <summary>Chat window send pipeline: user message stored immediately (window shows it at once) → thinking event → LLM → reply lands.
    /// mode=dry burns no token (fake reply + 600ms delay keeps the placeholder visible, for debug verification).</summary>
    internal async Task<bool> SubmitChatAsync(string text, string mode)
    {
        if (_chatBusy) return false;
        if (mode == "real" && !_llmConfig.HasApiKey)
        {
            SetApiKey();
            if (!_llmConfig.HasApiKey) return false;
        }
        var history = _chatCache.Messages.ToList(); // snapshot first: the request body excludes this input (passed via ChatAsync's input parameter)
        AppendUserMessage(text);
        _chatBusy = true;
        ChatThinkingChanged?.Invoke(true);
        try
        {
            DialogueReply? reply;
            if (mode == "dry")
            {
                await Task.Delay(600);
                reply = new DialogueReply(I18n.T("chat.dry_reply", text), "neutral", null, null);
            }
            else
            {
                reply = await _llmClient.ChatAsync(history, text, GetActionStatuses(), BuildStatusContext());
            }
            if (reply == null)
            {
                ChatFailed?.Invoke();
                return false;
            }
            ApplyAssistantReply(text, reply);
            return true;
        }
        finally
        {
            _chatBusy = false;
            ChatThinkingChanged?.Invoke(false);
        }
    }

    /// <summary>Debug API: chat window send action (validate on the UI thread that the window exists before calling)</summary>
    internal Task<object> ApiChatWindowSendAsync(string? text, string mode)
    {
        var tcs = new TaskCompletionSource<object>();
        Window.BeginInvoke((Action)(async () =>
        {
            try
            {
                var win = ChatWindow ?? throw new InvalidOperationException(I18n.T("api.chat_window_not_open"));
                if (text != null) win.SetInput(text);
                var sent = await win.SendAsync(mode);
                tcs.SetResult(new
                {
                    sent,
                    thinking = win.IsThinking,
                    input_chars = win.InputText.Length
                });
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        }));
        return tcs.Task;
    }

    private void ApplyChatResult(string input, DialogueReply reply)
    {
        AppendUserMessage(input);
        ApplyAssistantReply(input, reply);
    }

    /// <summary>User message into context + storage (triggers DialogueAppended; the chat window shows it immediately)</summary>
    private void AppendUserMessage(string input)
    {
        _chatCache.Add("user", input);
        _persistence.AppendDialogue("user", input);
    }

    /// <summary>Assistant reply landing: context/storage + favorability/exp + bubble/TTS/emotion/status_hint/Lua</summary>
    private void ApplyAssistantReply(string input, DialogueReply reply)
    {
        _chatCache.Add("assistant", reply.Reply);
        _persistence.AppendDialogue("assistant", reply.Reply);

        _stats.Favorability += 1;
        _stats.Exp += 2;

        _bubble.Show(reply.Reply);
        if (_llmConfig.TtsEnabled) SpeakFiltered(reply.Reply);
        var emotion = LlmReplyKeyMatcher.Match(reply.Emotion, _expressions.Available.Keys);
        if (emotion != null) _expressions.Show(emotion);
        var hint = LlmReplyKeyMatcher.Match(reply.StatusHint, GetActionStatuses());
        if (hint != null)
        {
            _stateMachine.SuppressFor(TimeSpan.FromSeconds(30));
            _animator.SetStatus(hint);
        }
        _lua.Emit("chat", input, reply.Reply);
    }

    internal async Task<object> ApiChatAsync(string text, string mode)
    {
        DialogueReply reply;
        if (mode == "dry")
        {
            reply = new DialogueReply(I18n.T("chat.dry_reply", text), "neutral", null, null);
        }
        else
        {
            if (!_llmConfig.HasApiKey)
                throw new InvalidOperationException(I18n.T("api.no_api_key"));
            reply = await _llmClient.ChatAsync(
                _chatCache.Messages, text, GetActionStatuses(), BuildStatusContext())
                ?? throw new InvalidOperationException(I18n.T("api.llm_failed"));
        }

        var tcs = new TaskCompletionSource<object>();
        Window.BeginInvoke(() =>
        {
            ApplyChatResult(text, reply);
            tcs.SetResult(new
            {
                reply = reply.Reply,
                emotion = reply.Emotion,
                status_hint = reply.StatusHint,
                mode
            });
        });
        return await tcs.Task;
    }
}
