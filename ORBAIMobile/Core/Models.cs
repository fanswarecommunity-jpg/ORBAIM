using System.Globalization;
using System.Numerics;

namespace ORBAIMobile.Core;

public enum NavSection
{
    Home,
    Play,
    Training,
    Ranked,
    CrosshairOverlay,
    ConfigLab,
    Statistics,
    Leaderboards,
    Settings
}

public enum TrainingWeaponKind
{
    None = 0,
    AssaultRifle = 1,
    Sniper = 2,
    Pistol = 3,
    Smg = 4,
    Shotgun = 5
}

public enum SessionPlayMode
{
    Ranked = 0,
    Normal = 1
}

public sealed record CrosshairSettings
{
    public bool Enabled { get; init; } = true;
    public string Shape { get; init; } = "Classic";
    public float Scale { get; init; } = 1.0f;
    public float Opacity { get; init; } = 1.0f;
    public bool DotEnabled { get; init; } = true;
    public float DotSize { get; init; } = 3.5f;
    public string DotColor { get; init; } = "#FFFFFF";
    public bool BarsEnabled { get; init; } = true;
    public bool HorizontalLinesEnabled { get; init; } = true;
    public bool VerticalLinesEnabled { get; init; } = true;
    public float BarLength { get; init; } = 8f;
    public float BarThickness { get; init; } = 2.2f;
    public float BarGap { get; init; } = 4.5f;
    public string BarColor { get; init; } = "#818CF8";
    public bool CircleEnabled { get; init; } = false;
    public float CircleSize { get; init; } = 16f;
    public float CircleThickness { get; init; } = 1.5f;
    public bool OutlineEnabled { get; init; } = true;
    public float OutlineThickness { get; init; } = 1.2f;
    public float OutlineOpacity { get; init; } = 0.92f;
    public bool HitmarkerEnabled { get; init; } = true;
    public bool DynamicMode { get; init; } = false;
    public float DynamicSpread { get; init; } = 4.5f;
}

public sealed record WeaponViewmodelSettings
{
    public bool ShowWeapon { get; init; } = true;
    public TrainingWeaponKind WeaponKind { get; init; } = TrainingWeaponKind.AssaultRifle;
    public bool AutoMatchScenario { get; init; } = true;
    public bool LeftHanded { get; init; } = false;
}

public sealed record TouchControlSettings
{
    public double TouchSensitivity { get; init; } = 1.05;
    public float SensitivityX { get; init; } = 1.0f;
    public float SensitivityY { get; init; } = 1.0f;
    public bool InvertY { get; init; } = false;
    public float AdsSensitivityMultiplier { get; init; } = 0.68f;
    public float AdsFovMultiplier { get; init; } = 0.76f;
    public bool AdsModeToggle { get; init; } = true;
    public float MoveSpeed { get; init; } = 7.4f;
    public float SlideBoostSpeed { get; init; } = 14.2f;
    public bool EasySlide { get; init; } = true;
    public bool AutoSprint { get; init; } = true;
    public bool LeftHandedControls { get; init; } = false;
    public bool AutoFireOnAds { get; init; } = false;
    public bool HapticsEnabled { get; init; } = true;
}

public sealed record OnlineRankSettings
{
    public string PlayerHandle { get; init; } = "ORBAIM_Mobile";
    public string LeaderboardEndpointUrl { get; init; } = string.Empty;
    public bool AutoSyncArchnemesis { get; init; } = true;
}

public sealed record UserSettings
{
    public float Fov { get; init; } = 98f;
    public string GraphicsQuality { get; init; } = "High";
    public float MasterVolume { get; init; } = 0.65f;
    public string AccentPreset { get; init; } = "Indigo";
    public bool AutoCheckForUpdates { get; init; } = true;
    public bool IncludeBetaUpdates { get; init; } = false;
    public string SelectedMapId { get; init; } = "Auto";
    public SessionPlayMode PlayMode { get; init; } = SessionPlayMode.Ranked;
    public bool OverlayEnabled { get; init; } = false;
    public string ActiveConfigProfileName { get; init; } = string.Empty;
    public CrosshairSettings Crosshair { get; init; } = new();
    public WeaponViewmodelSettings Weapon { get; init; } = new();
    public TouchControlSettings Controls { get; init; } = new();
    public OnlineRankSettings OnlineRank { get; init; } = new();
}

