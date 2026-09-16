using System.Drawing.Drawing2D;
using System.Reflection;
using desq.Core;

namespace desq.Ui;

/// <summary>
/// Log viewer window: vertical chat-bubble style (user on the right / everything else on the left), auto-pagination on scroll + live refresh + empty state.
/// Data source is injected via LogSource: dialogue log (dialogue_log) and push log (push_log) share this implementation.
/// Data is rendered in full (logs are not affected by the bubble max_bubble_chars display limit; storage hard cap is Persistence.DialogueMaxChars=65535).
/// Styling uses the &lt;prefix&gt;.* selectors in theme.css (default chatlog; ChatWindow passes chat).
/// Layout is computed dynamically from the current Size: absolute values for title/close/list in the theme are interpreted as "margins at the reference size",
/// which derived classes (ChatWindow) use to support drag-resizing; this class behaves unchanged at the default fixed size.
/// The bubble max-width follows the same margin convention: at the reference list width the bubble is bubble.max-width wide,
/// and every pixel the window grows widens the bubble by one pixel (re-layout on width change only).
/// Each persisted message carries a small always-visible copy button under the bubble's inner corner (custom-drawn glyph, no image asset);
/// pseudo messages (thinking/failed placeholders, Id == 0) do not get one.
/// The window is a regular taskbar window (ShowInTaskbar, embedded app icon, NOT TopMost) with a custom-drawn minimize button
/// left of the close button; the caller passes the persisted last-close position via startLocation (null = centered on the primary screen)
/// and the persisted size via startSize (null = theme default; clamped to >= 360x480).
/// The custom scrollbar is draggable (thumb drag + track page jump), and an icon-only "back to bottom" button
/// sits directly under the track. A width change preserves the scroll position relatively (bottom-stick stays stuck).
/// </summary>
public class ChatLogWindow : Form
{
    private const int PageSize = 50;

    /// <summary>Log data source configuration</summary>
    public sealed record LogSource(
        string Title,
        string EmptyHint,
        Func<int, long?, List<Dictionary<string, object>>> Fetch,
        Func<Dictionary<string, object>, (long id, string ts, string role, string content, string tag)> Map,
        Action<Action> Subscribe,
        Action<Action> Unsubscribe);

    /// <summary>Dialogue log data source (user bubbles on the right / assistant bubbles on the left)</summary>
    public static LogSource DialogueSource(Persistence p) => new(
        I18n.T("chatlog.title_dialogue"),
        I18n.T("chatlog.empty_dialogue"),
        p.ReadDialogue,
        row => ((long)row["id"], (string)row["ts"], (string)row["role"], (string)row["content"], ""),
        h => p.DialogueAppended += h,
        h => p.DialogueAppended -= h);

    /// <summary>Push log data source (hermes pushes, all left bubbles, emotion/TTS markers appended after the timestamp)</summary>
    public static LogSource PushLogSource(Persistence p) => new(
        I18n.T("chatlog.title_push"),
        I18n.T("chatlog.empty_push"),
        p.ReadPushLog,
        row =>
        {
            var tag = string.Join(" · ", new[]
                {
                    (string)row["emotion"],
                    (bool)row["tts"] ? "TTS" : ""
                }.Where(s => s.Length > 0));
            return ((long)row["id"], (string)row["ts"], "assistant", (string)row["text"], tag);
        },
        h => p.PushLogAppended += h,
        h => p.PushLogAppended -= h);

    protected sealed class Msg
    {
        public long Id;
        public string Ts = "";
        public string Role = "";
        public string Content = "";
        public string Tag = "";
        public int BubbleHeight = -1; // layout cache (-1 = not measured)
        public int BlockHeight = -1;
    }

    private readonly LogSource _source;
    private readonly Theme _theme;
    private readonly List<Msg> _msgs = new(); // ascending by id
    private bool _hasOlder;
    private int _scroll;
    private int _contentHeight = -1;
    private bool _pendingStickBottom;
    private (int scroll, int contentHeight)? _pendingAdjust;

    private bool _dragging;
    private Point _dragOffset;
    private bool _hoverClose;

