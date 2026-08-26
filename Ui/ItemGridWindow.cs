using System.Drawing.Drawing2D;
using desq.Core;

namespace desq.Ui;

/// <summary>
/// Item grid window base class: shared by shop window / inventory window (see the ref/shop_icon_ui preview image).
/// Unlike floating windows, this is an interactive window that <b>takes focus</b>: tab categories + 5-column grid + wheel scrolling + right detail panel.
/// All styles come from theme.css: <c>.{prefix}.*</c> selectors are read first, falling back to <c>.shop.*</c> when missing,
/// so a new window only needs to configure the differences (e.g. .inventory.title) to reuse the full shop style.
/// </summary>
public abstract class ItemGridWindow : Form
{
    /// <summary>Effect name → display name (resolved per language; not cached statically to avoid locking in the language)</summary>
    protected static string EffectLabel(string name) =>
        I18n.TextOr("stat." + name, name);

    /// <summary>Grid entry: badge (price/count) and effect summary are shown in the panel; Desc is the panel description (optional)</summary>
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

    // Layout (parsed from theme at construction time)
    private readonly int _corner, _borderWidth;
    private readonly Color _bg, _borderColor, _textColor;
    private readonly Rectangle _logoRect, _moneyRect, _closeRect, _gridRect, _panelRect, _previewRect, _actionRect;
    private readonly int _tabX, _tabY, _tabW, _tabH, _tabSpacing, _tabRadius;
    private readonly Color _tabBg, _tabFg, _tabActiveBg, _tabActiveFg;
    private readonly int _columns, _cellW, _cellH, _cellSpacing, _cellRadius, _iconSize, _shadowH;
    private readonly Color _cellBg, _cellBorder, _cellHoverBg, _cellSelectedBorder, _shadowColor;
    private readonly int _badgeW, _badgeH, _badgeRadius;
    private readonly Color _badgeBg, _badgeFg;
    private readonly int _panelPad, _panelRadius, _previewIconSize, _previewRadius;
    private readonly Color _panelBg, _panelBorder, _previewBg, _hintColor, _descColor;

    // Description layout is tiered by language: CJK (zh/ja/ko) wraps by full-width units (10 units × 3 lines × 20px);
    // Latin scripts break words by actual pixel measurement (4 lines × 18px, never overflowing the panel text area under any font/DPI)
    private const int DescMaxUnitsPerLine = 10;
    private readonly bool _descCjk;
    private readonly int _descMaxLines;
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

        // Title area drawn purely with styles (TitleText; font/color come from the .logo selector)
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

        // Description area: fixed slot above the button; layout budget tiered by language (CJK/Latin)
        _descCjk = I18n.Lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ||
                   I18n.Lang.StartsWith("ja", StringComparison.OrdinalIgnoreCase) ||
                   I18n.Lang.StartsWith("ko", StringComparison.OrdinalIgnoreCase);
        _descMaxLines = _descCjk ? 3 : 4;
        _descColor = TGetColor("desc", "color", _hintColor);

        // Button drawn purely with styles (ActionText self-drawn via GDI; the .buy selector provides geometry/press parameters)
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

    // ===== Theme access: .{prefix}.* first, falling back to .shop.* =====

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
        // Same rules as Theme.GetColor (#RGB/#RRGGBB/#AARRGGBB)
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

    // ===== Subclass hooks =====

    /// <summary>Category tabs (kind, display name), at least one; the first is the default tab</summary>
    protected abstract IReadOnlyList<(string Kind, string Label)> TabDefs { get; }

    /// <summary>Grid entries under a category (in display order)</summary>
    protected abstract List<GridEntry> GetEntriesForTab(string kind);

    /// <summary>Whether the detail panel button is visible (e.g. the inventory window hides "Use" for tool)</summary>
    protected abstract bool ActionVisible(GridEntry entry);

    /// <summary>Whether the detail panel button is enabled (disabled buttons are drawn with disabled-alpha)</summary>
    protected abstract bool ActionEnabled(GridEntry entry);

    /// <summary>Detail panel button clicked; on failure use SetHint to show an inline hint</summary>
    protected abstract void DoAction(GridEntry entry);

