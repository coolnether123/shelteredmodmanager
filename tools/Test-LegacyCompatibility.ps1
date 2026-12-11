param(
    [Parameter(Mandatory)][string] $ModApi,
    [Parameter(Mandatory)][string] $Manager,
    [Parameter(Mandatory)][string] $LegacyDirectory,
    [string] $ExpeditionFour,
    [Parameter(Mandatory)][string] $ManagedReferences,
    [Parameter(Mandatory)][string] $OutputDirectory,
    [switch] $UnavailableCache
)
$ErrorActionPreference = 'Stop'
$compiler = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe"
$fixture = Join-Path $PSScriptRoot 'LegacyCompatibilityFixture.cs'
$inputs = foreach ($name in 'AutoMaintenance','AutoTraining','BiggerStacks','RareCrafting','ShelteredJapaneseLoc','SixManExpedition') {
    $matches = @(Get-ChildItem -LiteralPath $LegacyDirectory -Filter "$name.dll" -Recurse -File)
    if ($matches.Count -ne 1) { throw "Expected one $name.dll, found $($matches.Count)." }
    $matches[0].FullName
}
if ($ExpeditionFour) { $inputs += (Resolve-Path -LiteralPath $ExpeditionFour).Path }
$paths = @($ModApi, $Manager, $ManagedReferences) | ForEach-Object { (Resolve-Path -LiteralPath $_).Path }
$work = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
$previous = [Environment]::CurrentDirectory
Push-Location $work
try {
    [Environment]::CurrentDirectory = $work
    New-Item -ItemType Directory -Path old | Out-Null
    Copy-Item -LiteralPath $paths[0] -Destination ModAPI.dll
    Copy-Item -LiteralPath $paths[1] -Destination Manager.exe
    foreach ($name in 'UnityEngine.dll','UnityEngine.UI.dll','Assembly-CSharp.dll') {
        Copy-Item -LiteralPath (Join-Path $paths[2] $name) -Destination .
    }
    @"
using System.Reflection;
[assembly: AssemblyVersion("1.2.2.0")]
namespace ModAPI.Core {
    public static class MMLog { public static void RemovedForCompatibilityFixture() {} }
}
"@ | Set-Content old\OldApi.cs -Encoding ascii
    'public class RemovedMember { public void Run() { ModAPI.Core.MMLog.RemovedForCompatibilityFixture(); } }' |
        Set-Content RemovedMember.cs -Encoding ascii
    function Invoke-Compiler([string[]]$Arguments, [string]$Log) {
        & $compiler /nologo @Arguments *> $Log
        if ($LASTEXITCODE) { Get-Content -LiteralPath $Log; throw "Compiler exited $LASTEXITCODE." }
    }
    Invoke-Compiler @('/target:library','/out:old\ModAPI.dll','old\OldApi.cs') old-api.log
    Invoke-Compiler @('/target:library','/r:old\ModAPI.dll','RemovedMember.cs') removed-member.log
    Invoke-Compiler @('/target:exe','/out:Fixture.exe','/r:ModAPI.dll','/r:Manager.exe',$fixture) compiler.log
    $oldTemp = $env:TEMP
    $oldTmp = $env:TMP
    try {
        if ($UnavailableCache) {
            $blocked = Join-Path $work 'cache-parent-is-a-file'
            'fixture' | Set-Content -LiteralPath $blocked
            $env:TEMP = $env:TMP = Join-Path $blocked ('nested-' + ('x' * 100))
        }
        & "$work\Fixture.exe" @inputs "$work\RemovedMember.dll" *> fixture.log
        $code = $LASTEXITCODE
    } finally {
        $env:TEMP = $oldTemp
        $env:TMP = $oldTmp
    }
    Get-Content fixture.log | Where-Object { $_ -match '^(FAIL |Legacy compatibility:|ExpeditionFour classified|RemovedMember classified)' }
    exit $code
}
finally {
    [Environment]::CurrentDirectory = $previous
    Pop-Location
}
