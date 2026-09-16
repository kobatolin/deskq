namespace desq.Core;

// Singleton management for the four child windows (shop / inventory / chat / push log),
// plus the menu focus capture/restore pair used by avatar and tray menus.
public sealed partial class AppHost
{
    private Ui.ShopWindow? _shopWindow;
    private Ui.InventoryWindow? _inventoryWindow;
    private Ui.ChatWindow? _chatWindow;
    private Ui.ChatLogWindow? _pushLogWindow;

    internal Ui.ShopWindow? ShopWindow => _shopWindow is { IsDisposed: false } ? _shopWindow : null;
    internal Ui.InventoryWindow? InventoryWindow =>
        _inventoryWindow is { IsDisposed: false } ? _inventoryWindow : null;
    internal Ui.ChatWindow? ChatWindow =>
        _chatWindow is { IsDisposed: false } ? _chatWindow : null;
    internal Ui.ChatLogWindow? PushLogWindow =>
        _pushLogWindow is { IsDisposed: false } ? _pushLogWindow : null;

    /// <summary>Open the shop window (activate and bring to top if already open); singleton tracked by _shopWindow</summary>
    internal void OpenShopWindow()
    {
        if (ShopWindow is { } open)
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
    internal void CloseShopWindow() => ShopWindow?.Close();

    /// <summary>Open the inventory window (activate and bring to top if already open); singleton tracked by _inventoryWindow</summary>
    internal void OpenInventoryWindow()
    {
        if (InventoryWindow is { } open)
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
    internal void CloseInventoryWindow() => InventoryWindow?.Close();

    /// <summary>Open the chat window (activate and bring to top if already open); singleton tracked by _chatWindow</summary>
    internal void OpenChatWindow()
    {
        if (ChatWindow is { } open)
        {
            open.Activate();
            return;
        }
        var win = new Ui.ChatWindow(this, _persistence, _themeManager, _llmConfig,
            SavedWindowPos(_llmConfig.ChatWindowX, _llmConfig.ChatWindowY),
            SavedWindowSize(_llmConfig.ChatWindowW, _llmConfig.ChatWindowH));
        // Persist the position+size on every close (FormClosing also fires on Application.Exit, so an app exit
        // with the window still open is covered); a MINIMIZED window reports Location (-32000,-32000),
        // so the restore bounds must be used instead
        win.FormClosing += (_, _) => SaveWindowRect(win,
            (x, y) => { _llmConfig.ChatWindowX = x; _llmConfig.ChatWindowY = y; },
            (w, h) => { _llmConfig.ChatWindowW = w; _llmConfig.ChatWindowH = h; });
        win.FormClosed += (_, _) => _chatWindow = null;
        _chatWindow = win;
        win.Show();
    }

    /// <summary>Close the chat window (no-op if not open)</summary>
    internal void CloseChatWindow() => ChatWindow?.Close();

    /// <summary>Last-close position from config, or null when unset / off every screen's working area (same check as the avatar position)</summary>
    private static Point? SavedWindowPos(int? x, int? y)
    {
        if (x is not { } sx || y is not { } sy) return null;
        return Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(new Rectangle(sx, sy, 50, 50)))
            ? new Point(sx, sy)
            : null;
    }

    /// <summary>Last-close size from config, or null when unset (theme default wins)</summary>
    private static Size? SavedWindowSize(int? w, int? h) =>
        w is { } sw && h is { } sh ? new Size(sw, sh) : null;

    private void SaveWindowRect(Form w, Action<int, int> posSetter, Action<int, int>? sizeSetter = null)
    {
        var b = w.WindowState == FormWindowState.Minimized ? w.RestoreBounds : w.Bounds;
        posSetter(b.X, b.Y);
        sizeSetter?.Invoke(b.Width, b.Height);
        _llmConfig.Save();
    }

    // ===== Menu focus capture/restore =====
    // avatar/tray menus are ToolStripDropDown (activatable windows); after a menu closes, Windows returns
    // focus to the menu owner rather than the previously active window. PetWindow already has WS_EX_NOACTIVATE;
    // here we record whether the foreground window is the chat window before the menu pops up, and give focus
    // back to it on close per that record. Using "foreground window before popup" instead of ActiveForm avoids
    // collateral damage: for new windows (e.g. "open shop") or focus in external apps, no focus action is taken.
    private bool _chatFocusBeforeMenu;

    internal void CaptureMenuFocus()
    {
        _chatFocusBeforeMenu = ChatWindow is { Visible: true } w &&
                               NativeMethods.GetForegroundWindow() == w.Handle;
    }

    internal void RestoreMenuFocus()
    {
        if (!_chatFocusBeforeMenu) return;
        _chatFocusBeforeMenu = false;
        if (ChatWindow is { Visible: true } w) w.Activate();
    }

    /// <summary>Open the push log window (activate and bring to top if already open); singleton tracked by _pushLogWindow</summary>
    internal void OpenPushLogWindow()
    {
        if (PushLogWindow is { } open)
        {
            open.Activate();
            return;
        }
        var win = new Ui.ChatLogWindow(
            Ui.ChatLogWindow.PushLogSource(_persistence), _themeManager, _llmConfig.UiTheme,
            startLocation: SavedWindowPos(_llmConfig.PushLogWindowX, _llmConfig.PushLogWindowY));
        win.FormClosing += (_, _) => SaveWindowRect(win,
            (x, y) => { _llmConfig.PushLogWindowX = x; _llmConfig.PushLogWindowY = y; });
        win.FormClosed += (_, _) => _pushLogWindow = null;
        _pushLogWindow = win;
        win.Show();
    }

    /// <summary>Close the push log window (no-op if not open)</summary>
    internal void ClosePushLogWindow() => PushLogWindow?.Close();

    /// <summary>Tray "record position": save the current position as the default startup position</summary>
    internal void RecordPosition()
    {
        _llmConfig.WindowX = Window.Location.X;
        _llmConfig.WindowY = Window.Location.Y;
        _llmConfig.Save();
        _tray.ShowBalloon(I18n.T("balloon.position_recorded", Window.Location.X, Window.Location.Y));
    }
}