    // Layout (metrics parsed from the theme at construction; rectangles computed dynamically from the current Size)
    private readonly int _corner, _borderWidth;
    private readonly Color _bg, _borderColor, _textColor;
    private readonly int _titleHeight;
    private readonly int _closeSize, _closeY, _closeMarginRight;
    private readonly int _listX, _listY, _listMarginRight, _listMarginBottom;
    private readonly Color _titleColor, _closeColor, _closeHover;
    private readonly int _listSpacing;
    private readonly int _bubbleMaxW, _bubblePadX, _bubblePadY, _bubbleRadius;
    private int _bubbleSideGap; // reference-list-width minus bubble max-width: the side gap preserved while resizing
    private readonly Color _assistBg, _assistBorder, _assistFg;
    private readonly Color _userBg, _userBorder, _userFg;
    private readonly int _tsHeight;
    private readonly Color _tsColor, _emptyColor;
    private readonly int _scrollWidth, _scrollMarginRight;
    private readonly Color _scrollColor, _scrollThumb;
    private readonly Font _fontTitle, _fontMsg, _fontTs, _fontEmpty;

    // Copy button (always visible under the bubble's inner corner; icon only, no i18n text)
    private readonly int _copySize, _copyGap;
    private readonly Color _copyColor, _copyHover;
    private readonly List<(Msg Msg, Rectangle Rect)> _copyHit = new(); // rebuilt every paint, visible messages only
    private Msg? _hoverCopy;
    private Msg? _copiedFlash;
    private DateTime _copiedFlashUntil;
    private readonly System.Windows.Forms.Timer _copyFlashTimer;
    private int _lastListWidth = -1; // width-change detector: re-measure only when the wrap width actually changes

    // Chrome: custom-drawn minimize button left of the close button (taskbar window, no TopMost)
    private readonly int _minSize, _minGap;
    private readonly Color _minColor, _minHover;
    private bool _hoverMin;
    private readonly Icon _formIcon;

    // Scrollbar dragging + "back to bottom" button pinned directly under the scroll track
    private bool _scrollDragging;
    private int _scrollGrabOffset;
    private bool _hoverToBottom;
    private readonly int _toBottomSize, _toBottomGap;
    private readonly Color _toBottomColor, _toBottomHoverColor;

    // Applied after the post-resize re-measure in OnPaint: re-wrapping invalidates absolute scroll pixels,
    // so a width change records the relative position (or bottom-stick) and restores it approximately
    private (double ratio, bool stickBottom)? _pendingResize;

