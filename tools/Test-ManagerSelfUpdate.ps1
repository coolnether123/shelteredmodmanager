param(
    [string]$RepoRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$CandidatePackage,
    [string]$PublishedRc6Package,
    [string]$CompiledSmm,
    [switch]$ReviewOnly,
    [switch]$HungStartupOnly,
    [switch]$SlowStartupOnly
)

$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath($RepoRoot)
if (!$CompiledSmm) { $CompiledSmm = Join-Path $repoRoot 'Dist\SMM' }
$updater = Join-Path $CompiledSmm 'ManagerUpdater.exe'
if (-not (Test-Path -LiteralPath $updater)) {
    throw "ManagerUpdater.exe was not built: $updater"
}

$testRoot = [IO.Path]::GetFullPath((Join-Path $repoRoot ('artifacts\manager-update-test-' + [Guid]::NewGuid().ToString('N'))))
$crossVolumeStageRoot = [IO.Path]::GetFullPath((Join-Path $env:TEMP ('smm-cross-volume-stage-' + [Guid]::NewGuid().ToString('N'))))
$artifactsRoot = [IO.Path]::GetFullPath((Join-Path $repoRoot 'artifacts')) + [IO.Path]::DirectorySeparatorChar
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + [IO.Path]::DirectorySeparatorChar
if (-not $testRoot.StartsWith($artifactsRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Refusing to use a self-update test folder outside artifacts: $testRoot"
}
if (-not $crossVolumeStageRoot.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Refusing to use a cross-volume stage folder outside TEMP: $crossVolumeStageRoot"
}

function New-TestTree {
    param(
        [string]$Root,
        [string]$ManagerPath
    )

    New-Item -ItemType Directory -Path (Join-Path $Root 'bin') -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $Root 'Doorstop\x86') -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $Root 'Doorstop\x64') -Force | Out-Null
    if ([string]::IsNullOrEmpty($ManagerPath)) { $ManagerPath = $script:fakeManagerPath }
    Copy-Item -LiteralPath $ManagerPath -Destination (Join-Path $Root 'Manager.exe')
    @(
        'ManagerUpdater.exe',
        'ModAPI.dll',
        'bin\ShelteredAPI.dll',
        'bin\Doorstop.dll',
        'bin\0Harmony.dll',
        'Doorstop\x86\winhttp.dll',
        'Doorstop\x64\winhttp.dll'
    ) | ForEach-Object {
        Set-Content -LiteralPath (Join-Path $Root $_) -Value 'test payload' -Encoding ASCII
    }
}

function Invoke-Updater {
    param(
        [string]$Current,
        [string]$Staged,
        [string]$Backup
    )

    $arguments = @(
        '--parent-pid', '2147483646',
        '--current', ('"{0}"' -f $Current),
        '--staged', ('"{0}"' -f $Staged),
        '--backup', ('"{0}"' -f $Backup),
        '--restart', ('"{0}"' -f (Join-Path $Current 'Manager.exe'))
    )
    $process = Start-Process -FilePath $updater -ArgumentList $arguments -Wait -PassThru -WindowStyle Hidden
    return $process.ExitCode
}

function Test-SlowStartup {
    $slowRoot = Join-Path $testRoot 'slow-startup'
    $current = Join-Path $slowRoot 'SMM'
    $staged = Join-Path $slowRoot 'staged-SMM'
    $backup = Join-Path $slowRoot 'backup-SMM'
    $slow = Join-Path $testRoot 'SlowHealthyManager.exe'
    Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Threading;

public static class SlowHealthyManager
{
    public static void Main(string[] args)
    {
        int index = Array.IndexOf(args, "--update-health-file");
        if (index < 0 || index + 1 == args.Length)
            return;

        string ready = args[index + 1];
        // Model a library discovery with regular work and readiness after 60 s.
        for (int scan = 0; scan < 6; scan++)
        {
            File.AppendAllText(ready + ".progress", ".");
            Thread.Sleep(11000);
        }
        File.WriteAllText(ready, "ready");
        Thread.Sleep(2000);
    }
}
'@ -OutputAssembly $slow -OutputType WindowsApplication
    New-TestTree -Root $current
    New-TestTree -Root $staged -ManagerPath $slow
    $marker = Join-Path $current 'known-good.dll'
    [IO.File]::WriteAllText($marker, 'previous installation')
    $exitCode = Invoke-Updater -Current $current -Staged $staged -Backup $backup
    if ($exitCode -ne 0 -or (Test-Path -LiteralPath $marker) -or
        -not (Test-Path -LiteralPath (Join-Path $backup 'known-good.dll'))) {
        throw "The updater rolled back a Manager that kept reporting startup progress (exit $exitCode)."
    }
    Write-Host 'Slow Manager startup with progress passed.'
}

