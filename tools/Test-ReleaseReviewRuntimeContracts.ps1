param([string]$RepoRoot = (Split-Path -Parent $PSScriptRoot))

$ErrorActionPreference = 'Stop'
$failures = 0
function Assert-Contract([string]$Name, [bool]$Pass) {
    if ($Pass) { Write-Output "PASS $Name" }
    else { Write-Output "FAIL $Name"; $script:failures++ }
}

$menu = Get-Content -Raw -LiteralPath "$RepoRoot\ShelteredAPI\Harmony\MainMenuPatches.cs"
$proxy = Get-Content -Raw -LiteralPath "$RepoRoot\ShelteredAPI\Saves\Runtime\PlatformSaveProxy.cs"
Assert-Contract 'returning to the menu clears custom routing before any slot is selected' (
    $menu -match '(?s)void Postfix\(MainMenu __instance\)\s*\{\s*try\s*\{\s*SaveRuntimeState\.ClearActiveCustomSession\(\);')
Assert-Contract 'save existence checks leave the filesystem alone' (
    $proxy -match 'File\.Exists\(DirectoryProvider\.EntryPath\(entry\.scenarioId, entry\.absoluteSlot, false\)\)')

$plugin = Get-Content -Raw -LiteralPath "$RepoRoot\ModAPI\Core\PluginManager.cs"
$activation = [regex]::Match($plugin, '(?s)private void ActivatePluginTypes\(.*?\r?\n        \}').Value
$start = $activation.IndexOf('plugin.Start(ctx);')
$registered = @('_plugins', '_updates', '_shutdown', '_sceneEvents', '_sessionEvents') |
    Where-Object { $activation.IndexOf($_ + '.Add(') -gt $start }
Assert-Contract 'only plugins that finish Start enter any lifecycle list' ($start -ge 0 -and @($registered).Count -eq 5)

if ($failures) { exit 1 }
