[CmdletBinding(DefaultParameterSetName = 'Measure')]
param(
    [Parameter(Mandatory)][string]$Fixture,
    [Parameter(Mandatory, ParameterSetName = 'Prepare')][string]$SourceGame,
    [Parameter(Mandatory, ParameterSetName = 'Prepare')][string]$Package,
    [Parameter(Mandatory, ParameterSetName = 'Prepare')][string]$PackageSha256,
    [Parameter(Mandatory, ParameterSetName = 'Prepare')][string]$WavePath,
    [Parameter(Mandatory, ParameterSetName = 'Prepare')][string]$WaveManifest,
    [Parameter(Mandatory, ParameterSetName = 'Measure')][string]$Output,
    [Parameter(ParameterSetName = 'Measure')][ValidateRange(1, [int]::MaxValue)][int]$Runs = 10,
    [Parameter(Mandatory, ParameterSetName = 'Measure')][ValidateRange(1, [int]::MaxValue)][int]$ObservationMs,
    [Parameter(ParameterSetName = 'Measure')][switch]$FirstSinceBoot,
    [Parameter(ParameterSetName = 'Measure')][switch]$StartupOnly,
    [Parameter(ParameterSetName = 'Measure')][string]$Tab,
    [Parameter(ParameterSetName = 'Measure')][ValidateSet('Refresh saves','Clear','Fix load order','Fix Order','Updates','Installed','Discover')][string]$Button
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Assert-NoReparsePoint([string]$Path) {
    for ($item = Get-Item -LiteralPath $Path; $null -ne $item; $item = $item.Parent) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Reparse point in fixture path: $($item.FullName)"
        }
    }
}

$Fixture = [IO.Path]::GetFullPath($Fixture)
$marker = Join-Path $Fixture 'manager-timing-fixture.json'
$manager = Join-Path $Fixture 'SMM\Manager.exe'
$ini = Join-Path $Fixture 'SMM\bin\mod_manager.ini'
$game = Join-Path $Fixture 'Sheltered.exe'
$mods = Join-Path $Fixture 'mods'

if ($PSCmdlet.ParameterSetName -eq 'Prepare') {
    $SourceGame = (Get-Item -LiteralPath $SourceGame).FullName
    Assert-NoReparsePoint $SourceGame
    Assert-NoReparsePoint (Split-Path -Parent $Fixture)
    if (Test-Path -LiteralPath $Fixture) { throw "Use a new fixture directory: $Fixture" }
    if ($Fixture.StartsWith($SourceGame.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'The fixture cannot be inside its source install.'
    }
    if ((Get-FileHash -LiteralPath $Package).Hash -ne $PackageSha256) { throw 'Manager package hash mismatch.' }
    $wave = @( (Get-Content -LiteralPath $WaveManifest -Raw | ConvertFrom-Json).mods )
    if ($wave.Count -ne 11 -or @($wave.id | Sort-Object -Unique).Count -ne 11) {
        throw 'The wave manifest must identify 11 distinct mods.'
    }
    foreach ($mod in $wave) {
        if ([IO.Path]::GetFileName($mod.filename) -ne $mod.filename -or
            (Get-FileHash -LiteralPath (Join-Path $WavePath $mod.filename)).Hash -ne $mod.sha256) {
            throw "Wave package hash or filename mismatch: $($mod.filename)"
        }
    }

    # Game data only. Leave saves, Steam metadata, settings and previous packages in the source.
    & robocopy.exe $SourceGame $Fixture 'Sheltered.exe' /R:0 /W:0 /NJH /NJS /NFL /NDL /NP
    if ($LASTEXITCODE -ge 8 -or !(Test-Path -LiteralPath $game -PathType Leaf)) { throw 'Game executable copy failed.' }
    & robocopy.exe (Join-Path $SourceGame 'Sheltered_Data') (Join-Path $Fixture 'Sheltered_Data') /E /XJ /R:0 /W:0 /NJH /NJS /NFL /NDL /NP
    if ($LASTEXITCODE -ge 8) { throw 'Game data copy failed.' }
    Expand-Archive -LiteralPath $Package -DestinationPath $Fixture
    New-Item -ItemType Directory -Path $mods -Force | Out-Null
    foreach ($mod in $wave) {
        Expand-Archive -LiteralPath (Join-Path $WavePath $mod.filename) -DestinationPath $mods
    }
    $order = [ordered]@{ order = @($wave.id); mods = [ordered]@{} }
    foreach ($mod in $wave) { $order.mods[$mod.id] = @{ enabled = $true } }
    $order | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $mods 'loadorder.json') -Encoding UTF8
    New-Item -ItemType Directory -Path (Split-Path -Parent $ini) -Force | Out-Null
    @("GamePath=$game", 'EnableNexusIntegration=False', 'DevMode=False') |
        Set-Content -LiteralPath $ini -Encoding UTF8
    New-Item -ItemType Directory -Path (Join-Path $Fixture 'timing-temp') | Out-Null
    [ordered]@{
        fixture = $Fixture
        managerSha256 = (Get-FileHash -LiteralPath $manager).Hash
        packageSha256 = $PackageSha256
        mods = $wave
    } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $marker -Encoding UTF8
    Get-Item -LiteralPath $marker
    return
}

