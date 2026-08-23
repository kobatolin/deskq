using System.Drawing.Drawing2D;
using desq.Core;

namespace desq.Ui;

/// <summary>
/// 商店窗口：主题化自绘交互窗口（与普通悬浮窗不同，需要焦点）。
/// 布局/颜色/素材全部来自 themes/&lt;ui_theme&gt;/theme.css 的 shop.* 选择器，
/// 物品图标来自 ShopItemDef.IconPath（assets/item/&lt;kind&gt;/&lt;id&gt;/icon.png）。
/// </summary>
public sealed class ShopWindow : Form
{
    private static readonly (string Kind, string Label)[] Tabs =
        { ("food", "食物"), ("gift", "礼物"), ("tool", "道具") };

    private static readonly Dictionary<string, string> EffectLabels = new()
    {
        ["energy"] = "体力", ["mood"] = "心情", ["favorability"] = "好感",
        ["exp"] = "经验", ["money"] = "金钱"
    };

    private readonly ShopService _shop;
    private readonly Stats _stats;
    private readonly Inventory _inventory;
    private readonly Theme _theme;
    private readonly Dictionary<string, Bitmap?> _icons = new(StringComparer.OrdinalIgnoreCase);

    private string _tab = "food";
    private ShopItemDef? _selected;
    private int _scroll;
    private string? _hint;

    // 命中状态
    private enum HitKind { None, Close, Tab, Cell, Buy }
    private HitKind _hoverKind;
    private string? _hoverId; // tab kind 或 item id
    private bool _buyPressed;
    private bool _dragging;
    private Point _dragOffset;

    // 布局（构造时从 theme 解析）
    private readonly Size _winSize;
    private readonly int _corner, _borderWidth;
    private readonly Color _bg, _borderColor, _textColor;
    private readonly Rectangle _logoRect, _moneyRect, _closeRect, _gridRect, _panelRect, _previewRect, _buyRect;
    private readonly Bitmap? _logo, _buyImage;
    private readonly int _tabX, _tabY, _tabW, _tabH, _tabSpacing, _tabRadius;
    private readonly Color _tabBg, _tabFg, _tabActiveBg, _tabActiveFg;
    private readonly int _columns, _cellW, _cellH, _cellSpacing, _cellRadius, _iconSize, _shadowH;
    private readonly Color _cellBg, _cellBorder, _cellHoverBg, _cellSelectedBorder, _shadowColor;
    private readonly int _priceW, _priceH, _priceRadius;
    private readonly Color _priceBg, _priceFg;
    private readonly int _panelPad, _panelRadius, _previewIconSize, _previewRadius;
    private readonly Color _panelBg, _panelBorder, _previewBg, _hintColor;
    private readonly int _buyPressedOffset, _buyDisabledAlpha;
    private readonly int _scrollWidth, _scrollMarginRight;
    private readonly Color _scrollColor, _scrollThumb;
    private readonly Color _moneyBg, _moneyBorder, _moneyFg;
    private readonly int _moneyRadius;
    private readonly Color _closeColor, _closeHover;
    private readonly Font _fontTab, _fontPrice, _fontMoney, _fontPanelTitle, _fontPanel, _fontHint;

