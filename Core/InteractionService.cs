namespace desq.Core;

public sealed class InteractionDef
{
    public required string Category { get; init; }
    public required string Id { get; init; }
    public required string Title { get; init; }
    public int DurationSec { get; init; } = 5;
    public bool Interruptible { get; init; }
    public Dictionary<string, int> Effects { get; init; } = new();
    public Dictionary<string, int> InterruptPenalty { get; init; } = new();
    public int RequireLevel { get; init; }
    public string? RequireItem { get; init; }
    public string? RequireStatus { get; init; }
    public string? RequireFlag { get; init; }

    public string? StartSay { get; init; }
    public Dictionary<string, List<string>> StartSayTiers { get; init; } = new();
    public string? StartEmotion { get; init; }

    public string? EndSay { get; init; }
    public Dictionary<string, List<string>> EndSayTiers { get; init; } = new();
    public string? EndEmotion { get; init; }

    public string? InterruptSay { get; init; }
    public string? InterruptEmotion { get; init; }

    public string? Status { get; init; }
    public double? LlmRatio { get; init; }
    public Action? Run { get; init; }
    public Action<int>? OnInterrupt { get; init; }

    /// <summary>
    /// 按好感度从 EndSayTiers 选一句。严格向下回退：当前层 → 低层 → default。
    /// 未配置分层时回落 <see cref="EndSay"/>。
    /// </summary>
    public string? ResolveEndSay(int favorability, Random rng) =>
        ResolveTiered(EndSayTiers, EndSay, favorability, rng);

    /// <summary>
    /// 按好感度从 StartSayTiers 选一句。回退规则同 <see cref="ResolveEndSay"/>。
    /// </summary>
    public string? ResolveStartSay(int favorability, Random rng) =>
        ResolveTiered(StartSayTiers, StartSay, favorability, rng);

    private static string? ResolveTiered(
        Dictionary<string, List<string>> tiers,
        string? fallback, int favorability, Random rng)
    {
        if (tiers.Count == 0) return fallback;
        var tier = favorability >= 70 ? "love"
            : favorability >= 40 ? "friend"
            : favorability >= 15 ? "know"
            : "default";
        var fallbackOrder = tier switch
        {
            "love" => new[] { "love", "friend", "know", "default" },
            "friend" => new[] { "friend", "know", "default" },
            "know" => new[] { "know", "default" },
            _ => new[] { "default" }
        };
        foreach (var t in fallbackOrder)
        {
            if (tiers.TryGetValue(t, out var list) && list.Count > 0)
                return list[rng.Next(list.Count)];
        }
        return fallback;
    }
}

public sealed class InteractionResult
{
    public bool Ok { get; init; }
    public string? Reason { get; init; }
    public int DurationSec { get; init; }
    public bool Cancelled { get; init; }
    public double Ratio { get; init; }
    public Dictionary<string, int> Settled { get; init; } = new();
    public Dictionary<string, int> Penalty { get; init; } = new();

    public static InteractionResult Fail(string reason) => new() { Reason = reason };
}

public sealed class InteractionService : IDisposable
{
    private static readonly string[] EffectOrder = { "money", "exp", "energy", "mood", "favorability" };

    private readonly Stats _stats;
    private readonly Inventory _inventory;
    private readonly Animator _animator;
    private readonly BubbleService _bubble;
    private readonly Form _anchor;
    private readonly Func<string, string?> _itemTitle;
    private readonly Func<Ui.Theme> _themeProvider;
    private StateMachine? _stateMachine;

    private readonly Dictionary<string, List<InteractionDef>> _byCategory =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Windows.Forms.Timer _timer;
    private InteractionDef? _active;
    private DateTime _startedAt;
    private ProgressForm? _progressForm;

    public InteractionService(Stats stats, Inventory inventory, Animator animator,
        BubbleService bubble, Form anchor,
        Func<string, string?> itemTitle, Func<Ui.Theme> themeProvider)
    {
        _stats = stats;
        _inventory = inventory;
        _animator = animator;
        _bubble = bubble;
        _anchor = anchor;
        _itemTitle = itemTitle;
        _themeProvider = themeProvider;
        _timer = new System.Windows.Forms.Timer { Interval = 200 };
        _timer.Tick += (_, _) => Tick();
        _anchor.Move += (_, _) => PositionProgress();
    }

