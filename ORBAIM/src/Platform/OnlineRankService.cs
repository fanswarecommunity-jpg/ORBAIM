using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ORBAIM.Core;
using ORBAIM.Security;

namespace ORBAIM.Platform;

public enum OnlineSyncState
{
    Idle,
    LockedBelowArchnemesis,
    Fetching,
    Ready,
    Submitting,
    Submitted,
    BlockedByAntiCheat,
    Error
}

public sealed record OnlineArchnemesisEntry(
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

public sealed record OnlineLeaderboardSnapshot(
    OnlineSyncState State,
    bool IsArchnemesisEligible,
    int? LocalOnlineStanding,
    string StatusMessage,
    string LastSyncedUtc,
    IReadOnlyList<OnlineArchnemesisEntry> Entries,
    string SignedClaimPayload);

public static class OnlineLeaderboardLogic
{
    public const string DefaultSnapshotUrl =
        "https://raw.githubusercontent.com/fanswarecommunity-jpg/ORBAIM/main/leaderboard/archnemesis-top100.json";
    public const int MaxTopEntries = 100;

    private sealed class BoardDocument
    {
        public int Season { get; set; } = 1;
        public int MinElo { get; set; } = RankCalculator.ArchnemesisFloorElo;
        public List<BoardEntryDto> Entries { get; set; } = [];
    }

    private sealed class BoardEntryDto
    {
        public string PlayerHandle { get; set; } = string.Empty;
        public int Elo { get; set; }
        public int PeakElo { get; set; }
        public int MatchesPlayed { get; set; }
        public double AvgAccuracy { get; set; }
        public string AntiCheatBadge { get; set; } = "Verified";
        public string ProofSignature { get; set; } = string.Empty;
        public string UpdatedAtUtc { get; set; } = string.Empty;
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static bool IsEligibleForOnlineRank(RankedProfile profile, AntiCheatReport report)
    {
        var rank = RankCalculator.ResolveRank(profile.Elo, profile.MatchesPlayed);
        return rank.Tier == RankTier.Archnemesis &&
               profile.Elo >= RankCalculator.ArchnemesisFloorElo &&
               profile.MatchesPlayed > 0 &&
               report.IsOnlineEligible;
    }

    public static string SanitizeHandle(string? handle)
    {
        if (string.IsNullOrWhiteSpace(handle))
            return "ORBAIM_Player";

        var sb = new StringBuilder(24);
        foreach (char c in handle.Trim())
        {
            if (char.IsLetterOrDigit(c) || c is '_' or '-' or '.')
                sb.Append(c);
            if (sb.Length >= 24)
                break;
        }
        return sb.Length > 0 ? sb.ToString() : "ORBAIM_Player";
    }

    public static IReadOnlyList<OnlineArchnemesisEntry> ParseEntries(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];

        try
        {
            var doc = JsonSerializer.Deserialize<BoardDocument>(json, JsonOpts);
            if (doc?.Entries is null)
                return [];

            return NormalizeAndRank(doc.Entries
                .Where(e => e.Elo >= RankCalculator.ArchnemesisFloorElo &&
                            e.MatchesPlayed > 0 &&
                            e.AvgAccuracy is >= 0 and <= 100.0 &&
                            !string.IsNullOrWhiteSpace(e.PlayerHandle))
                .Select(e => new OnlineArchnemesisEntry(
                    0,
                    SanitizeHandle(e.PlayerHandle),
                    e.Elo,
                    Math.Max(e.Elo, e.PeakElo),
                    e.MatchesPlayed,
                    Math.Round(e.AvgAccuracy, 1),
                    string.IsNullOrWhiteSpace(e.AntiCheatBadge) ? "Verified" : e.AntiCheatBadge,
                    e.ProofSignature ?? string.Empty,
                    e.UpdatedAtUtc ?? string.Empty)));
        }
        catch
        {
            return [];
        }
    }

    public static IReadOnlyList<OnlineArchnemesisEntry> ParseGitHubIssueClaims(string issuesJson)
    {
        if (string.IsNullOrWhiteSpace(issuesJson))
            return [];

        try
        {
            using var doc = JsonDocument.Parse(issuesJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                return [];

            var claims = new List<OnlineArchnemesisEntry>();
            foreach (var issue in doc.RootElement.EnumerateArray())
            {
                if (issue.TryGetProperty("pull_request", out _))
                    continue;

                string title = issue.TryGetProperty("title", out var tProp) ? tProp.GetString() ?? string.Empty : string.Empty;
                if (!title.Contains("Archnemesis Top 100", StringComparison.OrdinalIgnoreCase))
                    continue;

                string body = issue.TryGetProperty("body", out var bProp) ? bProp.GetString() ?? string.Empty : string.Empty;
                string? jsonBlock = ExtractJsonBlock(body);
                if (string.IsNullOrWhiteSpace(jsonBlock))
                    continue;

                try
                {
                    using var claimDoc = JsonDocument.Parse(jsonBlock);
                    var root = claimDoc.RootElement;
                    string handle = root.TryGetProperty("playerHandle", out var hProp) ? hProp.GetString() ?? string.Empty : string.Empty;
                    int elo = root.TryGetProperty("elo", out var eProp) && eProp.TryGetInt32(out int eVal) ? eVal : 0;
                    int peakElo = root.TryGetProperty("peakElo", out var pProp) && pProp.TryGetInt32(out int pVal) ? pVal : elo;
                    int matches = root.TryGetProperty("matchesPlayed", out var mProp) && mProp.TryGetInt32(out int mVal) ? mVal : 0;
                    double acc = root.TryGetProperty("avgAccuracy", out var aProp) && aProp.TryGetDouble(out double aVal) ? aVal : -1;
                    string acBadge = root.TryGetProperty("antiCheat", out var acProp) ? acProp.GetString() ?? string.Empty : string.Empty;
                    string appVer = root.TryGetProperty("appVersion", out var vProp) ? vProp.GetString() ?? string.Empty : string.Empty;
                    string submitted = root.TryGetProperty("submittedAtUtc", out var sProp) ? sProp.GetString() ?? string.Empty : string.Empty;
                    string proof = root.TryGetProperty("proofSignature", out var sigProp) ? sigProp.GetString() ?? string.Empty : string.Empty;

                    string cleanHandle = SanitizeHandle(handle);
                    if (elo < RankCalculator.ArchnemesisFloorElo || matches <= 0 || acc is < 0 or > 100.0)
                        continue;

                    if (!string.Equals(acBadge, "Verified", StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (!IntegritySeal.VerifyOnlineSubmissionProof(cleanHandle, elo, peakElo, matches, acc, appVer, acBadge, proof))
                        continue;

                    claims.Add(new OnlineArchnemesisEntry(
                        0,
                        cleanHandle,
                        elo,
                        Math.Max(elo, peakElo),
                        matches,
                        Math.Round(acc, 1),
                        "Verified",
                        proof,
                        submitted));
                }
                catch
                {
                    // Skip malformed issue claim
                }
            }

            return NormalizeAndRank(DeduplicateByHandle(claims));
        }
        catch
        {
            return [];
        }
    }

    public static IReadOnlyList<string> ParseGitHubIssueUrlsFromSearchHtml(string searchHtml, string owner, string repo)
    {
        if (string.IsNullOrWhiteSpace(searchHtml))
            return [];

        string pattern = $@"/{Regex.Escape(owner)}/{Regex.Escape(repo)}/issues/(\d+)";
        var seen = new HashSet<int>();
        var urls = new List<string>();
        foreach (Match m in Regex.Matches(searchHtml, pattern, RegexOptions.IgnoreCase))
        {
            if (int.TryParse(m.Groups[1].Value, out int issueNum) && seen.Add(issueNum))
            {
                urls.Add($"https://github.com/{owner}/{repo}/issues/{issueNum}");
                if (urls.Count >= 25)
                    break;
            }
        }
        return urls;
    }

    public static OnlineArchnemesisEntry? ParseGitHubIssueClaimFromHtml(string issueHtml)
    {
        if (string.IsNullOrWhiteSpace(issueHtml))
            return null;

        // Try direct script-embedded or plaintext JSON segments, plus syntax-highlighted pre blocks
        foreach (Match m in Regex.Matches(issueHtml, @"<pre[^>]*>([\s\S]*?)</pre>", RegexOptions.IgnoreCase))
        {
            string plain = WebUtility.HtmlDecode(Regex.Replace(m.Groups[1].Value, @"<[^>]+>", string.Empty));
            var entry = TryParseVerifiedClaimJson(plain);
            if (entry is not null)
                return entry;
        }

        // Also check unescaped embedded JSON payloads inside React/Turbo issue payload blocks
        string decodedAll = WebUtility.HtmlDecode(issueHtml);
        int idx = decodedAll.IndexOf("\"proofSignature\"", StringComparison.OrdinalIgnoreCase);
        if (idx >= 0)
        {
            int start = decodedAll.LastIndexOf('{', idx);
            int end = decodedAll.IndexOf('}', idx);
            if (start >= 0 && end > start)
            {
                string candidate = decodedAll[start..(end + 1)];
                var entry = TryParseVerifiedClaimJson(candidate);
                if (entry is not null)
                    return entry;
            }
        }

        return null;
    }

    private static OnlineArchnemesisEntry? TryParseVerifiedClaimJson(string rawText)
    {
        string? jsonBlock = ExtractJsonBlock(rawText);
        if (string.IsNullOrWhiteSpace(jsonBlock))
            return null;

        try
        {
            using var claimDoc = JsonDocument.Parse(jsonBlock);
            var root = claimDoc.RootElement;
            string handle = root.TryGetProperty("playerHandle", out var hProp) ? hProp.GetString() ?? string.Empty : string.Empty;
            int elo = root.TryGetProperty("elo", out var eProp) && eProp.TryGetInt32(out int eVal) ? eVal : 0;
            int peakElo = root.TryGetProperty("peakElo", out var pProp) && pProp.TryGetInt32(out int pVal) ? pVal : elo;
            int matches = root.TryGetProperty("matchesPlayed", out var mProp) && mProp.TryGetInt32(out int mVal) ? mVal : 0;
            double acc = root.TryGetProperty("avgAccuracy", out var aProp) && aProp.TryGetDouble(out double aVal) ? aVal : -1;
            string acBadge = root.TryGetProperty("antiCheat", out var acProp) ? acProp.GetString() ?? string.Empty : string.Empty;
            string appVer = root.TryGetProperty("appVersion", out var vProp) ? vProp.GetString() ?? string.Empty : string.Empty;
            string submitted = root.TryGetProperty("submittedAtUtc", out var sProp) ? sProp.GetString() ?? string.Empty : string.Empty;
            string proof = root.TryGetProperty("proofSignature", out var sigProp) ? sigProp.GetString() ?? string.Empty : string.Empty;

            string cleanHandle = SanitizeHandle(handle);
            if (elo < RankCalculator.ArchnemesisFloorElo || matches <= 0 || acc is < 0 or > 100.0)
                return null;

            if (!string.Equals(acBadge, "Verified", StringComparison.OrdinalIgnoreCase))
                return null;

            if (!IntegritySeal.VerifyOnlineSubmissionProof(cleanHandle, elo, peakElo, matches, acc, appVer, acBadge, proof))
                return null;

            return new OnlineArchnemesisEntry(
                0,
                cleanHandle,
                elo,
                Math.Max(elo, peakElo),
                matches,
                Math.Round(acc, 1),
                "Verified",
                proof,
                submitted);
        }
        catch
        {
            return null;
        }
    }

    public static IReadOnlyList<OnlineArchnemesisEntry> MergeRemoteSources(
        IReadOnlyList<OnlineArchnemesisEntry> snapshotEntries,
        IReadOnlyList<OnlineArchnemesisEntry> claimEntries)
    {
        if (snapshotEntries.Count == 0 && claimEntries.Count == 0)
            return [];

        var combined = new List<OnlineArchnemesisEntry>(snapshotEntries.Count + claimEntries.Count);
        combined.AddRange(snapshotEntries);
        combined.AddRange(claimEntries);
        return NormalizeAndRank(DeduplicateByHandle(combined));
    }

    private static IEnumerable<OnlineArchnemesisEntry> DeduplicateByHandle(IEnumerable<OnlineArchnemesisEntry> entries)
    {
        var bestByHandle = new Dictionary<string, OnlineArchnemesisEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            if (string.IsNullOrWhiteSpace(entry.PlayerHandle))
                continue;

            if (!bestByHandle.TryGetValue(entry.PlayerHandle, out var existing) ||
                entry.Elo > existing.Elo ||
                (entry.Elo == existing.Elo && entry.MatchesPlayed > existing.MatchesPlayed))
            {
                bestByHandle[entry.PlayerHandle] = entry;
            }
        }
        return bestByHandle.Values;
    }

    private static string? ExtractJsonBlock(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return null;

        int startBrace = body.IndexOf('{');
        int endBrace = body.LastIndexOf('}');
        if (startBrace >= 0 && endBrace > startBrace)
            return body[startBrace..(endBrace + 1)];

        return null;
    }

    public static (IReadOnlyList<OnlineArchnemesisEntry> Board, int? LocalStanding) MergeLocalArchnemesisStanding(
        IReadOnlyList<OnlineArchnemesisEntry> remoteEntries,
        string localHandle,
        RankedProfile localProfile,
        double avgAccuracy,
        AntiCheatReport report,
        string appVersion)
    {
        var pool = new List<OnlineArchnemesisEntry>(remoteEntries.Count + 1);
        string cleanHandle = SanitizeHandle(localHandle);

        foreach (var entry in remoteEntries)
        {
            if (!string.Equals(entry.PlayerHandle, cleanHandle, StringComparison.OrdinalIgnoreCase))
                pool.Add(entry with { IsLocalPlayer = false });
        }

        bool eligible = IsEligibleForOnlineRank(localProfile, report);
        if (eligible)
        {
            double roundedAcc = Math.Round(Math.Clamp(avgAccuracy, 0, 100), 1);
            string proof = IntegritySeal.ComputeOnlineSubmissionProof(
                cleanHandle,
                localProfile.Elo,
                Math.Max(localProfile.Elo, localProfile.PeakElo),
                localProfile.MatchesPlayed,
                roundedAcc,
                appVersion,
                report.BadgeLabel);

            pool.Add(new OnlineArchnemesisEntry(
                0,
                cleanHandle,
                localProfile.Elo,
                Math.Max(localProfile.Elo, localProfile.PeakElo),
                localProfile.MatchesPlayed,
                roundedAcc,
                report.BadgeLabel,
                proof,
                DateTime.UtcNow.ToString("O"),
                IsLocalPlayer: true));
        }

        var ranked = NormalizeAndRank(pool);
        var localEntry = ranked.FirstOrDefault(e => e.IsLocalPlayer);
        return (ranked, localEntry?.Standing);
    }

    private static IReadOnlyList<OnlineArchnemesisEntry> NormalizeAndRank(IEnumerable<OnlineArchnemesisEntry> items)
    {
        var sorted = items
            .Where(e => e.Elo >= RankCalculator.ArchnemesisFloorElo)
            .OrderByDescending(e => e.Elo)
            .ThenByDescending(e => e.PeakElo)
            .ThenByDescending(e => e.AvgAccuracy)
            .ThenBy(e => e.UpdatedAtUtc, StringComparer.Ordinal)
            .Take(MaxTopEntries)
            .ToList();

        var result = new List<OnlineArchnemesisEntry>(sorted.Count);
        for (int i = 0; i < sorted.Count; i++)
        {
            result.Add(sorted[i] with { Standing = i + 1 });
        }
        return result;
    }

    public static string BuildSignedClaimPayload(
        string handle,
        RankedProfile profile,
        double avgAccuracy,
        AntiCheatReport report,
        string appVersion)
    {
        string cleanHandle = SanitizeHandle(handle);
        double roundedAcc = Math.Round(Math.Clamp(avgAccuracy, 0, 100), 1);
        string proof = IntegritySeal.ComputeOnlineSubmissionProof(
            cleanHandle,
            profile.Elo,
            Math.Max(profile.Elo, profile.PeakElo),
            profile.MatchesPlayed,
            roundedAcc,
            appVersion,
            report.BadgeLabel);

        var payload = new
        {
            tier = "Archnemesis",
            playerHandle = cleanHandle,
            elo = profile.Elo,
            peakElo = Math.Max(profile.Elo, profile.PeakElo),
            matchesPlayed = profile.MatchesPlayed,
            avgAccuracy = roundedAcc,
            antiCheat = report.BadgeLabel,
            appVersion,
            submittedAtUtc = DateTime.UtcNow.ToString("O"),
            proofSignature = proof
        };
        return JsonSerializer.Serialize(payload, JsonOpts);
    }

    public static string BuildGitHubClaimIssueUrl(string signedJsonPayload, string handle, int elo)
    {
        string title = Uri.EscapeDataString($"[Archnemesis Top 100] {SanitizeHandle(handle)} ({elo} ELO)");
        string body = Uri.EscapeDataString($"```json\n{signedJsonPayload}\n```");
        return $"https://github.com/{UpdateManifestLogic.DefaultOwner}/{UpdateManifestLogic.DefaultRepo}/issues/new?title={title}&body={body}";
    }

    public static bool IsReadOnlySnapshotUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return true;

        string trimmed = url.Trim();
        return trimmed.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
               trimmed.Contains("raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase);
    }
}

public sealed class OnlineRankService : IDisposable
{
    private readonly object _sync = new();
    private readonly HttpClient _http;
    private OnlineLeaderboardSnapshot _snapshot;

    public OnlineRankService()
    {
        _http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(12)
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"ORBAIM-OnlineRank/{UpdateManifestLogic.GetAssemblySemver()}");
        _snapshot = new OnlineLeaderboardSnapshot(
            OnlineSyncState.Idle,
            false,
            null,
            "Online Rank unlocks at Archnemesis (2,500+ ELO, Top 100 - #1) with Anti-Cheat Verified.",
            string.Empty,
            [],
            string.Empty);
    }

    public OnlineLeaderboardSnapshot GetSnapshot()
    {
        lock (_sync)
            return _snapshot;
    }

    private void SetSnapshot(OnlineLeaderboardSnapshot next)
    {
        lock (_sync)
            _snapshot = next;
    }

    public void RefreshBoardAsync(
        RankedProfile profile,
        double avgAccuracy,
        AntiCheatReport report,
        OnlineRankSettings settings)
    {
        bool isArchnemesisRank = RankCalculator.ResolveRank(profile.Elo, profile.MatchesPlayed).Tier == RankTier.Archnemesis;
        bool eligible = OnlineLeaderboardLogic.IsEligibleForOnlineRank(profile, report);

        SetSnapshot(_snapshot with
        {
            State = OnlineSyncState.Fetching,
            IsArchnemesisEligible = eligible,
            StatusMessage = "Fetching Archnemesis Top 100 online standings..."
        });

        Task.Run(async () =>
        {
            try
            {
                bool usingCustomEndpoint = !string.IsNullOrWhiteSpace(settings.LeaderboardEndpointUrl);
                string endpoint = usingCustomEndpoint
                    ? settings.LeaderboardEndpointUrl.Trim()
                    : OnlineLeaderboardLogic.DefaultSnapshotUrl;

                IReadOnlyList<OnlineArchnemesisEntry> snapshotEntries = [];
                IReadOnlyList<OnlineArchnemesisEntry> claimEntries = [];
                bool anyRemoteSucceeded = false;
                string lastError = string.Empty;

                // 1. Fetch curated JSON snapshot (cache-busted so newly pushed standings appear promptly)
                try
                {
                    string sep = endpoint.Contains('?') ? "&" : "?";
                    string bustedUrl = $"{endpoint}{sep}t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                    using var req = new HttpRequestMessage(HttpMethod.Get, bustedUrl);
                    req.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
                    using var resp = await _http.SendAsync(req).ConfigureAwait(false);
                    if (resp.IsSuccessStatusCode)
                    {
                        string json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        snapshotEntries = OnlineLeaderboardLogic.ParseEntries(json);
                        anyRemoteSucceeded = true;
                    }
                    else
                    {
                        lastError = $"Snapshot HTTP {(int)resp.StatusCode}";
                    }
                }
                catch (Exception ex)
                {
                    lastError = ex.Message;
                }

                // 2. When using official GitHub board, also aggregate verified [Archnemesis Top 100] claims from GitHub Issues
                //    Falls back to github.com HTML search if api.github.com hits HTTP 403 rate limit.
                if (!usingCustomEndpoint)
                {
                    bool apiIssuesLoaded = false;
                    try
                    {
                        string issuesUrl = $"https://api.github.com/repos/{UpdateManifestLogic.DefaultOwner}/{UpdateManifestLogic.DefaultRepo}/issues?state=all&per_page=100";
                        using var ireq = new HttpRequestMessage(HttpMethod.Get, issuesUrl);
                        ireq.Headers.Accept.ParseAdd("application/vnd.github+json");
                        using var iresp = await _http.SendAsync(ireq).ConfigureAwait(false);
                        if (iresp.IsSuccessStatusCode)
                        {
                            string issuesJson = await iresp.Content.ReadAsStringAsync().ConfigureAwait(false);
                            claimEntries = OnlineLeaderboardLogic.ParseGitHubIssueClaims(issuesJson);
                            anyRemoteSucceeded = true;
                            apiIssuesLoaded = true;
                        }
                    }
                    catch
                    {
                        // Fall through to rate-limit-free GitHub web fallback
                    }

                    if (!apiIssuesLoaded)
                    {
                        try
                        {
                            string searchUrl = $"https://github.com/{UpdateManifestLogic.DefaultOwner}/{UpdateManifestLogic.DefaultRepo}/issues?q=is%3Aissue+Archnemesis";
                            string searchHtml = await _http.GetStringAsync(searchUrl).ConfigureAwait(false);
                            var issueUrls = OnlineLeaderboardLogic.ParseGitHubIssueUrlsFromSearchHtml(
                                searchHtml,
                                UpdateManifestLogic.DefaultOwner,
                                UpdateManifestLogic.DefaultRepo);

                            var htmlClaims = new List<OnlineArchnemesisEntry>();
                            foreach (string iUrl in issueUrls)
                            {
                                try
                                {
                                    string issueHtml = await _http.GetStringAsync(iUrl).ConfigureAwait(false);
                                    var parsedEntry = OnlineLeaderboardLogic.ParseGitHubIssueClaimFromHtml(issueHtml);
                                    if (parsedEntry is not null)
                                        htmlClaims.Add(parsedEntry);
                                }
                                catch
                                {
                                    // Skip unreachable individual issue page
                                }
                            }

                            claimEntries = OnlineLeaderboardLogic.MergeRemoteSources([], htmlClaims);
                            anyRemoteSucceeded = true;
                        }
                        catch (Exception ex)
                        {
                            if (string.IsNullOrWhiteSpace(lastError))
                                lastError = ex.Message;
                        }
                    }
                }

                var remoteEntries = OnlineLeaderboardLogic.MergeRemoteSources(snapshotEntries, claimEntries);
                string appVer = UpdateManifestLogic.GetAssemblySemver();
                var (merged, standing) = OnlineLeaderboardLogic.MergeLocalArchnemesisStanding(
                    remoteEntries,
                    settings.PlayerHandle,
                    profile,
                    avgAccuracy,
                    report,
                    appVer);

                string claim = eligible
                    ? OnlineLeaderboardLogic.BuildSignedClaimPayload(settings.PlayerHandle, profile, avgAccuracy, report, appVer)
                    : string.Empty;

                OnlineSyncState state;
                string message;
                if (isArchnemesisRank && !report.IsOnlineEligible)
                {
                    state = OnlineSyncState.BlockedByAntiCheat;
                    message = $"Online submission blocked by ORBAIM Anti-Cheat: {report.Summary}";
                }
                else if (!anyRemoteSucceeded && merged.Count == 0)
                {
                    state = OnlineSyncState.Error;
                    message = $"Online board unreachable ({(string.IsNullOrWhiteSpace(lastError) ? "network error" : lastError)}).";
                }
                else if (!isArchnemesisRank)
                {
                    state = OnlineSyncState.LockedBelowArchnemesis;
                    message = merged.Count > 0
                        ? $"Online board synced ({merged.Count} Archnemesis listed). Reach 2,500 ELO to enter Top 100 - #1."
                        : "Online board connected (0 verified Archnemesis entries published yet). Reach 2,500 ELO to qualify.";
                }
                else
                {
                    state = OnlineSyncState.Ready;
                    message = standing.HasValue
                        ? $"Archnemesis #{standing.Value} Online Standing synced · {profile.Elo:N0} ELO"
                        : $"Archnemesis standing synced ({profile.Elo:N0} ELO · outside Top 100 threshold).";
                }

                SetSnapshot(new OnlineLeaderboardSnapshot(
                    state,
                    eligible,
                    standing,
                    message,
                    anyRemoteSucceeded ? DateTime.UtcNow.ToString("O") : _snapshot.LastSyncedUtc,
                    merged,
                    claim));
            }
            catch (Exception ex)
            {
                string appVer = UpdateManifestLogic.GetAssemblySemver();
                var (localBoard, localStanding) = OnlineLeaderboardLogic.MergeLocalArchnemesisStanding(
                    [],
                    settings.PlayerHandle,
                    profile,
                    avgAccuracy,
                    report,
                    appVer);
                string claim = eligible
                    ? OnlineLeaderboardLogic.BuildSignedClaimPayload(settings.PlayerHandle, profile, avgAccuracy, report, appVer)
                    : string.Empty;

                SetSnapshot(new OnlineLeaderboardSnapshot(
                    isArchnemesisRank && !report.IsOnlineEligible ? OnlineSyncState.BlockedByAntiCheat : OnlineSyncState.Error,
                    eligible,
                    localStanding,
                    $"Online board unreachable ({ex.Message}). {(eligible ? $"Local Archnemesis #{localStanding ?? 100} ready." : "Archnemesis (2,500+ ELO) required.")}",
                    _snapshot.LastSyncedUtc,
                    localBoard,
                    claim));
            }
        });
    }

    public void SubmitStandingAsync(
        RankedProfile profile,
        double avgAccuracy,
        AntiCheatReport report,
        OnlineRankSettings settings)
    {
        if (!OnlineLeaderboardLogic.IsEligibleForOnlineRank(profile, report))
        {
            SetSnapshot(_snapshot with
            {
                State = report.IsOnlineEligible ? OnlineSyncState.LockedBelowArchnemesis : OnlineSyncState.BlockedByAntiCheat,
                IsArchnemesisEligible = false,
                StatusMessage = report.IsOnlineEligible
                    ? "Online Rank is exclusively for verified Archnemesis (2,500+ ELO) players."
                    : $"Submission blocked by Anti-Cheat: {report.Summary}"
            });
            return;
        }

        string appVer = UpdateManifestLogic.GetAssemblySemver();
        string claimJson = OnlineLeaderboardLogic.BuildSignedClaimPayload(settings.PlayerHandle, profile, avgAccuracy, report, appVer);

        if (!string.IsNullOrWhiteSpace(settings.LeaderboardEndpointUrl) &&
            !OnlineLeaderboardLogic.IsReadOnlySnapshotUrl(settings.LeaderboardEndpointUrl) &&
            Uri.TryCreate(settings.LeaderboardEndpointUrl.Trim(), UriKind.Absolute, out var customUri) &&
            customUri.Scheme == Uri.UriSchemeHttps)
        {
            SetSnapshot(_snapshot with
            {
                State = OnlineSyncState.Submitting,
                SignedClaimPayload = claimJson,
                StatusMessage = "Uploading signed Archnemesis Top 100 standing..."
            });

            Task.Run(async () =>
            {
                try
                {
                    using var content = new StringContent(claimJson, Encoding.UTF8, "application/json");
                    using var resp = await _http.PostAsync(customUri, content).ConfigureAwait(false);
                    resp.EnsureSuccessStatusCode();
                    RefreshBoardAsync(profile, avgAccuracy, report, settings);
                }
                catch (Exception ex)
                {
                    SetSnapshot(_snapshot with
                    {
                        State = OnlineSyncState.Error,
                        SignedClaimPayload = claimJson,
                        StatusMessage = $"Endpoint submit failed: {ex.Message}"
                    });
                }
            });
            return;
        }

        // Open verified GitHub issue claim on the official ORBAIM repository (automatically indexed on live sync)
        if (OperatingSystem.IsWindows())
        {
            string url = OnlineLeaderboardLogic.BuildGitHubClaimIssueUrl(claimJson, settings.PlayerHandle, profile.Elo);
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }

        SetSnapshot(_snapshot with
        {
            State = OnlineSyncState.Submitted,
            IsArchnemesisEligible = true,
            SignedClaimPayload = claimJson,
            StatusMessage = "Verified Archnemesis claim opened in browser. Submit the GitHub issue to publish live."
        });
    }

    public void Dispose() => _http.Dispose();
}
