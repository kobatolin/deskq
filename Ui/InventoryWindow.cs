using desq.Core;

namespace desq.Ui;

/// <summary>
/// 仓库窗口：ItemGridWindow 子类。
/// 徽标=数量（×N），面板按钮=「使用」（无素材，GDI 自绘）；tool 道具隐藏使用按钮。
/// 数据源为 Inventory（join ShopItemDef 取标题/图标/效果）；food 用完后从网格消失。
/// 选择器前缀 "inventory"，缺失项回落 shop.*（theme.css 只需配 .inventory.* 差异项）。
/// </summary>
public sealed class InventoryWindow : ItemGridWindow
{
    private static readonly (string Kind, string Label)[] InventoryTabs =
        { ("food", "食物"), ("tool", "道具") };

    private readonly ShopService _shop;
    private readonly Inventory _inventory;

    public InventoryWindow(ShopService shop, Inventory inventory, Stats stats,
        ThemeManager themes, string themeName)
        : base(stats, inventory, themes, themeName, "inventory")
    {
        _shop = shop;
        _inventory = inventory;
    }

    /// <summary>选中物品的仓库数量（未选中为 null），供调试 API 验证</summary>
    public int? SelectedCount => SelectedEntry is { } e ? _inventory.Count(e.Id) : null;

    protected override IReadOnlyList<(string Kind, string Label)> TabDefs => InventoryTabs;

    protected override string ActionText => "使用";
    protected override string TitleText => "仓库";
    protected override string EmptyHint => "仓库空空如也";

    protected override List<GridEntry> GetEntriesForTab(string kind) =>
        _inventory.Items
            .OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Select(kv =>
            {
                var def = _shop.Find(kv.Key);
                return new GridEntry(kv.Key, def?.Title ?? kv.Key, def?.Kind ?? "food",
                    def?.IconPath, $"×{kv.Value}", def?.Effects ?? new Dictionary<string, int>(), def,
                    def?.Description);
            })
            .Where(e => e.Kind.Equals(kind, StringComparison.OrdinalIgnoreCase))
            .ToList();

    protected override bool ActionVisible(GridEntry entry) =>
        entry.Kind.Equals("food", StringComparison.OrdinalIgnoreCase);

    protected override bool ActionEnabled(GridEntry entry) => _inventory.Count(entry.Id) > 0;

    protected override void DoAction(GridEntry entry)
    {
        var (ok, reason) = _shop.UseItem(entry.Id);
        SetHint(ok ? null : reason);
        // 用完（数量减到 0）的条目从网格消失，SelectedEntry 自动落空 → 面板回到未选中态
    }

    protected override IReadOnlyList<string> PanelLines(GridEntry entry)
    {
        var lines = new List<string>();
        var effects = string.Join("  ", entry.Effects
            .Where(kv => kv.Value != 0)
            .Select(kv => $"{EffectLabels.GetValueOrDefault(kv.Key, kv.Key)}+{kv.Value}"));
        if (effects.Length > 0) lines.Add(effects);
        lines.Add($"仓库: ×{_inventory.Count(entry.Id)}");
        return lines;
    }
}
