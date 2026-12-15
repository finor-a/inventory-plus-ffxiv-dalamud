#Requires -Version 7.2
[CmdletBinding()]
param(
    [ValidatePattern('^[a-zA-Z0-9-]+/[a-zA-Z0-9_.-]+$')]
    [string] $Repository = $env:GITHUB_REPOSITORY
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (!$Repository -or ($Repository.Split('/')[1] -in '.', '..')) {
    throw 'Supply -Repository OWNER/REPO for the release links.'
}
if (!$IsWindows) { throw 'The ImGui tests require Windows x64.' }

function Invoke-DotnetChecked {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $args failed ($LASTEXITCODE)" }
}

function Invoke-InventoryTests([string] $Project, [string] $Framework) {
    Invoke-DotnetChecked build "./$Project/$Project.csproj" -c Release --nologo
    Invoke-DotnetChecked "./$Project/bin/Release/$Framework/$Project.dll"
}

Push-Location (Split-Path -Parent $PSScriptRoot)
$originalFont = $env:INVENTORYPLUS_TEST_FONT
try {
    $hostPath = $env:DALAMUD_HOME ?? "$env:APPDATA\XIVLauncher\addon\Hooks\dev"
    $hostVersion = [Reflection.AssemblyName]::GetAssemblyName((Resolve-Path "$hostPath/Dalamud.dll").Path).Version
    $manifest = Get-Content -Raw -LiteralPath 'InventoryPlus/InventoryPlus.json' | ConvertFrom-Json -AsHashtable
    if ($manifest.InternalName -cne 'InventoryPlus' -or $manifest.DalamudApiLevel -ne $hostVersion.Major) {
        throw "Unexpected plugin identity or incompatible Dalamud version ($hostVersion)."
    }
    Write-Host "Building InventoryPlus against Dalamud $hostVersion"
    Invoke-DotnetChecked build ./InventoryPlus/InventoryPlus.csproj -c Release --nologo '-p:DebugType=none' '-p:DebugSymbols=false'
    $outDir = (Resolve-Path 'InventoryPlus/bin/Release/net10.0-windows').Path
    $identity = [Reflection.AssemblyName]::GetAssemblyName("$outDir/InventoryPlus.dll")
    if ($identity.Name -cne $manifest.InternalName -or $identity.Version.ToString() -cne $manifest.AssemblyVersion) {
        throw 'Synchronize Version in InventoryPlus.csproj and AssemblyVersion in InventoryPlus.json.'
    }
    $version = $identity.Version
    $tag = if ($version.Revision -eq 0) { 'v' + $version.ToString(3) } else { "v$version" }

    Invoke-InventoryTests InventoryPlus.Tests net10.0
    $env:INVENTORYPLUS_TEST_FONT = $null
    Invoke-InventoryTests InventoryPlus.UiTests net10.0-windows
    if (Test-Path (Join-Path ([Environment]::GetFolderPath('Fonts')) 'segoeui.ttf')) {
        $env:INVENTORYPLUS_TEST_FONT = 'Segoe'
        Invoke-DotnetChecked ./InventoryPlus.UiTests/bin/Release/net10.0-windows/InventoryPlus.UiTests.dll
    }

    $dist = (New-Item -ItemType Directory -Force -Path 'dist').FullName
    $base = "https://github.com/$Repository"
    $index = "$base/releases/latest/download/repo.json"
    $download = "$base/releases/download/$tag/InventoryPlus.zip"
    $manifest.RepoUrl = $base
    # Dev plugins read the local file. Installed plugins use the tagged URL.
    $icon = [IO.File]::ReadAllBytes("$outDir/images/icon.png")
    if ($icon.Length -lt 24 -or [BitConverter]::ToString($icon, 0, 8) -ne '89-50-4E-47-0D-0A-1A-0A' -or
        [BitConverter]::ToString($icon, 16, 8) -ne '00-00-02-00-00-00-02-00') {
        throw 'Expected a 512 x 512 PNG in docs/images/icon.png.'
    }
    $manifest.IconUrl = "https://raw.githubusercontent.com/$Repository/$tag/docs/images/icon.png"
    $manifest.ImageUrls = @('Panel', 'Market', 'Sort', 'Protection', 'Discard' | ForEach-Object {
        if (!(Test-Path -LiteralPath "docs/images/$_.png")) { throw "Missing preview image $_" }
        "https://raw.githubusercontent.com/$Repository/$tag/docs/images/$_.png"
    })

    # Include exactly the plugin files. Never distribute the test or host libraries.
    $manifestPath = "$outDir/InventoryPlus.json"
    ConvertTo-Json -InputObject $manifest -Depth 10 | Set-Content -LiteralPath $manifestPath -Encoding utf8NoBOM
    $files = @("$outDir/InventoryPlus.dll", "$outDir/InventoryPlus.deps.json", $manifestPath)
    Compress-Archive -LiteralPath $files -DestinationPath "$dist/InventoryPlus.zip" -Force
    $archive = [IO.Compression.ZipFile]::OpenRead("$dist/InventoryPlus.zip")
    try {
        $expected = $files | ForEach-Object { Split-Path -Leaf $_ }
        if (Compare-Object $expected $archive.Entries.FullName -CaseSensitive) {
            throw 'Unexpected entries in the plugin package.'
        }
    } finally { $archive.Dispose() }

    $manifest.IsHide = $false
    $manifest.IsTestingExclusive = $false
    $manifest.DownloadLinkInstall = $download
    $manifest.DownloadLinkUpdate = $download
    $manifest.LastUpdate = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds().ToString()
    ConvertTo-Json -InputObject @($manifest) -Depth 10 | Set-Content "$dist/repo.json" -Encoding utf8NoBOM
    @('InventoryPlus.zip', 'repo.json') | ForEach-Object {
        $digest = (Get-FileHash -LiteralPath "$dist/$_" -Algorithm SHA256).Hash.ToLowerInvariant()
        "$digest  $_"
    } | Set-Content "$dist/SHA256SUMS.txt" -Encoding ascii

    $notes = @"
InventoryPlus $tag for Windows x64 and Dalamud API $($manifest.DalamudApiLevel).

Add this address under **/xlsettings → Experimental → Custom Plugin Repositories** and enable the entry.

~~~text
$index
~~~

Open **/xlplugins** and install InventoryPlus. Open your bags and type **/invplus**.
Keep only one copy enabled if you previously used a development build.

Open **Market value** or type **/invplus market** to estimate bag and retainer values.
This optional view requests home-world listing prices from Universalis using world and item IDs.
Estimates are before tax and exclude stacks without a price.

**Experimental third-party plugin.** Start in preview mode. Sales and discards have no undo.
[Read the usage and protection guide]($base/blob/$tag/docs/GUIDE.md) before enabling live actions.
"@
    $notes | Set-Content "$dist/release-notes.md" -Encoding utf8NoBOM
    if ($env:GITHUB_OUTPUT) { "tag=$tag" | Add-Content -LiteralPath $env:GITHUB_OUTPUT -Encoding utf8NoBOM }
    Write-Host "Built InventoryPlus $tag in $dist"
} finally {
    $env:INVENTORYPLUS_TEST_FONT = $originalFont
    Pop-Location
}
