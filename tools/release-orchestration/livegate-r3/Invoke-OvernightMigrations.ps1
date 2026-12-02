param([Parameter(Mandatory)][ValidateSet('steam','epic')][string]$Platform,
      [ValidateSet('legacy-a','legacy-b')][string[]]$Legs = @('legacy-a','legacy-b'),
      [Parameter(Mandatory)][ValidatePattern('^[a-z0-9-]+$')][string]$Attempt)
$ErrorActionPreference = 'Stop'
$local = Join-Path $PSScriptRoot $Platform
$cfg = Get-Content -Raw -LiteralPath (Join-Path $local 'config.json') | ConvertFrom-Json
$runner = Join-Path $PSScriptRoot 'Invoke-R3Leg.ps1'
$clean = Join-Path $PSScriptRoot 'Remove-R3Copy.ps1'
$failed = @()
foreach ($leg in $Legs) {
    $tag = "$Attempt-$leg"
    if ((Test-Path -LiteralPath $cfg.game) -or (Test-Path -LiteralPath "HKCU:\Software\$($cfg.new)\Sheltered")) {
        throw "A copy or registry key already exists before $tag."
    }
    if ((Test-Path -LiteralPath (Join-Path $local $tag)) -or (Test-Path -LiteralPath (Join-Path $local "$tag-after"))) {
        throw "Evidence already exists for $tag."
    }
    try {
        & $runner -Platform $Platform -Action prepare -Leg $leg
        & $runner -Platform $Platform -Action run -Leg $leg -RunTag $tag
        $result = 'Passed'
    } catch {
        $result = $_.Exception.Message
        $failed += $leg
    }
    $result | Set-Content -LiteralPath (Join-Path $local "$tag-status.txt")
    $proof = Join-Path $local "$tag-after\comparison.json"
    if (-not (Test-Path -LiteralPath $proof)) {
        & $runner -Platform $Platform -Action compare -Leg $leg -RunTag $tag
    }
    $comparison = Get-Content -Raw -LiteralPath $proof | ConvertFrom-Json
    if ($comparison.fileDeltas.Count -or $comparison.registryDeltas.Count) { throw "Protected state changed after $tag." }
    if (Test-Path -LiteralPath $cfg.game) { & $clean -Platform $Platform -Leg $tag }
}
if ($failed.Count) { throw "Failed $Platform legs: $($failed -join ', ')." }
