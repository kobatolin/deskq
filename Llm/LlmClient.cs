using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace desq.Llm;

public sealed class LlmClient : IDisposable
{
    private readonly HttpClient _http = new();
    private readonly LlmConfig _config;

    public LlmClient(LlmConfig config)
    {
        _config = config;
        _http.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/json"));
        _http.Timeout = TimeSpan.FromSeconds(60);
    }

    public async Task<DialogueReply?> ChatAsync(
        IReadOnlyList<ChatMessage> history, string userInput,
        IReadOnlyList<string>? allowedStatuses = null)
    {
        var content = await RequestAsync(history, userInput, allowedStatuses, strict: false);
        var reply = content != null ? TryParseJson(content) : null;
        if (reply == null)
        {
            content = await RequestAsync(history, userInput, allowedStatuses, strict: true);
            reply = content != null ? TryParseJson(content) : null;
        }
        if (reply != null) return reply;
        return content != null
            ? DialogueSchema.Parse(content, _config.MaxReplyChars)
            : null;
    }

    private DialogueReply? TryParseJson(string content)
    {
        try
        {
            var doc = JsonDocument.Parse(content);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("reply", out _))
                return DialogueSchema.Parse(content, _config.MaxReplyChars);
        }
        catch (JsonException)
        {
        }
        return null;
    }

    private async Task<string?> RequestAsync(
        IReadOnlyList<ChatMessage> history, string userInput,
        IReadOnlyList<string>? allowedStatuses, bool strict)
    {
        var systemPrompt = BuildSystemPrompt(allowedStatuses, strict);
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

    internal string BuildSystemPrompt(IReadOnlyList<string>? statuses, bool strict)
    {
        var sb = new StringBuilder();
        sb.Append(string.IsNullOrWhiteSpace(_config.UserPrompt)
            ? $"你是一个住在用户桌面上的可爱桌宠，正在与用户对话。回复不超过{_config.MaxReplyChars}字，语气活泼简短。"
            : _config.UserPrompt.Trim());
        sb.Append("只输出JSON对象，格式：{\"reply\":\"回复内容\",\"emotion\":\"情绪词\",\"status_hint\":\"动画状态\"}。");
        if (statuses is { Count: > 0 })
            sb.Append($"status_hint 必须从以下列表选择：[{string.Join(", ", statuses)}]。");
        if (strict)
            sb.Append("重要：输出必须是合法JSON，不要输出任何其他内容。");
        return sb.ToString();
    }

    public void Dispose() => _http.Dispose();
}
