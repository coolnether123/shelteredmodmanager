[CmdletBinding()]
param([string]$RepoRoot, [string]$ModApi, [string]$ManagedReferences, [switch]$SourceOnly)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($RepoRoot)) {
    $RepoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
}
if (-not $ModApi) { $ModApi = Join-Path $RepoRoot 'Dist/SMM/ModAPI.dll' }
if (-not $ManagedReferences) {
    $ManagedReferences = Join-Path $RepoRoot 'Dist/SMM/bin'
}
$paths = @(
    'ModAPI/Util/ManualJson.cs',
    'ModAPI/Util/AtomicTextFile.cs',
    'ModAPI/Core/ModPersistenceData.cs',
    'ModAPI/Core/ISaveRuntimeAdapter.cs',
    'ModAPI/Core/IGameLifecycleSource.cs',
    'ModAPI/Persistence/IModPersistenceLogic.cs',
    'ModAPI/Persistence/PersistenceFieldGraphSerializer.cs',
    'ModAPI/Persistence/ModPersistenceStore.cs',
    'ModAPI/Persistence/SaveSystemImpl.cs',
    'tools/fixtures/ModPersistenceContracts.cs'
)
$bodies = @($paths | ForEach-Object { Get-Content -LiteralPath (Join-Path $RepoRoot $_) -Raw })
$usings = @($bodies | ForEach-Object { [regex]::Matches($_, '(?m)^using [^;]+;') } | ForEach-Object { $_.Value } | Sort-Object -Unique)
$source = ($usings -join "`n") + "`n" + (($bodies | ForEach-Object { $_ -replace '(?m)^using [^;]+;', '' }) -join "`n")
Add-Type -TypeDefinition $source -Language CSharp
$testRoot = Join-Path $RepoRoot ('.persistence-contracts-' + [guid]::NewGuid().ToString('N'))
try {
    [ModPersistenceContracts]::Run($testRoot)
    if ($SourceOnly) { exit 0 }
    New-Item -ItemType Directory -Path $testRoot -Force | Out-Null
    $testApi = Join-Path $testRoot 'ModAPI.dll'
    Copy-Item -LiteralPath $ModApi -Destination $testApi
    foreach ($name in 'UnityEngine.dll','UnityEngine.UI.dll','Assembly-CSharp.dll') {
        $reference = Join-Path $ManagedReferences $name
        if (Test-Path -LiteralPath $reference) { Copy-Item -LiteralPath $reference -Destination $testRoot }
    }
    $fixture = Join-Path $PSScriptRoot 'fixtures/NewGameOrdering.cs'
    $output = Join-Path $testRoot 'NewGameOrdering.exe'
    $compiler = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe"
    & $compiler /nologo /target:exe "/out:$output" "/r:$testApi" $fixture
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    Push-Location $testRoot
    try { & $output } finally { Pop-Location }
    exit $LASTEXITCODE
} finally {
    if (Test-Path -LiteralPath $testRoot) { Remove-Item -LiteralPath $testRoot -Recurse -Force }
}
