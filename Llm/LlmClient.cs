using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace desq.Llm;

public sealed class LlmClient : IDisposable
{
    private readonly HttpClient _http = new();
    private readonly LlmConfig _config;
    private bool _responsesUnavailable;

    /// <summary>Avatar persona provider (wired up by PetWindow: queries avatar.&lt;pack&gt;.prompt.persona;
    /// returns null when the pack has no persona segment). Persona assembly order: built-in → avatar → user_prompt</summary>
    public Func<string?>? PersonaProvider { get; set; }

    public LlmClient(LlmConfig config)
    {
        _config = config;
        _http.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/json"));
        _http.Timeout = TimeSpan.FromSeconds(180);
    }

    public async Task<DialogueReply?> ChatAsync(
        IReadOnlyList<ChatMessage> history, string userInput,
        IReadOnlyList<string>? allowedStatuses = null,
        PetStatusContext? statusContext = null)
    {
        var content = await RequestAsync(history, userInput, allowedStatuses, statusContext, strict: false);
        var reply = content != null ? TryParseJson(content) : null;
        if (reply == null)
        {
            content = await RequestAsync(history, userInput, allowedStatuses, statusContext, strict: true);
            reply = content != null ? TryParseJson(content) : null;
        }
        if (reply != null) return reply;
        return content != null
            ? DialogueSchema.Parse(content)
            : null;
    }

