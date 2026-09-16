using System.Drawing.Imaging;
using desq.Core;

namespace desq.Ui;

public sealed class StatusCardService : IDisposable
{
    private readonly Form _anchor;
    private readonly Core.Stats _stats;
    private readonly ThemeManager _themes;
    private readonly IStatusCardRenderer _renderer;
    private Theme _theme;
    private StatusCardForm? _form;

    public StatusCardService(Form anchor, Core.Stats stats, ThemeManager themes, string themeName)
    {
        _anchor = anchor;
        _stats = stats;
        _themes = themes;
        _renderer = new StickyNoteRenderer();
        _theme = themes.Load(themeName);
        anchor.Move += (_, _) => Reposition();
    }

    public string ThemeName => _theme.Name;
    internal Theme CurrentTheme => _theme;
    public IReadOnlyList<string> AvailableThemes => _themes.AvailableThemes;
    public bool Visible => _form != null;
    public Rectangle? CardBounds => _form?.Bounds;

    public StatusCardData CurrentData() =>
        new(_stats.Level, (int)_stats.Energy, (int)_stats.Hunger, (int)_stats.Thirst,
            (int)_stats.Mood, (int)_stats.Favorability,
            _stats.Exp, _stats.ExpToNext, _stats.Money);

    public void SetTheme(string name)
    {
        var old = _theme;
        _theme = _themes.Load(name);
        old.Dispose();
        if (_form != null)
        {
            _form.Size = MeasureCard();
            _form.RefreshCard();
        }
    }

    public void Show()
    {
        if (_anchor.InvokeRequired)
        {
            _anchor.Invoke(Show);
            return;
        }
        if (_form != null)
        {
            _form.UpdateData(CurrentData());
            Reposition();
            return;
        }
        _form = new StatusCardForm(this);
        Reposition();
        _stats.Changed += OnStatsChanged;
        _form.FormClosed += (_, _) =>
        {
            _stats.Changed -= OnStatsChanged;
            _form = null;
        };
        _form.Show(_anchor);
    }

    private void Reposition()
    {
        if (_form == null) return;
        var anchorRect = _anchor.Bounds;
        var screen = Screen.FromControl(_anchor).WorkingArea;
        var x = Math.Clamp(anchorRect.X + anchorRect.Width / 2 - _form.Width / 2,
            screen.Left, screen.Right - _form.Width);
        var y = anchorRect.Y - _form.Height - 8;
        if (y < screen.Top) y = anchorRect.Bottom + 8;
        _form.Location = new Point(x, y);
    }

    public void Hide()
    {
        if (_anchor.InvokeRequired)
        {
            _anchor.Invoke(Hide);
            return;
        }
        _form?.Close();
    }

    public byte[] RenderSnapshotPng()
    {
        var size = _renderer.Measure(_theme);
        using var bmp = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
            _renderer.Render(g, _theme, CurrentData());
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }

    private void OnStatsChanged() => _form?.UpdateData(CurrentData());

    internal void RenderCard(Graphics g, StatusCardData data) => _renderer.Render(g, _theme, data);

    internal Size MeasureCard() => _renderer.Measure(_theme);

    public void Dispose()
    {
        _form?.Close();
        _theme.Dispose();
    }

    private sealed class StatusCardForm : Form
    {
        private readonly StatusCardService _owner;
        private StatusCardData _data;

        public StatusCardForm(StatusCardService owner)
        {
            _owner = owner;
            _data = owner.CurrentData();
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            // Top-most via WS_EX_TOPMOST in CreateParams: the TopMost property setter steals focus (see ISSUE.md)
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            Size = owner.MeasureCard();
        }

        public void UpdateData(StatusCardData data)
        {
            _data = data;
            RefreshCard();
        }

        public void RefreshCard() => Invalidate();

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
            _owner.RenderCard(e.Graphics, _data);
        }
    }
}
