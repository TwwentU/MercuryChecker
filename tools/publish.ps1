param(
    [string] $Configuration = 'Release',
    [string] $Runtime = 'win-x64'
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'PcChecker.csproj'
$output = Join-Path $root 'dist'
$publishDir = Join-Path $root ('bin\' + $Configuration + '\net10.0-windows\' + $Runtime + '\publish')
$exePath = Join-Path $publishDir 'MercuryChecker.exe'
$targetPath = Join-Path $output 'MercuryChecker.exe'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host 'ERROR: dotnet SDK was not found. Install the .NET 10 SDK first.' -ForegroundColor Red
    exit 1
}

if (-not (Test-Path -LiteralPath $project)) {
    Write-Host ('ERROR: project file was not found: ' + $project) -ForegroundColor Red
    exit 1
}

Write-Host 'Building MercuryChecker.exe (one file, self-contained)...' -ForegroundColor Cyan
Write-Host ''

dotnet publish $project -c $Configuration -r $Runtime --self-contained true -o $publishDir

if ($LASTEXITCODE -ne 0) {
    Write-Host ''
    Write-Host 'ERROR: the build failed. Read the messages above.' -ForegroundColor Red
    exit $LASTEXITCODE
}

if (-not (Test-Path -LiteralPath $exePath)) {
    Write-Host ('ERROR: the expected file was not created: ' + $exePath) -ForegroundColor Red
    exit 1
}

if (-not (Test-Path -LiteralPath $output)) {
    New-Item -ItemType Directory -Path $output -Force | Out-Null
}

Get-ChildItem -LiteralPath $output -Filter '*.exe' -File -ErrorAction SilentlyContinue | Remove-Item -Force
Copy-Item -LiteralPath $exePath -Destination $targetPath -Force

$size = [math]::Round((Get-Item -LiteralPath $targetPath).Length / 1MB, 1)

Write-Host ''
Write-Host ('READY: ' + $targetPath) -ForegroundColor Green
Write-Host ('Size: ' + $size + ' MB')
Write-Host 'This single file runs on Windows 10/11 x64 without installing .NET.'
