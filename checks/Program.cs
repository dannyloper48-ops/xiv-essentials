using System.Text.Json;
using XIVEssentialsManager;

var items = JsonSerializer.Deserialize<Entry[]>(File.ReadAllText("repo.json"))!;
var sync = items.Single(e => e.Name == "PlayerSync");
void Check(bool ok, string scenario)
{
    if (!ok) throw new Exception(scenario);
    Console.WriteLine("passed " + scenario);
}
var plan = Plan.Build(items, [sync.InternalName], [], []);
Check(plan.Issues.Count == 0 && plan.Steps.Select(x => x.InternalName)
    .SequenceEqual(["Penumbra","Glamourer",sync.InternalName]), "real manifest selection and ordering");
Check(Plan.Build(items, [sync.InternalName,"Glamourer"], [], []).Steps.Count == 3, "shared dependency");
Check(Plan.Build([sync], [sync.InternalName], [], []).Issues.Count == 2, "missing dependencies");
Check(Plan.Build(items, [sync.InternalName], ["Penumbra"], []).Issues.Count == 1, "disabled dependency");
Check(!new Entry("x","x",14).Compatible, "wrong API");
Check(!new Entry("x","x",15,"15.0.6.0").Compatible, "minimum version");
Check(Plan.Build(items, [], [], []).Steps.Count == 0, "cleared selection");
Check(Plan.Build(items, [sync.InternalName], ["Penumbra","Glamourer"], ["Penumbra","Glamourer"]).Issues.Count == 0, "enabled prerequisites");
