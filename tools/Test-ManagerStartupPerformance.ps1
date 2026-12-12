[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$ManagerExe
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$managerExePath = (Resolve-Path -LiteralPath $ManagerExe).Path
$harnessSource = Join-Path $PSScriptRoot 'ManagerStartupPerformanceHarness.cs'
$compiler = 'C:\Windows\Microsoft.NET\Framework\v3.5\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    throw "C# 3.5 compiler not found at $compiler"
}

$outputExe = Join-Path ([System.IO.Path]::GetTempPath()) ("ManagerStartupPerfHarness-" + [guid]::NewGuid().ToString('N').Substring(0, 8) + ".exe")
try {
    & $compiler /nologo /target:exe /platform:x86 /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll "/out:$outputExe" $harnessSource
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to compile ManagerStartupPerformanceHarness.cs (exit $LASTEXITCODE)"
    }
    & $outputExe $managerExePath
    exit $LASTEXITCODE
}
finally {
    Remove-Item -LiteralPath $outputExe -Force -ErrorAction SilentlyContinue
}
