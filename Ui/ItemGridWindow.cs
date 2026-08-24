using System.Drawing.Drawing2D;
using desq.Core;

namespace desq.Ui;

/// <summary>
/// 物品网格窗口基类：商店窗 / 仓库窗共用（参照 ref/shop_icon_ui 预览图）。
/// 与悬浮窗不同，是<b>需要焦点</b>的交互窗口：Tab 分类 + 5 列网格 + 滚轮滚动 + 右侧详情面板。
/// 样式全部来自 theme.css：优先读取 <c>.{prefix}.*</c> 选择器，缺失时回落 <c>.shop.*</c>，
/// 因此新窗口只需配置差异项（如 .inventory.title）即可复用整套商店样式。
/// </summary>
public abstract class ItemGridWindow : Form
{
    protected static readonly Dictionary<string, string> EffectLabels = new()
    {
        ["energy"] = "体力", ["mood"] = "心情", ["favorability"] = "好感",
        ["exp"] = "经验", ["money"] = "金钱"
    };

    /// <summary>网格条目：徽标（价格/数量）与效果摘要在面板显示；Desc 为面板描述（可选）</summary>
    protected sealed record GridEntry(
        string Id, string Title, string Kind, string? IconPath,
        string Badge, IReadOnlyDictionary<string, int> Effects, ShopItemDef? Def, string? Desc);

    private readonly string _prefix;
    private readonly Theme _theme;
    private readonly Stats _stats;
    private readonly Inventory? _inventory;
    private readonly Dictionary<string, Bitmap?> _icons = new(StringComparer.OrdinalIgnoreCase);

    private string _tab;
    private string? _selectedId;
    private int _scroll;
    private string? _hint;

    private enum HitKind { None, Close, Tab, Cell, Action }
    private HitKind _hoverKind;
    private string? _hoverId;
    private bool _actionPressed;
    private bool _dragging;
    private Point _dragOffset;

    // 布局（构造时从 theme 解析）
    private readonly int _corner, _borderWidth;
    private readonly Color _bg, _borderColor, _textColor;
    private readonly Rectangle _logoRect, _moneyRect, _closeRect, _gridRect, _panelRect, _previewRect, _actionRect;
    private readonly Bitmap? _logo, _actionImage;
    private readonly int _tabX, _tabY, _tabW, _tabH, _tabSpacing, _tabRadius;
    private readonly Color _tabBg, _tabFg, _tabActiveBg, _tabActiveFg;
    private readonly int _columns, _cellW, _cellH, _cellSpacing, _cellRadius, _iconSize, _shadowH;
    private readonly Color _cellBg, _cellBorder, _cellHoverBg, _cellSelectedBorder, _shadowColor;
    private readonly int _badgeW, _badgeH, _badgeRadius;
    private readonly Color _badgeBg, _badgeFg;
    private readonly int _panelPad, _panelRadius, _previewIconSize, _previewRadius;
    private readonly Color _panelBg, _panelBorder, _previewBg, _hintColor, _descColor;

    // 描述排版约定：每行最多 10 个汉字空间（全角=1，半角=0.5），最多 3 行，行高 20
    private const int DescMaxUnitsPerLine = 10;
    private const int DescMaxLines = 3;
    private const int DescLineHeight = 20;
    private readonly int _actionPressedOffset, _actionDisabledAlpha;
    private readonly int _scrollWidth, _scrollMarginRight;
    private readonly Color _scrollColor, _scrollThumb;
    private readonly Color _moneyBg, _moneyBorder, _moneyFg;
    private readonly int _moneyRadius;
    private readonly Color _closeColor, _closeHover;
    private readonly Font _fontTab, _fontBadge, _fontMoney, _fontPanelTitle, _fontPanel, _fontHint, _fontTitle;

