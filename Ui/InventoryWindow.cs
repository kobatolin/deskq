using desq.Core;

namespace desq.Ui;

/// <summary>
/// Inventory window: ItemGridWindow subclass.
/// Badge = quantity (xN), panel button = "Use" (no image asset, GDI custom-drawn); the Use button is hidden for tool items.
/// Data source is Inventory (joined with ShopItemDef for title/icon/effects); food disappears from the grid once used up.
/// Selector prefix "inventory", missing entries fall back to shop.* (theme.css only needs to configure the differing .inventory.* entries).
/// </summary>
public sealed class InventoryWindow : ItemGridWindow
{
    private static readonly (string Kind, string Label)[] InventoryTabs =
        { ("food", I18n.T("kind.food")), ("tool", I18n.T("kind.tool")) };

    private readonly ShopService _shop;
    private readonly Inventory _inventory;

    public InventoryWindow(ShopService shop, Inventory inventory, Stats stats,
        ThemeManager themes, string themeName)
        : base(stats, inventory, themes, themeName, "inventory")
    {
        _shop = shop;
        _inventory = inventory;
    }

    /// <summary>Inventory count of the selected item (null when nothing is selected), for debug API verification</summary>
    public int? SelectedCount => SelectedEntry is { } e ? _inventory.Count(e.Id) : null;

    protected override IReadOnlyList<(string Kind, string Label)> TabDefs => InventoryTabs;

    protected override string ActionText => I18n.T("inventory.action_use");
    protected override string TitleText => I18n.T("inventory.title");
    protected override string EmptyHint => I18n.T("inventory.empty_hint");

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
        // Entries used up (count down to 0) disappear from the grid and SelectedEntry automatically becomes empty -> the panel returns to the unselected state
    }

    protected override IReadOnlyList<string> PanelLines(GridEntry entry)
    {
        var lines = new List<string>();
        var effects = string.Join("  ", entry.Effects
            .Where(kv => kv.Value != 0)
            .Select(kv => $"{EffectLabel(kv.Key)}+{kv.Value}"));
        if (effects.Length > 0) lines.Add(effects);
        lines.Add(I18n.T("panel.inventory_count", _inventory.Count(entry.Id)));
        return lines;
    }
}
