using System.Drawing.Drawing2D;

namespace desq.Ui;

internal static class Gdi
{
    public static GraphicsPath Rounded(Rectangle r, int radius)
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

    public static void DrawNineSlice(Graphics g, Bitmap img, Rectangle dest, int slice)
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
}
