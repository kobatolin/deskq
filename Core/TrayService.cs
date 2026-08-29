using System.Reflection;

namespace desq.Core;

public sealed class TrayService : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly AppHost _host;
    private readonly PetWindow _window;
    private readonly Animator _animator;
    private readonly ToolStripMenuItem _topMostItem;
    private readonly ToolStripMenuItem _visibilityItem;
    private readonly ToolStripSeparator _separator;
    private readonly Dictionary<string, ToolStripMenuItem> _dynamicMenus = new();
    private readonly List<ScriptMenuEntry> _scriptMenus = new();

    public record ScriptMenuEntry(string Title, Action Action, string Menu = "both");
    public IReadOnlyList<ScriptMenuEntry> ScriptMenuEntries => _scriptMenus;

    public TrayService(AppHost host, Animator animator, string avatarRoot)
    {
        _host = host;
        _window = host.Window;
        _animator = animator;

        var menu = new ContextMenuStrip();
        // remember whether focus was on the chat window before the menu opens, and give it back after close (see AppHost.RestoreMenuFocus)
        menu.Opening += (_, _) => _host.CaptureMenuFocus();
        menu.Closed += (_, _) => _host.RestoreMenuFocus();

        _visibilityItem = new ToolStripMenuItem(I18n.T("tray.hide"), null, (_, _) => ToggleVisibility());
        menu.Items.Add(_visibilityItem);

        _topMostItem = new ToolStripMenuItem(I18n.T("tray.topmost"), null, (_, _) => ToggleTopMost())
        {
            Checked = _window.TopMostCurrent
        };
        menu.Items.Add(_topMostItem);

        menu.Items.Add(I18n.T("tray.reset_position"), null, (_, _) => _window.ResetPosition());
        menu.Items.Add(I18n.T("tray.record_position"), null, (_, _) => _host.RecordPosition());

        var statusMenu = new ToolStripMenuItem(I18n.T("tray.status_test"));
        if (Directory.Exists(avatarRoot))
        {
            foreach (var categoryDir in Directory.GetDirectories(avatarRoot).OrderBy(d => d))
            {
                var category = Path.GetFileName(categoryDir)!;
                if (string.Equals(category, "expression", StringComparison.OrdinalIgnoreCase))
                    continue; // mood icon directory, not an animation state
                if (string.Equals(category, "lang", StringComparison.OrdinalIgnoreCase))
                    continue; // i18n plugin language directory, not an animation state
                var categoryItem = new ToolStripMenuItem(category);
                foreach (var variantDir in Directory.GetDirectories(categoryDir).OrderBy(d => d))
                {
                    var variant = Path.GetFileName(variantDir)!;
                    if (string.Equals(variant, "diff", StringComparison.OrdinalIgnoreCase))
                        continue; // expression diff overlay, not a standalone animation
                    categoryItem.DropDownItems.Add($"{category}/{variant}", null,
                        (_, _) => _animator.SetStatus($"{category}/{variant}"));
                }
                if (Directory.GetFiles(categoryDir, "*.png").Length > 0)
                    categoryItem.DropDownItems.Add(category, null,
                        (_, _) => _animator.SetStatus(category));
                statusMenu.DropDownItems.Add(categoryItem);
            }
        }
        menu.Items.Add(statusMenu);

        _separator = new ToolStripSeparator();
        menu.Items.Add(_separator);
        menu.Items.Add(I18n.T("tray.exit"), null, (_, _) => Application.Exit());

        using var iconStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("desq.icon.icon_64x64.ico")!;
        _icon = new NotifyIcon
        {
            Text = "desq",
            Icon = new Icon(iconStream),
            Visible = true,
            ContextMenuStrip = menu
        };
        _icon.DoubleClick += (_, _) => ToggleVisibility();
    }

    private void ToggleVisibility()
    {
        _window.ToggleVisibility();
        _visibilityItem.Text = _window.Visible ? I18n.T("tray.hide") : I18n.T("tray.show");
    }

    private void ToggleTopMost()
    {
        _window.SetTopMost(!_window.TopMostCurrent);
        _topMostItem.Checked = _window.TopMostCurrent;
    }

    public void ShowBalloon(string text, int timeoutMs = 3000) =>
        _icon.ShowBalloonTip(timeoutMs, "desq", text, ToolTipIcon.None);

    public void AddScriptMenuItem(string title, Action action, string menu = "both")
    {
        var entry = new ScriptMenuEntry(title, action, menu);
        _scriptMenus.Add(entry);

        var strip = _icon.ContextMenuStrip!;
        if (strip.InvokeRequired)
        {
            strip.Invoke(() => AddTrayItem(entry));
            return;
        }
        AddTrayItem(entry);
    }

    private void AddTrayItem(ScriptMenuEntry entry)
    {
        if (!entry.Menu.Equals("tray", StringComparison.OrdinalIgnoreCase) &&
            !entry.Menu.Equals("both", StringComparison.OrdinalIgnoreCase))
            return;

        var strip = _icon.ContextMenuStrip!;
        strip.Items.Insert(strip.Items.IndexOf(_separator),
            new ToolStripMenuItem(entry.Title, null, (_, _) => entry.Action()));
    }

    public void AddChatMenu(Action onChat, Action onSetApiKey, Action onShowPushLog)
    {
        var menu = _icon.ContextMenuStrip!;
        var index = menu.Items.IndexOf(_separator);
        menu.Items.Insert(index, new ToolStripMenuItem(I18n.T("tray.set_apikey"), null, (_, _) => onSetApiKey()));
        menu.Items.Insert(index, new ToolStripMenuItem(I18n.T("tray.pushlog"), null, (_, _) => onShowPushLog()));
        menu.Items.Insert(index, new ToolStripMenuItem(I18n.T("tray.chat"), null, (_, _) => onChat()));
    }

    public void AddDataMenu(Action onExport, Action onImport, Action onResetStats, Action onClearLog,
        Action onClearPushLog)
    {
        var dataMenu = new ToolStripMenuItem(I18n.T("tray.data"));
        dataMenu.DropDownItems.Add(I18n.T("tray.data.export"), null, (_, _) => onExport());
        dataMenu.DropDownItems.Add(I18n.T("tray.data.import"), null, (_, _) => onImport());
        dataMenu.DropDownItems.Add(new ToolStripSeparator());
        dataMenu.DropDownItems.Add(I18n.T("tray.data.reset_stats"), null, (_, _) => onResetStats());
        dataMenu.DropDownItems.Add(I18n.T("tray.data.clear_dialogue"), null, (_, _) => onClearLog());
        dataMenu.DropDownItems.Add(I18n.T("tray.data.clear_pushlog"), null, (_, _) => onClearPushLog());

        var menu = _icon.ContextMenuStrip!;
        menu.Items.Insert(menu.Items.IndexOf(_separator), dataMenu);
    }

    public void AddVoiceMenu(IReadOnlyList<string> voices, Func<string?> getCurrent, Action<string?> onSelect)
    {
        var voiceMenu = new ToolStripMenuItem(I18n.T("tray.tts_voice"));
        var items = new List<ToolStripMenuItem>();

        void Refresh()
        {
            var current = getCurrent();
            foreach (var item in items)
                item.Checked = string.Equals(item.Tag as string, current, StringComparison.Ordinal);
        }

        var defaultItem = new ToolStripMenuItem(I18n.T("tray.tts_default"), null, (_, _) => { onSelect(null); Refresh(); });
        items.Add(defaultItem);
        voiceMenu.DropDownItems.Add(defaultItem);

        foreach (var voice in voices)
        {
            var item = new ToolStripMenuItem(voice, null, (_, _) => { onSelect(voice); Refresh(); })
            {
                Tag = voice
            };
            items.Add(item);
            voiceMenu.DropDownItems.Add(item);
        }

        Refresh();

        var menu = _icon.ContextMenuStrip!;
        menu.Items.Insert(menu.Items.IndexOf(_separator), voiceMenu);
    }

    // ===== Dynamic menus (interaction categories / shop items / inventory), rebuilt from live data =====
    private InteractionService? _interactions;
    private ShopService? _shop;
    private Inventory? _inventory;
    private Action? _openInventory;

    /// <summary>Wire the data sources for dynamic menus; subscribes to Inventory.Changed internally.</summary>
    public void BindDynamicMenus(InteractionService interactions, ShopService shop, Inventory inventory,
        Action openInventory)
    {
        _interactions = interactions;
        _shop = shop;
        _inventory = inventory;
        _openInventory = openInventory;
        inventory.Changed += RebuildInventoryMenu;
    }

    public void RebuildDynamicMenus()
    {
        if (_interactions == null || _shop == null || _inventory == null || _openInventory == null) return;

        foreach (var (category, defs) in _interactions.All)
        {
            var menu = new ToolStripMenuItem(I18n.TextOr("interaction_category." + category, category));
            foreach (var def in defs)
            {
                var id = def.Id;
                menu.DropDownItems.Add($"{def.Title}（{def.DurationSec}s）", null,
                    (_, _) => _interactions.Start(category, id));
            }
            SetDynamicMenu($"interaction:{category}",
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
        SetDynamicMenu("shop", shopMenu.DropDownItems.Count > 0 ? shopMenu : null);

        RebuildInventoryMenu();
    }

    private void RebuildInventoryMenu()
    {
        if (_shop == null || _inventory == null || _openInventory == null) return;

        var menu = new ToolStripMenuItem(I18n.T("tray.inventory"));
        menu.DropDownItems.Add(I18n.T("tray.open_inventory"), null, (_, _) => _openInventory());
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
        SetDynamicMenu("inventory", menu.DropDownItems.Count > 0 ? menu : null);
    }

    public void SetDynamicMenu(string key, ToolStripMenuItem? menu)
    {
        var strip = _icon.ContextMenuStrip!;
        if (strip.InvokeRequired)
        {
            strip.Invoke(() => SetDynamicMenu(key, menu));
            return;
        }
        if (_dynamicMenus.TryGetValue(key, out var old))
        {
            strip.Items.Remove(old);
            old.Dispose();
            _dynamicMenus.Remove(key);
        }
        if (menu == null) return;
        strip.Items.Insert(strip.Items.IndexOf(_separator), menu);
        _dynamicMenus[key] = menu;
    }

    public IReadOnlyList<string> ListMenuTitles()
    {
        var titles = new List<string>();
        CollectTitles(_icon.ContextMenuStrip!.Items, titles);
        return titles;
    }

    private static void CollectTitles(ToolStripItemCollection items, List<string> titles)
    {
        foreach (ToolStripItem item in items)
        {
            if (item is ToolStripMenuItem menuItem)
            {
                titles.Add(menuItem.Text ?? "");
                CollectTitles(menuItem.DropDownItems, titles);
            }
        }
    }

    public bool ClickMenuItem(string title)
    {
        var item = FindMenuItem(_icon.ContextMenuStrip!.Items, title);
        if (item == null) return false;
        item.PerformClick();
        return true;
    }

    private static ToolStripMenuItem? FindMenuItem(ToolStripItemCollection items, string title)
    {
        foreach (ToolStripItem item in items)
        {
            if (item is ToolStripMenuItem menuItem)
            {
                if (string.Equals(menuItem.Text, title, StringComparison.OrdinalIgnoreCase))
                    return menuItem;
                var found = FindMenuItem(menuItem.DropDownItems, title);
                if (found != null) return found;
            }
        }
        return null;
    }

    public void Dispose() => _icon.Dispose();
}
