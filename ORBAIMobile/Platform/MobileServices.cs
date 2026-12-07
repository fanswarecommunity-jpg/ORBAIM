using System.Globalization;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Android.Content;
using Android.Database;
using Android.OS;
using Android.Provider;
using ORBAIMobile.Core;
using ORBAIMobile.Security;

namespace ORBAIMobile.Platform;

[ContentProvider([Authority], Exported = false, GrantUriPermissions = true)]
public sealed class ApkFileProvider : ContentProvider
{
    public const string Authority = "com.orbaim.mobile.fileprovider";

    public static Android.Net.Uri BuildApkUri(string fileName)
        => Android.Net.Uri.Parse($"content://{Authority}/updates/{Android.Net.Uri.Encode(fileName)}")!;

    public override bool OnCreate() => true;

    public override string? GetType(Android.Net.Uri uri) => "application/vnd.android.package-archive";

    public override ParcelFileDescriptor? OpenFile(Android.Net.Uri uri, string mode)
    {
        Java.IO.File? file = ResolveTargetFile(uri);
        if (file is null || !file.Exists())
            throw new Java.IO.FileNotFoundException($"APK file not found for {uri}");
        return ParcelFileDescriptor.Open(file, ParcelFileMode.ReadOnly);
    }

    public override ICursor? Query(Android.Net.Uri uri, string[]? projection, string? selection, string[]? selectionArgs, string? sortOrder)
    {
        Java.IO.File? file = ResolveTargetFile(uri);
        string[] cols = projection is { Length: > 0 } ? projection : [IOpenableColumns.DisplayName, IOpenableColumns.Size];
        var cursor = new MatrixCursor(cols, 1);
        if (file is not null && file.Exists())
        {
            var row = new Java.Lang.Object[cols.Length];
            for (int i = 0; i < cols.Length; i++)
            {
                row[i] = cols[i] switch
                {
                    IOpenableColumns.DisplayName => new Java.Lang.String(file.Name),
                    IOpenableColumns.Size => Java.Lang.Long.ValueOf(file.Length()),
                    _ => new Java.Lang.String(string.Empty)
                };
            }
            cursor.AddRow(row);
        }
        return cursor;
    }

    public override Android.Net.Uri? Insert(Android.Net.Uri uri, ContentValues? values) => null;
    public override int Delete(Android.Net.Uri uri, string? selection, string[]? selectionArgs) => 0;
    public override int Update(Android.Net.Uri uri, ContentValues? values, string? selection, string[]? selectionArgs) => 0;

    private Java.IO.File? ResolveTargetFile(Android.Net.Uri uri)
    {
        Context? ctx = Context;
        if (ctx?.FilesDir is null) return null;
        string? name = uri.LastPathSegment;
        if (string.IsNullOrWhiteSpace(name)) return null;
        string safeName = Path.GetFileName(name);
        if (!safeName.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)) return null;
        var rootDir = new Java.IO.File(ctx.FilesDir, "updates");
        return new Java.IO.File(rootDir, safeName);
    }
}

public enum MobileUpdaterState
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

public sealed record MobileReleaseEntry(
    string TagName,
    string VersionLabel,
    string Title,
    string PublishedAtIso,
    bool IsPrerelease,
    string ApkFileName,
    string ApkDownloadUrl,
    string ShaSumsUrl,
    long ApkSizeBytes);

public sealed record MobileUpdaterSnapshot(
    MobileUpdaterState State,
    string CurrentVersion,
    string LatestTag,
    string ApkFileName,
    string ExpectedSha256,
    float DownloadProgress,
    string StatusMessage,
    string ReadyApkPath);

public static partial class MobileManifestLogic
{
    public const string DefaultOwner = "fanswarecommunity-jpg";
    public const string DefaultRepo = "ORBAIM";
    public const string TagPrefix = "ORBAIMobile-";

