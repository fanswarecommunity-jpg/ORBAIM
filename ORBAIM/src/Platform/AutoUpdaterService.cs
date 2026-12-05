using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace ORBAIM.Platform;

public enum AutoUpdaterState
{
    Idle,
    Checking,
    UpToDate,
    UpdateAvailable,
    Downloading,
    Verifying,
    ReadyToInstall,
    Error
}

public sealed record UpdaterStatusSnapshot(
    AutoUpdaterState State,
    string CurrentVersion,
    string LatestTag,
    string InstallerFileName,
    string ExpectedSha256,
    float DownloadProgress,
    long DownloadedBytes,
    long TotalBytes,
    string StatusMessage,
    string ReadyInstallerPath)
{
    public bool UpdateAvailable => State is AutoUpdaterState.UpdateAvailable
        or AutoUpdaterState.Downloading
        or AutoUpdaterState.Verifying
        or AutoUpdaterState.ReadyToInstall;
}

public static partial class UpdateManifestLogic
{
    public const string DefaultOwner = "fanswarecommunity-jpg";
    public const string DefaultRepo = "ORBAIM";

    [GeneratedRegex(@"^v?(\d+)\.(\d+)\.(\d+)(?:\.\d+)?(?:[-+].*)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex SemverRegex();

    [GeneratedRegex(@"^\s*([a-fA-F0-9]{64})\s+\*?([^\r\n]+?)\s*$", RegexOptions.Compiled)]
    private static partial Regex ShaSumLineRegex();

    public static string GetAssemblySemver()
    {
        var infoAttr = typeof(UpdateManifestLogic).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (TryParseSemver(infoAttr, out var infoVer))
            return $"{infoVer.Major}.{infoVer.Minor}.{Math.Max(0, infoVer.Build)}";

        var asmVer = typeof(UpdateManifestLogic).Assembly.GetName().Version;
        if (asmVer is not null)
            return $"{asmVer.Major}.{asmVer.Minor}.{Math.Max(0, asmVer.Build)}";

        return "1.0.4";
    }

    public static bool TryParseSemver(string? raw, out Version parsed)
    {
        parsed = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        var m = SemverRegex().Match(raw.Trim());
        if (!m.Success)
            return false;

        if (int.TryParse(m.Groups[1].Value, out int major) &&
            int.TryParse(m.Groups[2].Value, out int minor) &&
            int.TryParse(m.Groups[3].Value, out int patch))
        {
            parsed = new Version(major, minor, patch);
            return true;
        }
        return false;
    }

    public static bool IsNewerVersion(string currentVersion, string latestTag)
    {
        if (!TryParseSemver(currentVersion, out var cur) || !TryParseSemver(latestTag, out var lat))
            return false;

        return lat > cur;
    }

    public static string ExtractTagFromLocation(string? locationOrUrl)
    {
        if (string.IsNullOrWhiteSpace(locationOrUrl))
            return string.Empty;

        string clean = locationOrUrl.Trim().TrimEnd('/');
        int idx = clean.LastIndexOf("/tag/", StringComparison.OrdinalIgnoreCase);
        if (idx >= 0)
        {
            string tag = clean[(idx + 5)..];
            int qIdx = tag.IndexOfAny(['?', '#']);
            return qIdx >= 0 ? tag[..qIdx] : tag;
        }

        int slashIdx = clean.LastIndexOf('/');
        return slashIdx >= 0 ? clean[(slashIdx + 1)..] : clean;
    }

    public static string BuildLatestRedirectUrl(string owner = DefaultOwner, string repo = DefaultRepo)
        => $"https://github.com/{owner}/{repo}/releases/latest";

    public static string BuildDownloadUrl(string tag, string fileName, string owner = DefaultOwner, string repo = DefaultRepo)
        => $"https://github.com/{owner}/{repo}/releases/download/{tag}/{fileName}";

    public static bool TryExtractInstallerEntry(
        string shaSumsContent,
        string expectedTag,
        out string fileName,
        out string expectedSha256)
    {
        fileName = string.Empty;
        expectedSha256 = string.Empty;
        if (string.IsNullOrWhiteSpace(shaSumsContent))
            return false;

        string semver = expectedTag.Trim().TrimStart('v', 'V');
        string preferredName = $"ORBAIM-Setup-v{semver}.exe";

        string? fallbackName = null;
        string? fallbackHash = null;

        foreach (string rawLine in shaSumsContent.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var m = ShaSumLineRegex().Match(rawLine);
            if (!m.Success) continue;

            string hash = m.Groups[1].Value.ToLowerInvariant();
            string candidate = m.Groups[2].Value.Trim();
            if (!candidate.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                continue;

            if (string.Equals(candidate, preferredName, StringComparison.OrdinalIgnoreCase))
            {
                fileName = candidate;
                expectedSha256 = hash;
                return true;
            }

            if (fallbackName is null && candidate.StartsWith("ORBAIM-Setup-", StringComparison.OrdinalIgnoreCase))
            {
                fallbackName = candidate;
                fallbackHash = hash;
            }
        }

        if (fallbackName is not null && fallbackHash is not null)
        {
            fileName = fallbackName;
            expectedSha256 = fallbackHash;
            return true;
        }

        return false;
    }
}

public sealed class AutoUpdaterService : IDisposable
{
    private readonly object _sync = new();
    private readonly string _owner;
    private readonly string _repo;
    private readonly string _currentVersion;
    private readonly HttpClient _http;
    private readonly HttpClient _noRedirectHttp;

    private CancellationTokenSource? _cts;
    private UpdaterStatusSnapshot _snapshot;

    public AutoUpdaterService(
        string? currentVersion = null,
        string owner = UpdateManifestLogic.DefaultOwner,
        string repo = UpdateManifestLogic.DefaultRepo)
    {
        _owner = owner;
        _repo = repo;
        _currentVersion = string.IsNullOrWhiteSpace(currentVersion)
            ? UpdateManifestLogic.GetAssemblySemver()
            : currentVersion.Trim().TrimStart('v', 'V');

        _http = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(8)
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"ORBAIM-AutoUpdater/{_currentVersion}");

        _noRedirectHttp = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        })
        {
            Timeout = TimeSpan.FromSeconds(15)
        };
        _noRedirectHttp.DefaultRequestHeaders.UserAgent.ParseAdd($"ORBAIM-AutoUpdater/{_currentVersion}");

        _snapshot = new UpdaterStatusSnapshot(
            AutoUpdaterState.Idle,
            _currentVersion,
            $"v{_currentVersion}",
            string.Empty,
            string.Empty,
            0f,
            0,
            0,
            $"Running ORBAIM v{_currentVersion}. Click Check for Updates to query GitHub Releases.",
            string.Empty);
    }

