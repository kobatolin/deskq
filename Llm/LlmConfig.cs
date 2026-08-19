using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace desq.Llm;

public sealed class LlmConfig
{
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";
    public string Model { get; set; } = "gpt-4o-mini";
    public int MaxReplyChars { get; set; } = 120;
    public bool TtsEnabled { get; set; } = true;
    public string? TtsVoice { get; set; }
    public string? TtsStripPattern { get; set; }
    public string? UserPrompt { get; set; }
    public string UiTheme { get; set; } = "default";
    public int HoverCardDelayMs { get; set; } = 800;
    public double InteractionLlmRatio { get; set; } = 0.3;
    public string? ApiKey { get; private set; }

    public bool? DebugApiEnabled { get; set; }
    public int DebugApiPort { get; set; } = 12580;

    private string? _apiKeyEnc;
    private string _path = "";

    public bool HasApiKey => !string.IsNullOrEmpty(ApiKey);

    public static LlmConfig Load(string path)
    {
        var cfg = new LlmConfig { _path = path };
        if (!File.Exists(path)) return cfg;
        try
        {
            var doc = JsonDocument.Parse(File.ReadAllText(path));
            var root = doc.RootElement;
            if (root.TryGetProperty("base_url", out var bu)) cfg.BaseUrl = bu.GetString() ?? cfg.BaseUrl;
            if (root.TryGetProperty("model", out var m)) cfg.Model = m.GetString() ?? cfg.Model;
            if (root.TryGetProperty("max_reply_chars", out var mc)) cfg.MaxReplyChars = mc.GetInt32();
            if (root.TryGetProperty("tts_enabled", out var te)) cfg.TtsEnabled = te.GetBoolean();
            if (root.TryGetProperty("tts_voice", out var tv) && tv.ValueKind == JsonValueKind.String)
                cfg.TtsVoice = tv.GetString();
            if (root.TryGetProperty("tts_strip_pattern", out var tsp) && tsp.ValueKind == JsonValueKind.String)
                cfg.TtsStripPattern = tsp.GetString();
            if (root.TryGetProperty("user_prompt", out var up) && up.ValueKind == JsonValueKind.String)
                cfg.UserPrompt = up.GetString();
            if (root.TryGetProperty("ui_theme", out var ut) && ut.ValueKind == JsonValueKind.String)
                cfg.UiTheme = ut.GetString() ?? cfg.UiTheme;
            if (root.TryGetProperty("hover_card_delay_ms", out var hd)) cfg.HoverCardDelayMs = hd.GetInt32();
            if (root.TryGetProperty("interaction_llm_ratio", out var ilr)) cfg.InteractionLlmRatio = ilr.GetDouble();
            if (root.TryGetProperty("debug_api_enabled", out var de) &&
                de.ValueKind is JsonValueKind.True or JsonValueKind.False)
                cfg.DebugApiEnabled = de.GetBoolean();
            if (root.TryGetProperty("debug_api_port", out var dp)) cfg.DebugApiPort = dp.GetInt32();
            if (root.TryGetProperty("api_key_enc", out var ke))
            {
                cfg._apiKeyEnc = ke.GetString();
                cfg.ApiKey = Decrypt(cfg._apiKeyEnc);
            }
        }
        catch
        {
        }
        return cfg;
    }

    public void SetApiKey(string apiKey)
    {
        ApiKey = apiKey;
        _apiKeyEnc = Encrypt(apiKey);
        Save();
    }

    public void Save()
    {
        var json = JsonSerializer.Serialize(new
        {
            base_url = BaseUrl,
            model = Model,
            max_reply_chars = MaxReplyChars,
            tts_enabled = TtsEnabled,
            tts_voice = TtsVoice,
            tts_strip_pattern = TtsStripPattern,
            user_prompt = UserPrompt,
            ui_theme = UiTheme,
            hover_card_delay_ms = HoverCardDelayMs,
            interaction_llm_ratio = InteractionLlmRatio,
            api_key_enc = _apiKeyEnc,
            debug_api_enabled = DebugApiEnabled,
            debug_api_port = DebugApiPort
        }, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(_path, json);
    }

    private static string Encrypt(string plain) =>
        Convert.ToBase64String(ProtectedData.Protect(
            Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser));

    private static string? Decrypt(string? enc)
    {
        if (string.IsNullOrEmpty(enc)) return null;
        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(
                Convert.FromBase64String(enc), null, DataProtectionScope.CurrentUser));
        }
        catch
        {
            return null;
        }
    }
}
