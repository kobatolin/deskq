using System.Text.RegularExpressions;

namespace desq.Core;

/// <summary>
/// Mood icon service: scans expression/*.png under the pack root (seq_name.png, sequence number optional);
/// icons are drawn at their native 128×128 size (no bubble shell), anchored to the pet's top-right corner and following it.
/// The listing prefers the key→desc entries registered by the Lua avatar_rule.lua; falls back to file scanning when none are registered.
/// </summary>
public sealed class ExpressionService : IDisposable
{
    private static readonly Regex IconNameRegex =
        new(@"^(?:(?<seq>\d+)_)?(?<key>.+?)\.png$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private const int FallbackDurationSec = 3;

    private readonly Form _anchor;
    private readonly string _expressionDir;
    private readonly Dictionary<string, string> _iconPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Bitmap> _iconCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Default display seconds (injected from config expression_duration_sec; an explicit argument at the call site takes precedence)</summary>
    public int DefaultDurationSec { get; set; } = FallbackDurationSec;

    /// <summary>Listing registered by Lua avatar_rule.lua (key→desc); when empty, falls back to file scanning</summary>
    public IReadOnlyDictionary<string, string> Registered { get; set; } =
        new Dictionary<string, string>();

    /// <summary>Current animation status provider (used to look up per-action offsets), wired by PetWindow</summary>
    public Func<string?>? StatusProvider { get; set; }

    /// <summary>Per-action offset table (pet.register_expression_offset), wired by PetWindow</summary>
    public IReadOnlyDictionary<string, (int Dx, int Dy)>? Offsets { get; set; }

    public string? Current { get; private set; }

    public Rectangle? CurrentBounds => _currentForm?.Bounds;

    private IconForm? _currentForm;

    public ExpressionService(Form anchor, string packRoot)
    {
        _anchor = anchor;
        _expressionDir = Path.Combine(packRoot, "expression");
        ScanIcons();
        anchor.Move += (_, _) => Reposition();
        anchor.VisibleChanged += (_, _) =>
        {
            if (!anchor.Visible) _currentForm?.Hide();
            else if (_currentForm != null) _currentForm.Show(_anchor);
        };
    }

    /// <summary>Available expression listing: key→desc (desc may be an empty string)</summary>
    public IReadOnlyDictionary<string, string> Available =>
        Registered.Count > 0 ? Registered : Scanned();

    public bool HasIcon(string key) => _iconPaths.ContainsKey(key);

    public void Show(string key, int? durationSec = null)
    {
        var effective = durationSec ?? DefaultDurationSec;
        if (_anchor.InvokeRequired)
        {
            _anchor.BeginInvoke(() => Show(key, effective));
            return;
        }
        key = key.ToLowerInvariant();
        var available = Available;
        if (!available.ContainsKey(key))
        {
            DebugLog.Warn("expression", I18n.T("log.expression.unknown", key));
            return;
        }
        if (!_iconPaths.TryGetValue(key, out var path))
        {
            DebugLog.Warn("expression", I18n.T("log.expression.no_icon", key));
            return;
        }

        Current = key;
        _currentForm?.Close();
        _currentForm = new IconForm(GetIcon(path),
            Math.Max(1, effective), () => _currentForm = null);
        Reposition();
        _currentForm.Show(_anchor);
    }

    private void Reposition()
    {
        if (_currentForm == null) return;
        var dx = 0;
        var dy = 0;
        var status = StatusProvider?.Invoke();
        if (status != null && Offsets != null &&
            Offsets.TryGetValue(status, out var offset))
        {
            dx = offset.Dx;
            dy = offset.Dy;
        }
        var screen = Screen.FromControl(_anchor).WorkingArea;
        var x = _anchor.Right + 8 + dx;
        var y = _anchor.Top - 20 + dy;
        if (x + _currentForm.Width > screen.Right)
            x = _anchor.Left - 8 - _currentForm.Width;
        x = Math.Clamp(x, screen.Left, screen.Right - _currentForm.Width);
        y = Math.Clamp(y, screen.Top, screen.Bottom - _currentForm.Height);
        _currentForm.Location = new Point(x, y);
    }

    /// <summary>Reposition with the new offset after an action switch (triggered by Animator.StatusChanged)</summary>
    public void RefreshPosition()
    {
        if (_anchor.InvokeRequired)
        {
            _anchor.BeginInvoke(Reposition);
            return;
        }
        Reposition();
    }

    private Bitmap GetIcon(string path)
    {
        if (_iconCache.TryGetValue(path, out var cached)) return cached;
        using var src = Image.FromFile(path);
        var bmp = new Bitmap(src.Width, src.Height,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
            g.DrawImage(src, 0, 0, bmp.Width, bmp.Height);
        _iconCache[path] = bmp;
        return bmp;
    }

    private void ScanIcons()
    {
        _iconPaths.Clear();
        if (!Directory.Exists(_expressionDir)) return;
        foreach (var file in Directory.GetFiles(_expressionDir, "*.png"))
        {
            var match = IconNameRegex.Match(Path.GetFileName(file));
            if (!match.Success) continue;
            var key = match.Groups["key"].Value.ToLowerInvariant();
            _iconPaths[key] = file;
        }
    }

    private IReadOnlyDictionary<string, string> Scanned()
    {
        var result = new Dictionary<string, string>();
        foreach (var file in Directory.Exists(_expressionDir)
                     ? Directory.GetFiles(_expressionDir, "*.png")
                     : Array.Empty<string>())
        {
            var match = IconNameRegex.Match(Path.GetFileName(file));
            if (!match.Success) continue;
            result[match.Groups["key"].Value.ToLowerInvariant()] = "";
        }
        return result;
    }

    public void Dispose()
    {
        _currentForm?.Close();
        foreach (var bmp in _iconCache.Values) bmp.Dispose();
        _iconCache.Clear();
    }

    private sealed class IconForm : Form
    {
        private readonly System.Windows.Forms.Timer _hideTimer;
        private readonly Bitmap _icon;
        private readonly Action _onClosed;

        public IconForm(Bitmap icon, int durationSec, Action onClosed)
        {
            _icon = icon;
            _onClosed = onClosed;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            // Topmost via CreateParams WS_EX_TOPMOST: the TopMost property setter steals focus (see ISSUE.md)
            StartPosition = FormStartPosition.Manual;
            Size = icon.Size;
            Click += (_, _) => Close();
            FormClosed += (_, _) => _onClosed();

            _hideTimer = new System.Windows.Forms.Timer
            {
                Interval = durationSec * 1000
            };
            _hideTimer.Tick += (_, _) => Close();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TOOLWINDOW
                              | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation => true;

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            NativeMethods.SetLayeredBitmap(Handle, _icon);
            _hideTimer.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _hideTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
