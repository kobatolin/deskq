using System.Text;
using desq.Llm;
using desq.Scripting;

namespace desq.Core;

public sealed class StateMachine : IDisposable
{
    private readonly LuaHost _lua;
    private readonly Animator _animator;
    private readonly Stats _stats;
    private readonly ExpressionService? _expression;
    private readonly BubbleService? _bubble;
    private readonly LlmConfig _config;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly Random _rng = new();
    private DateTime _suppressUntil = DateTime.MinValue;
    private DateTime _lastSayAt = DateTime.MinValue;
    private DateTime _lastSwitchAt = DateTime.MinValue;
    private string? _lastMood;

    public TimeSpan EvalInterval { get; } = TimeSpan.FromSeconds(5);

    public StateMachine(LuaHost lua, Animator animator, Stats stats,
        ExpressionService? expression = null, BubbleService? bubble = null,
        LlmConfig? config = null)
    {
        _lua = lua;
        _animator = animator;
        _stats = stats;
        _expression = expression;
        _bubble = bubble;
        _config = config ?? new LlmConfig();
        _timer = new System.Windows.Forms.Timer
        {
            Interval = (int)EvalInterval.TotalMilliseconds
        };
        _timer.Tick += (_, _) => Evaluate();
        _stats.Changed += Evaluate;
    }

    public void Start() => _timer.Start();
    public void Stop() => _timer.Stop();

    public void SuppressFor(TimeSpan duration) =>
        _suppressUntil = DateTime.Now + duration;

    public (string? Status, string? Mood, string? Say) PeekStatus() => _lua.EvalStatus(_animator.CurrentStatus);

    public void Evaluate()
    {
        if (DateTime.Now < _suppressUntil) return;
        var (status, mood, say) = _lua.EvalStatus(_animator.CurrentStatus);
        if (!string.IsNullOrEmpty(mood) &&
            !string.Equals(mood, _lastMood, StringComparison.OrdinalIgnoreCase))
        {
            _lastMood = mood;
            _expression?.Show(mood);
        }
        else if (string.IsNullOrEmpty(mood))
        {
            _lastMood = null; // mood recovered; it can pop up again next time
        }

        if (string.IsNullOrEmpty(status)) return;

        bool changed = !string.Equals(status, _animator.CurrentStatus, StringComparison.OrdinalIgnoreCase);
        if (changed)
        {
            var cooldown = TimeSpan.FromSeconds(_config.StateSwitchCooldownSec);
            if (cooldown > TimeSpan.Zero && DateTime.Now < _lastSwitchAt + cooldown)
            {
                var remain = (int)Math.Ceiling((_lastSwitchAt + cooldown - DateTime.Now).TotalSeconds);
                DebugLog.Info("state",
                    $"skip {_animator.CurrentStatus} -> {status} (global cooldown, remain {remain}s)");
                return;
            }

            string oldStatus = _animator.CurrentStatus;
            if (_animator.SetStatus(status))
            {
                _lastSwitchAt = DateTime.Now;
                _lua.Emit("status_changed", status);
                LogStateChange(oldStatus, status);
                if (!string.IsNullOrEmpty(say) && _rng.NextDouble() < _config.StateSayChance)
                {
                    ShowSay(say);
                }
            }
        }
        else if (!string.IsNullOrEmpty(say) &&
                 DateTime.Now >= _lastSayAt + TimeSpan.FromSeconds(_config.StateIdleSayCooldownSec) &&
                 _rng.NextDouble() < _config.StateIdleSayChance)
        {
            ShowSay(say);
        }
    }

    private void ShowSay(string say)
    {
        _bubble?.Show(say);
        _lastSayAt = DateTime.Now;
    }

    private void LogStateChange(string? oldStatus, string newStatus)
    {
        var sb = new StringBuilder();
        sb.Append(oldStatus ?? "(none)").Append(" -> ").Append(newStatus).Append(" | ");
        var snapshot = _stats.Snapshot();
        foreach (var kv in snapshot)
            sb.Append(kv.Key).Append('=').Append(kv.Value).Append(' ');
        sb.Append("| flags=");
        var flags = _lua.Flags;
        if (flags.Count == 0)
        {
            sb.Append("(none)");
        }
        else
        {
            foreach (var kv in flags)
            {
                sb.Append(kv.Key).Append('=').Append(kv.Value ? "1" : "0").Append(' ');
            }
        }
        DebugLog.Info("state", sb.ToString().TrimEnd());
    }

    public void Dispose() => _timer.Dispose();
}
