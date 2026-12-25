# XIV Essentials Windows Setup

Download **XIVSetup.exe** from the latest [setup prerelease](https://github.com/dannyloper48-ops/xiv-essentials/releases). The unsigned Windows x64 executable includes .NET. Keep Windows security protections enabled.

1. Close all FFXIV clients. Run setup as your regular Windows user with internet access.
2. Check the list, versions, providers and detected %APPDATA%\XIVLauncher\installedPlugins path. **Install All** authorizes the entire displayed batch. Close the window before clicking to cancel. Third-party code includes automation and PlayerSync and may risk your account.
3. Check the summary. Restart via XIVLauncher, review /xlplugins and enable plugins as needed. Configure Penumbra and [pair PlayerSync](https://docs.playersync.io/docs/setup) separately. Keep [the collection](https://raw.githubusercontent.com/dannyloper48-ops/xiv-essentials/main/repo.json) enabled in Dalamud for updates.

Setup targets D15.0.5.0 and API 15. It skips existing folders, including incomplete installations. Repair incompatible prerequisites in Dalamud before retrying. Development plugins elsewhere are outside its scope. It never edits pluginConfigs, mods or launcher settings.

Setup stages all missing packages in the Windows temporary folder before moving them into place. Keep TEMP on the same volume as the target. A failed move triggers reverse-order rollback of this batch only. If the game starts or a file is locked, check the reported remaining folders in /xlplugins. A crash or power loss can leave a partial batch. Retry skips completed folders.

## Release verification

Each build embeds repo.json and installer/packages.sha256. The daily repository still refreshes independently. Review upstream changes and update the hash list before publishing a new snapshot. Changed downloads fail closed. If a moving URL changes, use a newer verified release. SHA-256 pins identify reviewed bytes and do not certify publisher identity or safety.

Setup checks ZIP limits, paths, manifest identity, version, API and the managed DLL metadata without loading plugin code. Only the pinned CustomizePlus 2.2.1.3 archive omits the API field. Setup supplies 15 after verifying the catalog, archive digest, DLL identity and Dalamud 15.0.3.4 reference. An explicit mismatch is rejected.

Build with dotnet publish installer/XIVSetup.csproj -c Release -o dist. The workflow waits for the published GUI executable with --test, checks a fresh temporary installation, repeat skips, rollback and corrupt input rejection. Only this private test directory is independent of the game process. No in-game behavior is tested.
