using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace desq.Llm;

public sealed class LlmConfig
{
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";
    public string Model { get; set; } = "gpt-4o-mini";
    public string ApiMode { get; set; } = "chat";
    public string Conversation { get; set; } = "desq";
    public int MaxReplyChars { get; set; } = 120;
    public bool TtsEnabled { get; set; } = true;
    public string? TtsVoice { get; set; }
    public string TtsEngine { get; set; } = "sapi";
    public string? TtsStripPattern { get; set; }
    public string? UserPrompt { get; set; }
    public string UiTheme { get; set; } = "default";
    public string? AvatarPack { get; set; } = "Kitsune";
    public int? WindowX { get; set; }
    public int? WindowY { get; set; }
    public int HoverCardDelayMs { get; set; } = 800;
    public double InteractionLlmRatio { get; set; } = 0.3;
    /// <summary>对话气泡时长倍率（乘在 字数/5 的自动时长上）</summary>
    public double BubbleDurationScale { get; set; } = 1.0;
    public int BubbleDurationMinSec { get; set; } = 3;
    public int BubbleDurationMaxSec { get; set; } = 12;
    /// <summary>心情图标默认显示秒数（调用点显式传参优先）</summary>
    public int ExpressionDurationSec { get; set; } = 3;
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
            if (root.TryGetProperty("api_mode", out var am) && am.ValueKind == JsonValueKind.String)
            {
                var v = am.GetString();
                if (v is "chat" or "responses") cfg.ApiMode = v;
            }
            if (root.TryGetProperty("conversation", out var cv) && cv.ValueKind == JsonValueKind.String)
            {
                var v = cv.GetString();
                if (!string.IsNullOrWhiteSpace(v)) cfg.Conversation = v.Trim();
            }
            if (root.TryGetProperty("max_reply_chars", out var mc)) cfg.MaxReplyChars = mc.GetInt32();
            if (root.TryGetProperty("tts_enabled", out var te)) cfg.TtsEnabled = te.GetBoolean();
            if (root.TryGetProperty("tts_voice", out var tv) && tv.ValueKind == JsonValueKind.String)
                cfg.TtsVoice = tv.GetString();
            if (root.TryGetProperty("tts_engine", out var ten) && ten.ValueKind == JsonValueKind.String)
                cfg.TtsEngine = ten.GetString() ?? cfg.TtsEngine;
            if (root.TryGetProperty("tts_strip_pattern", out var tsp) && tsp.ValueKind == JsonValueKind.String)
                cfg.TtsStripPattern = tsp.GetString();
            if (root.TryGetProperty("user_prompt", out var up) && up.ValueKind == JsonValueKind.String)
                cfg.UserPrompt = up.GetString();
            if (root.TryGetProperty("ui_theme", out var ut) && ut.ValueKind == JsonValueKind.String)
                cfg.UiTheme = ut.GetString() ?? cfg.UiTheme;
            if (root.TryGetProperty("avatar_pack", out var ap))
                cfg.AvatarPack = ap.ValueKind == JsonValueKind.String ? ap.GetString() : null;
            if (root.TryGetProperty("window_x", out var wx) && wx.ValueKind == JsonValueKind.Number)
                cfg.WindowX = wx.GetInt32();
            if (root.TryGetProperty("window_y", out var wy) && wy.ValueKind == JsonValueKind.Number)
                cfg.WindowY = wy.GetInt32();
            if (root.TryGetProperty("hover_card_delay_ms", out var hd)) cfg.HoverCardDelayMs = hd.GetInt32();
            if (root.TryGetProperty("interaction_llm_ratio", out var ilr)) cfg.InteractionLlmRatio = ilr.GetDouble();
            if (root.TryGetProperty("bubble_duration_scale", out var bds) && bds.ValueKind == JsonValueKind.Number)
                cfg.BubbleDurationScale = Math.Max(0.1, bds.GetDouble());
            if (root.TryGetProperty("bubble_duration_min", out var bmin) && bmin.ValueKind == JsonValueKind.Number)
                cfg.BubbleDurationMinSec = Math.Max(1, bmin.GetInt32());
            if (root.TryGetProperty("bubble_duration_max", out var bmax) && bmax.ValueKind == JsonValueKind.Number)
                cfg.BubbleDurationMaxSec = Math.Max(1, bmax.GetInt32());
            if (root.TryGetProperty("expression_duration_sec", out var eds) && eds.ValueKind == JsonValueKind.Number)
                cfg.ExpressionDurationSec = Math.Max(1, eds.GetInt32());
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
            api_mode = ApiMode,
            conversation = Conversation,
            max_reply_chars = MaxReplyChars,
            tts_enabled = TtsEnabled,
            tts_voice = TtsVoice,
            tts_engine = TtsEngine,
            tts_strip_pattern = TtsStripPattern,
            user_prompt = UserPrompt,
            ui_theme = UiTheme,
            avatar_pack = AvatarPack,
            window_x = WindowX,
            window_y = WindowY,
            hover_card_delay_ms = HoverCardDelayMs,
            interaction_llm_ratio = InteractionLlmRatio,
            bubble_duration_scale = BubbleDurationScale,
            bubble_duration_min = BubbleDurationMinSec,
            bubble_duration_max = BubbleDurationMaxSec,
            expression_duration_sec = ExpressionDurationSec,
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
