$ErrorActionPreference = 'Stop'
foreach ($platform in 'steam','epic') {
    $local = Join-Path $PSScriptRoot $platform
    $cfg = Get-Content -LiteralPath (Join-Path $local 'config.json') -Raw | ConvertFrom-Json
    $root = Join-Path $local 'legacy-compiler'
    if (-not (Test-Path -LiteralPath $root)) {
        & python (Join-Path $PSScriptRoot 'stage-legacy.py') $platform compile
        if ($LASTEXITCODE) { throw 'Verifying compiler API inputs failed.' }
    }
    $managed = Join-Path $cfg.real "$($cfg.exe)_Data\Managed"
    $stockFolder = if ($platform -eq 'steam') { 'SMM_Steam-GOG_v1.2.2' } else { 'SMM_Epic_v1.2.2' }
    foreach ($api in 'stock','candidate') {
        $out = Join-Path $root $api
        $ref = if ($api -eq 'stock') { Join-Path $out "$stockFolder\SMM\ModAPI.dll" } else { Join-Path $out 'SMM\ModAPI.dll' }
        $expected = if ($api -eq 'stock') { '1.2.2.0' } else { '2.0.0.0' }
        if ([Reflection.AssemblyName]::GetAssemblyName($ref).Version.ToString() -ne $expected) { throw "Unexpected $platform $api API version." }
        $compiler = 'C:\Windows\Microsoft.NET\Framework\v3.5\csc.exe'
        $dll = Join-Path $out 'LegacySlotSeed.dll'
        $log = Join-Path $out 'compile.log'
        & $compiler /nologo /target:library /warnaserror "/out:$dll" "/r:$ref" "/r:$managed\UnityEngine.dll" "/r:$managed\Assembly-CSharp.dll" (Join-Path $PSScriptRoot 'LegacySlotSeed.cs') *> $log
        if ($LASTEXITCODE) {
            Get-Content -LiteralPath $log -Tail 10
            throw "$platform $api fixture compilation failed."
        }
        "$platform $api $((Get-FileHash -LiteralPath $dll).Hash)"
    }
}
