# Building and releasing InventoryPlus

## First release on GitHub

1. Create an empty public GitHub repository. Push the directory that contains `README.md`, `.github/workflows/release.yml` and the three project directories. GitHub Actions must be enabled.
2. Open **Actions → InventoryPlus**. The first push runs **Build and test**. A skipped **Publish GitHub release** job is expected for a push.
3. Once the checks pass and you are ready to publish, select **Run workflow**, choose the default branch and confirm. The workflow rebuilds, tests and publishes the selected commit. It uses GitHub's built-in token. No personal token, separate hosting, or GitHub Pages setup is required.
4. Open **Releases**. The latest release notes and the job summary contain the exact custom repository address. Confirm it opens in a signed-out browser and returns an array with one plugin. The install and update links should download the same versioned plugin ZIP.

GitHub supplies the repository owner and name. The **stable** URL is `https://github.com/OWNER/REPOSITORY/releases/latest/download/repo.json`. Share the generated address in the release notes. The ZIP URL inside the index points to that release's tag. Keep the latest release public and ensure it contains all three assets.

| Asset | Purpose |
| --- | --- |
| `repo.json` | Custom repository index used by Dalamud. |
| `InventoryPlus.zip` | The plugin DLL, dependency manifest and plugin manifest directly at the archive root. |
| `SHA256SUMS.txt` | SHA-256 digests of the two files above. |

The source archives GitHub creates automatically are for developers. The plugin installer uses `InventoryPlus.zip`. This workflow publishes an independent repository and does not submit the plugin to the official Dalamud listing.

## Local verification

Use Windows x64, PowerShell 7.2 or newer and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). The default SDK directory is `%APPDATA%\XIVLauncher\addon\Hooks\dev`. Set `DALAMUD_HOME` to the directory containing `Dalamud.dll` and `cimgui.dll` if it differs. CI pins the [Dalamud distribution](https://github.com/goatcorp/dalamud-distrib) to 15.0.4.3.

From the project root, substitute your GitHub repository name in the following command.

~~~powershell
./scripts/Build.ps1 -Repository OWNER/REPOSITORY
~~~

The script builds the plugin and runs both console test projects. The first checks selection, sorting, protections, queue behavior and randomized layouts. The second runs the UI offscreen, including input focus and mouse gestures. It repeats with Segoe UI when the font is installed. No login or game process is required.

The script writes local release assets and a preview of the release notes to `dist/`. It never uploads files. For local development, add `InventoryPlus\bin\Release\net10.0-windows\InventoryPlus.dll` under **/xlsettings → Experimental → Dev Plugin Locations**. Keep only one version of the plugin enabled.

## Updates

- Increase `Version` in [InventoryPlus.csproj](../InventoryPlus/InventoryPlus.csproj) and `AssemblyVersion` in [InventoryPlus.json](../InventoryPlus/InventoryPlus.json) together. Use four numeric components. For example, `0.2.3.0` produces `v0.2.3`. The workflow refuses to reuse a tag.
- Test the new build, push the changes and run the release workflow on the default branch again. The stable address stays the same as long as the owner and repository name stay the same.
- After game or Dalamud updates, verify grid matching, item identities, retainer context and sorting previews in game. Check live behavior carefully before distributing an update. Offline tests cannot verify native callbacks, server responses or real inventory changes.
- To update the pinned host, check the upstream distribution's `version` file and update the commit, `latest.zip` Git blob ID and version check in [release.yml](../.github/workflows/release.yml). Use `git hash-object --no-filters latest.zip` for the blob ID. Port and test any incompatible API changes before changing `DalamudApiLevel`.
