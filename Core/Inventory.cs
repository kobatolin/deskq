namespace desq.Core;

public sealed class Inventory
{
    private readonly Persistence _persistence;
    private readonly Dictionary<string, int> _items;

    public Inventory(Persistence persistence)
    {
        _persistence = persistence;
        _items = persistence.LoadInventory();
    }

    public event Action? Changed;

    public IReadOnlyDictionary<string, int> Items => _items;

    public int Count(string item) =>
        _items.TryGetValue(item, out var n) ? n : 0;

    public void Add(string item, int count)
    {
        if (count == 0) return;
        _items[item] = Count(item) + count;
        if (_items[item] <= 0) _items.Remove(item);
        Persist();
    }

    public bool Take(string item, int count = 1)
    {
        if (Count(item) < count) return false;
        Add(item, -count);
        return true;
    }

    public void Set(string item, int count)
    {
        if (count <= 0) _items.Remove(item);
        else _items[item] = count;
        Persist();
    }

    private void Persist()
    {
        _persistence.SaveInventory(_items);
        Changed?.Invoke();
    }
}
