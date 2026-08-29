using System.Text.RegularExpressions;

namespace desq.Tts;

// TTS read-aloud text pipeline: config strip pattern -> Lua filter -> read-aloud length limit.
// The full reply is stored/added to context elsewhere; only the spoken text is transformed here.
internal static class TtsTextPipeline
{
    /// <summary>Returns the text to speak, or null when nothing speakable remains.</summary>
    public static string? Prepare(string text, string? stripPattern, Func<string, string?>? luaFilter,
        int maxReplyChars)
    {
        var result = text;

        if (!string.IsNullOrEmpty(stripPattern))
        {
            try
            {
                result = Regex.Replace(result, stripPattern, "");
                result = Regex.Replace(result, @"\s+", " ").Trim();
            }
            catch (Exception ex)
            {
                Core.DebugLog.Error("tts", Core.I18n.T("log.tts.bad_strip_pattern", stripPattern, ex.Message));
            }
        }

        var filtered = luaFilter?.Invoke(result);
        if (filtered != null) result = filtered;

        if (string.IsNullOrWhiteSpace(result)) return null;
        // TTS read-aloud limit: reading overly long text is a poor experience, so truncate per max_reply_chars
        if (result.Length > maxReplyChars)
            result = result[..maxReplyChars] + "…";
        if (result != text) Core.DebugLog.Info("tts", Core.I18n.T("log.tts.filtered", text, result));
        return result;
    }
}
