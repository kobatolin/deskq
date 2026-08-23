using System.Drawing.Drawing2D;
using desq.Core;

namespace desq.Ui;

/// <summary>
/// 日志查看窗口：竖窗聊天气泡风（user 右/其余左），滚动自动分页 + 实时刷新 + 空状态。
/// 数据源由 LogSource 注入：对话记录（dialogue_log）与推送记录（push_log）共用本实现。
/// 数据全文渲染（日志不受气泡 max_bubble_chars 显示上限影响，存库硬上限 Persistence.DialogueMaxChars=65535）。
/// 样式走 theme.css 的 chatlog.* 选择器。
/// </summary>
public sealed class ChatLogWindow : Form
{
    private const int PageSize = 50;

    /// <summary>日志数据源配置</summary>
    public sealed record LogSource(
        string Title,
        string EmptyHint,
        Func<int, long?, List<Dictionary<string, object>>> Fetch,
        Func<Dictionary<string, object>, (long id, string ts, string role, string content, string tag)> Map,
        Action<Action> Subscribe,
        Action<Action> Unsubscribe);

    /// <summary>对话记录数据源（user 右气泡 / assistant 左气泡）</summary>
    public static LogSource DialogueSource(Persistence p) => new(
        "对话记录",
        "还没有对话记录",
        p.ReadDialogue,
        row => ((long)row["id"], (string)row["ts"], (string)row["role"], (string)row["content"], ""),
        h => p.DialogueAppended += h,
        h => p.DialogueAppended -= h);

