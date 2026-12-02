param(
    [ValidateSet('steam','epic')][string]$Platform,
    [ValidateSet('legacy-a','legacy-b')][string]$Leg,
    [string]$ResultRoot
)
$ErrorActionPreference = 'Stop'
$base = $PSScriptRoot
$local = Join-Path $base $Platform
$cfg = Get-Content -LiteralPath (Join-Path $local 'config.json') -Raw | ConvertFrom-Json
$game = $cfg.game
$copyExe = Join-Path $game "$($cfg.exe).exe"
$smm = Join-Path $game 'SMM'
$mods = Join-Path $game 'mods'
$orderPath = Join-Path $mods 'loadorder.json'
$native = Join-Path $game 'saves\savedata_03.dat'
$launch = Join-Path $local 'Invoke-LiveGateBoot.ps1'
$managerExe = Join-Path $smm 'Manager.exe'
$mode = $Leg.Substring($Leg.Length - 1)
$ids = if ($mode -eq 'a') {@('coolnether123.lifespan')} else {@('com.procreation.framework','coolnether123.bunkerrandomlocation')}
$null = New-Item -ItemType Directory -Path $ResultRoot
Add-Type -Path (Join-Path $base 'LiveGatePrivateDesktop.cs')

function Wait-LaunchAdmission([string]$Label) {
    $observation = & (Join-Path $base 'Wait-R3LaunchAdmission.ps1') -Platform $Platform -Label "$Leg-$Label"
    $observation | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $ResultRoot "$Label-admission.json") -Encoding UTF8
}

function Write-Result([string]$Name, $Value) {
    $Value | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $ResultRoot "$Name.json") -Encoding UTF8
}

function Read-InstalledMods {
    foreach ($folder in Get-ChildItem -LiteralPath $mods -Directory) {
        $about = Join-Path $folder.FullName 'About\About.json'
        if (-not (Test-Path -LiteralPath $about)) { continue }
        $manifest = Get-Content -LiteralPath $about -Raw | ConvertFrom-Json
        if ($manifest.id -in $ids) {
            [pscustomobject]@{id=$manifest.id; version=$manifest.version; folder=$folder.Name; path=$folder.FullName}
        }
    }
}

function Invoke-ManagerUi([string]$Label, [string[]]$Packages) {
    $uiResult = Join-Path $ResultRoot $Label
    $null = New-Item -ItemType Directory -Path $uiResult
    Wait-LaunchAdmission $Label
    if (Get-Process -Name Manager -ErrorAction SilentlyContinue) { throw 'A Manager process is already open.' }
    $env:SMM_LIVEGATE_MANAGER_ROOT = $game
    $env:SMM_LIVEGATE_MANAGER_EVIDENCE = $uiResult
    $env:SMM_LIVEGATE_MANAGER_MODE = $mode
    $env:SMM_LIVEGATE_MANAGER_PACKAGES = $Packages -join '|'
    if ($Label -eq 'migration-import') { $env:SMM_LIVEGATE_FRESH_IMPORT = '1' }
    $runner = Join-Path $base 'LiveGateMigrationUi.exe'
    $child = $null
    try {
        $child = [LiveGatePrivateDesktop]::new($runner, $smm)
        if ($child.GetExecutable() -ne $runner) { throw 'Private desktop runner image differs.' }
        $deadline = (Get-Date).AddSeconds(80)
        do {
            $errorPath = Join-Path $uiResult 'error.txt'
            if (Test-Path -LiteralPath $errorPath) { throw (Get-Content -LiteralPath $errorPath -Raw) }
            if ($Label -eq 'migration-import' -and (Test-Path -LiteralPath (Join-Path $uiResult 'migration-import-complete.png'))) { return }
            if (Test-Path -LiteralPath (Join-Path $uiResult 'ui-proof.txt')) { return }
            if (-not $child.IsRunning()) { throw 'Manager test window exited without proof.' }
            Start-Sleep -Milliseconds 500
        } while ((Get-Date) -lt $deadline)
        throw "Manager UI did not complete $Label."
    } finally {
        if ($child) { $child.Dispose() }
        Remove-Item Env:SMM_LIVEGATE_MANAGER_PACKAGES -ErrorAction SilentlyContinue
        Remove-Item Env:SMM_LIVEGATE_FRESH_IMPORT -ErrorAction SilentlyContinue
    }
}