    public StateMachine? StateMachineRef
    {
        get => _stateMachine;
        set => _stateMachine = value;
    }

    public event Action<string, string>? Completed;
    public event Action<string, string>? Interrupted;

    public Func<double>? LlmRatioProvider { get; set; }
    public Func<InteractionDef, Task<bool>>? LlmSayHandler { get; set; }

    /// <summary>情绪图标触发回调，由 PetWindow 接 ExpressionService</summary>
    public Action<string>? EmotionShower { get; set; }

    private static readonly Random RouteRandom = new();

    public IReadOnlyDictionary<string, List<InteractionDef>> All => _byCategory;
    public bool IsBusy => _active != null;
    public Rectangle? ProgressBounds => _progressForm?.Bounds;

    public object? ActiveInfo => _active == null
        ? null
        : new
        {
            category = _active.Category,
            id = _active.Id,
            title = _active.Title,
            elapsed = (int)(DateTime.Now - _startedAt).TotalSeconds,
            duration = _active.DurationSec,
            interruptible = _active.Interruptible,
            progress_position = _progressForm == null
                ? null
                : new
                {
                    x = _progressForm.Location.X,
                    y = _progressForm.Location.Y,
                    width = _progressForm.Width,
                    height = _progressForm.Height
                }
        };

    public void Register(InteractionDef def)
    {
        if (!_byCategory.TryGetValue(def.Category, out var list))
            _byCategory[def.Category] = list = new List<InteractionDef>();
        list.RemoveAll(d => d.Id.Equals(def.Id, StringComparison.OrdinalIgnoreCase));
        list.Add(def);
    }