    public ChatLogWindow(LogSource source, ThemeManager themes, string themeName, string prefix = "chatlog",
        Point? startLocation = null, Size? startSize = null)
    {
        _source = source;
        _theme = themes.Load(themeName);
        var t = _theme;

        var winW = t.GetInt(prefix, "width", 480);
        var winH = t.GetInt(prefix, "height", 640);
        _corner = t.GetInt(prefix, "corner-radius", 24);
        _borderWidth = t.GetInt(prefix, "border-width", 4);
        _bg = t.GetColor(prefix, "background-color", Color.FromArgb(0xFB, 0xF3, 0xE4));
        _borderColor = t.GetColor(prefix, "border-color", Color.FromArgb(0x8B, 0x6B, 0x3D));
        _textColor = t.GetColor(prefix, "color", Color.FromArgb(0x5A, 0x4A, 0x32));

        _titleHeight = t.GetInt($".{prefix}.title", "height", 56);
        _titleColor = t.GetColor($".{prefix}.title", "color", Color.FromArgb(0x7A, 0x5C, 0x2E));

        _closeSize = t.GetInt($".{prefix}.close", "size", 28);
        var closeX = t.GetInt($".{prefix}.close", "x", 432);
        _closeY = t.GetInt($".{prefix}.close", "y", 14);
        _closeMarginRight = winW - closeX - _closeSize;
        _closeColor = t.GetColor($".{prefix}.close", "color", Color.FromArgb(0xB0, 0x89, 0x68));
        _closeHover = t.GetColor($".{prefix}.close", "hover-color", Color.FromArgb(0xE7, 0x6F, 0x51));

        _minSize = t.GetInt($".{prefix}.min", "size", _closeSize);
        _minGap = t.GetInt($".{prefix}.min", "gap", 8);
        _minColor = t.GetColor($".{prefix}.min", "color", _closeColor);
        _minHover = t.GetColor($".{prefix}.min", "hover-color", _closeHover);

        _listX = t.GetInt($".{prefix}.list", "x", 16);
        _listY = t.GetInt($".{prefix}.list", "y", 64);
        var listW = t.GetInt($".{prefix}.list", "width", 448);
        var listH = t.GetInt($".{prefix}.list", "height", 560);
        _listMarginRight = winW - _listX - listW;
        _listMarginBottom = winH - _listY - listH;
        _listSpacing = t.GetInt($".{prefix}.list", "spacing", 10);

        _bubbleMaxW = t.GetInt($".{prefix}.bubble", "max-width", 320);
        _bubbleSideGap = Math.Max(0, listW - _bubbleMaxW); // side gap kept constant while the window resizes
        _bubblePadX = t.GetInt($".{prefix}.bubble", "pad-x", 12);
        _bubblePadY = t.GetInt($".{prefix}.bubble", "pad-y", 10);
        _bubbleRadius = t.GetInt($".{prefix}.bubble", "corner-radius", 14);
        _assistBg = t.GetColor($".{prefix}.bubble.assistant", "background-color", Color.FromArgb(0xFF, 0xF8, 0xEC));
        _assistBorder = t.GetColor($".{prefix}.bubble.assistant", "border-color", Color.FromArgb(0xE0, 0xCF, 0xA8));
        _assistFg = t.GetColor($".{prefix}.bubble.assistant", "color", Color.FromArgb(0x5A, 0x4A, 0x32));
        _userBg = t.GetColor($".{prefix}.bubble.user", "background-color", Color.FromArgb(0xF4, 0xA2, 0x59));
        _userBorder = t.GetColor($".{prefix}.bubble.user", "border-color", Color.FromArgb(0xE0, 0x8B, 0x3C));
        _userFg = t.GetColor($".{prefix}.bubble.user", "color", Color.White);

        _copySize = t.GetInt($".{prefix}.bubble.copy", "size", 14);
        _copyGap = t.GetInt($".{prefix}.bubble.copy", "gap-top", 2);
        _copyColor = t.GetColor($".{prefix}.bubble.copy", "color", Color.FromArgb(0xB0, 0x89, 0x68));
        _copyHover = t.GetColor($".{prefix}.bubble.copy", "hover-color", Color.FromArgb(0xE7, 0x6F, 0x51));

        _tsHeight = t.GetInt($".{prefix}.ts", "height", 16);
        _tsColor = t.GetColor($".{prefix}.ts", "color", Color.FromArgb(0xB0, 0x89, 0x68));
        _emptyColor = t.GetColor($".{prefix}.empty", "color", Color.FromArgb(0xB0, 0x89, 0x68));

        _scrollWidth = t.GetInt($".{prefix}.scroll", "width", 6);
        _scrollMarginRight = t.GetInt($".{prefix}.scroll", "margin-right", 4);
        _scrollColor = t.GetColor($".{prefix}.scroll", "color", Color.FromArgb(0xE8, 0xDC, 0xC0));
        _scrollThumb = t.GetColor($".{prefix}.scroll", "thumb-color", Color.FromArgb(0xB0, 0x89, 0x68));

        _toBottomSize = t.GetInt($".{prefix}.scroll.bottom", "size", 18);
        _toBottomGap = t.GetInt($".{prefix}.scroll.bottom", "gap", 4);
        _toBottomColor = t.GetColor($".{prefix}.scroll.bottom", "color", _scrollThumb);
        _toBottomHoverColor = t.GetColor($".{prefix}.scroll.bottom", "hover-color", _closeHover);

        _fontTitle = t.CreateFont($".{prefix}.title", 18f);
        _fontMsg = t.CreateFont($".{prefix}.bubble", 12f);
        _fontTs = t.CreateFont($".{prefix}.ts", 9f);
        _fontEmpty = t.CreateFont($".{prefix}.empty", 14f);

        FormBorderStyle = FormBorderStyle.None;
        // Regular taskbar window (no TopMost): the system gives Alt+Tab and taskbar-click minimize/restore for free
        ShowInTaskbar = true;
        using (var iconStream =
               Assembly.GetExecutingAssembly().GetManifestResourceStream("desq.icon.icon_256x256.ico")!)
            _formIcon = new Icon(iconStream);
        Icon = _formIcon;
        StartPosition = FormStartPosition.Manual;
        // Persisted size from last close wins over the theme default (defensively clamped to the minimum track size)
        Size = startSize is { } ss
            ? new Size(Math.Max(360, ss.Width), Math.Max(480, ss.Height))
            : new Size(winW, winH);
        DoubleBuffered = true;
        KeyPreview = true;
        Text = "desq-" + source.Title; // borderless window does not render the title; kept for the taskbar button and automation to locate the window by title

        // Caller passes the persisted position from last close; otherwise center on the primary screen as before
        if (startLocation is { } start)
        {
            Location = start;
        }
        else
        {
            var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
            Location = new Point(area.X + (area.Width - Width) / 2, area.Y + (area.Height - Height) / 2);
        }
        ApplyRegion();

        _copyFlashTimer = new System.Windows.Forms.Timer { Interval = 100 };
        _copyFlashTimer.Tick += (_, _) =>
        {
            if (_copiedFlash == null || DateTime.Now < _copiedFlashUntil) return;
            _copiedFlash = null;
            _copyFlashTimer.Stop();
            Invalidate();
        };

        ReloadInitial();
        _source.Subscribe(OnLogAppended);
    }