function Test-HungStartup {
    $hangRoot = Join-Path $testRoot 'hung-startup'
    $current = Join-Path $hangRoot 'SMM'
    $staged = Join-Path $hangRoot 'staged-SMM'
    $backup = Join-Path $hangRoot 'backup-SMM'
    $hung = Join-Path $testRoot 'HungManager.exe'
    Add-Type -TypeDefinition 'public static class HungManager { public static void Main() { System.IO.File.WriteAllText(System.Environment.GetEnvironmentVariable("SMM_TEST_HUNG_PID"), System.Diagnostics.Process.GetCurrentProcess().Id.ToString()); System.Threading.Thread.Sleep(System.Threading.Timeout.Infinite); } }' -OutputAssembly $hung -OutputType WindowsApplication
    New-TestTree -Root $current
    New-TestTree -Root $staged -ManagerPath $hung
    $marker = Join-Path $current 'known-good.dll'
    [IO.File]::WriteAllText($marker, 'previous installation')
    $env:SMM_TEST_HUNG_PID = Join-Path $hangRoot 'hung.pid'
    $arguments = @('--parent-pid','0','--current',('"{0}"' -f $current),
        '--staged',('"{0}"' -f $staged),'--backup',('"{0}"' -f $backup),
        '--restart',('"{0}"' -f (Join-Path $current 'Manager.exe')), '--restart-on-rollback','false')
    $process = Start-Process -FilePath $updater -ArgumentList $arguments -PassThru -WindowStyle Hidden
    try {
        if (-not $process.WaitForExit(75000)) { throw 'The updater kept waiting for a hung Manager.' }
        if ($process.ExitCode -ne 1 -or -not (Test-Path -LiteralPath $marker) -or
            -not (Test-Path -LiteralPath $env:SMM_TEST_HUNG_PID)) {
            throw 'A hung Manager must be stopped and the previous installation restored.'
        }
        $childId = [int](Get-Content -LiteralPath $env:SMM_TEST_HUNG_PID)
        if (Get-Process -Id $childId -ErrorAction SilentlyContinue) { throw 'Hung Manager still running after rollback.' }
    } finally {
        if (-not $process.HasExited) { $process.Kill(); $process.WaitForExit() }
        if (Test-Path -LiteralPath $env:SMM_TEST_HUNG_PID) {
            $child = Get-Process -Id ([int](Get-Content -LiteralPath $env:SMM_TEST_HUNG_PID)) -ErrorAction SilentlyContinue
            if ($child -and $child.Path -eq (Join-Path $current 'Manager.exe')) {
                $child.Kill()
                $child.WaitForExit()
            }
        }
        Remove-Item Env:SMM_TEST_HUNG_PID
    }
}

function Assert-SameFile([string]$Left, [string]$Right) {
    if ((Get-FileHash -LiteralPath $Left).Hash -ne (Get-FileHash -LiteralPath $Right).Hash) {
        throw "File changed during update: $Right"
    }
}

