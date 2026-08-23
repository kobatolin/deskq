namespace desq.Core;

public sealed class Stats : IDisposable
{
    public const double MaxStat = 100.0;

    private readonly System.Windows.Forms.Timer _tickTimer;

    private double _energy = 80.0;
    private double _mood = 80.0;
    private double _favorability = 10.0;
    private int _level = 1;
    private int _exp;
    private int _money;

    public TimeSpan TickInterval { get; } = TimeSpan.FromSeconds(30);

    public double Energy
    {
        get => _energy;
        set { _energy = Math.Clamp(value, 0.0, MaxStat); Changed?.Invoke(); }
    }

    public double Mood
    {
        get => _mood;
        set { _mood = Math.Clamp(value, 0.0, MaxStat); Changed?.Invoke(); }
    }

    public double Favorability
    {
        get => _favorability;
        set { _favorability = Math.Clamp(value, 0.0, MaxStat); Changed?.Invoke(); }
    }

    public int Money
    {
        get => _money;
        set
        {
            _money = Math.Max(0, value);
            Changed?.Invoke();
        }
    }

    public int Level { get => _level; internal set => SetField(ref _level, Math.Max(1, value)); }

    public int Exp
    {
        get => _exp;
        set
        {
            _exp = Math.Max(0, value);
            while (_exp >= ExpToNext)
            {
                _exp -= ExpToNext;
                Level++;
            }
            Changed?.Invoke();
        }
    }

    public int ExpToNext => Level * 100;

    public event Action? Changed;
    /// <summary>每 TickInterval 触发一次，C# 侧不再硬编码衰减，由 Lua tick_enhanced 接管</summary>
    public event Action? Ticked;

    public Stats()
    {
        _tickTimer = new System.Windows.Forms.Timer
        {
            Interval = (int)TickInterval.TotalMilliseconds
        };
        _tickTimer.Tick += (_, _) => Tick();
    }

    public void Start() => _tickTimer.Start();
    public void Stop() => _tickTimer.Stop();

    private void Tick()
    {
        Ticked?.Invoke();
    }

    private static void SetField(ref int field, int value)
    {
        field = Math.Clamp(value, 0, (int)MaxStat);
    }

    public bool Apply(string name, double delta)
    {
        switch (name.ToLowerInvariant())
        {
            case "energy": Energy += delta; return true;
            case "mood": Mood += delta; return true;
            case "favorability": Favorability += delta; return true;
            case "exp": Exp += (int)delta; return true;
            case "money": Money += (int)delta; return true;
            default: return false;
        }
    }

    /// <summary>返回 floor 后的整数值，供 LLM/显示/HTTP 等消费侧使用</summary>
    public IReadOnlyDictionary<string, int> Snapshot() => new Dictionary<string, int>
    {
        ["energy"] = (int)Energy,
        ["mood"] = (int)Mood,
        ["favorability"] = (int)Favorability,
        ["level"] = Level,
        ["exp"] = Exp,
        ["money"] = Money,
    };

    /// <summary>返回原始 double，供 Lua 计算（衰减/评分）使用</summary>
    public IReadOnlyDictionary<string, double> SnapshotRaw() => new Dictionary<string, double>
    {
        ["energy"] = Energy,
        ["mood"] = Mood,
        ["favorability"] = Favorability,
        ["level"] = Level,
        ["exp"] = Exp,
        ["money"] = Money,
    };

    public void Dispose() => _tickTimer.Dispose();
}
