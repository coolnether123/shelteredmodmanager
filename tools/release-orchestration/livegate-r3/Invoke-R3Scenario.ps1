param(
    [ValidateSet('steam','epic')][string]$Platform,
    [string]$ResultRoot,
    [string]$Scenario,
    [int]$Width,
    [int]$Height
)
$ErrorActionPreference = 'Stop'
$local = Join-Path $PSScriptRoot $Platform
$cfg = Get-Content -LiteralPath (Join-Path $local 'config.json') -Raw | ConvertFrom-Json
$prior = 'A:\Dev\Worktrees\sheltered-livegate-runtime'
$graphPath = 'F:\Dev\Worktrees\smm-2.0.0-final\tools\release-orchestration\incremental-release-graph.json'
$graph = Get-Content -LiteralPath $graphPath -Raw | ConvertFrom-Json
$scenarioEntry = @($graph.scenarios | Select-Object -First 22 | Where-Object { $_.id -eq $Scenario -and $cfg.platform -in $_.platforms })
if ($scenarioEntry.Count -ne 1 -or @($scenarioEntry[0].steps).Count -ne 1 -or $scenarioEntry[0].steps[0].scenario -ne $Scenario) {
    throw "$Scenario is not an assigned completion-backed scenario for $Platform."
}
if ("${Width}x${Height}" -notin '1280x720','1600x900','1920x1080') { throw 'Unexpected game resolution.' }
$step = $scenarioEntry[0].steps[0]
$argument = if ($step.argument) { $step.argument } else { 'confirm=true' }
$harness = 'F:\Dev\SmmRelease\livegate\guarded-scenario-harness\Assemblies'
$screens = "$ResultRoot-screens"
$visualReplay = (Split-Path -Leaf $ResultRoot) -like '*-visual-replay'
$env:SMM_LIVEGATE_SCREEN_WIDTH = [string]$Width
$env:SMM_LIVEGATE_SCREEN_HEIGHT = [string]$Height
$capture = switch ($Scenario) {
    'better-ai-queue-persistence' {
        $harness = Join-Path $prior 'r2-wave-queue-harness\Assemblies'
        'QUEUE'
    }
    'four-person-expedition' {
        $harness = Join-Path $prior 'r2-wave-display-harness\Assemblies'
        if ($visualReplay) { $harness = Join-Path $PSScriptRoot 'r3-visual-display\Assemblies' }
        'EXPEDITION'
    }
    'display-fixes-wardrobe' {
        $harness = Join-Path $prior 'r2-wave-display-harness\Assemblies'
        'WARDROBE'
    }
    'trading-amount' {
        $harness = Join-Path $PSScriptRoot 'r3-visual-trade\settled-trade'
        if ($env:SMM_LIVEGATE_TRADE_LAYOUT_TEST -eq '1') { $harness = Join-Path $PSScriptRoot 'r3-visual-trade\layout-check' }
        if ((Split-Path -Leaf $ResultRoot) -like 'relaunch-screen-*') {
            'TRADE'
        }
    }
    {$_ -in 'deep-progression','systems-oxygen'} {
        $harness = Join-Path $prior 'r2-wave-progression-harness\Assemblies'
        if ($visualReplay) { $harness = Join-Path $PSScriptRoot 'r3-visual-progression\Assemblies' }
        'PROGRESSION'
    }
}
$envName = $null
if ($capture) {
    $null = New-Item -Path $screens -ItemType Directory
    $envName = "SMM_LIVEGATE_${capture}_EVIDENCE"
    [Environment]::SetEnvironmentVariable($envName,$screens)
}
try {
    $runner = Join-Path $local 'transaction\tools\Invoke-TransactionalReleaseScenario.ps1'
    & $runner -Platform $cfg.platform -GameRoot $cfg.game -HarnessBuildRoot $harness -Route $scenarioEntry[0].fixturePath `
        -Scenario $Scenario -Argument $argument -EvidenceRoot $ResultRoot | Out-Null
    $proof = Get-Content -LiteralPath (Join-Path $ResultRoot 'transaction-report.json') -Raw | ConvertFrom-Json
    if (-not $proof.ok -or -not $proof.result.ok -or -not $proof.restoration.ok) {
        throw "$Scenario failed its live assertion or restoration."
    }
    "$Scenario passed and restored its copied fixture."
} finally {
    if ($envName) { [Environment]::SetEnvironmentVariable($envName,$null) }
}
