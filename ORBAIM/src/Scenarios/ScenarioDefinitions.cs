using OpenTK.Mathematics;

namespace ORBAIM.Scenarios;

public enum ScenarioKind
{
    Gridshot,
    Microshot,
    Sixshot,
    Flicking,
    Tracking,
    ReactiveTracking,
    TargetSwitching,
    Precision,
    SpeedTraining,
    DummyPractice,
    SniperPractice,
    Custom
}

public enum TargetVisualKind
{
    Orb,
    Bot
}

public enum ArenaMapId
{
    ObsidianGrid = 0,
    CobaltBunker = 1,
    HeliosOverpass = 2,
    CyberRange = 3,
    MonolithCourtyard = 4
}

public sealed record ArenaMapDefinition(
    ArenaMapId Id,
    string Name,
    string Tagline,
    Vector3 FloorColor,
    Vector3 WallColor,
    Vector3 AccentOverride,
    bool UseAccentOverride,
    float GridScale);

public static class ArenaMapCatalog
{
    public static IReadOnlyList<ArenaMapDefinition> All { get; } =
    [
        new(
            ArenaMapId.ObsidianGrid,
            "Obsidian Grid",
            "Classic dark esports telemetry arena",
            FloorColor: new Vector3(0.055f, 0.075f, 0.115f),
            WallColor: new Vector3(0.085f, 0.105f, 0.155f),
            AccentOverride: new Vector3(0.39f, 0.40f, 0.95f),
            UseAccentOverride: false,
            GridScale: 0.50f),
        new(
            ArenaMapId.CobaltBunker,
            "Cobalt Bunker",
            "Reinforced industrial firing range with concrete blast bays",
            FloorColor: new Vector3(0.065f, 0.085f, 0.110f),
            WallColor: new Vector3(0.110f, 0.130f, 0.165f),
            AccentOverride: new Vector3(0.22f, 0.74f, 0.97f),
            UseAccentOverride: true,
            GridScale: 0.40f),
        new(
            ArenaMapId.HeliosOverpass,
            "Helios Overpass",
            "High-altitude dusk skydeck with amber horizon girders",
            FloorColor: new Vector3(0.085f, 0.068f, 0.092f),
            WallColor: new Vector3(0.135f, 0.105f, 0.125f),
            AccentOverride: new Vector3(0.98f, 0.62f, 0.22f),
            UseAccentOverride: true,
            GridScale: 0.55f),
        new(
            ArenaMapId.CyberRange,
            "Cyber Range",
            "Neon emerald wireframe synth-range with holographic framing",
            FloorColor: new Vector3(0.035f, 0.078f, 0.080f),
            WallColor: new Vector3(0.055f, 0.115f, 0.118f),
            AccentOverride: new Vector3(0.16f, 0.88f, 0.65f),
            UseAccentOverride: true,
            GridScale: 0.65f),
        new(
            ArenaMapId.MonolithCourtyard,
            "Monolith Courtyard",
            "Stepped brutalist stone colonnade with crimson-lit arches",
            FloorColor: new Vector3(0.078f, 0.072f, 0.082f),
            WallColor: new Vector3(0.145f, 0.132f, 0.148f),
            AccentOverride: new Vector3(0.95f, 0.34f, 0.48f),
            UseAccentOverride: true,
            GridScale: 0.35f)
    ];

    public static ArenaMapDefinition ResolveForScenario(ScenarioConfig scenario, string? selectedMapId)
    {
        if (!string.IsNullOrWhiteSpace(selectedMapId) &&
            !string.Equals(selectedMapId, "Auto", StringComparison.OrdinalIgnoreCase))
        {
            if (Enum.TryParse<ArenaMapId>(selectedMapId.Trim(), ignoreCase: true, out var parsed))
            {
                var explicitMatch = All.FirstOrDefault(m => m.Id == parsed);
                if (explicitMatch is not null)
                    return explicitMatch;
            }

            var byName = All.FirstOrDefault(m => string.Equals(m.Name, selectedMapId.Trim(), StringComparison.OrdinalIgnoreCase));
            if (byName is not null)
                return byName;
        }

        return All.FirstOrDefault(m => m.Id == scenario.DefaultMapId) ?? All[0];
    }
}

