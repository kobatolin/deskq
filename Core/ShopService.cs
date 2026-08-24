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
    /// <summary>面板描述（商店/仓库选中物品时显示；排版约定每行最多 10 个汉字空间、最多 3 行）</summary>
    public string? Description { get; init; }
    /// <summary>使用时弹出的心情图标 key（gift 购买即触发）</summary>
    public string? Emotion { get; init; }
    /// <summary>物品目录下的 icon.png 绝对路径（无则为 null），供今后商店 UI 使用</summary>
    public string? IconPath { get; init; }
    /// <summary>购买成功回调（所有 kind；Lua on_buy）</summary>
    public Action? OnBuy { get; init; }
    /// <summary>使用回调（food 投喂时；gift 购买时立即；Lua on_use）</summary>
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
    private static readonly string[] EffectOrder = { "money", "exp", "energy", "mood", "favorability" };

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

    /// <summary>心情图标展示回调（PetWindow 装配 ExpressionService.Show）</summary>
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
        if (def == null) return PurchaseResult.Fail($"商品不存在 [{id}]");
        if (_stats.Money < def.Price)
            return PurchaseResult.Fail($"金钱不足（需要 {def.Price}，当前 {_stats.Money}）");

        _stats.Money -= def.Price;

        switch (def.Kind)
        {
            case "food":
            case "tool":
                _inventory.Add(def.Id, 1);
                // def.Say 是进食/使用台词，留给 UseItem；购买只给购买提示
                _bubble.Show($"买到了「{def.Title}」，已放入仓库");
                break;
            case "gift":
                ApplyEffects(def);
                _bubble.Show(def.Say ?? $"送出了「{def.Title}」");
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
        if (def == null) return (false, $"未知物品 [{id}]");
        if (def.Kind == "tool") return (false, $"「{def.Title}」是道具，无法使用");
        if (_inventory.Count(id) <= 0) return (false, $"仓库中没有「{def.Title}」");

        _inventory.Take(id);
        ApplyEffects(def);
        _bubble.Show(def.Say ?? $"使用了「{def.Title}」");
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
