using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace RepoForge;

internal static class RepoForgeIcon
{
    public static Icon Create()
    {
        // Prefer the multi-resolution Windows ICO asset copied next to the executable.
        var icoCandidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Assets", "repoforge.ico"),
            Path.Combine(AppContext.BaseDirectory, "repoforge.ico")
        };

        foreach (var path in icoCandidates)
        {
            if (File.Exists(path))
            {
                try
                {
                    return new Icon(path);
                }
                catch
                {
                    // Fall back to base64 or vector icon.
                }
            }
        }

        // Next try loading from embedded/copied repoforge.ico.b64.
        var b64Path = Path.Combine(AppContext.BaseDirectory, "Assets", "repoforge.ico.b64");
        if (File.Exists(b64Path))
        {
            try
            {
                var bytes = Convert.FromBase64String(File.ReadAllText(b64Path).Trim());
                using var ms = new MemoryStream(bytes);
                return new Icon(ms);
            }
            catch
            {
                // Fall back to vector icon.
            }
        }

        // Fallback: render the brand mark directly via GDI+.
        using var bmp = RenderBitmap(64);
        var hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    public static Bitmap RenderBitmap(int size)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        float s = size / 512f;

        // Rounded square base with subtle border for light & dark background contrast
        var baseRect = new RectangleF(16 * s, 16 * s, 480 * s, 480 * s);
        using (var basePath = Theme.CreateRoundedRect(baseRect, 108 * s))
        using (var baseBrush = new SolidBrush(Color.FromArgb(0x18, 0x1B, 0x22)))
        using (var borderPen = new Pen(Color.FromArgb(0x30, 0x36, 0x42), Math.Max(1f, 8 * s)))
        {
            g.FillPath(baseBrush, basePath);
            g.DrawPath(borderPen, basePath);
        }

        // Incoming source repository chevron (white)
        var chevron = new[]
        {
            new PointF(116 * s, 144 * s),
            new PointF(222 * s, 144 * s),
            new PointF(256 * s, 206 * s),
            new PointF(290 * s, 144 * s),
            new PointF(396 * s, 144 * s),
            new PointF(326 * s, 266 * s),
            new PointF(186 * s, 266 * s)
        };
        using (var whiteBrush = new SolidBrush(Color.White))
        {
            g.FillPolygon(whiteBrush, chevron);
        }

        // Forged application block (RepoForge orange)
        using (var blockPath = new GraphicsPath())
        {
            blockPath.AddLine(138 * s, 294 * s, 374 * s, 294 * s);
            blockPath.AddLine(374 * s, 294 * s, 350 * s, 388 * s);
            blockPath.AddBezier(350 * s, 388 * s, 346 * s, 402 * s, 334 * s, 412 * s, 319 * s, 412 * s);
            blockPath.AddLine(319 * s, 412 * s, 193 * s, 412 * s);
            blockPath.AddBezier(193 * s, 412 * s, 178 * s, 412 * s, 166 * s, 402 * s, 162 * s, 388 * s);
            blockPath.CloseFigure();

            using var orangeBrush = new SolidBrush(Color.FromArgb(0xFF, 0x80, 0x00));
            g.FillPath(orangeBrush, blockPath);

            // Machined right facet
            g.SetClip(blockPath);
            using var shadeBrush = new SolidBrush(Color.FromArgb(0xEA, 0x70, 0x00));
            g.FillRectangle(shadeBrush, 256 * s, 294 * s, 140 * s, 130 * s);
            g.ResetClip();
        }

        return bmp;
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool DestroyIcon(IntPtr handle);
}