function Test-RecoveryAcrossUpdates {
    $game = [IO.Path]::Combine($testRoot, 'two-updates')
    $current = Join-Path $game 'SMM'
    New-TestTree -Root $current
    $save = Join-Path $game 'saves\savedata_01.dat'
    New-Item -ItemType Directory -Path (Split-Path -Parent $save) | Out-Null
    [IO.File]::WriteAllText($save, 'original pre-2.0 save')
    $manager = [Reflection.Assembly]::LoadFile((Join-Path $CompiledSmm 'Manager.exe'))
    $type = $manager.GetType('Smm.FirstRun.PreUpgradeSaveBackup', $true)
    $bindings = [Reflection.BindingFlags]'Instance,Public,NonPublic'
    $constructor = $type.GetConstructor($bindings, $null, [type[]]@([string]), $null)
    $snapshot = $constructor.Invoke([object[]]@($game))
    $original = $type.GetMethod('Ensure', $bindings).Invoke($snapshot, @())

    $receipt = 'Backups\legacy-import\state.txt'
    $displaced = 'Backups\legacy-import\previous\PlayerMod\player.txt'
    $tidied = 'Backups\old-1.2.2\SMM_Steam_v1.2.2\SMM\ModAPI.dll'
    foreach ($relative in @($receipt, $displaced, $tidied)) {
        $path = Join-Path $current $relative
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $path) | Out-Null
        [IO.File]::WriteAllText($path, $relative)
    }
    $updateRoot = Join-Path $game '_smm_update'
    foreach ($generation in 1, 2) {
        [IO.File]::WriteAllText($save, "upgraded save generation $generation")
        $staged = Join-Path $game "staged-$generation"
        New-TestTree -Root $staged
        $code = Invoke-Updater -Current $current -Staged $staged -Backup (Join-Path $updateRoot "backup_$generation")
        if ($code -ne 0) { throw "Update $generation failed with exit $code." }

        # Exercise the same first-run path that would capture already-upgraded saves.
        $null = $type.GetMethod('Ensure', $bindings).Invoke($snapshot, @())
    }
    if (Test-Path -LiteralPath (Join-Path $updateRoot 'backup_1')) { throw 'The first rollback copy survived pruning.' }
    # Settings calls this restore operation after the player confirms.
    $type.GetMethod('Restore', $bindings).Invoke($snapshot, @())
    if ([IO.File]::ReadAllText($save) -ne 'original pre-2.0 save') {
        throw 'Settings restore did not recover the original pre-2.0 save after two updates.'
    }
    if (!(Test-Path -LiteralPath $original)) { throw 'The original snapshot identity changed.' }
    foreach ($relative in @($receipt, $displaced, $tidied)) {
        if ([IO.File]::ReadAllText((Join-Path $current $relative)) -ne $relative) {
            throw "Recovery data changed during update: $relative"
        }
    }
    Write-Host 'PASS Two updates preserve the original Settings restore and the whole recovery tree'
}