    private DialogueReply? TryParseJson(string content)
    {
        try
        {
            var doc = JsonDocument.Parse(content);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("reply", out _))
                return DialogueSchema.Parse(content);
        }
        catch (JsonException)
        {
        }
        return null;
    }

    private async Task<string?> RequestAsync(
        IReadOnlyList<ChatMessage> history, string userInput,
        IReadOnlyList<string>? allowedStatuses, PetStatusContext? statusContext, bool strict)
    {
        var systemPrompt = BuildSystemPrompt(allowedStatuses, strict, statusContext);

        // Remote conversation mode (hermes API Server /v1/responses): the server keeps history per conversation,
        // each call sends only instructions + the new input; 404 (old versions lack this endpoint) falls back to local-history mode
        if (_config.ApiMode == "responses" && !_responsesUnavailable)
        {
            var remote = await RequestResponsesAsync(systemPrompt, userInput);
            if (remote != null) return remote;
            if (!_responsesUnavailable) return null;
        }

        var messages = new List<object>
        {
            new { role = "system", content = systemPrompt }
        };
        foreach (var m in history)
            messages.Add(new { role = m.Role, content = m.Content });
        messages.Add(new { role = "user", content = userInput });

        var body = JsonSerializer.Serialize(new
        {
            model = _config.Model,
            messages,
            response_format = new { type = "json_object" },
            max_tokens = 4096
        });

        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{_config.BaseUrl.TrimEnd('/')}/chat/completions")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", _config.ApiKey);

        try
        {
            using var response = await _http.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                Core.DebugLog.Error("llm",
                    $"HTTP {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
                return null;
            }
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return doc.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString();
        }
        catch (Exception ex)
        {
            Core.DebugLog.Error("llm", ex.Message);
            return null;
        }
    }

    private async Task<string?> RequestResponsesAsync(string instructions, string input)
    {
        var body = JsonSerializer.Serialize(new
        {
            model = _config.Model,
            instructions,
            input,
            conversation = _config.Conversation,
            store = true
        });

        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{_config.BaseUrl.TrimEnd('/')}/responses")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", _config.ApiKey);

        try
        {
            using var response = await _http.SendAsync(request);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                _responsesUnavailable = true;
                Core.DebugLog.Warn("llm", Core.I18n.T("log.llm.responses_404"));
                return null;
            }
            if (!response.IsSuccessStatusCode)
            {
                Core.DebugLog.Error("llm",
                    $"responses HTTP {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
                return null;
            }
            var raw = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(raw);
            var sb = new StringBuilder();
            if (doc.RootElement.TryGetProperty("output", out var output) &&
                output.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in output.EnumerateArray())
                {
                    if (!item.TryGetProperty("type", out var t) || t.GetString() != "message")
                        continue;
                    if (!item.TryGetProperty("content", out var parts) ||
                        parts.ValueKind != JsonValueKind.Array)
                        continue;
                    foreach (var part in parts.EnumerateArray())
                    {
                        if (part.TryGetProperty("type", out var pt) &&
                            pt.GetString() == "output_text" &&
                            part.TryGetProperty("text", out var txt))
                            sb.Append(txt.GetString());
                    }
                }
            }
            if (sb.Length == 0)
            {
                Core.DebugLog.Error("llm", Core.I18n.T("log.llm.responses_no_output", raw));
                return null;
            }
            return sb.ToString();
        }
        catch (Exception ex)
        {
            Core.DebugLog.Error("llm", ex.Message);
            return null;
        }
    }

    internal string BuildSystemPrompt(IReadOnlyList<string>? statuses, bool strict,
        PetStatusContext? statusContext = null)
    {
        var sb = new StringBuilder();
        // Three-segment persona assembly (segments joined by newlines, empty segments skipped): built-in → avatar → user_prompt
        var personaSegments = new List<string>
        {
            Core.I18n.T("prompt.persona", _config.MaxReplyChars)
        };
        if (PersonaProvider?.Invoke()?.Trim() is { Length: > 0 } avatarPersona)
            personaSegments.Add(avatarPersona);
        if (!string.IsNullOrWhiteSpace(_config.UserPrompt))
            personaSegments.Add(_config.UserPrompt.Trim());
        sb.Append(string.Join("\n", personaSegments));
        var now = DateTime.Now;
        sb.Append(Core.I18n.T("prompt.now",
            now.ToString(Core.I18n.T("prompt.date_format"), Core.I18n.Culture),
            now.ToString("dddd", Core.I18n.Culture),
            now.ToString("HH:mm")));
        if (statusContext != null)
        {
            var desc = statusContext.StatusDescriptions
                .TryGetValue(statusContext.CurrentStatus, out var d) ? d : null;
            sb.Append(desc != null
                ? Core.I18n.T("prompt.status_line_desc", statusContext.CurrentStatus, desc)
                : Core.I18n.T("prompt.status_line", statusContext.CurrentStatus));
            var s = statusContext.Stats;
            sb.Append(Core.I18n.T("prompt.stats_line",
                s.GetValueOrDefault("energy"), s.GetValueOrDefault("mood"),
                s.GetValueOrDefault("favorability"), s.GetValueOrDefault("exp"),
                statusContext.ExpToNext, s.GetValueOrDefault("level", 1),
                s.GetValueOrDefault("money"), s.GetValueOrDefault("hunger"),
                s.GetValueOrDefault("thirst")));
        }
        sb.Append(Core.I18n.T("prompt.json_format"));
        sb.Append(Core.I18n.T("prompt.status_hint_intro"));
        if (statuses is { Count: > 0 })
        {
            var labelled = statuses.Select(st =>
                statusContext?.StatusDescriptions.TryGetValue(st, out var sd) == true
                    ? $"{st}({sd})"
                    : st);
            sb.Append(Core.I18n.T("prompt.status_hint_list", string.Join(", ", labelled)));
        }
        if (statusContext?.Expressions is { Count: > 0 } expressions)
        {
            var labelled = expressions.Select(kv =>
                string.IsNullOrEmpty(kv.Value) ? kv.Key : $"{kv.Key}({kv.Value})");
            sb.Append(Core.I18n.T("prompt.emotion_intro", string.Join(", ", labelled)));
        }
        if (statuses is { Count: > 0 } || statusContext?.Expressions is { Count: > 0 })
            sb.Append(Core.I18n.T("prompt.keys_only"));
        if (strict)
            sb.Append(Core.I18n.T("prompt.strict_json"));
        return sb.ToString();
    }


    public void Dispose() => _http.Dispose();
}