function Invoke-Game([string]$Phase) {
    $proofDir = Join-Path $ResultRoot $Phase
    if ($Phase -in 'read-stock-a','read-a') {
        $members = @([IO.File]::ReadAllLines((Join-Path $ResultRoot 'seed-a/legacy-state.txt')) | ForEach-Object {
            if ($_ -match '^age\|([0-9]+)\|') { $Matches[1] }
        })
        if ($members.Count -lt 2) { throw 'The native seed did not identify two children.' }
        $env:SMM_LIVEGATE_AGE_MEMBER_IDS = $members -join ','
    }
    try { & $launch -ResultRoot $proofDir -LegacySeed -LegacyMode $Phase }
    catch {
        if ($Phase -notin 'seed-a','seed-b' -or $_.Exception.Message -ne 'Legacy copy did not complete the native save within the fixture deadline.' -or (Test-Path -LiteralPath $native)) { throw }
        $first = "$proofDir-timeout"
        Move-Item -LiteralPath $proofDir -Destination $first
        & $launch -ResultRoot $proofDir -LegacySeed -LegacyMode $Phase -RetryLegacySeed -LegacyFirstProof (Join-Path $first 'first-launch-proof.json')
    }
    if ($LASTEXITCODE) { throw "The copied game exited $LASTEXITCODE in $Phase." }
    $proof = Get-Content -LiteralPath (Join-Path $proofDir 'first-launch-proof.json') -Raw | ConvertFrom-Json
    if (-not $proof.actualRegistryMatches -or -not $proof.copiedKeyCreated -or -not $proof.cleanExit -or $proof.failure) {
        throw "The copy identity or native run was unverified in $Phase."
    }
}

function Confirm-NativeHash([string]$Expected) {
    if ((Get-FileHash -LiteralPath $native).Hash -ne $Expected) { throw 'Native save bytes changed during upgrade.' }
}