    public ShopWindow(ShopService shop, Stats stats, Inventory inventory, ThemeManager themes, string themeName)
    {
        _shop = shop;
        _stats = stats;
        _inventory = inventory;
        _theme = themes.Load(themeName);
        var t = _theme;

        _winSize = new Size(t.GetInt("shop", "width", 1280), t.GetInt("shop", "height", 640));
        _corner = t.GetInt("shop", "corner-radius", 24);
        _borderWidth = t.GetInt("shop", "border-width", 4);
        _bg = t.GetColor("shop", "background-color", Color.FromArgb(0xFB, 0xF3, 0xE4));
        _borderColor = t.GetColor("shop", "border-color", Color.FromArgb(0x8B, 0x6B, 0x3D));
        _textColor = t.GetColor("shop", "color", Color.FromArgb(0x5A, 0x4A, 0x32));

        _logo = t.GetImage(".shop.logo", "image");
        _logoRect = new Rectangle(t.GetInt(".shop.logo", "x", 36), t.GetInt(".shop.logo", "y", 24),
            t.GetInt(".shop.logo", "width", 300), t.GetInt(".shop.logo", "height", 100));

        _moneyRect = new Rectangle(t.GetInt(".shop.money", "x", 1000), t.GetInt(".shop.money", "y", 36),
            t.GetInt(".shop.money", "width", 240), t.GetInt(".shop.money", "height", 56));
        _moneyBg = t.GetColor(".shop.money", "background-color", Color.FromArgb(0xFF, 0xF8, 0xEC));
        _moneyBorder = t.GetColor(".shop.money", "border-color", Color.FromArgb(0xC9, 0xA2, 0x27));
        _moneyFg = t.GetColor(".shop.money", "color", Color.FromArgb(0x7A, 0x5C, 0x2E));
        _moneyRadius = t.GetInt(".shop.money", "corner-radius", 16);

        var closeSize = t.GetInt(".shop.close", "size", 32);
        _closeRect = new Rectangle(t.GetInt(".shop.close", "x", 1232), t.GetInt(".shop.close", "y", 20),
            closeSize, closeSize);
        _closeColor = t.GetColor(".shop.close", "color", Color.FromArgb(0xB0, 0x89, 0x68));
        _closeHover = t.GetColor(".shop.close", "hover-color", Color.FromArgb(0xE7, 0x6F, 0x51));

        _tabX = t.GetInt(".shop.tab", "x", 60); _tabY = t.GetInt(".shop.tab", "y", 150);
        _tabW = t.GetInt(".shop.tab", "width", 150); _tabH = t.GetInt(".shop.tab", "height", 52);
        _tabSpacing = t.GetInt(".shop.tab", "spacing", 16);
        _tabRadius = t.GetInt(".shop.tab", "corner-radius", 14);
        _tabBg = t.GetColor(".shop.tab", "background-color", Color.FromArgb(0xF3, 0xE5, 0xC8));
        _tabFg = t.GetColor(".shop.tab", "color", Color.FromArgb(0x7A, 0x5C, 0x2E));
        _tabActiveBg = t.GetColor(".shop.tab", "active-background", Color.FromArgb(0xF4, 0xA2, 0x59));
        _tabActiveFg = t.GetColor(".shop.tab", "active-color", Color.White);

        _gridRect = new Rectangle(t.GetInt(".shop.grid", "x", 60), t.GetInt(".shop.grid", "y", 222),
            t.GetInt(".shop.grid", "width", 890), t.GetInt(".shop.grid", "height", 380));
        _columns = Math.Max(1, t.GetInt(".shop.grid", "columns", 5));
        _cellW = t.GetInt(".shop.grid", "cell-width", 160);
        _cellH = t.GetInt(".shop.grid", "cell-height", 170);
        _cellSpacing = t.GetInt(".shop.grid", "spacing", 20);
        _cellRadius = t.GetInt(".shop.cell", "corner-radius", 14);
        _iconSize = t.GetInt(".shop.cell", "icon-size", 96);
        _shadowH = t.GetInt(".shop.cell", "shadow-height", 10);
        _cellBg = t.GetColor(".shop.cell", "background-color", Color.FromArgb(0xFF, 0xF8, 0xEC));
        _cellBorder = t.GetColor(".shop.cell", "border-color", Color.FromArgb(0xE0, 0xCF, 0xA8));
        _cellHoverBg = t.GetColor(".shop.cell", "hover-background", Color.FromArgb(0xFD, 0xEF, 0xD8));
        _cellSelectedBorder = t.GetColor(".shop.cell", "selected-border", Color.FromArgb(0xF4, 0xA2, 0x59));
        _shadowColor = t.GetColor(".shop.cell", "shadow-color", Color.FromArgb(0x33, 0x3C, 0x2A, 0x14));

        _priceW = t.GetInt(".shop.price", "width", 110); _priceH = t.GetInt(".shop.price", "height", 34);
        _priceRadius = t.GetInt(".shop.price", "corner-radius", 17);
        _priceBg = t.GetColor(".shop.price", "background-color", Color.FromArgb(0xF3, 0xE5, 0xC8));
        _priceFg = t.GetColor(".shop.price", "color", Color.FromArgb(0x7A, 0x5C, 0x2E));

        _panelRect = new Rectangle(t.GetInt(".shop.panel", "x", 980), t.GetInt(".shop.panel", "y", 150),
            t.GetInt(".shop.panel", "width", 260), t.GetInt(".shop.panel", "height", 452));
        _panelPad = t.GetInt(".shop.panel", "padding", 20);
        _panelRadius = t.GetInt(".shop.panel", "corner-radius", 16);
        _panelBg = t.GetColor(".shop.panel", "background-color", Color.FromArgb(0xFF, 0xF8, 0xEC));
        _panelBorder = t.GetColor(".shop.panel", "border-color", Color.FromArgb(0xE0, 0xCF, 0xA8));
        _hintColor = t.GetColor(".shop.panel", "hint-color", Color.FromArgb(0xB0, 0x89, 0x68));
        _previewRect = new Rectangle(_panelRect.X + _panelPad, _panelRect.Y + _panelPad,
            _panelRect.Width - _panelPad * 2, t.GetInt(".shop.preview", "height", 180));
        _previewIconSize = t.GetInt(".shop.preview", "icon-size", 150);
        _previewRadius = t.GetInt(".shop.preview", "corner-radius", 12);
        _previewBg = t.GetColor(".shop.preview", "background-color", Color.FromArgb(0xFB, 0xF3, 0xE4));

        _buyImage = t.GetImage(".shop.buy", "image");
        var buyW = t.GetInt(".shop.buy", "width", 220);
        var buyH = t.GetInt(".shop.buy", "height", 81);
        _buyRect = new Rectangle(_panelRect.X + (_panelRect.Width - buyW) / 2,
            _panelRect.Bottom - _panelPad - buyH, buyW, buyH);
        _buyPressedOffset = t.GetInt(".shop.buy", "pressed-offset", 2);
        _buyDisabledAlpha = Math.Clamp(t.GetInt(".shop.buy", "disabled-alpha", 110), 0, 255);

        _scrollWidth = t.GetInt(".shop.scroll", "width", 6);
        _scrollMarginRight = t.GetInt(".shop.scroll", "margin-right", 6);
        _scrollColor = t.GetColor(".shop.scroll", "color", Color.FromArgb(0xE8, 0xDC, 0xC0));
        _scrollThumb = t.GetColor(".shop.scroll", "thumb-color", Color.FromArgb(0xB0, 0x89, 0x68));

        _fontTab = t.CreateFont(".shop.tab", 16f);
        _fontPrice = t.CreateFont(".shop.price", 13f);
        _fontMoney = t.CreateFont(".shop.money", 18f);
        _fontPanelTitle = t.CreateFont(".shop.panel", 16f);
        _fontPanel = t.CreateFont(".shop.panel", 12f);
        _fontHint = t.CreateFont(".shop.panel", 11f);

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Size = _winSize;
        DoubleBuffered = true;
        KeyPreview = true;

        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        Location = new Point(area.X + (area.Width - Width) / 2, area.Y + (area.Height - Height) / 2);
        ApplyRegion();
    }

