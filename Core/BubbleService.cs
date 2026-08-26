namespace desq.Core;

public sealed class BubbleService
{
    private readonly Form _anchor;
    private BubbleForm? _current;

    /// <summary>Bubble duration: clamp(chars/5 × Scale, Min, Max) seconds, injected from config</summary>
    public double DurationScale { get; set; } = 1.0;
    public int DurationMinSec { get; set; } = 3;
    public int DurationMaxSec { get; set; } = 12;
    /// <summary>Max characters of bubble text; longer text is truncated automatically and logged</summary>
    public int MaxTextChars { get; set; } = 200;

    public BubbleService(Form anchor)
    {
        _anchor = anchor;
        _anchor.Move += (_, _) => Reposition();
    }

    public Rectangle? CurrentBounds => _current?.Bounds;

    public void Show(string text, int? durationSec = null)
    {
        if (_anchor.InvokeRequired)
        {
            _anchor.Invoke(() => Show(text, durationSec));
            return;
        }
        var displayText = text;
        if (displayText.Length > MaxTextChars)
        {
            displayText = displayText[..(MaxTextChars - 1)] + "…";
            DebugLog.Warn("bubble", I18n.T("log.bubble.truncated", MaxTextChars, displayText[..Math.Min(displayText.Length, 30)]));
        }
        _current?.Close();
        var seconds = durationSec.HasValue
            ? Math.Max(1, durationSec.Value)
            : (int)Math.Clamp(displayText.Length / 5.0 * DurationScale,
                DurationMinSec, DurationMaxSec);
        _current = new BubbleForm(displayText, seconds);
        Reposition();
        _current.FormClosed += (_, _) => _current = null;
        _current.Show();
    }

    private void Reposition()
    {
        if (_current == null) return;
        var anchorRect = _anchor.Bounds;
        var screen = Screen.FromControl(_anchor).WorkingArea;
        var x = Math.Clamp(anchorRect.X + anchorRect.Width / 2 - _current.Width / 2,
            screen.Left, screen.Right - _current.Width);
        var y = anchorRect.Y - _current.Height - 8;
        if (y < screen.Top) y = anchorRect.Bottom + 8;
        _current.Location = new Point(x, y);
    }

    private sealed class BubbleForm : Form
    {
        private const int MaxTextWidth = 260;
        private static readonly Padding ContentPadding = new(14, 10, 14, 10);

        private readonly System.Windows.Forms.Timer _hideTimer;
        private readonly string _text;
        private readonly Font _font;

        public BubbleForm(string text, int durationSec)
        {
            _text = text;
            _font = new Font("Microsoft YaHei UI", 9f);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            // topmost goes through CreateParams' WS_EX_TOPMOST: the TopMost property setter steals focus (see ISSUE.md)
            BackColor = Color.White;
            Opacity = 0.95;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;

            var textSize = TextRenderer.MeasureText(text, _font,
                new Size(MaxTextWidth, 0), TextFormatFlags.WordBreak);
            Size = new Size(
                textSize.Width + ContentPadding.Left + ContentPadding.Right + 2,
                textSize.Height + ContentPadding.Top + ContentPadding.Bottom + 2);

            Click += (_, _) => Close();

            _hideTimer = new System.Windows.Forms.Timer { Interval = durationSec * 1000 };
            _hideTimer.Tick += (_, _) => Close();
            _hideTimer.Start();
        }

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

        protected override bool ShowWithoutActivation => true;

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Ui.Gdi.Rounded(rect, 8))
            using (var bgBrush = new SolidBrush(BackColor))
            {
                g.FillPath(bgBrush, path);
                using var pen = new Pen(Color.FromArgb(180, 180, 180));
                g.DrawPath(pen, path);
            }
            TextRenderer.DrawText(g, _text, _font,
                new Rectangle(ContentPadding.Left + 1, ContentPadding.Top + 1,
                    Width - ContentPadding.Left - ContentPadding.Right - 2,
                    Height - ContentPadding.Top - ContentPadding.Bottom - 2),
                Color.FromArgb(40, 40, 40),
                TextFormatFlags.WordBreak | TextFormatFlags.Left | TextFormatFlags.Top);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _hideTimer.Dispose();
                _font.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
