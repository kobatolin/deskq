namespace desq.Core;

public sealed class Stats : IDisposable
{
    public const int MaxStat = 100;

    private readonly System.Windows.Forms.Timer _tickTimer;

    private int _energy = 80;
    private int _mood = 80;
    private int _favorability = 10;
    private int _level = 1;
    private int _exp;

    public TimeSpan TickInterval { get; } = TimeSpan.FromSeconds(30);

    public int Energy { get => _energy; set => SetField(ref _energy, value); }
    public int Mood { get => _mood; set => SetField(ref _mood, value); }
    public int Favorability { get => _favorability; set => SetField(ref _favorability, value); }

    public int Level { get => _level; private set => SetField(ref _level, Math.Max(1, value)); }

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
        Energy -= 1;
        Mood -= 1;
    }

    private void SetField(ref int field, int value)
    {
        field = Math.Clamp(value, 0, MaxStat);
        Changed?.Invoke();
    }

    public IReadOnlyDictionary<string, int> Snapshot() => new Dictionary<string, int>
    {
        ["energy"] = Energy,
        ["mood"] = Mood,
        ["favorability"] = Favorability,
        ["level"] = Level,
        ["exp"] = Exp,
    };

    public void Dispose() => _tickTimer.Dispose();
}