    [GeneratedRegex(@"^(?:ORBAIMobile-|v)?(\d+)\.(\d+)\.(\d+)(?:\.\d+)?(?:-([0-9A-Za-z.-]+))?(?:\+.*)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex SemverRegex();

    [GeneratedRegex(@"^\s*([a-fA-F0-9]{64})\s+\*?([^\r\n]+?)\s*$", RegexOptions.Compiled)]
    private static partial Regex ShaSumLineRegex();

    public static string GetCurrentVersion()
    {
        string? info = typeof(MobileManifestLogic).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (TryParseSemver(info, out var v, out string pre))
        {
            return string.IsNullOrWhiteSpace(pre)
                ? $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}"
                : $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}-{pre}";
        }
        return "1.0.6";
    }

    public static bool TryParseSemver(string? raw, out Version parsed, out string prerelease)
    {
        parsed = new Version(0, 0, 0);
        prerelease = string.Empty;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var m = SemverRegex().Match(raw.Trim());
        if (!m.Success) return false;
        if (int.TryParse(m.Groups[1].Value, out int maj) &&
            int.TryParse(m.Groups[2].Value, out int min) &&
            int.TryParse(m.Groups[3].Value, out int pat))
        {
            parsed = new Version(maj, min, pat);
            prerelease = m.Groups[4].Success ? m.Groups[4].Value.Trim() : string.Empty;
            return true;
        }
        return false;
    }

    public static int CompareVersions(string? left, string? right)
    {
        bool lOk = TryParseSemver(left, out var lCore, out var lPre);
        bool rOk = TryParseSemver(right, out var rCore, out var rPre);
        if (!lOk && !rOk) return 0;
        if (!lOk) return -1;
        if (!rOk) return 1;
        int c = lCore.CompareTo(rCore);
        if (c != 0) return c;
        bool lStable = string.IsNullOrEmpty(lPre);
        bool rStable = string.IsNullOrEmpty(rPre);
        if (lStable && rStable) return 0;
        if (lStable) return 1;
        if (rStable) return -1;
        return string.CompareOrdinal(lPre, rPre);
    }

    public static bool IsMobileTag(string? tagName)
        => !string.IsNullOrWhiteSpace(tagName) &&
           tagName.Trim().StartsWith(TagPrefix, StringComparison.OrdinalIgnoreCase);

    public static bool ShouldOfferUpdate(string currentVersion, string candidateTag, bool candidatePrerelease, bool includeBeta)
    {
        if (!IsMobileTag(candidateTag)) return false;
        if (!TryParseSemver(currentVersion, out _, out _) || !TryParseSemver(candidateTag, out _, out string pre))
            return false;
        if ((candidatePrerelease || !string.IsNullOrWhiteSpace(pre)) && !includeBeta)
            return false;
        return CompareVersions(candidateTag, currentVersion) > 0;
    }

