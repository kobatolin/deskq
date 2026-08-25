using System.Drawing;
using System.Windows.Forms;

namespace desq.Core;

public sealed class AvatarMenuService
{
    private readonly PetWindow _anchor;
    private readonly Stats _stats;
    private readonly InteractionService _interactions;
    private readonly ShopService _shop;
    private readonly TrayService _tray;
    private readonly Action _onChat;
    private readonly Func<bool> _chatBusy;
    private readonly Action _onOpenShop;
    private readonly Inventory _inventory;
    private readonly Action _onOpenInventory;
    private readonly Action _onShowPushLog;
    private readonly ContextMenuStrip _menu;

    public AvatarMenuService(PetWindow anchor, Stats stats, InteractionService interactions,
        ShopService shop, TrayService tray, Action onChat, Func<bool> chatBusy,
        Action onOpenShop, Inventory inventory, Action onOpenInventory,
        Action onShowPushLog)
    {
        _anchor = anchor;
        _stats = stats;
        _interactions = interactions;
        _shop = shop;
        _tray = tray;
        _onChat = onChat;
        _chatBusy = chatBusy;
        _onOpenShop = onOpenShop;
        _inventory = inventory;
        _onOpenInventory = onOpenInventory;
        _onShowPushLog = onShowPushLog;
        _menu = new ContextMenuStrip();
        // 菜单弹出前记住焦点是否在对话窗，关闭后还给它（见 PetWindow.RestoreMenuFocus）
        _menu.Opening += (_, _) => _anchor.CaptureMenuFocus();
        _menu.Closed += (_, _) => _anchor.RestoreMenuFocus();
    }

    public void Show(Control control, Point location)
    {
        _menu.Items.Clear();
        foreach (var item in BuildModel())
            AddToStrip(_menu.Items, item);
        _menu.Show(control, location);
    }

    public IReadOnlyList<object> List()
    {
        return ToDto(BuildModel());
    }

    public bool Click(IReadOnlyList<string> path, out string? reason)
    {
        reason = null;
        if (path.Count == 0) { reason = "path 为空"; return false; }
        var items = BuildModel();
        var found = FindByPath(items, path, 0);
        if (found == null) { reason = $"未找到菜单项 [{string.Join(" / ", path)}]"; return false; }
        if (!found.Enabled) { reason = found.Reason ?? "当前不可用"; return false; }
        found.Action();
        return true;
    }

    private List<AvatarMenuItemModel> BuildModel()
    {
        var items = new List<AvatarMenuItemModel>();
        items.AddRange(BuildInteractionGroup());
        items.AddRange(BuildShopGroup());
        items.AddRange(BuildInventoryGroup());
        items.AddRange(BuildChatGroup());
        items.AddRange(BuildScriptGroup());
        return items;
    }

    private List<AvatarMenuItemModel> BuildInteractionGroup()
    {
        var group = Group("交互类");
        foreach (var (category, defs) in _interactions.All)
        {
            var categoryNode = Group(category);
            foreach (var def in defs)
            {
                var defCopy = def;
                var categoryCopy = category;
                var reason = _interactions.GetBlockReason(defCopy);
                categoryNode.Children.Add(
                    Item($"{defCopy.Title}（{defCopy.DurationSec}s）",
                        () => _interactions.Start(categoryCopy, defCopy.Id),
                        reason));
            }
            if (categoryNode.Children.Count > 0)
                group.Children.Add(categoryNode);
        }
        return new List<AvatarMenuItemModel> { group };
    }

