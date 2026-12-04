<#
.SYNOPSIS
    Official ORBAIM Windows x64 One-Line Installer.
.DESCRIPTION
    Downloads the latest stable ORBAIM Windows installer from GitHub Releases over HTTPS,
    verifies its SHA-256 checksum against SHA256SUMS.txt, and launches the interactive setup.
.EXAMPLE
    irm https://raw.githubusercontent.com/<OWNER>/<REPOSITORY>/<BRANCH>/install.ps1 | iex
.EXAMPLE
    .\install.ps1 -Repository "<OWNER>/<REPOSITORY>"
#>

[CmdletBinding()]
param(
    [string]$Repository = '',
    [string]$Version = 'latest'
)

$ErrorActionPreference = 'Stop'

# Populated automatically by Configure-Repo.ps1 or GitHub Pages deployment.
# Leave empty until configured for a real GitHub repository.
$ConfiguredOwner = ''
$ConfiguredRepository = ''
$ConfiguredBranch = 'main'

function Write-OrbaimStep {
    param([string]$Message)
    Write-Host "==> $Message" -ForegroundColor Cyan
}

function Assert-HttpsUrl {
    param([string]$Url)
    $uri = [Uri]$Url
    if ($uri.Scheme -ne 'https') {
        throw "Refusing non-HTTPS URL for security: $Url"
    }
}

function Resolve-TargetRepository {
    param(
        [string]$ExplicitRepo,
        [string]$DefaultOwner,
        [string]$DefaultRepo
    )

    $candidate = $ExplicitRepo
    if ([string]::IsNullOrWhiteSpace($candidate) -and -not [string]::IsNullOrWhiteSpace($env:ORBAIM_REPOSITORY)) {
        $candidate = $env:ORBAIM_REPOSITORY
    }
    if ([string]::IsNullOrWhiteSpace($candidate) -and
        -not [string]::IsNullOrWhiteSpace($DefaultOwner) -and
        -not [string]::IsNullOrWhiteSpace($DefaultRepo) -and
        $DefaultOwner -notmatch '^<.*>$' -and
        $DefaultRepo -notmatch '^<.*>$') {
        $candidate = "$DefaultOwner/$DefaultRepo"
    }

    if ([string]::IsNullOrWhiteSpace($candidate)) {
        $gitCmd = Get-Command git -ErrorAction SilentlyContinue
        if ($gitCmd) {
            try {
                $remoteUrl = (& git remote get-url origin 2>$null | Select-Object -First 1)
                if (-not [string]::IsNullOrWhiteSpace($remoteUrl)) {
                    if ($remoteUrl -match 'github\.com[:/]([^/]+)/([^/\s]+?)(?:\.git)?$') {
                        $candidate = "$($Matches[1])/$($Matches[2])"
                    }
                }
            }
            catch {
                # Ignore git errors when invoked outside a repository
            }
        }
    }

    $candidate = [string]$candidate
    $candidate = $candidate.Trim().Trim('/')
    if ($candidate -notmatch '^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$') {
        throw @"
ORBAIM repository coordinates are not configured yet.
Run .\Configure-Repo.ps1 inside your Git repository, or run:
  .\install.ps1 -Repository "OWNER/REPOSITORY"
"@
    }

    return $candidate
}

function Assert-SupportedWindowsEnvironment {
    if ($env:OS -ne 'Windows_NT') {
        throw 'ORBAIM requires Windows 10 or Windows 11 (64-bit x64).'
    }

    $osVersion = [Environment]::OSVersion.Version
    if ($osVersion.Major -lt 10 -or ($osVersion.Major -eq 10 -and $osVersion.Build -lt 10240)) {
        throw "ORBAIM requires Windows 10 (build 10240) or Windows 11. Detected OS version: $osVersion"
    }

    if (-not [Environment]::Is64BitOperatingSystem) {
        throw 'ORBAIM requires a 64-bit (x64) edition of Windows 10 or Windows 11.'
    }

    $arch = if (-not [string]::IsNullOrWhiteSpace($env:PROCESSOR_ARCHITEW6432)) {
        $env:PROCESSOR_ARCHITEW6432
    }
    else {
        $env:PROCESSOR_ARCHITECTURE
    }

    if ($arch -notin @('AMD64', 'x86_64')) {
        throw "ORBAIM installer targets Windows x64 (AMD64). Detected architecture: $arch"
    }
}

function Invoke-SafeDownload {
    param(
        [string]$Url,
        [string]$DestinationPath,
        [hashtable]$Headers
    )

    Assert-HttpsUrl -Url $Url
    $params = @{
        Uri     = $Url
        OutFile = $DestinationPath
        Headers = $Headers
    }
    if ($PSVersionTable.PSVersion.Major -lt 6) {
        $params['UseBasicParsing'] = $true
    }
    Invoke-WebRequest @params
}

function Parse-ExpectedSha256 {
    param(
        [string]$ChecksumsContent,
        [string]$FileName
    )

    $lines = $ChecksumsContent -split "`r?`n"
    foreach ($line in $lines) {
        $trimmed = $line.Trim()
        if ([string]::IsNullOrWhiteSpace($trimmed)) { continue }
        if ($trimmed -match '^([a-fA-F0-9]{64})\s+\*?(.+)$') {
            $hash = $Matches[1].ToLowerInvariant()
            $target = $Matches[2].Trim()
            if ([System.IO.Path]::GetFileName($target) -eq $FileName) {
                return $hash
            }
        }
    }

    return $null
}

$TempDir = $null