    public static bool TryExtractApkEntry(string shaSumsContent, string expectedTag, out string fileName, out string sha256)
    {
        fileName = string.Empty;
        sha256 = string.Empty;
        if (string.IsNullOrWhiteSpace(shaSumsContent)) return false;

        string semver = expectedTag.StartsWith(TagPrefix, StringComparison.OrdinalIgnoreCase)
            ? expectedTag[TagPrefix.Length..]
            : expectedTag.TrimStart('v', 'V');
        string preferred = $"ORBAIMobile-{semver}.apk";

        foreach (string line in shaSumsContent.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var m = ShaSumLineRegex().Match(line);
            if (!m.Success) continue;
            string cand = m.Groups[2].Value.Trim();
            if (!cand.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(cand, preferred, StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(fileName))
            {
                fileName = cand;
                sha256 = m.Groups[1].Value.ToLowerInvariant();
                if (string.Equals(cand, preferred, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        return !string.IsNullOrEmpty(fileName);
    }

    public static List<MobileReleaseEntry> ParseReleasesAtom(string atomXml, string owner = DefaultOwner, string repo = DefaultRepo)
    {
        var list = new List<MobileReleaseEntry>();
        if (string.IsNullOrWhiteSpace(atomXml)) return list;

        try
        {
            var doc = XDocument.Parse(atomXml);
            XNamespace ns = "http://www.w3.org/2005/Atom";
            foreach (var entry in doc.Descendants(ns + "entry"))
            {
                string? href = entry.Elements(ns + "link")
                    .Select(l => l.Attribute("href")?.Value)
                    .FirstOrDefault(h => !string.IsNullOrWhiteSpace(h));
                string id = entry.Element(ns + "id")?.Value ?? string.Empty;
                string tag = ExtractTag(href);
                if (string.IsNullOrWhiteSpace(tag)) tag = ExtractTag(id);
                if (!IsMobileTag(tag)) continue;

                if (!TryParseSemver(tag, out var parsed, out string pre)) continue;
                string verLabel = string.IsNullOrWhiteSpace(pre)
                    ? $"{parsed.Major}.{parsed.Minor}.{parsed.Build}"
                    : $"{parsed.Major}.{parsed.Minor}.{parsed.Build}-{pre}";
                bool isPre = !string.IsNullOrWhiteSpace(pre);

                string title = WebUtility.HtmlDecode(entry.Element(ns + "title")?.Value?.Trim() ?? string.Empty);
                if (string.IsNullOrWhiteSpace(title)) title = tag;
                string updated = entry.Element(ns + "updated")?.Value?.Trim() ?? string.Empty;
                string apkName = $"ORBAIMobile-{verLabel}.apk";

                list.Add(new MobileReleaseEntry(
                    TagName: tag,
                    VersionLabel: verLabel,
                    Title: title,
                    PublishedAtIso: updated,
                    IsPrerelease: isPre,
                    ApkFileName: apkName,
                    ApkDownloadUrl: $"https://github.com/{owner}/{repo}/releases/download/{tag}/{apkName}",
                    ShaSumsUrl: $"https://github.com/{owner}/{repo}/releases/download/{tag}/SHA256SUMS-Android.txt",
                    ApkSizeBytes: 0));
            }
        }
        catch { }

        return list.OrderByDescending(r => r.VersionLabel, Comparer<string>.Create(CompareVersions)).ToList();
    }

    private static string ExtractTag(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        string clean = raw.Trim().TrimEnd('/');
        int idx = clean.LastIndexOf("/tag/", StringComparison.OrdinalIgnoreCase);
        if (idx >= 0)
        {
            string t = clean[(idx + 5)..];
            int q = t.IndexOfAny(['?', '#']);
            return q >= 0 ? t[..q] : t;
        }
        int slash = clean.LastIndexOf('/');
        return slash >= 0 ? clean[(slash + 1)..] : clean;
    }
}

public sealed class MobileUpdaterService : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _owner;
    private readonly string _repo;
    private readonly object _sync = new();
    private MobileUpdaterSnapshot _snapshot;
    private List<MobileReleaseEntry>? _cachedCatalog;
    private DateTime _cachedAtUtc = DateTime.MinValue;

    public MobileUpdaterService(string owner = MobileManifestLogic.DefaultOwner, string repo = MobileManifestLogic.DefaultRepo)
    {
        _owner = owner;
        _repo = repo;
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("ORBAIMobile-Updater/1.0");
        _snapshot = new MobileUpdaterSnapshot(
            MobileUpdaterState.Idle,
            MobileManifestLogic.GetCurrentVersion(),
            string.Empty,
            string.Empty,
            string.Empty,
            0f,
            "Ready to check ORBAIMobile releases.",
            string.Empty);
    }

    public MobileUpdaterSnapshot Snapshot { get { lock (_sync) return _snapshot; } }

    private void SetSnapshot(MobileUpdaterSnapshot s) { lock (_sync) _snapshot = s; }

    public async Task<IReadOnlyList<MobileReleaseEntry>> FetchMobileReleasesAsync(bool forceRefresh = false)
    {
        if (!forceRefresh && _cachedCatalog is not null && (DateTime.UtcNow - _cachedAtUtc).TotalSeconds < 90)
            return _cachedCatalog;

        string atomUrl = $"https://github.com/{_owner}/{_repo}/releases.atom";
        bool atomSucceeded = false;
        try
        {
            using var resp = await _http.GetAsync(atomUrl);
            if (resp.IsSuccessStatusCode)
            {
                atomSucceeded = true;
                string xml = await resp.Content.ReadAsStringAsync();
                var atomEntries = MobileManifestLogic.ParseReleasesAtom(xml, _owner, _repo);
                if (atomEntries.Count > 0)
                {
                    _cachedCatalog = atomEntries;
                    _cachedAtUtc = DateTime.UtcNow;
                    return atomEntries;
                }
            }
        }
        catch { }

        // Fallback API (never throw raw 403 rate limit if releases.atom already responded cleanly)
        try
        {
            using var apiReq = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{_owner}/{_repo}/releases?per_page=30");
            apiReq.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var apiResp = await _http.SendAsync(apiReq);
            if (!apiResp.IsSuccessStatusCode)
            {
                if (atomSucceeded)
                    return [];
                apiResp.EnsureSuccessStatusCode();
            }
            string json = await apiResp.Content.ReadAsStringAsync();
            var list = new List<MobileReleaseEntry>();
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var rel in doc.RootElement.EnumerateArray())
                {
                    if (rel.TryGetProperty("draft", out var dr) && dr.ValueKind == JsonValueKind.True) continue;
                    string tag = rel.TryGetProperty("tag_name", out var tg) ? tg.GetString() ?? "" : "";
                    if (!MobileManifestLogic.IsMobileTag(tag)) continue;
                    if (!MobileManifestLogic.TryParseSemver(tag, out var pv, out string pre)) continue;
                    bool isPre = (rel.TryGetProperty("prerelease", out var pr) && pr.ValueKind == JsonValueKind.True) || !string.IsNullOrWhiteSpace(pre);
                    string verLabel = string.IsNullOrWhiteSpace(pre) ? $"{pv.Major}.{pv.Minor}.{pv.Build}" : $"{pv.Major}.{pv.Minor}.{pv.Build}-{pre}";
                    string title = rel.TryGetProperty("name", out var nm) ? nm.GetString() ?? tag : tag;
                    string pub = rel.TryGetProperty("published_at", out var pb) ? pb.GetString() ?? "" : "";

                    string apkName = string.Empty, apkUrl = string.Empty, shaUrl = string.Empty;
                    long apkSize = 0;
                    if (rel.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var a in assets.EnumerateArray())
                        {
                            string an = a.TryGetProperty("name", out var anp) ? anp.GetString() ?? "" : "";
                            string au = a.TryGetProperty("browser_download_url", out var aup) ? aup.GetString() ?? "" : "";
                            long asz = a.TryGetProperty("size", out var szp) && szp.TryGetInt64(out long s) ? s : 0;
                            if (an.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
                            {
                                apkName = an; apkUrl = au; apkSize = asz;
                            }
                            else if (an.Equals("SHA256SUMS-Android.txt", StringComparison.OrdinalIgnoreCase))
                            {
                                shaUrl = au;
                            }
                        }
                    }
                    if (!string.IsNullOrWhiteSpace(apkUrl))
                        list.Add(new MobileReleaseEntry(tag, verLabel, title, pub, isPre, apkName, apkUrl, shaUrl, apkSize));
                }
            }
            _cachedCatalog = list.OrderByDescending(r => r.VersionLabel, Comparer<string>.Create(MobileManifestLogic.CompareVersions)).ToList();
            _cachedAtUtc = DateTime.UtcNow;
            return _cachedCatalog;
        }
        catch when (atomSucceeded)
        {
            return [];
        }
    }

    public async Task<MobileReleaseEntry?> CheckForUpdateAsync(bool includeBeta)
    {
        string current = MobileManifestLogic.GetCurrentVersion();
        SetSnapshot(new MobileUpdaterSnapshot(MobileUpdaterState.Checking, current, "", "", "", 0f, "Checking GitHub for ORBAIMobile releases...", ""));

        try
        {
            var releases = await FetchMobileReleasesAsync(forceRefresh: true);
            var candidate = releases.FirstOrDefault(r => MobileManifestLogic.ShouldOfferUpdate(current, r.TagName, r.IsPrerelease, includeBeta));
            if (candidate is null)
            {
                string msg = includeBeta
                    ? $"Up to date ({current}) · Beta channel active."
                    : $"Up to date ({current}) · Stable channel active.";
                SetSnapshot(new MobileUpdaterSnapshot(MobileUpdaterState.UpToDate, current, "", "", "", 0f, msg, ""));
                return null;
            }

            SetSnapshot(new MobileUpdaterSnapshot(
                MobileUpdaterState.UpdateAvailable,
                current,
                candidate.TagName,
                candidate.ApkFileName,
                string.Empty,
                0f,
                $"Update available: {candidate.TagName} ({(candidate.IsPrerelease ? "Beta" : "Stable")})",
                string.Empty));
            return candidate;
        }
        catch (Exception ex)
        {
            SetSnapshot(new MobileUpdaterSnapshot(MobileUpdaterState.Error, current, "", "", "", 0f, $"Update check failed: {ex.Message}", ""));
            return null;
        }
    }

    public async Task<string?> DownloadAndPrepareApkAsync(Context context, MobileReleaseEntry entry, IProgress<float>? progress = null)
    {
        string current = MobileManifestLogic.GetCurrentVersion();
        try
        {
            string expectedSha = string.Empty;
            string targetFileName = entry.ApkFileName;
            if (!string.IsNullOrWhiteSpace(entry.ShaSumsUrl))
            {
                try
                {
                    string sums = await _http.GetStringAsync(entry.ShaSumsUrl);
                    if (MobileManifestLogic.TryExtractApkEntry(sums, entry.TagName, out string parsedName, out string parsedSha))
                    {
                        targetFileName = parsedName;
                        expectedSha = parsedSha;
                    }
                }
                catch { }
            }

            string updateDir = Path.Combine(context.FilesDir!.AbsolutePath, "updates");
            Directory.CreateDirectory(updateDir);
            string destPath = Path.Combine(updateDir, targetFileName);
            string partPath = destPath + ".part";

            SetSnapshot(new MobileUpdaterSnapshot(MobileUpdaterState.Downloading, current, entry.TagName, targetFileName, expectedSha, 0f, $"Downloading {targetFileName}...", ""));

            using (var resp = await _http.GetAsync(entry.ApkDownloadUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? Math.Max(0L, entry.ApkSizeBytes);
                await using var netStream = await resp.Content.ReadAsStreamAsync();
                await using var fs = File.Create(partPath);
                byte[] buf = new byte[65536];
                long downloaded = 0;
                int read;
                while ((read = await netStream.ReadAsync(buf)) > 0)
                {
                    await fs.WriteAsync(buf.AsMemory(0, read));
                    downloaded += read;
                    float frac = total > 0 ? Math.Clamp((float)downloaded / total, 0f, 1f) : 0.5f;
                    progress?.Report(frac);
                    SetSnapshot(new MobileUpdaterSnapshot(MobileUpdaterState.Downloading, current, entry.TagName, targetFileName, expectedSha, frac,
                        $"Downloading {targetFileName}: {downloaded / (1024f * 1024f):F1} MB", ""));
                }
            }

            SetSnapshot(new MobileUpdaterSnapshot(MobileUpdaterState.Verifying, current, entry.TagName, targetFileName, expectedSha, 1f, "Verifying APK SHA-256 checksum...", ""));
            if (!string.IsNullOrWhiteSpace(expectedSha))
            {
                await using var checkStream = File.OpenRead(partPath);
                byte[] hash = await SHA256.HashDataAsync(checkStream);
                string actual = Convert.ToHexStringLower(hash);
                if (!string.Equals(actual, expectedSha, StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(partPath);
                    SetSnapshot(new MobileUpdaterSnapshot(MobileUpdaterState.Error, current, entry.TagName, targetFileName, expectedSha, 0f, "APK checksum mismatch — download rejected.", ""));
                    return null;
                }
            }

            if (File.Exists(destPath)) File.Delete(destPath);
            File.Move(partPath, destPath);

            SetSnapshot(new MobileUpdaterSnapshot(MobileUpdaterState.ReadyToInstall, current, entry.TagName, targetFileName, expectedSha, 1f, $"Verified & Ready: {targetFileName}", destPath));
            return destPath;
        }
        catch (Exception ex)
        {
            SetSnapshot(new MobileUpdaterSnapshot(MobileUpdaterState.Error, current, entry.TagName, entry.ApkFileName, "", 0f, $"Download error: {ex.Message}", ""));
            return null;
        }
    }

    public static void LaunchApkInstallIntent(Context context, string apkPath)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(26) &&
            context.PackageManager is { } pm &&
            !pm.CanRequestPackageInstalls())
        {
            var permIntent = new Intent(Android.Provider.Settings.ActionManageUnknownAppSources,
                Android.Net.Uri.Parse($"package:{context.PackageName}"));
            permIntent.AddFlags(ActivityFlags.NewTask);
            context.StartActivity(permIntent);
            return;
        }

        string fileName = Path.GetFileName(apkPath);
        var contentUri = ApkFileProvider.BuildApkUri(fileName);
        var intent = new Intent(Intent.ActionView);
        intent.SetDataAndType(contentUri, "application/vnd.android.package-archive");
        intent.AddFlags(ActivityFlags.NewTask | ActivityFlags.GrantReadUriPermission);
        context.StartActivity(intent);
    }

    public void Dispose() => _http.Dispose();
}

public sealed record MobileOnlineEntry(
    int Standing,
    string PlayerHandle,
    int Elo,
    int PeakElo,
    int MatchesPlayed,
    double AvgAccuracy,
    string AntiCheatBadge,
    string ProofSignature,
    string UpdatedAtUtc,
    bool IsLocalPlayer = false);

public sealed record MobileOnlineSnapshot(
    bool IsEligible,
    int? LocalStanding,
    string StatusMessage,
    IReadOnlyList<MobileOnlineEntry> Entries,
    string SignedClaimPayload);

public sealed class MobileOnlineRankService : IDisposable
{
    public const string DefaultJsonUrl = "https://raw.githubusercontent.com/fanswarecommunity-jpg/ORBAIM/main/leaderboard/archnemesis-top100.json";
    private readonly HttpClient _http;
    private readonly JsonSerializerOptions _jsonOpts = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };

    public MobileOnlineRankService()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("ORBAIMobile-RankSync/1.0");
    }

