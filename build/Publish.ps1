<#
.SYNOPSIS
    Publishes a self-contained build (no .NET or Windows App SDK runtime needed on the target machine).
.EXAMPLE
    pwsh build/Publish.ps1                 # x64 into artifacts/publish/win-x64
    pwsh build/Publish.ps1 -Runtime win-arm64
#>
param(
    [ValidateSet('win-x64', 'win-arm64')][string]$Runtime = 'win-x64'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$output = Join-Path $root "artifacts/publish/$Runtime"
$platform = if ($Runtime -eq 'win-arm64') { 'ARM64' } else { 'x64' }

dotnet publish (Join-Path $root 'src/AfterReboot.App/AfterReboot.App.csproj') `
    -c Release -r $Runtime -p:Platform=$platform --self-contained true -o $output
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }
Write-Host "Published to $output"
