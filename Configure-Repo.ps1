<#
.SYNOPSIS
    Binds ORBAIM distribution files (install.ps1, READMEs, website config) to the actual GitHub repository.
.DESCRIPTION
    Reads owner, repository name, and branch from local Git (`git remote get-url origin`) or explicit parameters,
    and updates install.ps1, website/repo-config.json, README.md, and ORBAIM/README.md without inventing any URLs.
#>

[CmdletBinding()]
param(
    [string]$Owner = '',
    [string]$Repository = '',
    [string]$Branch = ''
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$RepoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path

if ([string]::IsNullOrWhiteSpace($Owner) -or [string]::IsNullOrWhiteSpace($Repository)) {
    $git = Get-Command git -ErrorAction SilentlyContinue
    if (-not $git) {
        throw 'Git was not found in PATH and -Owner / -Repository were not specified.'
    }

    $remoteUrl = (& git -C $RepoRoot remote get-url origin 2>$null | Select-Object -First 1)
    if ([string]::IsNullOrWhiteSpace($remoteUrl)) {
        throw 'No Git origin remote found. Add your GitHub origin remote first or pass -Owner and -Repository.'
    }

    if ($remoteUrl -match 'github\.com[:/]([^/]+)/([^/\s]+?)(?:\.git)?$') {
        $Owner = $Matches[1]
        $Repository = $Matches[2]
    }
    else {
        throw "Origin remote '$remoteUrl' is not a recognized GitHub repository URL. Pass -Owner and -Repository explicitly."
    }
}

if ([string]::IsNullOrWhiteSpace($Branch)) {
    $git = Get-Command git -ErrorAction SilentlyContinue
    if ($git) {
        $detectedBranch = (& git -C $RepoRoot branch --show-current 2>$null | Select-Object -First 1)
        if (-not [string]::IsNullOrWhiteSpace($detectedBranch)) {
            $Branch = $detectedBranch.Trim()
        }
    }
    if ([string]::IsNullOrWhiteSpace($Branch)) {
        $Branch = 'main'
    }
}

$FullRepo = "$Owner/$Repository"
Write-Host "==> Configuring ORBAIM distribution files for $FullRepo (branch: $Branch)" -ForegroundColor Cyan

# 1. Update install.ps1
$InstallScriptPath = Join-Path $RepoRoot 'install.ps1'
if (Test-Path $InstallScriptPath) {
    $content = Get-Content -Path $InstallScriptPath -Raw -Encoding UTF8
    $content = $content -replace "\`$ConfiguredOwner\s*=\s*'[^']*'", "`$ConfiguredOwner = '$Owner'"
    $content = $content -replace "\`$ConfiguredRepository\s*=\s*'[^']*'", "`$ConfiguredRepository = '$Repository'"
    $content = $content -replace "\`$ConfiguredBranch\s*=\s*'[^']*'", "`$ConfiguredBranch = '$Branch'"
    [System.IO.File]::WriteAllText($InstallScriptPath, $content, [System.Text.UTF8Encoding]::new($false))
    Write-Host '  Updated install.ps1'
}

# 2. Update website/repo-config.json
$WebsiteDir = Join-Path $RepoRoot 'website'
if (Test-Path $WebsiteDir) {
    $ConfigPath = Join-Path $WebsiteDir 'repo-config.json'
    $json = @{
        repository = $FullRepo
        owner      = $Owner
        name       = $Repository
        branch     = $Branch
    } | ConvertTo-Json -Depth 3
    [System.IO.File]::WriteAllText($ConfigPath, "$json`n", [System.Text.UTF8Encoding]::new($false))
    Write-Host '  Updated website/repo-config.json'
}

# 3. Update README files if placeholder coordinates are present
foreach ($readmeRel in @('README.md', 'ORBAIM\README.md')) {
    $readmePath = Join-Path $RepoRoot $readmeRel
    if (Test-Path $readmePath) {
        $txt = Get-Content -Path $readmePath -Raw -Encoding UTF8
        $txt = $txt.Replace('<OWNER>/<REPOSITORY>/<BRANCH>', "$Owner/$Repository/$Branch")
        $txt = $txt.Replace('<OWNER>/<REPOSITORY>', "$Owner/$Repository")
        $txt = $txt.Replace('<OWNER>', $Owner)
        $txt = $txt.Replace('<REPOSITORY>', $Repository)
        $txt = $txt.Replace('<BRANCH>', $Branch)
        [System.IO.File]::WriteAllText($readmePath, $txt, [System.Text.UTF8Encoding]::new($false))
        Write-Host "  Updated $readmeRel"
    }
}

Write-Host ''
Write-Host 'SUCCESS: Repository binding complete.' -ForegroundColor Green
Write-Host "  Download Site : https://$Owner.github.io/$Repository/"
Write-Host "  PowerShell    : irm https://raw.githubusercontent.com/$Owner/$Repository/$Branch/install.ps1 | iex"