    public UpdaterStatusSnapshot GetSnapshot()
    {
        lock (_sync)
        {
            return _snapshot;
        }
    }

    private void SetSnapshot(Func<UpdaterStatusSnapshot, UpdaterStatusSnapshot> update)
    {
        lock (_sync)
        {
            _snapshot = update(_snapshot);
        }
    }

    public void CheckForUpdatesAsync()
    {
        CancellationToken token;
        lock (_sync)
        {
            if (_snapshot.State is AutoUpdaterState.Checking or AutoUpdaterState.Downloading or AutoUpdaterState.Verifying)
                return;
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = new CancellationTokenSource();
            token = _cts.Token;
        }

        Task.Run(() => CheckCoreAsync(token), token);
    }

    public void DownloadAndLaunchAsync(Action onExitForInstall)
    {
        UpdaterStatusSnapshot snap = GetSnapshot();
        if (snap.State == AutoUpdaterState.ReadyToInstall && File.Exists(snap.ReadyInstallerPath))
        {
            LaunchInstallerAndExit(snap.ReadyInstallerPath, onExitForInstall);
            return;
        }

        if (snap.State is AutoUpdaterState.Checking or AutoUpdaterState.Downloading or AutoUpdaterState.Verifying)
            return;

        CancellationToken token;
        lock (_sync)
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = new CancellationTokenSource();
            token = _cts.Token;
        }

