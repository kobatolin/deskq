using desq.Core;

namespace desq.Ui;

/// <summary>
/// Shop window: ItemGridWindow subclass.
/// Badge = price (N gold), panel button = buy (shop_buy.png, disabled-alpha when money is insufficient).
/// Style selector prefix "shop" (shop.* in themes/&lt;ui_theme&gt;/theme.css).
/// </summary>
public sealed class ShopWindow : ItemGridWindow
{
    private static readonly (string Kind, string Label)[] ShopTabs =
        { ("food", I18n.T("kind.food")), ("gift", I18n.T("kind.gift")), ("tool", I18n.T("kind.tool")) };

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

    /// <summary>Inventory count of the selected item (null when nothing is selected), for debug API verification</summary>
    public int? SelectedInventoryCount => SelectedEntry is { } e ? _inventory.Count(e.Id) : null;

    protected override IReadOnlyList<(string Kind, string Label)> TabDefs => ShopTabs;

    protected override string TitleText => I18n.T("shop.title");

    protected override List<GridEntry> GetEntriesForTab(string kind) =>
        _shop.Items
            .Where(i => i.Kind.Equals(kind, StringComparison.OrdinalIgnoreCase))
            .Select(i => new GridEntry(i.Id, i.Title, i.Kind, i.IconPath,
                I18n.T("fmt.gold", i.Price), i.Effects, i, i.Description))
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
        if (entry.Def != null) lines.Add(I18n.T("shop.panel_price", entry.Def.Price));
        var effects = string.Join("  ", entry.Effects
            .Where(kv => kv.Value != 0)
            .Select(kv => $"{EffectLabel(kv.Key)}+{kv.Value}"));
        if (effects.Length > 0) lines.Add(effects);
        lines.Add(I18n.T("panel.inventory_count", _inventory.Count(entry.Id)));
        return lines;
    }
}
