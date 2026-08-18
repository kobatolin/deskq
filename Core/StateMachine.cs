using desq.Scripting;

namespace desq.Core;

public sealed class StateMachine : IDisposable
{
    private readonly LuaHost _lua;
    private readonly Animator _animator;
    private readonly Stats _stats;
    private readonly System.Windows.Forms.Timer _timer;
    private DateTime _suppressUntil = DateTime.MinValue;

    public TimeSpan EvalInterval { get; } = TimeSpan.FromSeconds(5);

    public StateMachine(LuaHost lua, Animator animator, Stats stats)
    {
        _lua = lua;
        _animator = animator;
        _stats = stats;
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

    public string? PeekStatus() => _lua.EvalStatus();

    public void Evaluate()
    {
        if (DateTime.Now < _suppressUntil) return;
        var status = _lua.EvalStatus();
        if (!string.IsNullOrEmpty(status) &&
            !string.Equals(status, _animator.CurrentStatus, StringComparison.OrdinalIgnoreCase))
        {
            if (_animator.SetStatus(status))
                _lua.Emit("status_changed", status);
        }
    }

    public void Dispose() => _timer.Dispose();
}
