using desq.Llm;
using desq.Scripting;
using desq.Tts;
using desq.Ui;

namespace desq.Core;

// The always-on avatar window. Split into partials by responsibility:
//   PetWindow.cs           — window body behavior (this file): fields, service accessors, layered frame rendering, drag, hover, topmost
//   PetWindow.Facade.cs    — facade used by DebugApi/Hermes: notify pipeline, bubble/TTS, config writes
//   PetWindow.Chat.cs      — chat send pipeline + LLM prompt assembly
//   PetWindow.Windows.cs   — shop/inventory/chat/push-log window singletons + menu focus capture/restore
//   PetWindow.Lifecycle.cs — composition root (constructor wiring), startup, shutdown
// Dynamic tray menus live in TrayService (RebuildDynamicMenus); data commands in Core/DataCommands;
// TTS read-aloud text prep in Tts/TtsTextPipeline; LLM reply key matching in Llm/LlmReplyKeyMatcher.
public sealed partial class PetWindow : Form
{
    // ===== Services (constructed and wired in PetWindow.Lifecycle.cs) =====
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
    private bool _dragging;
    private bool _firstFrameSeen;
    private DebugApi? _debugApi;
    private SystemProbe? _sysProbe;
    private FocusWatch? _focusWatch;
    private HermesListener? _hermesListener;
    private McpSidecar? _mcpSidecar;
    private AvatarMenuService? _avatarMenu;

    // ===== Service accessors (service-locator style; consumed mainly by DebugApi/HermesListener) =====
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
    internal IDictionary<string, bool> FlagsRef => _petCtx.Flags;
    internal IDictionary<string, string> StoreRef => _petCtx.Store;

    private Point _dragOffset;

    // ===== Window chrome: layered, toolwindow, never activated =====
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

    // ===== Frame rendering: push each animator frame into the layered window =====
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

    // ===== Mouse: left-drag to move (stats tick pauses while dragging), right-click opens the avatar menu =====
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

    // ===== Visibility / topmost =====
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

    public void ResetPosition()
    {
        var screen = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(screen.Right - 200, screen.Bottom - 200);
    }
}