    public InteractionResult Start(string category, string id)
    {
        if (!_byCategory.TryGetValue(category, out var list))
            return InteractionResult.Fail($"未知交互分类 [{category}]");
        var def = list.FirstOrDefault(d => d.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (def == null) return InteractionResult.Fail($"未知交互 [{category}/{id}]");

        if (_active != null)
            return InteractionResult.Fail($"正在{_active.Title}中…");

        var blockedBy = CheckRequires(def);
        if (blockedBy != null)
        {
            _bubble.Show(blockedBy);
            return InteractionResult.Fail(blockedBy);
        }

        _active = def;
        _startedAt = DateTime.Now;
        if (!string.IsNullOrEmpty(def.Status))
        {
            _stateMachine?.SuppressFor(TimeSpan.FromSeconds(def.DurationSec));
            _animator.SetStatus(def.Status);
        }
        _progressForm = new ProgressForm(_themeProvider(), def.Title,
            () => Cancel());
        PositionProgress();
        _progressForm.FormClosed += (_, _) => _progressForm = null;
        _progressForm.Show(_anchor);
        _timer.Start();

        var startSay = def.ResolveStartSay((int)_stats.Favorability, RouteRandom);
        if (!string.IsNullOrEmpty(startSay))
        {
            _bubble.Show(startSay);
            DebugLog.Info("interaction", $"{def.Category}/{def.Id} start text={startSay}");
        }
        if (!string.IsNullOrEmpty(def.StartEmotion))
        {
            EmotionShower?.Invoke(def.StartEmotion);
            DebugLog.Info("interaction", $"{def.Category}/{def.Id} start emotion={def.StartEmotion}");
        }

        return new InteractionResult { Ok = true, DurationSec = def.DurationSec };
    }

    public InteractionResult Cancel()
    {
        var def = _active;
        if (def == null) return InteractionResult.Fail("没有进行中的交互");
        if (!def.Interruptible)
        {
            var remain = Math.Max(0, def.DurationSec - (int)(DateTime.Now - _startedAt).TotalSeconds);
            var reason = $"无法中断，还差 {remain} 秒";
            _bubble.Show(reason);
            return new InteractionResult { Reason = reason };
        }

        var ratio = Math.Clamp((DateTime.Now - _startedAt).TotalSeconds / def.DurationSec, 0, 1);
        var settled = ApplyEffects(def.Effects, ratio);
        var penalty = ApplyEffects(def.InterruptPenalty, 1);
        def.OnInterrupt?.Invoke((int)(DateTime.Now - _startedAt).TotalSeconds);
        var interruptSay = def.InterruptSay ?? $"{def.Title}被打断了…";
        _bubble.Show(interruptSay);
        DebugLog.Info("interaction", $"{def.Category}/{def.Id} interrupt text={interruptSay}");
        if (!string.IsNullOrEmpty(def.InterruptEmotion))
        {
            EmotionShower?.Invoke(def.InterruptEmotion);
            DebugLog.Info("interaction", $"{def.Category}/{def.Id} interrupt emotion={def.InterruptEmotion}");
        }
        Interrupted?.Invoke(def.Category, def.Id);
        FinishActive();
        return new InteractionResult
        {
            Ok = true,
            Cancelled = true,
            Ratio = ratio,
            Settled = settled,
            Penalty = penalty
        };
    }

    private void Tick()
    {
        var def = _active;
        if (def == null) return;
        var elapsed = (DateTime.Now - _startedAt).TotalSeconds;
        var progress = Math.Clamp(elapsed / def.DurationSec, 0, 1);
        _progressForm?.SetProgress(progress, def.Interruptible);
        if (elapsed < def.DurationSec) return;

        ApplyEffects(def.Effects, 1);
        def.Run?.Invoke();
        Completed?.Invoke(def.Category, def.Id);
        FinishActive();
        RouteSay(def);
    }

    private void RouteSay(InteractionDef def)
    {
        var endSay = def.ResolveEndSay((int)_stats.Favorability, RouteRandom);
        var handler = LlmSayHandler;
        var ratio = def.LlmRatio ?? LlmRatioProvider?.Invoke() ?? 0;
        var routed = handler != null && ratio > 0 && RouteRandom.NextDouble() < ratio;
        if (!routed)
        {
            DebugLog.Info("interaction", $"{def.Category}/{def.Id} end routed=local text={endSay} emotion={def.EndEmotion}");
            if (!string.IsNullOrEmpty(endSay)) _bubble.Show(endSay);
            if (!string.IsNullOrEmpty(def.EndEmotion)) EmotionShower?.Invoke(def.EndEmotion);
            return;
        }
        DebugLog.Info("interaction", $"{def.Category}/{def.Id} end routed=llm");
        _ = Task.Run(async () =>
        {
            var shown = false;
            try
            {
                shown = await handler!(def);
            }
            catch (Exception ex)
            {
                DebugLog.Error("interaction", $"LLM say 失败: {ex.Message}");
            }
            if (!shown)
            {
                DebugLog.Info("interaction", $"{def.Category}/{def.Id} llm fallback text={endSay} emotion={def.EndEmotion}");
                if (!string.IsNullOrEmpty(endSay)) _bubble.Show(endSay);
                if (!string.IsNullOrEmpty(def.EndEmotion)) EmotionShower?.Invoke(def.EndEmotion);
            }
        });
    }

    private Dictionary<string, int> ApplyEffects(Dictionary<string, int> effects, double ratio)
    {
        var applied = new Dictionary<string, int>();
        foreach (var name in EffectOrder)
        {
            if (!effects.TryGetValue(name, out var delta) || delta == 0) continue;
            var scaled = (int)Math.Floor(delta * ratio);
            if (scaled == 0 && delta != 0 && ratio > 0 && Math.Sign(delta) > 0)
                scaled = 1;
            if (scaled == 0) continue;
            _stats.Apply(name, scaled);
            applied[name] = scaled;
        }
        return applied;
    }

    private string? CheckRequires(InteractionDef def)
    {
        if (def.RequireLevel > 0 && _stats.Level < def.RequireLevel)
            return $"等级不足（需要 Lv.{def.RequireLevel}）";
        if (def.RequireItem != null && _inventory.Count(def.RequireItem) <= 0)
            return $"缺少道具「{_itemTitle(def.RequireItem) ?? def.RequireItem}」";
        if (def.RequireStatus != null &&
            !string.Equals(_animator.CurrentStatus, def.RequireStatus, StringComparison.OrdinalIgnoreCase))
            return $"当前状态不满足（需要 {def.RequireStatus}）";
        if (def.RequireFlag != null && FlagChecker?.Invoke(def.RequireFlag) != true)
            return "条件未满足";
        return null;
    }

    public string? GetBlockReason(InteractionDef def)
    {
        if (_active != null)
            return $"正在{_active.Title}中…";
        return CheckRequires(def);
    }

    public InteractionDef? Find(string category, string id)
    {
        if (!_byCategory.TryGetValue(category, out var list)) return null;
        return list.FirstOrDefault(d => d.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
    }

    public Func<string, bool>? FlagChecker { get; set; }

    private void FinishActive()
    {
        _timer.Stop();
        _active = null;
        _progressForm?.Close();
        // 交互结束后取消 StateMachine 抑制，让状态机立即切回 action/*，而不是停在 interaction/* 图片上
        _stateMachine?.SuppressFor(TimeSpan.Zero);
        _stateMachine?.Evaluate();
    }

    private void PositionProgress()
    {
        if (_progressForm == null) return;
        var anchorRect = _anchor.Bounds;
        var screen = Screen.FromControl(_anchor).WorkingArea;
        var x = Math.Clamp(anchorRect.X + anchorRect.Width / 2 - _progressForm.Width / 2,
            screen.Left, screen.Right - _progressForm.Width);
        // 优先放在宠物下方，空间不足时贴屏幕底（宁叠底部透明区，不回上方）
        var y = anchorRect.Bottom + 8;
        if (y + _progressForm.Height > screen.Bottom)
            y = Math.Max(screen.Top, screen.Bottom - _progressForm.Height);
        _progressForm.Location = new Point(x, y);
    }

    public void Dispose()
    {
        _timer.Dispose();
        _progressForm?.Close();
    }

    private sealed class ProgressForm : Form
    {
        private readonly Ui.Theme _theme;
        private readonly string _title;
        private readonly Func<object> _onClick;
        private double _progress;
        private bool _interruptible = true;

        public ProgressForm(Ui.Theme theme, string title, Func<object> onClick)
        {
            _theme = theme;
            _title = title;
            _onClick = onClick;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            // 置顶走 CreateParams 的 WS_EX_TOPMOST：TopMost 属性 setter 会抢焦点（见 ISSUE.md）
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            Size = new Size(180, 56);
            Click += (_, _) => _onClick();
        }

        public void SetProgress(double progress, bool interruptible)
        {
            _progress = progress;
            _interruptible = interruptible;
            Invalidate();
        }

        protected override bool ShowWithoutActivation => true;

            protected override CreateParams CreateParams
            {
                get
                {
                    var cp = base.CreateParams;
                    cp.ExStyle |= 0x80 | NativeMethods.WS_EX_NOACTIVATE // WS_EX_TOOLWINDOW
                                  | NativeMethods.WS_EX_TOPMOST;
                    return cp;
                }
            }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            var paper = _theme.GetImage("card", "background-image");
            if (paper != null)
                Ui.Gdi.DrawNineSlice(g, paper, new Rectangle(0, 0, Width, Height),
                    _theme.GetInt("card", "slice", 16));
            else
                g.Clear(_theme.GetColor("card", "background-color",
                    Color.FromArgb(0xFF, 0xF6, 0xC9)));

            using var font = _theme.CreateFont(".bar", 9f);
            var textColor = _theme.GetColor("card", "color", Color.FromArgb(0x5A, 0x4A, 0x32));
            using var textBrush = new SolidBrush(textColor);
            using var titleFormat = new StringFormat
            {
                Alignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap
            };
            var hint = _interruptible ? $"{_title}（点击打断）" : _title;
            g.DrawString(hint, font, textBrush, new Rectangle(10, 8, Width - 20, 16), titleFormat);

            var pctWidth = 36;
            var barRect = new Rectangle(12, 32, Width - 24 - pctWidth, 10);
            var barBg = _theme.GetColor(".bar", "bar-background", Color.FromArgb(0xE8, 0xDC, 0xC0));
            var barColor = _theme.GetColor(".bar.energy", "bar-color", Color.FromArgb(0x7B, 0xC4, 0x7F));
            using (var bgPath = Ui.Gdi.Rounded(barRect, 5))
            using (var bgBrush = new SolidBrush(barBg))
                g.FillPath(bgBrush, bgPath);
            var fillW = (int)(barRect.Width * _progress);
            if (fillW > 0)
            {
                var fillRect = barRect with { Width = Math.Max(10, fillW) };
                using var fillPath = Ui.Gdi.Rounded(fillRect, 5);
                using var fillBrush = new SolidBrush(barColor);
                g.FillPath(fillBrush, fillPath);
            }

            var pct = $"{(int)(_progress * 100)}%";
            using var pctFormat = new StringFormat
            {
                Alignment = StringAlignment.Far,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap
            };
            g.DrawString(pct, font, textBrush,
                new Rectangle(barRect.Right + 4, 28, pctWidth - 4, 18), pctFormat);
        }
    }
}
