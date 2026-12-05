using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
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
            string proof = IntegritySeal.ComputeOnlineSubmissionProof(
                cleanHandle,
                localProfile.Elo,
                Math.Max(localProfile.Elo, localProfile.PeakElo),
                localProfile.MatchesPlayed,
                avgAccuracy,
                appVersion,
                report.BadgeLabel);

            pool.Add(new OnlineArchnemesisEntry(
                0,
                cleanHandle,
                localProfile.Elo,
                Math.Max(localProfile.Elo, localProfile.PeakElo),
                localProfile.MatchesPlayed,
                Math.Round(Math.Clamp(avgAccuracy, 0, 100), 1),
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
        string proof = IntegritySeal.ComputeOnlineSubmissionProof(
            cleanHandle,
            profile.Elo,
            Math.Max(profile.Elo, profile.PeakElo),
            profile.MatchesPlayed,
            avgAccuracy,
            appVersion,
            report.BadgeLabel);

        var payload = new
        {
            tier = "Archnemesis",
            playerHandle = cleanHandle,
            elo = profile.Elo,
            peakElo = Math.Max(profile.Elo, profile.PeakElo),
            matchesPlayed = profile.MatchesPlayed,
            avgAccuracy = Math.Round(avgAccuracy, 1),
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
                string endpoint = !string.IsNullOrWhiteSpace(settings.LeaderboardEndpointUrl)
                    ? settings.LeaderboardEndpointUrl.Trim()
                    : OnlineLeaderboardLogic.DefaultSnapshotUrl;

                string json = await _http.GetStringAsync(endpoint).ConfigureAwait(false);
                var remoteEntries = OnlineLeaderboardLogic.ParseEntries(json);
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
                else if (!isArchnemesisRank)
                {
                    state = OnlineSyncState.LockedBelowArchnemesis;
                    message = $"Reach 2,500 ELO (Archnemesis) to compete on the Online Top 100 - #1 ladder ({merged.Count} listed).";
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
                    DateTime.UtcNow.ToString("O"),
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

        // Open verified GitHub issue claim on the official ORBAIM repository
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
            StatusMessage = "Verified Archnemesis proof generated. Submit opened in browser."
        });
    }

    public void Dispose() => _http.Dispose();
}