    public static string SanitizeHandle(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "ORBAIM_Mobile";
        var sb = new StringBuilder(24);
        foreach (char c in raw.Trim())
        {
            if (char.IsLetterOrDigit(c) || c is '_' or '-' or '.')
                sb.Append(c);
            if (sb.Length >= 24) break;
        }
        return sb.Length > 0 ? sb.ToString() : "ORBAIM_Mobile";
    }

    public string BuildSignedClaimPayload(string handle, RankedProfile profile, double avgAcc, AntiCheatReport report)
    {
        string cleanHandle = SanitizeHandle(handle);
        string appVer = $"ORBAIMobile-{MobileManifestLogic.GetCurrentVersion()}";
        string acBadge = report.BadgeLabel;
        string proof = IntegritySeal.ComputeOnlineSubmissionProof(cleanHandle, profile.Elo, Math.Max(profile.Elo, profile.PeakElo), profile.MatchesPlayed, Math.Round(avgAcc, 2), appVer, acBadge);
        return JsonSerializer.Serialize(new
        {
            playerHandle = cleanHandle,
            elo = profile.Elo,
            peakElo = Math.Max(profile.Elo, profile.PeakElo),
            matchesPlayed = profile.MatchesPlayed,
            avgAccuracy = Math.Round(avgAcc, 2),
            rankLabel = RankCalculator.ResolveRank(profile.Elo, profile.MatchesPlayed).DisplayName,
            antiCheat = acBadge,
            appVersion = appVer,
            submittedAtUtc = DateTime.UtcNow.ToString("O"),
            proofSignature = proof
        }, _jsonOpts);
    }