    /// <summary>Panel button text (self-drawn via GDI when no buy image asset exists)</summary>
    protected virtual string ActionText => I18n.T("shop.action_buy");

    /// <summary>Title area text (drawn when no logo image asset exists, e.g. "Inventory")</summary>
    protected virtual string TitleText => "";

    /// <summary>Hint shown when the grid is empty (empty string draws nothing)</summary>
    protected virtual string EmptyHint => "";

    /// <summary>Info lines of the selected entry in the detail panel (below the title, each line centered)</summary>
    protected abstract IReadOnlyList<string> PanelLines(GridEntry entry);

    // ===== Public state (for the debug API) =====

    public string CurrentTab => _tab;
    /// <summary>Selected item id; treated as unselected when the entry has disappeared (e.g. used up)</summary>
    public string? SelectedId => SelectedEntry?.Id;
    public int ScrollOffset => _scroll;
    public string? Hint => _hint;

    /// <summary>Currently selected entry (the item may have disappeared; disappearance means unselected)</summary>
    protected GridEntry? SelectedEntry =>
        _selectedId == null ? null : VisibleItems().FirstOrDefault(e => e.Id == _selectedId);

    protected void SetHint(string? hint) => _hint = hint;

    /// <summary>Switch category; returns false for unknown kind</summary>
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

    /// <summary>Select an item (auto-switches to its category); returns false for unknown id</summary>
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

    /// <summary>Refresh the display after external data changes (money/inventory counts, etc.)</summary>
    public void RefreshView() => Invalidate();

    /// <summary>Scroll the grid by delta pixels (auto-clamped); used by MouseWheel and the debug API</summary>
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

    // ===== Layout/hit testing =====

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
            catch (Exception ex) { DebugLog.Error("itemgrid", I18n.T("log.itemgrid.icon_failed", entry.Id, ex.Message)); }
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

    // ===== Drawing =====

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
        if (TitleText.Length > 0)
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
        g.DrawString(I18n.T("grid.money", _stats.Money), _fontMoney, textBrush, _moneyRect, fmt);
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
            g.DrawString(I18n.T("panel.select_hint"), _fontPanelTitle, hintBrush, _previewRect, centerFmt);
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
            // Line pitch follows the font's actual line height (DPI-scaling safe): ascenders/descenders of adjacent lines never clash
            var panelLineH = (int)Math.Ceiling(_fontPanel.GetHeight(g));
            var panelLinePitch = panelLineH + 2;
            g.DrawString(entry.Title, _fontPanelTitle, textBrush,
                new Rectangle(textX, y, textWidth, (int)Math.Ceiling(_fontPanelTitle.GetHeight(g)) + 6), centerFmt);
            y += 30;
            foreach (var line in PanelLines(entry))
            {
                g.DrawString(line, _fontPanel, textBrush,
                    new Rectangle(textX, y, textWidth, panelLineH + 6), centerFmt);
                y += panelLinePitch;
            }

