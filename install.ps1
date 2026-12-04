<#
.SYNOPSIS
    Official ORBAIM Windows x64 One-Line Installer.
.DESCRIPTION
    Downloads the latest stable ORBAIM Windows installer from GitHub Releases over HTTPS,
    verifies its SHA-256 checksum against SHA256SUMS.txt, and launches the interactive setup.
.EXAMPLE
    irm https://raw.githubusercontent.com/fanswarecommunity-jpg/ORBAIM/main/install.ps1 | iex
.EXAMPLE
    .\install.ps1 -Repository "fanswarecommunity-jpg/ORBAIM"
#>

[CmdletBinding()]
param(
    [string]$Repository = '',
    [string]$Version = 'latest'
)

$ErrorActionPreference = 'Stop'

# Configured for https://github.com/fanswarecommunity-jpg/ORBAIM
$ConfiguredOwner = 'fanswarecommunity-jpg'
$ConfiguredRepository = 'ORBAIM'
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

function Parse-InstallerEntryFromSums {
    param([string]$ChecksumsContent)

    $lines = $ChecksumsContent -split "`r?`n"
    foreach ($line in $lines) {
        $trimmed = $line.Trim()
        if ([string]::IsNullOrWhiteSpace($trimmed)) { continue }
        if ($trimmed -match '^([a-fA-F0-9]{64})\s+\*?(.+)$') {
            $hash = $Matches[1].ToLowerInvariant()
            $target = $Matches[2].Trim()
            $fileName = [System.IO.Path]::GetFileName($target)
            if ($fileName -match '^ORBAIM-Setup-v.+\.exe$') {
                return [pscustomobject]@{
                    FileName = $fileName
                    Sha256   = $hash
                }
            }
        }
    }

    return $null
}

function Resolve-LatestReleaseTag {
    param([string]$RepoSlug)

    $latestUrl = "https://github.com/$RepoSlug/releases/latest"
    Assert-HttpsUrl -Url $latestUrl

    $request = [System.Net.HttpWebRequest]::Create($latestUrl)
    $request.Method = 'HEAD'
    $request.AllowAutoRedirect = $false
    $request.UserAgent = 'ORBAIM-PowerShell-Installer/1.0'

    $response = $null
    try {
        $response = $request.GetResponse()
        $location = $response.Headers['Location']
    }
    catch [System.Net.WebException] {
        if ($_.Exception.Response) {
            $response = $_.Exception.Response
            $statusCode = [int]$response.StatusCode
            if ($statusCode -in @(301, 302, 303, 307, 308)) {
                $location = $response.Headers['Location']
            }
            elseif ($statusCode -eq 404) {
                throw "GitHub repository '$RepoSlug' was not found (HTTP 404)."
            }
            else {
                throw "Failed to check latest release at $latestUrl (HTTP $statusCode)."
            }
        }
        else {
            throw "Network error checking latest release at $latestUrl`: $($_.Exception.Message)"
        }
    }
    finally {
        if ($response) { $response.Close() }
    }

    if (-not [string]::IsNullOrWhiteSpace($location) -and $location -match '/releases/tag/([^/?#]+)$') {
        return $Matches[1]
    }

    throw "No published GitHub Release was found yet at https://github.com/$RepoSlug/releases. Publish release v1.0.0 first (via GitHub Actions or 'git tag v1.0.0 && git push origin v1.0.0')."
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
    }

    Write-OrbaimStep "Checking GitHub Releases for $ResolvedRepo ($Version)"
    $ResolvedTag = if ([string]::IsNullOrWhiteSpace($Version) -or $Version -eq 'latest') {
        Resolve-LatestReleaseTag -RepoSlug $ResolvedRepo
    }
    else {
        if ($Version.StartsWith('v')) { $Version } else { "v$Version" }
    }

    $DownloadBase = "https://github.com/$ResolvedRepo/releases/download/$ResolvedTag"
    $ChecksumsUrl = "$DownloadBase/SHA256SUMS.txt"
    Assert-HttpsUrl -Url $ChecksumsUrl

    $TempDir = Join-Path ([System.IO.Path]::GetTempPath()) ("ORBAIM-Install-" + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $TempDir -Force | Out-Null

    $ChecksumsPath = Join-Path $TempDir 'SHA256SUMS.txt'

    Write-OrbaimStep "Downloading SHA256SUMS.txt for $ResolvedTag"
    try {
        Invoke-SafeDownload -Url $ChecksumsUrl -DestinationPath $ChecksumsPath -Headers $Headers
    }
    catch {
        throw "Release $ResolvedTag is missing SHA256SUMS.txt ($ChecksumsUrl). Refusing to execute an unverified installer."
    }

    $ChecksumsText = Get-Content -Path $ChecksumsPath -Raw -Encoding UTF8
    $Entry = Parse-InstallerEntryFromSums -ChecksumsContent $ChecksumsText
    if (-not $Entry) {
        throw "SHA256SUMS.txt for $ResolvedTag does not contain an ORBAIM-Setup-v*.exe entry. Aborting."
    }

    $InstallerFileName = $Entry.FileName
    $ExpectedHash = $Entry.Sha256
    $InstallerUrl = "$DownloadBase/$InstallerFileName"
    $InstallerPath = Join-Path $TempDir $InstallerFileName

    Write-OrbaimStep "Downloading $InstallerFileName"
    Write-Host "    Source: $InstallerUrl" -ForegroundColor DarkGray
    Invoke-SafeDownload -Url $InstallerUrl -DestinationPath $InstallerPath -Headers $Headers

    if (-not (Test-Path $InstallerPath)) {
        throw "Installer download did not create expected file: $InstallerPath"
    }

    $DownloadedInfo = Get-Item $InstallerPath
    $SizeMb = [Math]::Round(([double]$DownloadedInfo.Length) / 1MB, 2)
    Write-Host "    Size  : $SizeMb MB" -ForegroundColor Gray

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
    Write-Host "    Version         : $ResolvedTag" -ForegroundColor Gray

    Write-OrbaimStep 'Launching ORBAIM Windows Setup'
    $Process = Start-Process -FilePath $InstallerPath -Wait -PassThru
    if ($Process.ExitCode -eq 0) {
        Write-Host ''
        Write-Host "ORBAIM $ResolvedTag setup completed successfully." -ForegroundColor Green
    }
    else {
        Write-Host ''
        Write-Host "ORBAIM setup exited with code $($Process.ExitCode)." -ForegroundColor Yellow
    }
}
catch {
    Write-Host ''
    Write-Host "ORBAIM INSTALLATION FAILED: $($_.Exception.Message)" -ForegroundColor Red
}
finally {
    if ($TempDir -and (Test-Path $TempDir)) {
        Remove-Item -Path $TempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}