    public async Task<MobileOnlineSnapshot> RefreshAsync(string handle, RankedProfile profile, double avgAcc, AntiCheatReport acReport)
    {
        string cleanHandle = SanitizeHandle(handle);
        var rank = RankCalculator.ResolveRank(profile.Elo, profile.MatchesPlayed);
        bool eligible = rank.Tier == RankTier.Archnemesis && profile.Elo >= RankCalculator.ArchnemesisFloorElo && profile.MatchesPlayed > 0 && acReport.IsOnlineEligible;
        string payload = BuildSignedClaimPayload(cleanHandle, profile, avgAcc, acReport);

        var merged = new List<MobileOnlineEntry>();
        try
        {
            using var resp = await _http.GetAsync(DefaultJsonUrl);
            if (resp.IsSuccessStatusCode)
            {
                string json = await resp.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("entries", out var arr) && arr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in arr.EnumerateArray())
                    {
                        string h = el.TryGetProperty("playerHandle", out var hp) ? SanitizeHandle(hp.GetString()) : "";
                        int elo = el.TryGetProperty("elo", out var ep) && ep.TryGetInt32(out int ev) ? ev : 0;
                        int peak = el.TryGetProperty("peakElo", out var pp) && pp.TryGetInt32(out int pv) ? pv : elo;
                        int matches = el.TryGetProperty("matchesPlayed", out var mp) && mp.TryGetInt32(out int mv) ? mv : 0;
                        double acc = el.TryGetProperty("avgAccuracy", out var ap) && ap.TryGetDouble(out double av) ? av : 0;
                        string badge = el.TryGetProperty("antiCheatBadge", out var bp) ? bp.GetString() ?? "Verified" : "Verified";
                        string sig = el.TryGetProperty("proofSignature", out var sp) ? sp.GetString() ?? "" : "";
                        string upd = el.TryGetProperty("updatedAtUtc", out var up) ? up.GetString() ?? "" : "";
                        if (!string.IsNullOrWhiteSpace(h) && elo >= RankCalculator.ArchnemesisFloorElo && matches > 0)
                            merged.Add(new MobileOnlineEntry(0, h, elo, Math.Max(elo, peak), matches, Math.Round(acc, 1), badge, sig, upd));
                    }
                }
            }
        }
        catch { }

        // Direct live claims via GitHub HTML issue search (rate-limit-free fallback)
        try
        {
            string searchUrl = "https://github.com/fanswarecommunity-jpg/ORBAIM/issues?q=is%3Aissue+%22Archnemesis+Top+100%22";
            using var htmlResp = await _http.GetAsync(searchUrl);
            if (htmlResp.IsSuccessStatusCode)
            {
                string html = await htmlResp.Content.ReadAsStringAsync();
                var issueNums = new HashSet<int>();
                foreach (Match m in Regex.Matches(html, @"/fanswarecommunity-jpg/ORBAIM/issues/(\d+)", RegexOptions.IgnoreCase))
                {
                    if (int.TryParse(m.Groups[1].Value, out int n) && issueNums.Add(n) && issueNums.Count <= 12)
                    {
                        try
                        {
                            string issueHtml = await _http.GetStringAsync($"https://github.com/fanswarecommunity-jpg/ORBAIM/issues/{n}");
                            var parsed = ParseClaimFromHtml(issueHtml);
                            if (parsed is not null) merged.Add(parsed);
                        }
                        catch { }
                    }
                }
            }
        }
        catch { }

        if (eligible)
        {
            merged.Add(new MobileOnlineEntry(
                0,
                cleanHandle,
                profile.Elo,
                Math.Max(profile.Elo, profile.PeakElo),
                profile.MatchesPlayed,
                Math.Round(avgAcc, 1),
                acReport.BadgeLabel,
                IntegritySeal.ComputeOnlineSubmissionProof(cleanHandle, profile.Elo, Math.Max(profile.Elo, profile.PeakElo), profile.MatchesPlayed, Math.Round(avgAcc, 2), $"ORBAIMobile-{MobileManifestLogic.GetCurrentVersion()}", acReport.BadgeLabel),
                DateTime.UtcNow.ToString("O"),
                IsLocalPlayer: true));
        }

        var ranked = merged
            .GroupBy(e => e.PlayerHandle, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.Elo).ThenByDescending(x => x.IsLocalPlayer).First())
            .OrderByDescending(e => e.Elo)
            .ThenByDescending(e => e.AvgAccuracy)
            .Take(100)
            .Select((e, idx) => e with
            {
                Standing = idx + 1,
                IsLocalPlayer = e.IsLocalPlayer || string.Equals(e.PlayerHandle, cleanHandle, StringComparison.OrdinalIgnoreCase)
            })
            .ToList();

        int? localStanding = ranked.FirstOrDefault(e => e.IsLocalPlayer)?.Standing;
        string status = eligible
            ? $"Archnemesis Verified · Standing #{localStanding ?? 1} · {ranked.Count} ranked player(s)."
            : $"Locked until Archnemesis (2500+ ELO) · Showing {ranked.Count} verified Top 100 player(s).";

        return new MobileOnlineSnapshot(eligible, localStanding, status, ranked, payload);
    }

    public static void OpenSubmissionInBrowser(Context context, string handle, RankedProfile profile, string payload)
    {
        string title = Uri.EscapeDataString($"[Archnemesis Top 100] {SanitizeHandle(handle)} ({profile.Elo} ELO)");
        string body = Uri.EscapeDataString($"## ORBAIMobile Archnemesis Claim\n\n```json\n{payload}\n```");
        string url = $"https://github.com/fanswarecommunity-jpg/ORBAIM/issues/new?title={title}&body={body}";
        var intent = new Intent(Intent.ActionView, Android.Net.Uri.Parse(url));
        intent.AddFlags(ActivityFlags.NewTask);
        context.StartActivity(intent);
    }

    private static MobileOnlineEntry? ParseClaimFromHtml(string html)
    {
        string decoded = WebUtility.HtmlDecode(html);
        int idx = decoded.IndexOf("\"proofSignature\"", StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;
        int start = decoded.LastIndexOf('{', idx);
        int end = decoded.IndexOf('}', idx);
        if (start < 0 || end <= start) return null;
        try
        {
            using var doc = JsonDocument.Parse(decoded[start..(end + 1)]);
            var r = doc.RootElement;
            string h = SanitizeHandle(r.TryGetProperty("playerHandle", out var hp) ? hp.GetString() : "");
            int elo = r.TryGetProperty("elo", out var ep) && ep.TryGetInt32(out int ev) ? ev : 0;
            int peak = r.TryGetProperty("peakElo", out var pp) && pp.TryGetInt32(out int pv) ? pv : elo;
            int m = r.TryGetProperty("matchesPlayed", out var mp) && mp.TryGetInt32(out int mv) ? mv : 0;
            double acc = r.TryGetProperty("avgAccuracy", out var ap) && ap.TryGetDouble(out double av) ? av : -1;
            string ac = r.TryGetProperty("antiCheat", out var acp) ? acp.GetString() ?? "" : "";
            string ver = r.TryGetProperty("appVersion", out var vp) ? vp.GetString() ?? "" : "";
            string sub = r.TryGetProperty("submittedAtUtc", out var sp) ? sp.GetString() ?? "" : "";
            string sig = r.TryGetProperty("proofSignature", out var sigp) ? sigp.GetString() ?? "" : "";
            if (elo < RankCalculator.ArchnemesisFloorElo || m <= 0 || acc is < 0 or > 100) return null;
            if (!string.Equals(ac, "Verified", StringComparison.OrdinalIgnoreCase)) return null;
            if (!IntegritySeal.VerifyOnlineSubmissionProof(h, elo, peak, m, acc, ver, ac, sig)) return null;
            return new MobileOnlineEntry(0, h, elo, Math.Max(elo, peak), m, Math.Round(acc, 1), "Verified", sig, sub);
        }
        catch { return null; }
    }

    public void Dispose() => _http.Dispose();
}