            // Description: flows after the info lines (start position = end of info lines + 10px);
            // line count/language tier only affects wrapping; position never overlaps info lines/button; drawn centered in hint color
            if (entry.Desc is { Length: > 0 } desc)
            {
                var descLines = _descCjk
                    ? WrapDescription(desc)
                    : WrapDescriptionMeasured(desc, g, _fontPanel, textWidth);
                // Line pitch = font's actual line height + 2 (DPI safe); rect height = line height + 6 (top-aligned),
                // so descenders of g/p/y are not clipped and do not overlap the next line
                var descPitch = panelLinePitch;
                var descTop = y + 10;
                var descRectH = panelLineH + 6;
                using var descBrush = new SolidBrush(_descColor);
                for (var i = 0; i < descLines.Count; i++)
                    g.DrawString(descLines[i], _fontPanel, descBrush,
                        new Rectangle(textX, descTop + i * descPitch, textWidth, descRectH), centerFmt);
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

    /// <summary>Description wrapping: by display-width units (full-width=1, half-width=0.5); line budget/line count follow the language tier (fixed at construction);
    /// overflow is truncated at the end of the last line with "...". Kinsoku: line-start punctuation is squeezed back onto the previous line (the previous line may slightly exceed);
    /// English text preferentially breaks at the last in-line space (no word splitting); leading spaces are dropped</summary>
    protected List<string> WrapDescription(string text)
    {
        const string noLineStart = "，。、；：？！）】》」』…”’~";
        var lines = new List<string>();
        var sb = new System.Text.StringBuilder();
        double units = 0;
        foreach (var c in text.Where(c => c is not ('\n' or '\r')))
        {
            // 0x2E80 and above are CJK radicals/kana/ideographs/full-width ranges, approximated as full-width
            var u = c < 0x2E80 ? 0.5 : 1.0;
            if (units + u > DescMaxUnitsPerLine && sb.Length > 0)
            {
                if (c == ' ')
                    continue; // break at line end; drop this space
                if (noLineStart.Contains(c))
                {
                    sb.Append(c); // kinsoku: squeeze the punctuation back onto the previous line
                    lines.Add(sb.ToString());
                    sb.Clear();
                }
                else
                {
                    var s = sb.ToString();
                    var lastSpace = s.LastIndexOf(' ');
                    if (lastSpace > 0)
                    {
                        lines.Add(s[..lastSpace]);
                        sb.Clear();
                        sb.Append(s[(lastSpace + 1)..]);
                    }
                    else
                    {
                        lines.Add(s);
                        sb.Clear();
                    }
                    sb.Append(c);
                }
                units = sb.ToString().Sum(ch => ch < 0x2E80 ? 0.5 : 1.0);
                if (lines.Count == _descMaxLines)
                {
                    lines[^1] = lines[^1].TrimEnd() + "…";
                    return lines;
                }
                continue;
            }
            sb.Append(c);
            units += u;
        }
        if (sb.Length > 0) lines.Add(sb.ToString());
        return lines;
    }

    /// <summary>Latin-script description wrapping: greedy word breaking by actual rendered pixels (space boundaries);
    /// when exceeding the line count, the last line is pixel-truncated with "...". Overlong words are hard-broken (rare; prevents infinite loops)</summary>
    private List<string> WrapDescriptionMeasured(string text, Graphics g, Font font, int maxWidth)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var lines = new List<string>();
        var sb = new System.Text.StringBuilder();
        foreach (var word in words)
        {
            var candidate = sb.Length == 0 ? word : sb + " " + word;
            if (sb.Length == 0 || g.MeasureString(candidate, font).Width <= maxWidth)
            {
                sb.Clear();
                sb.Append(candidate);
                continue;
            }
            lines.Add(sb.ToString());
            sb.Clear();
            sb.Append(word);
        }
        if (sb.Length > 0) lines.Add(sb.ToString());
        if (lines.Count <= _descMaxLines) return lines;
        var kept = lines.Take(_descMaxLines).ToList();
        var last = kept[^1];
        while (last.Contains(' ') &&
               g.MeasureString(last + "…", font).Width > maxWidth)
            last = last[..last.LastIndexOf(' ')];
        kept[^1] = last.TrimEnd() + "…";
        return kept;
    }

    private void DrawActionButton(Graphics g, GridEntry? entry)
    {
        if (entry == null || !ActionVisible(entry)) return;
        var enabled = ActionEnabled(entry);
        var rect = _actionRect;
        var pressed = _actionPressed && _hoverKind == HitKind.Action;
        if (pressed) rect.Offset(0, _actionPressedOffset);

        // Disabled button is drawn as a whole at disabled-alpha translucency
        using var path = Gdi.Rounded(rect, 16);
        var bg = enabled ? _tabActiveBg : _cellBorder;
        using var brush = new SolidBrush(enabled
            ? bg
            : Color.FromArgb(_actionDisabledAlpha, bg));
        g.FillPath(brush, path);
        if (pressed && enabled)
        {
            using var hi = new SolidBrush(Color.FromArgb(40, 255, 255, 255));
            g.FillPath(hi, path);
        }
        using var textBrush = new SolidBrush(enabled
            ? Color.White
            : Color.FromArgb(_actionDisabledAlpha, Color.White));
        using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(ActionText, _fontTab, textBrush, rect, fmt);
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
