using System.Security.Cryptography;
using desq.Llm;
using desq.Scripting;
using desq.Tts;
using desq.Ui;

namespace desq.Core;

// Composition root: constructs every service in dependency order and wires callbacks/events between them
// (setter-injected back-references like StateMachineRef/EmotionShower exist to break construction cycles),
// plus startup (Start, called from PetWindow.OnShown) and orderly shutdown (Shutdown, from OnFormClosing).
public sealed partial class AppHost
{
    public AppHost()
    {
        // ----- Window first (pure chrome); services anchor to it -----
        Window = new PetWindow();
        Window.Host = this;

        // ----- Config (DPAPI-protected keys) + hermes token auto-generation -----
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

        // ----- Startup position from config (ignored when off every screen's working area) -----
        if (_llmConfig.WindowX is { } savedX && _llmConfig.WindowY is { } savedY &&
            Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(
                new Rectangle(savedX, savedY, 50, 50))))
        {
            Window.Location = new Point(savedX, savedY);
            Window.HasSavedPosition = true;
        }

        // ----- Core avatar services: animator -> tray/bubble/expression overlays -----
        var avatarRoot = AvatarPaths.Resolve(_llmConfig.AvatarPack);
        var packName = Path.GetFileName(avatarRoot)!;
        _animator = new Animator(avatarRoot);
        _animator.FrameChanged += Window.SetFrame;

        _stats = new Stats();
        _tray = new TrayService(this, _animator, avatarRoot);
        _bubble = new BubbleService(Window);
        _bubble.DurationScale = _llmConfig.BubbleDurationScale;
        _bubble.DurationMinSec = _llmConfig.BubbleDurationMinSec;
        _bubble.DurationMaxSec = _llmConfig.BubbleDurationMaxSec;
        _bubble.MaxTextChars = _llmConfig.MaxBubbleChars;
        _expressions = new ExpressionService(Window, avatarRoot);
        _expressions.DefaultDurationSec = _llmConfig.ExpressionDurationSec;

        // ----- Lua context (PetContext is the single Lua-side entry point) + system probe -----
        var ctx = new PetContext { Stats = _stats, Animator = _animator, Tray = _tray, Config = _llmConfig, Bubble = _bubble, Expression = _expressions };
        ctx.Window = Window;
        _sysProbe = new SystemProbe(_llmConfig.SysProbeIntervalMs);
        _sysProbe.Start();
        ctx.SysProbe = _sysProbe;
        _petCtx = ctx;

        // ----- Persistence-backed domain services: inventory / shop / interactions -----
        _persistence = new Persistence(Path.Combine(AppContext.BaseDirectory, "data"));
        _persistence.LoadState(_stats, ctx.Flags, ctx.Store);
        _data = new DataCommands(_persistence, _stats, ctx.Flags, ctx.Store, msg => _tray.ShowBalloon(msg));
        _inventory = new Inventory(_persistence);
        _shop = new ShopService(_stats, _inventory, _animator, _bubble, ctx.Flags);
        _interactions = new InteractionService(_stats, _inventory, _animator, _bubble,
            Window, id => _shop.TitleOf(id), () => _statusCard!.CurrentTheme);
        ctx.Inventory = _inventory;
        ctx.Shop = _shop;
        ctx.Interactions = _interactions;
        _interactions.EmotionShower = key => _expressions.Show(key);

        // ----- LLM client / chat cache / TTS engine -----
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

        // ----- Lua load order: core scripts -> item plugins -> pack rule -> action/interaction plugins -----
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

        // ----- State machine + back-reference wiring (construction cycles broken via setters) -----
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
            _data.SaveState();
        };
        _interactions.Interrupted += (_, id) =>
        {
            _lua.Emit("interaction_complete", id);
            _data.SaveState();
        };
        _stats.Ticked += () => _lua.Emit("tick", 30);

        // ----- Tray static menus + dynamic menus + avatar right-click menu -----
        _tray.AddChatMenu(OpenChatWindow, SetApiKey, OpenPushLogWindow);
        _tray.AddScriptMenuItem(I18n.T("tray.open_shop"), OpenShopWindow, "tray");
        _tray.AddDataMenu(_data.ExportData, _data.ImportData, _data.ResetStats, _data.ClearDialogueLog,
            _data.ClearPushLog);
        _tray.AddVoiceMenu(_tts.GetVoices(), () => _llmConfig.TtsVoice, v => SetTtsVoice(v));
        _tray.BindDynamicMenus(_interactions, _shop, _inventory, OpenInventoryWindow);
        _tray.RebuildDynamicMenus();

        _avatarMenu = new AvatarMenuService(this, _stats, _interactions, _shop, _tray,
            OpenChatWindow, () => _chatBusy, OpenShopWindow, _inventory, OpenInventoryWindow,
            OpenPushLogWindow);

        // ----- Theme manager + hover status card -----
        _themeManager = new ThemeManager(Path.Combine(AppContext.BaseDirectory, "themes"));
        _statusCard = new StatusCardService(Window, _stats, _themeManager, _llmConfig.UiTheme);
        _hoverTimer = new System.Windows.Forms.Timer { Interval = _llmConfig.HoverCardDelayMs };
        _hoverTimer.Tick += (_, _) =>
        {
            _hoverTimer.Stop();
            if (!Window.IsDragging) _statusCard.Show();
        };
        Window.MouseEnter += (_, _) =>
        {
            if (!Window.IsDragging) _hoverTimer.Start();
        };
        Window.MouseLeave += (_, _) =>
        {
            if (Window.IsDragging) return;
            _hoverTimer.Stop();
            _statusCard.Hide();
        };
        Window.MouseUp += (_, _) =>
        {
            if (!Window.ClientRectangle.Contains(Window.PointToClient(Cursor.Position)))
                _statusCard.Hide();
        };

        // ----- Window drag / avatar menu events -----
        Window.DragStarted += () =>
        {
            _hoverTimer.Stop();
            _stats.Stop();
        };
        Window.DragEnded += () => _stats.Start();
        Window.AvatarMenuRequested += pt =>
        {
            _hoverTimer.Stop();
            _statusCard.Hide();
            _avatarMenu?.Show(Window, pt);
        };

        // ----- Periodic persistence -----
        _saveTimer = new System.Windows.Forms.Timer { Interval = 30_000 };
        _saveTimer.Tick += (_, _) => _data.SaveState();
        _saveTimer.Start();
    }

    /// <summary>Called from PetWindow.OnShown: start the runtime services now that the window handle exists.</summary>
    internal void Start()
    {
        _animator.Start();
        _stats.Start();
        _stateMachine.Start();
        _lua.Emit("startup");

        // Debug API (loopback) + focus diagnostics; FocusWatch follows the debug API's lifecycle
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

    /// <summary>Called from PetWindow.OnFormClosing: persist state and dispose services in reverse dependency order.</summary>
    internal void Shutdown()
    {
        _data.SaveState();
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
    }

    private static bool IsDebugBuild =>
#if DEBUG
        true;
#else
        false;
#endif
}