    protected ItemGridWindow(Stats stats, Inventory? inventory,
        ThemeManager themes, string themeName, string prefix)
    {
        _stats = stats;
        _inventory = inventory;
        _prefix = prefix;
        _theme = themes.Load(themeName);

        var winW = TGetInt("", "width", 1280);
        var winH = TGetInt("", "height", 640);
        _corner = TGetInt("", "corner-radius", 24);
        _borderWidth = TGetInt("", "border-width", 4);
        _bg = TGetColor("", "background-color", Color.FromArgb(0xFB, 0xF3, 0xE4));
        _borderColor = TGetColor("", "border-color", Color.FromArgb(0x8B, 0x6B, 0x3D));
        _textColor = TGetColor("", "color", Color.FromArgb(0x5A, 0x4A, 0x32));

        // logo/标题图是窗口专属素材，不做 shop 回落（无素材时画 TitleText）
        _logo = _theme.GetImage(Sel("logo"), "image");
        _logoRect = new Rectangle(TGetInt("logo", "x", 36), TGetInt("logo", "y", 24),
            TGetInt("logo", "width", 300), TGetInt("logo", "height", 100));

        _moneyRect = new Rectangle(TGetInt("money", "x", 1000), TGetInt("money", "y", 36),
            TGetInt("money", "width", 240), TGetInt("money", "height", 56));
        _moneyBg = TGetColor("money", "background-color", Color.FromArgb(0xFF, 0xF8, 0xEC));
        _moneyBorder = TGetColor("money", "border-color", Color.FromArgb(0xC9, 0xA2, 0x27));
        _moneyFg = TGetColor("money", "color", Color.FromArgb(0x7A, 0x5C, 0x2E));
        _moneyRadius = TGetInt("money", "corner-radius", 16);

        var closeSize = TGetInt("close", "size", 32);
        _closeRect = new Rectangle(TGetInt("close", "x", 1232), TGetInt("close", "y", 20),
            closeSize, closeSize);
        _closeColor = TGetColor("close", "color", Color.FromArgb(0xB0, 0x89, 0x68));
        _closeHover = TGetColor("close", "hover-color", Color.FromArgb(0xE7, 0x6F, 0x51));

        _tabX = TGetInt("tab", "x", 60); _tabY = TGetInt("tab", "y", 150);
        _tabW = TGetInt("tab", "width", 150); _tabH = TGetInt("tab", "height", 52);
        _tabSpacing = TGetInt("tab", "spacing", 16);
        _tabRadius = TGetInt("tab", "corner-radius", 14);
        _tabBg = TGetColor("tab", "background-color", Color.FromArgb(0xF3, 0xE5, 0xC8));
        _tabFg = TGetColor("tab", "color", Color.FromArgb(0x7A, 0x5C, 0x2E));
        _tabActiveBg = TGetColor("tab", "active-background", Color.FromArgb(0xF4, 0xA2, 0x59));
        _tabActiveFg = TGetColor("tab", "active-color", Color.White);

        _gridRect = new Rectangle(TGetInt("grid", "x", 60), TGetInt("grid", "y", 222),
            TGetInt("grid", "width", 890), TGetInt("grid", "height", 380));
        _columns = Math.Max(1, TGetInt("grid", "columns", 5));
        _cellW = TGetInt("grid", "cell-width", 160);
        _cellH = TGetInt("grid", "cell-height", 170);
        _cellSpacing = TGetInt("grid", "spacing", 20);
        _cellRadius = TGetInt("cell", "corner-radius", 14);
        _iconSize = TGetInt("cell", "icon-size", 96);
        _shadowH = TGetInt("cell", "shadow-height", 10);
        _cellBg = TGetColor("cell", "background-color", Color.FromArgb(0xFF, 0xF8, 0xEC));
        _cellBorder = TGetColor("cell", "border-color", Color.FromArgb(0xE0, 0xCF, 0xA8));
        _cellHoverBg = TGetColor("cell", "hover-background", Color.FromArgb(0xFD, 0xEF, 0xD8));
        _cellSelectedBorder = TGetColor("cell", "selected-border", Color.FromArgb(0xF4, 0xA2, 0x59));
        _shadowColor = TGetColor("cell", "shadow-color", Color.FromArgb(0x33, 0x3C, 0x2A, 0x14));

        _badgeW = TGetInt("price", "width", 110); _badgeH = TGetInt("price", "height", 34);
        _badgeRadius = TGetInt("price", "corner-radius", 17);
        _badgeBg = TGetColor("price", "background-color", Color.FromArgb(0xF3, 0xE5, 0xC8));
        _badgeFg = TGetColor("price", "color", Color.FromArgb(0x7A, 0x5C, 0x2E));

        _panelRect = new Rectangle(TGetInt("panel", "x", 980), TGetInt("panel", "y", 150),
            TGetInt("panel", "width", 260), TGetInt("panel", "height", 452));
        _panelPad = TGetInt("panel", "padding", 20);
        _panelRadius = TGetInt("panel", "corner-radius", 16);
        _panelBg = TGetColor("panel", "background-color", Color.FromArgb(0xFF, 0xF8, 0xEC));
        _panelBorder = TGetColor("panel", "border-color", Color.FromArgb(0xE0, 0xCF, 0xA8));
        _hintColor = TGetColor("panel", "hint-color", Color.FromArgb(0xB0, 0x89, 0x68));
        _previewRect = new Rectangle(_panelRect.X + _panelPad, _panelRect.Y + _panelPad,
            _panelRect.Width - _panelPad * 2, TGetInt("preview", "height", 140));
        _previewIconSize = TGetInt("preview", "icon-size", 110);
        _previewRadius = TGetInt("preview", "corner-radius", 12);
        _previewBg = TGetColor("preview", "background-color", Color.FromArgb(0xFB, 0xF3, 0xE4));

        // 描述区：按钮上方的固定 3 行槽位（每行最多 10 个汉字空间）
        _descColor = TGetColor("desc", "color", _hintColor);

        // buy 按钮图同为窗口专属素材（图上带文字），不回落；无素材时 GDI 自绘 ActionText
        _actionImage = _theme.GetImage(Sel("buy"), "image");
        var actionW = TGetInt("buy", "width", 220);
        var actionH = TGetInt("buy", "height", 81);
        _actionRect = new Rectangle(_panelRect.X + (_panelRect.Width - actionW) / 2,
            _panelRect.Bottom - TGetInt("buy", "margin-bottom", 20) - actionH, actionW, actionH);
        _actionPressedOffset = TGetInt("buy", "pressed-offset", 2);
        _actionDisabledAlpha = Math.Clamp(TGetInt("buy", "disabled-alpha", 110), 0, 255);

        _scrollWidth = TGetInt("scroll", "width", 6);
        _scrollMarginRight = TGetInt("scroll", "margin-right", 6);
        _scrollColor = TGetColor("scroll", "color", Color.FromArgb(0xE8, 0xDC, 0xC0));
        _scrollThumb = TGetColor("scroll", "thumb-color", Color.FromArgb(0xB0, 0x89, 0x68));

        _fontTab = _theme.CreateFont(".shop.tab", 16f);
        _fontBadge = _theme.CreateFont(".shop.price", 13f);
        _fontMoney = _theme.CreateFont(".shop.money", 18f);
        _fontPanelTitle = _theme.CreateFont(".shop.panel", 16f);
        _fontPanel = _theme.CreateFont(".shop.panel", 12f);
        _fontHint = _theme.CreateFont(".shop.panel", 11f);
        _fontTitle = _theme.CreateFont(".shop.logo", 34f);

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(winW, winH);
        DoubleBuffered = true;
        KeyPreview = true;

        _tab = TabDefs[0].Kind;
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        Location = new Point(area.X + (area.Width - Width) / 2, area.Y + (area.Height - Height) / 2);
        ApplyRegion();

        if (_inventory != null) _inventory.Changed += OnInventoryChanged;
    }

