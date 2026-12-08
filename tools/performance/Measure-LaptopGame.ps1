[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Stage','Dispatch','Run')][string]$Mode,
    [Parameter(Mandatory)][ValidatePattern('^[a-z0-9-]{1,30}$')][string]$FixtureName,
    [ValidatePattern('^[a-f0-9]{12}$')][string]$Attempt,
    [ValidateSet('Modded','Vanilla')][string]$Launch,
    [DateTimeOffset]$FlightBaseline,
    [string]$PackageSha256,
    [int]$DesktopSession = 1
)

$ErrorActionPreference = 'Stop'
$root = 'D:\OtisOffload\sheltered\perf-manager-snappy'
$source = 'D:\SteamLibrary\steamapps\common\Sheltered'
$fixture = Join-Path $root $FixtureName
$inputs = Join-Path $root 'inputs'
$script = $PSCommandPath
if ($env:COMPUTERNAME -ne 'DESKTOP-6R90LKU' -or $script -ne (Join-Path $root 'Measure-LaptopGame.ps1')) {
    throw 'This task is scoped to its laptop offload directory.'
}
foreach ($directory in $root, $fixture) {
    for ($item = Get-Item -LiteralPath $directory -ErrorAction SilentlyContinue; $null -ne $item; $item = $item.Parent) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Reparse point in benchmark scope: $($item.FullName)"
        }
    }
}

function Assert-FlightStable {
    if ($FlightBaseline -eq [DateTimeOffset]::MinValue) { throw 'Supply the last acknowledged flight cutoff.' }
    $files = @(Get-ChildItem -LiteralPath 'D:\OtisOffload\flight' -Filter 'events-*.csv' -File |
        Sort-Object Name | Select-Object -Last 2)
    if (!$files.Count) { throw 'Flight recorder unavailable.' }
    $boot = [DateTimeOffset](Get-CimInstance Win32_OperatingSystem).LastBootUpTime
    $newRows = @(Select-String -LiteralPath $files.FullName -Pattern '^(?<clock>[^,]+),\d+,Microsoft-Windows-Kernel-Power,(41|105),' |
        Where-Object { [DateTimeOffset]::Parse($_.Matches[0].Groups['clock'].Value) -gt $FlightBaseline })
    if ($boot -gt $FlightBaseline -or $newRows.Count) {
        $reason = "New laptop boot or Kernel-Power event 41/105. Boot: $boot. $($newRows.Line -join ' | ')"
        [IO.File]::WriteAllText((Join-Path $root 'STOP-POWER.txt'), $reason)
        throw $reason
    }
    if (Test-Path -LiteralPath (Join-Path $root 'STOP-POWER.txt')) { throw 'Laptop power stop is in effect.' }
}