public sealed class SessionMetrics
{
    public string ScenarioId { get; set; } = string.Empty;
    public string ScenarioName { get; set; } = string.Empty;
    public string Difficulty { get; set; } = "Standard";
    public int Score { get; set; }
    public int Hits { get; set; }
    public int Misses { get; set; }
    public int TargetsDestroyed { get; set; }
    public int Headshots { get; set; }
    public double AccuracyPercent => (Hits + Misses) == 0 ? 100.0 : Math.Round(100.0 * Hits / (Hits + Misses), 2);
    public double AverageReactionMs { get; set; }
    public double HitsPerMinute { get; set; }
    public double ElapsedSeconds { get; set; }
    public double TimeRemainingSeconds { get; set; }
    public bool IsPersonalBest { get; set; }
}

public sealed record TrainingSessionRecord(
    long Id,
    string ScenarioId,
    string ScenarioName,
    string Difficulty,
    int Score,
    int Hits,
    int Misses,
    int TargetsDestroyed,
    double AccuracyPercent,
    double AvgReactionMs,
    double HitsPerMinute,
    double DurationSeconds,
    string CreatedAtUtc,
    int EloBefore = 0,
    int EloAfter = 0,
    int EloDelta = 0,
    string RankLabel = "No Rank",
    string AntiCheatStatus = "Verified",
    string PlayMode = "Ranked");

public sealed record ScenarioBestSummary(
    string ScenarioId,
    string ScenarioName,
    int BestScore,
    double BestAccuracy,
    double? FastestReactionMs,
    int TotalRuns);

public sealed record SavedProfileRecord(
    long Id,
    string Name,
    string GameId,
    string OriginalText,
    string DecodedJson,
    int FieldCount,
    string CreatedAtUtc,
    string UpdatedAtUtc);

public enum RankTier
{
    NoRank = 0,
    Bronze1,
    Bronze2,
    Bronze3,
    Silver1,
    Silver2,
    Silver3,
    Gold1,
    Gold2,
    Gold3,
    Platinum1,
    Platinum2,
    Platinum3,
    Diamond1,
    Diamond2,
    Diamond3,
    Onyx1,
    Onyx2,
    Onyx3,
    Nemesis,
    Archnemesis
}

public sealed record RankDefinition(
    RankTier Tier,
    string Name,
    string DivisionGroup,
    int MinElo,
    int NextThresholdElo,
    string HexColor);

public sealed record RankInfo(
    RankTier Tier,
    string DisplayName,
    string DivisionGroup,
    int Elo,
    int MatchesPlayed,
    int? ArchnemesisStanding,
    int TierMinElo,
    int NextTierElo,
    float ProgressToNext,
    string HexColor);

public sealed record RankedProfile
{
    public int Elo { get; init; } = 0;
    public int PeakElo { get; init; } = 0;
    public int MatchesPlayed { get; init; } = 0;
    public string RankLabel { get; init; } = "No Rank";
    public string UpdatedAtUtc { get; init; } = string.Empty;
}

public sealed record EloMatchOutcome(
    bool Applied,
    bool IsCalibrationMatch,
    int EloBefore,
    int EloAfter,
    int EloDelta,
    RankInfo RankBefore,
    RankInfo RankAfter,
    string Reason);

public static class RankCalculator
{
    public const int ArchnemesisFloorElo = 2500;