    // ===== 主题访问：.{prefix}.* 优先，回落 .shop.* =====

    private string Sel(string tail) => tail.Length == 0 ? _prefix : $".{_prefix}.{tail}";

    private string? TRaw(string tail, string prop) =>
        _theme.Get(Sel(tail), prop) ??
        (tail.Length == 0 || _prefix == "shop" ? null : _theme.Get($".shop.{tail}", prop));

    private int TGetInt(string tail, string prop, int fb) =>
        int.TryParse(TRaw(tail, prop), out var v) ? v : fb;

    private Color TGetColor(string tail, string prop, Color fb) =>
        TRaw(tail, prop) is { } raw ? ParseColor(raw, fb) : fb;

    private Bitmap? TGetImage(string tail, string prop)
    {
        var prefixed = _theme.GetImage(Sel(tail), prop);
        if (prefixed != null || _prefix == "shop") return prefixed;
        return _theme.GetImage($".shop.{tail}", prop);
    }

    private static Color ParseColor(string raw, Color fb)
    {
        // 与 Theme.GetColor 同规则（#RGB/#RRGGBB/#AARRGGBB）
        try
        {
            var hex = raw.Trim().TrimStart('#');
            return hex.Length switch
            {
                3 => Color.FromArgb(255,
                    Convert.ToInt32(new string(hex[0], 2), 16),
                    Convert.ToInt32(new string(hex[1], 2), 16),
                    Convert.ToInt32(new string(hex[2], 2), 16)),
                6 => Color.FromArgb(255,
                    Convert.ToInt32(hex[..2], 16),
                    Convert.ToInt32(hex[2..4], 16),
                    Convert.ToInt32(hex[4..6], 16)),
                8 => Color.FromArgb(
                    Convert.ToInt32(hex[..2], 16),
                    Convert.ToInt32(hex[2..4], 16),
                    Convert.ToInt32(hex[4..6], 16),
                    Convert.ToInt32(hex[6..8], 16)),
                _ => fb
            };
        }
        catch (FormatException) { return fb; }
    }

