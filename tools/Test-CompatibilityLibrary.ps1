param(
    [string]$ManagerExe = (Join-Path (Split-Path -Parent $PSScriptRoot) 'Dist/SMM/Manager.exe'),
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$compiler = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe"
$work = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
Copy-Item -LiteralPath $ManagerExe -Destination $work
$manager = Join-Path $work 'Manager.exe'
$test = Join-Path $work 'CompatibilityLibrary.exe'
& $compiler /nologo /target:exe "/out:$test" "/r:$manager" (Join-Path $PSScriptRoot 'CompatibilityLibraryFixture.cs') *> "$work/compiler.log"
if ($LASTEXITCODE) { Get-Content "$work/compiler.log"; exit $LASTEXITCODE }
$oldTmp, $oldTemp = $env:TMP, $env:TEMP
$env:TEMP = $env:TMP = $work
try {
    & $test $work *> "$work/refresh.log"
    $code = $LASTEXITCODE
    Get-Content "$work/refresh.log"
    exit $code
} finally {
    $env:TMP = $oldTmp
    $env:TEMP = $oldTemp
}
