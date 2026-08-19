using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using desq.Llm;
using desq.Ui;
using desq.Scripting;
using desq.Tts;

namespace desq.Core;

public sealed class PetWindow : Form
{
    private readonly Animator _animator;
    private readonly TrayService _tray;
    private readonly Stats _stats;
    private readonly LuaHost _lua;
    private readonly StateMachine _stateMachine;
    private readonly Persistence _persistence;
    private readonly PetContext _petCtx;
    private readonly System.Windows.Forms.Timer _saveTimer;
    private readonly BubbleService _bubble;
    private readonly LlmConfig _llmConfig;
    private readonly LlmClient _llmClient;
    private readonly ChatCache _chatCache;
    private readonly ITtsEngine _tts;
    private readonly ThemeManager _themeManager;
    private readonly StatusCardService _statusCard;
    private readonly System.Windows.Forms.Timer _hoverTimer;
    private bool _chatBusy;
    private bool _dragging;
    private DebugApi? _debugApi;

    internal Stats StatsRef => _stats;
    internal Animator AnimatorRef => _animator;
    internal TrayService TrayRef => _tray;
    internal LuaHost LuaRef => _lua;
    internal StateMachine StateMachineRef => _stateMachine;
    internal Persistence PersistenceRef => _persistence;
    internal ChatCache ChatCacheRef => _chatCache;
    internal ITtsEngine TtsRef => _tts;
    internal StatusCardService StatusCardRef => _statusCard;
    internal LlmConfig LlmConfigRef => _llmConfig;
    internal IDictionary<string, bool> FlagsRef => _petCtx.Flags;

    internal void SayViaBubble(string text) => _bubble.Show(text);
    internal void SpeakViaTts(string text) => SpeakFiltered(text);

    internal bool SetTtsVoice(string? name)
    {
        if (!_tts.SetVoice(name)) return false;
        _llmConfig.TtsVoice = string.IsNullOrWhiteSpace(name) ? null : name;
        _llmConfig.Save();
        return true;
    }

    internal void SetUserPrompt(string? prompt)
    {
        _llmConfig.UserPrompt = string.IsNullOrWhiteSpace(prompt) ? null : prompt.Trim();
        _llmConfig.Save();
    }

    internal string EffectiveSystemPrompt() =>
        _llmClient.BuildSystemPrompt(_animator.AvailableStatuses, strict: false);

    internal bool SetUiTheme(string name)
    {
        if (!_themeManager.Exists(name)) return false;
        _statusCard.SetTheme(name);
        _llmConfig.UiTheme = name;
        _llmConfig.Save();
        return true;
    }

    private void SpeakFiltered(string text)
    {
        var prepared = PrepareTtsText(text);
        if (prepared == null) return;
        _tts.Speak(prepared);
    }

    private string? PrepareTtsText(string text)
    {
        var result = text;

        var pattern = _llmConfig.TtsStripPattern;
        if (!string.IsNullOrEmpty(pattern))
        {
            try
            {
                result = Regex.Replace(result, pattern, "");
                result = Regex.Replace(result, @"\s+", " ").Trim();
            }
            catch (Exception ex)
            {
                DebugLog.Error("tts", $"tts_strip_pattern 非法 [{pattern}]: {ex.Message}，已跳过正则阶段");
            }
        }

        var filtered = _lua.FilterTts(result);
        if (filtered != null) result = filtered;

        if (string.IsNullOrWhiteSpace(result)) return null;
        if (result != text) DebugLog.Info("tts", $"过滤: [{text}] -> [{result}]");
        return result;
    }
    private Point _dragOffset;

    public PetWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        var screen = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(screen.Right - 200, screen.Bottom - 200);
        Size = new Size(150, 150);

        var avatarRoot = Path.Combine(AppContext.BaseDirectory, "assets", "avatar");
        _animator = new Animator(avatarRoot, 150);
        _animator.FrameChanged += OnFrame;
        _animator.SetStatus("Default/Nomal");

        _stats = new Stats();
        _tray = new TrayService(this, _animator);
        _bubble = new BubbleService(this);

        var ctx = new PetContext { Stats = _stats, Animator = _animator, Tray = _tray, Bubble = _bubble };
        _petCtx = ctx;
        _persistence = new Persistence(Path.Combine(AppContext.BaseDirectory, "data"));
        _persistence.LoadState(_stats, ctx.Flags);

        _llmConfig = LlmConfig.Load(Path.Combine(AppContext.BaseDirectory, "config.json"));
        _llmConfig.Save();
        _llmClient = new LlmClient(_llmConfig);
        _chatCache = new ChatCache(Path.Combine(AppContext.BaseDirectory, "data", "chat_cache.json"));
        _tts = new SapiTts();
        if (!string.IsNullOrWhiteSpace(_llmConfig.TtsVoice) &&
            !_tts.SetVoice(_llmConfig.TtsVoice))
            DebugLog.Error("tts", $"配置音色 [{_llmConfig.TtsVoice}] 不可用，已回落系统默认");