    /// <summary>当前分类 kind（food/gift/tool）</summary>
    public string CurrentTab => _tab;
    /// <summary>当前选中物品 id（未选中为 null）</summary>
    public string? SelectedId => _selected?.Id;
    /// <summary>网格滚动像素偏移</summary>
    public int ScrollOffset => _scroll;
    /// <summary>面板内联提示（如金钱不足），无则 null</summary>
    public string? Hint => _hint;
    /// <summary>选中物品在仓库中的数量（未选中为 null），供调试 API 验证</summary>
    public int? SelectedInventoryCount => _selected == null ? null : _inventory.Count(_selected.Id);

    /// <summary>切换分类；未知 kind 返回 false</summary>
    public bool SelectTab(string kind)
    {
        if (Tabs.All(x => !x.Kind.Equals(kind, StringComparison.OrdinalIgnoreCase))) return false;
        if (_tab.Equals(kind, StringComparison.OrdinalIgnoreCase)) return true;
        _tab = kind.ToLowerInvariant();
        _selected = null;
        _scroll = 0;
        _hint = null;
        Invalidate();
        return true;
    }

    /// <summary>选中物品（自动切到其所在分类）；未知 id 返回 false</summary>
    public bool SelectItem(string id)
    {
        var def = _shop.Find(id);
        if (def == null) return false;
        SelectTab(def.Kind);
        _selected = def;
        _hint = null;
        Invalidate();
        return true;
    }

