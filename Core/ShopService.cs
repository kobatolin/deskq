namespace desq.Core;

public sealed class ShopItemDef
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Kind { get; init; }
    public int Price { get; init; }
    public Dictionary<string, int> Effects { get; init; } = new();
    public string? Flag { get; init; }
    public string? Status { get; init; }
    public string? Say { get; init; }
    /// <summary>Panel description (shown when an item is selected in the shop/inventory; layout convention: at most 10 CJK-char widths per line, at most 3 lines)</summary>
    public string? Description { get; init; }
    /// <summary>Mood icon key shown on use (gifts trigger it immediately on purchase)</summary>
    public string? Emotion { get; init; }
    /// <summary>Absolute path of icon.png under the item directory (null if absent), for future shop UI use</summary>
    public string? IconPath { get; init; }
    /// <summary>Purchase success callback (all kinds; Lua on_buy)</summary>
    public Action? OnBuy { get; init; }
    /// <summary>Use callback (when feeding a food; immediately on purchase for gifts; Lua on_use)</summary>
    public Action? OnUse { get; init; }
}

public sealed class PurchaseResult
{
    public bool Ok { get; init; }
    public string? Reason { get; init; }
    public int Price { get; init; }
    public int MoneyLeft { get; init; }

    public static PurchaseResult Fail(string reason) => new() { Reason = reason };
}

public sealed class ShopService
{
    private static readonly string[] EffectOrder = { "money", "exp", "energy", "hunger", "thirst", "mood", "favorability" };

    private readonly Stats _stats;
    private readonly Inventory _inventory;
    private readonly Animator _animator;
    private readonly BubbleService _bubble;
    private readonly IDictionary<string, bool> _flags;
    private StateMachine? _stateMachine;

    private readonly List<ShopItemDef> _items = new();

    public ShopService(Stats stats, Inventory inventory, Animator animator,
        BubbleService bubble, IDictionary<string, bool> flags)
    {
        _stats = stats;
        _inventory = inventory;
        _animator = animator;
        _bubble = bubble;
        _flags = flags;
    }

    public StateMachine? StateMachineRef
    {
        get => _stateMachine;
        set => _stateMachine = value;
    }

    /// <summary>Mood icon display callback (wired by PetWindow to ExpressionService.Show)</summary>
    public Action<string>? EmotionShower { get; set; }

    public IReadOnlyList<ShopItemDef> Items => _items;

    public ShopItemDef? Find(string id) =>
        _items.FirstOrDefault(i => i.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    public string? TitleOf(string id) => Find(id)?.Title;

    public void Register(ShopItemDef def)
    {
        _items.RemoveAll(i => i.Id.Equals(def.Id, StringComparison.OrdinalIgnoreCase));
        _items.Add(def);
    }

    public PurchaseResult Buy(string id)
    {
        var def = Find(id);
        if (def == null) return PurchaseResult.Fail(I18n.T("shop.error_not_found", id));
        if (_stats.Money < def.Price)
            return PurchaseResult.Fail(I18n.T("shop.error_no_money", def.Price, _stats.Money));

        _stats.Money -= def.Price;

        switch (def.Kind)
        {
            case "food":
            case "tool":
                _inventory.Add(def.Id, 1);
                // def.Say is the eating/using line, reserved for UseItem; buying only shows the purchase notice
                _bubble.Show(I18n.T("shop.bought", def.Title));
                break;
            case "gift":
                ApplyEffects(def);
                _bubble.Show(def.Say ?? I18n.T("shop.gift_sent", def.Title));
                ShowEmotion(def);
                def.OnUse?.Invoke();
                break;
        }
        def.OnBuy?.Invoke();
        return new PurchaseResult { Ok = true, Price = def.Price, MoneyLeft = _stats.Money };
    }

    public (bool ok, string? reason) UseItem(string id)
    {
        var def = Find(id);
        if (def == null) return (false, I18n.T("shop.error_unknown_item", id));
        if (def.Kind == "tool") return (false, I18n.T("shop.error_is_tool", def.Title));
        if (_inventory.Count(id) <= 0) return (false, I18n.T("shop.error_not_in_inventory", def.Title));

        _inventory.Take(id);
        ApplyEffects(def);
        _bubble.Show(def.Say ?? I18n.T("shop.used", def.Title));
        ShowEmotion(def);
        def.OnUse?.Invoke();
        return (true, null);
    }

    private void ShowEmotion(ShopItemDef def)
    {
        if (!string.IsNullOrEmpty(def.Emotion)) EmotionShower?.Invoke(def.Emotion);
    }

    private void ApplyEffects(ShopItemDef def)
    {
        foreach (var name in EffectOrder)
        {
            if (def.Effects.TryGetValue(name, out var delta) && delta != 0)
                _stats.Apply(name, delta);
        }
        if (!string.IsNullOrEmpty(def.Flag)) _flags[def.Flag] = true;
        if (!string.IsNullOrEmpty(def.Status))
        {
            _stateMachine?.SuppressFor(TimeSpan.FromSeconds(30));
            _animator.SetStatus(def.Status);
        }
    }
}