        _lua = new LuaHost(ctx);
        _lua.LoadDirectory(Path.Combine(AppContext.BaseDirectory, "scripts"));
        _stateMachine = new StateMachine(_lua, _animator, _stats);

        _tray.AddChatMenu(OpenChat, SetApiKey);
        _tray.AddDataMenu(ExportData, ImportData, ResetStats, ClearDialogueLog);
        _tray.AddVoiceMenu(_tts.GetVoices(), () => _llmConfig.TtsVoice, v => SetTtsVoice(v));

        _themeManager = new ThemeManager(Path.Combine(AppContext.BaseDirectory, "themes"));
        _statusCard = new StatusCardService(this, _stats, _themeManager, _llmConfig.UiTheme);
        _hoverTimer = new System.Windows.Forms.Timer { Interval = _llmConfig.HoverCardDelayMs };
        _hoverTimer.Tick += (_, _) =>
        {
            _hoverTimer.Stop();
            if (!_dragging) _statusCard.Show();
        };
        MouseEnter += (_, _) =>
        {
            if (!_dragging) _hoverTimer.Start();
        };
        MouseLeave += (_, _) =>
        {
            _hoverTimer.Stop();
            _statusCard.Hide();
        };

        _saveTimer = new System.Windows.Forms.Timer { Interval = 30_000 };
        _saveTimer.Tick += (_, _) => SaveState();
        _saveTimer.Start();

        MouseDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseUp += (_, _) =>
        {
            _dragging = false;
            _stats.Start();
        };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TOOLWINDOW;
            return cp;
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _animator.Start();
        _stats.Start();
        _stateMachine.Start();
        _lua.Emit("startup");

        var debugEnabled = _llmConfig.DebugApiEnabled ?? IsDebugBuild;
        if (debugEnabled)
        {
            try
            {
                _debugApi = new DebugApi(this, _llmConfig.DebugApiPort);
                _debugApi.Start();
            }
            catch (Exception ex)
            {
                DebugLog.Error("debugapi", $"启动失败: {ex.Message}");
            }
        }
    }

    private static bool IsDebugBuild =>
#if DEBUG
        true;
#else
        false;
