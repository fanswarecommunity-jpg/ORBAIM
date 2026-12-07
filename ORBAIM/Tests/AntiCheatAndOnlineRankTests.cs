using ORBAIM.Core;
using ORBAIM.Input;
using ORBAIM.Platform;
using ORBAIM.Scenarios;
using ORBAIM.Security;
using ORBAIM.Storage;
using ORBAIM.Training;
using Xunit;

namespace ORBAIM.Tests;

public sealed class AntiCheatAndOnlineRankTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _dbPath;

    public AntiCheatAndOnlineRankTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"ORBAIM-Tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _dbPath = Path.Combine(_tempDir, "orbaim_test.db");
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Non-fatal test cleanup
        }
    }

    [Fact]
    public void AntiCheatMonitor_PassesCleanHumanHardwareRun()
    {
        var scenario = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.Gridshot);
        var metrics = new SessionMetrics
        {
            ScenarioId = scenario.Id,
            ScenarioName = scenario.Name,
            Difficulty = scenario.Difficulty,
            Score = 6400,
            Hits = 68,
            Misses = 6,
            AverageReactionMs = 228,
            HitsPerMinute = 68,
            ElapsedSeconds = 60.0
        };
        var hwInput = new RawInputManager.InputAuthenticitySnapshot(
            HardwareMoveEvents: 1450,
            InjectedMoveEvents: 0,
            HardwareLeftClicks: 74,
            InjectedLeftClicks: 0);

        double[] intervals = Enumerable.Range(0, 30).Select(i => 320.0 + (i % 5) * 28.0).ToArray();
        double[] reactions = Enumerable.Range(0, 20).Select(i => 195.0 + (i % 6) * 18.0).ToArray();

        var report = AntiCheatMonitor.EvaluateTelemetry(
            metrics,
            scenario,
            hwInput,
            clockDriftRatio: 0.015,
            shotIntervalsMs: intervals,
            reactionTimesMs: reactions,
            integrityValid: true);

        Assert.Equal(AntiCheatVerdict.Clean, report.Verdict);
        Assert.True(report.IsRankedEligible);
        Assert.True(report.IsOnlineEligible);
        Assert.Empty(report.Flags);
    }

    [Fact]
    public void AntiCheatMonitor_FlagsSyntheticClicksInjectionDriftAutoclickerInhumanReactionAndTools()
    {
        var scenario = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.Gridshot);
        var metrics = new SessionMetrics
        {
            ScenarioId = scenario.Id,
            ScenarioName = scenario.Name,
            Difficulty = scenario.Difficulty,
            Score = 5000,
            Hits = 50,
            Misses = 0,
            ElapsedSeconds = 60.0
        };

        var injectedClicks = AntiCheatMonitor.EvaluateTelemetry(
            metrics,
            scenario,
            new RawInputManager.InputAuthenticitySnapshot(500, 0, 20, 25),
            clockDriftRatio: 0.01,
            shotIntervalsMs: [300, 320, 310],
            reactionTimesMs: [210, 220, 200],
            integrityValid: true);
        Assert.Equal(AntiCheatVerdict.Flagged, injectedClicks.Verdict);
        Assert.False(injectedClicks.IsRankedEligible);
        Assert.False(injectedClicks.IsOnlineEligible);

        var injectedMoves = AntiCheatMonitor.EvaluateTelemetry(
            metrics,
            scenario,
            new RawInputManager.InputAuthenticitySnapshot(40, 120, 50, 0),
            clockDriftRatio: 0.01,
            shotIntervalsMs: [300, 320, 310],
            reactionTimesMs: [210, 220, 200],
            integrityValid: true);
        Assert.Equal(AntiCheatVerdict.Flagged, injectedMoves.Verdict);

        var speedhack = AntiCheatMonitor.EvaluateTelemetry(
            metrics,
            scenario,
            new RawInputManager.InputAuthenticitySnapshot(500, 0, 50, 0),
            clockDriftRatio: 0.30,
            shotIntervalsMs: [300, 320, 310],
            reactionTimesMs: [210, 220, 200],
            integrityValid: true);
        Assert.Equal(AntiCheatVerdict.Flagged, speedhack.Verdict);

        var autoclicker = AntiCheatMonitor.EvaluateTelemetry(
            metrics,
            scenario,
            new RawInputManager.InputAuthenticitySnapshot(500, 0, 50, 0),
            clockDriftRatio: 0.01,
            shotIntervalsMs: Enumerable.Repeat(24.0, 20).ToArray(),
            reactionTimesMs: [210, 220, 200],
            integrityValid: true);
        Assert.Equal(AntiCheatVerdict.Flagged, autoclicker.Verdict);

        var triggerbot = AntiCheatMonitor.EvaluateTelemetry(
            metrics,
            scenario,
            new RawInputManager.InputAuthenticitySnapshot(500, 0, 50, 0),
            clockDriftRatio: 0.01,
            shotIntervalsMs: [300, 320, 310],
            reactionTimesMs: Enumerable.Repeat(35.0, 12).ToArray(),
            integrityValid: true);
        Assert.Equal(AntiCheatVerdict.Flagged, triggerbot.Verdict);

        var prohibitedTool = AntiCheatMonitor.EvaluateTelemetry(
            metrics,
            scenario,
            new RawInputManager.InputAuthenticitySnapshot(500, 0, 50, 0),
            clockDriftRatio: 0.01,
            shotIntervalsMs: [300, 320, 310],
            reactionTimesMs: [210, 220, 200],
            integrityValid: true,
            detectedToolName: "cheatengine-x86_64");
        Assert.Equal(AntiCheatVerdict.Flagged, prohibitedTool.Verdict);
    }

    [Fact]
    public void AntiCheatMonitor_AllowsNormalHardwareWithMinorDriverEventsAndPausedTime()
    {
        var scenario = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.Gridshot);
        var metrics = new SessionMetrics
        {
            ScenarioId = scenario.Id,
            ScenarioName = scenario.Name,
            Difficulty = scenario.Difficulty,
            Score = 5400,
            Hits = 52,
            Misses = 4,
            ElapsedSeconds = 60.0
        };

        var driverNoiseReport = AntiCheatMonitor.EvaluateTelemetry(
            metrics,
            scenario,
            new RawInputManager.InputAuthenticitySnapshot(
                HardwareMoveEvents: 500,
                InjectedMoveEvents: 12,
                HardwareLeftClicks: 50,
                InjectedLeftClicks: 3),
            clockDriftRatio: 0.06,
            shotIntervalsMs: [260, 290, 315, 280],
            reactionTimesMs: [205, 225, 212],
            integrityValid: true);

        Assert.Equal(AntiCheatVerdict.Clean, driverNoiseReport.Verdict);
        Assert.Equal("Verified", driverNoiseReport.BadgeLabel);
        Assert.True(driverNoiseReport.IsRankedEligible);
        Assert.True(driverNoiseReport.IsOnlineEligible);

        var monitor = new AntiCheatMonitor();
        monitor.BeginSession();
        monitor.RecordFrame(1.0);
        monitor.SetPaused(true);
        Thread.Sleep(60);
        monitor.SetPaused(false);
        monitor.RecordFrame(1.0);
        var pausedReport = monitor.EvaluateSession(
            new SessionMetrics
            {
                ScenarioId = scenario.Id,
                ScenarioName = scenario.Name,
                Difficulty = scenario.Difficulty,
                Score = 5400,
                Hits = 52,
                Misses = 4,
                ElapsedSeconds = 2.0
            },
            scenario,
            new RawInputManager.InputAuthenticitySnapshot(300, 0, 20, 0),
            integrityValid: true,
            preScannedTool: string.Empty);

        Assert.Equal(AntiCheatVerdict.Clean, pausedReport.Verdict);
        Assert.DoesNotContain("autohotkey", AntiCheatMonitor.ProhibitedProcessSignatures);
    }

    [Fact]
    public void IntegritySeal_DetectsTamperedRankedProfile()
    {
        string seal = IntegritySeal.ComputeRankedProfileSeal(2620, 2650, 48, "Archnemesis #88");
        Assert.True(IntegritySeal.VerifyRankedProfileSeal(2620, 2650, 48, "Archnemesis #88", seal));
        Assert.False(IntegritySeal.VerifyRankedProfileSeal(3500, 3500, 48, "Archnemesis #1", seal));
        Assert.False(IntegritySeal.VerifyRankedProfileSeal(2620, 2650, 48, "Archnemesis #88", "deadbeef"));
    }

    [Fact]
    public void SqliteRepository_BlocksEloOnFlaggedRunAndPersistsMapAndWeaponSettings()
    {
        using var repo = new SqliteRepository(_dbPath);

        var saved = new UserSettings
        {
            IncludeBetaUpdates = true,
            SelectedMapId = "CyberRange",
            Weapon = new WeaponViewmodelSettings
            {
                ShowWeapon = true,
                WeaponKind = TrainingWeaponKind.Sniper,
                AutoMatchScenario = false,
                LeftHanded = true
            },
            Movement = new MovementSettings
            {
                MoveForwardKey = "Up",
                MoveBackwardKey = "Down",
                MoveLeftKey = "Left",
                MoveRightKey = "Right",
                SlideKey = "C",
                JumpKey = "Space",
                MoveSpeed = 8.8f,
                SlideBoostSpeed = 16.5f
            },
            OnlineRank = new OnlineRankSettings
            {
                PlayerHandle = "ValkyrieAim",
                AutoSyncArchnemesis = false
            }
        };
        repo.SaveSettings(saved);
        var loaded = repo.LoadSettings();

        Assert.True(loaded.IncludeBetaUpdates);
        Assert.Equal("CyberRange", loaded.SelectedMapId);
        Assert.True(loaded.Weapon.ShowWeapon);
        Assert.Equal(TrainingWeaponKind.Sniper, loaded.Weapon.WeaponKind);
        Assert.False(loaded.Weapon.AutoMatchScenario);
        Assert.True(loaded.Weapon.LeftHanded);
        Assert.Equal("Up", loaded.Movement.MoveForwardKey);
        Assert.Equal("C", loaded.Movement.SlideKey);
        Assert.Equal(8.8f, loaded.Movement.MoveSpeed);
        Assert.Equal(16.5f, loaded.Movement.SlideBoostSpeed);
        Assert.Equal("ValkyrieAim", loaded.OnlineRank.PlayerHandle);
        Assert.False(loaded.OnlineRank.AutoSyncArchnemesis);

        var gridshot = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.Gridshot);
        var metrics = new SessionMetrics
        {
            ScenarioId = gridshot.Id,
            ScenarioName = gridshot.Name,
            Difficulty = gridshot.Difficulty,
            Score = 9000,
            Hits = 95,
            Misses = 2,
            AverageReactionMs = 190,
            HitsPerMinute = 95,
            ElapsedSeconds = 60.0
        };

        var flaggedReport = AntiCheatMonitor.EvaluateTelemetry(
            metrics,
            gridshot,
            new RawInputManager.InputAuthenticitySnapshot(500, 0, 20, 20),
            clockDriftRatio: 0.0,
            shotIntervalsMs: [],
            reactionTimesMs: [],
            integrityValid: true);

        var (_, outcome) = repo.SaveSessionWithRank(metrics, gridshot, flaggedReport);
        Assert.False(outcome.Applied);
        Assert.Equal(0, outcome.EloDelta);
        Assert.Equal(0, repo.GetRankedProfile().MatchesPlayed);
        Assert.Equal("Flagged", repo.GetSessions(limit: 5)[0].AntiCheatStatus);
    }

    [Fact]
    public void OnlineLeaderboardLogic_AllowsOnlyVerifiedArchnemesisAndSortsTop100To1()
    {
        var clean = AntiCheatMonitor.CreateCleanBaseline(integrityValid: true);
        var flagged = AntiCheatMonitor.CreateCleanBaseline(integrityValid: false);

        var nemesisProfile = new RankedProfile { Elo = 2499, PeakElo = 2499, MatchesPlayed = 40, RankLabel = "Nemesis" };
        var archProfile = new RankedProfile { Elo = 2850, PeakElo = 2900, MatchesPlayed = 60, RankLabel = "Archnemesis #65" };

        Assert.False(OnlineLeaderboardLogic.IsEligibleForOnlineRank(nemesisProfile, clean));
        Assert.False(OnlineLeaderboardLogic.IsEligibleForOnlineRank(archProfile, flagged));
        Assert.True(OnlineLeaderboardLogic.IsEligibleForOnlineRank(archProfile, clean));

        var remote = Enumerable.Range(1, 105)
            .Select(i => new OnlineArchnemesisEntry(
                0,
                $"Player_{i:D3}",
                2500 + i * 5,
                2500 + i * 5,
                30,
                92.0,
                "Verified",
                "sig",
                $"2026-12-01T00:00:{i % 60:D2}Z"))
            .ToList();

        var (board, standing) = OnlineLeaderboardLogic.MergeLocalArchnemesisStanding(
            remote,
            "LocalChampion",
            new RankedProfile { Elo = 4000, PeakElo = 4000, MatchesPlayed = 99, RankLabel = "Archnemesis #1" },
            avgAccuracy: 97.5,
            report: clean,
            appVersion: "1.0.5");

        Assert.Equal(100, board.Count);
        Assert.Equal(1, standing);
        Assert.Equal(1, board[0].Standing);
        Assert.Equal("LocalChampion", board[0].PlayerHandle);
        Assert.True(board[0].IsLocalPlayer);
        Assert.Equal(100, board[^1].Standing);
    }

    [Fact]
    public void OnlineLeaderboardLogic_ParsesAndVerifiesGitHubIssueClaims()
    {
        var clean = AntiCheatMonitor.CreateCleanBaseline(integrityValid: true);
        var validProfile = new RankedProfile
        {
            Elo = 2940,
            PeakElo = 3010,
            MatchesPlayed = 55,
            RankLabel = "Archnemesis #56"
        };

        string validClaimJson = OnlineLeaderboardLogic.BuildSignedClaimPayload(
            "ValidAce",
            validProfile,
            avgAccuracy: 94.37,
            clean,
            appVersion: "1.0.5");

        string tamperedClaimJson = validClaimJson.Replace("\"elo\": 2940", "\"elo\": 4999");

        string issuesApiPayload = System.Text.Json.JsonSerializer.Serialize(new object[]
        {
            new
            {
                title = "[Archnemesis Top 100] ValidAce (2940 ELO)",
                body = $"```json\n{validClaimJson}\n```"
            },
            new
            {
                title = "[Archnemesis Top 100] CheaterTampered (4999 ELO)",
                body = $"```json\n{tamperedClaimJson}\n```"
            }
        });

        var parsed = OnlineLeaderboardLogic.ParseGitHubIssueClaims(issuesApiPayload);
        Assert.Single(parsed);
        Assert.Equal("ValidAce", parsed[0].PlayerHandle);
        Assert.Equal(2940, parsed[0].Elo);
        Assert.Equal(1, parsed[0].Standing);

        Assert.True(OnlineLeaderboardLogic.IsReadOnlySnapshotUrl(OnlineLeaderboardLogic.DefaultSnapshotUrl));
        Assert.False(OnlineLeaderboardLogic.IsReadOnlySnapshotUrl("https://api.example.com/leaderboard/submit"));
    }

    [Fact]
    public void ArenaMapCatalog_ResolvesExplicitAndAutoMaps()
    {
        Assert.Equal(9, ArenaMapCatalog.All.Count);
        var gridshot = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.Gridshot);
        var flicking = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.Flicking);
        var sniper = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.SniperPractice);
        var combat = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.TacticalSlideCombat);
        var dummy = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.DummyPractice);
        var tracking = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.Tracking);
        var micro = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.Microshot);

        Assert.Equal(ArenaMapId.ObsidianGrid, ArenaMapCatalog.ResolveForScenario(gridshot, "Auto").Id);
        Assert.Equal(ArenaMapId.HeliosOverpass, ArenaMapCatalog.ResolveForScenario(flicking, "Auto").Id);
        Assert.Equal(ArenaMapId.CobaltBunker, ArenaMapCatalog.ResolveForScenario(sniper, "Auto").Id);
        Assert.Equal(ArenaMapId.NocturneTokyo, ArenaMapCatalog.ResolveForScenario(combat, "Auto").Id);
        Assert.Equal(ArenaMapId.CrimsonFoundry, ArenaMapCatalog.ResolveForScenario(dummy, "Auto").Id);
        Assert.Equal(ArenaMapId.VerdantAtrium, ArenaMapCatalog.ResolveForScenario(tracking, "Auto").Id);
        Assert.Equal(ArenaMapId.ArcticObservatory, ArenaMapCatalog.ResolveForScenario(micro, "Auto").Id);
        Assert.Equal(ArenaMapId.MonolithCourtyard, ArenaMapCatalog.ResolveForScenario(gridshot, "MonolithCourtyard").Id);
    }

    [Fact]
    public void WeaponCatalog_ResolvesAutoMatchAndManualWeapons()
    {
        var autoSettings = new WeaponViewmodelSettings { ShowWeapon = true, AutoMatchScenario = true, WeaponKind = TrainingWeaponKind.AssaultRifle };
        var manualSettings = new WeaponViewmodelSettings { ShowWeapon = true, AutoMatchScenario = false, WeaponKind = TrainingWeaponKind.Sniper };
        var hiddenSettings = new WeaponViewmodelSettings { ShowWeapon = false, AutoMatchScenario = true, WeaponKind = TrainingWeaponKind.Pistol };

        var gridshot = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.Gridshot);
        var sniper = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.SniperPractice);
        var speed = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.SpeedTraining);
        var reactive = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.ReactiveTracking);
        var combat = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.TacticalSlideCombat);

        Assert.Equal(TrainingWeaponKind.Pistol, WeaponCatalog.ResolveForScenario(gridshot, autoSettings));
        Assert.Equal(TrainingWeaponKind.Sniper, WeaponCatalog.ResolveForScenario(sniper, autoSettings));
        Assert.Equal(TrainingWeaponKind.Shotgun, WeaponCatalog.ResolveForScenario(speed, autoSettings));
        Assert.Equal(TrainingWeaponKind.Smg, WeaponCatalog.ResolveForScenario(reactive, autoSettings));
        Assert.Equal(TrainingWeaponKind.AssaultRifle, WeaponCatalog.ResolveForScenario(combat, autoSettings));

        Assert.Equal(TrainingWeaponKind.Sniper, WeaponCatalog.ResolveForScenario(gridshot, manualSettings));
        Assert.Equal(TrainingWeaponKind.None, WeaponCatalog.ResolveForScenario(combat, hiddenSettings));
    }

    [Fact]
    public void OnlineLeaderboardLogic_ParsesGitHubIssueHtmlFallbackWhenRateLimited()
    {
        const string searchHtml = """
            <div>
              <a href="/fanswarecommunity-jpg/ORBAIM/issues/42">[Archnemesis Top 100] ApexRunner</a>
              <a href="/fanswarecommunity-jpg/ORBAIM/issues/42#issue-comment">Duplicate link</a>
              <a href="/fanswarecommunity-jpg/ORBAIM/issues/57">[Archnemesis Top 100] Zenith</a>
            </div>
            """;

        var urls = OnlineLeaderboardLogic.ParseGitHubIssueUrlsFromSearchHtml(searchHtml, "fanswarecommunity-jpg", "ORBAIM");
        Assert.Equal(2, urls.Count);
        Assert.Equal("https://github.com/fanswarecommunity-jpg/ORBAIM/issues/42", urls[0]);
        Assert.Equal("https://github.com/fanswarecommunity-jpg/ORBAIM/issues/57", urls[1]);

        var clean = AntiCheatMonitor.CreateCleanBaseline(integrityValid: true);
        var profile = new RankedProfile { Elo = 2780, PeakElo = 2810, MatchesPlayed = 44, RankLabel = "Archnemesis #72" };
        string claimJson = OnlineLeaderboardLogic.BuildSignedClaimPayload("ApexRunner", profile, 93.4, clean, "1.0.5-beta");
        string issueHtml = $"<html><body><pre class=\"notranslate\"><code>{System.Net.WebUtility.HtmlEncode(claimJson)}</code></pre></body></html>";

        var parsed = OnlineLeaderboardLogic.ParseGitHubIssueClaimFromHtml(issueHtml);
        Assert.NotNull(parsed);
        Assert.Equal("ApexRunner", parsed!.PlayerHandle);
        Assert.Equal(2780, parsed.Elo);
        Assert.Equal("Verified", parsed.AntiCheatBadge);
    }
}