    /// <summary>Theme (derived classes read additional selectors such as the input area)</summary>
    protected Theme ThemeRef => _theme;

    // ===== Dynamic layout (theme absolute values interpreted as margins at the reference size) =====

    private Rectangle TitleRect => new(0, 0, Width, _titleHeight);
    private Rectangle CloseRect => new(Width - _closeMarginRight - _closeSize, _closeY, _closeSize, _closeSize);
    private Rectangle MinRect => new(CloseRect.X - _minGap - _minSize,
        _closeY + (_closeSize - _minSize) / 2, _minSize, _minSize);

    /// <summary>Message list area (stretches with the window size; derived classes reserve the input area via theme margins)</summary>
    protected Rectangle ListRect => new(_listX, _listY,
        Width - _listX - _listMarginRight, Height - _listY - _listMarginBottom);

    /// <summary>Effective bubble max-width at the current window size (theme max-width plus every pixel the list grew past its reference width)</summary>
    public int BubbleMaxWidth => Math.Max(120, ListRect.Width - _bubbleSideGap);

    /// <summary>Scroll track in the right-margin column, shortened at the bottom to make room for the back-to-bottom button</summary>
    private Rectangle ScrollTrackRect => new(ListRect.Right + _scrollMarginRight, ListRect.Y,
        _scrollWidth, ListRect.Height - _toBottomGap - _toBottomSize);

    /// <summary>Back-to-bottom button pinned directly under the scroll track (clamped so it never crosses the window edge)</summary>
    private Rectangle ToBottomRect
    {
        get
        {
            var track = ScrollTrackRect;
            var x = Math.Min(track.X + (track.Width - _toBottomSize) / 2, Width - 2 - _toBottomSize);
            return new Rectangle(x, track.Bottom + _toBottomGap, _toBottomSize, _toBottomSize);
        }
    }

    /// <summary>Current thumb rect within the given track (min height 24; safe against an invalidated content height)</summary>
    private Rectangle ScrollThumbRect(Rectangle track)
    {
        var max = MaxScroll();
        var thumbH = Math.Max(24, track.Height * ListRect.Height / Math.Max(1, _contentHeight));
        var thumbY = max > 0 ? track.Y + (track.Height - thumbH) * _scroll / max : track.Y;
        return new Rectangle(track.X, thumbY, track.Width, thumbH);
    }

    // ===== Hooks for derived classes =====

    /// <summary>Pseudo messages appended after the message list (e.g. the "thinking" placeholder; not persisted)</summary>
    protected virtual IEnumerable<Msg> ExtraTailMsgs => Enumerable.Empty<Msg>();

    /// <summary>Handle left-button press first (e.g. the send button); returning true skips window dragging</summary>
    protected virtual bool TryHandleMouseDown(Point p) => false;

    /// <summary>Notification after the log-appended event has been handled (derived classes clean up temporary hints)</summary>
    protected virtual void OnAfterLogAppended()
    {
    }

    /// <summary>Invalidate the layout (called by derived classes after pseudo messages are added/removed or content changes)</summary>
    protected void Relayout()
    {
        foreach (var m in _msgs) m.BlockHeight = -1;
        _contentHeight = -1; // recomputed on next paint
    }

    /// <summary>Scroll to the bottom on next paint</summary>
    protected void StickToBottom()
    {
        _pendingStickBottom = true;
        Relayout();
        Invalidate();
    }

    /// <summary>Return to the latest page and stick to the bottom (discards already-loaded older pages)</summary>
    public void StickToLatest() => ReloadInitial();

