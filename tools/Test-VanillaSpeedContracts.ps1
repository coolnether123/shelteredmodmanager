[CmdletBinding()]
param(
    [string]$RepoRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$ManagerExe,
    [string]$ShelteredApiDll,
    [string]$ManagedDir,
    [string]$FixtureRoot
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!$ManagerExe) { $ManagerExe = Join-Path $RepoRoot 'Dist\SMM\Manager.exe' }
if (!$ShelteredApiDll) { $ShelteredApiDll = Join-Path $RepoRoot 'Dist\SMM\bin\ShelteredAPI.dll' }
$manager = (Resolve-Path -LiteralPath $ManagerExe).Path
$api = (Resolve-Path -LiteralPath $ShelteredApiDll).Path
$modApi = (Resolve-Path -LiteralPath (Join-Path (Split-Path -Parent $manager) 'ModAPI.dll')).Path
$harmony = (Resolve-Path -LiteralPath (Join-Path $RepoRoot 'mods\0Harmony\Assemblies\0Harmony.dll')).Path
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v3.5\csc.exe'
$work = Join-Path $RepoRoot ('Dist\VanillaSpeedContracts\' + [Guid]::NewGuid().ToString('N'))

New-Item -ItemType Directory -Path $work | Out-Null
$work = (Resolve-Path -LiteralPath $work).Path
try {
    # SettingsService and SettingsTab use the location of the loaded Manager assembly.
    Copy-Item -LiteralPath $manager, $api, $modApi, $harmony -Destination $work
    $output = Join-Path $work 'VanillaSpeedContracts.exe'
    & $compiler /nologo /target:exe /out:$output "/r:$manager" "/r:$harmony" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xml.dll (Join-Path $PSScriptRoot 'VanillaSpeedContractsHarness.cs')
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    $harnessArgs = @()
    if ($ManagedDir) { $harnessArgs += @('--managed', $ManagedDir) }
    if ($FixtureRoot) { $harnessArgs += @('--fixtures', $FixtureRoot) }
    & $output @harnessArgs
    exit $LASTEXITCODE
}
finally {
    $scratchRoot = (Resolve-Path -LiteralPath (Join-Path $RepoRoot 'Dist\VanillaSpeedContracts')).Path
    if ((Split-Path -Parent $work) -eq $scratchRoot -and (Split-Path -Leaf $work) -match '^[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
}
