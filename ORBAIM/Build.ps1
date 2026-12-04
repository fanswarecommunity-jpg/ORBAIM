<#
.SYNOPSIS
    Builds and publishes ORBAIM as a single-file Windows x64 executable.
.DESCRIPTION
    Checks for .NET 10 SDK, restores NuGet packages, runs unit tests, builds Release,
    publishes self-contained single-file ORBAIM.exe into .\Build, and verifies output.
#>

[CmdletBinding()]
param(
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Write-Stage {
    param([string]$Message)
    Write-Host ""
    Write-Host "==> $Message" -ForegroundColor Cyan
}

try {
    $ScriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
    Push-Location $ScriptRoot

    Write-Stage "1. Checking .NET 10 SDK installation"
    $dotnetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $dotnetCmd) {
        throw ".NET SDK was not found in PATH. Install .NET 10 SDK (x64) from https://dotnet.microsoft.com/download/dotnet/10.0"
    }

    $sdks = & dotnet --list-sdks
    Write-Host "Installed SDKs:"
    $sdks | ForEach-Object { Write-Host "  $_" }

    $hasNet10 = $sdks | Where-Object { $_ -match '^10\.' }
    if (-not $hasNet10) {
        throw ".NET 10 SDK is required (found: $($sdks -join ', ')). Please install .NET 10 SDK."
    }

    Write-Stage "2. Restoring NuGet packages"
    & dotnet restore .\ORBAIM.sln
    if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed with exit code $LASTEXITCODE" }

    Write-Stage "3. Building solution in Release mode"
    & dotnet build .\ORBAIM.sln -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed with exit code $LASTEXITCODE" }

    if (-not $SkipTests) {
        Write-Stage "4. Running automated tests"
        & dotnet test .\Tests\ORBAIM.Tests.csproj -c Release --no-build --verbosity normal
        if ($LASTEXITCODE -ne 0) { throw "Automated tests failed with exit code $LASTEXITCODE" }
    }

    Write-Stage "5. Publishing single-file Windows x64 executable to .\Build"
    $BuildDir = Join-Path $ScriptRoot "Build"
    if (Test-Path $BuildDir) {
        Remove-Item -Recurse -Force $BuildDir
    }
    New-Item -ItemType Directory -Path $BuildDir | Out-Null

    & dotnet publish .\ORBAIM.csproj `
        -c Release `
        -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -o .\Build

    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

    Write-Stage "6. Verifying ORBAIM.exe"
    $ExePath = Join-Path $BuildDir "ORBAIM.exe"
    if (-not (Test-Path $ExePath)) {
        throw "Publish succeeded but ORBAIM.exe was not found at $ExePath"
    }

    $ExeInfo = Get-Item $ExePath
    $SizeMb = [Math]::Round($ExeInfo.Length / 1MB, 2)
    Write-Host ""
    Write-Host "SUCCESS: ORBAIM.exe built at $ExePath ($SizeMb MB)" -ForegroundColor Green
    Write-Host "Note: Windows 10/11 x64 requires compatible OpenGL GPU drivers and OS runtime components." -ForegroundColor DarkGray
}
catch {
    Write-Host ""
    Write-Host "BUILD FAILED: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
finally {
    Pop-Location
}
