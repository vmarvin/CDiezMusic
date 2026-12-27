$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$offline = $args -contains "--offline"
if ($offline) {
    dotnet run --project tests\CDiezMusic.Core.Tests\CDiezMusic.Core.Tests.csproj -c Release -- --offline
} else {
    dotnet run --project tests\CDiezMusic.Core.Tests\CDiezMusic.Core.Tests.csproj -c Release
}
