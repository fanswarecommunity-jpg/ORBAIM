(function (root, factory) {
  root.OrbaimReleaseUtils = factory();
}(typeof globalThis !== 'undefined' ? globalThis : window, function () {
  'use strict';

  function isValidSlug(value) {
    return typeof value === 'string' && /^[A-Za-z0-9_.-]+\/[A-Za-z0-9_.-]+$/.test(value.trim());
  }

  function parseGitHubPagesLocation(hostname, pathname) {
    if (typeof hostname !== 'string' || !hostname.endsWith('.github.io')) {
      return null;
    }
    var owner = hostname.slice(0, -'.github.io'.length).trim();
    if (!owner) return null;

    var segments = (pathname || '/').split('/').filter(Boolean);
    var repo = segments.length > 0 ? segments[0] : (owner + '.github.io');
    if (!repo) return null;

    return {
      owner: owner,
      name: repo,
      repository: owner + '/' + repo,
      branch: 'main'
    };
  }

  function formatBytes(bytes) {
    if (typeof bytes !== 'number' || !isFinite(bytes) || bytes <= 0) {
      return '—';
    }
    var mb = bytes / (1024 * 1024);
    if (mb >= 1) {
      return mb.toFixed(1) + ' MB';
    }
    var kb = bytes / 1024;
    return Math.round(kb) + ' KB';
  }

  function parseSha256Sums(content) {
    var map = {};
    if (typeof content !== 'string') return map;
    var lines = content.split(/\r?\n/);
    for (var i = 0; i < lines.length; i++) {
      var line = lines[i].trim();
      if (!line) continue;
      var match = /^([a-fA-F0-9]{64})\s+\*?(.+)$/.exec(line);
      if (match) {
        var digest = match[1].toLowerCase();
        var rawTarget = match[2].trim();
        var fileName = rawTarget.split(/[\\/]/).pop();
        if (fileName) {
          map[fileName] = digest;
        }
      }
    }
    return map;
  }

  function selectReleaseInstallerAssets(release) {
    if (!release || !Array.isArray(release.assets)) {
      return { installer: null, checksums: null };
    }
    var installer = null;
    var checksums = null;
    for (var i = 0; i < release.assets.length; i++) {
      var asset = release.assets[i];
      if (!asset || typeof asset.name !== 'string') continue;
      if (!installer && /^ORBAIM-Setup-v.+\.exe$/i.test(asset.name)) {
        installer = asset;
      } else if (!checksums && asset.name === 'SHA256SUMS.txt') {
        checksums = asset;
      }
    }
    return { installer: installer, checksums: checksums };
  }

  function buildPowerShellCommand(repoConfig) {
    if (!repoConfig || !isValidSlug(repoConfig.repository)) {
      return 'irm https://raw.githubusercontent.com/<OWNER>/<REPOSITORY>/<BRANCH>/install.ps1 | iex';
    }
    var branch = (repoConfig.branch && String(repoConfig.branch).trim()) || 'main';
    return 'irm https://raw.githubusercontent.com/' + repoConfig.repository + '/' + branch + '/install.ps1 | iex';
  }

  function formatReleaseDate(isoDate) {
    if (!isoDate) return '—';
    var d = new Date(isoDate);
    if (isNaN(d.getTime())) return '—';
    return d.toISOString().slice(0, 10);
  }

  return {
    isValidSlug: isValidSlug,
    parseGitHubPagesLocation: parseGitHubPagesLocation,
    formatBytes: formatBytes,
    parseSha256Sums: parseSha256Sums,
    selectReleaseInstallerAssets: selectReleaseInstallerAssets,
    buildPowerShellCommand: buildPowerShellCommand,
    formatReleaseDate: formatReleaseDate
  };
}));