    /// <summary>推送记录数据源（hermes 推送，全部左气泡，时间戳后附 emotion/TTS 标记）</summary>
    public static LogSource PushLogSource(Persistence p) => new(
        "推送记录",
        "还没有推送记录",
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

    private sealed class Msg
    {
        public long Id;
        public string Ts = "";
        public string Role = "";
        public string Content = "";
        public string Tag = "";
        public int BubbleHeight = -1; // 布局缓存（-1 未测量）
        public int BlockHeight = -1;
    }

    private readonly LogSource _source;
    private readonly Theme _theme;
    private readonly List<Msg> _msgs = new(); // id 升序
    private bool _hasOlder;
    private int _scroll;
    private int _contentHeight = -1;
    private bool _pendingStickBottom;
    private (int scroll, int contentHeight)? _pendingAdjust;

    private bool _dragging;
    private Point _dragOffset;
    private bool _hoverClose;

    // 布局（构造时从 theme 解析）
    private readonly int _corner, _borderWidth;
    private readonly Color _bg, _borderColor, _textColor;
    private readonly Rectangle _titleRect, _closeRect, _listRect;
    private readonly Color _titleColor, _closeColor, _closeHover;
    private readonly int _listSpacing;
    private readonly int _bubbleMaxW, _bubblePadX, _bubblePadY, _bubbleRadius;
    private readonly Color _assistBg, _assistBorder, _assistFg;
    private readonly Color _userBg, _userBorder, _userFg;
    private readonly int _tsHeight;
    private readonly Color _tsColor, _emptyColor;
    private readonly int _scrollWidth, _scrollMarginRight;
    private readonly Color _scrollColor, _scrollThumb;
    private readonly Font _fontTitle, _fontMsg, _fontTs, _fontEmpty;

    public ChatLogWindow(LogSource source, ThemeManager themes, string themeName)
    {
        _source = source;
        _theme = themes.Load(themeName);
        var t = _theme;

        var winW = t.GetInt("chatlog", "width", 480);
        var winH = t.GetInt("chatlog", "height", 640);
        _corner = t.GetInt("chatlog", "corner-radius", 24);
        _borderWidth = t.GetInt("chatlog", "border-width", 4);
        _bg = t.GetColor("chatlog", "background-color", Color.FromArgb(0xFB, 0xF3, 0xE4));
        _borderColor = t.GetColor("chatlog", "border-color", Color.FromArgb(0x8B, 0x6B, 0x3D));
        _textColor = t.GetColor("chatlog", "color", Color.FromArgb(0x5A, 0x4A, 0x32));

        _titleRect = new Rectangle(0, 0, winW, t.GetInt(".chatlog.title", "height", 56));
        _titleColor = t.GetColor(".chatlog.title", "color", Color.FromArgb(0x7A, 0x5C, 0x2E));

        var closeSize = t.GetInt(".chatlog.close", "size", 28);
        _closeRect = new Rectangle(t.GetInt(".chatlog.close", "x", 432),
            t.GetInt(".chatlog.close", "y", 14), closeSize, closeSize);
        _closeColor = t.GetColor(".chatlog.close", "color", Color.FromArgb(0xB0, 0x89, 0x68));
        _closeHover = t.GetColor(".chatlog.close", "hover-color", Color.FromArgb(0xE7, 0x6F, 0x51));

        _listRect = new Rectangle(t.GetInt(".chatlog.list", "x", 16), t.GetInt(".chatlog.list", "y", 64),
            t.GetInt(".chatlog.list", "width", 448), t.GetInt(".chatlog.list", "height", 560));
        _listSpacing = t.GetInt(".chatlog.list", "spacing", 10);

        _bubbleMaxW = t.GetInt(".chatlog.bubble", "max-width", 320);
        _bubblePadX = t.GetInt(".chatlog.bubble", "pad-x", 12);
        _bubblePadY = t.GetInt(".chatlog.bubble", "pad-y", 10);
        _bubbleRadius = t.GetInt(".chatlog.bubble", "corner-radius", 14);
        _assistBg = t.GetColor(".chatlog.bubble.assistant", "background-color", Color.FromArgb(0xFF, 0xF8, 0xEC));
        _assistBorder = t.GetColor(".chatlog.bubble.assistant", "border-color", Color.FromArgb(0xE0, 0xCF, 0xA8));
        _assistFg = t.GetColor(".chatlog.bubble.assistant", "color", Color.FromArgb(0x5A, 0x4A, 0x32));
        _userBg = t.GetColor(".chatlog.bubble.user", "background-color", Color.FromArgb(0xF4, 0xA2, 0x59));
        _userBorder = t.GetColor(".chatlog.bubble.user", "border-color", Color.FromArgb(0xE0, 0x8B, 0x3C));
        _userFg = t.GetColor(".chatlog.bubble.user", "color", Color.White);

        _tsHeight = t.GetInt(".chatlog.ts", "height", 16);
        _tsColor = t.GetColor(".chatlog.ts", "color", Color.FromArgb(0xB0, 0x89, 0x68));
        _emptyColor = t.GetColor(".chatlog.empty", "color", Color.FromArgb(0xB0, 0x89, 0x68));

        _scrollWidth = t.GetInt(".chatlog.scroll", "width", 6);
        _scrollMarginRight = t.GetInt(".chatlog.scroll", "margin-right", 4);
        _scrollColor = t.GetColor(".chatlog.scroll", "color", Color.FromArgb(0xE8, 0xDC, 0xC0));
        _scrollThumb = t.GetColor(".chatlog.scroll", "thumb-color", Color.FromArgb(0xB0, 0x89, 0x68));

        _fontTitle = t.CreateFont(".chatlog.title", 18f);
        _fontMsg = t.CreateFont(".chatlog.bubble", 12f);
        _fontTs = t.CreateFont(".chatlog.ts", 9f);
        _fontEmpty = t.CreateFont(".chatlog.empty", 14f);

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(winW, winH);
        DoubleBuffered = true;
        KeyPreview = true;
        Text = "desq-" + source.Title; // 无边框窗不渲染标题，供截图/自动化按标题定位

        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        Location = new Point(area.X + (area.Width - Width) / 2, area.Y + (area.Height - Height) / 2);
        ApplyRegion();

        ReloadInitial();
        _source.Subscribe(OnLogAppended);
    }

    // ===== 公开状态（调试 API 用） =====

    public int LoadedCount => _msgs.Count;
    public bool HasOlder => _hasOlder;
    public int ScrollOffset => _scroll;

    /// <summary>滚动 delta 像素（自动 clamp）；滚到顶部且有更早记录时自动翻页</summary>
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

    /// <summary>向前翻一页（更早 50 条），保持滚动位置不跳；返回是否取到</summary>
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
        foreach (var row in rows) // rows 已是 id 升序，直接 prepend
            _msgs.Insert(0, ToMsg(row));
        _hasOlder = rows.Count == PageSize;
        Relayout();
        // 布局延迟到 OnPaint 重算，届时保持视口位置（新增高度叠加到 scroll）
        if (oldContentHeight >= 0) _pendingAdjust = (oldScroll, oldContentHeight);
        Invalidate();
        return true;
    }

    // ===== 数据 =====

    private Msg ToMsg(Dictionary<string, object> row)
    {
        var (id, ts, role, content, tag) = _source.Map(row);
        return new Msg { Id = id, Ts = ts, Role = role, Content = content, Tag = tag };
    }

    private void ReloadInitial()
    {
        var rows = _source.Fetch(PageSize, null); // 已是 id 升序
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
        // 清空日志（条数变 0）或在底部贴底阅读时 → 重载；否则不动（用户在翻历史）
        var stickBottom = _msgs.Count == 0 || _scroll >= MaxScroll() - 4;
        if (stickBottom) ReloadInitial();
    }

    private void Relayout()
    {
        foreach (var m in _msgs) m.BlockHeight = -1;
        _contentHeight = -1; // 下次绘制时重算
    }

    private int MaxScroll() => Math.Max(0, _contentHeight - _listRect.Height);

