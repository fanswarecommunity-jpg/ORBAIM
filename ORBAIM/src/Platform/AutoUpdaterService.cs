using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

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

public sealed record ReleaseEntryInfo(
    string TagName,
    string VersionLabel,
    string Title,
    string PublishedAtIso,
    bool IsPrerelease,
    string InstallerFileName,
    string InstallerDownloadUrl,
    string ShaSumsUrl,
    long InstallerSizeBytes);

public sealed record ReleaseCatalogSnapshot(
    bool IsLoading,
    string ErrorMessage,
    IReadOnlyList<ReleaseEntryInfo> Releases);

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

    [GeneratedRegex(@"^v?(\d+)\.(\d+)\.(\d+)(?:\.\d+)?(?:-([0-9A-Za-z.-]+))?(?:\+.*)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex SemverRegex();

    [GeneratedRegex(@"^\s*([a-fA-F0-9]{64})\s+\*?([^\r\n]+?)\s*$", RegexOptions.Compiled)]
    private static partial Regex ShaSumLineRegex();

    public static string GetAssemblySemver()
    {
        var infoAttr = typeof(UpdateManifestLogic).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (TryParseSemver(infoAttr, out var infoVer, out var prerelease))
        {
            return string.IsNullOrWhiteSpace(prerelease)
                ? $"{infoVer.Major}.{infoVer.Minor}.{Math.Max(0, infoVer.Build)}"
                : $"{infoVer.Major}.{infoVer.Minor}.{Math.Max(0, infoVer.Build)}-{prerelease}";
        }

        var asmVer = typeof(UpdateManifestLogic).Assembly.GetName().Version;
        if (asmVer is not null)
            return $"{asmVer.Major}.{asmVer.Minor}.{Math.Max(0, asmVer.Build)}";

        return "1.0.5-beta";
    }

    public static bool TryParseSemver(string? raw, out Version parsed)
        => TryParseSemver(raw, out parsed, out _);

    public static bool TryParseSemver(string? raw, out Version parsed, out string prerelease)
    {
        parsed = new Version(0, 0, 0);
        prerelease = string.Empty;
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
            prerelease = m.Groups[4].Success ? m.Groups[4].Value.Trim() : string.Empty;
            return true;
        }
        return false;
    }

    public static int CompareVersions(string? left, string? right)
    {
        bool leftOk = TryParseSemver(left, out var leftCore, out var leftPre);
        bool rightOk = TryParseSemver(right, out var rightCore, out var rightPre);
        if (!leftOk && !rightOk) return 0;
        if (!leftOk) return -1;
        if (!rightOk) return 1;

        int coreCmp = leftCore.CompareTo(rightCore);
        if (coreCmp != 0)
            return coreCmp;

        bool leftIsStable = string.IsNullOrEmpty(leftPre);
        bool rightIsStable = string.IsNullOrEmpty(rightPre);
        if (leftIsStable && rightIsStable) return 0;
        if (leftIsStable) return 1;
        if (rightIsStable) return -1;

        string[] leftParts = leftPre.Split('.', StringSplitOptions.RemoveEmptyEntries);
        string[] rightParts = rightPre.Split('.', StringSplitOptions.RemoveEmptyEntries);
        int maxLen = Math.Max(leftParts.Length, rightParts.Length);
        for (int i = 0; i < maxLen; i++)
        {
            if (i >= leftParts.Length) return -1;
            if (i >= rightParts.Length) return 1;

            bool lNumOk = int.TryParse(leftParts[i], out int lNum);
            bool rNumOk = int.TryParse(rightParts[i], out int rNum);
            if (lNumOk && rNumOk)
            {
                int cmp = lNum.CompareTo(rNum);
                if (cmp != 0) return cmp;
            }
            else if (lNumOk != rNumOk)
            {
                return lNumOk ? -1 : 1;
            }
            else
            {
                int cmp = string.CompareOrdinal(leftParts[i], rightParts[i]);
                if (cmp != 0) return cmp;
            }
        }
        return 0;
    }

    public static bool IsPrereleaseVersion(string? raw)
        => TryParseSemver(raw, out _, out string prerelease) && !string.IsNullOrWhiteSpace(prerelease);

    public static bool IsNewerVersion(string currentVersion, string latestTag)
    {
        if (!TryParseSemver(currentVersion, out _, out _) || !TryParseSemver(latestTag, out _, out _))
            return false;

        return CompareVersions(latestTag, currentVersion) > 0;
    }

    public static bool ShouldOfferUpdate(
        string currentVersion,
        string candidateTag,
        bool candidateIsGitHubPrerelease,
        bool includeBetaUpdates)
    {
        if (!TryParseSemver(currentVersion, out _, out _) || !TryParseSemver(candidateTag, out _, out string prerelease))
            return false;

        bool candidateIsBeta = candidateIsGitHubPrerelease || !string.IsNullOrWhiteSpace(prerelease);
        if (candidateIsBeta && !includeBetaUpdates)
            return false;

        return CompareVersions(candidateTag, currentVersion) > 0;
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

    public static List<ReleaseEntryInfo> ParseReleasesAtom(
        string atomXml,
        string owner = DefaultOwner,
        string repo = DefaultRepo)
    {
        var list = new List<ReleaseEntryInfo>();
        if (string.IsNullOrWhiteSpace(atomXml))
            return list;

        try
        {
            var doc = XDocument.Parse(atomXml);
            XNamespace ns = doc.Root?.GetDefaultNamespace() ?? XNamespace.None;

            foreach (var entry in doc.Descendants(ns + "entry"))
            {
                string linkHref = entry.Elements(ns + "link")
                    .Select(l => (string?)l.Attribute("href"))
                    .FirstOrDefault(h => !string.IsNullOrWhiteSpace(h)) ?? string.Empty;
                string idVal = entry.Element(ns + "id")?.Value ?? string.Empty;

                string tag = ExtractTagFromLocation(!string.IsNullOrWhiteSpace(linkHref) ? linkHref : idVal);
                if (string.IsNullOrWhiteSpace(tag) ||
                    tag.StartsWith("ORBAIMobile", StringComparison.OrdinalIgnoreCase) ||
                    !TryParseSemver(tag, out _, out _))
                {
                    continue;
                }

                string title = entry.Element(ns + "title")?.Value?.Trim() ?? tag;
                string updated = entry.Element(ns + "updated")?.Value?.Trim() ?? string.Empty;
                string verLabel = tag.Trim().TrimStart('v', 'V');
                string installerName = $"ORBAIM-Setup-v{verLabel}.exe";

                list.Add(new ReleaseEntryInfo(
                    TagName: tag,
                    VersionLabel: verLabel,
                    Title: string.IsNullOrWhiteSpace(title) ? tag : title,
                    PublishedAtIso: updated,
                    IsPrerelease: IsPrereleaseVersion(verLabel),
                    InstallerFileName: installerName,
                    InstallerDownloadUrl: BuildDownloadUrl(tag, installerName, owner, repo),
                    ShaSumsUrl: BuildDownloadUrl(tag, "SHA256SUMS.txt", owner, repo),
                    InstallerSizeBytes: 0));
            }
        }
        catch
        {
            // Return whatever was parsed cleanly
        }

        list.Sort((a, b) => CompareVersions(b.VersionLabel, a.VersionLabel));
        return list;
    }

    public static bool TryParseExpandedAssetsHtml(
        string html,
        string tag,
        out string installerName,
        out string installerUrl,
        out string shaSumsUrl)
    {
        installerName = string.Empty;
        installerUrl = string.Empty;
        shaSumsUrl = string.Empty;
        if (string.IsNullOrWhiteSpace(html))
            return false;

        foreach (Match m in Regex.Matches(html, @"href=""([^""]*/releases/download/[^""]+)""", RegexOptions.IgnoreCase))
        {
            string href = m.Groups[1].Value;
            string fullUrl = href.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? href
                : $"https://github.com{href}";
            int slash = fullUrl.LastIndexOf('/');
            string fileName = slash >= 0 ? fullUrl[(slash + 1)..] : fullUrl;
            int qIdx = fileName.IndexOf('?');
            if (qIdx >= 0) fileName = fileName[..qIdx];

            if (fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                fileName.StartsWith("ORBAIM-Setup-", StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrEmpty(installerUrl))
            {
                installerName = Uri.UnescapeDataString(fileName);
                installerUrl = fullUrl;
            }
            else if (string.Equals(fileName, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
            {
                shaSumsUrl = fullUrl;
            }
        }

        return !string.IsNullOrWhiteSpace(installerUrl);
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
    private CancellationTokenSource? _catalogCts;
    private volatile bool _includeBetaUpdates;
    private UpdaterStatusSnapshot _snapshot;
    private ReleaseCatalogSnapshot _releaseCatalog = new(false, string.Empty, []);
    private List<ReleaseEntryInfo>? _cachedReleases;
    private DateTimeOffset _cachedReleasesAtUtc;

    public AutoUpdaterService(
        string? currentVersion = null,
        string owner = UpdateManifestLogic.DefaultOwner,
        string repo = UpdateManifestLogic.DefaultRepo,
        bool includeBetaUpdates = false)
    {
        _owner = owner;
        _repo = repo;
        _includeBetaUpdates = includeBetaUpdates;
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

    public bool IncludeBetaUpdates => _includeBetaUpdates;

    public void SetIncludeBetaUpdates(bool enabled) => _includeBetaUpdates = enabled;

    public UpdaterStatusSnapshot GetSnapshot()
    {
        lock (_sync)
        {
            return _snapshot;
        }
    }

    public ReleaseCatalogSnapshot GetReleaseCatalogSnapshot()
    {
        lock (_sync)
        {
            return _releaseCatalog;
        }
    }

    private void SetSnapshot(Func<UpdaterStatusSnapshot, UpdaterStatusSnapshot> update)
    {
        lock (_sync)
        {
            _snapshot = update(_snapshot);
        }
    }

    private void SetCatalogSnapshot(ReleaseCatalogSnapshot next)
    {
        lock (_sync)
        {
            _releaseCatalog = next;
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

    public void FetchAvailableReleasesAsync()
    {
        CancellationToken token;
        lock (_sync)
        {
            if (_releaseCatalog.IsLoading)
                return;
            _catalogCts?.Cancel();
            _catalogCts?.Dispose();
            _catalogCts = new CancellationTokenSource();
            token = _catalogCts.Token;
            _releaseCatalog = _releaseCatalog with { IsLoading = true, ErrorMessage = string.Empty };
        }

        Task.Run(() => FetchReleasesCoreAsync(token), token);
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

    public void DownloadAndLaunchSpecificReleaseAsync(ReleaseEntryInfo release, Action onExitForInstall)
    {
        if (string.IsNullOrWhiteSpace(release.InstallerDownloadUrl))
            return;

        UpdaterStatusSnapshot snap = GetSnapshot();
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

        Task.Run(() => DownloadSpecificReleaseCoreAsync(release, onExitForInstall, token), token);
    }

    private async Task<List<ReleaseEntryInfo>> FetchParsedReleasesAsync(CancellationToken ct, bool forceRefresh = false)
    {
        if (!forceRefresh &&
            _cachedReleases is not null &&
            (DateTimeOffset.UtcNow - _cachedReleasesAtUtc) < TimeSpan.FromSeconds(90))
        {
            return _cachedReleases;
        }

        List<ReleaseEntryInfo>? apiList = await TryFetchFromGitHubApiAsync(ct).ConfigureAwait(false);
        List<ReleaseEntryInfo> result;
        if (apiList is not null && apiList.Count > 0)
        {
            result = apiList;
        }
        else
        {
            result = await FetchFromWebFeedAsync(ct).ConfigureAwait(false);
        }

        if (result.Count > 0)
        {
            _cachedReleases = result;
            _cachedReleasesAtUtc = DateTimeOffset.UtcNow;
        }
        return result;
    }

    private async Task<List<ReleaseEntryInfo>?> TryFetchFromGitHubApiAsync(CancellationToken ct)
    {
        try
        {
            string url = $"https://api.github.com/repos/{_owner}/{_repo}/releases?per_page=25";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return null;

            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);

            var list = new List<ReleaseEntryInfo>();
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in doc.RootElement.EnumerateArray())
                {
                    if (item.TryGetProperty("draft", out var draftProp) && draftProp.GetBoolean())
                        continue;

                    string tag = item.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() ?? string.Empty : string.Empty;
                    if (string.IsNullOrWhiteSpace(tag) ||
                        tag.StartsWith("ORBAIMobile", StringComparison.OrdinalIgnoreCase) ||
                        !UpdateManifestLogic.TryParseSemver(tag, out _, out _))
                    {
                        continue;
                    }

                    string title = item.TryGetProperty("name", out var nameProp) ? nameProp.GetString() ?? tag : tag;
                    string published = item.TryGetProperty("published_at", out var pubProp) ? pubProp.GetString() ?? string.Empty : string.Empty;
                    bool isPre = item.TryGetProperty("prerelease", out var preProp) && preProp.GetBoolean();

                    string installerName = string.Empty;
                    string installerUrl = string.Empty;
                    string shaSumsUrl = string.Empty;
                    long installerSize = 0;

                    if (item.TryGetProperty("assets", out var assetsProp) && assetsProp.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var asset in assetsProp.EnumerateArray())
                        {
                            string aName = asset.TryGetProperty("name", out var an) ? an.GetString() ?? string.Empty : string.Empty;
                            string aUrl = asset.TryGetProperty("browser_download_url", out var au) ? au.GetString() ?? string.Empty : string.Empty;
                            long aSize = asset.TryGetProperty("size", out var asz) && asz.TryGetInt64(out long parsedSize) ? parsedSize : 0;

                            if (aName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                                aName.StartsWith("ORBAIM-Setup-", StringComparison.OrdinalIgnoreCase) &&
                                string.IsNullOrEmpty(installerUrl))
                            {
                                installerName = aName;
                                installerUrl = aUrl;
                                installerSize = aSize;
                            }
                            else if (string.Equals(aName, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                            {
                                shaSumsUrl = aUrl;
                            }
                        }
                    }

                    if (string.IsNullOrWhiteSpace(installerUrl))
                        continue;

                    string verLabel = tag.Trim().TrimStart('v', 'V');
                    list.Add(new ReleaseEntryInfo(
                        TagName: tag,
                        VersionLabel: verLabel,
                        Title: string.IsNullOrWhiteSpace(title) ? tag : title,
                        PublishedAtIso: published,
                        IsPrerelease: isPre || UpdateManifestLogic.IsPrereleaseVersion(verLabel),
                        InstallerFileName: installerName,
                        InstallerDownloadUrl: installerUrl,
                        ShaSumsUrl: shaSumsUrl,
                        InstallerSizeBytes: installerSize));
                }
            }

            list.Sort((a, b) => UpdateManifestLogic.CompareVersions(b.VersionLabel, a.VersionLabel));
            return list;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    private async Task<List<ReleaseEntryInfo>> FetchFromWebFeedAsync(CancellationToken ct)
    {
        string atomUrl = $"https://github.com/{_owner}/{_repo}/releases.atom";
        using var req = new HttpRequestMessage(HttpMethod.Get, atomUrl);
        using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        string atomXml = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        var entries = UpdateManifestLogic.ParseReleasesAtom(atomXml, _owner, _repo);

        // Enrich top entries via rate-limit-free expanded_assets fragments so exact filenames match
        var enriched = new List<ReleaseEntryInfo>(entries.Count);
        for (int i = 0; i < entries.Count; i++)
        {
            var rel = entries[i];
            if (i < 8)
            {
                try
                {
                    string expUrl = $"https://github.com/{_owner}/{_repo}/releases/expanded_assets/{Uri.EscapeDataString(rel.TagName)}";
                    string expHtml = await _http.GetStringAsync(expUrl, ct).ConfigureAwait(false);
                    if (UpdateManifestLogic.TryParseExpandedAssetsHtml(expHtml, rel.TagName, out string iName, out string iUrl, out string sUrl))
                    {
                        rel = rel with
                        {
                            InstallerFileName = iName,
                            InstallerDownloadUrl = iUrl,
                            ShaSumsUrl = string.IsNullOrWhiteSpace(sUrl) ? rel.ShaSumsUrl : sUrl
                        };
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    // Keep deterministic download URLs derived from tag
                }
            }
            enriched.Add(rel);
        }

        return enriched;
    }

    private async Task FetchReleasesCoreAsync(CancellationToken ct)
    {
        try
        {
            var list = await FetchParsedReleasesAsync(ct, forceRefresh: true).ConfigureAwait(false);
            SetCatalogSnapshot(new ReleaseCatalogSnapshot(false, list.Count == 0 ? "No installer releases found on GitHub." : string.Empty, list));
        }
        catch (OperationCanceledException)
        {
            // Ignore explicit cancellation
        }
        catch (Exception ex)
        {
            SetCatalogSnapshot(new ReleaseCatalogSnapshot(false, $"Could not load release list: {ex.Message}", []));
        }
    }

    private async Task CheckCoreAsync(CancellationToken ct)
    {
        try
        {
            bool includeBeta = _includeBetaUpdates;
            SetSnapshot(s => s with
            {
                State = AutoUpdaterState.Checking,
                DownloadProgress = 0f,
                StatusMessage = includeBeta
                    ? "Checking GitHub Releases (including -beta pre-releases)..."
                    : "Checking GitHub Releases for latest stable version..."
            });

            string candidateTag = string.Empty;
            bool candidateIsPrerelease = false;
            string explicitSumsUrl = string.Empty;
            string fallbackFileName = string.Empty;

            if (includeBeta)
            {
                try
                {
                    var releases = await FetchParsedReleasesAsync(ct).ConfigureAwait(false);
                    if (releases.Count > 0)
                    {
                        var best = releases[0];
                        candidateTag = best.TagName;
                        candidateIsPrerelease = best.IsPrerelease;
                        explicitSumsUrl = best.ShaSumsUrl;
                        fallbackFileName = best.InstallerFileName;
                    }
                }
                catch
                {
                    // Fall back cleanly to /releases/latest if API fails or is rate-limited
                }
            }

            if (string.IsNullOrWhiteSpace(candidateTag))
            {
                candidateTag = await ResolveLatestTagAsync(ct).ConfigureAwait(false);
                candidateIsPrerelease = UpdateManifestLogic.IsPrereleaseVersion(candidateTag);
            }

            if (!UpdateManifestLogic.TryParseSemver(candidateTag, out _))
            {
                SetSnapshot(s => s with
                {
                    State = AutoUpdaterState.UpToDate,
                    StatusMessage = $"No newer release tag found (current v{_currentVersion})."
                });
                return;
            }

            if (!UpdateManifestLogic.ShouldOfferUpdate(_currentVersion, candidateTag, candidateIsPrerelease, includeBeta))
            {
                SetSnapshot(s => s with
                {
                    State = AutoUpdaterState.UpToDate,
                    LatestTag = candidateTag,
                    StatusMessage = includeBeta
                        ? $"You are on the latest version (v{_currentVersion})."
                        : $"You are on the latest stable version (v{_currentVersion})."
                });
                return;
            }

            // Fetch SHA256SUMS.txt directly from release download URL (zero API rate-limit)
            string sumsUrl = !string.IsNullOrWhiteSpace(explicitSumsUrl)
                ? explicitSumsUrl
                : UpdateManifestLogic.BuildDownloadUrl(candidateTag, "SHA256SUMS.txt", _owner, _repo);
            string sumsText = await _http.GetStringAsync(sumsUrl, ct).ConfigureAwait(false);

            if (!UpdateManifestLogic.TryExtractInstallerEntry(sumsText, candidateTag, out string fileName, out string sha256))
            {
                string semver = candidateTag.TrimStart('v', 'V');
                fileName = !string.IsNullOrWhiteSpace(fallbackFileName) ? fallbackFileName : $"ORBAIM-Setup-v{semver}.exe";
                sha256 = string.Empty;
            }

            string channelTag = candidateIsPrerelease ? "Beta Pre-release" : "Release";
            SetSnapshot(s => s with
            {
                State = AutoUpdaterState.UpdateAvailable,
                LatestTag = candidateTag,
                InstallerFileName = fileName,
                ExpectedSha256 = sha256,
                StatusMessage = $"{channelTag} {candidateTag} is available ({fileName}). Ready to download & install."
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

    private async Task DownloadSpecificReleaseCoreAsync(ReleaseEntryInfo release, Action onExitForInstall, CancellationToken ct)
    {
        try
        {
            string expectedSha = string.Empty;
            string resolvedName = release.InstallerFileName;

            if (!string.IsNullOrWhiteSpace(release.ShaSumsUrl))
            {
                try
                {
                    string sumsText = await _http.GetStringAsync(release.ShaSumsUrl, ct).ConfigureAwait(false);
                    if (UpdateManifestLogic.TryExtractInstallerEntry(sumsText, release.TagName, out string parsedName, out string parsedSha))
                    {
                        if (string.IsNullOrWhiteSpace(resolvedName))
                            resolvedName = parsedName;
                        expectedSha = parsedSha;
                    }
                }
                catch
                {
                    // Proceed cleanly if historical release omitted SHA256SUMS.txt
                }
            }

            if (string.IsNullOrWhiteSpace(resolvedName))
                resolvedName = $"ORBAIM-Setup-{release.TagName}.exe";

            SetSnapshot(s => s with
            {
                State = AutoUpdaterState.Downloading,
                LatestTag = release.TagName,
                InstallerFileName = resolvedName,
                ExpectedSha256 = expectedSha,
                DownloadProgress = 0f,
                DownloadedBytes = 0,
                TotalBytes = release.InstallerSizeBytes,
                StatusMessage = $"Downloading {resolvedName} ({release.TagName})..."
            });

            await ExecuteDownloadVerifyAndInstallAsync(release.TagName, resolvedName, release.InstallerDownloadUrl, expectedSha, onExitForInstall, ct).ConfigureAwait(false);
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
                StatusMessage = $"Version switch failed: {ex.Message}"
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

            string downloadUrl = UpdateManifestLogic.BuildDownloadUrl(snap.LatestTag, snap.InstallerFileName, _owner, _repo);
            await ExecuteDownloadVerifyAndInstallAsync(snap.LatestTag, snap.InstallerFileName, downloadUrl, snap.ExpectedSha256, onExitForInstall, ct).ConfigureAwait(false);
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

    private async Task ExecuteDownloadVerifyAndInstallAsync(
        string tag,
        string installerFileName,
        string downloadUrl,
        string expectedSha256,
        Action onExitForInstall,
        CancellationToken ct)
    {
        string workDir = Path.Combine(Path.GetTempPath(), $"ORBAIM-Update-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workDir);
        string destPath = Path.Combine(workDir, installerFileName);

        SetSnapshot(s => s with
        {
            State = AutoUpdaterState.Downloading,
            LatestTag = tag,
            InstallerFileName = installerFileName,
            ExpectedSha256 = expectedSha256,
            DownloadProgress = 0f,
            DownloadedBytes = 0,
            TotalBytes = 0,
            StatusMessage = $"Downloading {installerFileName}..."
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
                        ? $"Downloading {installerFileName}... {prog * 100f:F0}%"
                        : $"Downloading {installerFileName}... {downloaded / (1024.0 * 1024.0):F1} MB"
                });
            }
        }

        SetSnapshot(s => s with
        {
            State = AutoUpdaterState.Verifying,
            DownloadProgress = 1f,
            StatusMessage = "Verifying SHA-256 checksum..."
        });

        if (!string.IsNullOrWhiteSpace(expectedSha256))
        {
            await using var verifyStream = File.OpenRead(destPath);
            byte[] hashBytes = await SHA256.HashDataAsync(verifyStream, ct).ConfigureAwait(false);
            string actualSha = Convert.ToHexStringLower(hashBytes);
            if (!string.Equals(actualSha, expectedSha256, StringComparison.OrdinalIgnoreCase))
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
            StatusMessage = $"Verified {tag}. Launching installer..."
        });

        LaunchInstallerAndExit(destPath, onExitForInstall);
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
        _catalogCts?.Cancel();
        _catalogCts?.Dispose();
        _http.Dispose();
        _noRedirectHttp.Dispose();
    }
}