try {
    Write-Host ''
    Write-Host 'ORBAIM Windows Installer' -ForegroundColor White
    Write-Host '------------------------' -ForegroundColor DarkGray

    Write-OrbaimStep 'Validating Windows 10/11 x64 environment'
    Assert-SupportedWindowsEnvironment

    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    }
    catch {
        # Modern .NET handles TLS 1.2/1.3 automatically
    }

    $ResolvedRepo = Resolve-TargetRepository -ExplicitRepo $Repository -DefaultOwner $ConfiguredOwner -DefaultRepo $ConfiguredRepository

    $Headers = @{
        'User-Agent' = 'ORBAIM-PowerShell-Installer/1.0'
        'Accept'     = 'application/vnd.github+json'
    }

    $ApiUrl = if ([string]::IsNullOrWhiteSpace($Version) -or $Version -eq 'latest') {
        "https://api.github.com/repos/$ResolvedRepo/releases/latest"
    }
    else {
        $NormalizedTag = if ($Version.StartsWith('v')) { $Version } else { "v$Version" }
        "https://api.github.com/repos/$ResolvedRepo/releases/tags/$NormalizedTag"
    }

    Assert-HttpsUrl -Url $ApiUrl
    Write-OrbaimStep "Checking GitHub Releases for $ResolvedRepo ($Version)"

    $Release = $null
    try {
        $Release = Invoke-RestMethod -Uri $ApiUrl -Headers $Headers -Method Get
    }
    catch {
        $StatusCode = $null
        if ($_.Exception.Response -and $_.Exception.Response.StatusCode) {
            $StatusCode = [int]$_.Exception.Response.StatusCode
        }
        if ($StatusCode -eq 404) {
            throw "No published stable release was found at $ApiUrl. Ensure a release tag (e.g. v1.0.0) has been published."
        }
        if ($StatusCode -eq 403) {
            throw 'GitHub API rate limit reached while querying releases. Try again shortly or download the installer directly from GitHub Releases.'
        }
        throw "Failed to fetch ORBAIM release metadata from GitHub ($ApiUrl): $($_.Exception.Message)"
    }

    if ($Release.draft -or $Release.prerelease) {
        throw "Release $($Release.tag_name) is marked as draft or prerelease. Aborting."
    }

    $InstallerAsset = $Release.assets | Where-Object { $_.name -match '^ORBAIM-Setup-v.+\.exe$' } | Select-Object -First 1
    $ChecksumsAsset = $Release.assets | Where-Object { $_.name -eq 'SHA256SUMS.txt' } | Select-Object -First 1

    if (-not $InstallerAsset) {
        throw "Release $($Release.tag_name) does not contain an ORBAIM-Setup-v*.exe Windows installer asset."
    }
    if (-not $ChecksumsAsset) {
        throw "Release $($Release.tag_name) is missing SHA256SUMS.txt. Refusing to execute an unverified installer."
    }

    $TempDir = Join-Path ([System.IO.Path]::GetTempPath()) ("ORBAIM-Install-" + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $TempDir -Force | Out-Null

    $ChecksumsPath = Join-Path $TempDir 'SHA256SUMS.txt'
    $InstallerPath = Join-Path $TempDir $InstallerAsset.name

    Write-OrbaimStep "Downloading SHA256SUMS.txt for $($Release.tag_name)"
    Invoke-SafeDownload -Url $ChecksumsAsset.browser_download_url -DestinationPath $ChecksumsPath -Headers $Headers

    $ChecksumsText = Get-Content -Path $ChecksumsPath -Raw -Encoding UTF8
    $ExpectedHash = Parse-ExpectedSha256 -ChecksumsContent $ChecksumsText -FileName $InstallerAsset.name
    if ([string]::IsNullOrWhiteSpace($ExpectedHash)) {
        throw "SHA256SUMS.txt does not contain an entry for $($InstallerAsset.name). Aborting."
    }

    $SizeMb = [Math]::Round(([double]$InstallerAsset.size) / 1MB, 2)
    Write-OrbaimStep "Downloading $($InstallerAsset.name) ($SizeMb MB)"
    Write-Host "    Source: $($InstallerAsset.browser_download_url)" -ForegroundColor DarkGray
    Invoke-SafeDownload -Url $InstallerAsset.browser_download_url -DestinationPath $InstallerPath -Headers $Headers

    if (-not (Test-Path $InstallerPath)) {
        throw "Installer download did not create expected file: $InstallerPath"
    }

    Write-OrbaimStep 'Verifying SHA-256 cryptographic checksum'
    $ActualHash = (Get-FileHash -Path $InstallerPath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($ActualHash -ne $ExpectedHash) {
        Remove-Item -Force $InstallerPath -ErrorAction SilentlyContinue
        throw @"
SHA-256 checksum verification FAILED!
  Expected : $ExpectedHash
  Actual   : $ActualHash
The downloaded file was deleted and will NOT be executed.
"@
    }

    Write-Host "    Verified SHA-256: $ActualHash" -ForegroundColor Green
    Write-Host "    Version         : $($Release.tag_name)" -ForegroundColor Gray

    Write-OrbaimStep 'Launching ORBAIM Windows Setup'
    $Process = Start-Process -FilePath $InstallerPath -Wait -PassThru
    if ($Process.ExitCode -eq 0) {
        Write-Host ''
        Write-Host "ORBAIM $($Release.tag_name) setup completed successfully." -ForegroundColor Green
    }
    else {
        Write-Host ''
        Write-Host "ORBAIM setup exited with code $($Process.ExitCode)." -ForegroundColor Yellow
    }
}
catch {
    Write-Host ''
    Write-Host "ORBAIM INSTALLATION FAILED: $($_.Exception.Message)" -ForegroundColor Red
    throw
}
finally {
    if ($TempDir -and (Test-Path $TempDir)) {
        Remove-Item -Path $TempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