    // ===== 交互 =====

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
        var hover = _closeRect.Contains(e.Location);
        if (hover != _hoverClose)
        {
            _hoverClose = hover;
            Cursor = hover ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && !_closeRect.Contains(e.Location))
        {
            _dragging = true;
            _dragOffset = new Point(MousePosition.X - Location.X, MousePosition.Y - Location.Y);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        _dragging = false;
        if (_closeRect.Contains(e.Location)) Close();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        ScrollBy(-Math.Sign(e.Delta) * 60);
    }

    private void ApplyRegion()
    {
        using var path = Gdi.Rounded(new Rectangle(0, 0, Width, Height), _corner);
        Region?.Dispose();
        Region = new Region(path);
    }

    // ===== 绘制 =====

    private int MeasureBlock(Graphics g, Msg m)
    {
        if (m.BlockHeight >= 0) return m.BlockHeight;
        var textW = _bubbleMaxW - _bubblePadX * 2;
        var size = g.MeasureString(m.Content, _fontMsg, textW);
        m.BubbleHeight = (int)Math.Ceiling(size.Height) + _bubblePadY * 2;
        m.BlockHeight = _tsHeight + 4 + m.BubbleHeight + _listSpacing;
        return m.BlockHeight;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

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
            g.DrawString(_source.Title, _fontTitle, titleBrush, _titleRect, fmt);

        using (var pen = new Pen(_hoverClose ? _closeHover : _closeColor, 3)
            { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            var m = 9;
            g.DrawLine(pen, _closeRect.X + m, _closeRect.Y + m, _closeRect.Right - m, _closeRect.Bottom - m);
            g.DrawLine(pen, _closeRect.Right - m, _closeRect.Y + m, _closeRect.X + m, _closeRect.Bottom - m);
        }

        if (_msgs.Count == 0)
        {
            _contentHeight = 0;
            _scroll = 0;
            using var emptyBrush = new SolidBrush(_emptyColor);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(_source.EmptyHint, _fontEmpty, emptyBrush, _listRect, fmt);
            return;
        }

        // 先重算总高度（含布局缓存）
        if (_contentHeight < 0)
        {
            var total = 0;
            foreach (var msg in _msgs) total += MeasureBlock(g, msg);
            _contentHeight = total;
            _scroll = Math.Clamp(_scroll, 0, MaxScroll());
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

        var oldClip = g.Clip;
        g.SetClip(_listRect);
        using var tsFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var msgFmt = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near };

        var y = _listRect.Y - _scroll;
        foreach (var msg in _msgs)
        {
            var blockH = MeasureBlock(g, msg);
            var blockBottom = y + blockH - _listSpacing;
            if (blockBottom >= _listRect.Y && y <= _listRect.Bottom)
            {
                var isUser = msg.Role == "user";
                var tsText = msg.Tag.Length > 0 ? $"{msg.Ts} · {msg.Tag}" : msg.Ts;
                using (var tsBrush = new SolidBrush(_tsColor))
                    g.DrawString(tsText, _fontTs, tsBrush,
                        new Rectangle(_listRect.X, y, _listRect.Width, _tsHeight), tsFmt);

                var textW = _bubbleMaxW - _bubblePadX * 2;
                var textSize = g.MeasureString(msg.Content, _fontMsg, textW);
                var bubbleW = Math.Min(_bubbleMaxW, (int)Math.Ceiling(textSize.Width) + _bubblePadX * 2 + 2);
                var bubbleY = y + _tsHeight + 4;
                var bubbleRect = new Rectangle(
                    isUser ? _listRect.Right - bubbleW : _listRect.X,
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
                            _bubbleMaxW - _bubblePadX * 2, msg.BubbleHeight - _bubblePadY * 2), msgFmt);
            }
            y += blockH;
        }
        g.Clip = oldClip;

        DrawScrollBar(g);
    }

    private void DrawScrollBar(Graphics g)
    {
        var max = MaxScroll();
        if (max <= 0) return;
        var track = new Rectangle(_listRect.Right + _scrollMarginRight, _listRect.Y,
            _scrollWidth, _listRect.Height);
        using (var trackPath = Gdi.Rounded(track, _scrollWidth / 2))
        using (var trackBrush = new SolidBrush(_scrollColor))
            g.FillPath(trackBrush, trackPath);

        var thumbH = Math.Max(24, track.Height * _listRect.Height / _contentHeight);
        var thumbY = track.Y + (track.Height - thumbH) * _scroll / max;
        var thumb = new Rectangle(track.X, thumbY, track.Width, thumbH);
        using var thumbPath = Gdi.Rounded(thumb, _scrollWidth / 2);
        using var thumbBrush = new SolidBrush(_scrollThumb);
        g.FillPath(thumbBrush, thumbPath);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        _source.Unsubscribe(OnLogAppended);
        _fontTitle.Dispose(); _fontMsg.Dispose(); _fontTs.Dispose(); _fontEmpty.Dispose();
        _theme.Dispose();
    }
}
