[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$AttemptManifest,
    [Parameter(Mandatory)][string]$Output
)

$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $Output) { throw 'Choose a new output file.' }
$manifest = Get-Content -LiteralPath $AttemptManifest -Raw | ConvertFrom-Json
$phases = [Collections.Generic.List[object]]::new()
$menus = [Collections.Generic.List[object]]::new()
$failures = [Collections.Generic.List[object]]::new()

function Add-Phase($Package, $Launch, $Name, $Milliseconds) {
    if ($null -ne $Milliseconds) {
        $phases.Add([pscustomobject]@{ Package=$Package; Launch=$Launch; Phase=$Name; Milliseconds=[double]$Milliseconds })
    }
}

foreach ($attempt in $manifest.attempts) {
    $directory = $attempt.directory
    $events = @(Get-Content -LiteralPath (Join-Path $directory 'events.jsonl') |
        ForEach-Object { $_ | ConvertFrom-Json })
    $ready = $events | Where-Object phase -eq 'manager ready' | Select-Object -Last 1
    $process = $events | Where-Object phase -eq 'process observed' | Select-Object -Last 1
    $cleanup = $events | Where-Object phase -eq 'cleanup' | Select-Object -Last 1
    $failed = $events | Where-Object phase -eq 'failed' | Select-Object -Last 1
    if ($failed -or !$ready -or !$process -or !$cleanup.gameExited) {
        $failures.Add([pscustomobject]@{ directory=$directory; reason=$failed.message; cleanup=$cleanup.gameExited })
    }
    if (!$ready -or !$process -or !$cleanup.gameExited) { continue }
    $handoff = $events | Where-Object phase -eq 'handoff observed' | Select-Object -Last 1
    $invoke = $events | Where-Object phase -eq 'invoke returned' | Select-Object -Last 1
    Add-Phase $ready.package $ready.launch 'Manager window and input idle observed' $ready.milliseconds
    Add-Phase $ready.package $ready.launch 'Click to process created' $process.msSinceClick
    Add-Phase $ready.package $ready.launch 'Click to Invoke return' $invoke.msSinceClick
    Add-Phase $ready.package $ready.launch 'Click to handoff observed' $handoff.msSinceClick

    if ($attempt.firstMenu -and $attempt.lastBeforeMenu) {
        $first = @($events | Where-Object { $_.phase -eq 'frame' -and $_.file -eq $attempt.firstMenu })
        $last = @($events | Where-Object { $_.phase -eq 'frame' -and $_.file -eq $attempt.lastBeforeMenu })
        if ($first.Count -ne 1 -or $last.Count -ne 1 -or $first[0].msSinceClick -le $last[0].msSinceClick) {
            throw "Invalid menu interval for $directory"
        }
        Add-Phase $ready.package $ready.launch 'Click to menu lower bound' $last[0].msSinceClick
        Add-Phase $ready.package $ready.launch 'Click to menu upper bound' $first[0].msSinceClick
        $menus.Add([pscustomobject]@{ Package=$ready.package; Launch=$ready.launch; Pair=$attempt.pair;
            Lower=$last[0].msSinceClick; Upper=$first[0].msSinceClick })
    }

    $managed = Join-Path $directory 'mod_manager.log'
    if ($ready.launch -eq 'Modded' -and (Test-Path -LiteralPath $managed -PathType Leaf)) {
        $pluginTotals = @{}
        $loaderStarted = $null
        $loaderHandoff = $null
        foreach ($line in Get-Content -LiteralPath $managed) {
            if ($line -match '\[StartupTiming\] Plugin (\S+) (constructor|Initialize|Start) took (\d+)ms\.') {
                $pluginTotals[$Matches[1]] += [int]$Matches[3]
            }
            if ($null -eq $loaderStarted -and $line -match '^\[(\d{2}:\d{2}:\d{2}\.\d{3})\].*\[Loader\] Launch started\.') {
                $loaderStarted = [TimeSpan]::ParseExact($Matches[1], 'hh\:mm\:ss\.fff', [Globalization.CultureInfo]::InvariantCulture)
            }
            if ($null -eq $loaderHandoff -and $line -match '^\[(\d{2}:\d{2}:\d{2}\.\d{3})\].*\[Doorstop\] Handoff to ModAPI complete') {
                $loaderHandoff = [TimeSpan]::ParseExact($Matches[1], 'hh\:mm\:ss\.fff', [Globalization.CultureInfo]::InvariantCulture)
            }
        }
        if ($null -ne $loaderStarted -and $null -ne $loaderHandoff) {
            $duration = $loaderHandoff - $loaderStarted
            if ($duration.TotalMilliseconds -lt 0) { $duration = $duration.Add([TimeSpan]::FromDays(1)) }
            Add-Phase $ready.package $ready.launch 'Doorstop loader start to handoff' $duration.TotalMilliseconds
        }
        foreach ($plugin in $pluginTotals.Keys) {
            Add-Phase $ready.package $ready.launch "Plugin $plugin" $pluginTotals[$plugin]
        }
    }
}

foreach ($pair in ($menus | Where-Object Pair | Group-Object Package,Pair)) {
    $modded = @($pair.Group | Where-Object Launch -eq 'Modded')
    $vanilla = @($pair.Group | Where-Object Launch -eq 'Vanilla')
    if ($modded.Count -eq 1 -and $vanilla.Count -eq 1) {
        Add-Phase $modded[0].Package 'Paired' 'Added menu delay lower bound' ($modded[0].Lower-$vanilla[0].Upper)
        Add-Phase $modded[0].Package 'Paired' 'Added menu delay upper bound' ($modded[0].Upper-$vanilla[0].Lower)
    }
}

$summary = foreach ($group in ($phases | Group-Object Package,Launch,Phase)) {
    $sorted = @($group.Group.Milliseconds | Sort-Object)
    $mid = [int][Math]::Floor($sorted.Count / 2)
    $median = if ($sorted.Count % 2) { $sorted[$mid] } else { ($sorted[$mid - 1] + $sorted[$mid]) / 2 }
    [pscustomobject]@{Package=$group.Group[0].Package;Launch=$group.Group[0].Launch;Phase=$group.Group[0].Phase;
        N=$sorted.Count;MedianMs=[Math]::Round($median,1);P95Ms=[Math]::Round($sorted[[int][Math]::Ceiling(.95*$sorted.Count)-1],1)}
}
[ordered]@{summary=@($summary);samples=@($phases.ToArray());failures=@($failures.ToArray())} |
    ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $Output -Encoding UTF8
$summary | Select-Object @{n='Package';e={$_.Package.Substring(0,8)}},Launch,Phase,N,MedianMs,P95Ms | Format-Table -AutoSize
$failures | Format-Table -AutoSize