#endif

    private void OnFrame(Bitmap frame)
    {
        if (IsDisposed || !IsHandleCreated) return;
        BeginInvoke(() =>
        {
            try { NativeMethods.SetLayeredBitmap(Handle, frame); }
            catch (ObjectDisposedException) { }
        });
    }

    private void OnMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        _hoverTimer.Stop();
        _statusCard.Hide();
        _dragging = true;
        _dragOffset = e.Location;
        _stats.Stop();
    }

    private void OnMouseMove(object? sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        var pt = PointToScreen(e.Location);
        Location = new Point(pt.X - _dragOffset.X, pt.Y - _dragOffset.Y);
    }

    public void ToggleVisibility() => Visible = !Visible;

    public void ResetPosition()
    {
        var screen = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(screen.Right - 200, screen.Bottom - 200);
    }

    private void SetApiKey()
    {
        var key = InputDialog.Show("设置 API Key",
            $"请输入 API Key（{new Uri(_llmConfig.BaseUrl).Host}）：", this);
        if (key != null)
        {
            _llmConfig.SetApiKey(key);
            _tray.ShowBalloon("API Key 已加密保存");
        }
    }

    private async void OpenChat()
    {
        if (_chatBusy) return;
        if (!_llmConfig.HasApiKey)
        {
            SetApiKey();
            if (!_llmConfig.HasApiKey) return;
        }
        var input = InputDialog.Show("对话", "和桌宠说点什么：", this);
        if (input == null) return;

        _chatBusy = true;
        try
        {
            _bubble.Show("思考中…");
            var statuses = _animator.AvailableStatuses;
            var reply = await _llmClient.ChatAsync(_chatCache.Messages, input, statuses);
            if (reply == null)
            {
                _bubble.Show("（网络错误，稍后再试）");
                return;
            }
            ApplyChatResult(input, reply);
        }
        finally
        {
            _chatBusy = false;
        }
    }

    private void ApplyChatResult(string input, DialogueReply reply)
    {
        _chatCache.Add("user", input);
        _chatCache.Add("assistant", reply.Reply);
        _persistence.AppendDialogue("user", input);
        _persistence.AppendDialogue("assistant", reply.Reply);

        _stats.Favorability += 1;
        _stats.Exp += 2;

        _bubble.Show(reply.Reply);
        if (_llmConfig.TtsEnabled) SpeakFiltered(reply.Reply);
        if (!string.IsNullOrEmpty(reply.StatusHint))
        {
            _stateMachine.SuppressFor(TimeSpan.FromSeconds(30));
            _animator.SetStatus(reply.StatusHint);
        }
        _lua.Emit("chat", input, reply.Reply);
    }

    internal async Task<object> ApiChatAsync(string text, string mode)
    {
        DialogueReply reply;
        if (mode == "dry")
        {
            reply = new DialogueReply($"[dry] 收到：{text}", "neutral", null, null);
        }
        else
        {
            if (!_llmConfig.HasApiKey)
                throw new InvalidOperationException("api_key 未配置");
            reply = await _llmClient.ChatAsync(
                _chatCache.Messages, text, _animator.AvailableStatuses)
                ?? throw new InvalidOperationException("LLM 请求失败，详见 /api/logs");
        }

        var tcs = new TaskCompletionSource<object>();
        BeginInvoke(() =>
        {
            ApplyChatResult(text, reply);
            tcs.SetResult(new
            {
                reply = reply.Reply,
                emotion = reply.Emotion,
                status_hint = reply.StatusHint,
                mode
            });
        });
        return await tcs.Task;
    }

    private void SaveState() => _persistence.SaveState(_stats, _petCtx.Flags);

    private void ExportData()
    {
        SaveState();
        using var dlg = new SaveFileDialog
        {
            Filter = "desq 数据包 (*.zip)|*.zip",
            FileName = $"desq-backup-{DateTime.Now:yyyyMMdd-HHmmss}.zip"
        };
        if (dlg.ShowDialog() == DialogResult.OK)
        {
            _persistence.ExportZip(dlg.FileName);
            _tray.ShowBalloon("数据已导出");
        }
    }

    private void ImportData()
    {
        using var dlg = new OpenFileDialog { Filter = "desq 数据包 (*.zip)|*.zip" };
        if (dlg.ShowDialog() == DialogResult.OK)
        {
            if (_persistence.ImportZip(dlg.FileName))
            {
                _persistence.LoadState(_stats, _petCtx.Flags);
                _tray.ShowBalloon("数据已导入");
            }
            else
            {
                _tray.ShowBalloon("导入失败：数据包无效或版本过新");
            }
        }
    }

    private void ResetStats()
    {
        _stats.Energy = 80;
        _stats.Mood = 80;
        _stats.Favorability = 10;
        _petCtx.Flags.Clear();
        SaveState();
        _tray.ShowBalloon("数值已重置");
    }

    private void ClearDialogueLog()
    {
        _persistence.ClearDialogueLog();
        _tray.ShowBalloon("对话日志已清空");
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        SaveState();
        _debugApi?.Dispose();
        _saveTimer.Dispose();
        _hoverTimer.Dispose();
        _statusCard.Dispose();
        _stateMachine.Dispose();
        _tts.Dispose();
        _llmClient.Dispose();
        _stats.Dispose();
        _tray.Dispose();
        _animator.Dispose();
        base.OnFormClosing(e);
    }
}

internal static class NativeMethods
{
    public const int WS_EX_LAYERED = 0x80000;
    public const int WS_EX_TOOLWINDOW = 0x80;
    private const int ULW_ALPHA = 0x2;
    private const byte AC_SRC_ALPHA = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE { public int CX; public int CY; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BLENDFUNCTION
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst,
        IntPtr pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc,
        int crKey, ref BLENDFUNCTION pblend, int dwFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hObject);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    public static void SetLayeredBitmap(IntPtr hwnd, Bitmap bitmap)
    {
        IntPtr screenDc = GetDC(IntPtr.Zero);
        IntPtr memDc = CreateCompatibleDC(screenDc);
        IntPtr hBitmap = IntPtr.Zero;
        IntPtr oldBitmap = IntPtr.Zero;

        try
        {
            hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
            oldBitmap = SelectObject(memDc, hBitmap);

            var size = new SIZE { CX = bitmap.Width, CY = bitmap.Height };
            var pointSrc = new POINT { X = 0, Y = 0 };
            var blend = new BLENDFUNCTION
            {
                BlendOp = 0,
                BlendFlags = 0,
                SourceConstantAlpha = 255,
                AlphaFormat = AC_SRC_ALPHA
            };

            UpdateLayeredWindow(hwnd, screenDc, IntPtr.Zero, ref size, memDc,
                ref pointSrc, 0, ref blend, ULW_ALPHA);
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, screenDc);
            if (hBitmap != IntPtr.Zero)
            {
                SelectObject(memDc, oldBitmap);
                DeleteObject(hBitmap);
            }
            DeleteDC(memDc);
        }
    }
}