    /// <summary>Scroll to the bottom (keeps already-loaded older pages; used by the back-to-bottom button and the debug API)</summary>
    public void ScrollToBottom() => StickToBottom();

    // ===== Public state (for the debug API) =====

    public int LoadedCount => _msgs.Count;
    public bool HasOlder => _hasOlder;
    public int ScrollOffset => _scroll;

    /// <summary>Copy one loaded message's content to the clipboard (same code path as the bubble's copy button); false when the id is not loaded</summary>
    public bool CopyMessage(long id, out int chars)
    {
        var m = _msgs.FirstOrDefault(x => x.Id == id);
        if (m == null)
        {
            chars = 0;
            return false;
        }
        CopyMsg(m);
        chars = m.Content.Length;
        return true;
    }

    /// <summary>Scroll by delta pixels (auto-clamped); auto-paginates when scrolled to the top with older records available</summary>
    public void ScrollBy(int delta)
    {
        var next = Math.Clamp(_scroll + delta, 0, MaxScroll());
        if (next != _scroll)
        {
            _scroll = next;
            Invalidate();
        }
        if (_scroll == 0 && _hasOlder) LoadOlder();
    }

    /// <summary>Load one page backward (50 older entries) without jumping the scroll position; returns whether any rows were fetched</summary>
    public bool LoadOlder()
    {
        if (!_hasOlder || _msgs.Count == 0) return false;
        var rows = _source.Fetch(PageSize, _msgs[0].Id);
        if (rows.Count == 0)
        {
            _hasOlder = false;
            return false;
        }
        var oldContentHeight = _contentHeight;
        var oldScroll = _scroll;
        foreach (var row in rows) // rows are already ascending by id; prepend directly
            _msgs.Insert(0, ToMsg(row));
        _hasOlder = rows.Count == PageSize;
        Relayout();
        // Layout recalculation is deferred to OnPaint, which preserves the viewport position then (added height is folded into scroll)
        if (oldContentHeight >= 0) _pendingAdjust = (oldScroll, oldContentHeight);
        Invalidate();
        return true;
    }

    // ===== Data =====

    private Msg ToMsg(Dictionary<string, object> row)
    {
        var (id, ts, role, content, tag) = _source.Map(row);
        return new Msg { Id = id, Ts = ts, Role = role, Content = content, Tag = tag };
    }

    private void ReloadInitial()
    {
        var rows = _source.Fetch(PageSize, null); // already ascending by id
        _msgs.Clear();
        foreach (var row in rows)
            _msgs.Add(ToMsg(row));
        _hasOlder = rows.Count == PageSize;
        Relayout();
        _pendingStickBottom = true;
        Invalidate();
    }

