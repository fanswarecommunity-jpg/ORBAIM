(function () {
  'use strict';

  var utils = window.OrbaimReleaseUtils;
  var els = {
    headerDownloadBtn: document.getElementById('header-download-btn'),
    heroDownloadBtn: document.getElementById('hero-download-btn'),
    heroPsBtn: document.getElementById('hero-ps-btn'),
    heroVersion: document.getElementById('hero-version'),
    heroSize: document.getElementById('hero-size'),
    releaseStatusText: document.getElementById('release-status-text'),
    releaseTitle: document.getElementById('release-title'),
    releaseSummary: document.getElementById('release-summary'),
    directDownloadBtn: document.getElementById('direct-download-btn'),
    directDownloadLabel: document.getElementById('direct-download-label'),
    releaseNotesBtn: document.getElementById('release-notes-btn'),
    manifestVersion: document.getElementById('manifest-version'),
    manifestDate: document.getElementById('manifest-date'),
    manifestFilename: document.getElementById('manifest-filename'),
    manifestSize: document.getElementById('manifest-size'),
    manifestSha256: document.getElementById('manifest-sha256'),
    copyHashBtn: document.getElementById('copy-hash-btn'),
    psCommandText: document.getElementById('ps-command-text'),
    psFootnote: document.getElementById('ps-footnote'),
    copyPsBtn: document.getElementById('copy-ps-btn'),
    psTerminalCard: document.querySelector('.ps-terminal-card'),
    footerVersion: document.getElementById('footer-version'),
    footerRepoLink: document.getElementById('footer-repo-link'),
    footerReleasesLink: document.getElementById('footer-releases-link'),
    footerDocsLink: document.getElementById('footer-docs-link'),
    footerYear: document.getElementById('footer-year')
  };

  if (els.footerYear) {
    els.footerYear.textContent = String(new Date().getFullYear());
  }

  function setStatus(text, tone) {
    if (!els.releaseStatusText) return;
    els.releaseStatusText.textContent = text;
    els.releaseStatusText.className = 'status-indicator' + (tone ? ' status-' + tone : '');
  }

  function enableDownloadButton(btn, labelEl, href, labelText) {
    if (!btn) return;
    btn.href = href;
    btn.classList.remove('disabled');
    btn.removeAttribute('aria-disabled');
    if (labelEl && labelText) {
      labelEl.textContent = labelText;
    }
  }

  function bindFooterLinks(repoConfig) {
    if (!repoConfig || !utils.isValidSlug(repoConfig.repository)) {
      [els.footerRepoLink, els.footerReleasesLink, els.footerDocsLink].forEach(function (link) {
        if (link) {
          link.href = '#powershell';
          link.removeAttribute('target');
          link.classList.add('disabled-link');
        }
      });
      return;
    }

    var baseRepoUrl = 'https://github.com/' + repoConfig.repository;
    var branch = repoConfig.branch || 'main';
    if (els.footerRepoLink) {
      els.footerRepoLink.href = baseRepoUrl;
      els.footerRepoLink.classList.remove('disabled-link');
    }
    if (els.footerReleasesLink) {
      els.footerReleasesLink.href = baseRepoUrl + '/releases';
      els.footerReleasesLink.classList.remove('disabled-link');
    }
    if (els.footerDocsLink) {
      els.footerDocsLink.href = baseRepoUrl + '/blob/' + branch + '/README.md';
      els.footerDocsLink.classList.remove('disabled-link');
    }
  }

  async function resolveRepoConfig() {
    var params = new URLSearchParams(window.location.search);
    var queryRepo = params.get('repo');
    var queryBranch = params.get('branch') || 'main';
    if (utils.isValidSlug(queryRepo)) {
      var parts = queryRepo.trim().split('/');
      return {
        repository: queryRepo.trim(),
        owner: parts[0],
        name: parts[1],
        branch: queryBranch.trim() || 'main'
      };
    }

    try {
      var cfgRes = await fetch('./repo-config.json', { cache: 'no-store' });
      if (cfgRes.ok) {
        var cfg = await cfgRes.json();
        if (cfg && utils.isValidSlug(cfg.repository)) {
          return {
            repository: cfg.repository.trim(),
            owner: cfg.owner || cfg.repository.split('/')[0],
            name: cfg.name || cfg.repository.split('/')[1],
            branch: (cfg.branch && String(cfg.branch).trim()) || 'main'
          };
        }
      }
    } catch (_) {
      // Ignore missing repo-config.json during unconfigured local preview
    }

    return utils.parseGitHubPagesLocation(window.location.hostname, window.location.pathname);
  }

  async function fetchChecksumForAsset(checksumAsset, installerName) {
    if (!checksumAsset || !checksumAsset.browser_download_url) {
      return null;
    }
    try {
      var res = await fetch(checksumAsset.browser_download_url, { cache: 'no-store' });
      if (!res.ok) return null;
      var text = await res.text();
      var parsed = utils.parseSha256Sums(text);
      return parsed[installerName] || null;
    } catch (_) {
      return null;
    }
  }

  async function loadLatestRelease(repoConfig) {
    var psCommand = utils.buildPowerShellCommand(repoConfig);
    if (els.psCommandText) {
      els.psCommandText.textContent = psCommand;
    }

    bindFooterLinks(repoConfig);

    if (!repoConfig || !utils.isValidSlug(repoConfig.repository)) {
      setStatus('Awaiting GitHub repository configuration', 'warn');
      if (els.heroSize) els.heroSize.textContent = 'Windows x64';
      if (els.directDownloadLabel) els.directDownloadLabel.textContent = 'Repository Not Configured';
      if (els.psFootnote) {
        els.psFootnote.innerHTML = 'Run <code>Configure-Repo.ps1</code> or deploy via GitHub Pages to bind this site automatically to your GitHub repository.';
      }
      return;
    }

    var releasesPageUrl = 'https://github.com/' + repoConfig.repository + '/releases';
    if (els.psFootnote) {
      els.psFootnote.textContent = 'Configured for ' + repoConfig.repository + ' (' + repoConfig.branch + '). Downloads and verifies against SHA256SUMS.txt before launching.';
    }

    try {
      var apiUrl = 'https://api.github.com/repos/' + repoConfig.repository + '/releases/latest';
      var response = await fetch(apiUrl, {
        headers: { 'Accept': 'application/vnd.github+json' }
      });

      if (!response.ok) {
        var apiErr = new Error('GitHub API returned HTTP ' + response.status);
        apiErr.status = response.status;
        throw apiErr;
      }

      var release = await response.json();
      if (!release || release.draft || release.prerelease) {
        throw new Error('No stable public release found');
      }

      var assets = utils.selectReleaseInstallerAssets(release);
      var tag = release.tag_name || 'v1.0.0';

      if (els.heroVersion) els.heroVersion.textContent = tag;
      if (els.footerVersion) els.footerVersion.textContent = tag;
      if (els.manifestVersion) els.manifestVersion.textContent = tag;
      if (els.manifestDate) els.manifestDate.textContent = utils.formatReleaseDate(release.published_at);

      if (els.releaseNotesBtn && release.html_url) {
        els.releaseNotesBtn.href = release.html_url;
        els.releaseNotesBtn.classList.remove('is-hidden');
      }

      if (!assets.installer) {
        setStatus('Release ' + tag + ' found (installer pending)', 'warn');
        enableDownloadButton(els.directDownloadBtn, els.directDownloadLabel, releasesPageUrl, 'Open GitHub Releases (' + tag + ')');
        if (els.heroSize) els.heroSize.textContent = 'See Releases';
        return;
      }

      var sizeLabel = utils.formatBytes(assets.installer.size);
      setStatus('Latest stable release ready · ' + tag, 'ready');
      if (els.releaseTitle) els.releaseTitle.textContent = 'ORBAIM ' + tag + ' for Windows (x64)';
      if (els.heroSize) els.heroSize.textContent = sizeLabel;
      if (els.manifestFilename) els.manifestFilename.textContent = assets.installer.name;
      if (els.manifestSize) els.manifestSize.textContent = sizeLabel;

      enableDownloadButton(
        els.directDownloadBtn,
        els.directDownloadLabel,
        assets.installer.browser_download_url,
        'Download ' + assets.installer.name + ' (' + sizeLabel + ')'
      );
      if (els.heroDownloadBtn) {
        els.heroDownloadBtn.href = assets.installer.browser_download_url;
      }
      if (els.headerDownloadBtn) {
        els.headerDownloadBtn.href = assets.installer.browser_download_url;
      }

      var sha256 = await fetchChecksumForAsset(assets.checksums, assets.installer.name);
      if (sha256) {
        if (els.manifestSha256) els.manifestSha256.textContent = sha256;
        if (els.copyHashBtn) els.copyHashBtn.disabled = false;
      } else if (assets.checksums) {
        if (els.manifestSha256) els.manifestSha256.textContent = 'See SHA256SUMS.txt in release assets';
      } else {
        if (els.manifestSha256) els.manifestSha256.textContent = 'Not attached to release';
      }
    } catch (err) {
      if (err && err.status === 404) {
        setStatus('No release published yet — push tag v1.0.0 to build', 'warn');
      } else if (err && err.status === 403) {
        setStatus('GitHub API rate limit reached — download via GitHub Releases', 'warn');
      } else {
        setStatus('Live release metadata unavailable — use GitHub Releases', 'warn');
      }
      if (els.heroSize) els.heroSize.textContent = 'Windows x64';
      enableDownloadButton(els.directDownloadBtn, els.directDownloadLabel, releasesPageUrl, 'View Releases on GitHub');
      if (els.releaseNotesBtn) {
        els.releaseNotesBtn.href = releasesPageUrl;
        els.releaseNotesBtn.classList.remove('is-hidden');
      }
    }
  }

  async function copyTextWithFeedback(text, button, defaultLabel, copiedLabel) {
    if (!button || !text) return;
    var copied = false;

    if (navigator.clipboard && navigator.clipboard.writeText) {
      try {
        await navigator.clipboard.writeText(text);
        copied = true;
      } catch (_) {
        copied = false;
      }
    }

    if (!copied) {
      try {
        var area = document.createElement('textarea');
        area.value = text;
        area.setAttribute('readonly', '');
        area.style.position = 'fixed';
        area.style.top = '-9999px';
        area.style.left = '-9999px';
        document.body.appendChild(area);
        area.select();
        copied = document.execCommand('copy');
        document.body.removeChild(area);
      } catch (_) {
        copied = false;
      }
    }

    if (copied) {
      button.textContent = copiedLabel;
      button.classList.add('copied');
      window.setTimeout(function () {
        button.textContent = defaultLabel;
        button.classList.remove('copied');
      }, 2200);
    } else {
      button.textContent = 'Select & Ctrl+C';
      window.setTimeout(function () {
        button.textContent = defaultLabel;
      }, 2200);
    }
  }

  if (els.copyPsBtn) {
    els.copyPsBtn.addEventListener('click', function () {
      var cmd = els.psCommandText ? els.psCommandText.textContent : '';
      copyTextWithFeedback(cmd, els.copyPsBtn, 'Copy Command', 'Copied');
    });
  }

  if (els.copyHashBtn) {
    els.copyHashBtn.addEventListener('click', function () {
      var digest = els.manifestSha256 ? els.manifestSha256.textContent : '';
      copyTextWithFeedback(digest, els.copyHashBtn, 'Copy', 'Copied');
    });
  }

  if (els.heroPsBtn && els.psTerminalCard) {
    els.heroPsBtn.addEventListener('click', function () {
      els.psTerminalCard.classList.add('highlight');
      window.setTimeout(function () {
        els.psTerminalCard.classList.remove('highlight');
      }, 1800);
    });
  }

  resolveRepoConfig().then(loadLatestRelease);
})();
