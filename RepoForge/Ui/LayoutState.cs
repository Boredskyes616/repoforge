using System.Text.Json;

namespace RepoForge.Ui;

internal sealed class SectionSlot
{
    public string Id { get; set; } = "";
    public int Column { get; set; }
    public bool Expanded { get; set; } = true;
}

/// <summary>
/// Order, column and expanded state of the sections, independent of any UI. The list order is the
/// single-column (narrow window) order; wide windows show each column filtered in that same order.
/// </summary>
internal sealed class LayoutState
{
    private readonly (string Id, int Column)[] _defaults;

    public List<SectionSlot> Slots { get; private set; }

    public LayoutState(params (string Id, int Column)[] defaults)
    {
        _defaults = defaults;
        Slots = Defaults();
    }

    private List<SectionSlot> Defaults() => _defaults.Select(d => new SectionSlot { Id = d.Id, Column = d.Column }).ToList();

    public void Reset() => Slots = Defaults();

    public SectionSlot Get(string id) => Slots.First(s => s.Id == id);

    /// <summary>
    /// Moves a section in front of <paramref name="beforeId"/>, or to the end when it is null.
    /// A null <paramref name="column"/> (single-column view) adopts the neighbour's column.
    /// </summary>
    public void Move(string id, int? column, string? beforeId)
    {
        if (id == beforeId) return;
        var slot = Get(id);
        Slots.Remove(slot);
        var index = beforeId is null ? -1 : Slots.FindIndex(s => s.Id == beforeId);
        if (column is null)
            slot.Column = index >= 0 ? Slots[index].Column : Slots.Count > 0 ? Slots[^1].Column : slot.Column;
        else
            slot.Column = column.Value;

        if (index < 0)
        {
            var last = column is null ? -1 : Slots.FindLastIndex(s => s.Column == slot.Column);
            index = last < 0 ? Slots.Count : last + 1;
        }
        Slots.Insert(index, slot);
    }

    public string Serialize() => JsonSerializer.Serialize(Slots);

    /// <summary>Applies saved state. Unknown or duplicate ids are dropped, missing ones are appended; bad JSON is ignored.</summary>
    public void Restore(string json)
    {
        try
        {
            var saved = JsonSerializer.Deserialize<List<SectionSlot?>>(json);
            if (saved is null) return;
            var known = _defaults.Select(d => d.Id).ToHashSet();
            var result = new List<SectionSlot>();
            foreach (var slot in saved)
            {
                if (slot is null || !known.Remove(slot.Id)) continue;
                slot.Column = Math.Clamp(slot.Column, 0, 1);
                result.Add(slot);
            }
            result.AddRange(Defaults().Where(d => known.Contains(d.Id)));
            Slots = result;
        }
        catch (JsonException) { }
    }

    public static string DefaultPath => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RepoForge", "layout.json");

    // Persisting the layout is a convenience: a locked or read-only profile must never stop the app.
    public void Load(string path)
    {
        try { if (File.Exists(path)) Restore(File.ReadAllText(path)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.WriteAllText(path, Serialize());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
