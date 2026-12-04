using System.Buffers.Binary;
using System.Numerics;
using ORBAIM.Scenarios;
using ORBAIM.Training;

namespace ORBAIM.Core;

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
    Vector4 PrimaryColor,
    Vector4 AccentColor);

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
    Vector4 PrimaryColor,
    Vector4 AccentColor);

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
        new(RankTier.NoRank,      "No Rank",     "Uncalibrated", 0,    1,    new(0.45f, 0.51f, 0.62f, 1f), new(0.62f, 0.68f, 0.78f, 1f)),
        new(RankTier.Bronze1,     "Bronze 1",    "Bronze",       0,    600,  new(0.72f, 0.45f, 0.25f, 1f), new(0.87f, 0.62f, 0.42f, 1f)),
        new(RankTier.Bronze2,     "Bronze 2",    "Bronze",       600,  700,  new(0.76f, 0.49f, 0.28f, 1f), new(0.90f, 0.66f, 0.46f, 1f)),
        new(RankTier.Bronze3,     "Bronze 3",    "Bronze",       700,  800,  new(0.82f, 0.54f, 0.32f, 1f), new(0.95f, 0.72f, 0.52f, 1f)),
        new(RankTier.Silver1,     "Silver 1",    "Silver",       800,  900,  new(0.66f, 0.72f, 0.80f, 1f), new(0.83f, 0.88f, 0.94f, 1f)),
        new(RankTier.Silver2,     "Silver 2",    "Silver",       900,  1000, new(0.71f, 0.77f, 0.85f, 1f), new(0.87f, 0.91f, 0.97f, 1f)),
        new(RankTier.Silver3,     "Silver 3",    "Silver",       1000, 1100, new(0.77f, 0.83f, 0.91f, 1f), new(0.93f, 0.96f, 1.00f, 1f)),
        new(RankTier.Gold1,       "Gold 1",      "Gold",         1100, 1200, new(0.88f, 0.68f, 0.18f, 1f), new(0.98f, 0.82f, 0.36f, 1f)),
        new(RankTier.Gold2,       "Gold 2",      "Gold",         1200, 1300, new(0.92f, 0.73f, 0.21f, 1f), new(0.99f, 0.86f, 0.42f, 1f)),
        new(RankTier.Gold3,       "Gold 3",      "Gold",         1300, 1400, new(0.97f, 0.78f, 0.25f, 1f), new(1.00f, 0.90f, 0.49f, 1f)),
        new(RankTier.Platinum1,   "Platinum 1",  "Platinum",     1400, 1500, new(0.20f, 0.76f, 0.82f, 1f), new(0.45f, 0.90f, 0.95f, 1f)),
        new(RankTier.Platinum2,   "Platinum 2",  "Platinum",     1500, 1600, new(0.22f, 0.81f, 0.88f, 1f), new(0.50f, 0.93f, 0.98f, 1f)),
        new(RankTier.Platinum3,   "Platinum 3",  "Platinum",     1600, 1700, new(0.26f, 0.86f, 0.94f, 1f), new(0.56f, 0.96f, 1.00f, 1f)),
        new(RankTier.Diamond1,    "Diamond 1",   "Diamond",      1700, 1800, new(0.29f, 0.56f, 0.98f, 1f), new(0.53f, 0.76f, 1.00f, 1f)),
        new(RankTier.Diamond2,    "Diamond 2",   "Diamond",      1800, 1900, new(0.35f, 0.61f, 1.00f, 1f), new(0.60f, 0.81f, 1.00f, 1f)),
        new(RankTier.Diamond3,    "Diamond 3",   "Diamond",      1900, 2000, new(0.42f, 0.66f, 1.00f, 1f), new(0.67f, 0.85f, 1.00f, 1f)),
        new(RankTier.Onyx1,       "Onyx 1",      "Onyx",         2000, 2100, new(0.52f, 0.41f, 0.96f, 1f), new(0.71f, 0.62f, 1.00f, 1f)),
        new(RankTier.Onyx2,       "Onyx 2",      "Onyx",         2100, 2200, new(0.57f, 0.44f, 0.98f, 1f), new(0.76f, 0.66f, 1.00f, 1f)),
        new(RankTier.Onyx3,       "Onyx 3",      "Onyx",         2200, 2300, new(0.63f, 0.47f, 1.00f, 1f), new(0.81f, 0.70f, 1.00f, 1f)),
        new(RankTier.Nemesis,     "Nemesis",     "Nemesis",      2300, 2500, new(0.95f, 0.29f, 0.45f, 1f), new(1.00f, 0.54f, 0.67f, 1f)),
        new(RankTier.Archnemesis, "Archnemesis", "Top 100 - #1", 2500, 3500, new(0.98f, 0.76f, 0.24f, 1f), new(0.96f, 0.34f, 0.49f, 1f)),
    ];

    public static RankInfo ResolveRank(int elo, int matchesPlayed)
    {
        if (matchesPlayed <= 0)
        {
            var unranked = Ladder[0];
            return new RankInfo(
                unranked.Tier,
                "No Rank",
                unranked.DivisionGroup,
                0,
                0,
                null,
                0,
                1,
                0f,
                unranked.PrimaryColor,
                unranked.AccentColor);
        }

        int safeElo = Math.Max(0, elo);

        if (safeElo >= ArchnemesisFloorElo)
        {
            var arch = Ladder[^1];
            // Maps 2500 ELO -> #100 smoothly up to 3490+ ELO -> #1
            int standing = Math.Clamp(100 - ((safeElo - ArchnemesisFloorElo) / 10), 1, 100);
            float progress = Math.Clamp((safeElo - ArchnemesisFloorElo) / 1000f, 0f, 1f);
            return new RankInfo(
                RankTier.Archnemesis,
                $"Archnemesis #{standing}",
                arch.DivisionGroup,
                safeElo,
                matchesPlayed,
                standing,
                arch.MinElo,
                arch.NextThresholdElo,
                progress,
                arch.PrimaryColor,
                arch.AccentColor);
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

        return new RankInfo(
            def.Tier,
            def.Name,
            def.DivisionGroup,
            safeElo,
            matchesPlayed,
            null,
            def.MinElo,
            def.NextThresholdElo,
            tierProg,
            def.PrimaryColor,
            def.AccentColor);
    }

    public static EloMatchOutcome EvaluateMatchElo(
        int currentElo,
        int currentMatchesPlayed,
        SessionMetrics metrics,
        ScenarioConfig scenario)
    {
        var beforeInfo = ResolveRank(currentElo, currentMatchesPlayed);

        if (metrics.ElapsedSeconds < 10.0 || (metrics.Hits + metrics.Misses) <= 0 || metrics.Score <= 0)
        {
            return new EloMatchOutcome(
                Applied: false,
                IsCalibrationMatch: false,
                EloBefore: currentElo,
                EloAfter: currentElo,
                EloDelta: 0,
                RankBefore: beforeInfo,
                RankAfter: beforeInfo,
                Reason: "Finish at least 10 seconds with active shots to record Ranked ELO.");
        }

        double diffMultiplier = scenario.Difficulty switch
        {
            "Beginner" => 0.88,
            "Standard" => 1.00,
            "Hard" => 1.12,
            "Master" => 1.24,
            _ => 0.94
        };

        // Benchmark pace scales by scenario archetype so flick, tracking, dummy, and sniper drills award fair ELO.
        double targetPaceHpm = scenario.Kind switch
        {
            ScenarioKind.SniperPractice => 38.0,
            ScenarioKind.Precision => 58.0,
            ScenarioKind.Microshot => 68.0,
            ScenarioKind.Sixshot => 82.0,
            ScenarioKind.TargetSwitching => 92.0,
            ScenarioKind.Tracking => 460.0,
            ScenarioKind.ReactiveTracking => 390.0,
            ScenarioKind.DummyPractice => 430.0,
            ScenarioKind.SpeedTraining => 120.0,
            _ => 95.0
        };

        double elapsedSafe = Math.Max(10.0, metrics.ElapsedSeconds);
        double hpm = metrics.HitsPerMinute > 0.0
            ? metrics.HitsPerMinute
            : metrics.Hits / (elapsedSafe / 60.0);

        double paceRatio = Math.Clamp(hpm / Math.Max(10.0, targetPaceHpm), 0.15, 2.25);
        double accRatio = Math.Clamp(metrics.AccuracyPercent / 100.0, 0.15, 1.0);
        double durationWeight = Math.Clamp(elapsedSafe / Math.Max(20.0, scenario.DurationSeconds), 0.35, 1.15);

        // Speed/tracking performance + precision accuracy combine into a 0..3400 performance rating.
        double rawPerf = (paceRatio * 1050.0 + accRatio * 950.0) * diffMultiplier;
        if (metrics.ReactionBonusMsOrZero() is > 0 and < 360)
        {
            rawPerf += (360.0 - metrics.ReactionBonusMsOrZero()) * 0.65;
        }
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
            double consistencyBonus = metrics.AccuracyPercent >= 88.0 ? 8.0 : (metrics.AccuracyPercent >= 75.0 ? 3.5 : -4.0);
            double weightedDelta = (gap + consistencyBonus) * durationWeight;
            delta = Math.Clamp((int)Math.Round(weightedDelta), -28, 45);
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

        return new EloMatchOutcome(
            Applied: true,
            IsCalibrationMatch: isCalibration,
            EloBefore: currentElo,
            EloAfter: nextElo,
            EloDelta: delta,
            RankBefore: beforeInfo,
            RankAfter: afterInfo,
            Reason: reason);
    }

    private static double ReactionBonusMsOrZero(this SessionMetrics metrics)
        => metrics.AverageReactionMs > 0 ? metrics.AverageReactionMs : 0;
}