    // ===== 子类钩子 =====

    /// <summary>分类页签（kind, 显示名），至少一个；首个为默认 tab</summary>
    protected abstract IReadOnlyList<(string Kind, string Label)> TabDefs { get; }

    /// <summary>某分类下的网格条目（按显示顺序）</summary>
    protected abstract List<GridEntry> GetEntriesForTab(string kind);

    /// <summary>详情面板按钮是否可见（如仓库窗 tool 隐藏「使用」）</summary>
    protected abstract bool ActionVisible(GridEntry entry);

    /// <summary>详情面板按钮是否可用（不可用按 disabled-alpha 绘制）</summary>
    protected abstract bool ActionEnabled(GridEntry entry);

    /// <summary>点击详情面板按钮；失败用 SetHint 给出内联提示</summary>
    protected abstract void DoAction(GridEntry entry);

    /// <summary>面板按钮文字（无 buy 图素材时 GDI 自绘）</summary>
    protected virtual string ActionText => "购买";

    /// <summary>标题区文字（无 logo 图素材时绘制，如「仓库」）</summary>
    protected virtual string TitleText => "";

    /// <summary>网格为空时的提示（空串不画）</summary>
    protected virtual string EmptyHint => "";

    /// <summary>详情面板选中条目的信息行（标题之下，逐行居中）</summary>
    protected abstract IReadOnlyList<string> PanelLines(GridEntry entry);

    // ===== 公开状态（调试 API 用） =====

    public string CurrentTab => _tab;
    /// <summary>选中物品 id；条目已消失（如用完）时视为未选中</summary>
    public string? SelectedId => SelectedEntry?.Id;
    public int ScrollOffset => _scroll;
    public string? Hint => _hint;

    /// <summary>当前选中条目（物品可能已消失，消失即视为未选中）</summary>
    protected GridEntry? SelectedEntry =>
        _selectedId == null ? null : VisibleItems().FirstOrDefault(e => e.Id == _selectedId);

    protected void SetHint(string? hint) => _hint = hint;

    /// <summary>切换分类；未知 kind 返回 false</summary>
    public bool SelectTab(string kind)
    {
        if (TabDefs.All(x => !x.Kind.Equals(kind, StringComparison.OrdinalIgnoreCase))) return false;
        if (_tab.Equals(kind, StringComparison.OrdinalIgnoreCase)) return true;
        _tab = TabDefs.First(x => x.Kind.Equals(kind, StringComparison.OrdinalIgnoreCase)).Kind;
        _selectedId = null;
        _scroll = 0;
        _hint = null;
        Invalidate();
        return true;
    }

