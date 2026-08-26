using System.Text.Json;

namespace desq.Llm;

public sealed record DialogueReply(
    string Reply, string? Emotion, string? StatusHint, string? Action);

public static class DialogueSchema
{
    /// <summary>
    /// Parses an LLM reply. The reply text is kept in full (the dialogue log must store the full text);
    /// length limits are enforced at each consumer: bubble display max_bubble_chars, TTS reading max_reply_chars,
    /// log hard cap Persistence.DialogueMaxChars.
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
