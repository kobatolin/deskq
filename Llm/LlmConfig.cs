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
    /// <summary>状态机：当前状态粘性加成（评分时 +score，防止随机抖动翻状态）</summary>
    public int StateSticky { get; set; } = 12;
    /// <summary>状态机：随机抖动幅度，最终总分 += random(0..jitter)</summary>
    public int StateJitter { get; set; } = 8;
    /// <summary>状态机：状态切换时触发预设对话的概率 0..1</summary>
    public double StateSayChance { get; set; } = 0.8;
    /// <summary>状态机：状态未切换时触发停留闲聊的概率 0..1</summary>
    public double StateIdleSayChance { get; set; } = 0.2;
    /// <summary>状态机：最短冷却秒数（切换台词也重置冷却），闲聊不会连续刷屏</summary>
    public int StateIdleSayCooldownSec { get; set; } = 120;
    /// <summary>自主决策全局冷却秒数（任意自主行为成功后进入该冷却）</summary>
    public int AutonomyCooldownSec { get; set; } = 60;
    /// <summary>状态机：任意自动状态切换后的全局冷却秒数（0=关闭；手动切换不受影响）</summary>
    public int StateSwitchCooldownSec { get; set; } = 60;
    /// <summary>对话气泡时长倍率（乘在 字数/5 的自动时长上）</summary>
    public double BubbleDurationScale { get; set; } = 1.0;
    public int BubbleDurationMinSec { get; set; } = 3;
    public int BubbleDurationMaxSec { get; set; } = 12;
    /// <summary>心情图标默认显示秒数（调用点显式传参优先）</summary>
    public int ExpressionDurationSec { get; set; } = 3;
    /// <summary>对话窗口发送键位：enter（Enter 发送/Ctrl+Enter 换行）或 ctrl_enter（反向）</summary>
    public string ChatSendShortcut { get; set; } = "enter";
    public string? ApiKey { get; private set; }

    public bool? DebugApiEnabled { get; set; }
    public int DebugApiPort { get; set; } = 12580;

    public bool? HermesEnabled { get; set; }
    public string HermesBind { get; set; } = "127.0.0.1";
    public int HermesPort { get; set; } = 12640;
    public string? HermesToken { get; private set; }
    public int MaxBubbleChars { get; set; } = 200;

    /// <summary>MCP sidecar（Python FastMCP Streamable HTTP）：null 时默认开启；
    /// 认证复用 HermesToken，由 deskq 经环境变量注入子进程</summary>
    public bool? McpEnabled { get; set; }
    public string McpBind { get; set; } = "127.0.0.1";
    public int McpPort { get; set; } = 12641;

    private string? _apiKeyEnc;
    private string? _hermesTokenEnc;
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
            if (root.TryGetProperty("state_sticky", out var ss) && ss.ValueKind == JsonValueKind.Number)
                cfg.StateSticky = Math.Max(0, ss.GetInt32());
            if (root.TryGetProperty("state_jitter", out var sj) && sj.ValueKind == JsonValueKind.Number)
                cfg.StateJitter = Math.Max(0, sj.GetInt32());
            if (root.TryGetProperty("state_say_chance", out var ssc) && ssc.ValueKind == JsonValueKind.Number)
                cfg.StateSayChance = Math.Clamp(ssc.GetDouble(), 0.0, 1.0);
            if (root.TryGetProperty("state_idle_say_chance", out var sis) && sis.ValueKind == JsonValueKind.Number)
                cfg.StateIdleSayChance = Math.Clamp(sis.GetDouble(), 0.0, 1.0);
            if (root.TryGetProperty("state_idle_say_cooldown_sec", out var sic) && sic.ValueKind == JsonValueKind.Number)
                cfg.StateIdleSayCooldownSec = Math.Max(0, sic.GetInt32());
            if (root.TryGetProperty("autonomy_cooldown_sec", out var acs) && acs.ValueKind == JsonValueKind.Number)
                cfg.AutonomyCooldownSec = Math.Max(0, acs.GetInt32());
            if (root.TryGetProperty("state_switch_cooldown_sec", out var swc) && swc.ValueKind == JsonValueKind.Number)
                cfg.StateSwitchCooldownSec = Math.Max(0, swc.GetInt32());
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
            if (root.TryGetProperty("hermes_enabled", out var he) &&
                he.ValueKind is JsonValueKind.True or JsonValueKind.False)
                cfg.HermesEnabled = he.GetBoolean();
            if (root.TryGetProperty("hermes_bind", out var hb) && hb.ValueKind == JsonValueKind.String)
                cfg.HermesBind = hb.GetString()!;
            if (root.TryGetProperty("hermes_port", out var hp)) cfg.HermesPort = hp.GetInt32();
            if (root.TryGetProperty("hermes_token_enc", out var hte))
            {
                cfg._hermesTokenEnc = hte.GetString();
                cfg.HermesToken = Decrypt(cfg._hermesTokenEnc);
            }
            if (string.IsNullOrWhiteSpace(cfg.HermesToken) &&
                root.TryGetProperty("hermes_token", out var htp) &&
                htp.ValueKind == JsonValueKind.String)
            {
                var plain = htp.GetString()!;
                cfg.HermesToken = plain;
                cfg._hermesTokenEnc = Encrypt(plain);
            }
            if (root.TryGetProperty("max_bubble_chars", out var mbc) && mbc.ValueKind == JsonValueKind.Number)
                cfg.MaxBubbleChars = Math.Max(1, mbc.GetInt32());
            if (root.TryGetProperty("mcp_enabled", out var me) &&
                me.ValueKind is JsonValueKind.True or JsonValueKind.False)
                cfg.McpEnabled = me.GetBoolean();
            if (root.TryGetProperty("mcp_bind", out var mb) && mb.ValueKind == JsonValueKind.String)
                cfg.McpBind = mb.GetString()!;
            if (root.TryGetProperty("mcp_port", out var mp)) cfg.McpPort = mp.GetInt32();
            if (root.TryGetProperty("chat_send_shortcut", out var css) && css.ValueKind == JsonValueKind.String)
            {
                var v = css.GetString();
                if (v is "enter" or "ctrl_enter") cfg.ChatSendShortcut = v;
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

    public void SetHermesToken(string token)
    {
        HermesToken = token;
        _hermesTokenEnc = Encrypt(token);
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
            state_sticky = StateSticky,
            state_jitter = StateJitter,
            state_say_chance = StateSayChance,
            state_idle_say_chance = StateIdleSayChance,
            state_idle_say_cooldown_sec = StateIdleSayCooldownSec,
            autonomy_cooldown_sec = AutonomyCooldownSec,
            state_switch_cooldown_sec = StateSwitchCooldownSec,
            bubble_duration_scale = BubbleDurationScale,
            bubble_duration_min = BubbleDurationMinSec,
            bubble_duration_max = BubbleDurationMaxSec,
            expression_duration_sec = ExpressionDurationSec,
            api_key_enc = _apiKeyEnc,
            debug_api_enabled = DebugApiEnabled,
            debug_api_port = DebugApiPort,
            hermes_enabled = HermesEnabled,
            hermes_bind = HermesBind,
            hermes_port = HermesPort,
            hermes_token_enc = _hermesTokenEnc,
            max_bubble_chars = MaxBubbleChars,
            mcp_enabled = McpEnabled,
            mcp_bind = McpBind,
            mcp_port = McpPort,
            chat_send_shortcut = ChatSendShortcut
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
