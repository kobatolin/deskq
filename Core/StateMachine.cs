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
    private readonly System.Windows.Forms.Timer _changedDebounceTimer;
    private bool _evalPending;
    private readonly Random _rng = new();
    private DateTime _suppressUntil = DateTime.MinValue;
    private DateTime _lastSayAt = DateTime.MinValue;
    private DateTime _lastSwitchAt = DateTime.MinValue;
    private DateTime _feedbackHoldUntil = DateTime.MinValue;
    private string? _lastMood;

    public TimeSpan EvalInterval { get; } = TimeSpan.FromSeconds(5);
    public TimeSpan ChangedDebounceInterval { get; } = TimeSpan.FromSeconds(1);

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
        // Stat changes coalesce through a short debounce: burst writes (e.g. the Lua tick applying
        // energy+mood together) trigger a single Evaluate on a settled snapshot instead of one per setter.
        _changedDebounceTimer = new System.Windows.Forms.Timer
        {
            Interval = (int)ChangedDebounceInterval.TotalMilliseconds
        };
        _changedDebounceTimer.Tick += (_, _) =>
        {
            _changedDebounceTimer.Stop();
            if (!_evalPending) return;
            _evalPending = false;
            Evaluate();
        };
        _stats.Changed += OnStatsChanged;
        // Single chokepoint: every successful status switch (auto/manual/interaction/Lua set_status)
        // flows through Animator.StatusChanged, so the Lua status_changed event fires for all of them.
        _animator.StatusChanged += status => _lua.Emit("status_changed", status);
    }

    public void Start() => _timer.Start();
    public void Stop() => _timer.Stop();

    public void SuppressFor(TimeSpan duration) =>
        _suppressUntil = DateTime.Now + duration;

    private void OnStatsChanged()
    {
        _evalPending = true;
        _changedDebounceTimer.Stop();
        _changedDebounceTimer.Start();
    }

    public (string? Status, string? Mood, string? Say) PeekStatus() => _lua.EvalStatus(_animator.CurrentStatus);

    /// <summary>
    /// Hold the state machine's feedback outputs (status/idle say + mood expression) for a short grace
    /// window: the interaction end boundary just delivered its own closing say/emotion straight to the
    /// bubble/expression services, and an immediate Evaluate would stomp it with the new status's say
    /// or a mood switch. The status switch itself is NOT held. The idle-say cooldown is also restarted
    /// so an idle say cannot pop the interaction's bubble the moment the hold expires.
    /// </summary>
    public void HoldFeedback(TimeSpan span)
    {
        _feedbackHoldUntil = DateTime.Now + span;
        _lastSayAt = DateTime.Now;
    }

    /// <param name="ignoreGlobalCooldown">
    /// Pass true at natural decision boundaries that already occupied the pet (interaction end):
    /// the global switch cooldown would otherwise strand the pet on the finished interaction's image.
    /// </param>
    public void Evaluate(bool ignoreGlobalCooldown = false)
    {
        if (DateTime.Now < _suppressUntil) return;
        var feedbackHeld = DateTime.Now < _feedbackHoldUntil;
        var (status, mood, say) = _lua.EvalStatus(_animator.CurrentStatus);
        // While an interaction's closing say/emotion is on screen, skip the mood expression
        // (without touching _lastMood, so the next tick after the hold can still show it)
        if (!feedbackHeld &&
            !string.IsNullOrEmpty(mood) &&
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
            if (!ignoreGlobalCooldown && cooldown > TimeSpan.Zero && DateTime.Now < _lastSwitchAt + cooldown)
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
        if (DateTime.Now < _feedbackHoldUntil)
        {
            DebugLog.Info("state", $"say held (interaction grace): {say}");
            return;
        }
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

    public void Dispose()
    {
        _timer.Dispose();
        _changedDebounceTimer.Dispose();
    }
}
