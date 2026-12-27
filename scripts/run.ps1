param(
    [switch]$SingleFile
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if ($SingleFile) {
    $exe = Join-Path $root "dist\CDiezMusic-singlefile\CDiezMusic.exe"
    if (-not (Test-Path -LiteralPath $exe)) {
        & (Join-Path $PSScriptRoot "publish-singlefile.ps1")
        $exe = Join-Path $root "dist\CDiezMusic-singlefile\CDiezMusic.exe"
    }
    # Direct CreateProcess (UseShellExecute=false) avoids the ShellExecute/SmartScreen
    # reputation path for a locally built, unsigned single-file EXE.
    $psi = [System.Diagnostics.ProcessStartInfo]::new($exe)
    $psi.UseShellExecute = $false
    $psi.WorkingDirectory = Split-Path -Parent $exe
    [System.Diagnostics.Process]::Start($psi) | Out-Null
    exit 0
}
$dll = Join-Path $root "dist\CDiezMusic\CDiezMusic.dll"
if (-not (Test-Path $dll)) {
    & (Join-Path $PSScriptRoot "build.ps1")
    $dll = Join-Path $root "src\CDiezMusic.Wpf\bin\Release\net8.0-windows\CDiezMusic.dll"
}
Start-Process -FilePath "dotnet" -ArgumentList @("`"$dll`"") -WorkingDirectory (Split-Path -Parent $dll)
