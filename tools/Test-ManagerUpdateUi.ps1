param(
    [Parameter(Mandatory = $true)][string]$PublishedRc6Package,
    [Parameter(Mandatory = $true)][string]$CandidatePackage,
    [Parameter(Mandatory = $true)][string]$LegacySmm
)

$ErrorActionPreference = 'Stop'
$rc6Hash = 'B3B7336A76D83521587AE5758ADF77861C065B995CC093B1252C85BEF03362C3'
if ((Get-FileHash -LiteralPath $PublishedRc6Package -Algorithm SHA256).Hash -ne $rc6Hash) {
    throw 'The fixture requires the published rc.6 update archive.'
}

Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,WindowsBase,System.IO.Compression.FileSystem
$references = @(
    [System.Windows.Automation.AutomationElement].Assembly.Location
    [System.Windows.Automation.ControlType].Assembly.Location
    [System.Windows.Rect].Assembly.Location
    'System.dll'
)
Add-Type -Path @("$PSScriptRoot\performance\ManagerTimingDesktop.cs", "$PSScriptRoot\ManagerUpdateUi.ContractFixture.cs") -ReferencedAssemblies $references

$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$root = Join-Path $tempRoot ('smm-update-ui-' + [guid]::NewGuid().ToString('N'))
$game = Join-Path $root 'game'
$current = Join-Path $game 'SMM'
$stage = Join-Path $root 'stage\SMM'
$backup = Join-Path $root 'backup_1'
$wrapper = Join-Path $game 'SMM_Steam_v1.2.2'
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
$oldNoUi = $env:SMM_UPDATER_NO_UI
try {
    [IO.Compression.ZipFile]::ExtractToDirectory($PublishedRc6Package, $game)
    [IO.Compression.ZipFile]::ExtractToDirectory($CandidatePackage, (Split-Path -Parent $stage))
    New-Item -ItemType Directory -Path "$wrapper\SMM", "$wrapper\mods\Old", "$game\mods\Current", "$root\logs" -Force | Out-Null
    Copy-Item -LiteralPath "$LegacySmm\Manager.exe", "$LegacySmm\ModAPI.dll" -Destination "$wrapper\SMM"
    Set-Content -LiteralPath "$game\Sheltered.exe" -Value 'Synthetic fixture. Do not launch.' -Encoding ASCII
    Set-Content -LiteralPath "$wrapper\mods\Old\fixture.txt", "$game\mods\Current\fixture.txt" -Value 'fixture' -Encoding ASCII
    Set-Content -LiteralPath "$current\bin\mod_manager.ini" -Value @(
        "GamePath=$game\Sheltered.exe"
        'EnableNexusIntegration=false'
        'LastSeenReleaseNoticeVersion=2.0.0'
    ) -Encoding ASCII
    $env:TEMP = "$root\logs"
    $env:TMP = $env:TEMP
    $env:SMM_UPDATER_NO_UI = '1'
    Copy-Item -LiteralPath "$stage\ManagerUpdater.exe" -Destination "$root\ManagerUpdater.exe"
    [ManagerTimingDesktop]::VerifyDelayedUpgradeImport("$root\ManagerUpdater.exe", $current, $stage, $backup)
    Write-Output 'PASS rc.6 update stays healthy while the import question is unanswered for over 30 seconds'
}
catch {
    Get-ChildItem -LiteralPath "$root\logs\ShelteredModManager" -Filter 'ManagerUpdater-*.log' -ErrorAction SilentlyContinue |
        ForEach-Object { Get-Content -LiteralPath $_.FullName -Tail 12 }
    throw
}
finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
    $env:SMM_UPDATER_NO_UI = $oldNoUi
    if ($root.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
    }
}
