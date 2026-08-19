using System.Drawing.Drawing2D;

namespace desq.Ui;

public sealed class StickyNoteRenderer : IStatusCardRenderer
{
    public Size Measure(Theme theme) =>
        new(theme.GetInt("card", "width", 200), theme.GetInt("card", "height", 168));

    public void Render(Graphics g, Theme theme, StatusCardData data)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        var size = Measure(theme);
        var padding = theme.GetPadding("card");
        var textColor = theme.GetColor("card", "color", Color.FromArgb(0x5A, 0x4A, 0x32));

        var paper = theme.GetImage("card", "background-image");
        if (paper != null)
            DrawNineSlice(g, paper, new Rectangle(0, 0, size.Width, size.Height),
                theme.GetInt("card", "slice", 16));
        else
            g.Clear(theme.GetColor("card", "background-color", Color.FromArgb(0xFF, 0xF6, 0xC9)));

        var tape = theme.GetImage(".tape", "image");
        if (tape != null)
        {
            var tapeW = theme.GetInt(".tape", "width", 64);
            var tapeH = theme.GetInt(".tape", "height", 24);
            var tapeY = Math.Max(0, theme.GetInt(".tape", "top", 0));
            g.DrawImage(tape, (size.Width - tapeW) / 2, tapeY, tapeW, tapeH);
        }

        using var titleFont = theme.CreateFont(".title", 11f);
        var titleColor = theme.GetColor(".title", "color", textColor);
        var titleHeight = theme.GetInt(".title", "height", 20);
        var titleRect = new Rectangle(padding.Left, padding.Top,
            size.Width - padding.Left - padding.Right, titleHeight);
        using (var titleBrush = new SolidBrush(titleColor))
        using (var titleFormat = new StringFormat { Alignment = StringAlignment.Center })
            g.DrawString($"Lv.{data.Level}", titleFont, titleBrush, titleRect, titleFormat);

        var y = padding.Top + titleHeight;
        DrawBar(g, theme, ".bar.energy", "体力", data.Energy, 100, textColor, size, padding, ref y);
        DrawBar(g, theme, ".bar.mood", "心情", data.Mood, 100, textColor, size, padding, ref y);
        DrawBar(g, theme, ".bar.favorability", "好感", data.Favorability, 100, textColor, size, padding, ref y);
        DrawBar(g, theme, ".bar.exp", "经验", data.Exp, data.ExpToNext, textColor, size, padding, ref y);
    }

    private static void DrawBar(Graphics g, Theme theme, string selector, string label,
        int value, int max, Color textColor, Size size, Padding padding, ref int y)
    {
        var rowHeight = theme.GetInt(".bar", "height", 20);
        var spacing = theme.GetInt(".bar", "spacing", 4);
        var labelWidth = theme.GetInt(".bar", "label-width", 34);
        var barHeight = theme.GetInt(".bar", "bar-height", 10);
        var barBackground = theme.GetColor(".bar", "bar-background", Color.FromArgb(0xE8, 0xDC, 0xC0));
        var barColor = theme.GetColor(selector, "bar-color",
            theme.GetColor(".bar", "bar-color", Color.Gray));

        var left = padding.Left;
        var contentRight = size.Width - padding.Right;

        using var font = theme.CreateFont(".bar", 9f);
        using var textBrush = new SolidBrush(textColor);
        var labelRect = new Rectangle(left, y, labelWidth, rowHeight);
        using (var labelFormat = new StringFormat
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap
        })
            g.DrawString(label, font, textBrush, labelRect, labelFormat);

        var valueText = $"{value}/{max}";
        var valueWidth = (int)g.MeasureString(valueText, font).Width + 4;
        var barLeft = left + labelWidth;
        var barRight = contentRight - valueWidth;
        var barTop = y + (rowHeight - barHeight) / 2;
        var barRect = new Rectangle(barLeft, barTop, Math.Max(10, barRight - barLeft), barHeight);

        using (var bgPath = Rounded(barRect, barHeight / 2))
        using (var bgBrush = new SolidBrush(barBackground))
            g.FillPath(bgBrush, bgPath);

        var ratio = max > 0 ? Math.Clamp((double)value / max, 0, 1) : 0;
        if (ratio > 0)
        {
            var fillRect = barRect with { Width = Math.Max(barHeight, (int)(barRect.Width * ratio)) };
            using var fillPath = Rounded(fillRect, barHeight / 2);
            using var fillBrush = new SolidBrush(barColor);
            g.FillPath(fillBrush, fillPath);
        }

        var valueRect = new Rectangle(barRight, y, contentRight - barRight, rowHeight);
        using (var valueFormat = new StringFormat
        {
            Alignment = StringAlignment.Far,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap
        })
            g.DrawString(valueText, font, textBrush, valueRect, valueFormat);

        y += rowHeight + spacing;
    }

    private static void DrawNineSlice(Graphics g, Bitmap img, Rectangle dest, int slice)
    {
        var srcW = img.Width;
        var srcH = img.Height;
        var s = Math.Min(slice, Math.Min(srcW, srcH) / 2);
        var ds = Math.Min(s, Math.Min(dest.Width, dest.Height) / 2);

        for (var row = 0; row < 3; row++)
        {
            for (var col = 0; col < 3; col++)
            {
                var srcX = col == 0 ? 0 : col == 1 ? s : srcW - s;
                var srcY = row == 0 ? 0 : row == 1 ? s : srcH - s;
                var srcCols = col == 1 ? srcW - 2 * s : s;
                var srcRows = row == 1 ? srcH - 2 * s : s;
                var dstX = col == 0 ? dest.X : col == 1 ? dest.X + ds : dest.Right - ds;
                var dstY = row == 0 ? dest.Y : row == 1 ? dest.Y + ds : dest.Bottom - ds;
                var dstCols = col == 1 ? dest.Width - 2 * ds : ds;
                var dstRows = row == 1 ? dest.Height - 2 * ds : ds;
                if (srcCols <= 0 || srcRows <= 0 || dstCols <= 0 || dstRows <= 0) continue;
                g.DrawImage(img,
                    new Rectangle(dstX, dstY, dstCols, dstRows),
                    new Rectangle(srcX, srcY, srcCols, srcRows),
                    GraphicsUnit.Pixel);
            }
        }
    }

    private static GraphicsPath Rounded(Rectangle r, int radius)
    {
        var d = Math.Max(2, radius * 2);
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
