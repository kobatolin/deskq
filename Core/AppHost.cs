using desq.Llm;
using desq.Scripting;
using desq.Tts;
using desq.Ui;

namespace desq.Core;

// Non-Form composition root: owns every service, wires them in dependency order in its constructor
// (setter-injected back-references like StateMachineRef break construction cycles), and exposes
// read-only accessors consumed by DebugApi / HermesListener / TrayService / ChatWindow.
// PetWindow is pure window chrome and reaches the host only via the Host property + events.
//
// Split into partials by responsibility:
//   AppHost.cs           — fields + read-only accessors (this file)
//   AppHost.Lifecycle.cs — constructor wiring, Start() (window shown), Shutdown() (window closing)
//   AppHost.Facade.cs    — notify pipeline, bubble/TTS, config writes
//   AppHost.Chat.cs      — chat send pipeline + LLM prompt assembly
//   AppHost.Windows.cs   — shop/inventory/chat/push-log window singletons + menu focus capture/restore
public sealed partial class AppHost
{
    /// <summary>The avatar window (pure chrome); created first, everything else wires around it.</summary>
    public PetWindow Window { get; }

    // ===== Services =====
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
    private readonly DataCommands _data;
    private readonly System.Windows.Forms.Timer _hoverTimer;
    private DebugApi? _debugApi;
    private SystemProbe? _sysProbe;
    private FocusWatch? _focusWatch;
    private HermesListener? _hermesListener;
    private McpSidecar? _mcpSidecar;
    private AvatarMenuService? _avatarMenu;

    // ===== Read-only accessors (consumed mainly by DebugApi / HermesListener) =====
    internal Stats Stats => _stats;
    internal Animator Animator => _animator;
    internal TrayService Tray => _tray;
    internal LuaHost Lua => _lua;
    internal StateMachine StateMachine => _stateMachine;
    internal Persistence Persistence => _persistence;
    internal ChatCache ChatCache => _chatCache;
    internal ITtsEngine Tts => _tts;
    internal BubbleService Bubble => _bubble;
    internal StatusCardService StatusCard => _statusCard;
    internal Inventory Inventory => _inventory;
    internal ShopService Shop => _shop;
    internal InteractionService Interactions => _interactions;
    internal LlmConfig LlmConfig => _llmConfig;
    internal ExpressionService Expressions => _expressions;
    internal HermesListener? HermesListener => _hermesListener;
    internal McpSidecar? McpSidecar => _mcpSidecar;
    internal AvatarMenuService? AvatarMenu => _avatarMenu;
    internal SystemProbe? SysProbe => _sysProbe;
    internal IDictionary<string, bool> Flags => _petCtx.Flags;
    internal IDictionary<string, string> Store => _petCtx.Store;
}