$seed = Join-Path $ResultRoot "seed-$mode"
Invoke-Game "seed-$mode"
$nativeHash = (Get-FileHash -LiteralPath $native).Hash
Copy-Item -LiteralPath $native -Destination (Join-Path $seed 'savedata_03.dat')
if ($mode -eq 'b') {
    $familyData = Join-Path $mods 'ModAPI\Saves\Standard\Slot_3\mods\com.procreation.framework\data.json'
    $firstSidecar = Join-Path $smm 'livegate-first-family-data.json'
    if (Test-Path -LiteralPath $firstSidecar) {
        Copy-Item -LiteralPath $firstSidecar -Destination (Join-Path $seed 'family-data-first.json')
    }
    $familySave = Get-Content -LiteralPath $familyData -Raw | ConvertFrom-Json
    Copy-Item -LiteralPath $familyData -Destination (Join-Path $seed 'family-data.json')
    $pregnancyEntry = $familySave.entries | Where-Object key -eq 'ProcreationFramework.PregnancyData'
    $pregnancySave = $pregnancyEntry.json | ConvertFrom-Json
    $pregnancies = @($pregnancySave.pregnancies | Where-Object { $null -ne $_ })
    Write-Result 'rc6-pregnancy-seed-proof' @{count=$pregnancies.Count; dataSha256=(Get-FileHash -LiteralPath $familyData).Hash; nativeSha256=$nativeHash}
    if ($pregnancies.Count -ne 1) { throw 'RC6 did not write the witnessed pregnancy to its save data. Carryover cannot be tested from this seed.' }
}
if ($mode -eq 'a') {
    foreach ($file in 'livegate-first-native.dat','livegate-age-pass-1.json','livegate-age-pass-2.json','livegate-age-pass-1.json.txt','livegate-age-pass-2.json.txt') {
        Copy-Item -LiteralPath (Join-Path $smm $file) -Destination (Join-Path $seed $file)
    }
    Invoke-Game 'read-stock-a'
    $stockRead = Join-Path $ResultRoot 'read-stock-a'
    Copy-Item -LiteralPath (Join-Path $smm 'livegate-embedded-age.json') -Destination (Join-Path $stockRead 'embedded-age.json')
    Copy-Item -LiteralPath (Join-Path $smm 'livegate-embedded-age.json.txt') -Destination (Join-Path $stockRead 'embedded-age.json.txt')
    $seedAges = @([IO.File]::ReadAllLines((Join-Path $seed 'legacy-state.txt')) | ForEach-Object { ($_ -split '\|')[0..2] -join '|' })
    $stockAges = @([IO.File]::ReadAllLines((Join-Path $stockRead 'legacy-state.txt')) | ForEach-Object { ($_ -split '\|')[0..2] -join '|' })
    Write-Result 'stock-reload-proof' @{before=$seedAges; after=$stockAges; differences=@(Compare-Object $seedAges $stockAges)}
    Confirm-NativeHash $nativeHash
}
$originalOrder = Get-Content -LiteralPath $orderPath -Raw | ConvertFrom-Json
$beforeMods = @(Read-InstalledMods)
if ($beforeMods.Count -ne $ids.Count) { throw 'The expected legacy mods are absent.' }
Write-Result 'starting-state' @{nativeSha256=$nativeHash; order=$originalOrder.order; mods=$beforeMods}
if ($mode -eq 'a') {
    & python (Join-Path $base 'stage-legacy.py') $Platform upgrade-a $ResultRoot
    if ($LASTEXITCODE) { throw 'Staging the exact candidate for wrapper import failed.' }
    Invoke-ManagerUi 'migration-import' @()
    $backups = @(Get-ChildItem -LiteralPath (Join-Path $smm 'Backups') -Directory -Filter 'pre-2.0-*')
    if ($backups.Count -ne 1) { throw 'Expected exactly one pre-upgrade save backup.' }
    $backup = $backups[0].FullName
    $dll = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($managerExe))
    $flags = [Reflection.BindingFlags]::Static -bor [Reflection.BindingFlags]::NonPublic
    $verify = $dll.GetType('Smm.FirstRun.PreUpgradeSaveBackup',$true).GetMethod('Verify',$flags)
    $null = $verify.Invoke($null,[object[]]@($backup))
    if ((Get-FileHash -LiteralPath (Join-Path $backup 'saves\savedata_03.dat')).Hash -ne $nativeHash) {
        throw 'First-run backup has different native save bytes.'
    }
    $wrapper = if ($Platform -eq 'steam') {'SMM_Steam-GOG_v1.2.2'} else {'SMM_Epic_v1.2.2'}
    $marker = Join-Path $smm "Backups\import-$wrapper\state.txt"
    if ((Get-Content -LiteralPath $marker -Raw).Trim() -ne 'imported') { throw 'Wrapper import was not recorded.' }
    Write-Result 'backup-proof' @{ backupPath=$backup; nativeSha256=$nativeHash; marker=$marker }
    $ini = Join-Path $smm 'bin\mod_manager.ini'
    @((Get-Content -LiteralPath $ini | Where-Object {$_ -notmatch '^(EnableNexusIntegration|LastSeenReleaseNoticeVersion)='}), 'EnableNexusIntegration=False','LastSeenReleaseNoticeVersion=2.0.0') | Set-Content -LiteralPath $ini -Encoding UTF8
    & python (Join-Path $base 'stage-legacy.py') $Platform candidate-probe $ResultRoot
    if ($LASTEXITCODE) { throw 'Installing the 2.0-built test probe failed.' }
    Confirm-NativeHash $nativeHash
    $skip = Join-Path $ResultRoot 'skip-a'
    Invoke-Game 'skip-a'
    $runtime = (Get-Content -LiteralPath (Join-Path $skip 'legacy-state.txt') -Raw).Trim()
    if ($runtime -ne 'Lifespan legacy assembly absent.') { throw 'The Lifespan 1.2.2 assembly was present during candidate startup.' }
    Write-Result 'legacy-skip-proof' @{ runtime=$runtime }
} else {
    $script = Join-Path $base 'Upgrade-SmmRc6.ps1'
    $package = 'F:\Dev\SmmRelease\2.0.0-candidate-r3\ShelteredModManager-2.0.0-Update.zip'
    $ini = Join-Path $smm 'bin\mod_manager.ini'
    @("GamePath=$copyExe",'EnableNexusIntegration=False','LastSeenReleaseNoticeVersion=2.0.0') | Set-Content -LiteralPath $ini -Encoding ASCII
    Wait-LaunchAdmission 'rc6-upgrade'
    try {
        & $script -SmmPath $smm -PackagePath $package -StagingRoot $ResultRoot
    } finally {
        $owned = @(Get-CimInstance Win32_Process -Filter "Name='Manager.exe'" | Where-Object ExecutablePath -EQ $managerExe)
        foreach ($row in $owned) {
            $p = Get-Process -Id $row.ProcessId -ErrorAction SilentlyContinue
            if ($p -and $p.Path -eq $managerExe) {
                $null = $p.CloseMainWindow()
                if (-not $p.WaitForExit(8000)) { $p.Kill(); $p.WaitForExit() }
            }
        }
    }
    $backups = @(Get-ChildItem -LiteralPath (Join-Path $game '_smm_update') -Directory -Filter 'rc6-backup-*')
    if ($backups.Count -ne 1) { throw 'Expected exactly one RC6 upgrade backup.' }
    $updatedHash = (Get-FileHash -LiteralPath $managerExe).Hash
    $candidateHash = (Get-FileHash -LiteralPath (Join-Path $local 'legacy-compiler\candidate\SMM\Manager.exe')).Hash
    if ($updatedHash -ne $candidateHash) { throw 'The upgraded Manager differs from candidate-r3.' }
    Write-Result 'backup-proof' @{ backupPath=$backups[0].FullName; nativeSha256=$nativeHash; candidateManagerSha256=$updatedHash }
}
Confirm-NativeHash $nativeHash
$beforeReplacement = Get-Content -LiteralPath $orderPath -Raw | ConvertFrom-Json
if (($originalOrder.order -join '|') -ine ($beforeReplacement.order -join '|')) { throw 'The upgrade changed the mod load order.' }
$packages = @(foreach ($id in $ids) {
    $pkg = $cfg.mods | Where-Object id -eq $id
    $path = Join-Path 'F:\Dev\SmmRelease\mods-wave-r4' $pkg.filename
    if ((Get-FileHash -LiteralPath $path).Hash -ne $pkg.sha256) { throw "The assigned r4 ZIP changed for $id." }
    $path
})
Invoke-ManagerUi 'migration-replacement' $packages
$afterMods = @(Read-InstalledMods)
$orderAfter = Get-Content -LiteralPath $orderPath -Raw | ConvertFrom-Json
if (($beforeReplacement.order -join '|') -ine ($orderAfter.order -join '|')) { throw 'Replacing the mod packages changed the load order.' }
foreach ($id in $ids) {
    $old = @($beforeMods | Where-Object id -eq $id)
    $new = @($afterMods | Where-Object id -eq $id)
    $pkg = $cfg.mods | Where-Object id -eq $id
    if ($old.Count -ne 1 -or $new.Count -ne 1 -or $old[0].folder -ne $new[0].folder -or $new[0].version -ne $pkg.version) {
        throw "The file install did not leave a single r4 $id in its installed folder."
    }
}
Write-Result 'replacement-proof' @{before=$beforeMods; after=$afterMods; order=$orderAfter.order}
Confirm-NativeHash $nativeHash
$loaded = Join-Path $ResultRoot "read-$mode"
Invoke-Game "read-$mode"
if ($mode -eq 'a') {
    Copy-Item -LiteralPath (Join-Path $smm 'livegate-embedded-age.json') -Destination (Join-Path $loaded 'embedded-age.json')
    Copy-Item -LiteralPath (Join-Path $smm 'livegate-embedded-age.json.txt') -Destination (Join-Path $loaded 'embedded-age.json.txt')
}
$beforeState = [IO.File]::ReadAllLines((Join-Path $seed 'legacy-state.txt'))
$afterState = [IO.File]::ReadAllLines((Join-Path $loaded 'legacy-state.txt'))
if ($mode -eq 'a') {
    $beforeState = @($beforeState | ForEach-Object { ($_ -split '\|')[0..2] -join '|' })
    $afterState = @($afterState | ForEach-Object { ($_ -split '\|')[0..2] -join '|' })
}
$differences = @(Compare-Object $beforeState $afterState)
Write-Result 'carryover-proof' @{before=$beforeState; after=$afterState; differences=$differences; nativeSha256=$nativeHash }
if ($differences.Count) { throw 'The native save loaded with different legacy mod state.' }
"$Platform $Leg verified the upgrade and in-place replacement on the native save."
