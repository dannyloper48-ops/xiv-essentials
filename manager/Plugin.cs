using Dalamud.Bindings.ImGui;
using Dalamud.Game.Command;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Dalamud.Interface.Windowing;
using System.Text.Json;
using System.Net.Http;

namespace XIVEssentialsManager;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface Pi { get; private set; } = null!;
    [PluginService] internal static ICommandManager Commands { get; private set; } = null!;
    private readonly WindowSystem windows = new("XIVEssentials");
    private readonly ManagerWindow window;
    public Plugin()
    {
        window = new ManagerWindow();
        windows.AddWindow(window);
        Commands.AddHandler("/xivessentials", new CommandInfo((_, _) => window.Toggle()) { HelpMessage = "Open XIV Essentials Manager" });
        Pi.UiBuilder.Draw += windows.Draw;
        Pi.UiBuilder.OpenMainUi += window.Toggle;
    }
    public void Dispose()
    {
        Pi.UiBuilder.Draw -= windows.Draw;
        Pi.UiBuilder.OpenMainUi -= window.Toggle;
        Commands.RemoveHandler("/xivessentials");
        windows.RemoveAllWindows();
        window.Dispose();
    }
}

internal sealed class ManagerWindow : Window, IDisposable
{
    private const string Url = "https://raw.githubusercontent.com/dannyloper48-ops/xiv-essentials/main/repo.json";
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private readonly CancellationTokenSource cancel = new();
    private Task<Entry[]>? fetch;
    private Entry[] entries = [];
    private readonly HashSet<string> selected = new(StringComparer.OrdinalIgnoreCase);
    private string status = "Refresh to load the collection.";
    public ManagerWindow() : base("XIV Essentials Manager") { Size = new System.Numerics.Vector2(575, 540); SizeCondition = ImGuiCond.FirstUseEver; }
    private async Task<Entry[]> Load()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var response = await http.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        using var buffer = new MemoryStream();
        var bytes = new byte[8192];
        int n;
        while ((n = await stream.ReadAsync(bytes.AsMemory(), timeout.Token)) > 0)
        {
            if (buffer.Length + n > 2_000_000) throw new InvalidDataException("Manifest too large");
            buffer.Write(bytes, 0, n);
        }
        var items = (JsonSerializer.Deserialize<Entry[]>(buffer.ToArray()) ?? [])
            .Where(e => e != null && e.Name is { Length: <= 100 } && !e.Name.Any(char.IsControl) && !e.Name.Contains('#') && !string.IsNullOrWhiteSpace(e.InternalName) && !string.IsNullOrWhiteSpace(e.Name) && !e.InternalName.Equals("XIVEssentialsManager", StringComparison.OrdinalIgnoreCase))
            .DistinctBy(e => e.InternalName, StringComparer.OrdinalIgnoreCase).ToArray();
        if (items.Length is 0 or > 500) throw new InvalidDataException("Invalid collection size");
        return items.OrderBy(x => x.Name).ToArray();
    }
    public override void Draw()
    {
        if (fetch is { IsCompleted: true })
        {
            try { entries = fetch.GetAwaiter().GetResult(); selected.Clear(); status = "Collection loaded."; }
            catch (Exception ex) { status = "Refresh failed: " + ex.GetBaseException().Message; }
            fetch = null;
        }
        if (fetch == null && ImGui.Button("Refresh collection")) { fetch = Load(); status = "Loading..."; }
        ImGui.TextUnformatted(status);
        ImGui.TextWrapped("Guided installation: confirm each plugin in Dalamud. Existing settings are untouched. Third-party plugins may violate game terms.");
        var snapshot = Plugin.Pi.InstalledPlugins.ToArray();
        var active = snapshot.Where(p => p.IsLoaded).Select(p => p.InternalName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var installed = snapshot.Select(p => p.InternalName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (ImGui.Button("Install All (guided)"))
            foreach (var e in entries.Where(e => e.Compatible)) selected.Add(e.InternalName);
        ImGui.SameLine();
        if (ImGui.Button("Clear selection")) selected.Clear();
        foreach (var e in entries)
        {
            var chosen = selected.Contains(e.InternalName);
            if (e.Compatible && ImGui.Checkbox(e.Name + "##" + e.InternalName, ref chosen))
            { if (chosen) selected.Add(e.InternalName); else selected.Remove(e.InternalName); }
            else if (!e.Compatible) ImGui.TextUnformatted(e.Name + " (unavailable for D15.0.5.0)");
            if (installed.Contains(e.InternalName)) { ImGui.SameLine(); ImGui.TextUnformatted("Installed"); }
        }
        var plan = Plan.Build(entries, selected, installed, active);
        var queue = plan.Steps.ToArray();
        foreach (var issue in plan.Issues) ImGui.TextUnformatted(issue);
        foreach (var dep in queue.Where(e => !selected.Contains(e.InternalName)))
            ImGui.TextUnformatted("Required: " + dep.Name);
        var done = queue.Count(e => installed.Contains(e.InternalName));
        ImGui.ProgressBar(queue.Length == 0 ? 0f : (float)done / queue.Length);
        ImGui.TextUnformatted($"{done}/{queue.Length} installed including dependencies");
        var next = queue.FirstOrDefault(e => !installed.Contains(e.InternalName) && e.Requires.All(active.Contains));
        if (next != null && ImGui.Button("Open installer for " + next.Name))
        {
            if (!Plugin.Pi.OpenPluginInstallerTo(searchText: next.Name)) status = "Could not open installer. Use /xlplugins.";
        }
        ImGui.TextWrapped("PlayerSync: install and enable Penumbra and Glamourer first, then follow the service setup guide and pair with consenting friends. Check any additional requirements in its documentation.");
    }
    public void Dispose() { cancel.Cancel(); http.Dispose(); cancel.Dispose(); }
}
