using System.Reflection;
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
    private readonly System.Windows.Forms.Timer _hoverTimer;
    private bool _chatBusy;
    private bool _dragging;
    private bool _firstFrameSeen;
    private DebugApi? _debugApi;
    private SystemProbe? _sysProbe;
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
    /// <summary>Left-button drag in progress (Lua pet.is_dragging: avoidance logic must yield to the user)</summary>
    internal bool IsDragging => _dragging;
    internal SystemProbe? SysProbeRef => _sysProbe;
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

    /// <summary>Chat request started/finished (raised on the UI thread; the chat window shows a "thinking" placeholder)</summary>
    internal event Action<bool>? ChatThinkingChanged;

    /// <summary>Chat request failed (raised on the UI thread; the chat window shows a temporary error message)</summary>
    internal event Action? ChatFailed;

    internal void SayViaBubble(string text, int? duration = null) => _bubble.Show(text, duration);
    internal void SpeakViaTts(string text) => SpeakFiltered(text);

    /// <summary>Unified push pipeline: append to push_log + marshal to the UI thread to run bubble/emotion/TTS/Lua hermes events.
    /// Callers: HermesListener (after token/rate-limit checks) and DebugApi /api/notify (loopback, token-free).</summary>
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
        new(_animator.CurrentStatus,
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
                DebugLog.Error("tts", I18n.T("log.tts.bad_strip_pattern", pattern, ex.Message));
            }
        }

        var filtered = _lua.FilterTts(result);
        if (filtered != null) result = filtered;

        if (string.IsNullOrWhiteSpace(result)) return null;
        // TTS read-aloud limit: the full reply is stored/added to context, but reading overly long text is a poor experience, so truncate per max_reply_chars
        if (result.Length > _llmConfig.MaxReplyChars)
            result = result[.._llmConfig.MaxReplyChars] + "…";
        if (result != text) DebugLog.Info("tts", I18n.T("log.tts.filtered", text, result));
        return result;
    }
    private Point _dragOffset;

    public PetWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        // Topmost via CreateParams' WS_EX_TOPMOST: the TopMost property setter's SetWindowPos
        // lacks SWP_NOACTIVATE and would steal focus (see ISSUE.md); use SetTopMost() for runtime switching
        StartPosition = FormStartPosition.Manual;
        var screen = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(screen.Right - 200, screen.Bottom - 200);
        Size = new Size(150, 150);

        // Load the embedded 256x256 icon for the window/Alt-Tab; the application icon is set via ApplicationIcon in the project file.
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("desq.icon.icon_256x256.ico")!)
        {
            Icon = new Icon(stream);
        }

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

        var avatarRoot = AvatarPaths.Resolve(_llmConfig.AvatarPack);
        var packName = Path.GetFileName(avatarRoot)!;
        _animator = new Animator(avatarRoot);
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
        ctx.Window = this;
        _sysProbe = new SystemProbe(_llmConfig.SysProbeIntervalMs);
        _sysProbe.Start();
        ctx.SysProbe = _sysProbe;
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
        // pack persona segment: look up avatar.<pack>.prompt.persona after LuaHost loads the pack lang
        _llmClient.PersonaProvider = () =>
            I18n.TextOrDefault($"avatar.{packName}.prompt.persona");
        _chatCache = new ChatCache(Path.Combine(AppContext.BaseDirectory, "data", "chat_cache.json"));
        _tts = string.Equals(_llmConfig.TtsEngine, "edge", StringComparison.OrdinalIgnoreCase)
            ? new EdgeTts()
            : new SapiTts();
        if (!string.IsNullOrWhiteSpace(_llmConfig.TtsVoice) &&
            !_tts.SetVoice(_llmConfig.TtsVoice))
            DebugLog.Error("tts", I18n.T("log.tts.voice_fallback", _llmConfig.TtsVoice));

        _lua = new LuaHost(ctx);
        // pack lang goes first: core scripts (menus.lua etc.) consume the pack "global" persona lines during their own loading
        var packRuleFile = Path.Combine(avatarRoot, "avatar_rule.lua");
        LuaHost.PreloadPluginLang(packRuleFile);
        _lua.LoadDirectory(Path.Combine(AppContext.BaseDirectory, "scripts"));
        _lua.LoadDirectory(Path.Combine(AppContext.BaseDirectory, "assets", "item"));
        if (File.Exists(packRuleFile))
            _lua.LoadFile(packRuleFile);
        _lua.LoadDirectory(Path.Combine(avatarRoot, "action"));
        _lua.LoadDirectory(Path.Combine(avatarRoot, "interaction"));
        _expressions.Registered = _lua.ExpressionDescriptions;
        _expressions.StatusProvider = () => _animator.CurrentStatus;
        _expressions.Offsets = _lua.ExpressionOffsets;
        _animator.StatusChanged += _ => _expressions.RefreshPosition();
        var initialStatus = _lua.DefaultStatus ?? _animator.AvailableStatuses.FirstOrDefault();
        if (initialStatus == null)
            DebugLog.Error("avatar", I18n.T("log.avatar.no_status", avatarRoot));
        else
            _animator.SetStatus(initialStatus);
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
        _tray.AddScriptMenuItem(I18n.T("tray.open_shop"), OpenShopWindow, "tray");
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
            // The always-on avatar window must not take focus: otherwise after clicking the avatar / closing a menu,
            // focus stays pinned on PetWindow and steals input focus from the chat window (dragging uses mouse capture, unaffected)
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
                // Focus diagnostics: foreground-window switches are written to DebugLog (module=focus) to pinpoint focus-stealing issues
                _focusWatch = new FocusWatch();
                _focusWatch.Start();
            }
            catch (Exception ex)
            {
                DebugLog.Error("debugapi", I18n.T("log.start_failed", ex.Message));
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
                DebugLog.Error("hermes", I18n.T("log.start_failed", ex.Message));
            }
        }

        // MCP sidecar depends on the Debug API as its upstream; only start it when the Debug API is running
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
                DebugLog.Error("mcp", I18n.T("log.start_failed", ex.Message));
            }
        }
        else if ((_llmConfig.McpEnabled ?? true) && _debugApi == null)
        {
            DebugLog.Error("mcp", I18n.T("log.mcp.need_debug_api"));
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
        // Animator may switch status and dispose the old frame before BeginInvoke executes,
        // so a copy must be made at this synchronous point to avoid the lambda accessing a disposed Bitmap.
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
                    if (Width != clone.Width || Height != clone.Height)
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
        // Skip the bottom-right relocation when the user has set a startup position via the tray "record position"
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
    /// Tolerant matching of keys returned by the LLM: exact (case-insensitive) → strip the parenthesized description suffix and match again.
    /// (LLMs often echo back the whole "key(description)" string; see ISSUE.md)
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
            I18n.T("prompt.interaction_feeling", def.Title),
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
            var menu = new ToolStripMenuItem(I18n.TextOr("interaction_category." + category, category));
            foreach (var def in defs)
            {
                var id = def.Id;
                menu.DropDownItems.Add($"{def.Title}（{def.DurationSec}s）", null,
                    (_, _) => _interactions.Start(category, id));
            }
            _tray.SetDynamicMenu($"interaction:{category}",
                menu.DropDownItems.Count > 0 ? menu : null);
        }

        var shopMenu = new ToolStripMenuItem(I18n.T("tray.shop"));
        foreach (var (kind, kindTitle) in new[] { ("food", I18n.T("kind.food")), ("gift", I18n.T("kind.gift")), ("tool", I18n.T("kind.tool")) })
        {
            var group = new ToolStripMenuItem(kindTitle);
            foreach (var item in _shop.Items.Where(i => i.Kind == kind))
            {
                var id = item.Id;
                group.DropDownItems.Add(I18n.T("fmt.price_gold", item.Title, item.Price), null,
                    (_, _) => _shop.Buy(id));
            }
            if (group.DropDownItems.Count > 0) shopMenu.DropDownItems.Add(group);
        }
        _tray.SetDynamicMenu("shop", shopMenu.DropDownItems.Count > 0 ? shopMenu : null);

        RebuildInventoryMenu();
    }

    private void RebuildInventoryMenu()
    {
        var menu = new ToolStripMenuItem(I18n.T("tray.inventory"));
        menu.DropDownItems.Add(I18n.T("tray.open_inventory"), null, (_, _) => OpenInventoryWindow());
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

    // Topmost state maintained manually: Form.TopMost is not used (its setter's SetWindowPos steals focus; see ISSUE.md)
    private bool _topMost = true;
    internal bool TopMostCurrent => _topMost;
    internal void SetTopMost(bool value)
    {
        if (_topMost == value) return;
        _topMost = value;
        if (IsHandleCreated) NativeMethods.SetTopMostNoActivate(Handle, value);
    }

    /// <summary>Open the shop window (activate and bring to top if already open); singleton tracked by _shopWindow</summary>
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

    /// <summary>Close the shop window (no-op if not open)</summary>
    internal void CloseShopWindow() => ShopWindowRef?.Close();

    /// <summary>Open the inventory window (activate and bring to top if already open); singleton tracked by _inventoryWindow</summary>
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

    /// <summary>Close the inventory window (no-op if not open)</summary>
    internal void CloseInventoryWindow() => InventoryWindowRef?.Close();

    /// <summary>Open the chat window (activate and bring to top if already open); singleton tracked by _chatWindow</summary>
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

    /// <summary>Close the chat window (no-op if not open)</summary>
    internal void CloseChatWindow() => ChatWindowRef?.Close();

    // ===== Menu focus capture/restore =====
    // avatar/tray menus are ToolStripDropDown (activatable windows); after a menu closes, Windows returns
    // focus to the menu owner rather than the previously active window. PetWindow already has WS_EX_NOACTIVATE;
    // here we record whether the foreground window is the chat window before the menu pops up, and give focus
    // back to it on close per that record. Using "foreground window before popup" instead of ActiveForm avoids
    // collateral damage: for new windows (e.g. "open shop") or focus in external apps, no focus action is taken.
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

    /// <summary>Open the push log window (activate and bring to top if already open); singleton tracked by _pushLogWindow</summary>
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

    /// <summary>Close the push log window (no-op if not open)</summary>
    internal void ClosePushLogWindow() => PushLogWindowRef?.Close();

    public void ResetPosition()
    {
        var screen = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(screen.Right - 200, screen.Bottom - 200);
    }

    /// <summary>Tray "record position": save the current position as the default startup position</summary>
    public void RecordPosition()
    {
        _llmConfig.WindowX = Location.X;
        _llmConfig.WindowY = Location.Y;
        _llmConfig.Save();
        _tray.ShowBalloon(I18n.T("balloon.position_recorded", Location.X, Location.Y));
    }

    private void SetApiKey()
    {
        var key = InputDialog.Show(I18n.T("dialog.apikey_title"),
            I18n.T("dialog.apikey_prompt", new Uri(_llmConfig.BaseUrl).Host), this);
        if (key != null)
        {
            _llmConfig.SetApiKey(key);
            _tray.ShowBalloon(I18n.T("balloon.apikey_saved"));
        }
    }

    /// <summary>Chat window send pipeline: user message stored immediately (window shows it at once) → thinking event → LLM → reply lands.
    /// mode=dry burns no token (fake reply + 600ms delay keeps the placeholder visible, for debug verification).</summary>
    internal async Task<bool> SubmitChatAsync(string text, string mode)
    {
        if (_chatBusy) return false;
        if (mode == "real" && !_llmConfig.HasApiKey)
        {
            SetApiKey();
            if (!_llmConfig.HasApiKey) return false;
        }
        var history = _chatCache.Messages.ToList(); // snapshot first: the request body excludes this input (passed via ChatAsync's input parameter)
        AppendUserMessage(text);
        _chatBusy = true;
        ChatThinkingChanged?.Invoke(true);
        try
        {
            DialogueReply? reply;
            if (mode == "dry")
            {
                await Task.Delay(600);
                reply = new DialogueReply(I18n.T("chat.dry_reply", text), "neutral", null, null);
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

    /// <summary>Debug API: chat window send action (validate on the UI thread that the window exists before calling)</summary>
    internal Task<object> ApiChatWindowSendAsync(string? text, string mode)
    {
        var tcs = new TaskCompletionSource<object>();
        BeginInvoke((Action)(async () =>
        {
            try
            {
                var win = ChatWindowRef ?? throw new InvalidOperationException(I18n.T("api.chat_window_not_open"));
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

    /// <summary>User message into context + storage (triggers DialogueAppended; the chat window shows it immediately)</summary>
    private void AppendUserMessage(string input)
    {
        _chatCache.Add("user", input);
        _persistence.AppendDialogue("user", input);
    }

    /// <summary>Assistant reply landing: context/storage + favorability/exp + bubble/TTS/emotion/status_hint/Lua</summary>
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
            reply = new DialogueReply(I18n.T("chat.dry_reply", text), "neutral", null, null);
        }
        else
        {
            if (!_llmConfig.HasApiKey)
                throw new InvalidOperationException(I18n.T("api.no_api_key"));
            reply = await _llmClient.ChatAsync(
                _chatCache.Messages, text, GetActionStatuses(), BuildStatusContext())
                ?? throw new InvalidOperationException(I18n.T("api.llm_failed"));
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
            Filter = I18n.T("data.zip_filter") + " (*.zip)|*.zip",
            FileName = $"desq-backup-{DateTime.Now:yyyyMMdd-HHmmss}.zip"
        };
        if (dlg.ShowDialog() == DialogResult.OK)
        {
            _persistence.ExportZip(dlg.FileName);
            _tray.ShowBalloon(I18n.T("balloon.data_exported"));
        }
    }

    private void ImportData()
    {
        using var dlg = new OpenFileDialog { Filter = I18n.T("data.zip_filter") + " (*.zip)|*.zip" };
        if (dlg.ShowDialog() == DialogResult.OK)
        {
            if (_persistence.ImportZip(dlg.FileName))
            {
                _persistence.LoadState(_stats, _petCtx.Flags, _petCtx.Store);
                _tray.ShowBalloon(I18n.T("balloon.data_imported"));
            }
            else
            {
                _tray.ShowBalloon(I18n.T("balloon.import_failed"));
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
        _tray.ShowBalloon(I18n.T("balloon.stats_reset"));
    }

    private void ClearDialogueLog()
    {
        _persistence.ClearDialogueLog();
        _tray.ShowBalloon(I18n.T("balloon.dialogue_cleared"));
    }

    private void ClearPushLog()
    {
        _persistence.ClearPushLog();
        _tray.ShowBalloon(I18n.T("balloon.pushlog_cleared"));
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
        _sysProbe?.Dispose();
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

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    public static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

    public static string ClassNameOf(IntPtr hwnd)
    {
        var sb = new System.Text.StringBuilder(64);
        GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    public static string TitleOf(IntPtr hwnd)
    {
        var len = GetWindowTextLength(hwnd);
        if (len <= 0) return "";
        var sb = new System.Text.StringBuilder(len + 1);
        GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int x, int y, int cx, int cy, uint uFlags);

    private const uint SwpNoSize = 0x1, SwpNoMove = 0x2, SwpNoActivate = 0x10;

    /// <summary>
    /// Toggle topmost without activating. The SetWindowPos inside the Form.TopMost setter lacks SWP_NOACTIVATE
    /// and synchronously activates the window, stealing focus (confirmed via FocusWatch + WM_ACTIVATE call stack; see ISSUE.md).
    /// The topmost state is maintained here; read it via PetWindow.TopMostCurrent.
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
