using System.Text.Json;

namespace desq.Llm;

public sealed record DialogueReply(
    string Reply, string? Emotion, string? StatusHint, string? Action);

public static class DialogueSchema
{
    public static DialogueReply Parse(string content, int maxReplyChars)
    {
        try
        {
            var doc = JsonDocument.Parse(content);
            var root = doc.RootElement;
            var reply = root.TryGetProperty("reply", out var r) ? r.GetString() : null;
            if (!string.IsNullOrEmpty(reply))
            {
                return new DialogueReply(
                    Truncate(reply, maxReplyChars),
                    root.TryGetProperty("emotion", out var e) ? e.GetString() : null,
                    root.TryGetProperty("status_hint", out var s) ? s.GetString() : null,
                    root.TryGetProperty("action", out var a) ? a.GetString() : null);
            }
        }
        catch (JsonException)
        {
        }
        return new DialogueReply(Truncate(content.Trim(), maxReplyChars), null, null, null);
    }

    private static string Truncate(string text, int max) =>
        text.Length <= max ? text : text[..max] + "…";
}
