param(
    [ValidateSet("win-x64")]
    [string]$Runtime = "win-x64",
    [switch]$SkipBuild
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"

$project = Join-Path $root "src\CDiezMusic.Wpf\CDiezMusic.Wpf.csproj"
$profile = "SingleFile-win-x64"
$out = Join-Path $root "dist\CDiezMusic-singlefile"
$version = ([regex]::Match((Get-Content -LiteralPath $project -Raw), "<Version>([^<]+)</Version>").Groups[1].Value)
if ([string]::IsNullOrWhiteSpace($version)) { throw "Could not read <Version> from $project" }

Write-Host "Publishing self-contained single-file WPF build ($Runtime, profile $profile)..."
if (Test-Path -LiteralPath $out) {
    $resolvedOut = (Resolve-Path -LiteralPath $out).Path
    if (-not $resolvedOut.StartsWith($root + "\", [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to remove unexpected publish directory: $resolvedOut"
    }
    Remove-Item -LiteralPath $resolvedOut -Recurse -Force
}

if (-not $SkipBuild) {
    dotnet publish $project -c Release -r $Runtime --self-contained true `
        "-p:PublishProfile=$profile" "-p:PublishDir=$out\" --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }
}

$files = @(Get-ChildItem -LiteralPath $out -File)
$unexpected = @($files | Where-Object { $_.Name -ne "CDiezMusic.exe" })
if ($unexpected.Count -gt 0) {
    throw ("Single-file publish produced unexpected extra files: " + (($unexpected | ForEach-Object Name) -join ", "))
}
$exe = Join-Path $out "CDiezMusic.exe"
if (-not (Test-Path -LiteralPath $exe)) { throw "Published executable not found: $exe" }

$sizeMb = [math]::Round((Get-Item -LiteralPath $exe).Length / 1MB, 1)
Write-Host "Published: $exe ($sizeMb MB) - only file in the output folder."

$zip = Join-Path $root "dist\CDiezMusic-singlefile-$version-win-x64.zip"
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
Compress-Archive -LiteralPath $exe -DestinationPath $zip -CompressionLevel Optimal
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()

$sumFile = Join-Path $root "dist\SHA256SUMS.txt"
$sums = @()
if (Test-Path -LiteralPath $sumFile) {
    $sums = @(Get-Content -LiteralPath $sumFile | Where-Object { $_ -notmatch "CDiezMusic-singlefile-" })
}
$sums += "SHA256 $hash  $(Split-Path -Leaf $zip)"
Set-Content -LiteralPath $sumFile -Value $sums -Encoding ASCII

$singleZipHash = ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash).ToLowerInvariant()
Write-Host "Archive: $zip ($([math]::Round((Get-Item $zip).Length / 1MB, 1)) MB)"
Write-Host "SHA256 $singleZipHash  $(Split-Path -Leaf $zip)"
Write-Host "Single-file publish complete."