public readonly record struct RankBadgeAtlasHeader(
    int Width,
    int Height,
    int Cols,
    int Rows,
    int CellSize);

public static class RankBadgeAtlasLayout
{
    public const int HeaderBytes = 20;
    public const int SpriteSlotCount = 20;

    public static bool TryParseHeader(ReadOnlySpan<byte> data, out RankBadgeAtlasHeader header)
    {
        if (data.Length < HeaderBytes)
        {
            header = default;
            return false;
        }

        int width = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(0, 4));
        int height = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(4, 4));
        int cols = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(8, 4));
        int rows = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(12, 4));
        int cell = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(16, 4));

        if (width <= 0 || height <= 0 || cols <= 0 || rows <= 0 || cell <= 0)
        {
            header = default;
            return false;
        }

        long expectedBytes = HeaderBytes + (long)width * height * 4L;
        if (data.Length < expectedBytes || width < cols * cell || height < rows * cell)
        {
            header = default;
            return false;
        }

        header = new RankBadgeAtlasHeader(width, height, cols, rows, cell);
        return true;
    }

    public static int GetSlotIndex(RankTier tier)
    {
        if (tier == RankTier.NoRank)
            return -1;

        int idx = (int)tier - 1;
        return idx is >= 0 and < SpriteSlotCount ? idx : -1;
    }

    public static bool TryGetTileUv(
        RankTier tier,
        RankBadgeAtlasHeader header,
        out Vector2 uvMin,
        out Vector2 uvMax)
    {
        int slot = GetSlotIndex(tier);
        if (slot < 0 || header.Width <= 0 || header.Height <= 0 || header.Cols <= 0 || header.Rows <= 0 || header.CellSize <= 0)
        {
            uvMin = Vector2.Zero;
            uvMax = Vector2.One;
            return false;
        }

        int col = slot % header.Cols;
        int row = slot / header.Cols;
        if (row >= header.Rows)
        {
            uvMin = Vector2.Zero;
            uvMax = Vector2.One;
            return false;
        }

        float pxMin = col * header.CellSize + 0.5f;
        float pyMin = row * header.CellSize + 0.5f;
        float pxMax = (col + 1) * header.CellSize - 0.5f;
        float pyMax = (row + 1) * header.CellSize - 0.5f;

        uvMin = new Vector2(pxMin / header.Width, pyMin / header.Height);
        uvMax = new Vector2(pxMax / header.Width, pyMax / header.Height);
        return true;
    }
}
