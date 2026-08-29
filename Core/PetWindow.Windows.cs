namespace desq.Core;

// Singleton management for the four child windows (shop / inventory / chat / push log),
// plus the menu focus capture/restore pair used by avatar and tray menus.
public sealed partial class PetWindow
{
    private Ui.ShopWindow? _shopWindow;
    private Ui.InventoryWindow? _inventoryWindow;
    private Ui.ChatWindow? _chatWindow;
    private Ui.ChatLogWindow? _pushLogWindow;

    internal Ui.ShopWindow? ShopWindowRef => _shopWindow is { IsDisposed: false } ? _shopWindow : null;
    internal Ui.InventoryWindow? InventoryWindowRef =>
        _inventoryWindow is { IsDisposed: false } ? _inventoryWindow : null;
    internal Ui.ChatWindow? ChatWindowRef =>
        _chatWindow is { IsDisposed: false } ? _chatWindow : null;
    internal Ui.ChatLogWindow? PushLogWindowRef =>
        _pushLogWindow is { IsDisposed: false } ? _pushLogWindow : null;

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

    /// <summary>Tray "record position": save the current position as the default startup position</summary>
    public void RecordPosition()
    {
        _llmConfig.WindowX = Location.X;
        _llmConfig.WindowY = Location.Y;
        _llmConfig.Save();
        _tray.ShowBalloon(I18n.T("balloon.position_recorded", Location.X, Location.Y));
    }
}