    private void OnLogAppended()
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            BeginInvoke(OnLogAppended);
            return;
        }
        // Log cleared (count becomes 0) or user is reading while stuck to the bottom -> reload; otherwise leave as is (user is browsing history)
        var stickBottom = _msgs.Count == 0 || _scroll >= MaxScroll() - 4;
        if (stickBottom) ReloadInitial();
        OnAfterLogAppended();
    }

    private int MaxScroll() => Math.Max(0, _contentHeight - ListRect.Height);

    // ===== Interaction =====

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) Close();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
        {
            Location = new Point(MousePosition.X - _dragOffset.X, MousePosition.Y - _dragOffset.Y);
            return;
        }
        if (_scrollDragging)
        {
            var track = ScrollTrackRect;
            var thumbH = ScrollThumbRect(track).Height;
            var range = track.Height - thumbH;
            var max = MaxScroll();
            if (range > 0 && max > 0)
            {
                _scroll = Math.Clamp((e.Location.Y - track.Y - _scrollGrabOffset) * max / range, 0, max);
                Invalidate();
            }
            return;
        }
        var hover = CloseRect.Contains(e.Location);
        var hoverMin = MinRect.Contains(e.Location);
        if (hoverMin != _hoverMin)
        {
            _hoverMin = hoverMin;
            Invalidate();
        }
        var hoverTb = ToBottomRect.Contains(e.Location);
        if (hoverTb != _hoverToBottom)
        {
            _hoverToBottom = hoverTb;
            Invalidate();
        }
        var hoverCopy = CopyHitAt(e.Location, out var hitMsg) ? hitMsg : null;
        if (!ReferenceEquals(hoverCopy, _hoverCopy))
        {
            _hoverCopy = hoverCopy;
            Invalidate();
        }
        if (hover != _hoverClose)
        {
            _hoverClose = hover;
            Invalidate();
        }
        Cursor = hover || hoverMin || hoverTb || _hoverCopy != null ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverCopy == null && !_hoverToBottom) return;
        _hoverCopy = null;
        _hoverToBottom = false;
        Invalidate();
    }

    /// <summary>Hit-test the copy buttons against the last painted rects</summary>
    private bool CopyHitAt(Point p, out Msg? msg)
    {
        foreach (var (m, r) in _copyHit)
            if (r.Contains(p))
            {
                msg = m;
                return true;
            }
        msg = null;
        return false;
    }

    private void CopyMsg(Msg m)
    {
        try { Clipboard.SetText(m.Content); }
        catch { /* the clipboard may be transiently locked by another process; the copy simply no-ops */ }
        _copiedFlash = m;
        _copiedFlashUntil = DateTime.Now.AddMilliseconds(800);
        _copyFlashTimer.Start();
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        // Buttons act on MouseUp; they only suppress window dragging here
        if (CloseRect.Contains(e.Location) || MinRect.Contains(e.Location) ||
            ToBottomRect.Contains(e.Location) ||
            CopyHitAt(e.Location, out _) || TryHandleMouseDown(e.Location)) return;
        // Scrollbar: thumb starts a drag, clicking the track pages toward the click (standard behavior)
        var track = ScrollTrackRect;
        if (MaxScroll() > 0 && track.Contains(e.Location))
        {
            var thumb = ScrollThumbRect(track);
            if (thumb.Contains(e.Location))
            {
                _scrollDragging = true;
                _scrollGrabOffset = e.Location.Y - thumb.Y;
            }
            else
            {
                ScrollBy((e.Location.Y < thumb.Y ? -1 : 1) * ListRect.Height);
            }
            return;
        }
        _dragging = true;
        _dragOffset = new Point(MousePosition.X - Location.X, MousePosition.Y - Location.Y);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _scrollDragging = false;
        if (e.Button != MouseButtons.Left) return;
        _dragging = false;
        if (CopyHitAt(e.Location, out var target))
        {
            CopyMsg(target!);
            return;
        }
        if (ToBottomRect.Contains(e.Location))
        {
            StickToBottom();
            return;
        }
        if (MinRect.Contains(e.Location))
        {
            WindowState = FormWindowState.Minimized;
            return;
        }
        if (CloseRect.Contains(e.Location)) Close();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        ScrollBy(-Math.Sign(e.Delta) * 60);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        // Region is rebuilt every tick: deferring to ResizeEnd would cause newly grown areas to be clipped by the stale Region while enlarging
        if (Width > 0 && Height > 0) ApplyRegion();
        // The wrap width depends only on the list width: re-measure when it changes, leave the cache alone on pure height resizes
        var lw = ListRect.Width;
        var widthChanged = _lastListWidth >= 0 && lw != _lastListWidth;
        if (widthChanged)
        {
            // Absolute scroll pixels are meaningless after re-wrapping: remember the relative position
            // (or bottom-stick) and re-apply it in OnPaint once the content has been re-measured.
            // Do NOT clamp _scroll here — Relayout invalidates _contentHeight, so MaxScroll() would be 0
            // and the clamp would silently pin the scroll to the top (the resize-jumps-to-top bug).
            if (_contentHeight > 0)
            {
                var max = MaxScroll();
                _pendingResize = _scroll >= max - 4
                    ? (0, true)
                    : (max > 0 ? (double)_scroll / max : 0, false);
            }
            Relayout();
        }
        else
        {
            _scroll = Math.Clamp(_scroll, 0, MaxScroll());
        }
        _lastListWidth = lw;
        Invalidate();
    }

    private void ApplyRegion()
    {
        using var path = Gdi.Rounded(new Rectangle(0, 0, Width, Height), _corner);
        Region?.Dispose();
        Region = new Region(path);
    }

    // ===== Painting =====

    private int MeasureBlock(Graphics g, Msg m)
    {
        if (m.BlockHeight >= 0) return m.BlockHeight;
        var textW = BubbleMaxWidth - _bubblePadX * 2;
        var size = g.MeasureString(m.Content, _fontMsg, textW);
        m.BubbleHeight = (int)Math.Ceiling(size.Height) + _bubblePadY * 2;
        m.BlockHeight = (m.Ts.Length > 0 ? _tsHeight + 4 : 0) + m.BubbleHeight +
            (m.Id != 0 ? _copyGap + _copySize : 0) + _listSpacing;
        return m.BlockHeight;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        // With AllPaintingInWmPaint the back buffer is not pre-cleared with BackColor,
        // so fill the entire client area first to avoid exposing uninitialized pixels in the right/bottom 1px (white flash during resizing)
        g.Clear(_bg);

        using (var bgPath = Gdi.Rounded(new Rectangle(0, 0, Width - 1, Height - 1), _corner))
        {
            using var bgBrush = new SolidBrush(_bg);
            g.FillPath(bgBrush, bgPath);
            if (_borderWidth > 0)
            {
                using var borderPen = new Pen(_borderColor, _borderWidth);
                g.DrawPath(borderPen, bgPath);
            }
        }

        using (var titleBrush = new SolidBrush(_titleColor))
        using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(_source.Title, _fontTitle, titleBrush, TitleRect, fmt);

        using (var pen = new Pen(_hoverMin ? _minHover : _minColor, 3)
            { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            var m = 9;
            var cy = MinRect.Y + MinRect.Height / 2;
            g.DrawLine(pen, MinRect.X + m, cy, MinRect.Right - m, cy);
        }

        using (var pen = new Pen(_hoverClose ? _closeHover : _closeColor, 3)
            { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            var m = 9;
            g.DrawLine(pen, CloseRect.X + m, CloseRect.Y + m, CloseRect.Right - m, CloseRect.Bottom - m);
            g.DrawLine(pen, CloseRect.Right - m, CloseRect.Y + m, CloseRect.X + m, CloseRect.Bottom - m);
        }

        if (_msgs.Count == 0)
        {
            _contentHeight = 0;
            _scroll = 0;
            using var emptyBrush = new SolidBrush(_emptyColor);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(_source.EmptyHint, _fontEmpty, emptyBrush, ListRect, fmt);
            return;
        }

        // Recompute the total height first (includes the layout cache and derived-class pseudo messages)
        if (_contentHeight < 0)
        {
            var total = 0;
            foreach (var msg in _msgs.Concat(ExtraTailMsgs)) total += MeasureBlock(g, msg);
            _contentHeight = total;
            _scroll = Math.Clamp(_scroll, 0, MaxScroll());
            // Resize restore goes before the stick-bottom flag: a message arriving mid-resize still wins
            if (_pendingResize is { } rs)
            {
                _scroll = rs.stickBottom ? MaxScroll()
                    : Math.Clamp((int)(MaxScroll() * rs.ratio), 0, MaxScroll());
                _pendingResize = null;
            }
            if (_pendingStickBottom)
            {
                _scroll = MaxScroll();
                _pendingStickBottom = false;
            }
            if (_pendingAdjust is { } adj)
            {
                _scroll = Math.Clamp(adj.scroll + (_contentHeight - adj.contentHeight), 0, MaxScroll());
                _pendingAdjust = null;
            }
        }

        var listRect = ListRect;
        var oldClip = g.Clip;
        g.SetClip(listRect);
        using var tsFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var msgFmt = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near };

        _copyHit.Clear();
        var y = listRect.Y - _scroll;
        foreach (var msg in _msgs.Concat(ExtraTailMsgs))
        {
            var blockH = MeasureBlock(g, msg);
            var blockBottom = y + blockH - _listSpacing;
            if (blockBottom >= listRect.Y && y <= listRect.Bottom)
            {
                var isUser = msg.Role == "user";
                var tsH = msg.Ts.Length > 0 ? _tsHeight + 4 : 0;
                if (tsH > 0)
                {
                    var tsText = msg.Tag.Length > 0 ? $"{msg.Ts} · {msg.Tag}" : msg.Ts;
                    using (var tsBrush = new SolidBrush(_tsColor))
                        g.DrawString(tsText, _fontTs, tsBrush,
                            new Rectangle(listRect.X, y, listRect.Width, _tsHeight), tsFmt);
                }

                var bubbleMaxW = BubbleMaxWidth;
                var textW = bubbleMaxW - _bubblePadX * 2;
                var textSize = g.MeasureString(msg.Content, _fontMsg, textW);
                var bubbleW = Math.Min(bubbleMaxW, (int)Math.Ceiling(textSize.Width) + _bubblePadX * 2 + 2);
                var bubbleY = y + tsH;
                var bubbleRect = new Rectangle(
                    isUser ? listRect.Right - bubbleW : listRect.X,
                    bubbleY, bubbleW, msg.BubbleHeight);

                using (var path = Gdi.Rounded(bubbleRect, _bubbleRadius))
                {
                    using var brush = new SolidBrush(isUser ? _userBg : _assistBg);
                    using var pen = new Pen(isUser ? _userBorder : _assistBorder, 1);
                    g.FillPath(brush, path);
                    g.DrawPath(pen, path);
                }
                using (var textBrush = new SolidBrush(isUser ? _userFg : _assistFg))
                    g.DrawString(msg.Content, _fontMsg, textBrush,
                        new RectangleF(bubbleRect.X + _bubblePadX, bubbleRect.Y + _bubblePadY,
                            bubbleMaxW - _bubblePadX * 2, msg.BubbleHeight - _bubblePadY * 2), msgFmt);

                if (msg.Id != 0)
                {
                    var btnRect = new Rectangle(
                        isUser ? bubbleRect.Left : bubbleRect.Right - _copySize,
                        bubbleRect.Bottom + _copyGap, _copySize, _copySize);
                    _copyHit.Add((msg, btnRect));
                    DrawCopyButton(g, btnRect,
                        ReferenceEquals(msg, _hoverCopy) || ReferenceEquals(msg, _copiedFlash));
                }
            }
            y += blockH;
        }
        g.Clip = oldClip;

        DrawScrollBar(g);
    }

    /// <summary>Classic two-sheet copy glyph drawn with GDI (no image asset); the front sheet is masked with the window bg so the overlap reads cleanly</summary>
    private void DrawCopyButton(Graphics g, Rectangle r, bool hot)
    {
        var color = hot ? _copyHover : _copyColor;
        using var pen = new Pen(color, 1.3f);
        var back = new Rectangle(r.X + r.Width * 2 / 5, r.Y + 1, r.Width * 3 / 5 - 2, r.Height * 3 / 5);
        var front = new Rectangle(r.X + 1, r.Y + r.Height * 2 / 5, r.Width * 3 / 5 - 2, r.Height * 3 / 5);
        g.DrawRectangle(pen, back);
        using (var mask = new SolidBrush(_bg))
            g.FillRectangle(mask, front);
        g.DrawRectangle(pen, front);
    }

    private void DrawScrollBar(Graphics g)
    {
        var max = MaxScroll();
        var track = ScrollTrackRect;
        if (max > 0)
        {
            using (var trackPath = Gdi.Rounded(track, _scrollWidth / 2))
            using (var trackBrush = new SolidBrush(_scrollColor))
                g.FillPath(trackBrush, trackPath);

            var thumb = ScrollThumbRect(track);
            using var thumbPath = Gdi.Rounded(thumb, _scrollWidth / 2);
            using var thumbBrush = new SolidBrush(_scrollThumb);
            g.FillPath(thumbBrush, thumbPath);
        }
        // The back-to-bottom button is always drawn under the track (with no scrollable content it is simply a no-op)
        DrawToBottomButton(g, ToBottomRect, _hoverToBottom);
    }

    /// <summary>Back-to-bottom glyph: two downward chevrons over a baseline, pure GDI (no image asset)</summary>
    private void DrawToBottomButton(Graphics g, Rectangle r, bool hot)
    {
        var color = hot ? _toBottomHoverColor : _toBottomColor;
        using var pen = new Pen(color, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        var cx = r.X + r.Width / 2;
        var half = r.Width / 4;
        var v = r.Height / 5;
        var y1 = r.Y + r.Height / 5;
        var y2 = y1 + v + 2;
        g.DrawLine(pen, cx - half, y1, cx, y1 + v);
        g.DrawLine(pen, cx, y1 + v, cx + half, y1);
        g.DrawLine(pen, cx - half, y2, cx, y2 + v);
        g.DrawLine(pen, cx, y2 + v, cx + half, y2);
        var by = r.Bottom - 2;
        g.DrawLine(pen, r.X + 3, by, r.Right - 3, by);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        _source.Unsubscribe(OnLogAppended);
        _copyFlashTimer.Dispose();
        _formIcon.Dispose();
        _fontTitle.Dispose(); _fontMsg.Dispose(); _fontTs.Dispose(); _fontEmpty.Dispose();
        _theme.Dispose();
    }
}