Assert-NoReparsePoint $Fixture
Assert-NoReparsePoint (Split-Path -Parent $ini)
Assert-NoReparsePoint (Join-Path $Fixture 'timing-temp')
$info = Get-Content -LiteralPath $marker -Raw | ConvertFrom-Json
if ($info.fixture -ne $Fixture -or $info.mods.Count -ne 11 -or !(Test-Path -LiteralPath $game -PathType Leaf)) {
    throw 'Fixture provenance or game path is missing.'
}
if ("GamePath=$game" -notin @(Get-Content -LiteralPath $ini)) { throw 'Manager settings point outside the fixture.' }
if (Get-Process -Name Manager -ErrorAction SilentlyContinue) { throw 'Close other Manager instances before measuring.' }
if (Test-Path -LiteralPath $Output) { throw 'Choose a new output file to retain the previous measurements.' }
if ($StartupOnly -and ($Tab -or $Button)) { throw 'Select startup-only or an action.' }

Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,WindowsBase
$references = @(
    [System.Windows.Automation.AutomationElement].Assembly.Location
    [System.Windows.Automation.ControlType].Assembly.Location
    [System.Windows.Rect].Assembly.Location
    'System.dll'
)
Add-Type -Path (Join-Path $PSScriptRoot 'ManagerTimingDesktop.cs') -ReferencedAssemblies $references
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
try {
    $env:TEMP = $env:TMP = Join-Path $Fixture 'timing-temp'
    $samples = [ManagerTimingDesktop]::Measure(
        $manager, $Runs, $ObservationMs, $FirstSinceBoot.IsPresent, $StartupOnly.IsPresent, $Tab, $Button)
} finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
}
if ((Get-FileHash -LiteralPath $manager).Hash -ne $info.managerSha256) {
    throw 'The measured Manager image differs from the fixture package.'
}

$summary = foreach ($group in ($samples | Group-Object Action)) {
    $xs = @($group.Group | Where-Object { $null -ne $_.Milliseconds } |
        ForEach-Object Milliseconds | Sort-Object)
    if (!$xs.Count) { continue }
    $middle = [int][Math]::Floor($xs.Count / 2)
    $median = if ($xs.Count % 2) { $xs[$middle] } else { ($xs[$middle - 1] + $xs[$middle]) / 2 }
    [pscustomobject]@{
        Action = $group.Name
        N = $xs.Count
        MedianMs = [Math]::Round($median, 1)
        P95Ms = [Math]::Round($xs[[int][Math]::Ceiling(0.95 * $xs.Count) - 1], 1)
    }
}
[ordered]@{
    utc = [DateTime]::UtcNow.ToString('o')
    machine = $env:COMPUTERNAME
    fixture = $info
    requestedRuns = $Runs
    observationMs = $ObservationMs
    startupOnly = $StartupOnly.IsPresent
    tab = $Tab
    button = $Button
    summary = @($summary)
    samples = $samples
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $Output -Encoding UTF8
$summary | Format-Table -AutoSize
$samples | Where-Object { $null -eq $_.Milliseconds } |
    Select-Object Action,Observation -Unique | Format-Table -Wrap
if (@($samples | Where-Object { $_.Action -like 'Manager *start*' -or $_.Action -like 'Manager first launch*' }).Count -ne $Runs) {
    throw 'One or more Manager starts did not reach the readiness check. See the raw receipt.'
}
if ($Tab -or $Button) {
    $targetAction = if ($Tab) { "Tab / $Tab" } else { 'Initial view' }
    if ($Button) { $targetAction += " / $Button" }
    if (@($samples | Where-Object { $_.Action -eq $targetAction -and $null -ne $_.Milliseconds }).Count -ne $Runs) {
        throw "One or more '$targetAction' actions did not reach the readiness check. See the raw receipt."
    }
}
