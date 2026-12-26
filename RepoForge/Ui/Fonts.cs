using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace RepoForge.Ui;

internal enum FontRole { Body, Small, Label, Title, Brand, Button, Code }

/// <summary>
/// Loads the embedded Google Sans files for this process only (nothing is installed on the machine).
/// Falls back to Segoe UI / Consolas if a face cannot be loaded.
/// </summary>
internal static class Fonts
{
    private static readonly PrivateFontCollection Collection = new();
    private static readonly Dictionary<(FontRole, int), Font> Cache = new();
    private static bool _loaded;

    [DllImport("gdi32.dll")]
    private static extern IntPtr AddFontMemResourceEx(IntPtr font, uint length, IntPtr reserved, out uint count);

    private static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        var assembly = typeof(Fonts).Assembly;
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            // The memory must stay allocated for as long as the fonts are used (the process lifetime).
            var memory = Marshal.AllocCoTaskMem(bytes.Length);
            Marshal.Copy(bytes, 0, memory, bytes.Length);
            Collection.AddMemoryFont(memory, bytes.Length);                        // GDI+
            AddFontMemResourceEx(memory, (uint)bytes.Length, IntPtr.Zero, out _);  // GDI (native inputs, TextRenderer)
        }
    }

    /// <summary>Cached pixel-sized font for the given role at the given DPI. Do not dispose.</summary>
    public static Font Get(FontRole role, int dpi)
    {
        if (Cache.TryGetValue((role, dpi), out var cached)) return cached;
        Load();
        var (family, fallback, size, style) = role switch
        {
            FontRole.Small => ("Google Sans", "Segoe UI", 12f, FontStyle.Regular),
            FontRole.Label => ("Google Sans Medium", "Segoe UI Semibold", 12f, FontStyle.Regular),
            FontRole.Title => ("Google Sans", "Segoe UI", 15f, FontStyle.Bold),
            FontRole.Brand => ("Google Sans", "Segoe UI", 20f, FontStyle.Bold),
            FontRole.Button => ("Google Sans Medium", "Segoe UI Semibold", 13f, FontStyle.Regular),
            FontRole.Code => ("Google Sans Code", "Consolas", 12f, FontStyle.Regular),
            _ => ("Google Sans", "Segoe UI", 13f, FontStyle.Regular)
        };
        var pixels = size * dpi / 96f;
        var match = Collection.Families.FirstOrDefault(f => f.Name == family);
        var font = match is null
            ? new Font(fallback, pixels, style, GraphicsUnit.Pixel)
            : new Font(match, pixels, style, GraphicsUnit.Pixel);
        return Cache[(role, dpi)] = font;
    }

    public static Font For(Control control, FontRole role) => Get(role, control.DeviceDpi);
}
