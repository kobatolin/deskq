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
        IReadOnlyList<string>? allowedStatuses, PetStatusContext? statusContext, bool strict)
    {
        var systemPrompt = BuildSystemPrompt(allowedStatuses, strict, statusContext);

        // 远端会话模式（hermes API Server /v1/responses）：历史由服务端按 conversation 维持，
        // 每次只发 instructions + 新输入；404（旧版无此端点）自动回落本地历史模式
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
                Core.DebugLog.Warn("llm",
                    "/v1/responses 404，服务端不支持远端会话，回落 chat/completions 本地历史模式");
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
                Core.DebugLog.Error("llm", $"responses 响应无 output_text: {raw}");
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
        sb.Append(string.IsNullOrWhiteSpace(_config.UserPrompt)
            ? $"你是一个住在用户桌面上的可爱桌宠，正在与用户对话。回复不超过{_config.MaxReplyChars}字，语气活泼简短。"
            : _config.UserPrompt.Trim());
        var now = DateTime.Now;
        sb.Append($"现在是 {now:yyyy年M月d日} {GetWeekday(now.DayOfWeek)} {now:HH:mm}。");
        if (statusContext != null)
        {
            var desc = statusContext.StatusDescriptions
                .TryGetValue(statusContext.CurrentStatus, out var d) ? d : null;
            sb.Append(desc != null
                ? $"你当前的动画状态是 {statusContext.CurrentStatus}（{desc}）。"
                : $"你当前的动画状态是 {statusContext.CurrentStatus}。");
            var s = statusContext.Stats;
            sb.Append($"当前数值：体力 {s.GetValueOrDefault("energy")}/100，" +
                $"心情 {s.GetValueOrDefault("mood")}/100，" +
                $"好感 {s.GetValueOrDefault("favorability")}/100，" +
                $"经验 {s.GetValueOrDefault("exp")}/{statusContext.ExpToNext}，" +
                $"等级 Lv.{s.GetValueOrDefault("level", 1)}，" +
                $"金钱 {s.GetValueOrDefault("money")}。");
        }
        sb.Append("只输出JSON对象，格式：{\"reply\":\"回复内容\",\"emotion\":\"情绪词\",\"status_hint\":\"动画状态\"}。");
        sb.Append("status_hint 是你的动画表现指令，用于驱动桌宠形象动作，应与 reply 的情绪和内容一致；若无需改变表现，保持当前状态不变。");
        if (statuses is { Count: > 0 })
        {
            var labelled = statuses.Select(st =>
                statusContext?.StatusDescriptions.TryGetValue(st, out var sd) == true
                    ? $"{st}({sd})"
                    : st);
            sb.Append($"status_hint 必须从以下列表选择：[{string.Join(", ", labelled)}]。");
        }
        if (statusContext?.Expressions is { Count: > 0 } expressions)
        {
            var labelled = expressions.Select(kv =>
                string.IsNullOrEmpty(kv.Value) ? kv.Key : $"{kv.Key}({kv.Value})");
            sb.Append("emotion 是你的心情图标指令，应与 reply 情绪一致；" +
                $"必须从以下列表选择：[{string.Join(", ", labelled)}]；不确定则省略该字段。");
        }
        if (statuses is { Count: > 0 } || statusContext?.Expressions is { Count: > 0 })
            sb.Append("status_hint 和 emotion 的值只填列表中的 key 本身，不要附带括号内的描述。");
        if (strict)
            sb.Append("重要：输出必须是合法JSON，不要输出任何其他内容。");
        return sb.ToString();
    }

    private static string GetWeekday(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => "周一",
        DayOfWeek.Tuesday => "周二",
        DayOfWeek.Wednesday => "周三",
        DayOfWeek.Thursday => "周四",
        DayOfWeek.Friday => "周五",
        DayOfWeek.Saturday => "周六",
        _ => "周日"
    };

    public void Dispose() => _http.Dispose();
}
