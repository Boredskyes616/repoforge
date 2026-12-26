using System.Text.Json;

namespace RepoForge;

internal sealed class UiSettings
{
    public static readonly string[] DefaultSectionOrder =
    [
        "repository",
        "configuration",
        "options",
        "output",
        "activity"
    ];

    public List<string> SectionOrder { get; set; } = [.. DefaultSectionOrder];
    public Dictionary<string, bool> ExpandedSections { get; set; } = DefaultSectionOrder.ToDictionary(id => id, _ => true);

    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RepoForge",
        "ui-settings.json");

    public static UiSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return new UiSettings();
            var raw = File.ReadAllText(SettingsPath);
            var loaded = JsonSerializer.Deserialize<UiSettings>(raw) ?? new UiSettings();
            loaded.Normalize();
            return loaded;
        }
        catch
        {
            return new UiSettings();
        }
    }

    public void Save()
    {
        try
        {
            Normalize();
            var dir = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsPath, json);
        }
        catch
        {
            // Persisting UI layout is best-effort and must never interrupt builds.
        }
    }

    public void ResetLayout()
    {
        SectionOrder = [.. DefaultSectionOrder];
        ExpandedSections = DefaultSectionOrder.ToDictionary(id => id, _ => true);
    }

    private void Normalize()
    {
        var valid = new HashSet<string>(DefaultSectionOrder, StringComparer.OrdinalIgnoreCase);
        var normalized = new List<string>();
        foreach (var id in SectionOrder ?? [])
        {
            if (valid.Contains(id) && !normalized.Contains(id, StringComparer.OrdinalIgnoreCase))
            {
                normalized.Add(id.ToLowerInvariant());
            }
        }
        foreach (var id in DefaultSectionOrder)
        {
            if (!normalized.Contains(id, StringComparer.OrdinalIgnoreCase))
            {
                normalized.Add(id);
            }
        }
        SectionOrder = normalized;

        ExpandedSections ??= new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in DefaultSectionOrder)
        {
            if (!ExpandedSections.ContainsKey(id))
            {
                ExpandedSections[id] = true;
            }
        }
    }
}
