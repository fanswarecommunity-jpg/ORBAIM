using ORBAIM.Core;
using ORBAIM.Scenarios;
using ORBAIM.Storage;
using ORBAIM.Training;
using Xunit;

namespace ORBAIM.Tests;

public sealed class SqliteRepositoryTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _dbPath;

    public SqliteRepositoryTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"orbaim_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _dbPath = Path.Combine(_tempDir, "orbaim_test.db");
    }

    [Fact]
    public void PersistsSessionsAndComputesPersonalBestsAndTopRuns()
    {
        using var repo = new SqliteRepository(_dbPath);

        var run1 = new SessionMetrics
        {
            ScenarioId = nameof(ScenarioKind.Gridshot),
            ScenarioName = "Gridshot",
            Difficulty = "Standard",
            Score = 4200,
            Hits = 42,
            Misses = 3,
            TargetsDestroyed = 42,
            AverageReactionMs = 240,
            HitsPerMinute = 42.0,
            ElapsedSeconds = 60.0
        };

        var run2 = new SessionMetrics
        {
            ScenarioId = nameof(ScenarioKind.Gridshot),
            ScenarioName = "Gridshot",
            Difficulty = "Standard",
            Score = 5150,
            Hits = 50,
            Misses = 1,
            TargetsDestroyed = 50,
            AverageReactionMs = 210,
            HitsPerMinute = 50.0,
            ElapsedSeconds = 60.0
        };

        Assert.True(repo.SaveSession(run1, "Standard"));
        Assert.True(repo.SaveSession(run2, "Standard"));

        var topRuns = repo.GetTopRuns("Gridshot", 10);
        Assert.Equal(2, topRuns.Count);
        Assert.Equal(5150, topRuns[0].Score);

        var bests = repo.GetScenarioBests();
        var pb = Assert.Single(bests);
        Assert.Equal("Gridshot", pb.ScenarioName);
        Assert.Equal(5150, pb.BestScore);
        Assert.Equal(2, pb.TotalRuns);
    }

    [Fact]
    public void SupportsConfigProfileCrudAndSettingsRoundTrip()
    {
        using var repo = new SqliteRepository(_dbPath);

        repo.SaveConfigProfile("Pro Rivals", "roblox-rivals", "^^orig", "[[\"Camera FOV\",103]]", 1);
        Assert.True(repo.ProfileExists("Pro Rivals"));

        var list = repo.GetSavedProfiles();
        var saved = Assert.Single(list);
        Assert.Equal("Pro Rivals", saved.Name);
        Assert.Equal(1, saved.FieldCount);

        Assert.True(repo.RenameConfigProfile(saved.Id, "Main Rivals"));
        Assert.True(repo.DuplicateConfigProfile(saved.Id));
        Assert.Equal(2, repo.GetSavedProfiles().Count);

        repo.DeleteConfigProfile(saved.Id);
        Assert.Single(repo.GetSavedProfiles());

        var customSettings = new UserSettings
        {
            Sensitivity = 1.25,
            Dpi = 1600,
            Fov = 110f,
            FpsLimit = 360,
            VSync = false,
            DisplayMode = "Windowed",
            Resolution = "2560x1440",
            GraphicsQuality = "Medium",
            MasterVolume = 0.4f,
            AccentPreset = "Blue",
            Crosshair = new CrosshairSettings
            {
                DotColor = "#22D3EE",
                BarColor = "#3B82F6",
                BarLength = 10f
            }
        };

        repo.SaveSettings(customSettings);
        var loaded = repo.LoadSettings();
        Assert.Equal(1.25, loaded.Sensitivity);
        Assert.Equal(1600, loaded.Dpi);
        Assert.Equal(110f, loaded.Fov);
        Assert.Equal("Blue", loaded.AccentPreset);
        Assert.Equal("#22D3EE", loaded.Crosshair.DotColor);
        Assert.True(loaded.AutoCheckForUpdates);
    }

    [Fact]
    public void PersistsRankedEloProgressionAndResetsSeasonCleanly()
    {
        using var repo = new SqliteRepository(_dbPath);

        var initial = repo.GetRankedProfile();
        Assert.Equal(0, initial.MatchesPlayed);
        Assert.Equal("No Rank", initial.RankLabel);

        var sniper = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.SniperPractice);
        var metrics = new SessionMetrics
        {
            ScenarioId = sniper.Id,
            ScenarioName = sniper.Name,
            Difficulty = sniper.Difficulty,
            Score = 6400,
            Hits = 44,
            Misses = 4,
            TargetsDestroyed = 28,
            Headshots = 20,
            AverageReactionMs = 225,
            HitsPerMinute = 44.0,
            ElapsedSeconds = 60.0
        };

        var (_, outcome) = repo.SaveSessionWithRank(metrics, sniper);
        Assert.True(outcome.Applied);
        Assert.True(outcome.IsCalibrationMatch);

        var updated = repo.GetRankedProfile();
        Assert.Equal(1, updated.MatchesPlayed);
        Assert.Equal(outcome.EloAfter, updated.Elo);
        Assert.Equal(outcome.EloAfter, updated.PeakElo);
        Assert.Equal(outcome.RankAfter.DisplayName, updated.RankLabel);

        var sessions = repo.GetSessions(limit: 5);
        var logged = Assert.Single(sessions);
        Assert.Equal(outcome.EloAfter, logged.EloAfter);
        Assert.Equal(outcome.RankAfter.DisplayName, logged.RankLabel);

        repo.ResetRankedProfile();
        var reset = repo.GetRankedProfile();
        Assert.Equal(0, reset.Elo);
        Assert.Equal(0, reset.MatchesPlayed);
        Assert.Equal("No Rank", reset.RankLabel);

        // Normal (Unranked) session must preserve Ranked ELO & match count at 0
        var (_, normalOutcome) = repo.SaveSessionWithRank(metrics, sniper, antiCheatReport: null, playMode: SessionPlayMode.Normal);
        Assert.False(normalOutcome.Applied);
        Assert.Equal(0, normalOutcome.EloDelta);
        Assert.Equal(0, repo.GetRankedProfile().MatchesPlayed);
        Assert.Equal("Normal", repo.GetSessions(limit: 5)[0].PlayMode);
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
            // Ignore transient SQLite file lock on Windows test cleanup
        }
    }
}
