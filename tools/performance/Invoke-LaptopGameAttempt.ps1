[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{12}$')][string]$Attempt,
    [Parameter(Mandatory)][ValidateSet('Modded','Vanilla')][string]$Launch,
    [Parameter(Mandatory)][ValidatePattern('^[a-z0-9-]{1,30}$')][string]$FixtureName,
    [Parameter(Mandatory)][DateTimeOffset]$FlightBaseline,
    [Parameter(Mandatory)][string]$OutputRoot
)
$ErrorActionPreference = 'Stop'
$holds = @(
    'C:\Users\PrecisionX\AppData\Local\Otis\build-jobs\laptop-hold.txt',
    'A:\Dev\Artifacts\goose-kit\laptop\HOLD.txt',
    'A:\Dev\Artifacts\goose-kit\laptop\HOLD-GPU.txt'
)
foreach ($hold in $holds) {
    if (!(Test-Path -LiteralPath (Split-Path -Parent $hold) -PathType Container) -or (Test-Path -LiteralPath $hold)) {
        throw "Laptop clearance blocked by $hold"
    }
}
$local = Join-Path $OutputRoot "laptop-$Attempt"
New-Item -ItemType Directory -Path $local | Out-Null
$proof = ConvertTo-Json -Compress @{runId=$Attempt;checkedUtc=[DateTimeOffset]::UtcNow.ToString('o');allHoldsClear=$true;paths=$holds}
$remote = @'
$ErrorActionPreference='Stop'
$root='D:\OtisOffload\sheltered\perf-manager-snappy'
$attempt='<attempt>'
$runDir=Join-Path $root "runs\$attempt"
if ($env:COMPUTERNAME -ne 'DESKTOP-6R90LKU' -or (Test-Path -LiteralPath $runDir)) { throw 'Unexpected laptop or attempt ID' }
New-Item -ItemType Directory -Path $runDir | Out-Null
Set-Content -LiteralPath (Join-Path $runDir 'pc-admission.json') -Value '<proof>' -Encoding UTF8
& (Join-Path $root 'Measure-LaptopGame.ps1') -Mode Dispatch -FixtureName '<fixture>' -Attempt $attempt -Launch '<launch>' -FlightBaseline '<flight>'
exit $LASTEXITCODE
'@
$remote = $remote.Replace('<proof>', $proof).Replace('<attempt>', $Attempt).Replace('<launch>', $Launch).
    Replace('<fixture>', $FixtureName).Replace('<flight>', $FlightBaseline.ToString('o'))
$encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($remote))
$ssh = 'C:\Program Files\Git\usr\bin\ssh.exe'
$sshArgs = @('-T','-o','BatchMode=yes','-o','ConnectTimeout=5','-o','ServerAliveInterval=5','-o','ServerAliveCountMax=1',
    'rtx3060-laptop','powershell.exe','-NoProfile','-NonInteractive','-EncodedCommand',$encoded)
& $ssh @sshArgs 2>&1 | Tee-Object -FilePath (Join-Path $local 'dispatch.log')
$dispatchExit = $LASTEXITCODE
if ($dispatchExit -eq 255) { throw 'Laptop transport dropped. Stop laptop work and alert the parent.' }
$origin = "rtx3060-laptop:D:/OtisOffload/sheltered/perf-manager-snappy/runs/$Attempt"
& 'C:\Program Files\Git\usr\bin\scp.exe' -q -o BatchMode=yes -o ConnectTimeout=5 -r $origin $local
if ($LASTEXITCODE -ne 0) { throw 'Could not retrieve laptop evidence. Check the connection before any further dispatch.' }
exit $dispatchExit
