using System.Text.Json;

namespace desq.Llm;

public sealed record DialogueReply(
    string Reply, string? Emotion, string? StatusHint, string? Action);

public static class DialogueSchema
{
    /// <summary>
    /// 解析 LLM 回复。reply 全文保留（对话日志需全文存储）；
    /// 长度约束由各自出口负责：气泡显示 max_bubble_chars、TTS 朗读 max_reply_chars、
    /// 日志硬上限 Persistence.DialogueMaxChars。
    /// </summary>
    public static DialogueReply Parse(string content)
    {
        try
        {
            var doc = JsonDocument.Parse(content);
            var root = doc.RootElement;
            var reply = root.TryGetProperty("reply", out var r) ? r.GetString() : null;
            if (!string.IsNullOrEmpty(reply))
            {
                return new DialogueReply(
                    reply,
                    root.TryGetProperty("emotion", out var e) ? e.GetString() : null,
                    root.TryGetProperty("status_hint", out var s) ? s.GetString() : null,
                    root.TryGetProperty("action", out var a) ? a.GetString() : null);
            }
        }
        catch (JsonException)
        {
        }
        return new DialogueReply(content.Trim(), null, null, null);
    }
}
