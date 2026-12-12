param(
    [string]$RepoRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$ArtifactsPath = (Join-Path ([IO.Path]::GetTempPath()) ('smm-save-flow-build-' + [guid]::NewGuid().ToString('N')))
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'fixtures\SaveFlowContracts\SaveFlowContracts.csproj'
& dotnet run --project $project --artifacts-path $ArtifactsPath "-p:RepoRoot=$RepoRoot"
exit $LASTEXITCODE
