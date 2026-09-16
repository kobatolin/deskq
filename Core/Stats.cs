namespace desq.Core;

public sealed class Stats : IDisposable
{
    public const double MaxStat = 100.0;

    private readonly System.Windows.Forms.Timer _tickTimer;

    private double _energy = 80.0;
    private double _hunger = 80.0;
    private double _thirst = 80.0;
    private double _mood = 80.0;
    private double _favorability = 10.0;
    private int _level = 1;
    private int _exp;
    private int _money;

    public TimeSpan TickInterval { get; } = TimeSpan.FromSeconds(30);

    public double Energy
    {
        get => _energy;
        set
        {
            var v = Math.Clamp(value, 0.0, MaxStat);
            if (v == _energy) return;
            _energy = v;
            Changed?.Invoke();
        }
    }

    public double Hunger
    {
        get => _hunger;
        set
        {
            var v = Math.Clamp(value, 0.0, MaxStat);
            if (v == _hunger) return;
            _hunger = v;
            Changed?.Invoke();
        }
    }

    public double Thirst
    {
        get => _thirst;
        set
        {
            var v = Math.Clamp(value, 0.0, MaxStat);
            if (v == _thirst) return;
            _thirst = v;
            Changed?.Invoke();
        }
    }

    public double Mood
    {
        get => _mood;
        set
        {
            var v = Math.Clamp(value, 0.0, MaxStat);
            if (v == _mood) return;
            _mood = v;
            Changed?.Invoke();
        }
    }

    public double Favorability
    {
        get => _favorability;
        set
        {
            var v = Math.Clamp(value, 0.0, MaxStat);
            if (v == _favorability) return;
            _favorability = v;
            Changed?.Invoke();
        }
    }

    public int Money
    {
        get => _money;
        set
        {
            var v = Math.Max(0, value);
            if (v == _money) return;
            _money = v;
            Changed?.Invoke();
        }
    }

    public int Level { get => _level; internal set => SetField(ref _level, Math.Max(1, value)); }

    public int Exp
    {
        get => _exp;
        set
        {
            var v = Math.Max(0, value);
            if (v == _exp) return;
            _exp = v;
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
    /// <summary>Raised once per TickInterval; decay is no longer hardcoded on the C# side, Lua tick_enhanced takes over</summary>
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
            case "hunger": Hunger += delta; return true;
            case "thirst": Thirst += delta; return true;
            case "mood": Mood += delta; return true;
            case "favorability": Favorability += delta; return true;
            case "exp": Exp += (int)delta; return true;
            case "money": Money += (int)delta; return true;
            default: return false;
        }
    }

    /// <summary>Returns floored integer values for consumers such as LLM/display/HTTP</summary>
    public IReadOnlyDictionary<string, int> Snapshot() => new Dictionary<string, int>
    {
        ["energy"] = (int)Energy,
        ["hunger"] = (int)Hunger,
        ["thirst"] = (int)Thirst,
        ["mood"] = (int)Mood,
        ["favorability"] = (int)Favorability,
        ["level"] = Level,
        ["exp"] = Exp,
        ["money"] = Money,
    };

    /// <summary>Returns raw doubles for Lua computations (decay/scoring)</summary>
    public IReadOnlyDictionary<string, double> SnapshotRaw() => new Dictionary<string, double>
    {
        ["energy"] = Energy,
        ["hunger"] = Hunger,
        ["thirst"] = Thirst,
        ["mood"] = Mood,
        ["favorability"] = Favorability,
        ["level"] = Level,
        ["exp"] = Exp,
        ["money"] = Money,
    };

    public void Dispose() => _tickTimer.Dispose();
}
