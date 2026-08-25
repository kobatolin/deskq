using System.Runtime.InteropServices;
using System.Security.Cryptography;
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
    private readonly Inventory _inventory;
    private readonly ShopService _shop;
    private readonly InteractionService _interactions;
    private readonly ThemeManager _themeManager;
    private readonly StatusCardService _statusCard;
    private readonly ExpressionService _expressions;
    private readonly bool _isPackMode;
    private readonly System.Windows.Forms.Timer _hoverTimer;
    private bool _chatBusy;
    private bool _dragging;
    private bool _firstFrameSeen;
    private DebugApi? _debugApi;
    private FocusWatch? _focusWatch;
    private HermesListener? _hermesListener;
    private McpSidecar? _mcpSidecar;
    private AvatarMenuService? _avatarMenu;
    private Ui.ShopWindow? _shopWindow;
    private Ui.InventoryWindow? _inventoryWindow;
    private Ui.ChatWindow? _chatWindow;
    private Ui.ChatLogWindow? _pushLogWindow;

    internal Stats StatsRef => _stats;
    internal Animator AnimatorRef => _animator;
    internal TrayService TrayRef => _tray;
    internal LuaHost LuaRef => _lua;
    internal StateMachine StateMachineRef => _stateMachine;
    internal Persistence PersistenceRef => _persistence;
    internal ChatCache ChatCacheRef => _chatCache;
    internal ITtsEngine TtsRef => _tts;
    internal BubbleService BubbleRef => _bubble;
    internal StatusCardService StatusCardRef => _statusCard;
    internal Inventory InventoryRef => _inventory;
    internal ShopService ShopRef => _shop;
    internal InteractionService InteractionsRef => _interactions;
    internal LlmConfig LlmConfigRef => _llmConfig;
    internal ExpressionService ExpressionsRef => _expressions;
    internal HermesListener? HermesListenerRef => _hermesListener;
    internal McpSidecar? McpSidecarRef => _mcpSidecar;
    internal AvatarMenuService? AvatarMenuRef => _avatarMenu;
    internal Ui.ShopWindow? ShopWindowRef => _shopWindow is { IsDisposed: false } ? _shopWindow : null;
    internal Ui.InventoryWindow? InventoryWindowRef =>
        _inventoryWindow is { IsDisposed: false } ? _inventoryWindow : null;
    internal Ui.ChatWindow? ChatWindowRef =>
        _chatWindow is { IsDisposed: false } ? _chatWindow : null;
    internal Ui.ChatLogWindow? PushLogWindowRef =>
        _pushLogWindow is { IsDisposed: false } ? _pushLogWindow : null;
    internal IDictionary<string, bool> FlagsRef => _petCtx.Flags;
    internal IDictionary<string, string> StoreRef => _petCtx.Store;
    internal bool ChatBusy => _chatBusy;

    /// <summary>对话请求开始/结束（UI 线程触发；对话窗口显示「思考中」占位）</summary>
    internal event Action<bool>? ChatThinkingChanged;

    /// <summary>对话请求失败（UI 线程触发；对话窗口显示临时错误提示）</summary>
    internal event Action? ChatFailed;

    internal void SayViaBubble(string text, int? duration = null) => _bubble.Show(text, duration);
    internal void SpeakViaTts(string text) => SpeakFiltered(text);

    /// <summary>推送统一管线：入库 push_log + 封送 UI 线程执行气泡/表情/TTS/Lua hermes 事件。
    /// 调用方：HermesListener（token/限速校验后）与 DebugApi /api/notify（loopback 免 token）。</summary>
    internal void HandleNotify(string text, string? emotion, int? emotionDuration, int? duration, bool tts)
    {
        _persistence.AppendPushLog(text, emotion, tts);
        Invoke(() =>
        {
            SayViaBubble(text, duration);
            if (!string.IsNullOrWhiteSpace(emotion))
                _expressions.Show(emotion!, emotionDuration);
            if (tts)
                SpeakViaTts(text);
            _lua.Emit("hermes", text, emotion ?? "", tts);
        });
    }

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
        _llmClient.BuildSystemPrompt(
            _animator.AvailableStatuses
                .Where(s => s.StartsWith("action/", StringComparison.OrdinalIgnoreCase))
                .ToList(),
            strict: false, BuildStatusContext());

    private PetStatusContext BuildStatusContext() =>
        new(_animator.CurrentStatus ?? "Default/Nomal",
            _stats.Snapshot(),
            _stats.ExpToNext,
            _lua.StatusDescriptions,
            _expressions.Available.Count > 0 ? _expressions.Available : null);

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
        // TTS 朗读上限：回复全文入库/进上下文，但朗读超长文本体验差，按 max_reply_chars 截断
        if (result.Length > _llmConfig.MaxReplyChars)
            result = result[.._llmConfig.MaxReplyChars] + "…";
        if (result != text) DebugLog.Info("tts", $"过滤: [{text}] -> [{result}]");
        return result;
    }
    private Point _dragOffset;

    public PetWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        // 置顶走 CreateParams 的 WS_EX_TOPMOST：TopMost 属性 setter 的 SetWindowPos
        // 不带 SWP_NOACTIVATE 会抢焦点（见 ISSUE.md）；运行时切换用 SetTopMost()
        StartPosition = FormStartPosition.Manual;
        var screen = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(screen.Right - 200, screen.Bottom - 200);
        Size = new Size(150, 150);

        _llmConfig = LlmConfig.Load(Path.Combine(AppContext.BaseDirectory, "config.json"));
        _llmConfig.Save();
        if (_llmConfig.HermesEnabled ?? true)
        {
            if (string.IsNullOrWhiteSpace(_llmConfig.HermesToken))
            {
                _llmConfig.SetHermesToken(Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));
                _llmConfig.Save();
            }
        }

        if (_llmConfig.WindowX is { } savedX && _llmConfig.WindowY is { } savedY &&
            Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(
                new Rectangle(savedX, savedY, 50, 50))))
        {
            Location = new Point(savedX, savedY);
        }

        var (avatarRoot, isPack) = AvatarPaths.Resolve(_llmConfig.AvatarPack);
        _isPackMode = isPack;
        _animator = new Animator(avatarRoot, isPack ? 0 : 150);
        _animator.FrameChanged += OnFrame;

        _stats = new Stats();
        _tray = new TrayService(this, _animator, avatarRoot);
        _bubble = new BubbleService(this);
        _bubble.DurationScale = _llmConfig.BubbleDurationScale;
        _bubble.DurationMinSec = _llmConfig.BubbleDurationMinSec;
        _bubble.DurationMaxSec = _llmConfig.BubbleDurationMaxSec;
        _bubble.MaxTextChars = _llmConfig.MaxBubbleChars;
        _expressions = new ExpressionService(this, avatarRoot);
        _expressions.DefaultDurationSec = _llmConfig.ExpressionDurationSec;

        var ctx = new PetContext { Stats = _stats, Animator = _animator, Tray = _tray, Config = _llmConfig, Bubble = _bubble, Expression = _expressions };
        _petCtx = ctx;
        _persistence = new Persistence(Path.Combine(AppContext.BaseDirectory, "data"));
        _persistence.LoadState(_stats, ctx.Flags, ctx.Store);
        _inventory = new Inventory(_persistence);
        _shop = new ShopService(_stats, _inventory, _animator, _bubble, ctx.Flags);
        _interactions = new InteractionService(_stats, _inventory, _animator, _bubble,
            this, id => _shop.TitleOf(id), () => _statusCard!.CurrentTheme);
        ctx.Inventory = _inventory;
        ctx.Shop = _shop;
        ctx.Interactions = _interactions;
        _interactions.EmotionShower = key => _expressions.Show(key);

        _llmClient = new LlmClient(_llmConfig);
        _chatCache = new ChatCache(Path.Combine(AppContext.BaseDirectory, "data", "chat_cache.json"));
        _tts = string.Equals(_llmConfig.TtsEngine, "edge", StringComparison.OrdinalIgnoreCase)
            ? new EdgeTts()
            : new SapiTts();
        if (!string.IsNullOrWhiteSpace(_llmConfig.TtsVoice) &&
            !_tts.SetVoice(_llmConfig.TtsVoice))
            DebugLog.Error("tts", $"配置音色 [{_llmConfig.TtsVoice}] 不可用，已回落引擎默认");

        _lua = new LuaHost(ctx);
        _lua.LoadDirectory(Path.Combine(AppContext.BaseDirectory, "scripts"));
        _lua.LoadDirectory(Path.Combine(AppContext.BaseDirectory, "assets", "item"));
        var packRuleFile = Path.Combine(avatarRoot, "avatar_rule.lua");
        if (isPack && File.Exists(packRuleFile))
            _lua.LoadFile(packRuleFile);
        if (isPack)
        {
            _lua.LoadDirectory(Path.Combine(avatarRoot, "action"));
            _lua.LoadDirectory(Path.Combine(avatarRoot, "interaction"));
        }
        _expressions.Registered = _lua.ExpressionDescriptions;
        _expressions.StatusProvider = () => _animator.CurrentStatus;
        _expressions.Offsets = _lua.ExpressionOffsets;
        _animator.StatusChanged += _ => _expressions.RefreshPosition();
        _animator.SetStatus(_lua.DefaultStatus
            ?? _animator.AvailableStatuses.FirstOrDefault()
            ?? "Default/Nomal");
        _stateMachine = new StateMachine(_lua, _animator, _stats, _expressions, _bubble, _llmConfig);
        _interactions.StateMachineRef = _stateMachine;
        _interactions.FlagChecker = name => ctx.Flags.TryGetValue(name, out var v) && v;
        _interactions.LlmRatioProvider = () => _llmConfig.InteractionLlmRatio;
        _interactions.LlmSayHandler = InteractionLlmSayAsync;
        _shop.StateMachineRef = _stateMachine;
        _shop.EmotionShower = key => _expressions.Show(key);
        _interactions.Completed += (_, id) =>
        {
            _lua.Emit("interaction_complete", id);
            SaveState();
        };
        _interactions.Interrupted += (_, id) =>
        {
            _lua.Emit("interaction_complete", id);
            SaveState();
        };
        _stats.Ticked += () => _lua.Emit("tick", 30);
        _inventory.Changed += RebuildInventoryMenu;

        _tray.AddChatMenu(OpenChatWindow, SetApiKey, OpenPushLogWindow);
        _tray.AddScriptMenuItem("打开商店", OpenShopWindow, "tray");
        _tray.AddDataMenu(ExportData, ImportData, ResetStats, ClearDialogueLog, ClearPushLog);
        _tray.AddVoiceMenu(_tts.GetVoices(), () => _llmConfig.TtsVoice, v => SetTtsVoice(v));
        RebuildDynamicMenus();

        _avatarMenu = new AvatarMenuService(this, _stats, _interactions, _shop, _tray,
            OpenChatWindow, () => _chatBusy, OpenShopWindow, _inventory, OpenInventoryWindow,
            OpenPushLogWindow);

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
            if (_dragging) return;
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
            if (!ClientRectangle.Contains(PointToClient(Cursor.Position)))
                _statusCard.Hide();
        };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // 常驻 avatar 窗不吃焦点：否则点击 avatar/菜单关闭后焦点钉在 PetWindow 上，
            // 会把对话窗口的输入焦点切走（拖动靠 mouse capture，不受影响）
            cp.ExStyle |= NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TOOLWINDOW
                          | NativeMethods.WS_EX_NOACTIVATE;
            if (_topMost) cp.ExStyle |= NativeMethods.WS_EX_TOPMOST;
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
                // 焦点诊断器：前台窗口切换写 DebugLog（module=focus），定位抢焦点问题
                _focusWatch = new FocusWatch();
                _focusWatch.Start();
            }
            catch (Exception ex)
            {
                DebugLog.Error("debugapi", $"启动失败: {ex.Message}");
            }
        }

        if (_llmConfig.HermesEnabled ?? true)
        {
            try
            {
                _hermesListener = new HermesListener(this, _llmConfig.HermesBind, _llmConfig.HermesPort, _llmConfig.HermesToken);
                _hermesListener.Start();
            }
            catch (Exception ex)
            {
                DebugLog.Error("hermes", $"启动失败: {ex.Message}");
            }
        }

        // MCP sidecar 依赖 Debug API 作为上游，仅在 Debug API 已启动时拉起
        if ((_llmConfig.McpEnabled ?? true) && _debugApi != null)
        {
            try
            {
                _mcpSidecar = new McpSidecar(_llmConfig.McpBind, _llmConfig.McpPort,
                    _llmConfig.DebugApiPort, _llmConfig.HermesToken);
                _mcpSidecar.Start();
            }
            catch (Exception ex)
            {
                DebugLog.Error("mcp", $"启动失败: {ex.Message}");
            }
        }
        else if ((_llmConfig.McpEnabled ?? true) && _debugApi == null)
        {
            DebugLog.Error("mcp", "Debug API 未启用，MCP sidecar 无法启动（需要上游 /api）");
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
        if (frame == null || IsDisposed || !IsHandleCreated) return;
        // Animator 可能在 BeginInvoke 执行前切换状态并释放旧帧，
        // 因此必须在当前同步点先复制一份，避免 lambda 访问已释放的 Bitmap。
        Bitmap clone;
        try { clone = new Bitmap(frame); }
        catch { return; }
        try
        {
            BeginInvoke(() =>
            {
                try
                {
                    if (IsDisposed) return;
                    if (_isPackMode && (Width != clone.Width || Height != clone.Height))
                        ResizeToFrame(clone);
                    NativeMethods.SetLayeredBitmap(Handle, clone);
                }
                finally
                {
                    clone.Dispose();
                }
            });
        }
        catch
        {
            clone.Dispose();
        }
    }

    private void ResizeToFrame(Bitmap frame)
    {
        Size = new Size(frame.Width, frame.Height);
        if (_firstFrameSeen) return;
        _firstFrameSeen = true;
        // 用户已通过托盘"位置记录"指定启动位置时，不做右下角重定位
        if (_llmConfig.WindowX.HasValue && _llmConfig.WindowY.HasValue) return;
        var screen = Screen.FromControl(this).WorkingArea;
        Location = new Point(screen.Right - frame.Width - 50,
            screen.Bottom - frame.Height - 50);
    }

    private void OnMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
        {
            _hoverTimer.Stop();
            _statusCard.Hide();
            _avatarMenu?.Show(this, e.Location);
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        _hoverTimer.Stop();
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

    /// <summary>
    /// 容错匹配 LLM 返回的 key：精确（大小写不敏感）→ 剥离括号描述后缀再匹配。
    /// （LLM 常把 "key(描述)" 整体抄回，见 ISSUE.md）
    /// </summary>
    private static string? MatchKey(string? value, IEnumerable<string> candidates)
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

    private IReadOnlyList<string> GetActionStatuses() =>
        _animator.AvailableStatuses
            .Where(s => s.StartsWith("action/", StringComparison.OrdinalIgnoreCase))
            .ToList();

    private async Task<bool> InteractionLlmSayAsync(InteractionDef def)
    {
        if (!_llmConfig.HasApiKey) return false;
        var reply = await _llmClient.ChatAsync(Array.Empty<ChatMessage>(),
            $"你刚刚完成了「{def.Title}」。用一句话表达你现在的感受。",
            GetActionStatuses(), BuildStatusContext());
        if (reply == null) return false;
        BeginInvoke(() =>
        {
            _bubble.Show(reply.Reply);
            if (_llmConfig.TtsEnabled) SpeakFiltered(reply.Reply);
            var emotion = MatchKey(reply.Emotion, _expressions.Available.Keys);
            if (emotion != null) _expressions.Show(emotion);
            var hint = MatchKey(reply.StatusHint, GetActionStatuses());
            if (hint != null)
            {
                _stateMachine.SuppressFor(TimeSpan.FromSeconds(30));
                _animator.SetStatus(hint);
            }
        });
        return true;
    }

    private void RebuildDynamicMenus()
    {
        foreach (var (category, defs) in _interactions.All)
        {
            var menu = new ToolStripMenuItem(category);
            foreach (var def in defs)
            {
                var id = def.Id;
                menu.DropDownItems.Add($"{def.Title}（{def.DurationSec}s）", null,
                    (_, _) => _interactions.Start(category, id));
            }
            _tray.SetDynamicMenu($"interaction:{category}",
                menu.DropDownItems.Count > 0 ? menu : null);
        }

        var shopMenu = new ToolStripMenuItem("商店");
        foreach (var (kind, kindTitle) in new[] { ("food", "食物"), ("gift", "礼物"), ("tool", "道具") })
        {
            var group = new ToolStripMenuItem(kindTitle);
            foreach (var item in _shop.Items.Where(i => i.Kind == kind))
            {
                var id = item.Id;
                group.DropDownItems.Add($"{item.Title}（{item.Price}金）", null,
                    (_, _) => _shop.Buy(id));
            }
            if (group.DropDownItems.Count > 0) shopMenu.DropDownItems.Add(group);
        }
        _tray.SetDynamicMenu("shop", shopMenu.DropDownItems.Count > 0 ? shopMenu : null);

        RebuildInventoryMenu();
    }

    private void RebuildInventoryMenu()
    {
        var menu = new ToolStripMenuItem("仓库");
        menu.DropDownItems.Add("打开仓库", null, (_, _) => OpenInventoryWindow());
        if (_inventory.Items.Count > 0) menu.DropDownItems.Add(new ToolStripSeparator());
        foreach (var (id, count) in _inventory.Items)
        {
            var def = _shop.Find(id);
            var title = def?.Title ?? id;
            if (def?.Kind == "food")
            {
                var itemId = id;
                menu.DropDownItems.Add($"{title} ×{count}", null, (_, _) => _shop.UseItem(itemId));
            }
            else
            {
                menu.DropDownItems.Add(new ToolStripMenuItem($"{title} ×{count}") { Enabled = false });
            }
        }
        _tray.SetDynamicMenu("inventory", menu.DropDownItems.Count > 0 ? menu : null);
    }

    public void ToggleVisibility() => Visible = !Visible;

    // 置顶状态自维护：不用 Form.TopMost（其 setter 的 SetWindowPos 会抢焦点，见 ISSUE.md）
    private bool _topMost = true;
    internal bool TopMostCurrent => _topMost;
    internal void SetTopMost(bool value)
    {
        if (_topMost == value) return;
        _topMost = value;
        if (IsHandleCreated) NativeMethods.SetTopMostNoActivate(Handle, value);
    }

    /// <summary>打开商店窗口（已打开则激活置顶）；单例，由 _shopWindow 追踪</summary>
    internal void OpenShopWindow()
    {
        if (ShopWindowRef is { } open)
        {
            open.Activate();
            return;
        }
        var win = new Ui.ShopWindow(_shop, _stats, _inventory, _themeManager, _llmConfig.UiTheme);
        win.FormClosed += (_, _) => _shopWindow = null;
        _shopWindow = win;
        win.Show();
    }

    /// <summary>关闭商店窗口（未打开则无操作）</summary>
    internal void CloseShopWindow() => ShopWindowRef?.Close();

    /// <summary>打开仓库窗口（已打开则激活置顶）；单例，由 _inventoryWindow 追踪</summary>
    internal void OpenInventoryWindow()
    {
        if (InventoryWindowRef is { } open)
        {
            open.Activate();
            return;
        }
        var win = new Ui.InventoryWindow(_shop, _inventory, _stats, _themeManager, _llmConfig.UiTheme);
        win.FormClosed += (_, _) => _inventoryWindow = null;
        _inventoryWindow = win;
        win.Show();
    }

    /// <summary>关闭仓库窗口（未打开则无操作）</summary>
    internal void CloseInventoryWindow() => InventoryWindowRef?.Close();

    /// <summary>打开对话窗口（已打开则激活置顶）；单例，由 _chatWindow 追踪</summary>
    internal void OpenChatWindow()
    {
        if (ChatWindowRef is { } open)
        {
            open.Activate();
            return;
        }
        var win = new Ui.ChatWindow(this, _persistence, _themeManager, _llmConfig);
        win.FormClosed += (_, _) => _chatWindow = null;
        _chatWindow = win;
        win.Show();
    }

    /// <summary>关闭对话窗口（未打开则无操作）</summary>
    internal void CloseChatWindow() => ChatWindowRef?.Close();

    // ===== 菜单焦点捕获/恢复 =====
    // avatar/托盘菜单是 ToolStripDropDown（可激活窗口），菜单关闭后 Windows 会把焦点
    // 回落给菜单 owner 而非之前激活的窗口。PetWindow 已加 WS_EX_NOACTIVATE，
    // 此处再在菜单弹出前记录前台窗口是否就是对话窗，关闭后按记录把焦点还给它。
    // 用「弹出前前台窗口」而非 ActiveForm 判断，避免误伤：点了「打开商店」等新窗口、
    // 或焦点本来在外部应用时，不做任何焦点操作。
    private bool _chatFocusBeforeMenu;

    internal void CaptureMenuFocus()
    {
        _chatFocusBeforeMenu = ChatWindowRef is { Visible: true } w &&
                               NativeMethods.GetForegroundWindow() == w.Handle;
    }

    internal void RestoreMenuFocus()
    {
        if (!_chatFocusBeforeMenu) return;
        _chatFocusBeforeMenu = false;
        if (ChatWindowRef is { Visible: true } w) w.Activate();
    }

    /// <summary>打开推送记录窗口（已打开则激活置顶）；单例，由 _pushLogWindow 追踪</summary>
    internal void OpenPushLogWindow()
    {
        if (PushLogWindowRef is { } open)
        {
            open.Activate();
            return;
        }
        var win = new Ui.ChatLogWindow(
            Ui.ChatLogWindow.PushLogSource(_persistence), _themeManager, _llmConfig.UiTheme);
        win.FormClosed += (_, _) => _pushLogWindow = null;
        _pushLogWindow = win;
        win.Show();
    }

    /// <summary>关闭推送记录窗口（未打开则无操作）</summary>
    internal void ClosePushLogWindow() => PushLogWindowRef?.Close();

    public void ResetPosition()
    {
        var screen = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(screen.Right - 200, screen.Bottom - 200);
    }

    /// <summary>托盘"位置记录"：将当前位置保存为默认启动位置</summary>
    public void RecordPosition()
    {
        _llmConfig.WindowX = Location.X;
        _llmConfig.WindowY = Location.Y;
        _llmConfig.Save();
        _tray.ShowBalloon($"已记录启动位置 ({Location.X}, {Location.Y})");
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

    /// <summary>对话窗口发送管线：用户消息立即入库（窗口即时显示）→ 思考中事件 → LLM → 回复落地。
    /// mode=dry 不烧 token（伪回复 + 600ms 时延让占位可见，供调试验证）。</summary>
    internal async Task<bool> SubmitChatAsync(string text, string mode)
    {
        if (_chatBusy) return false;
        if (mode == "real" && !_llmConfig.HasApiKey)
        {
            SetApiKey();
            if (!_llmConfig.HasApiKey) return false;
        }
        var history = _chatCache.Messages.ToList(); // 先快照：请求体不含本次输入（由 ChatAsync 的 input 参数传）
        AppendUserMessage(text);
        _chatBusy = true;
        ChatThinkingChanged?.Invoke(true);
        try
        {
            DialogueReply? reply;
            if (mode == "dry")
            {
                await Task.Delay(600);
                reply = new DialogueReply($"[dry] 收到：{text}", "neutral", null, null);
            }
            else
            {
                reply = await _llmClient.ChatAsync(history, text, GetActionStatuses(), BuildStatusContext());
            }
            if (reply == null)
            {
                ChatFailed?.Invoke();
                return false;
            }
            ApplyAssistantReply(text, reply);
            return true;
        }
        finally
        {
            _chatBusy = false;
            ChatThinkingChanged?.Invoke(false);
        }
    }

    /// <summary>调试 API：对话窗口 send action（先 UI 线程校验窗口存在再调用）</summary>
    internal Task<object> ApiChatWindowSendAsync(string? text, string mode)
    {
        var tcs = new TaskCompletionSource<object>();
        BeginInvoke((Action)(async () =>
        {
            try
            {
                var win = ChatWindowRef ?? throw new InvalidOperationException("对话窗口未打开（先 action=open）");
                if (text != null) win.SetInput(text);
                var sent = await win.SendAsync(mode);
                tcs.SetResult(new
                {
                    sent,
                    thinking = win.IsThinking,
                    input_chars = win.InputText.Length
                });
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        }));
        return tcs.Task;
    }

    private void ApplyChatResult(string input, DialogueReply reply)
    {
        AppendUserMessage(input);
        ApplyAssistantReply(input, reply);
    }

    /// <summary>用户消息进上下文 + 入库（触发 DialogueAppended，对话窗口即时显示）</summary>
    private void AppendUserMessage(string input)
    {
        _chatCache.Add("user", input);
        _persistence.AppendDialogue("user", input);
    }

    /// <summary>助手回复落地：上下文/入库 + 好感经验 + 气泡/TTS/表情/status_hint/Lua</summary>
    private void ApplyAssistantReply(string input, DialogueReply reply)
    {
        _chatCache.Add("assistant", reply.Reply);
        _persistence.AppendDialogue("assistant", reply.Reply);

        _stats.Favorability += 1;
        _stats.Exp += 2;

        _bubble.Show(reply.Reply);
        if (_llmConfig.TtsEnabled) SpeakFiltered(reply.Reply);
        var emotion = MatchKey(reply.Emotion, _expressions.Available.Keys);
        if (emotion != null) _expressions.Show(emotion);
        var hint = MatchKey(reply.StatusHint, GetActionStatuses());
        if (hint != null)
        {
            _stateMachine.SuppressFor(TimeSpan.FromSeconds(30));
            _animator.SetStatus(hint);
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
                _chatCache.Messages, text, GetActionStatuses(), BuildStatusContext())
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

    private void SaveState() => _persistence.SaveState(_stats, _petCtx.Flags, _petCtx.Store);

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
                _persistence.LoadState(_stats, _petCtx.Flags, _petCtx.Store);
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

    private void ClearPushLog()
    {
        _persistence.ClearPushLog();
        _tray.ShowBalloon("推送记录已清空");
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        SaveState();
        _hermesListener?.Dispose();
        _mcpSidecar?.Dispose();
        _debugApi?.Dispose();
        _saveTimer.Dispose();
        _hoverTimer.Dispose();
        _statusCard.Dispose();
        _interactions.Dispose();
        _stateMachine.Dispose();
        _tts.Dispose();
        _llmClient.Dispose();
        _stats.Dispose();
        _tray.Dispose();
        _expressions.Dispose();
        _animator.Dispose();
        _focusWatch?.Dispose();
        base.OnFormClosing(e);
    }
}

internal static class NativeMethods
{
    public const int WS_EX_LAYERED = 0x80000;
    public const int WS_EX_TOOLWINDOW = 0x80;
    public const int WS_EX_NOACTIVATE = 0x08000000;
    public const int WS_EX_TOPMOST = 0x00000008;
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
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int x, int y, int cx, int cy, uint uFlags);

    private const uint SwpNoSize = 0x1, SwpNoMove = 0x2, SwpNoActivate = 0x10;

    /// <summary>
    /// 不激活地切换置顶。Form.TopMost setter 内部的 SetWindowPos 不带 SWP_NOACTIVATE，
    /// 会同步激活窗口抢焦点（FocusWatch + WM_ACTIVATE 调用栈实测确认，见 ISSUE.md）。
    /// 置顶状态由此处维护，读取走 PetWindow.TopMostCurrent。
    /// </summary>
    public static void SetTopMostNoActivate(IntPtr hwnd, bool topMost)
    {
        SetWindowPos(hwnd, topMost ? new IntPtr(-1) : new IntPtr(-2), 0, 0, 0, 0,
            SwpNoSize | SwpNoMove | SwpNoActivate);
    }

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
