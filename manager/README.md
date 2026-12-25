# XIV Essentials Manager • API 15 preview

## Try the guided queue

1. From [Build manager](https://github.com/dannyloper48-ops/xiv-essentials/actions/workflows/manager-build.yml) choose a successful tested run and extract **manager-build** to a separate directory. Keep the DLL and matching JSON together. Register XIVEssentialsManager.dll under Dalamud development plugin locations and enable it in /xlplugins. The manager itself is distributed as a development artifact.
2. Enable [the collection](https://raw.githubusercontent.com/dannyloper48-ops/xiv-essentials/main/repo.json) as a custom repository in /xlsettings. Use /xivessentials and **Refresh collection**. Refresh clears selections on success.
3. Check individual names or choose **Install All (guided)**. Review the selection, including any automation tools. Click **Open installer** for the next missing plugin. Check the exact name and source in Dalamud before confirming. Return to the manager after each install. Deselect any failed item to continue or clear the selection to stop.
4. For friend appearances, select just PlayerSync. The queue includes Penumbra and Glamourer. Configure a Penumbra mod folder, then follow the [PlayerSync guide](https://docs.playersync.io/docs/setup) on both computers. Pair privately. Never post account keys in this repository.

## Scope

[The D15.0.5.0 public interface](https://github.com/goatcorp/Dalamud/blob/15.0.5.0/Dalamud/Plugin/IDalamudPluginInterface.cs) exposes installer search and plugin state. Each installation remains in Dalamud. The manager only fetches JSON and never writes plugins or settings. Progress measures presence by internal ID. Disabled plugins count as present and must be enabled separately for dependent work. Stable API 15 and minimum version checks target D15.0.5.0. Dalamud decides final compatibility. Known dependency rules cover PlayerSync, Glamourer and Heliosphere. Additional third-party dependencies require manual review.

## Verification

From repository root with .NET 10 use `dotnet run --project checks/Checks.csproj -c Release` and `dotnet build manager/XIVEssentialsManager.csproj -c Release` with matching Dalamud dev libraries. CI rejects a different distribution version. Before release verify the command, cancelled prompts, disabled prerequisites, existing configurations, refresh errors, unload and pairing on two clients in game.
