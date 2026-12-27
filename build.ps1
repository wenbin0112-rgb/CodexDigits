[CmdletBinding()]
param(
    [switch]$Test
)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'This build needs the 64-bit .NET Framework 4.8 C# compiler on Windows.'
}

function Invoke-CodexDigitsCompiler {
    param([string[]]$Options)
    & $compiler /nologo /optimize+ /platform:x64 /codepage:65001 @Options
    if ($LASTEXITCODE -ne 0) {
        throw "C# compilation failed (exit code $LASTEXITCODE)."
    }
}

Push-Location -LiteralPath $PSScriptRoot
try {
    $output = Join-Path $PSScriptRoot 'build'
    [void][System.IO.Directory]::CreateDirectory($output)
    Invoke-CodexDigitsCompiler -Options @(
        '/target:winexe', '/out:build\CodexDigits.exe',
        '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:System.Web.Extensions.dll',
        '/win32manifest:src\app.manifest', '/win32icon:src\app.ico',
        'src\Usage.cs', 'src\Tray.cs', 'src\Digits.cs', 'src\Program.cs'
    )
    Write-Output "Built $(Join-Path $output 'CodexDigits.exe')"
    if ($Test) {
        Invoke-CodexDigitsCompiler -Options @(
            '/target:exe', '/out:build\VerifyUsage.exe', '/r:System.Web.Extensions.dll',
            'src\Usage.cs', 'tests\VerifyUsage.cs'
        )
        & (Join-Path $output 'VerifyUsage.exe')
        if ($LASTEXITCODE -ne 0) { throw "Offline tests failed (exit code $LASTEXITCODE)." }
    }
}
finally {
    Pop-Location
}
