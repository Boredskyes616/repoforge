using System.Drawing.Drawing2D;

namespace RepoForge.Ui;

/// <summary>Design tokens: colours, the 8px spacing scale, radii and DPI-aware fonts.</summary>
internal static class Theme
{
    public static readonly Color Canvas = Color.FromArgb(246, 247, 248);
    public static readonly Color Surface = Color.White;
    public static readonly Color Subtle = Color.FromArgb(249, 250, 251);
    public static readonly Color Hover = Color.FromArgb(242, 243, 245);
    public static readonly Color Pressed = Color.FromArgb(233, 235, 238);
    public static readonly Color Border = Color.FromArgb(228, 230, 234);
    public static readonly Color BorderStrong = Color.FromArgb(209, 213, 219);
    public static readonly Color Text = Color.FromArgb(31, 35, 41);
    public static readonly Color Muted = Color.FromArgb(101, 109, 122);
    public static readonly Color Faint = Color.FromArgb(156, 163, 175);
    public static readonly Color Accent = Color.FromArgb(255, 128, 0);       // #FF8000
    public static readonly Color AccentHover = Color.FromArgb(235, 114, 0);
    public static readonly Color AccentPressed = Color.FromArgb(211, 101, 0);
    public static readonly Color AccentSoft = Color.FromArgb(255, 242, 229);
    public static readonly Color AccentDisabled = Color.FromArgb(250, 224, 199);
    public static readonly Color Danger = Color.FromArgb(185, 41, 41);
    public static readonly Color DangerSoft = Color.FromArgb(253, 237, 237);
    public static readonly Color Success = Color.FromArgb(22, 120, 66);
    public static readonly Color SuccessSoft = Color.FromArgb(231, 246, 237);

    public const int Space1 = 8, Space2 = 16, Space3 = 24;
    public const int ControlHeight = 40;
    public const int Radius = 8, CardRadius = 12;

    /// <summary>Scales a 96-DPI design value to the control's current monitor.</summary>
    public static int S(Control control, int value) => (int)Math.Round(value * control.DeviceDpi / 96f);

    public static GraphicsPath Rounded(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        if (d <= 0) { path.AddRectangle(bounds); return path; }
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void Box(Graphics g, Rectangle bounds, int radius, Color fill, Color border)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Rounded(new RectangleF(bounds.X + .5f, bounds.Y + .5f, bounds.Width - 1, bounds.Height - 1), radius);
        using var brush = new SolidBrush(fill);
        using var pen = new Pen(border);
        g.FillPath(brush, path);
        g.DrawPath(pen, path);
    }
}