    public static IReadOnlyList<RankDefinition> Ladder { get; } =
    [
        new(RankTier.NoRank,      "No Rank",     "Uncalibrated", 0,    1,    "#94A3B8"),
        new(RankTier.Bronze1,     "Bronze 1",    "Bronze",       0,    600,  "#C97E4B"),
        new(RankTier.Bronze2,     "Bronze 2",    "Bronze",       600,  700,  "#D88A55"),
        new(RankTier.Bronze3,     "Bronze 3",    "Bronze",       700,  800,  "#EA9962"),
        new(RankTier.Silver1,     "Silver 1",    "Silver",       800,  900,  "#B5C2D1"),
        new(RankTier.Silver2,     "Silver 2",    "Silver",       900,  1000, "#C7D4E3"),
        new(RankTier.Silver3,     "Silver 3",    "Silver",       1000, 1100, "#DCE6F2"),
        new(RankTier.Gold1,       "Gold 1",      "Gold",         1100, 1200, "#EAB308"),
        new(RankTier.Gold2,       "Gold 2",      "Gold",         1200, 1300, "#FACC15"),
        new(RankTier.Gold3,       "Gold 3",      "Gold",         1300, 1400, "#FDE047"),
        new(RankTier.Platinum1,   "Platinum 1",  "Platinum",     1400, 1500, "#22D3EE"),
        new(RankTier.Platinum2,   "Platinum 2",  "Platinum",     1500, 1600, "#38BDF8"),
        new(RankTier.Platinum3,   "Platinum 3",  "Platinum",     1600, 1700, "#67E8F9"),
        new(RankTier.Diamond1,    "Diamond 1",   "Diamond",      1700, 1800, "#3B82F6"),
        new(RankTier.Diamond2,    "Diamond 2",   "Diamond",      1800, 1900, "#60A5FA"),
        new(RankTier.Diamond3,    "Diamond 3",   "Diamond",      1900, 2000, "#93C5FD"),
        new(RankTier.Onyx1,       "Onyx 1",      "Onyx",         2000, 2100, "#8B5CF6"),
        new(RankTier.Onyx2,       "Onyx 2",      "Onyx",         2100, 2200, "#A78BFA"),
        new(RankTier.Onyx3,       "Onyx 3",      "Onyx",         2200, 2300, "#C4B5FD"),
        new(RankTier.Nemesis,     "Nemesis",     "Nemesis",      2300, 2500, "#F43F5E"),
        new(RankTier.Archnemesis, "Archnemesis", "Top 100 - #1", 2500, 3500, "#F59E0B"),
    ];

    public static RankInfo ResolveRank(int elo, int matchesPlayed)
    {
        if (matchesPlayed <= 0)
        {
            var unranked = Ladder[0];
            return new RankInfo(unranked.Tier, "No Rank", unranked.DivisionGroup, 0, 0, null, 0, 1, 0f, unranked.HexColor);
        }

        int safeElo = Math.Max(0, elo);
        if (safeElo >= ArchnemesisFloorElo)
        {
            var arch = Ladder[^1];
            int standing = Math.Clamp(100 - ((safeElo - ArchnemesisFloorElo) / 10), 1, 100);
            float progress = Math.Clamp((safeElo - ArchnemesisFloorElo) / 1000f, 0f, 1f);
            return new RankInfo(RankTier.Archnemesis, $"Archnemesis #{standing}", arch.DivisionGroup, safeElo, matchesPlayed, standing, arch.MinElo, arch.NextThresholdElo, progress, arch.HexColor);
        }

        RankDefinition def = Ladder[1];
        for (int i = 1; i < Ladder.Count - 1; i++)
        {
            if (safeElo >= Ladder[i].MinElo && safeElo < Ladder[i].NextThresholdElo)
            {
                def = Ladder[i];
                break;
            }
        }

        float span = Math.Max(1, def.NextThresholdElo - def.MinElo);
        float tierProg = Math.Clamp((safeElo - def.MinElo) / span, 0f, 1f);
        return new RankInfo(def.Tier, def.Name, def.DivisionGroup, safeElo, matchesPlayed, null, def.MinElo, def.NextThresholdElo, tierProg, def.HexColor);
    }

