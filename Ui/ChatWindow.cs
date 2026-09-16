using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using desq.Core;
using desq.Llm;

namespace desq.Ui;

/// <summary>
/// Chat window: ChatLogWindow's dialogue-log view + bottom input area (multiline TextBox + custom-drawn send button).
/// Send key behavior is decided by config chat_send_shortcut (enter: Enter sends / Ctrl+Enter inserts newline; ctrl_enter is the reverse).
/// During an LLM request a "thinking..." animated placeholder bubble is shown (left bubble, not persisted); failures show a temporary error bubble.
/// The window is drag-resizable in eight directions (WM_NCHITTEST), minimum 360x480; styling uses the chat.* selectors in theme.css.
/// </summary>
public sealed class ChatWindow : ChatLogWindow
{
    private const int WmNcHitTest = 0x84;
    private const int WmGetMinMaxInfo = 0x24;
    private const int WsExComposited = 0x02000000;
    private const int EdgeSize = 8;
    private const int HtClient = 1;
    private const int HtLeft = 10, HtRight = 11, HtTop = 12, HtTopLeft = 13, HtTopRight = 14,
        HtBottomLeft = 16, HtBottom = 15, HtBottomRight = 17;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize;
    }

    private readonly Core.AppHost _host;
    private readonly LlmConfig _config;
    private readonly TextBox _input;
    private readonly System.Windows.Forms.Timer _dotsTimer;
    private readonly Msg _thinkingMsg = new() { Role = "assistant", Content = I18n.T("chat.thinking") };
    private readonly Msg _failedMsg = new() { Role = "assistant", Content = I18n.T("chat.failed") };
    private bool _thinking;
    private bool _failedShown;
    private int _dots;
    private bool _hoverSend;

    // Input area layout metrics (parsed from the theme at construction; rectangles computed dynamically from the current Size)
    private readonly int _inputMarginX, _inputHeight, _inputMarginBottom;
    private readonly int _inputPadX, _inputPadY, _inputRadius, _inputSendGap;
    private readonly Color _inputBg, _inputBorder;
    private readonly int _sendW, _sendH, _sendRadius;
    private readonly Color _sendBg, _sendHover, _sendDisabled, _sendFg;
    private readonly int _hintHeight, _hintGap;
    private readonly Color _hintColor;
    private readonly Font _fontInput, _fontSend, _fontHint;

    public ChatWindow(Core.AppHost host, Persistence persistence, ThemeManager themes, LlmConfig config,
        Point? startLocation = null, Size? startSize = null)
        : base(DialogueSource(persistence) with
        {
            Title = I18n.T("chat.title"),
            EmptyHint = I18n.T("chat.empty_hint")
        }, themes, config.UiTheme, "chat", startLocation, startSize)
    {
        _host = host;
        _config = config;
        var t = ThemeRef;

        _inputMarginX = t.GetInt(".chat.input", "x", 16);
        _inputHeight = t.GetInt(".chat.input", "height", 56);
        _inputMarginBottom = t.GetInt(".chat.input", "margin-bottom", 12);
        _inputPadX = t.GetInt(".chat.input", "pad-x", 12);
        _inputPadY = t.GetInt(".chat.input", "pad-y", 8);
        _inputRadius = t.GetInt(".chat.input", "corner-radius", 12);
        _inputSendGap = t.GetInt(".chat.input", "send-gap", 12);
        _inputBg = t.GetColor(".chat.input", "background-color", Color.FromArgb(0xFF, 0xF8, 0xEC));
        _inputBorder = t.GetColor(".chat.input", "border-color", Color.FromArgb(0xE0, 0xCF, 0xA8));

        _sendW = t.GetInt(".chat.send", "width", 76);
        _sendH = t.GetInt(".chat.send", "height", 40);
        _sendRadius = t.GetInt(".chat.send", "corner-radius", 12);
        _sendBg = t.GetColor(".chat.send", "background-color", Color.FromArgb(0xF4, 0xA2, 0x59));
        _sendHover = t.GetColor(".chat.send", "hover-color", Color.FromArgb(0xE0, 0x8B, 0x3C));
        _sendDisabled = t.GetColor(".chat.send", "disabled-color", Color.FromArgb(0xD8, 0xC8, 0xA8));
        _sendFg = t.GetColor(".chat.send", "color", Color.White);

        _hintHeight = t.GetInt(".chat.input", "hint-height", 16);
        _hintGap = t.GetInt(".chat.input", "hint-gap", 4);
        _hintColor = t.GetColor(".chat.hint", "color", Color.FromArgb(0xB0, 0x89, 0x68));

        _fontInput = t.CreateFont(".chat.input", 12f);
        _fontSend = t.CreateFont(".chat.send", 13f);
        _fontHint = t.CreateFont(".chat.hint", 9f);

        _input = new TextBox
        {
            Multiline = true,
            WordWrap = true,
            ScrollBars = ScrollBars.Vertical,
            AcceptsReturn = true,
            BorderStyle = BorderStyle.None,
            BackColor = _inputBg,
            ForeColor = t.GetColor(".chat.input", "color", Color.FromArgb(0x5A, 0x4A, 0x32)),
            Font = _fontInput
        };
        _input.KeyDown += OnInputKeyDown;
        Controls.Add(_input);
        LayoutInput();

        _dotsTimer = new System.Windows.Forms.Timer { Interval = 400 };
        _dotsTimer.Tick += (_, _) =>
        {
            _dots = (_dots + 1) % 4;
            _thinkingMsg.Content = I18n.T("chat.thinking") + new string('.', _dots);
            Invalidate(); // only the text width changes; bubble height is unchanged, so no relayout is needed
        };

        _host.ChatThinkingChanged += OnThinkingChanged;
        _host.ChatFailed += OnChatFailed;
    }

    // ===== Input area layout (stretches with the window size, anchored to the bottom) =====

    private Rectangle InputRect => new(
        _inputMarginX,
        Height - _inputMarginBottom - _hintHeight - _hintGap - _inputHeight,
        Width - _inputMarginX * 2 - _inputSendGap - _sendW,
        _inputHeight);

    private Rectangle SendRect => new(
        Width - _inputMarginX - _sendW,
        InputRect.Y + (_inputHeight - _sendH) / 2,
        _sendW, _sendH);

    private Rectangle HintRect => new(
        _inputMarginX,
        InputRect.Bottom + _hintGap,
        Width - _inputMarginX * 2,
        _hintHeight);

    private void LayoutInput()
    {
        if (_input == null) return; // OnResize during base-class construction runs before this assignment
        var r = InputRect;
        _input.Bounds = new Rectangle(r.X + _inputPadX, r.Y + _inputPadY,
            r.Width - _inputPadX * 2, r.Height - _inputPadY * 2);
    }

    // ===== Public state/operations (for the debug API) =====

    public bool IsThinking => _thinking;
    public string InputText => _input?.Text ?? "";

    public void SetInput(string text)
    {
        _input.Text = text;
        _input.SelectionStart = text.Length;
    }

    /// <summary>Send the input box content (ignored when empty or while a chat is in progress); mode is only dry/real</summary>
    public async Task<bool> SendAsync(string mode = "real")
    {
        if (_thinking || _host.ChatBusy) return false;
        var text = _input.Text.Trim();
        if (text.Length == 0) return false;
        _input.Clear();
        return await _host.SubmitChatAsync(text, mode);
    }

    // ===== Thinking placeholder / failure hint =====

    protected override IEnumerable<Msg> ExtraTailMsgs
    {
        get
        {
            if (_thinking) yield return _thinkingMsg;
            else if (_failedShown) yield return _failedMsg;
        }
    }

    private void OnThinkingChanged(bool thinking)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            BeginInvoke(() => OnThinkingChanged(thinking));
            return;
        }
        _thinking = thinking;
        if (thinking)
        {
            _failedShown = false;
            _dots = 0;
            _thinkingMsg.Content = I18n.T("chat.thinking");
            _dotsTimer.Start();
            StickToBottom(); // force sticking to the bottom: both the user's new message and the placeholder bubble scroll into view
        }
        else
        {
            _dotsTimer.Stop();
            Relayout();
        }
        Invalidate();
    }

    private void OnChatFailed()
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            BeginInvoke(OnChatFailed);
            return;
        }
        _failedShown = true;
        StickToBottom();
    }

    protected override void OnAfterLogAppended()
    {
        // Clear the failure hint when a new message arrives
        if (!_failedShown) return;
        _failedShown = false;
        Relayout();
        Invalidate();
    }

    // ===== Interaction =====

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode != Keys.Enter) return;
        var sendOnEnter = _config.ChatSendShortcut != "ctrl_enter";
        var send = sendOnEnter ? !e.Control : e.Control;
        if (!send) return; // the other key combination is left to AcceptsReturn for newline insertion
        e.SuppressKeyPress = true;
        _ = SendAsync();
    }

    protected override bool TryHandleMouseDown(Point p) => SendRect.Contains(p);

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && SendRect.Contains(e.Location) &&
            !_thinking && !_host.ChatBusy)
            _ = SendAsync();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hover = SendRect.Contains(e.Location);
        if (hover != _hoverSend)
        {
            _hoverSend = hover;
            Invalidate();
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutInput(); // the TextBox must follow every tick: the custom-drawn input area in OnPaint is computed in real time from the current size
    }

    // Unified composited double buffering for parent and child controls: the native TextBox paints directly
    // to the screen during the resize sizing loop, and the timing gap with the parent window's double-buffered frames causes white flicker in the input area
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WsExComposited;
            return cp;
        }
    }

    // ===== Eight-direction resizing (borderless window handed to native Windows handling via WM_NCHITTEST) =====

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmNcHitTest)
        {
            base.WndProc(ref m);
            if (m.Result == (IntPtr)HtClient)
            {
                var sp = new Point((short)(m.LParam.ToInt64() & 0xFFFF),
                    (short)(m.LParam.ToInt64() >> 16));
                var ht = HitTestEdges(PointToClient(sp));
                if (ht != HtClient) m.Result = (IntPtr)ht;
            }
            return;
        }
        if (m.Msg == WmGetMinMaxInfo)
        {
            var info = Marshal.PtrToStructure<MINMAXINFO>(m.LParam);
            info.MinTrackSize = new POINT { X = 360, Y = 480 };
            Marshal.StructureToPtr(info, m.LParam, false);
        }
        base.WndProc(ref m);
    }

    private int HitTestEdges(Point p)
    {
        if (p.X < 0 || p.Y < 0 || p.X >= Width || p.Y >= Height) return HtClient;
        var l = p.X < EdgeSize;
        var r = p.X >= Width - EdgeSize;
        var t = p.Y < EdgeSize;
        var b = p.Y >= Height - EdgeSize;
        if (t && l) return HtTopLeft;
        if (t && r) return HtTopRight;
        if (b && l) return HtBottomLeft;
        if (b && r) return HtBottomRight;
        if (l) return HtLeft;
        if (r) return HtRight;
        if (t) return HtTop;
        if (b) return HtBottom;
        return HtClient;
    }

    // ===== Painting =====

    private string HintText => _config.ChatSendShortcut == "ctrl_enter"
        ? I18n.T("chat.hint_ctrl_enter")
        : I18n.T("chat.hint_enter");

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;

        using (var path = Gdi.Rounded(InputRect, _inputRadius))
        {
            using var brush = new SolidBrush(_inputBg);
            using var pen = new Pen(_inputBorder, 1);
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }

        var busy = _thinking || _host.ChatBusy;
        using (var path = Gdi.Rounded(SendRect, _sendRadius))
        using (var brush = new SolidBrush(busy ? _sendDisabled : _hoverSend ? _sendHover : _sendBg))
            g.FillPath(brush, path);
        using (var fg = new SolidBrush(_sendFg))
        using (var fmt = new StringFormat
            { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(I18n.T("chat.send"), _fontSend, fg, SendRect, fmt);

        using (var brush = new SolidBrush(_hintColor))
        using (var fmt = new StringFormat
            { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
            g.DrawString(HintText, _fontHint, brush, HintRect, fmt);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _host.ChatThinkingChanged -= OnThinkingChanged;
        _host.ChatFailed -= OnChatFailed;
        _dotsTimer.Dispose();
        _fontInput.Dispose();
        _fontSend.Dispose();
        _fontHint.Dispose();
        base.OnFormClosed(e);
    }
}
