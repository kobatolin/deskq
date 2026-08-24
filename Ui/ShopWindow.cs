using desq.Core;

namespace desq.Ui;

/// <summary>
/// 商店窗口：ItemGridWindow 子类。
/// 徽标=价格（N 金），面板按钮=购买（shop_buy.png，金钱不足 disabled-alpha）。
/// 样式选择器前缀 "shop"（themes/&lt;ui_theme&gt;/theme.css 的 shop.*）。
/// </summary>
public sealed class ShopWindow : ItemGridWindow
{
    private static readonly (string Kind, string Label)[] ShopTabs =
        { ("food", "食物"), ("gift", "礼物"), ("tool", "道具") };

    private readonly ShopService _shop;
    private readonly Stats _stats;
    private readonly Inventory _inventory;

    public ShopWindow(ShopService shop, Stats stats, Inventory inventory,
        ThemeManager themes, string themeName)
        : base(stats, inventory, themes, themeName, "shop")
    {
        _shop = shop;
        _stats = stats;
        _inventory = inventory;
    }

    /// <summary>选中物品在仓库中的数量（未选中为 null），供调试 API 验证</summary>
    public int? SelectedInventoryCount => SelectedEntry is { } e ? _inventory.Count(e.Id) : null;

    protected override IReadOnlyList<(string Kind, string Label)> TabDefs => ShopTabs;

    protected override List<GridEntry> GetEntriesForTab(string kind) =>
        _shop.Items
            .Where(i => i.Kind.Equals(kind, StringComparison.OrdinalIgnoreCase))
            .Select(i => new GridEntry(i.Id, i.Title, i.Kind, i.IconPath,
                $"{i.Price} 金", i.Effects, i, i.Description))
            .ToList();

    protected override bool ActionVisible(GridEntry entry) => true;

    protected override bool ActionEnabled(GridEntry entry) =>
        entry.Def != null && _stats.Money >= entry.Def.Price;

    protected override void DoAction(GridEntry entry)
    {
        var result = _shop.Buy(entry.Id);
        SetHint(result.Ok ? null : result.Reason);
    }

    protected override IReadOnlyList<string> PanelLines(GridEntry entry)
    {
        var lines = new List<string>();
        if (entry.Def != null) lines.Add($"价格: {entry.Def.Price} 金");
        var effects = string.Join("  ", entry.Effects
            .Where(kv => kv.Value != 0)
            .Select(kv => $"{EffectLabels.GetValueOrDefault(kv.Key, kv.Key)}+{kv.Value}"));
        if (effects.Length > 0) lines.Add(effects);
        lines.Add($"仓库: ×{_inventory.Count(entry.Id)}");
        return lines;
    }
}