    public static EloMatchOutcome EvaluateMatchElo(int currentElo, int currentMatchesPlayed, SessionMetrics metrics, string scenarioKind, string difficulty, int durationSeconds)
    {
        var beforeInfo = ResolveRank(currentElo, currentMatchesPlayed);
        if (metrics.ElapsedSeconds < 10.0 || (metrics.Hits + metrics.Misses) <= 0 || metrics.Score <= 0)
        {
            return new EloMatchOutcome(false, false, currentElo, currentElo, 0, beforeInfo, beforeInfo,
                "Finish at least 10 seconds with active shots to record Ranked ELO.");
        }

        double diffMultiplier = difficulty switch
        {
            "Beginner" => 0.88,
            "Standard" => 1.00,
            "Hard" => 1.12,
            "Master" => 1.24,
            _ => 0.94
        };

        double targetPaceHpm = scenarioKind switch
        {
            "SniperPractice" => 36.0,
            "Precision" => 54.0,
            "Microshot" => 64.0,
            "Sixshot" => 78.0,
            "TargetSwitching" => 88.0,
            "Tracking" => 440.0,
            "ReactiveTracking" => 370.0,
            "DummyPractice" => 410.0,
            "SpeedTraining" => 112.0,
            _ => 90.0
        };

        double elapsedSafe = Math.Max(10.0, metrics.ElapsedSeconds);
        double hpm = metrics.HitsPerMinute > 0.0 ? metrics.HitsPerMinute : metrics.Hits / (elapsedSafe / 60.0);
        double paceRatio = Math.Clamp(hpm / Math.Max(10.0, targetPaceHpm), 0.15, 2.25);
        double accRatio = Math.Clamp(metrics.AccuracyPercent / 100.0, 0.15, 1.0);
        double durationWeight = Math.Clamp(elapsedSafe / Math.Max(20.0, durationSeconds), 0.35, 1.15);

        double rawPerf = (paceRatio * 1050.0 + accRatio * 950.0) * diffMultiplier;
        if (metrics.AverageReactionMs > 0 && metrics.AverageReactionMs < 360)
            rawPerf += (360.0 - metrics.AverageReactionMs) * 0.65;

        double perfElo = Math.Clamp(rawPerf, 320.0, 3450.0);
        bool isCalibration = currentMatchesPlayed <= 0;
        int nextElo;
        int delta;

        if (isCalibration)
        {
            nextElo = Math.Clamp((int)Math.Round(perfElo * 0.68), 450, 1450);
            delta = nextElo;
        }
        else
        {
            double gap = (perfElo - currentElo) * 0.095;
            double bonus = metrics.AccuracyPercent >= 88.0 ? 8.0 : (metrics.AccuracyPercent >= 75.0 ? 3.5 : -4.0);
            delta = Math.Clamp((int)Math.Round((gap + bonus) * durationWeight), -28, 45);
            if (delta == 0 && metrics.AccuracyPercent >= 78.0 && perfElo >= currentElo)
                delta = 2;
            nextElo = Math.Max(0, currentElo + delta);
        }

        var afterInfo = ResolveRank(nextElo, currentMatchesPlayed + 1);
        string reason = isCalibration
            ? $"Calibrated at {afterInfo.DisplayName} ({nextElo} ELO)"
            : delta >= 0
                ? $"+{delta} ELO · Performance rating {Math.Round(perfElo):F0}"
                : $"{delta} ELO · Performance rating {Math.Round(perfElo):F0}";

        return new EloMatchOutcome(true, isCalibration, currentElo, nextElo, delta, beforeInfo, afterInfo, reason);
    }
}

public static class ColorUtils
{
    public static int ParseArgb(string? hex, int alpha = 255)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return Android.Graphics.Color.Argb(alpha, 255, 255, 255);
        string clean = hex.Trim().TrimStart('#');
        if (clean.Length == 3)
            clean = $"{clean[0]}{clean[0]}{clean[1]}{clean[1]}{clean[2]}{clean[2]}";
        if (clean.Length != 6)
            return Android.Graphics.Color.Argb(alpha, 255, 255, 255);

        if (byte.TryParse(clean.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte r) &&
            byte.TryParse(clean.AsSpan(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte g) &&
            byte.TryParse(clean.AsSpan(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
        {
            return Android.Graphics.Color.Argb(Math.Clamp(alpha, 0, 255), r, g, b);
        }
        return Android.Graphics.Color.Argb(alpha, 255, 255, 255);
    }

    public static Vector3 AccentRgb(string? preset) => preset switch
    {
        "Blue" => new Vector3(0.23f, 0.51f, 0.96f),
        "Violet" => new Vector3(0.55f, 0.36f, 0.96f),
        _ => new Vector3(0.39f, 0.40f, 0.95f)
    };

    public static string AccentHex(string? preset) => preset switch
    {
        "Blue" => "#3B82F6",
        "Violet" => "#8B5CF6",
        _ => "#6366F1"
    };
}