public sealed record ScenarioConfig
{
    public ScenarioKind Kind { get; init; } = ScenarioKind.Gridshot;
    public string Id => Kind.ToString();
    public string Name { get; init; } = "Gridshot";
    public string Category { get; init; } = "Speed";
    public string Description { get; init; } = "High-tempo 3-target acquisition across a structured 5x3 spatial lattice.";
    public int DurationSeconds { get; init; } = 60;
    public float TargetRadius { get; init; } = 0.62f;
    public float TargetSpeed { get; init; } = 0f;
    public float SpawnRatePerSecond { get; init; } = 8f;
    public float TargetDistance { get; init; } = 14f;
    public int TargetCount { get; init; } = 3;
    public string Difficulty { get; init; } = "Standard";
    public bool IsTrackingMode { get; init; } = false;
    public bool UseLatticePositions { get; init; } = true;
    public TargetVisualKind VisualKind { get; init; } = TargetVisualKind.Orb;
    public float BotMaxHp { get; init; } = 100f;
    public ArenaMapId DefaultMapId { get; init; } = ArenaMapId.ObsidianGrid;
}

public static class ScenarioPresets
{
    public static IReadOnlyList<ScenarioConfig> All { get; } =
    [
        new() { Kind = ScenarioKind.Gridshot, Name = "Gridshot", Category = "Speed", DurationSeconds = 60, TargetRadius = 0.62f, TargetSpeed = 0f, SpawnRatePerSecond = 8f, TargetDistance = 14f, TargetCount = 3, Difficulty = "Standard", UseLatticePositions = true, DefaultMapId = ArenaMapId.ObsidianGrid, Description = "High-tempo 3-target acquisition across a structured 5x3 spatial lattice." },
        new() { Kind = ScenarioKind.Microshot, Name = "Microshot", Category = "Flicking", DurationSeconds = 60, TargetRadius = 0.25f, TargetSpeed = 0f, SpawnRatePerSecond = 6f, TargetDistance = 15f, TargetCount = 1, Difficulty = "Hard", UseLatticePositions = false, DefaultMapId = ArenaMapId.ObsidianGrid, Description = "Tight micro-corrections on compact targets to sharpen fingertip precision." },
        new() { Kind = ScenarioKind.Sixshot, Name = "Sixshot", Category = "Flicking", DurationSeconds = 60, TargetRadius = 0.28f, TargetSpeed = 0f, SpawnRatePerSecond = 8f, TargetDistance = 18f, TargetCount = 6, Difficulty = "Hard", UseLatticePositions = false, DefaultMapId = ArenaMapId.MonolithCourtyard, Description = "Six simultaneous distant precision targets rewarding clean pathing." },
        new() { Kind = ScenarioKind.Flicking, Name = "Flicking", Category = "Flicking", DurationSeconds = 60, TargetRadius = 0.46f, TargetSpeed = 0f, SpawnRatePerSecond = 5f, TargetDistance = 14f, TargetCount = 2, Difficulty = "Standard", UseLatticePositions = false, DefaultMapId = ArenaMapId.HeliosOverpass, Description = "Wide-angle horizontal and vertical snaps across the full training arc." },
        new() { Kind = ScenarioKind.Tracking, Name = "Tracking", Category = "Tracking", DurationSeconds = 60, TargetRadius = 0.52f, TargetSpeed = 5.0f, SpawnRatePerSecond = 1f, TargetDistance = 13f, TargetCount = 1, Difficulty = "Standard", IsTrackingMode = true, UseLatticePositions = false, DefaultMapId = ArenaMapId.ObsidianGrid, Description = "Continuous smooth tracking along predictable horizontal and vertical arcs." },
        new() { Kind = ScenarioKind.ReactiveTracking, Name = "Reactive Tracking", Category = "Tracking", DurationSeconds = 60, TargetRadius = 0.45f, TargetSpeed = 7.4f, SpawnRatePerSecond = 1f, TargetDistance = 12f, TargetCount = 1, Difficulty = "Hard", IsTrackingMode = true, UseLatticePositions = false, DefaultMapId = ArenaMapId.CyberRange, Description = "High-agility strafe reversals designed to challenge reaction latency." },
        new() { Kind = ScenarioKind.TargetSwitching, Name = "Target Switching", Category = "Switching", DurationSeconds = 60, TargetRadius = 0.50f, TargetSpeed = 4.2f, SpawnRatePerSecond = 4f, TargetDistance = 15f, TargetCount = 4, Difficulty = "Standard", IsTrackingMode = false, UseLatticePositions = false, DefaultMapId = ArenaMapId.HeliosOverpass, Description = "Eliminate multi-HP moving orbs and chain directly onto the next target." },
        new() { Kind = ScenarioKind.Precision, Name = "Precision", Category = "Flicking", DurationSeconds = 60, TargetRadius = 0.20f, TargetSpeed = 1.4f, SpawnRatePerSecond = 4f, TargetDistance = 19f, TargetCount = 3, Difficulty = "Master", UseLatticePositions = false, DefaultMapId = ArenaMapId.MonolithCourtyard, Description = "Low-tolerance micro-orbs for steady crosshair placement and minimal overshoot." },
        new() { Kind = ScenarioKind.SpeedTraining, Name = "Speed Training", Category = "Speed", DurationSeconds = 45, TargetRadius = 0.72f, TargetSpeed = 0f, SpawnRatePerSecond = 12f, TargetDistance = 12f, TargetCount = 5, Difficulty = "Beginner", UseLatticePositions = false, DefaultMapId = ArenaMapId.CyberRange, Description = "Oversized targets tuned to break mouse acceleration and speed plateaus." },
        new() { Kind = ScenarioKind.DummyPractice, Name = "Dummy Practice", Category = "Tracking", DurationSeconds = 60, TargetRadius = 0.56f, TargetSpeed = 4.8f, SpawnRatePerSecond = 4f, TargetDistance = 14f, TargetCount = 2, Difficulty = "Standard", IsTrackingMode = true, UseLatticePositions = false, VisualKind = TargetVisualKind.Bot, BotMaxHp = 250f, DefaultMapId = ArenaMapId.CyberRange, Description = "Strafing tactical bots with 250 HP bars you can continuously track until eliminated." },
        new() { Kind = ScenarioKind.SniperPractice, Name = "Sniper Practice", Category = "Flicking", DurationSeconds = 60, TargetRadius = 0.46f, TargetSpeed = 3.2f, SpawnRatePerSecond = 4f, TargetDistance = 23f, TargetCount = 3, Difficulty = "Hard", IsTrackingMode = false, UseLatticePositions = false, VisualKind = TargetVisualKind.Bot, BotMaxHp = 100f, DefaultMapId = ArenaMapId.CobaltBunker, Description = "Long-range peeking bots (100 HP). Use Right-Click ADS zoom for 1-tap headshots or 2-tap body kills." },
        new() { Kind = ScenarioKind.Custom, Name = "Custom Scenario", Category = "Custom", DurationSeconds = 60, TargetRadius = 0.48f, TargetSpeed = 2.5f, SpawnRatePerSecond = 5f, TargetDistance = 14f, TargetCount = 3, Difficulty = "Custom", UseLatticePositions = false, DefaultMapId = ArenaMapId.ObsidianGrid, Description = "Fully parameterized scenario with user-defined target scale, velocity, and spawn rules." },
    ];
}

public sealed class TargetEntity
{
    public int Id { get; set; }
    public Vector3 Position;
    public Vector3 Velocity;
    public float Radius;
    public float HitFlash;
    public float Health = 1f;
    public float MaxHealth = 1f;
    public float DisplayHpNormalized = 1f;
    public TargetVisualKind VisualKind = TargetVisualKind.Orb;
    public float StridePhase;
    public bool LastHitWasHeadshot;
    public long SpawnTimestampMs;
    public float DirectionTimer;
    public bool Active;
}

public sealed class SparkParticle
{
    public Vector3 Position;
    public Vector3 Velocity;
    public float Life;
    public float MaxLife = 0.3f;
    public bool Active;
}