    /// <summary>外部购买/数值变化后刷新显示（金钱等）</summary>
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

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) Close();
    }

    private List<ShopItemDef> VisibleItems() =>
        _shop.Items.Where(i => i.Kind.Equals(_tab, StringComparison.OrdinalIgnoreCase)).ToList();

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

    private bool BuyEnabled => _selected != null && _stats.Money >= _selected.Price;

    private (HitKind kind, string? id) HitTest(Point p)
    {
        if (_closeRect.Contains(p)) return (HitKind.Close, null);
        for (var i = 0; i < Tabs.Length; i++)
            if (TabRect(i).Contains(p)) return (HitKind.Tab, Tabs[i].Kind);
        if (BuyEnabled && _buyRect.Contains(p)) return (HitKind.Buy, null);
        if (_gridRect.Contains(p))
        {
            var items = VisibleItems();
            for (var i = 0; i < items.Count; i++)
                if (CellRect(i).Contains(p)) return (HitKind.Cell, items[i].Id);
        }
        return (HitKind.None, null);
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
        if (kind == HitKind.Buy)
        {
            _buyPressed = true;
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
        var wasPressed = _buyPressed;
        _buyPressed = false;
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
            case HitKind.Buy when wasPressed:
                DoBuy();
                break;
        }
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        ScrollBy(-Math.Sign(e.Delta) * (_cellH / 2));
    }

    private void DoBuy()
    {
        if (_selected == null) return;
        var result = _shop.Buy(_selected.Id);
        _hint = result.Ok ? null : result.Reason;
        Invalidate();
    }

    private Bitmap? IconOf(ShopItemDef def)
    {
        if (_icons.TryGetValue(def.Id, out var cached)) return cached;
        Bitmap? bmp = null;
        if (def.IconPath != null && File.Exists(def.IconPath))
        {
            try { bmp = new Bitmap(def.IconPath); }
            catch (Exception ex) { DebugLog.Error("shop", $"图标加载失败 [{def.Id}]: {ex.Message}"); }
        }
        _icons[def.Id] = bmp;
        return bmp;
    }

    private void ApplyRegion()
    {
        using var path = Gdi.Rounded(new Rectangle(0, 0, Width, Height), _corner);
        Region?.Dispose();
        Region = new Region(path);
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

        if (_logo != null)
            g.DrawImage(_logo, _logoRect, new Rectangle(0, 0, _logo.Width, _logo.Height), GraphicsUnit.Pixel);

        DrawMoney(g);
        DrawClose(g);
        DrawTabs(g);
        DrawGrid(g);
        DrawPanel(g);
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
        for (var i = 0; i < Tabs.Length; i++)
        {
            var rect = TabRect(i);
            var active = Tabs[i].Kind.Equals(_tab, StringComparison.OrdinalIgnoreCase);
            using var path = Gdi.Rounded(rect, _tabRadius);
            using var brush = new SolidBrush(active ? _tabActiveBg : _tabBg);
            g.FillPath(brush, path);
            using var textBrush = new SolidBrush(active ? _tabActiveFg : _tabFg);
            g.DrawString(Tabs[i].Label, _fontTab, textBrush, rect, fmt);
        }
    }

    private void DrawGrid(Graphics g)
    {
        var items = VisibleItems();
        var oldClip = g.Clip;
        g.SetClip(_gridRect);
        using var priceFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        for (var i = 0; i < items.Count; i++)
        {
            var rect = CellRect(i);
            if (rect.Bottom < _gridRect.Y || rect.Y > _gridRect.Bottom) continue;
            var def = items[i];
            var hovered = _hoverKind == HitKind.Cell && _hoverId == def.Id;
            var selected = _selected?.Id == def.Id;

            using (var path = Gdi.Rounded(rect, _cellRadius))
            {
                using var brush = new SolidBrush(hovered ? _cellHoverBg : _cellBg);
                g.FillPath(brush, path);
                var borderColor = selected ? _cellSelectedBorder : _cellBorder;
                using var pen = new Pen(borderColor, selected ? 3 : 1);
                g.DrawPath(pen, path);
            }

            // 图标 + 底部椭圆阴影
            var iconX = rect.X + (rect.Width - _iconSize) / 2;
            var iconY = rect.Y + 12;
            var shadowRect = new Rectangle(
                rect.X + rect.Width / 2 - (int)(_iconSize * 0.4f),
                iconY + _iconSize - _shadowH / 2,
                (int)(_iconSize * 0.8f), _shadowH);
            using (var shadowBrush = new SolidBrush(_shadowColor))
                g.FillEllipse(shadowBrush, shadowRect);

            var icon = IconOf(def);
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

            var priceRect = new Rectangle(rect.X + (rect.Width - _priceW) / 2,
                rect.Bottom - _priceH - 10, _priceW, _priceH);
            using (var path = Gdi.Rounded(priceRect, _priceRadius))
            using (var brush = new SolidBrush(_priceBg))
                g.FillPath(brush, path);
            using (var textBrush = new SolidBrush(_priceFg))
                g.DrawString($"{def.Price} 金", _fontPrice, textBrush, priceRect, priceFmt);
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

        var y = _previewRect.Bottom + 8;
        if (_selected == null)
        {
            using var hintBrush = new SolidBrush(_hintColor);
            g.DrawString("选中物品", _fontPanelTitle, hintBrush, _previewRect, centerFmt);
        }
        else
        {
            var icon = IconOf(_selected);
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
            using (var textBrush = new SolidBrush(_textColor))
            {
                g.DrawString(_selected.Title, _fontPanelTitle, textBrush,
                    new Rectangle(textX, y, textWidth, 26), centerFmt);
                y += 30;
                g.DrawString($"价格: {_selected.Price} 金", _fontPanel, textBrush,
                    new Rectangle(textX, y, textWidth, 22), centerFmt);
                y += 24;
                var effects = string.Join("  ", _selected.Effects
                    .Where(kv => kv.Value != 0)
                    .Select(kv => $"{EffectLabels.GetValueOrDefault(kv.Key, kv.Key)}+{kv.Value}"));
                if (effects.Length > 0)
                {
                    g.DrawString(effects, _fontPanel, textBrush,
                        new Rectangle(textX, y, textWidth, 22), centerFmt);
                    y += 24;
                }
                g.DrawString($"仓库: ×{_inventory.Count(_selected.Id)}", _fontPanel, textBrush,
                    new Rectangle(textX, y, textWidth, 22), centerFmt);
            }
        }

        if (_hint != null)
        {
            using var hintBrush = new SolidBrush(_hintColor);
            var hintRect = new Rectangle(_panelRect.X + _panelPad, _buyRect.Y - 26,
                _panelRect.Width - _panelPad * 2, 22);
            g.DrawString(_hint, _fontHint, hintBrush, hintRect, centerFmt);
        }

        DrawBuyButton(g);
    }

    private void DrawBuyButton(Graphics g)
    {
        var rect = _buyRect;
        if (_buyPressed && _hoverKind == HitKind.Buy)
            rect.Offset(0, _buyPressedOffset);

        if (_buyImage != null)
        {
            if (BuyEnabled)
            {
                g.DrawImage(_buyImage, rect,
                    new Rectangle(0, 0, _buyImage.Width, _buyImage.Height), GraphicsUnit.Pixel);
                if (_buyPressed && _hoverKind == HitKind.Buy)
                {
                    using var path = Gdi.Rounded(rect, 16);
                    using var hi = new SolidBrush(Color.FromArgb(40, 255, 255, 255));
                    g.FillPath(hi, path);
                }
            }
            else
            {
                DrawImageAlpha(g, _buyImage, rect, _buyDisabledAlpha);
            }
        }
        else
        {
            using var path = Gdi.Rounded(rect, 16);
            using var brush = new SolidBrush(BuyEnabled ? _tabActiveBg : _cellBorder);
            g.FillPath(brush, path);
            using var textBrush = new SolidBrush(Color.White);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("购买", _fontTab, textBrush, rect, fmt);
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
        foreach (var bmp in _icons.Values) bmp?.Dispose();
        _icons.Clear();
        _fontTab.Dispose(); _fontPrice.Dispose(); _fontMoney.Dispose();
        _fontPanelTitle.Dispose(); _fontPanel.Dispose(); _fontHint.Dispose();
        _theme.Dispose();
    }
}
