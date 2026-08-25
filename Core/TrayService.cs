namespace desq.Core;

public sealed class TrayService : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly PetWindow _window;
    private readonly Animator _animator;
    private readonly ToolStripMenuItem _topMostItem;
    private readonly ToolStripMenuItem _visibilityItem;
    private readonly ToolStripSeparator _separator;
    private readonly Dictionary<string, ToolStripMenuItem> _dynamicMenus = new();
    private readonly List<ScriptMenuEntry> _scriptMenus = new();

    public record ScriptMenuEntry(string Title, Action Action, string Menu = "both");
    public IReadOnlyList<ScriptMenuEntry> ScriptMenuEntries => _scriptMenus;

    public TrayService(PetWindow window, Animator animator, string avatarRoot)
    {
        _window = window;
        _animator = animator;

        var menu = new ContextMenuStrip();
        // 菜单弹出前记住焦点是否在对话窗，关闭后还给它（见 PetWindow.RestoreMenuFocus）
        menu.Opening += (_, _) => window.CaptureMenuFocus();
        menu.Closed += (_, _) => window.RestoreMenuFocus();

        _visibilityItem = new ToolStripMenuItem("隐藏", null, (_, _) => ToggleVisibility());
        menu.Items.Add(_visibilityItem);

        _topMostItem = new ToolStripMenuItem("置顶", null, (_, _) => ToggleTopMost())
        {
            Checked = window.TopMostCurrent
        };
        menu.Items.Add(_topMostItem);

        menu.Items.Add("重置位置", null, (_, _) => _window.ResetPosition());
        menu.Items.Add("位置记录", null, (_, _) => _window.RecordPosition());

        var statusMenu = new ToolStripMenuItem("状态(测试)");
        if (Directory.Exists(avatarRoot))
        {
            foreach (var categoryDir in Directory.GetDirectories(avatarRoot).OrderBy(d => d))
            {
                var category = Path.GetFileName(categoryDir)!;
                if (string.Equals(category, "expression", StringComparison.OrdinalIgnoreCase))
                    continue; // 心情图标目录，非动画状态
                var categoryItem = new ToolStripMenuItem(category);
                foreach (var variantDir in Directory.GetDirectories(categoryDir).OrderBy(d => d))
                {
                    var variant = Path.GetFileName(variantDir)!;
                    if (string.Equals(variant, "diff", StringComparison.OrdinalIgnoreCase))
                        continue; // 表情差分叠加层，非独立动画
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
        menu.Items.Add("退出", null, (_, _) => Application.Exit());

        _icon = new NotifyIcon
        {
            Text = "desq",
            Icon = SystemIcons.Application,
            Visible = true,
            ContextMenuStrip = menu
        };
        _icon.DoubleClick += (_, _) => ToggleVisibility();
    }

    private void ToggleVisibility()
    {
        _window.ToggleVisibility();
        _visibilityItem.Text = _window.Visible ? "隐藏" : "显示";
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
        menu.Items.Insert(index, new ToolStripMenuItem("设置 API Key", null, (_, _) => onSetApiKey()));
        menu.Items.Insert(index, new ToolStripMenuItem("推送记录", null, (_, _) => onShowPushLog()));
        menu.Items.Insert(index, new ToolStripMenuItem("对话", null, (_, _) => onChat()));
    }

    public void AddDataMenu(Action onExport, Action onImport, Action onResetStats, Action onClearLog,
        Action onClearPushLog)
    {
        var dataMenu = new ToolStripMenuItem("数据");
        dataMenu.DropDownItems.Add("导出数据", null, (_, _) => onExport());
        dataMenu.DropDownItems.Add("导入数据", null, (_, _) => onImport());
        dataMenu.DropDownItems.Add(new ToolStripSeparator());
        dataMenu.DropDownItems.Add("重置数值", null, (_, _) => onResetStats());
        dataMenu.DropDownItems.Add("清空对话日志", null, (_, _) => onClearLog());
        dataMenu.DropDownItems.Add("清空推送记录", null, (_, _) => onClearPushLog());

        var menu = _icon.ContextMenuStrip!;
        menu.Items.Insert(menu.Items.IndexOf(_separator), dataMenu);
    }

    public void AddVoiceMenu(IReadOnlyList<string> voices, Func<string?> getCurrent, Action<string?> onSelect)
    {
        var voiceMenu = new ToolStripMenuItem("TTS 音色");
        var items = new List<ToolStripMenuItem>();

        void Refresh()
        {
            var current = getCurrent();
            foreach (var item in items)
                item.Checked = string.Equals(item.Tag as string, current, StringComparison.Ordinal);
        }

        var defaultItem = new ToolStripMenuItem("默认", null, (_, _) => { onSelect(null); Refresh(); });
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
