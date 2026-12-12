param([string]$RepoRoot = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
function Read-Source([string]$Path) { Get-Content (Join-Path $RepoRoot $Path) -Raw }
$install = Read-Source 'Manager/Core/Services/NexusInstallService.cs'
$nexus = Read-Source 'Manager/Views/NexusModsTab.cs'
$profiles = Read-Source 'Manager/Views/ModManagerTab.cs'
$persistence = Read-Source 'ModAPI/Persistence/SaveSystemImpl.cs'
$plugins = Read-Source 'ModAPI/Core/PluginManager.cs'
$scenarios = Read-Source 'ShelteredAPI/Saves/ScenarioSaves.cs'
$runtime = Read-Source 'ShelteredAPI/Saves/Runtime/SaveRuntimeState.cs'
$registry = Read-Source 'ShelteredAPI/Saves/SaveRegistryCore.cs'
$models = Read-Source 'ShelteredAPI/Saves/Models.cs'
$checks = [ordered]@{
    '#12 local and Nexus use the shared multi-package selector' = (($install -match 'SelectArchiveMods') -and ($nexus -match 'SelectArchiveMods') -and ($install -notmatch 'Shallowest mod wins'))
    '#5 profile overwrite requires confirmation before saving' = ($profiles -match '(?s)private void SaveNewProfile\(\).*?ConfirmProfileOverwrite.*?SaveProfile')
    '#6 profile synchronization retains and identifies missing mods' = (($profiles -match 'SaveProfileKeepingMissing') -and ($profiles -match 'Missing mods'))
    '#8 failed plugin registration rolls back and empty registries skip writes' = (($plugins -match 'BeginRegistration') -and ($persistence -match '_registeredData.Count == 0'))
    '#25 re-registering without a callback removes it' = ($persistence -match '_migrationCallbacks.Remove\(key\)')
    '#22 public list and get return detached entries' = (($registry -match 'results\[i\] = entries\[i\].Copy\(') -and ($registry -match 'e.id == saveId\) return e.Copy\('))
    '#11 CreateNext delegates without mutating options' = ($scenarios -match '(?s)public static SaveEntry CreateNext\([^}]+CreateSave\(options\);')
    '#18 scenario session operations exclude Standard and mirrors' = (($runtime -match 'HasActiveScenarioSession') -and ($runtime -match '_activeMirroredVanillaSession == null'))
    '#23 queued reservation changes reach public subscribers' = ($runtime -match 'RaiseReservationChanged\(')
    '#14 unsupported extraJson points the mod author to RegisterModData' = ($registry -match '(?s)WarnUnsupportedExtraJson.*RegisterModData')
    '#15 save IDs are described as opaque slot identifiers' = ($models -match 'Opaque identifier' -and $models -notmatch 'GUID string')
}
$passed = 0
foreach ($check in $checks.GetEnumerator()) {
    if ($check.Value) { "PASS $($check.Key)"; $passed++ } else { "FAIL $($check.Key)" }
}
$failed = $checks.Count - $passed
"Full review source contracts: $passed passed, $failed failed, 0 skipped."
if ($failed -gt 0) { exit 1 }
