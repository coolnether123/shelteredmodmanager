[CmdletBinding()]
param(
    [string]$RepoRoot,
    [Parameter(Mandatory)][string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
if (!$RepoRoot) { $RepoRoot = Split-Path -Parent $PSScriptRoot }
$compiler = 'C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\Roslyn\csc.exe'
$smm = Join-Path ([IO.Path]::GetFullPath($OutputDirectory)) 'game\SMM'
New-Item -ItemType Directory -Path $smm -Force | Out-Null

# Execute the Play handler's actual launch-settings write without starting WinForms or the game.
$source = Get-Content -LiteralPath (Join-Path $RepoRoot 'Manager\MainForm.cs') -Raw
$launch = $source.Substring($source.IndexOf('private void LaunchWithMods('))
if ($launch.IndexOf('TryWriteGameLaunchSettings(_settingsService, _settings.GamePath, _settings, out') -lt 0) {
    throw 'LaunchWithMods must route launch-INI writes through TryWriteGameLaunchSettings.'
}
$helperStart = $source.IndexOf('internal static bool TryWriteGameLaunchSettings(')
$helperEnd = $source.IndexOf('private void LaunchWithMods(', $helperStart)
if ($helperStart -lt 0 -or $helperEnd -le $helperStart) {
    throw 'Could not locate TryWriteGameLaunchSettings in Manager\MainForm.cs.'
}
$helper = $source.Substring($helperStart, $helperEnd - $helperStart).Trim()
$fixture = Join-Path $smm 'LaunchWrite.cs'
@"
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Manager.Core.Models;
using Manager.Core.Services;

internal static partial class ManagerLaunchSettingsFixture
{
    $helper

    private static void WriteLaunchSettings(SettingsService _settingsService, AppSettings _settings)
    {
        string error;
        if (!TryWriteGameLaunchSettings(_settingsService, _settings.GamePath, _settings, out error))
            throw new InvalidOperationException("TryWriteGameLaunchSettings failed: " + error);
    }
}
"@ | Set-Content -LiteralPath $fixture -Encoding UTF8

$sources = @(
    'Manager\Core\Models\AppSettings.cs'
    'Manager\Core\Models\NexusOAuthTokenSet.cs'
    'Manager\Core\Security\DpapiSecretProtector.cs'
    'Manager\Core\Security\NexusOAuthTokenProtector.cs'
    'Manager\Core\Services\AtomicFile.cs'
    'Manager\Core\Services\SettingsService.cs'
) | ForEach-Object { Join-Path $RepoRoot $_ }
$exe = Join-Path $smm 'ManagerLaunchSettings.exe'
& $compiler /nologo /warnaserror /target:exe "/out:$exe" /r:System.Security.dll $sources $fixture (Join-Path $PSScriptRoot 'ManagerLaunchSettings.ContractFixture.cs')
if ($LASTEXITCODE) { exit $LASTEXITCODE }
& $exe
exit $LASTEXITCODE
