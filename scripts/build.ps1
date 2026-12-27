$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
dotnet build CDiezMusic.sln -c Release -v:minimal --nologo
