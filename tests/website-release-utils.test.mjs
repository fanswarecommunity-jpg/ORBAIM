import test from 'node:test';
import assert from 'node:assert/strict';

await import('../website/release-utils.js');
const utils = globalThis.OrbaimReleaseUtils;

test('isValidSlug accepts valid owner/repo slugs and rejects invalid inputs', () => {
  assert.equal(utils.isValidSlug('octocat/ORBAIM'), true);
  assert.equal(utils.isValidSlug('team-aim/orbaim.win_64'), true);
  assert.equal(utils.isValidSlug(''), false);
  assert.equal(utils.isValidSlug('invalid-slug'), false);
  assert.equal(utils.isValidSlug('a/b/c'), false);
  assert.equal(utils.isValidSlug('<OWNER>/<REPOSITORY>'), false);
});

test('parseGitHubPagesLocation extracts owner and project repository correctly', () => {
  const parsed = utils.parseGitHubPagesLocation('orbaim-dev.github.io', '/ORBAIM/');
  assert.deepEqual(parsed, {
    owner: 'orbaim-dev',
    name: 'ORBAIM',
    repository: 'orbaim-dev/ORBAIM',
    branch: 'main'
  });

  const rootSite = utils.parseGitHubPagesLocation('orbaim-dev.github.io', '/');
  assert.equal(rootSite.repository, 'orbaim-dev/orbaim-dev.github.io');

  assert.equal(utils.parseGitHubPagesLocation('localhost', '/'), null);
});

test('parseSha256Sums parses standard and asterisk-prefixed manifests', () => {
  const digestA = 'a'.repeat(64);
  const digestB = 'b'.repeat(64);
  const manifest = `${digestA}  ORBAIM-Setup-v1.0.0.exe\n${digestB} *Releases\\ORBAIM-Setup-v1.0.1.exe\n`;
  const parsed = utils.parseSha256Sums(manifest);
  assert.equal(parsed['ORBAIM-Setup-v1.0.0.exe'], digestA);
  assert.equal(parsed['ORBAIM-Setup-v1.0.1.exe'], digestB);
});

test('selectReleaseInstallerAssets finds setup exe and SHA256SUMS.txt', () => {
  const release = {
    tag_name: 'v1.2.0',
    assets: [
      { name: 'notes.txt', browser_download_url: 'https://example.com/notes.txt' },
      { name: 'ORBAIM-Setup-v1.2.0.exe', size: 68_157_440, browser_download_url: 'https://example.com/setup.exe' },
      { name: 'SHA256SUMS.txt', browser_download_url: 'https://example.com/sums.txt' }
    ]
  };
  const selected = utils.selectReleaseInstallerAssets(release);
  assert.equal(selected.installer.name, 'ORBAIM-Setup-v1.2.0.exe');
  assert.equal(selected.checksums.name, 'SHA256SUMS.txt');
});

test('buildPowerShellCommand builds clean irm | iex command or unconfigured template', () => {
  assert.equal(
    utils.buildPowerShellCommand({ repository: 'user/ORBAIM', branch: 'main' }),
    'irm https://raw.githubusercontent.com/user/ORBAIM/main/install.ps1 | iex'
  );
  assert.equal(
    utils.buildPowerShellCommand(null),
    'irm https://raw.githubusercontent.com/<OWNER>/<REPOSITORY>/<BRANCH>/install.ps1 | iex'
  );
});

test('formatBytes formats MB and KB cleanly', () => {
  assert.equal(utils.formatBytes(68_157_440), '65.0 MB');
  assert.equal(utils.formatBytes(512 * 1024), '512 KB');
  assert.equal(utils.formatBytes(0), '—');
});
