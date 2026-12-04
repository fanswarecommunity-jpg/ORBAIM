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
}

public static class ScenarioPresets
{
    public static IReadOnlyList<ScenarioConfig> All { get; } =
    [
        new() { Kind = ScenarioKind.Gridshot, Name = "Gridshot", Category = "Speed", DurationSeconds = 60, TargetRadius = 0.62f, TargetSpeed = 0f, SpawnRatePerSecond = 8f, TargetDistance = 14f, TargetCount = 3, Difficulty = "Standard", UseLatticePositions = true, Description = "High-tempo 3-target acquisition across a structured 5x3 spatial lattice." },
        new() { Kind = ScenarioKind.Microshot, Name = "Microshot", Category = "Flicking", DurationSeconds = 60, TargetRadius = 0.25f, TargetSpeed = 0f, SpawnRatePerSecond = 6f, TargetDistance = 15f, TargetCount = 1, Difficulty = "Hard", UseLatticePositions = false, Description = "Tight micro-corrections on compact targets to sharpen fingertip precision." },
        new() { Kind = ScenarioKind.Sixshot, Name = "Sixshot", Category = "Flicking", DurationSeconds = 60, TargetRadius = 0.28f, TargetSpeed = 0f, SpawnRatePerSecond = 8f, TargetDistance = 18f, TargetCount = 6, Difficulty = "Hard", UseLatticePositions = false, Description = "Six simultaneous distant precision targets rewarding clean pathing." },
        new() { Kind = ScenarioKind.Flicking, Name = "Flicking", Category = "Flicking", DurationSeconds = 60, TargetRadius = 0.46f, TargetSpeed = 0f, SpawnRatePerSecond = 5f, TargetDistance = 14f, TargetCount = 2, Difficulty = "Standard", UseLatticePositions = false, Description = "Wide-angle horizontal and vertical snaps across the full training arc." },
        new() { Kind = ScenarioKind.Tracking, Name = "Tracking", Category = "Tracking", DurationSeconds = 60, TargetRadius = 0.52f, TargetSpeed = 5.0f, SpawnRatePerSecond = 1f, TargetDistance = 13f, TargetCount = 1, Difficulty = "Standard", IsTrackingMode = true, UseLatticePositions = false, Description = "Continuous smooth tracking along predictable horizontal and vertical arcs." },
        new() { Kind = ScenarioKind.ReactiveTracking, Name = "Reactive Tracking", Category = "Tracking", DurationSeconds = 60, TargetRadius = 0.45f, TargetSpeed = 7.4f, SpawnRatePerSecond = 1f, TargetDistance = 12f, TargetCount = 1, Difficulty = "Hard", IsTrackingMode = true, UseLatticePositions = false, Description = "High-agility strafe reversals designed to challenge reaction latency." },
        new() { Kind = ScenarioKind.TargetSwitching, Name = "Target Switching", Category = "Switching", DurationSeconds = 60, TargetRadius = 0.50f, TargetSpeed = 4.2f, SpawnRatePerSecond = 4f, TargetDistance = 15f, TargetCount = 4, Difficulty = "Standard", IsTrackingMode = false, UseLatticePositions = false, Description = "Eliminate multi-HP moving orbs and chain directly onto the next target." },
        new() { Kind = ScenarioKind.Precision, Name = "Precision", Category = "Flicking", DurationSeconds = 60, TargetRadius = 0.20f, TargetSpeed = 1.4f, SpawnRatePerSecond = 4f, TargetDistance = 19f, TargetCount = 3, Difficulty = "Master", UseLatticePositions = false, Description = "Low-tolerance micro-orbs for steady crosshair placement and minimal overshoot." },
        new() { Kind = ScenarioKind.SpeedTraining, Name = "Speed Training", Category = "Speed", DurationSeconds = 45, TargetRadius = 0.72f, TargetSpeed = 0f, SpawnRatePerSecond = 12f, TargetDistance = 12f, TargetCount = 5, Difficulty = "Beginner", UseLatticePositions = false, Description = "Oversized targets tuned to break mouse acceleration and speed plateaus." },
        new() { Kind = ScenarioKind.DummyPractice, Name = "Dummy Practice", Category = "Tracking", DurationSeconds = 60, TargetRadius = 0.56f, TargetSpeed = 4.8f, SpawnRatePerSecond = 4f, TargetDistance = 14f, TargetCount = 2, Difficulty = "Standard", IsTrackingMode = true, UseLatticePositions = false, VisualKind = TargetVisualKind.Bot, BotMaxHp = 250f, Description = "Strafing tactical bots with 250 HP bars you can continuously track until eliminated." },
        new() { Kind = ScenarioKind.SniperPractice, Name = "Sniper Practice", Category = "Flicking", DurationSeconds = 60, TargetRadius = 0.46f, TargetSpeed = 3.2f, SpawnRatePerSecond = 4f, TargetDistance = 23f, TargetCount = 3, Difficulty = "Hard", IsTrackingMode = false, UseLatticePositions = false, VisualKind = TargetVisualKind.Bot, BotMaxHp = 100f, Description = "Long-range peeking bots (100 HP). Use Right-Click ADS zoom for 1-tap headshots or 2-tap body kills." },
        new() { Kind = ScenarioKind.Custom, Name = "Custom Scenario", Category = "Custom", DurationSeconds = 60, TargetRadius = 0.48f, TargetSpeed = 2.5f, SpawnRatePerSecond = 5f, TargetDistance = 14f, TargetCount = 3, Difficulty = "Custom", UseLatticePositions = false, Description = "Fully parameterized scenario with user-defined target scale, velocity, and spawn rules." },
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