    /// <summary>选中物品（自动切到其所在分类）；未知 id 返回 false</summary>
    public bool SelectItem(string id)
    {
        foreach (var (kind, _) in TabDefs)
        {
            if (GetEntriesForTab(kind).Any(e => e.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
            {
                SelectTab(kind);
                _selectedId = GetEntriesForTab(kind)
                    .First(e => e.Id.Equals(id, StringComparison.OrdinalIgnoreCase)).Id;
                _hint = null;
                Invalidate();
                return true;
            }
        }
        return false;
    }

    /// <summary>外部数据变化后刷新显示（金钱/仓库数量等）</summary>
    public void RefreshView() => Invalidate();

    /// <summary>滚动网格 delta 像素（自动 clamp）；供 MouseWheel 与调试 API 使用</summary>
    public void ScrollBy(int delta)
    {
        var next = Math.Clamp(_scroll + delta, 0, MaxScroll());
        if (next != _scroll)
        {
            _scroll = next;
            Invalidate();
        }
    }

    private void OnInventoryChanged() => Invalidate();

    // ===== 布局/命中 =====

    private List<GridEntry> VisibleItems() => GetEntriesForTab(_tab);

    private int MaxScroll()
    {
        var count = VisibleItems().Count;
        var rows = (count + _columns - 1) / _columns;
        var contentH = rows * _cellH + Math.Max(0, rows - 1) * _cellSpacing;
        return Math.Max(0, contentH - _gridRect.Height);
    }

    private Rectangle CellRect(int index)
    {
        var col = index % _columns;
        var row = index / _columns;
        return new Rectangle(
            _gridRect.X + col * (_cellW + _cellSpacing),
            _gridRect.Y + row * (_cellH + _cellSpacing) - _scroll,
            _cellW, _cellH);
    }

    private Rectangle TabRect(int i) =>
        new(_tabX + i * (_tabW + _tabSpacing), _tabY, _tabW, _tabH);

    private bool ActionHitVisible() =>
        SelectedEntry is { } e && ActionVisible(e) && ActionEnabled(e);

    private (HitKind kind, string? id) HitTest(Point p)
    {
        if (_closeRect.Contains(p)) return (HitKind.Close, null);
        for (var i = 0; i < TabDefs.Count; i++)
            if (TabRect(i).Contains(p)) return (HitKind.Tab, TabDefs[i].Kind);
        if (ActionHitVisible() && _actionRect.Contains(p)) return (HitKind.Action, null);
        if (_gridRect.Contains(p))
        {
            var items = VisibleItems();
            for (var i = 0; i < items.Count; i++)
                if (CellRect(i).Contains(p)) return (HitKind.Cell, items[i].Id);
        }
        return (HitKind.None, null);
    }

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
        var (kind, id) = HitTest(e.Location);
        if (kind != _hoverKind || id != _hoverId)
        {
            _hoverKind = kind;
            _hoverId = id;
            Cursor = kind == HitKind.None ? Cursors.Default : Cursors.Hand;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        var (kind, _) = HitTest(e.Location);
        if (kind == HitKind.Action)
        {
            _actionPressed = true;
            Invalidate();
        }
        else if (kind == HitKind.None)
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
        var wasPressed = _actionPressed;
        _actionPressed = false;
        var (kind, id) = HitTest(e.Location);
        switch (kind)
        {
            case HitKind.Close:
                Close();
                return;
            case HitKind.Tab when id != null:
                SelectTab(id);
                break;
            case HitKind.Cell when id != null:
                SelectItem(id);
                break;
            case HitKind.Action when wasPressed:
                if (SelectedEntry is { } entry)
                {
                    DoAction(entry);
                    Invalidate();
                }
                break;
        }
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        ScrollBy(-Math.Sign(e.Delta) * (_cellH / 2));
    }

    private Bitmap? IconOf(GridEntry entry)
    {
        if (_icons.TryGetValue(entry.Id, out var cached)) return cached;
        Bitmap? bmp = null;
        if (entry.IconPath != null && File.Exists(entry.IconPath))
        {
            try { bmp = new Bitmap(entry.IconPath); }
            catch (Exception ex) { DebugLog.Error("itemgrid", $"图标加载失败 [{entry.Id}]: {ex.Message}"); }
        }
        _icons[entry.Id] = bmp;
        return bmp;
    }

    private void ApplyRegion()
    {
        using var path = Gdi.Rounded(new Rectangle(0, 0, Width, Height), _corner);
        Region?.Dispose();
        Region = new Region(path);
    }

    // ===== 绘制 =====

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

        DrawTitle(g);
        DrawMoney(g);
        DrawClose(g);
        DrawTabs(g);
        DrawGrid(g);
        DrawPanel(g);
    }

    private void DrawTitle(Graphics g)
    {
        if (_logo != null)
        {
            g.DrawImage(_logo, _logoRect, new Rectangle(0, 0, _logo.Width, _logo.Height), GraphicsUnit.Pixel);
        }
        else if (TitleText.Length > 0)
        {
            using var brush = new SolidBrush(_textColor);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(TitleText, _fontTitle, brush, _logoRect, fmt);
        }
    }

    private void DrawMoney(Graphics g)
    {
        using var path = Gdi.Rounded(_moneyRect, _moneyRadius);
        using var brush = new SolidBrush(_moneyBg);
        using var pen = new Pen(_moneyBorder, 2);
        g.FillPath(brush, path);
        g.DrawPath(pen, path);
        using var textBrush = new SolidBrush(_moneyFg);
        using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString($"金钱: {_stats.Money}", _fontMoney, textBrush, _moneyRect, fmt);
    }

    private void DrawClose(Graphics g)
    {
        var color = _hoverKind == HitKind.Close ? _closeHover : _closeColor;
        using var pen = new Pen(color, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        var m = 10;
        g.DrawLine(pen, _closeRect.X + m, _closeRect.Y + m, _closeRect.Right - m, _closeRect.Bottom - m);
        g.DrawLine(pen, _closeRect.Right - m, _closeRect.Y + m, _closeRect.X + m, _closeRect.Bottom - m);
    }

    private void DrawTabs(Graphics g)
    {
        using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        for (var i = 0; i < TabDefs.Count; i++)
        {
            var rect = TabRect(i);
            var active = TabDefs[i].Kind.Equals(_tab, StringComparison.OrdinalIgnoreCase);
            using var path = Gdi.Rounded(rect, _tabRadius);
            using var brush = new SolidBrush(active ? _tabActiveBg : _tabBg);
            g.FillPath(brush, path);
            using var textBrush = new SolidBrush(active ? _tabActiveFg : _tabFg);
            g.DrawString(TabDefs[i].Label, _fontTab, textBrush, rect, fmt);
        }
    }

    private void DrawGrid(Graphics g)
    {
        var items = VisibleItems();
        if (items.Count == 0 && EmptyHint.Length > 0)
        {
            using var hintBrush = new SolidBrush(_hintColor);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(EmptyHint, _fontPanelTitle, hintBrush, _gridRect, fmt);
            return;
        }

        var oldClip = g.Clip;
        g.SetClip(_gridRect);
        using var badgeFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        for (var i = 0; i < items.Count; i++)
        {
            var rect = CellRect(i);
            if (rect.Bottom < _gridRect.Y || rect.Y > _gridRect.Bottom) continue;
            var entry = items[i];
            var hovered = _hoverKind == HitKind.Cell && _hoverId == entry.Id;
            var selected = _selectedId == entry.Id;

            using (var path = Gdi.Rounded(rect, _cellRadius))
            {
                using var brush = new SolidBrush(hovered ? _cellHoverBg : _cellBg);
                g.FillPath(brush, path);
                using var pen = new Pen(selected ? _cellSelectedBorder : _cellBorder, selected ? 3 : 1);
                g.DrawPath(pen, path);
            }

            var iconX = rect.X + (rect.Width - _iconSize) / 2;
            var iconY = rect.Y + 12;
            var shadowRect = new Rectangle(
                rect.X + rect.Width / 2 - (int)(_iconSize * 0.4f),
                iconY + _iconSize - _shadowH / 2,
                (int)(_iconSize * 0.8f), _shadowH);
            using (var shadowBrush = new SolidBrush(_shadowColor))
                g.FillEllipse(shadowBrush, shadowRect);

            var icon = IconOf(entry);
            if (icon != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(icon, new Rectangle(iconX, iconY, _iconSize, _iconSize),
                    new Rectangle(0, 0, icon.Width, icon.Height), GraphicsUnit.Pixel);
                g.InterpolationMode = InterpolationMode.Default;
            }
            else
            {
                using var phPen = new Pen(_cellBorder, 2) { DashStyle = DashStyle.Dash };
                g.DrawRectangle(phPen, iconX, iconY, _iconSize, _iconSize);
            }

            var badgeRect = new Rectangle(rect.X + (rect.Width - _badgeW) / 2,
                rect.Bottom - _badgeH - 10, _badgeW, _badgeH);
            using (var path = Gdi.Rounded(badgeRect, _badgeRadius))
            using (var brush = new SolidBrush(_badgeBg))
                g.FillPath(brush, path);
            using (var textBrush = new SolidBrush(_badgeFg))
                g.DrawString(entry.Badge, _fontBadge, textBrush, badgeRect, badgeFmt);
        }
        g.Clip = oldClip;

        DrawScrollBar(g);
    }

    private void DrawScrollBar(Graphics g)
    {
        var max = MaxScroll();
        if (max <= 0) return;
        var track = new Rectangle(_gridRect.Right + _scrollMarginRight, _gridRect.Y,
            _scrollWidth, _gridRect.Height);
        using (var trackPath = Gdi.Rounded(track, _scrollWidth / 2))
        using (var trackBrush = new SolidBrush(_scrollColor))
            g.FillPath(trackBrush, trackPath);

        var count = VisibleItems().Count;
        var rows = (count + _columns - 1) / _columns;
        var contentH = rows * _cellH + Math.Max(0, rows - 1) * _cellSpacing;
        var thumbH = Math.Max(24, track.Height * _gridRect.Height / contentH);
        var thumbY = track.Y + (track.Height - thumbH) * _scroll / max;
        var thumb = new Rectangle(track.X, thumbY, track.Width, thumbH);
        using var thumbPath = Gdi.Rounded(thumb, _scrollWidth / 2);
        using var thumbBrush = new SolidBrush(_scrollThumb);
        g.FillPath(thumbBrush, thumbPath);
    }

    private void DrawPanel(Graphics g)
    {
        using (var path = Gdi.Rounded(_panelRect, _panelRadius))
        {
            using var brush = new SolidBrush(_panelBg);
            using var pen = new Pen(_panelBorder, 2);
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }

        using (var path = Gdi.Rounded(_previewRect, _previewRadius))
        using (var brush = new SolidBrush(_previewBg))
            g.FillPath(brush, path);

        using var centerFmt = new StringFormat
        {
            Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap
        };

        var entry = SelectedEntry;
        var y = _previewRect.Bottom + 8;
        if (entry == null)
        {
            using var hintBrush = new SolidBrush(_hintColor);
            g.DrawString("选中物品", _fontPanelTitle, hintBrush, _previewRect, centerFmt);
        }
        else
        {
            var icon = IconOf(entry);
            if (icon != null)
            {
                var size = _previewIconSize;
                var rect = new Rectangle(_previewRect.X + (_previewRect.Width - size) / 2,
                    _previewRect.Y + (_previewRect.Height - size) / 2, size, size);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(icon, rect, new Rectangle(0, 0, icon.Width, icon.Height), GraphicsUnit.Pixel);
                g.InterpolationMode = InterpolationMode.Default;
            }

            var textWidth = _panelRect.Width - _panelPad * 2;
            var textX = _panelRect.X + _panelPad;
            using var textBrush = new SolidBrush(_textColor);
            g.DrawString(entry.Title, _fontPanelTitle, textBrush,
                new Rectangle(textX, y, textWidth, 26), centerFmt);
            y += 30;
            foreach (var line in PanelLines(entry))
            {
                g.DrawString(line, _fontPanel, textBrush,
                    new Rectangle(textX, y, textWidth, 20), centerFmt);
                y += 22;
            }

            // 描述：按钮上方的固定槽位（顶对齐），12px hint 色居中
            if (entry.Desc is { Length: > 0 } desc)
            {
                var descLines = WrapDescription(desc);
                var descTop = _actionRect.Y - 26 - 4 - DescMaxLines * DescLineHeight;
                using var descBrush = new SolidBrush(_descColor);
                for (var i = 0; i < descLines.Count; i++)
                    g.DrawString(descLines[i], _fontPanel, descBrush,
                        new Rectangle(textX, descTop + i * DescLineHeight, textWidth, 20), centerFmt);
            }
        }

        if (_hint != null)
        {
            using var hintBrush = new SolidBrush(_hintColor);
            var hintRect = new Rectangle(_panelRect.X + _panelPad, _actionRect.Y - 26,
                _panelRect.Width - _panelPad * 2, 22);
            g.DrawString(_hint, _fontHint, hintBrush, hintRect, centerFmt);
        }

        DrawActionButton(g, entry);
    }

    /// <summary>描述换行：按显示宽度单位（全角=1，半角=0.5）每行最多 10 单位、
    /// 最多 3 行；超出在第 3 行末截断加「…」。避头点：行首标点挤压到上一行（允许上一行微超）</summary>
    protected static List<string> WrapDescription(string text)
    {
        const string noLineStart = "，。、；：？！）】》」』…”’~";
        var lines = new List<string>();
        var sb = new System.Text.StringBuilder();
        double units = 0;
        foreach (var c in text.Where(c => c is not ('\n' or '\r')))
        {
            // 0x2E80 起为 CJK 部首/假名/表意文字/全角区，近似按全角计
            var u = c < 0x2E80 ? 0.5 : 1.0;
            if (units + u > DescMaxUnitsPerLine && sb.Length > 0 && !noLineStart.Contains(c))
            {
                lines.Add(sb.ToString());
                sb.Clear();
                units = 0;
                if (lines.Count == DescMaxLines)
                {
                    lines[^1] = lines[^1].TrimEnd() + "…";
                    return lines;
                }
            }
            sb.Append(c);
            units += u;
        }
        if (sb.Length > 0) lines.Add(sb.ToString());
        return lines;
    }

    private void DrawActionButton(Graphics g, GridEntry? entry)
    {
        if (entry == null || !ActionVisible(entry)) return;
        var enabled = ActionEnabled(entry);
        var rect = _actionRect;
        var pressed = _actionPressed && _hoverKind == HitKind.Action;
        if (pressed) rect.Offset(0, _actionPressedOffset);

        if (_actionImage != null)
        {
            if (enabled)
            {
                g.DrawImage(_actionImage, rect,
                    new Rectangle(0, 0, _actionImage.Width, _actionImage.Height), GraphicsUnit.Pixel);
                if (pressed)
                {
                    using var path = Gdi.Rounded(rect, 16);
                    using var hi = new SolidBrush(Color.FromArgb(40, 255, 255, 255));
                    g.FillPath(hi, path);
                }
            }
            else
            {
                DrawImageAlpha(g, _actionImage, rect, _actionDisabledAlpha);
            }
        }
        else
        {
            using var path = Gdi.Rounded(rect, 16);
            using var brush = new SolidBrush(enabled ? _tabActiveBg : _cellBorder);
            g.FillPath(brush, path);
            if (pressed && enabled)
            {
                using var hi = new SolidBrush(Color.FromArgb(40, 255, 255, 255));
                g.FillPath(hi, path);
            }
            using var textBrush = new SolidBrush(Color.White);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(ActionText, _fontTab, textBrush, rect, fmt);
        }
    }

    private static void DrawImageAlpha(Graphics g, Bitmap img, Rectangle dest, int alpha)
    {
        using var attrs = new System.Drawing.Imaging.ImageAttributes();
        var matrix = new System.Drawing.Imaging.ColorMatrix { Matrix33 = alpha / 255f };
        attrs.SetColorMatrix(matrix);
        g.DrawImage(img, dest, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, attrs);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        if (_inventory != null) _inventory.Changed -= OnInventoryChanged;
        foreach (var bmp in _icons.Values) bmp?.Dispose();
        _icons.Clear();
        _fontTab.Dispose(); _fontBadge.Dispose(); _fontMoney.Dispose();
        _fontPanelTitle.Dispose(); _fontPanel.Dispose(); _fontHint.Dispose(); _fontTitle.Dispose();
        _theme.Dispose();
    }
}
