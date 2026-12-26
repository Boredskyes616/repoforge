using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace RepoForge;

internal static class Theme
{
    // Light theme palette — matches the redesigned RepoForge workbench
    public static readonly Color BgCanvas = Color.FromArgb(0xF7, 0xF8, 0xFA);
    public static readonly Color BgSurface = Color.FromArgb(0xFF, 0xFF, 0xFF);
    public static readonly Color BgSubtle = Color.FromArgb(0xF2, 0xF4, 0xF7);
    public static readonly Color BgHover = Color.FromArgb(0xF5, 0xF6, 0xF8);
    public static readonly Color BgPressed = Color.FromArgb(0xEB, 0xEE, 0xF2);
    public static readonly Color BgLog = Color.FromArgb(0xF9, 0xFA, 0xFB);

    public static readonly Color BorderSubtle = Color.FromArgb(0xE5, 0xE7, 0xEC);
    public static readonly Color BorderDefault = Color.FromArgb(0xD5, 0xD9, 0xE2);
    public static readonly Color BorderStrong = Color.FromArgb(0xC2, 0xC8, 0xD3);

    public static readonly Color TextPrimary = Color.FromArgb(0x14, 0x17, 0x1F);
    public static readonly Color TextSecondary = Color.FromArgb(0x47, 0x50, 0x60);
    public static readonly Color TextMuted = Color.FromArgb(0x66, 0x70, 0x85);
    public static readonly Color TextDisabled = Color.FromArgb(0x98, 0xA2, 0xB3);

    // Brand accent — RepoForge orange
    public static readonly Color Accent = Color.FromArgb(0xFF, 0x80, 0x00);
    public static readonly Color AccentBtn = Color.FromArgb(0xE0, 0x6C, 0x00);
    public static readonly Color AccentBtnHover = Color.FromArgb(0xCC, 0x62, 0x00);
    public static readonly Color AccentBtnActive = Color.FromArgb(0xB8, 0x58, 0x00);
    public static readonly Color AccentBtnDisabled = Color.FromArgb(0xF3, 0xC4, 0x97);
    public static readonly Color AccentSoft = Color.FromArgb(0xFF, 0xF4, 0xE8);
    public static readonly Color AccentRing = Color.FromArgb(62, 0xFF, 0x80, 0x00);

    // Semantic colors
    public static readonly Color DangerText = Color.FromArgb(0xB4, 0x23, 0x18);
    public static readonly Color DangerBg = Color.FromArgb(0xFE, 0xF3, 0xF2);
    public static readonly Color DangerBgHover = Color.FromArgb(0xFE, 0xE4, 0xE2);
    public static readonly Color DangerBgActive = Color.FromArgb(0xFE, 0xCD, 0xCA);
    public static readonly Color DangerBorder = Color.FromArgb(0xFE, 0xCD, 0xCA);
    public static readonly Color DangerBorderHover = Color.FromArgb(0xFD, 0xA2, 0x9B);

    public static readonly Color SuccessText = Color.FromArgb(0x06, 0x76, 0x47);
    public static readonly Color WarningText = Color.FromArgb(0xB5, 0x47, 0x08);

    // Subtle card shadow color
    public static readonly Color ShadowLight = Color.FromArgb(14, 16, 24, 40);

    // Spacing system (8px increments)
    public const int Space4 = 4;
    public const int Space8 = 8;
    public const int Space12 = 12;
    public const int Space16 = 16;
    public const int Space24 = 24;
    public const int Space32 = 32;
    public const int Space40 = 40;

    // Corner radii
    public const int RadiusSm = 5;
    public const int RadiusMd = 7;
    public const int RadiusLg = 10;

    // Cached preferred font families discovered once at runtime
    private static readonly Lazy<string> DisplayFamily = new(() => PickInstalledFont(
        "Google Sans", "Segoe UI Variable Display", "Segoe UI Semibold", "Segoe UI"));

    private static readonly Lazy<string> BodyFamily = new(() => PickInstalledFont(
        "Google Sans Text", "Google Sans", "Segoe UI Variable Text", "Segoe UI"));

    private static readonly Lazy<string> MonoFamily = new(() => PickInstalledFont(
        "JetBrains Mono", "Cascadia Mono", "Cascadia Code", "Consolas"));

    private static string PickInstalledFont(params string[] candidates)
    {
        try
        {
            using var collection = new InstalledFontCollection();
            var installed = new HashSet<string>(
                collection.Families.Select(f => f.Name),
                StringComparer.OrdinalIgnoreCase);

            foreach (var candidate in candidates)
            {
                if (installed.Contains(candidate)) return candidate;
            }
        }
        catch
        {
            // Fall through to default family.
        }
        return candidates[^1];
    }

    public static Font DisplayFont(float sizePt, FontStyle style = FontStyle.Regular) =>
        new(DisplayFamily.Value, sizePt, style, GraphicsUnit.Point);

    public static Font BodyFont(float sizePt, FontStyle style = FontStyle.Regular) =>
        new(BodyFamily.Value, sizePt, style, GraphicsUnit.Point);

    public static Font MonoFont(float sizePt, FontStyle style = FontStyle.Regular) =>
        new(MonoFamily.Value, sizePt, style, GraphicsUnit.Point);

    public static float DpiScale(Control control)
    {
        var dpi = control.IsHandleCreated ? control.DeviceDpi : 96;
        return dpi <= 0 ? 1f : dpi / 96f;
    }

    public static int Scale(Control control, int pixelsAt96Dpi) =>
        (int)Math.Round(pixelsAt96Dpi * DpiScale(control));

    public static float ScaleF(Control control, float pixelsAt96Dpi) =>
        pixelsAt96Dpi * DpiScale(control);

    public static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return path;
        }

        var r = Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2f);
        if (r <= 0.1f)
        {
            path.AddRectangle(bounds);
            path.CloseFigure();
            return path;
        }

        var d = r * 2f;
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void DrawRoundedCard(Graphics g, Rectangle bounds, float radius, Color fill, Color border, bool drawShadow = true)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;

        if (drawShadow && bounds.Height > 2 && bounds.Width > 2)
        {
            var shadowRect = new RectangleF(bounds.X, bounds.Y + 1f, bounds.Width - 1f, bounds.Height - 1f);
            using var shadowPath = CreateRoundedRect(shadowRect, radius);
            using var shadowBrush = new SolidBrush(ShadowLight);
            g.FillPath(shadowBrush, shadowPath);
        }

        var cardRect = new RectangleF(bounds.X + 0.5f, bounds.Y + 0.5f, bounds.Width - 1.5f, bounds.Height - 2f);
        using var path = CreateRoundedRect(cardRect, radius);
        using var fillBrush = new SolidBrush(fill);
        using var borderPen = new Pen(border, 1f);
        g.FillPath(fillBrush, path);
        g.DrawPath(borderPen, path);
    }

    public static void EnableDoubleBuffer(Control control)
    {
        var prop = typeof(Control).GetProperty(
            "DoubleBuffered",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        prop?.SetValue(control, true);
    }
}