if ($Mode -eq 'Stage') {
    Assert-FlightStable
    $package = Join-Path $inputs "$FixtureName.zip"
    & (Join-Path $root 'Measure-Manager.ps1') -Fixture $fixture -SourceGame $source -Package $package `
        -PackageSha256 $PackageSha256 -WavePath (Join-Path $inputs 'wave') -WaveManifest (Join-Path $inputs 'wave.json') | Out-Null
    Copy-Item -LiteralPath (Join-Path $source 'steam_api.dll') -Destination $fixture
    [IO.File]::WriteAllText((Join-Path $fixture 'steam_appid.txt'), '356040')
    # Same-length isolated company name, following the owner live gate.
    $metadata = Join-Path $fixture 'Sheltered_Data\globalgamemanagers'
    $bytes = [IO.File]::ReadAllBytes($metadata)
    $offset = 4120
    if ([BitConverter]::ToInt32($bytes, $offset - 4) -ne 6 -or
        [Text.Encoding]::ASCII.GetString($bytes, $offset, 18) -notmatch '^Team17.{6}Shelte') {
        throw 'Unity player identity differs from the owner fixture. Refusing to stage a launchable copy.'
    }
    [Text.Encoding]::ASCII.GetBytes('PerfS1').CopyTo($bytes, $offset)
    [IO.File]::WriteAllBytes($metadata, $bytes)
    Get-FileHash -LiteralPath $metadata |
        Select-Object -ExpandProperty Hash | Set-Content -LiteralPath (Join-Path $fixture 'isolated-player.sha256')
    return
}

if (!$Attempt -or !$Launch) { throw 'Supply an attempt ID and launch mode.' }
$result = Join-Path $root "runs\$Attempt"
$proofPath = Join-Path $result 'pc-admission.json'

function Assert-PCAdmission {
    $proof = Get-Content -LiteralPath $proofPath -Raw | ConvertFrom-Json
    $age = ([DateTimeOffset]::UtcNow - [DateTimeOffset]::Parse($proof.checkedUtc)).TotalSeconds
    if ($proof.runId -ne $Attempt -or $proof.allHoldsClear -ne $true -or $age -gt 35 -or $age -lt -5) {
        throw 'Fresh PC clearance for this attempt is required.'
    }
}

if ($Mode -eq 'Dispatch') {
    Assert-PCAdmission
    Assert-FlightStable
    $explorers = @(Get-CimInstance Win32_Process -Filter "Name='explorer.exe'" | Where-Object SessionId -eq $DesktopSession)
    if ($explorers.Count -ne 1 -or !$DesktopSession) { throw 'No unique interactive Explorer session.' }
    $owner = Invoke-CimMethod -InputObject $explorers[0] -MethodName GetOwner
    if ($owner.ReturnValue -ne 0 -or !$owner.User) { throw 'Cannot resolve the interactive Windows account.' }
    $principal = New-ScheduledTaskPrincipal -UserId "$($owner.Domain)\$($owner.User)" -LogonType Interactive -RunLevel Limited
    $name = "SMM-Perf-$Attempt"
    if (Get-ScheduledTask -TaskName $name -ErrorAction SilentlyContinue) { throw 'Attempt already dispatched.' }
    $argument = '-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File "{0}" -Mode Run -FixtureName {1} -Attempt {2} -Launch {3} -FlightBaseline "{4:o}" -DesktopSession {5}' -f
        $script, $FixtureName, $Attempt, $Launch, $FlightBaseline, $DesktopSession
    $action = New-ScheduledTaskAction -Execute "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -Argument $argument
    $settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit (New-TimeSpan -Minutes 2) -MultipleInstances IgnoreNew
    Register-ScheduledTask -TaskName $name -Action $action -Principal $principal -Settings $settings | Out-Null
    try {
        Start-ScheduledTask -TaskName $name
        $until = (Get-Date).AddSeconds(75)
        do {
            Start-Sleep -Milliseconds 250
            if ((Get-ScheduledTask -TaskName $name).State -eq 'Ready') {
                $info = Get-ScheduledTaskInfo -TaskName $name
                if ($info.LastRunTime.Year -gt 2000) {
                    if ($info.LastTaskResult) { Assert-FlightStable }
                    exit $info.LastTaskResult
                }
            }
        } while ((Get-Date) -lt $until)
        Assert-FlightStable
        throw 'Scheduled task deadline reached. Check owned-process cleanup before retrying.'
    } finally {
        if ((Get-ScheduledTask -TaskName $name).State -ne 'Running') {
            Unregister-ScheduledTask -TaskName $name -Confirm:$false
        }
    }
}

function Write-Event([hashtable]$Event) {
    $Event.utc = [DateTime]::UtcNow.ToString('o')
    $line = (ConvertTo-Json $Event -Compress -Depth 5) + [Environment]::NewLine
    $bytes = [Text.Encoding]::UTF8.GetBytes($line)
    $stream = [IO.File]::Open((Join-Path $result 'events.jsonl'), 'Append', 'Write', 'Read')
    try { $stream.Write($bytes, 0, $bytes.Length); $stream.Flush($true) }
    finally { $stream.Dispose() }
}

function Assert-IdleLaptop {
    $busy = @(Get-CimInstance Win32_Process -Property Name,ProcessId,ExecutablePath | Where-Object {
        $_.Name -match '^(steam|blender|godot[^.]*|Sheltered|ShelteredWindows64_EOS|GooseHunt[^.]*|Manager)\.exe$' -or
        $_.ExecutablePath -match '\\(steamapps\\common|Epic Games(?: Games)?|GOG Games|XboxGames)\\'
    })
    if ($busy.Count) { throw "Occupied laptop: $($busy.Name -join ', ')." }
}

function Close-OwnedProcess([Diagnostics.Process]$Process) {
    if ($Process -and !$Process.HasExited) {
        $null = $Process.CloseMainWindow()
        if (!$Process.WaitForExit(2000)) { $Process.Kill(); $null = $Process.WaitForExit(2000) }
    }
}

$lease = $null
$ownsSidecar = $false
$manager = $null
$gameProcess = $null
$game = Join-Path $fixture 'Sheltered.exe'
$logPath = Join-Path $fixture 'SMM\mod_manager.log'
$lockRoot = 'D:\OtisOffload\goose\godot'
$ownerPath = Join-Path $lockRoot 'runner-owner.gpu.json'
try {
    if ((Get-Process -Id $PID).SessionId -ne $DesktopSession -or !$DesktopSession) {
        throw 'Run through the logged-in desktop session.'
    }
    Assert-PCAdmission
    Assert-FlightStable
    Assert-IdleLaptop
    $identity = Join-Path $fixture 'Sheltered_Data\globalgamemanagers'
    if ((Get-FileHash -LiteralPath $identity).Hash -ne (Get-Content -LiteralPath (Join-Path $fixture 'isolated-player.sha256'))) {
        throw 'Isolated Unity player identity proof differs.'
    }
    $marker = Get-Content -LiteralPath (Join-Path $fixture 'manager-timing-fixture.json') -Raw | ConvertFrom-Json
    $managerPath = Join-Path $fixture 'SMM\Manager.exe'
    if ($marker.fixture -ne $fixture -or $marker.mods.Count -ne 11 -or
        (Get-FileHash -LiteralPath $managerPath).Hash -ne $marker.managerSha256 -or
        "GamePath=$game" -notin @(Get-Content -LiteralPath (Join-Path $fixture 'SMM\bin\mod_manager.ini'))) {
        throw 'Manager executable or fixture settings differ.'
    }
    Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,WindowsBase,System.Drawing
    $references = @([System.Windows.Automation.AutomationElement].Assembly.Location,
        [System.Windows.Automation.ControlType].Assembly.Location, [System.Windows.Rect].Assembly.Location,
        'System.Drawing.dll', 'System.dll')
    Add-Type -Path (Join-Path $root 'GameTimingDesktop.cs') -ReferencedAssemblies $references
    if (!(Test-Path -LiteralPath (Join-Path $lockRoot 'runner-slots-v1') -PathType Leaf)) {
        throw 'Goose runner-slots-v1 is missing.'
    }
    $lease = [IO.File]::Open((Join-Path $lockRoot 'runner.lock'), 'Open', 'ReadWrite', 'ReadWrite')
    $lease.Lock(1, 1)
    $sidecar = [IO.File]::Open($ownerPath, 'CreateNew', 'Write', 'ReadWrite')
    $ownsSidecar = $true
    try {
        $ownerBytes = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -Compress @{
            kind='game'; lane='sheltered-manager-perf'; jobId=$Attempt; acquiredUtc=[DateTime]::UtcNow.ToString('o')
        }))
        $sidecar.Write($ownerBytes, 0, $ownerBytes.Length)
    } finally { $sidecar.Dispose() }
    . (Join-Path $lockRoot 'laptop-slots.ps1')
    $headroom = Get-OtisLaptopHold $true
    if ($headroom) { throw "Laptop admission: $headroom" }
    Assert-IdleLaptop
    Assert-PCAdmission
    Assert-FlightStable
    if (Test-Path -LiteralPath $logPath) { Move-Item -LiteralPath $logPath -Destination (Join-Path $result 'preexisting.log') }
    $env:SteamAppId = $env:SteamGameId = '356040'
    $env:TEMP = $env:TMP = Join-Path $fixture 'timing-temp'
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $manager = Start-Process -FilePath $managerPath -WorkingDirectory (Split-Path -Parent $managerPath) -PassThru
    do {
        Start-Sleep -Milliseconds 25
        $manager.Refresh()
    } until ($manager.HasExited -or
        ($manager.MainWindowTitle -like 'Sheltered Mod Manager v*' -and $manager.WaitForInputIdle(0)) -or
        $clock.Elapsed.TotalSeconds -gt 7)
    if ($manager.HasExited -or $manager.MainWindowTitle -notlike 'Sheltered Mod Manager v*') { throw 'Manager main window unavailable.' }
    Write-Event @{phase='manager ready'; milliseconds=$clock.Elapsed.TotalMilliseconds; launch=$Launch; package=$marker.packageSha256}
    Assert-PCAdmission
    Assert-FlightStable
    $tab = if ($Launch -eq 'Vanilla') { 'Game setup' } else { '' }
    $button = if ($Launch -eq 'Vanilla') { 'Launch vanilla (no mods)' } else { 'Play Sheltered with your mods' }
    $ticks = [Diagnostics.Stopwatch]::Frequency
    $latestClick = [Diagnostics.Stopwatch]::GetTimestamp() + 4 * $ticks
    $invoke = [GameTimingDesktop]::new($manager.MainWindowHandle, $tab, $button, $latestClick)
    $found = $false
    $nextFrame = 0.0
    $recordedClick = $false
    $recordedHandoff = $false
    $watch = [Diagnostics.Stopwatch]::StartNew()
    do {
        $now = [Diagnostics.Stopwatch]::GetTimestamp()
        if ($invoke.Completed -and $invoke.Failure) { throw $invoke.Failure }
        $click = $invoke.ClickTimestamp
        if ($click -gt 0 -and !$recordedClick) {
            Write-Event @{phase='invoked'; button=$button; ticks=$click; frequency=$ticks; clickUtc=$invoke.ClickUtc.ToString('o')}
            $recordedClick = $true
        }
        if (!$found -and $click -gt 0) {
            $gameProcess = Get-Process Sheltered -ErrorAction SilentlyContinue |
                Where-Object { $_.Path -eq $game -and $_.SessionId -eq $DesktopSession } | Select-Object -First 1
            if ($gameProcess) {
                $null = $gameProcess.Handle
                $found = $true
                $created = $gameProcess.StartTime.ToUniversalTime()
                Write-Event @{phase='process observed'; pid=$gameProcess.Id; createdUtc=$created.ToString('o');
                    msSinceClick=($created-$invoke.ClickUtc).TotalMilliseconds;
                    observedMsSinceClick=([Diagnostics.Stopwatch]::GetTimestamp()-$click)*1000.0/$ticks}
            }
        }
        if ($found -and $gameProcess.HasExited) { throw 'Sheltered exited before observation finished.' }
        if ($found -and $watch.Elapsed.TotalMilliseconds -ge $nextFrame) {
            $time = ($now-$click)*1000.0/$ticks
            $file = 'frame-{0:D6}.png' -f [int]$time
            if ([GameTimingDesktop]::SaveGameFrame([uint32]$gameProcess.Id, (Join-Path $result $file))) {
                Write-Event @{phase='frame'; msSinceClick=$time; file=$file}
            }
            if (!$recordedHandoff -and (Test-Path -LiteralPath $logPath) -and
                (Select-String -LiteralPath $logPath -SimpleMatch 'Handoff to ModAPI complete' -Quiet)) {
                Write-Event @{phase='handoff observed'; msSinceClick=$time}
                $recordedHandoff = $true
            }
            $nextFrame = $watch.Elapsed.TotalMilliseconds + 500
        }
        if (!$found -and $watch.Elapsed.TotalSeconds -gt 8) { throw 'UI Automation did not start the copied game.' }
        Start-Sleep -Milliseconds 25
    } while ($watch.Elapsed.TotalSeconds -lt 24)
    if ($invoke.ReturnedTimestamp) {
        Write-Event @{phase='invoke returned'; msSinceClick=($invoke.ReturnedTimestamp-$invoke.ClickTimestamp)*1000.0/$ticks}
    }
    Assert-FlightStable
} catch {
    Write-Event @{phase='failed'; message=$_.Exception.Message}
    Assert-FlightStable
    exit 1
} finally {
    try {
        Close-OwnedProcess $manager
    } finally {
        try {
            if ($manager -and !$gameProcess) {
                $gameProcess = Get-Process Sheltered -ErrorAction SilentlyContinue |
                    Where-Object { $_.Path -eq $game -and $_.SessionId -eq $DesktopSession } | Select-Object -First 1
            }
            Close-OwnedProcess $gameProcess
            Write-Event @{phase='cleanup'; gameExited=(!$gameProcess -or $gameProcess.HasExited)}
            if (Test-Path -LiteralPath $logPath) { Copy-Item -LiteralPath $logPath -Destination $result }
        } finally {
            try {
                if ($ownsSidecar) { Remove-Item -LiteralPath $ownerPath }
            } finally {
                if ($lease) { $lease.Dispose() }
            }
        }
    }
}
