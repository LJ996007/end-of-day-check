param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $root "EndOfDayCheck.App\EndOfDayCheck.App.csproj"
$publishDir = Join-Path $root "publish"

dotnet publish $project `
    -c $Configuration `
    -o $publishDir `
    --self-contained false

Write-Host ""
Write-Host "Published to: $publishDir"
