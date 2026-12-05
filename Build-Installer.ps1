<#
.SYNOPSIS
    Builds, tests, publishes, packages, and checksums the ORBAIM Windows x64 installer.
.DESCRIPTION
    1. Reads version from ORBAIM\ORBAIM.csproj (or uses -Version override).
    2. Restores, builds Release, and runs xUnit automated tests.
    3. Publishes self-contained win-x64 binaries & assets to .\Releases\staging\win-x64.
    4. Compiles .\Installer\ORBAIM.iss via Inno Setup (ISCC.exe) to .\Releases\ORBAIM-Setup-vX.Y.Z.exe.
    5. Generates .\Releases\SHA256SUMS.txt and verifies every output file.
#>

[CmdletBinding()]
param(
    [string]$Version = '',
    [switch]$SkipTests,
    [string]$InnoCompilerPath = ''
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Write-Stage {
    param([string]$Message)
    Write-Host ''
    Write-Host "==> $Message" -ForegroundColor Cyan
}

function Find-InnoSetupCompiler {
    param([string]$ExplicitPath)

    if (-not [string]::IsNullOrWhiteSpace($ExplicitPath)) {
        if (-not (Test-Path $ExplicitPath)) {
            throw "Specified Inno Setup compiler not found at: $ExplicitPath"
        }
        return (Resolve-Path $ExplicitPath).Path
    }

    $cmd = Get-Command iscc -ErrorAction SilentlyContinue
    if ($cmd) {
        return $cmd.Source
    }

    $candidates = @(
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe')
    )

    foreach ($candidate in $candidates) {
        if (-not [string]::IsNullOrWhiteSpace($candidate) -and (Test-Path $candidate)) {
            return $candidate
        }
    }

    throw 'Inno Setup 6 (ISCC.exe) was not found. Install Inno Setup 6 (https://jrsoftware.org/isinfo.php) or pass -InnoCompilerPath.'
}

try {
    $RepoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
    Push-Location $RepoRoot

    $CsprojPath = Join-Path $RepoRoot 'ORBAIM\ORBAIM.csproj'
    $SlnPath = Join-Path $RepoRoot 'ORBAIM\ORBAIM.sln'
    $TestProjPath = Join-Path $RepoRoot 'ORBAIM\Tests\ORBAIM.Tests.csproj'
    $IssPath = Join-Path $RepoRoot 'Installer\ORBAIM.iss'

    if (-not (Test-Path $CsprojPath)) { throw "Project file not found: $CsprojPath" }
    if (-not (Test-Path $IssPath)) { throw "Inno Setup script not found: $IssPath" }

    Write-Stage '1. Checking .NET 10 SDK & Version'
    $dotnetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $dotnetCmd) {
        throw '.NET 10 SDK was not found in PATH. Install .NET 10 SDK (x64).'
    }

    $sdks = & dotnet --list-sdks
    $hasNet10 = $sdks | Where-Object { $_ -match '^10\.' }
    if (-not $hasNet10) {
        throw ".NET 10 SDK is required (found: $($sdks -join ', '))."
    }

    if ([string]::IsNullOrWhiteSpace($Version)) {
        [xml]$csprojXml = Get-Content -Path $CsprojPath -Raw
        $Version = [string]$csprojXml.Project.PropertyGroup.Version
        if ([string]::IsNullOrWhiteSpace($Version)) {
            throw 'Unable to read <Version> from ORBAIM\ORBAIM.csproj.'
        }
    }
    $Version = $Version.Trim().TrimStart('v', 'V')
    if ($Version -notmatch '^(\d+\.\d+\.\d+)(?:-[0-9A-Za-z.-]+)?$') {
        throw "Version '$Version' must follow semantic version format X.Y.Z or X.Y.Z-prerelease."
    }
    $NumericVersion = $Matches[1]
    Write-Host "Target version: v$Version (numeric PE: $NumericVersion)"

    Write-Stage '2. Restoring and Building ORBAIM (Release)'
    & dotnet restore $SlnPath
    if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed with exit code $LASTEXITCODE" }

    & dotnet build $SlnPath -c Release --no-restore "-p:Version=$Version" "-p:AssemblyVersion=$NumericVersion.0" "-p:FileVersion=$NumericVersion.0"
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed with exit code $LASTEXITCODE" }

    if (-not $SkipTests) {
        Write-Stage '3. Running Automated xUnit Tests'
        & dotnet test $TestProjPath -c Release --no-build --verbosity normal
        if ($LASTEXITCODE -ne 0) { throw "Tests failed with exit code $LASTEXITCODE" }
    }
    else {
        Write-Stage '3. Skipping Automated Tests (-SkipTests specified)'
    }

    Write-Stage '4. Publishing Self-Contained Windows x64 App'
    $ReleasesDir = Join-Path $RepoRoot 'Releases'
    $StagingDir = Join-Path $ReleasesDir 'staging\win-x64'
    if (Test-Path $StagingDir) {
        Remove-Item -Recurse -Force $StagingDir
    }
    New-Item -ItemType Directory -Path $StagingDir -Force | Out-Null

    & dotnet publish $CsprojPath `
        -c Release `
        -r win-x64 `
        --self-contained true `
        "-p:Version=$Version" `
        "-p:AssemblyVersion=$NumericVersion.0" `
        "-p:FileVersion=$NumericVersion.0" `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        -o $StagingDir

    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

    $PublishedExe = Join-Path $StagingDir 'ORBAIM.exe'
    $PublishedShaders = Join-Path $StagingDir 'Shaders'
    $PublishedIcon = Join-Path $StagingDir 'Resources\orbaim.ico'
    if (-not (Test-Path $PublishedExe)) { throw "Missing published executable: $PublishedExe" }
    if (-not (Test-Path $PublishedShaders)) { throw "Missing published shaders directory: $PublishedShaders" }
    if (-not (Test-Path $PublishedIcon)) { throw "Missing published icon resource: $PublishedIcon" }

    Write-Stage '5. Compiling Windows Installer via Inno Setup'
    $IsccExe = Find-InnoSetupCompiler -ExplicitPath $InnoCompilerPath
    Write-Host "Using ISCC: $IsccExe"

    $InstallerFileName = "ORBAIM-Setup-v$Version.exe"
    $InstallerOutputPath = Join-Path $ReleasesDir $InstallerFileName
    if (Test-Path $InstallerOutputPath) {
        Remove-Item -Force $InstallerOutputPath
    }

    & $IsccExe `
        "/DMyAppVersion=$Version" `
        "/DMyAppNumericVersion=$NumericVersion" `
        "/DSourceDir=$StagingDir" `
        "/DOutputDir=$ReleasesDir" `
        $IssPath

    if ($LASTEXITCODE -ne 0) { throw "Inno Setup compilation failed with exit code $LASTEXITCODE" }
    if (-not (Test-Path $InstallerOutputPath)) {
        throw "Inno Setup succeeded but installer was not created at $InstallerOutputPath"
    }

    Write-Stage '6. Generating SHA256SUMS.txt'
    $HashResult = (Get-FileHash -Path $InstallerOutputPath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ([string]::IsNullOrWhiteSpace($HashResult) -or $HashResult.Length -ne 64) {
        throw "Invalid SHA-256 checksum generated for $InstallerFileName"
    }

    $ChecksumsPath = Join-Path $ReleasesDir 'SHA256SUMS.txt'
    $ChecksumLine = "$HashResult  $InstallerFileName"
    [System.IO.File]::WriteAllText($ChecksumsPath, "$ChecksumLine`n", [System.Text.UTF8Encoding]::new($false))

    $InstallerInfo = Get-Item $InstallerOutputPath
    $SizeMb = [Math]::Round($InstallerInfo.Length / 1MB, 2)

    Write-Host ''
    Write-Host "SUCCESS: Built Windows Installer and Checksum Manifest" -ForegroundColor Green
    Write-Host "  Installer : $InstallerOutputPath ($SizeMb MB)"
    Write-Host "  SHA-256   : $HashResult"
    Write-Host "  Manifest  : $ChecksumsPath"
}
catch {
    Write-Host ''
    Write-Host "INSTALLER BUILD FAILED: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
finally {
    Pop-Location
}
