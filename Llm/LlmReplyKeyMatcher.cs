namespace desq.Llm;

// Tolerant matching of keys returned by the LLM (emotion/status_hint against the registered lists).
internal static class LlmReplyKeyMatcher
{
    /// <summary>
    /// Exact (case-insensitive) match first, then strip the parenthesized description suffix and match again.
    /// (LLMs often echo back the whole "key(description)" string; see ISSUE.md)
    /// </summary>
    public static string? Match(string? value, IEnumerable<string> candidates)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        var hit = candidates.FirstOrDefault(c =>
            string.Equals(c, v, StringComparison.OrdinalIgnoreCase));
        if (hit != null) return hit;
        var idx = v.IndexOf('(');
        if (idx < 0) idx = v.IndexOf('（');
        if (idx <= 0) return null;
        v = v[..idx].Trim();
        return candidates.FirstOrDefault(c =>
            string.Equals(c, v, StringComparison.OrdinalIgnoreCase));
    }
}
