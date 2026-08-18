namespace desq.Core;

public sealed class BubbleService
{
    private readonly Form _anchor;
    private BubbleForm? _current;

    public BubbleService(Form anchor)
    {
        _anchor = anchor;
    }

    public void Show(string text)
    {
        if (_anchor.InvokeRequired)
        {
            _anchor.Invoke(() => Show(text));
            return;
        }
        _current?.Close();
        _current = new BubbleForm(text);
        var anchorRect = _anchor.Bounds;
        var screen = Screen.FromControl(_anchor).WorkingArea;
        var x = Math.Clamp(anchorRect.X + anchorRect.Width / 2 - _current.Width / 2,
            screen.Left, screen.Right - _current.Width);
        var y = anchorRect.Y - _current.Height - 8;
        if (y < screen.Top) y = anchorRect.Bottom + 8;
        _current.Location = new Point(x, y);
        _current.FormClosed += (_, _) => _current = null;
        _current.Show(_anchor);
    }

    private sealed class BubbleForm : Form
    {
        private readonly System.Windows.Forms.Timer _hideTimer;

        public BubbleForm(string text)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Color.White;
            Opacity = 0.95;
            StartPosition = FormStartPosition.Manual;
            Padding = new Padding(10, 6, 10, 6);
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            var label = new Label
            {
                Text = text,
                AutoSize = true,
                MaximumSize = new Size(260, 0),
                Font = new Font("Microsoft YaHei UI", 9f),
                ForeColor = Color.FromArgb(40, 40, 40)
            };
            Controls.Add(label);
            Click += (_, _) => Close();
            label.Click += (_, _) => Close();

            var seconds = Math.Clamp(text.Length / 5, 3, 12);
            _hideTimer = new System.Windows.Forms.Timer { Interval = seconds * 1000 };
            _hideTimer.Tick += (_, _) => Close();
            _hideTimer.Start();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var pen = new Pen(Color.FromArgb(180, 180, 180));
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _hideTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
