<#
.SYNOPSIS
    Commits/pushes changes and pushes a semantic version tag (default: ORBAIM.csproj Version)
    to trigger the GitHub Actions Windows Installer Release workflow.
#>

[CmdletBinding()]
param(
    [string]$Version = ''
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$RepoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
Push-Location $RepoRoot

try {
    $git = Get-Command git -ErrorAction SilentlyContinue
    if (-not $git) {
        throw 'Git is required in PATH.'
    }

    if ([string]::IsNullOrWhiteSpace($Version)) {
        [xml]$csproj = Get-Content -Path (Join-Path $RepoRoot 'ORBAIM\ORBAIM.csproj') -Raw
        $Version = [string]$csproj.Project.PropertyGroup.Version
    }

    $semver = $Version.Trim().TrimStart('v', 'V')
    if ($semver -notmatch '^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$') {
        throw "Invalid version '$Version'. Expected X.Y.Z or X.Y.Z-prerelease."
    }
    $tag = "v$semver"

    $status = & git status --porcelain
    if (-not [string]::IsNullOrWhiteSpace(($status -join ''))) {
        Write-Host '==> Staging and committing workspace updates' -ForegroundColor Cyan
        & git add -A
        if ($LASTEXITCODE -ne 0) { throw 'git add failed.' }
        & git commit -m "Prepare ORBAIM $tag distribution and installer"
        if ($LASTEXITCODE -ne 0) { throw 'git commit failed.' }
    }

    Write-Host '==> Pushing main branch to origin' -ForegroundColor Cyan
    & git push origin main
    if ($LASTEXITCODE -ne 0) { throw 'git push origin main failed.' }

    $existingTag = (& git tag -l $tag)
    if (-not $existingTag) {
        Write-Host "==> Creating tag $tag" -ForegroundColor Cyan
        & git tag -a $tag -m "ORBAIM $tag"
        if ($LASTEXITCODE -ne 0) { throw "git tag $tag failed." }
    }

    Write-Host "==> Pushing tag $tag to origin (triggers GitHub Release build)" -ForegroundColor Cyan
    & git push origin $tag
    if ($LASTEXITCODE -ne 0) { throw "git push origin $tag failed." }

    Write-Host ''
    Write-Host "SUCCESS: Pushed $tag. Monitor the release build at:" -ForegroundColor Green
    Write-Host '  https://github.com/fanswarecommunity-jpg/ORBAIM/actions'
}
finally {
    Pop-Location
}
