# XIV Essentials Windows Setup

Use the newest **setup** prerelease under [Releases](https://github.com/dannyloper48-ops/xiv-essentials/releases). Download XIVSetup.exe. The single-file Windows x64 executable includes the .NET runtime. It is unsigned. Do not disable antivirus or bypass Windows security controls.

1. Keep [the collection](https://raw.githubusercontent.com/dannyloper48-ops/xiv-essentials/main/repo.json) enabled in Dalamud for future updates. Exit all FFXIV clients.
2. Run XIVSetup.exe as your regular Windows user. Check the plugin list, package sources and target folder. Press **Y** once to approve the batch. Any other key cancels.
3. Read the summary. Restart through XIVLauncher and check /xlplugins. Some plugins may need enabling. Set up Penumbra and [pair PlayerSync](https://docs.playersync.io/docs/setup) separately.

This is an independent offline installer targeting D15.0.5.0 with the standard %APPDATA%\XIVLauncher\installedPlugins layout. It requires internet access. The batch approval replaces individual installation prompts for this run. Use the in-game guided manager if you want native prompts. Third-party plugins include automation and account penalties are possible.

The installer reads the current feed, restricts identifiers and download origins to the build snapshot, and checks stable API, package identity and version. These are not signature or malware checks. Downloads come from upstream providers. A new ID or changed origin may require a new build. Existing directories are skipped even if incomplete or disabled. Development plugins outside this folder are not detected. Settings, profiles and existing installs are left alone. Each new plugin is staged separately before moving it into place. Keep the temporary folder on the same drive as the target. If a download fails, completed installations remain and you can retry. Uninstall individual additions with /xlplugins.

CI runs the same binary with --test in a temporary directory, checks source metadata and duplicate protection, and never launches the plugin DLLs. It cannot verify runtime operation or account setup in FFXIV.