    private List<AvatarMenuItemModel> BuildShopGroup()
    {
        var group = Group("商店");
        group.Children.Add(Item("打开商店", _onOpenShop));
        var kinds = new[] { ("food", "食物"), ("gift", "礼物"), ("tool", "道具") };
        foreach (var (kind, title) in kinds)
        {
            var items = _shop.Items
                .Where(i => i.Kind.Equals(kind, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (items.Count == 0) continue;

            var kindNode = Group(title);
            foreach (var item in items)
            {
                var itemCopy = item;
                var reason = _stats.Money < itemCopy.Price ? "金币不足" : null;
                kindNode.Children.Add(
                    Item($"{itemCopy.Title}（{itemCopy.Price}金）",
                        () => _shop.Buy(itemCopy.Id),
                        reason));
            }
            group.Children.Add(kindNode);
        }
        return new List<AvatarMenuItemModel> { group };
    }

    private List<AvatarMenuItemModel> BuildInventoryGroup()
    {
        var group = Group("仓库");
        group.Children.Add(Item("打开仓库", _onOpenInventory));
        foreach (var (id, count) in _inventory.Items.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase))
        {
            var def = _shop.Find(id);
            var title = def?.Title ?? id;
            var itemId = id;
            if (def?.Kind == "food")
                group.Children.Add(Item($"{title} ×{count}", () => _shop.UseItem(itemId)));
            else
                group.Children.Add(Item($"{title} ×{count}", () => { }, "道具无法使用"));
        }
        return new List<AvatarMenuItemModel> { group };
    }

    private List<AvatarMenuItemModel> BuildChatGroup()
    {
        var group = Group("对话");
        var busyReason = _chatBusy() ? "对话中" : null;
        group.Children.Add(Item("对话", _onChat, busyReason));
        group.Children.Add(Item("推送记录", _onShowPushLog));
        return new List<AvatarMenuItemModel> { group };
    }

    private List<AvatarMenuItemModel> BuildScriptGroup()
    {
        var group = Group("互动行为");
        foreach (var entry in _tray.ScriptMenuEntries.Where(e =>
                     e.Menu.Equals("avatar", StringComparison.OrdinalIgnoreCase) ||
                     e.Menu.Equals("both", StringComparison.OrdinalIgnoreCase)))
        {
            var e = entry;
            group.Children.Add(Item(e.Title, e.Action));
        }
        return new List<AvatarMenuItemModel> { group };
    }

    private void AddToStrip(ToolStripItemCollection parent, AvatarMenuItemModel model)
    {
        var item = new ToolStripMenuItem(model.Text) { Enabled = model.Enabled };
        if (model.Children.Count > 0)
        {
            foreach (var child in model.Children)
                AddToStrip(item.DropDownItems, child);
            parent.Add(item);
        }
        else
        {
            item.Click += (_, _) => model.Action();
            parent.Add(item);
        }
    }

    private static AvatarMenuItemModel Group(string text) => new(text, text);

    private static AvatarMenuItemModel Item(string text, Action action, string? reason = null)
    {
        var enabled = reason == null;
        var label = enabled ? text : $"{text}（{reason}）";
        return new AvatarMenuItemModel(text, label, action)
        {
            Enabled = enabled,
            Reason = reason
        };
    }

    private static IReadOnlyList<object> ToDto(List<AvatarMenuItemModel> items)
    {
        return items.Select(i => new
        {
            i.OriginalText,
            text = i.Text,
            i.Enabled,
            i.Reason,
            children = ToDto(i.Children)
        }).ToList<object>();
    }

    private static AvatarMenuItemModel? FindByPath(List<AvatarMenuItemModel> items,
        IReadOnlyList<string> path, int depth)
    {
        foreach (var item in items)
        {
            if (item.OriginalText == path[depth])
            {
                if (depth == path.Count - 1) return item;
                return FindByPath(item.Children, path, depth + 1);
            }
        }
        return null;
    }

    public sealed class AvatarMenuItemModel
    {
        public string OriginalText { get; }
        public string Text { get; }
        public Action Action { get; }
        public bool Enabled { get; set; } = true;
        public string? Reason { get; set; }
        public List<AvatarMenuItemModel> Children { get; } = new();

        public AvatarMenuItemModel(string originalText, string? text = null, Action? action = null)
        {
            OriginalText = originalText;
            Text = text ?? originalText;
            Action = action ?? (() => { });
        }
    }
}