        Task.Run(() => DownloadAndVerifyCoreAsync(onExitForInstall, token), token);
    }

    private async Task CheckCoreAsync(CancellationToken ct)
    {
        try
        {
            SetSnapshot(s => s with
            {
                State = AutoUpdaterState.Checking,
                DownloadProgress = 0f,
                StatusMessage = "Checking GitHub Releases for latest version..."
            });

            string latestTag = await ResolveLatestTagAsync(ct).ConfigureAwait(false);
            if (!UpdateManifestLogic.TryParseSemver(latestTag, out _))
            {
                SetSnapshot(s => s with
                {
                    State = AutoUpdaterState.UpToDate,
                    StatusMessage = $"No newer release tag found (current v{_currentVersion})."
                });
                return;
            }

            if (!UpdateManifestLogic.IsNewerVersion(_currentVersion, latestTag))
            {
                SetSnapshot(s => s with
                {
                    State = AutoUpdaterState.UpToDate,
                    LatestTag = latestTag,
                    StatusMessage = $"You are on the latest version (v{_currentVersion})."
                });
                return;
            }

            // Fetch SHA256SUMS.txt directly from release download URL (zero API rate-limit)
            string sumsUrl = UpdateManifestLogic.BuildDownloadUrl(latestTag, "SHA256SUMS.txt", _owner, _repo);
            string sumsText = await _http.GetStringAsync(sumsUrl, ct).ConfigureAwait(false);

            if (!UpdateManifestLogic.TryExtractInstallerEntry(sumsText, latestTag, out string fileName, out string sha256))
            {
                string semver = latestTag.TrimStart('v', 'V');
                fileName = $"ORBAIM-Setup-v{semver}.exe";
                sha256 = string.Empty;
            }

            SetSnapshot(s => s with
            {
                State = AutoUpdaterState.UpdateAvailable,
                LatestTag = latestTag,
                InstallerFileName = fileName,
                ExpectedSha256 = sha256,
                StatusMessage = $"Update {latestTag} is available ({fileName}). Ready to download & install."
            });
        }
        catch (OperationCanceledException)
        {
            // Ignore explicit cancellation
        }
        catch (Exception ex)
        {
            SetSnapshot(s => s with
            {
                State = AutoUpdaterState.Error,
                StatusMessage = $"Update check failed: {ex.Message}"
            });
        }
    }

    private async Task DownloadAndVerifyCoreAsync(Action onExitForInstall, CancellationToken ct)
    {
        try
        {
            var snap = GetSnapshot();
            if (!snap.UpdateAvailable || string.IsNullOrWhiteSpace(snap.InstallerFileName))
            {
                await CheckCoreAsync(ct).ConfigureAwait(false);
                snap = GetSnapshot();
                if (snap.State != AutoUpdaterState.UpdateAvailable)
                    return;
            }

            string workDir = Path.Combine(Path.GetTempPath(), $"ORBAIM-Update-{Guid.NewGuid():N}");
            Directory.CreateDirectory(workDir);
            string destPath = Path.Combine(workDir, snap.InstallerFileName);
            string downloadUrl = UpdateManifestLogic.BuildDownloadUrl(snap.LatestTag, snap.InstallerFileName, _owner, _repo);

            SetSnapshot(s => s with
            {
                State = AutoUpdaterState.Downloading,
                DownloadProgress = 0f,
                DownloadedBytes = 0,
                TotalBytes = 0,
                StatusMessage = $"Downloading {snap.InstallerFileName}..."
            });

            using (var resp = await _http.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? 0;

                await using var netStream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var fileStream = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

                byte[] buffer = new byte[81920];
                long downloaded = 0;
                int read;
                while ((read = await netStream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    downloaded += read;
                    float prog = total > 0 ? Math.Clamp((float)downloaded / total, 0f, 1f) : 0.25f;
                    SetSnapshot(s => s with
                    {
                        DownloadProgress = prog,
                        DownloadedBytes = downloaded,
                        TotalBytes = total,
                        StatusMessage = total > 0
                            ? $"Downloading {snap.InstallerFileName}... {prog * 100f:F0}%"
                            : $"Downloading {snap.InstallerFileName}... {downloaded / (1024.0 * 1024.0):F1} MB"
                    });
                }
            }

            SetSnapshot(s => s with
            {
                State = AutoUpdaterState.Verifying,
                DownloadProgress = 1f,
                StatusMessage = "Verifying SHA-256 checksum..."
            });

            if (!string.IsNullOrWhiteSpace(snap.ExpectedSha256))
            {
                await using var verifyStream = File.OpenRead(destPath);
                byte[] hashBytes = await SHA256.HashDataAsync(verifyStream, ct).ConfigureAwait(false);
                string actualSha = Convert.ToHexStringLower(hashBytes);
                if (!string.Equals(actualSha, snap.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(destPath); } catch { }
                    SetSnapshot(s => s with
                    {
                        State = AutoUpdaterState.Error,
                        StatusMessage = "SHA-256 verification failed. Update aborted for safety."
                    });
                    return;
                }
            }

            SetSnapshot(s => s with
            {
                State = AutoUpdaterState.ReadyToInstall,
                ReadyInstallerPath = destPath,
                StatusMessage = $"Verified {snap.LatestTag}. Launching installer..."
            });

            LaunchInstallerAndExit(destPath, onExitForInstall);
        }
        catch (OperationCanceledException)
        {
            // Ignore
        }
        catch (Exception ex)
        {
            SetSnapshot(s => s with
            {
                State = AutoUpdaterState.Error,
                StatusMessage = $"Download failed: {ex.Message}"
            });
        }
    }

    private async Task<string> ResolveLatestTagAsync(CancellationToken ct)
    {
        string url = UpdateManifestLogic.BuildLatestRedirectUrl(_owner, _repo);
        using var req = new HttpRequestMessage(HttpMethod.Head, url);
        using var resp = await _noRedirectHttp.SendAsync(req, ct).ConfigureAwait(false);

        if (resp.StatusCode is HttpStatusCode.Found or HttpStatusCode.MovedPermanently or HttpStatusCode.RedirectKeepVerb or HttpStatusCode.TemporaryRedirect)
        {
            string? loc = resp.Headers.Location?.ToString();
            return UpdateManifestLogic.ExtractTagFromLocation(loc);
        }

        // Fallback GET if server didn't return redirect on HEAD
        using var getResp = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        getResp.EnsureSuccessStatusCode();
        return UpdateManifestLogic.ExtractTagFromLocation(getResp.RequestMessage?.RequestUri?.ToString());
    }

    private static void LaunchInstallerAndExit(string installerPath, Action onExitForInstall)
    {
        if (OperatingSystem.IsWindows() && File.Exists(installerPath))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = installerPath,
                Arguments = "/SILENT /CLOSEAPPLICATIONS /LAUNCHAFTER=1",
                UseShellExecute = true
            });
            onExitForInstall();
        }
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _http.Dispose();
        _noRedirectHttp.Dispose();
    }
}
