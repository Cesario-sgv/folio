<#
.SYNOPSIS
    Builds or publishes Folio with the .NET 8 SDK.

.DESCRIPTION
    Without flags, compiles Folio in Release mode.

    Use -Publish to create a single-file build in dist\ (framework-dependent
    by default; add -SelfContained to bundle the .NET runtime).

.EXAMPLE
    .\build.ps1

.EXAMPLE
    .\build.ps1 -Publish

.EXAMPLE
    .\build.ps1 -Publish -SelfContained -Runtime win-x64
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [switch]$Publish,

    [switch]$SelfContained,

    [ValidateSet('win-x86', 'win-x64', 'win-arm64')]
    [string]$Runtime = 'win-x64',

    [string]$OutputDir = ''
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'Folio.csproj'
if (-not $OutputDir) { $OutputDir = Join-Path $PSScriptRoot 'dist' }

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Error 'The .NET 8 SDK was not found. Install it from https://dotnet.microsoft.com/download/dotnet/8.0 and try again.'
}

if ($Publish) {
    $publishArgs = @('publish', $project, '-c', $Configuration, '-r', $Runtime)
    if ($SelfContained) { $publishArgs += '-p:SelfContained=true' } else { $publishArgs += '-p:SelfContained=false' }
    $publishArgs += @('-p:PublishSingleFile=true', '-o', $OutputDir, '--nologo')

    & dotnet @publishArgs
    if ($LASTEXITCODE -ne 0) { Write-Host "PUBLISH FAILED ($LASTEXITCODE)"; exit $LASTEXITCODE }
    Write-Host "PUBLISH OK -> $OutputDir"
}
else {
    & dotnet build $project -c $Configuration --nologo
    if ($LASTEXITCODE -ne 0) { Write-Host "BUILD FAILED ($LASTEXITCODE)"; exit $LASTEXITCODE }
    Write-Host 'BUILD OK'
}
