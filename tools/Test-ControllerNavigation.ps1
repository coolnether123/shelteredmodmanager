param([string]$RepoRoot = (Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $RepoRoot 'ModAPI\InputServices\MenuNavigation.cs')
$script:count = 0
function Assert-Link($actual, $expected, $link) {
    if ($actual -ne $expected) { throw "$link returned $actual instead of $expected" }
    $script:count++
}

$nav = [ModAPI.InputServices.MenuNavigation]
foreach ($pair in @(@('Accept','A'),@('Back','B'),@('Previous','LB'),@('Next','RB'))) {
    Assert-Link ($nav::Prompt($pair[0])) $pair[1] $pair[0]
}
foreach ($pair in @(@($false,$false,0),@($true,$false,-1),@($false,$true,1),@($true,$true,0))) {
    Assert-Link ($nav::Page($pair[0],$pair[1])) $pair[2] 'paging'
}
foreach ($pair in @(@(0,1,'Up'),@(0,-1,'Down'),@(1,0,'Right'),@(-1,0,'Left'),@(0.49,0.4,'None'))) {
    Assert-Link ($nav::Direction($pair[0],$pair[1]).ToString()) $pair[2] 'axis'
}
$graph = New-Object 'ModAPI.InputServices.FocusGraph[string]'
foreach ($node in @(@('first',0,2),@('middle',0,1),@('last',0,0),@('left',-1,1),@('far',-2,1))) {
    $graph.Add($node[0],$node[1],$node[2])
}
foreach ($edge in @(@('first','Down','middle'),@('middle','Down','last'),@('last','Up','middle'),
    @('middle','Up','first'),@('middle','Left','left'),@('left','Right','middle'),
    @('left','Left','far'),@('far','Right','left'),@('first','Up','first'),@('gone','Left','first'))) {
    Assert-Link ($graph.Move($edge[0],$edge[1])) $edge[2] "$($edge[0]) $($edge[1])"
}
# The Unity fixture in controller/PadWitness.cs exercises the main menu, slots and dialogs.
foreach ($panel in 'ModManagerPanel','ModSettingsPanel','KeybindsPanelV2','ScenarioBookBrowserPanel',
    'ScenarioVictoryPanel','ModColorPickerPanel','ShelteredKeybindConflictDialog','LoadingTransitionRecoveryDialog',
    'CondensePromptDialog','CustomSavesWelcomeDialog','SaveDetailsWindow','SnapshotLoadWarningDialog','VanillaMirrorConflictDialog') {
    $path = Get-ChildItem "$RepoRoot\ShelteredAPI" -Filter "$panel.cs" -Recurse
    Assert-Link ((Get-Content $path.FullName -Raw).Contains('ShelteredMenu.Attach(')) $true "$panel back"
}
Write-Output "$script:count navigation checks passed"
