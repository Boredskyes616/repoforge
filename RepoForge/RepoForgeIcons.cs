using System.Drawing.Drawing2D;

namespace RepoForge;

internal enum AppIcon
{
    GitBranch,
    Sliders,
    Settings,
    Folder,
    FolderOpen,
    Terminal,
    ChevronDown,
    ChevronRight,
    GripVertical,
    Play,
    Stop,
    Refresh,
    RotateCcw,
    Copy,
    Trash,
    CheckCircle,
    AlertTriangle,
    AlertCircle,
    Info,
    ExternalLink
}

internal static class RepoForgeIcons
{
    public static void Draw(Graphics g, AppIcon icon, RectangleF bounds, Color color, float strokeWidthAt24 = 1.85f)
    {
        var prevSmooth = g.SmoothingMode;
        var prevOffset = g.PixelOffsetMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var scale = Math.Min(bounds.Width, bounds.Height) / 24f;
        var ox = bounds.X + (bounds.Width - 24f * scale) / 2f;
        var oy = bounds.Y + (bounds.Height - 24f * scale) / 2f;
        var sw = Math.Max(1.1f, strokeWidthAt24 * scale);

        PointF P(float x, float y) => new(ox + x * scale, oy + y * scale);
        RectangleF R(float x, float y, float w, float h) => new(ox + x * scale, oy + y * scale, w * scale, h * scale);

        using var pen = new Pen(color, sw)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        using var brush = new SolidBrush(color);

        switch (icon)
        {
            case AppIcon.GitBranch:
                g.DrawLine(pen, P(6, 3), P(6, 15));
                g.DrawEllipse(pen, R(15, 3, 6, 6));
                g.DrawEllipse(pen, R(3, 15, 6, 6));
                g.DrawArc(pen, R(6, 3, 12, 12), 0, 90);
                break;

            case AppIcon.Sliders:
                g.DrawLine(pen, P(4, 21), P(4, 14));
                g.DrawLine(pen, P(4, 10), P(4, 3));
                g.DrawLine(pen, P(12, 21), P(12, 12));
                g.DrawLine(pen, P(12, 8), P(12, 3));
                g.DrawLine(pen, P(20, 21), P(20, 16));
                g.DrawLine(pen, P(20, 12), P(20, 3));
                g.DrawLine(pen, P(1, 14), P(7, 14));
                g.DrawLine(pen, P(9, 8), P(15, 8));
                g.DrawLine(pen, P(17, 16), P(23, 16));
                break;

            case AppIcon.Settings:
                g.DrawEllipse(pen, R(8.5f, 8.5f, 7f, 7f));
                for (var i = 0; i < 8; i++)
                {
                    var angle = i * (Math.PI / 4.0);
                    var cos = (float)Math.Cos(angle);
                    var sin = (float)Math.Sin(angle);
                    g.DrawLine(pen, P(12 + cos * 6.5f, 12 + sin * 6.5f), P(12 + cos * 9.5f, 12 + sin * 9.5f));
                }
                g.DrawEllipse(pen, R(5.2f, 5.2f, 13.6f, 13.6f));
                break;

            case AppIcon.Folder:
                using (var path = new GraphicsPath())
                {
                    path.AddLine(P(3, 6), P(9, 6));
                    path.AddLine(P(9, 6), P(11, 8.5f));
                    path.AddLine(P(11, 8.5f), P(21, 8.5f));
                    path.AddLine(P(21, 8.5f), P(21, 19));
                    path.AddLine(P(21, 19), P(3, 19));
                    path.CloseFigure();
                    g.DrawPath(pen, path);
                }
                break;

            case AppIcon.FolderOpen:
                using (var path = new GraphicsPath())
                {
                    path.AddLine(P(3, 18), P(3, 6));
                    path.AddLine(P(3, 6), P(8.5f, 6));
                    path.AddLine(P(8.5f, 6), P(10.5f, 8.5f));
                    path.AddLine(P(10.5f, 8.5f), P(19, 8.5f));
                    path.AddLine(P(19, 8.5f), P(19, 11));
                    g.DrawPath(pen, path);
                }
                using (var flap = new GraphicsPath())
                {
                    flap.AddLine(P(3, 18.5f), P(6.2f, 11.5f));
                    flap.AddLine(P(6.2f, 11.5f), P(21.5f, 11.5f));
                    flap.AddLine(P(21.5f, 11.5f), P(18.5f, 18.5f));
                    flap.CloseFigure();
                    g.DrawPath(pen, flap);
                }
                break;

            case AppIcon.Terminal:
                g.DrawLines(pen, [P(4, 17), P(10, 11), P(4, 5)]);
                g.DrawLine(pen, P(12, 19), P(20, 19));
                break;

            case AppIcon.ChevronDown:
                g.DrawLines(pen, [P(6, 9), P(12, 15), P(18, 9)]);
                break;

            case AppIcon.ChevronRight:
                g.DrawLines(pen, [P(9, 18), P(15, 12), P(9, 6)]);
                break;

            case AppIcon.GripVertical:
                var dotR = 1.6f * scale;
                float[] xs = [9f, 15f];
                float[] ys = [5f, 12f, 19f];
                foreach (var x in xs)
                {
                    foreach (var y in ys)
                    {
                        var c = P(x, y);
                        g.FillEllipse(brush, c.X - dotR, c.Y - dotR, dotR * 2f, dotR * 2f);
                    }
                }
                break;

            case AppIcon.Play:
                g.FillPolygon(brush, [P(6.5f, 4.5f), P(19.5f, 12f), P(6.5f, 19.5f)]);
                break;

            case AppIcon.Stop:
                using (var stopPath = Theme.CreateRoundedRect(R(5.5f, 5.5f, 13f, 13f), 2.5f * scale))
                {
                    g.FillPath(brush, stopPath);
                }
                break;

            case AppIcon.Refresh:
                g.DrawArc(pen, R(4, 4, 16, 16), -40, 265);
                g.DrawLines(pen, [P(17.5f, 4), P(20, 8.2f), P(15.3f, 8.8f)]);
                break;

            case AppIcon.RotateCcw:
                g.DrawArc(pen, R(4, 4, 16, 16), 215, 300);
                g.DrawLines(pen, [P(4, 4), P(4, 9), P(9, 9)]);
                break;

            case AppIcon.Copy:
                using (var front = Theme.CreateRoundedRect(R(9, 9, 12, 12), 2 * scale))
                {
                    g.DrawPath(pen, front);
                }
                g.DrawLines(pen, [P(5, 15), P(4, 15), P(4, 4), P(15, 4), P(15, 5)]);
                break;

            case AppIcon.Trash:
                g.DrawLine(pen, P(3, 6), P(21, 6));
                g.DrawLines(pen, [P(5, 6), P(6.2f, 20), P(17.8f, 20), P(19, 6)]);
                g.DrawLines(pen, [P(9, 6), P(9, 3.5f), P(15, 3.5f), P(15, 6)]);
                g.DrawLine(pen, P(10, 10.5f), P(10, 16));
                g.DrawLine(pen, P(14, 10.5f), P(14, 16));
                break;

            case AppIcon.CheckCircle:
                g.DrawEllipse(pen, R(3, 3, 18, 18));
                g.DrawLines(pen, [P(8.5f, 12.2f), P(11, 14.7f), P(15.8f, 9.5f)]);
                break;

            case AppIcon.AlertTriangle:
                g.DrawLines(pen, [P(12, 3.5f), P(21.5f, 20), P(2.5f, 20), P(12, 3.5f)]);
                g.DrawLine(pen, P(12, 9.5f), P(12, 13.5f));
                var triDot = P(12, 16.8f);
                g.FillEllipse(brush, triDot.X - sw * 0.6f, triDot.Y - sw * 0.6f, sw * 1.2f, sw * 1.2f);
                break;

            case AppIcon.AlertCircle:
                g.DrawEllipse(pen, R(3, 3, 18, 18));
                g.DrawLine(pen, P(12, 8), P(12, 12.5f));
                var errDot = P(12, 16f);
                g.FillEllipse(brush, errDot.X - sw * 0.6f, errDot.Y - sw * 0.6f, sw * 1.2f, sw * 1.2f);
                break;

            case AppIcon.Info:
                g.DrawEllipse(pen, R(3, 3, 18, 18));
                g.DrawLine(pen, P(12, 11.5f), P(12, 16.5f));
                var infoDot = P(12, 8f);
                g.FillEllipse(brush, infoDot.X - sw * 0.6f, infoDot.Y - sw * 0.6f, sw * 1.2f, sw * 1.2f);
                break;

            case AppIcon.ExternalLink:
                g.DrawLines(pen, [P(14, 4), P(20, 4), P(20, 10)]);
                g.DrawLine(pen, P(10, 14), P(20, 4));
                g.DrawLines(pen, [P(18, 13), P(18, 20), P(4, 20), P(4, 6), P(11, 6)]);
                break;
        }

        g.SmoothingMode = prevSmooth;
        g.PixelOffsetMode = prevOffset;
    }
}
