param([string]$RepoRoot = (Split-Path -Parent $PSScriptRoot))

$ErrorActionPreference = 'Stop'
$menu = Get-Content -Raw -LiteralPath "$RepoRoot/ShelteredAPI/Harmony/MainMenuPatches.cs"
$startup = [regex]::Match($menu, '(?s)void Postfix\(MainMenu __instance\).*?private static void TryShowStartupCondensePrompt').Value
$organize = $startup.IndexOf('SaveCondenseManager.CheckOnStartup()', [StringComparison]::Ordinal)
$load = $startup.IndexOf('HandleAutoLoad(', [StringComparison]::Ordinal)
$checks = [ordered]@{
    'Always organize runs before startup auto-load' = $organize -ge 0 -and $organize -lt $load
    'Startup auto-load requires the selected save identity' = $menu.Contains('TryResolveAutoLoadSlot')
}
$failed = 0
foreach ($item in $checks.GetEnumerator()) {
    if ($item.Value) { Write-Output "PASS $($item.Key)" }
    else { Write-Output "FAIL $($item.Key)"; $failed++ }
}
Write-Output "Launch routing: $($checks.Count - $failed) passed, $failed failed, 0 skipped."
exit [int]($failed -ne 0)
