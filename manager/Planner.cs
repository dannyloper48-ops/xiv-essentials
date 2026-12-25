using System.Text.Json;

namespace XIVEssentialsManager;

internal sealed record Entry(string InternalName, string Name, int DalamudApiLevel,
    string? MinimumDalamudVersion = null, JsonElement IsTestingExclusive = default,
    JsonElement IsHide = default)
{
    private static bool Off(JsonElement flag) => flag.ValueKind is JsonValueKind.Undefined
        or JsonValueKind.Null or JsonValueKind.False || (flag.ValueKind == JsonValueKind.String
        && bool.TryParse(flag.GetString(), out var b) && !b);

    public bool Compatible => DalamudApiLevel == 15 && Off(IsTestingExclusive) && Off(IsHide)
        && (string.IsNullOrEmpty(MinimumDalamudVersion)
            || Version.TryParse(MinimumDalamudVersion, out var min) && min <= new Version(15,0,5,0));

    public string[] Requires => InternalName.ToLowerInvariant() switch
    {
        "maresempiterne" or "playersync" => ["Penumbra", "Glamourer"],
        "glamourer" or "heliosphere-plugin" => ["Penumbra"],
        _ => []
    };
}

internal sealed record Plan(List<Entry> Steps, List<string> Issues)
{
    public static Plan Build(Entry[] catalog, HashSet<string> selected,
        HashSet<string> installed, HashSet<string> active)
    {
        var map = catalog.ToDictionary(e => e.InternalName, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var plan = new Plan([], []);
        void Visit(string id)
        {
            if (!seen.Add(id)) return;
            map.TryGetValue(id, out var item);
            if (item != null)
                foreach (var dep in item.Requires) Visit(dep);
            if (installed.Contains(id))
            {
                if (!active.Contains(id)) plan.Issues.Add($"Enable or repair {id} in /xlplugins.");
                if (item != null) plan.Steps.Add(item);
            }
            else if (item == null || !item.Compatible)
                plan.Issues.Add($"Unavailable or incompatible dependency: {id}");
            else plan.Steps.Add(item);
        }
        foreach (var e in catalog.Where(x => selected.Contains(x.InternalName))) Visit(e.InternalName);
        return plan;
    }
}
