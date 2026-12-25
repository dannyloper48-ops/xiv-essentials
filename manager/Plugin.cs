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

internal sealed record Entry(string InternalName, string Name, int DalamudApiLevel);
internal sealed class ManagerWindow : Window, IDisposable
{
    private const string Url = "https://raw.githubusercontent.com/dannyloper48-ops/xiv-essentials/main/repo.json";
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private readonly CancellationTokenSource cancel = new();
    private Task<Entry[]>? fetch;
    private Entry[] entries = [];
    private readonly HashSet<string> selected = new(StringComparer.OrdinalIgnoreCase);
    private string status = "Refresh to load the collection.";
    public ManagerWindow() : base("XIV Essentials Manager") {}
    private async Task<Entry[]> Load()
    {
        using var response = await http.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, cancel.Token);
        response.EnsureSuccessStatusCode();
        using var stream = await response.Content.ReadAsStreamAsync(cancel.Token);
        using var buffer = new MemoryStream();
        var bytes = new byte[8192];
        int n;
        while ((n = await stream.ReadAsync(bytes.AsMemory(), cancel.Token)) > 0)
        {
            if (buffer.Length + n > 2_000_000) throw new InvalidDataException("Manifest too large");
            buffer.Write(bytes, 0, n);
        }
        return (JsonSerializer.Deserialize<Entry[]>(buffer.ToArray()) ?? [])
            .Where(e => !string.IsNullOrWhiteSpace(e.InternalName) && !string.IsNullOrWhiteSpace(e.Name) && e.InternalName != "XIVEssentialsManager")
            .DistinctBy(e => e.InternalName, StringComparer.OrdinalIgnoreCase).ToArray();
    }
    private static int Order(Entry e) => e.InternalName.ToLowerInvariant() switch
    { "penumbra" => 0, "glamourer" => 1, "customizeplus" => 2, "playersync" => 100, _ => 10 };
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
        var installed = Plugin.Pi.InstalledPlugins.Select(p => p.InternalName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (ImGui.Button("Select all compatible"))
            foreach (var e in entries.Where(e => e.DalamudApiLevel == 15)) selected.Add(e.InternalName);
        ImGui.SameLine();
        if (ImGui.Button("Clear selection")) selected.Clear();
        foreach (var e in entries.OrderBy(Order).ThenBy(e => e.Name))
        {
            var chosen = selected.Contains(e.InternalName);
            if (e.DalamudApiLevel == 15 && ImGui.Checkbox(e.Name + "##" + e.InternalName, ref chosen))
            { if (chosen) selected.Add(e.InternalName); else selected.Remove(e.InternalName); }
            else if (e.DalamudApiLevel != 15) ImGui.TextUnformatted(e.Name + " (incompatible API)");
            if (installed.Contains(e.InternalName)) { ImGui.SameLine(); ImGui.TextUnformatted("Installed"); }
        }
        var queue = entries.Where(e => selected.Contains(e.InternalName) && e.DalamudApiLevel == 15).OrderBy(Order).ThenBy(e => e.Name).ToArray();
        var done = queue.Count(e => installed.Contains(e.InternalName));
        ImGui.ProgressBar(queue.Length == 0 ? 0f : (float)done / queue.Length);
        ImGui.TextUnformatted($"{done}/{queue.Length} selected plugins installed");
        var next = queue.FirstOrDefault(e => !installed.Contains(e.InternalName));
        if (next != null && ImGui.Button("Open installer for " + next.Name))
        {
            if (!Plugin.Pi.OpenPluginInstallerTo(searchText: next.Name)) status = "Could not open installer. Use /xlplugins.";
        }
        ImGui.TextWrapped("PlayerSync: install and enable Penumbra and Glamourer first, then follow the service setup guide and pair with consenting friends. Check any additional requirements in its documentation.");
    }
    public void Dispose() { cancel.Cancel(); http.Dispose(); cancel.Dispose(); }
}