function Test-Rc6Upgrade {
    $rc6Zip = $PublishedRc6Package
    if (-not $rc6Zip) {
        $asset = 'ShelteredModManager-2.0.0-Update.zip'
        $url = "https://github.com/coolnether123/shelteredmodmanager/releases/download/v2.0.0-rc.6/$asset"
        $rc6Zip = Join-Path $testRoot $asset
        Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $rc6Zip
        Invoke-WebRequest -UseBasicParsing -Uri "$url.sha256" -OutFile "$rc6Zip.sha256"
    }
    $publishedHash = 'B3B7336A76D83521587AE5758ADF77861C065B995CC093B1252C85BEF03362C3'
    $sidecarHash = ((Get-Content -LiteralPath "$rc6Zip.sha256" -Raw).Trim() -split '\s+')[0]
    if ($sidecarHash -ne $publishedHash -or (Get-FileHash -LiteralPath $rc6Zip).Hash -ne $publishedHash) {
        throw 'The RC6 ZIP and sidecar must match the checksum on the GitHub release page.'
    }
    $rc6Extract = Join-Path $testRoot 'published-rc6'
    Expand-Archive -LiteralPath $rc6Zip -DestinationPath $rc6Extract
    $original = Join-Path $rc6Extract 'SMM'
    $rc6Manager = Join-Path $original 'Manager.exe'
    $assemblyVersion = [Reflection.AssemblyName]::GetAssemblyName($rc6Manager).Version
    $fileVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($rc6Manager).FileVersion
    if ($assemblyVersion -ne [Version]'2.0.0.0') { throw "Unexpected RC6 assembly version: $assemblyVersion" }
    Write-Host "Verified published RC6 ZIP $publishedHash. Assembly version $assemblyVersion, file version $fileVersion."

    $insideSmm = @('SMM\bin\mod_manager.ini', 'SMM\bin\manager_options.json',
        'SMM\nexus_uploads\custom.zip', 'SMM\bin\_nxm_inbox\pending.txt')
    $outsideSmm = @('mods\loadorder.json', 'mods\ModAPI\Saves\Standard\Slot_1\SaveData.xml',
        'mods\ModAPI\Saves\custom-scenario\Slot_2\SaveData.xml', 'save\savedata_01.dat')
    $fixture = Join-Path $testRoot 'fixture'
    New-Item -ItemType Directory -Path $fixture | Out-Null
    Copy-Item -LiteralPath $original -Destination $fixture -Recurse
    foreach ($relative in $insideSmm + $outsideSmm) {
        $file = Join-Path $fixture $relative
        New-Item -ItemType Directory -Path (Split-Path -Parent $file) -Force | Out-Null
        Set-Content -LiteralPath $file -Value "synthetic fixture for $relative"
    }

    # The success case uses the built final updater and a headless stand-in
    # for the final manager's health handshake. The rollback case uses the
    # unmodified candidate ZIP and fails before starting either manager.
    $headlessExtract = Join-Path $testRoot 'headless-candidate'
    Expand-Archive -LiteralPath $CandidatePackage -DestinationPath $headlessExtract
    $headlessSmm = Join-Path $headlessExtract 'SMM'
    $headlessManager = Join-Path $testRoot 'FakeFinalManager.exe'
    Add-Type -TypeDefinition ($fakeManagerSource.Replace('FakeHealthyManager', 'FakeFinalManager').Replace(
        'public static class', '[assembly: System.Reflection.AssemblyVersion("2.0.0.0")]' + "`r`npublic static class")) `
        -OutputAssembly $headlessManager -OutputType WindowsApplication
    Copy-Item -LiteralPath $headlessManager -Destination (Join-Path $headlessSmm 'Manager.exe') -Force
    $headlessZip = Join-Path $testRoot 'headless-final.zip'
    Compress-Archive -LiteralPath $headlessSmm -DestinationPath $headlessZip
    $hash = (Get-FileHash -LiteralPath $headlessZip).Hash
    Set-Content -LiteralPath "$headlessZip.sha256" -Value $hash -Encoding ASCII

    New-Item -ItemType Directory -Path $crossVolumeStageRoot -Force | Out-Null
    $upgrade = Join-Path $repoRoot 'tools\Upgrade-SmmRc6.ps1'
    foreach ($mode in @('rollback', 'success')) {
        $install = Join-Path $testRoot "RC6 $mode"
        Copy-Item -LiteralPath $fixture -Destination $install -Recurse
        $currentSmm = Join-Path $install 'SMM'
        $zip = if ($mode -eq 'success') { $headlessZip } else { $CandidatePackage }
        if ($mode -eq 'rollback') { $env:SMM_UPDATER_TEST_FAIL_BEFORE_RESTART = '1' }
        $upgradeError = $null
        $previousTemp = $env:TEMP
        $previousTmp = $env:TMP
        $env:TEMP = $crossVolumeStageRoot
        $env:TMP = $crossVolumeStageRoot
        try { & $upgrade -SmmPath $currentSmm -PackagePath $zip -StagingRoot $crossVolumeStageRoot }
        catch { $upgradeError = $_ }
        finally {
            $env:TEMP = $previousTemp
            $env:TMP = $previousTmp
            Remove-Item Env:SMM_UPDATER_TEST_FAIL_BEFORE_RESTART -ErrorAction SilentlyContinue
        }

        if ($mode -eq 'success') {
            if ($upgradeError) { throw $upgradeError }
        }
        elseif (-not $upgradeError -or $upgradeError.Exception.Message -notmatch 'updater returned exit code') {
            throw "Expected the candidate updater to fail after promotion: $upgradeError"
        }
        $backups = @(Get-ChildItem -LiteralPath (Join-Path $install '_smm_update') -Directory -Filter 'rc6-backup-*')
        if ($mode -eq 'success') {
            Get-Process -Name Manager -ErrorAction SilentlyContinue |
                Where-Object { $_.Path -eq (Join-Path $currentSmm 'Manager.exe') } |
                ForEach-Object { $_.WaitForExit() }
            if ($backups.Count -ne 1) { throw 'The RC6 rollback copy was not retained.' }
            Assert-SameFile $rc6Manager (Join-Path $backups[0].FullName 'Manager.exe')
            Assert-SameFile $headlessManager (Join-Path $currentSmm 'Manager.exe')
            if ((Get-Content -LiteralPath (Join-Path $currentSmm 'manager-update.hashes')) -notcontains "sha256:$hash") {
                throw 'The upgraded manager did not record its verified package hash.'
            }
        }
        else {
            $logs = Get-ChildItem -LiteralPath (Join-Path $crossVolumeStageRoot 'ShelteredModManager') -Filter 'ManagerUpdater-*.log'
            $rollbackLog = Get-Content -LiteralPath $logs.FullName -Raw
            if ($backups.Count -ne 0 -or $rollbackLog -notmatch 'Injected updater restart failure' -or
                $rollbackLog -notmatch 'Restored the previous installation') {
                throw 'RC6 was not restored after the injected promotion failure.'
            }
            Assert-SameFile $rc6Manager (Join-Path $currentSmm 'Manager.exe')
            Assert-SameFile (Join-Path $original 'ManagerUpdater.exe') (Join-Path $currentSmm 'ManagerUpdater.exe')
            if (Test-Path -LiteralPath (Join-Path $currentSmm 'manager-update.hashes')) {
                throw 'Rollback left the candidate package receipt in RC6.'
            }
        }
        foreach ($relative in $insideSmm + $outsideSmm) {
            Assert-SameFile (Join-Path $fixture $relative) (Join-Path $install $relative)
        }
    }
    $volumeKind = if ([IO.Path]::GetPathRoot($testRoot) -ne [IO.Path]::GetPathRoot($crossVolumeStageRoot)) {
        'different drive letters'
    } else { 'same drive letter' }
    Write-Host "Published RC6 migration passed: 2 scenarios, staging on $volumeKind."
}

try {
    New-Item -ItemType Directory -Path $testRoot -Force | Out-Null
    $script:fakeManagerPath = Join-Path $testRoot 'FakeHealthyManager.exe'
    $fakeManagerSource = @'
using System;
using System.IO;

public static class FakeHealthyManager
{
    public static int Main(string[] args)
    {
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (string.Equals(args[i], "--update-health-file", StringComparison.OrdinalIgnoreCase))
            {
                File.WriteAllText(args[i + 1], "ready");
                System.Threading.Thread.Sleep(2000);
                return 0;
            }
        }
        return 0;
    }
}
'@
    Add-Type -TypeDefinition $fakeManagerSource -OutputAssembly $script:fakeManagerPath -OutputType ConsoleApplication
    $unhealthyManagerPath = Join-Path $testRoot 'FakeUnhealthyManager.exe'
    Add-Type -TypeDefinition 'public static class FakeUnhealthyManager { public static int Main(string[] args) { return 0; } }' -OutputAssembly $unhealthyManagerPath -OutputType ConsoleApplication
    $earlyExitManagerPath = Join-Path $testRoot 'FakeEarlyExitManager.exe'
    Add-Type -TypeDefinition 'public static class FakeEarlyExitManager { public static void Main(string[] args) { for (int i=0; i+1<args.Length; i++) if(args[i]=="--update-health-file") { System.IO.File.WriteAllText(args[i+1], "ready"); return; } } }' -OutputAssembly $earlyExitManagerPath -OutputType ConsoleApplication
    $env:SMM_UPDATER_NO_UI = '1'

    if ($SlowStartupOnly) {
        Test-SlowStartup
        return
    }

    if ($HungStartupOnly) {
        Test-HungStartup
        Write-Host 'Hung Manager rollback passed.'
        return
    }

    if ($ReviewOnly) {
        Test-RecoveryAcrossUpdates
        return
    }

    $successRoot = Join-Path $testRoot 'success'
    $current = Join-Path $successRoot 'SMM'
    $staged = Join-Path $successRoot 'staged-SMM'
    $backup = Join-Path $successRoot 'backup-SMM'
    New-TestTree -Root $current
    New-TestTree -Root $staged
    Set-Content -LiteralPath (Join-Path $current 'old-stale.dll') -Value 'old' -Encoding ASCII
    Set-Content -LiteralPath (Join-Path $staged 'new-version.dll') -Value 'new' -Encoding ASCII
    Set-Content -LiteralPath (Join-Path $current 'bin\nexus_api_key.dpapi') -Value 'synthetic-protected-key' -Encoding ASCII
    Set-Content -LiteralPath (Join-Path $current 'bin\mod_manager.ini') -Value 'private-key-data' -Encoding ASCII
    Set-Content -LiteralPath (Join-Path $current 'bin\manager_options.json') -Value '{"dark":true}' -Encoding ASCII
    Set-Content -LiteralPath (Join-Path $current 'mod_manager.log') -Value 'existing-log' -Encoding ASCII
    New-Item -ItemType Directory -Path (Join-Path $current 'Feedback') | Out-Null
    Set-Content -LiteralPath (Join-Path $current 'Feedback\report.txt') -Value 'feedback' -Encoding ASCII

    foreach ($relative in @('nexus_uploads', 'bin\_nxm_inbox')) {
        New-Item -ItemType Directory -Path (Join-Path $current $relative) | Out-Null
        Set-Content -LiteralPath (Join-Path (Join-Path $current $relative) 'pending.txt') -Value 'pending'
    }
    foreach ($prefix in @('failed-update-', 'promotion-')) {
        foreach ($age in @('old', 'new')) {
            $folder = New-Item -ItemType Directory -Path (Join-Path $successRoot ($prefix + $age))
            Set-Content -LiteralPath (Join-Path $folder.FullName 'recovery.txt') -Value 'recovery'
            $folder.LastWriteTimeUtc = if ($age -eq 'old') { [DateTime]::UtcNow.AddDays(-2) } else { [DateTime]::UtcNow.AddDays(-1) }
        }
    }
    $exitCode = Invoke-Updater -Current $current -Staged $staged -Backup $backup
    if ($exitCode -ne 0) { throw "Successful update returned exit code $exitCode." }
    if (-not (Test-Path -LiteralPath (Join-Path $current 'new-version.dll'))) { throw 'Staged payload was not promoted.' }
    if (Test-Path -LiteralPath (Join-Path $current 'old-stale.dll')) { throw 'Stale binaries survived the directory replacement.' }
    if ((Get-Content -LiteralPath (Join-Path $current 'bin\nexus_api_key.dpapi') -Raw).Trim() -ne 'synthetic-protected-key') { throw 'Protected Nexus API key was not preserved.' }
    if ((Get-Content -LiteralPath (Join-Path $current 'bin\mod_manager.ini') -Raw).Trim() -ne 'private-key-data') { throw 'INI settings were not preserved.' }
    if ((Get-Content -LiteralPath (Join-Path $current 'bin\manager_options.json') -Raw).Trim() -ne '{"dark":true}') { throw 'Manager options were not preserved.' }
    if ((Get-Content -LiteralPath (Join-Path $current 'mod_manager.log') -Raw).Trim() -ne 'existing-log') { throw 'Manager log was not preserved.' }
    if (-not (Test-Path -LiteralPath (Join-Path $current 'Feedback\report.txt'))) { throw 'Feedback files were not preserved.' }
    if (-not (Test-Path -LiteralPath (Join-Path $backup 'old-stale.dll'))) { throw 'Rollback backup was not retained.' }

    foreach ($relative in @('nexus_uploads', 'bin\_nxm_inbox')) {
        if ((Get-Content -LiteralPath (Join-Path (Join-Path $current $relative) 'pending.txt') -Raw).Trim() -ne 'pending') { throw "Local state lost: $relative" }
    }
    foreach ($prefix in @('failed-update-', 'promotion-')) {
        if (Test-Path -LiteralPath (Join-Path $successRoot ($prefix + 'old'))) { throw "Stale $prefix folder survived successful startup." }
        if (-not (Test-Path -LiteralPath (Join-Path $successRoot ($prefix + 'new')))) { throw "Newest $prefix recovery folder was removed." }
    }
    $rollbackRoot = Join-Path $testRoot 'rollback'
    $rollbackCurrent = Join-Path $rollbackRoot 'SMM'
    $rollbackStaged = Join-Path $rollbackRoot 'staged-SMM'
    $rollbackBackup = Join-Path $rollbackRoot 'backup-SMM'
    New-TestTree -Root $rollbackCurrent
    New-TestTree -Root $rollbackStaged
    Set-Content -LiteralPath (Join-Path $rollbackCurrent 'known-good.dll') -Value 'good' -Encoding ASCII
    New-Item -ItemType Directory -Path (Join-Path $rollbackCurrent 'Backups\migration') | Out-Null
    Set-Content -LiteralPath (Join-Path $rollbackCurrent 'Backups\migration\state.txt') -Value 'imported'

    $env:SMM_UPDATER_TEST_FAIL_BEFORE_RESTART = '1'
    $exitCode = Invoke-Updater -Current $rollbackCurrent -Staged $rollbackStaged -Backup $rollbackBackup
    Remove-Item Env:SMM_UPDATER_TEST_FAIL_BEFORE_RESTART -ErrorAction SilentlyContinue
    if ($exitCode -eq 0) { throw 'An injected restart failure unexpectedly succeeded.' }
    if (-not (Test-Path -LiteralPath (Join-Path $rollbackCurrent 'known-good.dll'))) { throw 'Rollback did not restore the known-good installation.' }
    if (Test-Path -LiteralPath $rollbackBackup) { throw 'Rollback left the old installation stranded at the backup path.' }
    if ((Get-Content -LiteralPath (Join-Path $rollbackCurrent 'Backups\migration\state.txt')) -ne 'imported') {
        throw 'Rollback lost the recovery tree.'
    }

    $healthRoot = Join-Path $testRoot 'health-rollback'
    $healthCurrent = Join-Path $healthRoot 'SMM'
    $healthStaged = Join-Path $healthRoot 'staged-SMM'
    $healthBackup = Join-Path $healthRoot 'backup-SMM'
    New-TestTree -Root $healthCurrent
    New-TestTree -Root $healthStaged -ManagerPath $unhealthyManagerPath
    Set-Content -LiteralPath (Join-Path $healthCurrent 'known-healthy.dll') -Value 'healthy' -Encoding ASCII

    $exitCode = Invoke-Updater -Current $healthCurrent -Staged $healthStaged -Backup $healthBackup
    if ($exitCode -eq 0) { throw 'A manager that omitted the health handshake unexpectedly succeeded.' }
    if (-not (Test-Path -LiteralPath (Join-Path $healthCurrent 'known-healthy.dll'))) { throw 'Health-check failure did not restore the previous manager.' }

    $earlyRoot = Join-Path $testRoot 'early-exit'
    $earlyCurrent = Join-Path $earlyRoot 'SMM'
    $earlyStage = Join-Path $earlyRoot 'staged'
    $earlyBackup = Join-Path $earlyRoot 'backup'
    New-TestTree -Root $earlyCurrent
    New-TestTree -Root $earlyStage -ManagerPath $earlyExitManagerPath
    Set-Content -LiteralPath (Join-Path $earlyCurrent 'known-good.dll') -Value 'good'
    $exitCode = Invoke-Updater -Current $earlyCurrent -Staged $earlyStage -Backup $earlyBackup
    if ($exitCode -eq 0 -or -not (Test-Path -LiteralPath (Join-Path $earlyCurrent 'known-good.dll'))) { throw 'An immediate exit after readiness must restore the old installation.' }

    $crossRoot = Join-Path $testRoot 'cross-volume'
    $crossCurrent = Join-Path $crossRoot 'SMM'
    $crossBackup = Join-Path $crossRoot 'backup-SMM'
    New-TestTree -Root $crossCurrent
    New-TestTree -Root $crossVolumeStageRoot
    Set-Content -LiteralPath (Join-Path $crossVolumeStageRoot 'cross-volume.dll') -Value 'promoted' -Encoding ASCII

    $exitCode = Invoke-Updater -Current $crossCurrent -Staged $crossVolumeStageRoot -Backup $crossBackup
    if ($exitCode -ne 0) { throw "Cross-volume-capable update returned exit code $exitCode." }
    if (-not (Test-Path -LiteralPath (Join-Path $crossCurrent 'cross-volume.dll'))) { throw 'Cross-volume staging payload was not promoted.' }

    Test-SlowStartup
    Test-HungStartup
    Write-Host 'Manager self-update process tests passed: 7 scenarios.'
    if ($CandidatePackage) { Test-Rc6Upgrade }
    Test-RecoveryAcrossUpdates
}
finally {
    Remove-Item Env:SMM_UPDATER_NO_UI -ErrorAction SilentlyContinue
    Remove-Item Env:SMM_UPDATER_TEST_FAIL_BEFORE_RESTART -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $testRoot) {
        Remove-Item -LiteralPath $testRoot -Recurse -Force
    }
    if (Test-Path -LiteralPath $crossVolumeStageRoot) {
        Remove-Item -LiteralPath $crossVolumeStageRoot -Recurse -Force
    }
}
