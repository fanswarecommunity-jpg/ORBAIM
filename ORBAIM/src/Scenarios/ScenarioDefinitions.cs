using OpenTK.Mathematics;
using ORBAIM.Core;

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
    TacticalSlideCombat,
    Custom
}

public enum TargetVisualKind
{
    Orb,
    Bot
}

public enum BotAiState
{
    Advancing,
    Flanking,
    AimingTelegraph,
    FiringBurst
}

public enum ArenaMapId
{
    ObsidianGrid = 0,
    CobaltBunker = 1,
    HeliosOverpass = 2,
    CyberRange = 3,
    MonolithCourtyard = 4,
    CrimsonFoundry = 5,
    ArcticObservatory = 6,
    VerdantAtrium = 7,
    NocturneTokyo = 8
}

public sealed record ArenaMapDefinition(
    ArenaMapId Id,
    string Name,
    string Tagline,
    Vector3 FloorColor,
    Vector3 WallColor,
    Vector3 AccentOverride,
    bool UseAccentOverride,
    float GridScale,
    Vector3 FogColor,
    Vector3 AmbientColor,
    Vector3 LightDirection,
    Vector3 LightColor,
    float AmbientStrength,
    Vector3 SkyTopColor,
    Vector3 SkyHorizonColor,
    Vector3 SunGlowColor);

public sealed record CoverObstacle(Vector3 Center, Vector3 HalfExtents, string Tag = "cover");

public static class ArenaCoverLayout
{
    public const float ArenaMinX = -16.2f;
    public const float ArenaMaxX = 16.2f;
    public const float ArenaMinZ = -22.5f;
    public const float ArenaMaxZ = 16.2f;

    public static IReadOnlyList<CoverObstacle> CombatCover { get; } =
    [
        // Forward-left and forward-right waist-high tactical barriers (allows jump/slide peeks)
        new(new Vector3(-5.2f, 0.72f, -6.5f), new Vector3(1.55f, 0.72f, 0.55f), "barrier_fl"),
        new(new Vector3( 5.2f, 0.72f, -6.5f), new Vector3(1.55f, 0.72f, 0.55f), "barrier_fr"),
        // Midfield angled tall tactical monoliths for cover breaks
        new(new Vector3(-9.5f, 1.35f, -12.5f), new Vector3(0.95f, 1.35f, 1.45f), "monolith_ml"),
        new(new Vector3( 9.5f, 1.35f, -12.5f), new Vector3(0.95f, 1.35f, 1.45f), "monolith_mr"),
        // Central forward low crate block (keeps initial forward view clean)
        new(new Vector3( 0.0f, 0.60f, -11.5f), new Vector3(1.30f, 0.60f, 0.70f), "center_crate"),
        // Flanking lane cover on left & right wings
        new(new Vector3(-11.2f, 1.10f, 1.2f), new Vector3(0.85f, 1.10f, 1.65f), "wing_l"),
        new(new Vector3( 11.2f, 1.10f, 1.2f), new Vector3(0.85f, 1.10f, 1.65f), "wing_r"),
        // Rear arena cover pillars (so bots behind player also maneuver realistically)
        new(new Vector3(-5.4f, 0.85f, 7.6f), new Vector3(1.45f, 0.85f, 0.60f), "rear_l"),
        new(new Vector3( 5.4f, 0.85f, 7.6f), new Vector3(1.45f, 0.85f, 0.60f), "rear_r"),
    ];

    private static readonly Dictionary<ArenaMapId, CoverObstacle[]> MapStructures = new()
    {
        [ArenaMapId.ObsidianGrid] =
        [
            new(new Vector3(-7.5f, 3.5f, -10.0f), new Vector3(0.45f, 3.5f, 0.45f), "obsidian_pillar_fl"),
            new(new Vector3( 7.5f, 3.5f, -10.0f), new Vector3(0.45f, 3.5f, 0.45f), "obsidian_pillar_fr"),
            new(new Vector3(-9.5f, 3.5f, -20.0f), new Vector3(0.45f, 3.5f, 0.45f), "obsidian_pillar_bl"),
            new(new Vector3( 9.5f, 3.5f, -20.0f), new Vector3(0.45f, 3.5f, 0.45f), "obsidian_pillar_br"),
        ],
        [ArenaMapId.CobaltBunker] =
        [
            new(new Vector3(-12.8f, 4.3f, -15.0f), new Vector3(0.55f, 4.3f, 0.80f), "cobalt_col_l"),
            new(new Vector3( 12.8f, 4.3f, -15.0f), new Vector3(0.55f, 4.3f, 0.80f), "cobalt_col_r"),
            new(new Vector3(-11.4f, 0.9f,  -9.0f), new Vector3(0.90f, 0.9f, 1.60f), "cobalt_crate_fl"),
            new(new Vector3( 11.4f, 0.9f,  -9.0f), new Vector3(0.90f, 0.9f, 1.60f), "cobalt_crate_fr"),
            new(new Vector3(-12.2f, 0.7f, -19.5f), new Vector3(0.75f, 0.7f, 1.00f), "cobalt_crate_bl"),
            new(new Vector3( 12.2f, 0.7f, -19.5f), new Vector3(0.75f, 0.7f, 1.00f), "cobalt_crate_br"),
        ],
        [ArenaMapId.HeliosOverpass] =
        [
            new(new Vector3(-14.5f, 0.65f, -10.0f), new Vector3(0.30f, 0.65f, 17.0f), "helios_rail_l"),
            new(new Vector3( 14.5f, 0.65f, -10.0f), new Vector3(0.30f, 0.65f, 17.0f), "helios_rail_r"),
            new(new Vector3(-12.8f, 5.20f, -18.0f), new Vector3(0.40f, 5.20f, 0.40f), "helios_pylon_l"),
            new(new Vector3( 12.8f, 5.20f, -18.0f), new Vector3(0.40f, 5.20f, 0.40f), "helios_pylon_r"),
        ],
        [ArenaMapId.CyberRange] =
        [
            new(new Vector3(-11.4f, 3.80f,  -9.0f), new Vector3(0.35f, 3.80f, 0.35f), "cyber_gate_fl"),
            new(new Vector3( 11.4f, 3.80f,  -9.0f), new Vector3(0.35f, 3.80f, 0.35f), "cyber_gate_fr"),
            new(new Vector3(-12.5f, 3.80f, -17.0f), new Vector3(0.35f, 3.80f, 0.35f), "cyber_gate_bl"),
            new(new Vector3( 12.5f, 3.80f, -17.0f), new Vector3(0.35f, 3.80f, 0.35f), "cyber_gate_br"),
        ],
        [ArenaMapId.MonolithCourtyard] =
        [
            new(new Vector3(-11.8f, 4.20f, -10.0f), new Vector3(1.10f, 4.20f, 1.10f), "monolith_col_fl"),
            new(new Vector3( 11.8f, 4.20f, -10.0f), new Vector3(1.10f, 4.20f, 1.10f), "monolith_col_fr"),
            new(new Vector3(-11.8f, 4.20f, -17.0f), new Vector3(1.10f, 4.20f, 1.10f), "monolith_col_bl"),
            new(new Vector3( 11.8f, 4.20f, -17.0f), new Vector3(1.10f, 4.20f, 1.10f), "monolith_col_br"),
        ],
        [ArenaMapId.CrimsonFoundry] =
        [
            new(new Vector3(-13.8f, 4.80f, -14.0f), new Vector3(0.60f, 4.80f, 1.10f), "foundry_truss_l"),
            new(new Vector3( 13.8f, 4.80f, -14.0f), new Vector3(0.60f, 4.80f, 1.10f), "foundry_truss_r"),
        ],
        [ArenaMapId.ArcticObservatory] =
        [
            new(new Vector3(-13.2f, 3.60f, -13.0f), new Vector3(0.55f, 3.60f, 0.55f), "arctic_pylon_l"),
            new(new Vector3( 13.2f, 3.60f, -13.0f), new Vector3(0.55f, 3.60f, 0.55f), "arctic_pylon_r"),
        ],
        [ArenaMapId.VerdantAtrium] =
        [
            new(new Vector3(-12.6f, 0.55f, -15.0f), new Vector3(0.80f, 0.55f, 9.00f), "verdant_planter_l"),
            new(new Vector3( 12.6f, 0.55f, -15.0f), new Vector3(0.80f, 0.55f, 9.00f), "verdant_planter_r"),
            new(new Vector3(-13.5f, 4.80f, -15.0f), new Vector3(0.45f, 4.80f, 0.45f), "verdant_col_l"),
            new(new Vector3( 13.5f, 4.80f, -15.0f), new Vector3(0.45f, 4.80f, 0.45f), "verdant_col_r"),
        ],
        [ArenaMapId.NocturneTokyo] =
        [
            new(new Vector3(-14.0f, 4.60f, -16.0f), new Vector3(0.55f, 4.60f, 0.55f), "nocturne_tower_l"),
            new(new Vector3( 14.0f, 4.60f, -16.0f), new Vector3(0.55f, 4.60f, 0.55f), "nocturne_tower_r"),
            new(new Vector3(-13.4f, 0.85f,  -4.0f), new Vector3(0.70f, 0.85f, 1.35f), "nocturne_vent_l"),
            new(new Vector3( 13.4f, 0.85f,  -4.0f), new Vector3(0.70f, 0.85f, 1.35f), "nocturne_vent_r"),
        ]
    };

    private static readonly Dictionary<ArenaMapId, IReadOnlyList<CoverObstacle>> CombinedCombatCache =
        Enum.GetValues<ArenaMapId>().ToDictionary(
            id => id,
            id => (IReadOnlyList<CoverObstacle>)[.. CombatCover, .. (MapStructures.TryGetValue(id, out var arr) ? arr : [])]);

    public static IReadOnlyList<CoverObstacle> GetObstaclesForMap(ArenaMapId mapId, bool isCombatMode)
    {
        if (isCombatMode)
            return CombinedCombatCache.TryGetValue(mapId, out var combined) ? combined : CombatCover;

        return MapStructures.TryGetValue(mapId, out var structs) ? structs : [];
    }
}

public static class ArenaMapCatalog
{
    public static IReadOnlyList<ArenaMapDefinition> All { get; } =
    [
        new(
            ArenaMapId.ObsidianGrid,
            "Obsidian Grid",
            "Classic dark esports telemetry arena with cool slate uplighting",
            FloorColor: new Vector3(0.055f, 0.075f, 0.115f),
            WallColor: new Vector3(0.085f, 0.105f, 0.155f),
            AccentOverride: new Vector3(0.39f, 0.40f, 0.95f),
            UseAccentOverride: false,
            GridScale: 0.50f,
            FogColor: new Vector3(0.032f, 0.042f, 0.072f),
            AmbientColor: new Vector3(0.24f, 0.30f, 0.48f),
            LightDirection: new Vector3(-0.35f, -0.85f, -0.42f),
            LightColor: new Vector3(0.86f, 0.90f, 1.00f),
            AmbientStrength: 0.36f,
            SkyTopColor: new Vector3(0.022f, 0.030f, 0.056f),
            SkyHorizonColor: new Vector3(0.065f, 0.088f, 0.160f),
            SunGlowColor: new Vector3(0.38f, 0.44f, 0.95f)),
        new(
            ArenaMapId.CobaltBunker,
            "Cobalt Bunker",
            "Reinforced industrial firing range with overhead sodium & cobalt floods",
            FloorColor: new Vector3(0.068f, 0.088f, 0.115f),
            WallColor: new Vector3(0.115f, 0.138f, 0.175f),
            AccentOverride: new Vector3(0.22f, 0.74f, 0.97f),
            UseAccentOverride: true,
            GridScale: 0.40f,
            FogColor: new Vector3(0.045f, 0.065f, 0.095f),
            AmbientColor: new Vector3(0.26f, 0.38f, 0.52f),
            LightDirection: new Vector3(0.20f, -0.92f, -0.30f),
            LightColor: new Vector3(0.82f, 0.94f, 1.00f),
            AmbientStrength: 0.42f,
            SkyTopColor: new Vector3(0.030f, 0.046f, 0.072f),
            SkyHorizonColor: new Vector3(0.080f, 0.130f, 0.195f),
            SunGlowColor: new Vector3(0.24f, 0.76f, 0.98f)),
        new(
            ArenaMapId.HeliosOverpass,
            "Helios Overpass",
            "Golden-hour high-altitude skydeck with warm amber sunset rays",
            FloorColor: new Vector3(0.092f, 0.074f, 0.096f),
            WallColor: new Vector3(0.148f, 0.114f, 0.132f),
            AccentOverride: new Vector3(0.98f, 0.62f, 0.22f),
            UseAccentOverride: true,
            GridScale: 0.55f,
            FogColor: new Vector3(0.145f, 0.088f, 0.098f),
            AmbientColor: new Vector3(0.56f, 0.34f, 0.32f),
            LightDirection: new Vector3(-0.55f, -0.52f, -0.65f),
            LightColor: new Vector3(1.00f, 0.78f, 0.52f),
            AmbientStrength: 0.48f,
            SkyTopColor: new Vector3(0.075f, 0.062f, 0.145f),
            SkyHorizonColor: new Vector3(0.32f, 0.15f, 0.13f),
            SunGlowColor: new Vector3(1.00f, 0.60f, 0.24f)),
        new(
            ArenaMapId.CyberRange,
            "Cyber Range",
            "Neon emerald wireframe synth-range with luminous horizon grid",
            FloorColor: new Vector3(0.036f, 0.082f, 0.084f),
            WallColor: new Vector3(0.058f, 0.122f, 0.124f),
            AccentOverride: new Vector3(0.16f, 0.88f, 0.65f),
            UseAccentOverride: true,
            GridScale: 0.65f,
            FogColor: new Vector3(0.025f, 0.074f, 0.078f),
            AmbientColor: new Vector3(0.18f, 0.52f, 0.44f),
            LightDirection: new Vector3(0.28f, -0.82f, -0.50f),
            LightColor: new Vector3(0.70f, 1.00f, 0.90f),
            AmbientStrength: 0.44f,
            SkyTopColor: new Vector3(0.015f, 0.045f, 0.062f),
            SkyHorizonColor: new Vector3(0.042f, 0.155f, 0.145f),
            SunGlowColor: new Vector3(0.18f, 0.92f, 0.68f)),
        new(
            ArenaMapId.MonolithCourtyard,
            "Monolith Courtyard",
            "Brutalist temple colonnade bathed in warm torchlight and crimson haze",
            FloorColor: new Vector3(0.082f, 0.075f, 0.086f),
            WallColor: new Vector3(0.155f, 0.138f, 0.154f),
            AccentOverride: new Vector3(0.95f, 0.34f, 0.48f),
            UseAccentOverride: true,
            GridScale: 0.35f,
            FogColor: new Vector3(0.095f, 0.052f, 0.068f),
            AmbientColor: new Vector3(0.46f, 0.25f, 0.32f),
            LightDirection: new Vector3(-0.42f, -0.76f, -0.48f),
            LightColor: new Vector3(1.00f, 0.80f, 0.78f),
            AmbientStrength: 0.45f,
            SkyTopColor: new Vector3(0.048f, 0.032f, 0.055f),
            SkyHorizonColor: new Vector3(0.195f, 0.072f, 0.098f),
            SunGlowColor: new Vector3(0.96f, 0.35f, 0.46f)),
        new(
            ArenaMapId.CrimsonFoundry,
            "Crimson Foundry",
            "Smelting industrial hall with molten floor conduits and warm ember air",
            FloorColor: new Vector3(0.082f, 0.058f, 0.052f),
            WallColor: new Vector3(0.148f, 0.098f, 0.085f),
            AccentOverride: new Vector3(0.98f, 0.42f, 0.18f),
            UseAccentOverride: true,
            GridScale: 0.42f,
            FogColor: new Vector3(0.135f, 0.055f, 0.038f),
            AmbientColor: new Vector3(0.58f, 0.24f, 0.14f),
            LightDirection: new Vector3(0.32f, -0.80f, -0.50f),
            LightColor: new Vector3(1.00f, 0.68f, 0.42f),
            AmbientStrength: 0.50f,
            SkyTopColor: new Vector3(0.052f, 0.024f, 0.020f),
            SkyHorizonColor: new Vector3(0.260f, 0.082f, 0.040f),
            SunGlowColor: new Vector3(1.00f, 0.42f, 0.14f)),
        new(
            ArenaMapId.ArcticObservatory,
            "Arctic Observatory",
            "Frosted high-altitude ridge lit by emerald-cyan aurora borealis sky",
            FloorColor: new Vector3(0.085f, 0.112f, 0.145f),
            WallColor: new Vector3(0.165f, 0.205f, 0.255f),
            AccentOverride: new Vector3(0.45f, 0.90f, 0.98f),
            UseAccentOverride: true,
            GridScale: 0.48f,
            FogColor: new Vector3(0.072f, 0.120f, 0.172f),
            AmbientColor: new Vector3(0.38f, 0.56f, 0.72f),
            LightDirection: new Vector3(-0.38f, -0.72f, -0.58f),
            LightColor: new Vector3(0.88f, 0.96f, 1.00f),
            AmbientStrength: 0.55f,
            SkyTopColor: new Vector3(0.028f, 0.068f, 0.125f),
            SkyHorizonColor: new Vector3(0.125f, 0.275f, 0.340f),
            SunGlowColor: new Vector3(0.38f, 0.95f, 0.85f)),
        new(
            ArenaMapId.VerdantAtrium,
            "Verdant Atrium",
            "Sunlit botanical courtyard washed in crisp warm daylight & mint foliage",
            FloorColor: new Vector3(0.105f, 0.118f, 0.098f),
            WallColor: new Vector3(0.195f, 0.205f, 0.185f),
            AccentOverride: new Vector3(0.32f, 0.84f, 0.56f),
            UseAccentOverride: true,
            GridScale: 0.44f,
            FogColor: new Vector3(0.135f, 0.185f, 0.165f),
            AmbientColor: new Vector3(0.54f, 0.62f, 0.50f),
            LightDirection: new Vector3(-0.48f, -0.78f, 0.40f),
            LightColor: new Vector3(1.00f, 0.96f, 0.84f),
            AmbientStrength: 0.58f,
            SkyTopColor: new Vector3(0.095f, 0.215f, 0.280f),
            SkyHorizonColor: new Vector3(0.340f, 0.440f, 0.360f),
            SunGlowColor: new Vector3(1.00f, 0.92f, 0.66f)),
        new(
            ArenaMapId.NocturneTokyo,
            "Nocturne District",
            "Neon-drenched twilight urban rooftop framed by magenta & cyan glow",
            FloorColor: new Vector3(0.048f, 0.052f, 0.082f),
            WallColor: new Vector3(0.088f, 0.086f, 0.140f),
            AccentOverride: new Vector3(0.84f, 0.36f, 0.96f),
            UseAccentOverride: true,
            GridScale: 0.52f,
            FogColor: new Vector3(0.065f, 0.042f, 0.108f),
            AmbientColor: new Vector3(0.38f, 0.24f, 0.58f),
            LightDirection: new Vector3(0.42f, -0.75f, -0.50f),
            LightColor: new Vector3(0.88f, 0.76f, 1.00f),
            AmbientStrength: 0.46f,
            SkyTopColor: new Vector3(0.025f, 0.020f, 0.068f),
            SkyHorizonColor: new Vector3(0.165f, 0.070f, 0.235f),
            SunGlowColor: new Vector3(0.92f, 0.32f, 0.88f))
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

public static class WeaponCatalog
{
    public static IReadOnlyList<TrainingWeaponKind> SelectableKinds { get; } =
    [
        TrainingWeaponKind.AssaultRifle,
        TrainingWeaponKind.Sniper,
        TrainingWeaponKind.Pistol,
        TrainingWeaponKind.Smg,
        TrainingWeaponKind.Shotgun,
        TrainingWeaponKind.None
    ];

    public static TrainingWeaponKind ResolveForScenario(ScenarioConfig scenario, WeaponViewmodelSettings settings)
    {
        if (!settings.ShowWeapon || settings.WeaponKind == TrainingWeaponKind.None)
            return TrainingWeaponKind.None;

        if (settings.AutoMatchScenario)
            return scenario.PreferredWeapon == TrainingWeaponKind.None ? TrainingWeaponKind.AssaultRifle : scenario.PreferredWeapon;

        return settings.WeaponKind;
    }

    public static string[] ChoiceLabels { get; } =
    [
        "Auto (Scenario Default)",
        "Assault Rifle",
        "Sniper Rifle",
        "Tactical Pistol",
        "Tactical SMG",
        "Combat Shotgun",
        "Hidden"
    ];

    public static int GetChoiceIndex(WeaponViewmodelSettings settings)
    {
        if (!settings.ShowWeapon || settings.WeaponKind == TrainingWeaponKind.None)
            return 6;
        if (settings.AutoMatchScenario)
            return 0;
        return settings.WeaponKind switch
        {
            TrainingWeaponKind.AssaultRifle => 1,
            TrainingWeaponKind.Sniper => 2,
            TrainingWeaponKind.Pistol => 3,
            TrainingWeaponKind.Smg => 4,
            TrainingWeaponKind.Shotgun => 5,
            _ => 1
        };
    }

    public static WeaponViewmodelSettings ApplyChoiceIndex(WeaponViewmodelSettings cur, int idx) => idx switch
    {
        0 => cur with { ShowWeapon = true, AutoMatchScenario = true },
        1 => cur with { ShowWeapon = true, AutoMatchScenario = false, WeaponKind = TrainingWeaponKind.AssaultRifle },
        2 => cur with { ShowWeapon = true, AutoMatchScenario = false, WeaponKind = TrainingWeaponKind.Sniper },
        3 => cur with { ShowWeapon = true, AutoMatchScenario = false, WeaponKind = TrainingWeaponKind.Pistol },
        4 => cur with { ShowWeapon = true, AutoMatchScenario = false, WeaponKind = TrainingWeaponKind.Smg },
        5 => cur with { ShowWeapon = true, AutoMatchScenario = false, WeaponKind = TrainingWeaponKind.Shotgun },
        6 => cur with { ShowWeapon = false, AutoMatchScenario = false, WeaponKind = TrainingWeaponKind.None },
        _ => cur with { ShowWeapon = true, AutoMatchScenario = true }
    };

    public static string GetDisplayName(TrainingWeaponKind kind) => kind switch
    {
        TrainingWeaponKind.None => "Hidden",
        TrainingWeaponKind.AssaultRifle => "Assault Rifle",
        TrainingWeaponKind.Sniper => "Sniper Rifle",
        TrainingWeaponKind.Pistol => "Tactical Pistol",
        TrainingWeaponKind.Smg => "Tactical SMG",
        TrainingWeaponKind.Shotgun => "Combat Shotgun",
        _ => "Assault Rifle"
    };

    public static float GetRecoilDuration(TrainingWeaponKind kind, bool isTrackingMode) => kind switch
    {
        TrainingWeaponKind.Sniper => 0.28f,
        TrainingWeaponKind.Shotgun => 0.32f,
        TrainingWeaponKind.Pistol => 0.13f,
        TrainingWeaponKind.Smg => 0.068f,
        _ => isTrackingMode ? 0.085f : 0.135f
    };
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
    public bool IsMovementCombatMode { get; init; } = false;
    public bool UseLatticePositions { get; init; } = true;
    public TargetVisualKind VisualKind { get; init; } = TargetVisualKind.Orb;
    public float BotMaxHp { get; init; } = 100f;
    public ArenaMapId DefaultMapId { get; init; } = ArenaMapId.ObsidianGrid;
    public TrainingWeaponKind PreferredWeapon { get; init; } = TrainingWeaponKind.AssaultRifle;
}

public static class ScenarioPresets
{
    public static IReadOnlyList<ScenarioConfig> All { get; } =
    [
        new() { Kind = ScenarioKind.Gridshot, Name = "Gridshot", Category = "Speed", DurationSeconds = 60, TargetRadius = 0.62f, TargetSpeed = 0f, SpawnRatePerSecond = 8f, TargetDistance = 14f, TargetCount = 3, Difficulty = "Standard", UseLatticePositions = true, DefaultMapId = ArenaMapId.ObsidianGrid, PreferredWeapon = TrainingWeaponKind.Pistol, Description = "High-tempo 3-target acquisition across a structured 5x3 spatial lattice." },
        new() { Kind = ScenarioKind.Microshot, Name = "Microshot", Category = "Flicking", DurationSeconds = 60, TargetRadius = 0.25f, TargetSpeed = 0f, SpawnRatePerSecond = 6f, TargetDistance = 15f, TargetCount = 1, Difficulty = "Hard", UseLatticePositions = false, DefaultMapId = ArenaMapId.ArcticObservatory, PreferredWeapon = TrainingWeaponKind.Pistol, Description = "Tight micro-corrections on compact targets to sharpen fingertip precision." },
        new() { Kind = ScenarioKind.Sixshot, Name = "Sixshot", Category = "Flicking", DurationSeconds = 60, TargetRadius = 0.28f, TargetSpeed = 0f, SpawnRatePerSecond = 8f, TargetDistance = 18f, TargetCount = 6, Difficulty = "Hard", UseLatticePositions = false, DefaultMapId = ArenaMapId.MonolithCourtyard, PreferredWeapon = TrainingWeaponKind.Pistol, Description = "Six simultaneous distant precision targets rewarding clean pathing." },
        new() { Kind = ScenarioKind.Flicking, Name = "Flicking", Category = "Flicking", DurationSeconds = 60, TargetRadius = 0.46f, TargetSpeed = 0f, SpawnRatePerSecond = 5f, TargetDistance = 14f, TargetCount = 2, Difficulty = "Standard", UseLatticePositions = false, DefaultMapId = ArenaMapId.HeliosOverpass, PreferredWeapon = TrainingWeaponKind.Pistol, Description = "Wide-angle horizontal and vertical snaps across the full training arc." },
        new() { Kind = ScenarioKind.Tracking, Name = "Tracking", Category = "Tracking", DurationSeconds = 60, TargetRadius = 0.52f, TargetSpeed = 5.0f, SpawnRatePerSecond = 1f, TargetDistance = 13f, TargetCount = 1, Difficulty = "Standard", IsTrackingMode = true, UseLatticePositions = false, DefaultMapId = ArenaMapId.VerdantAtrium, PreferredWeapon = TrainingWeaponKind.AssaultRifle, Description = "Continuous smooth tracking along predictable horizontal and vertical arcs." },
        new() { Kind = ScenarioKind.ReactiveTracking, Name = "Reactive Tracking", Category = "Tracking", DurationSeconds = 60, TargetRadius = 0.45f, TargetSpeed = 7.4f, SpawnRatePerSecond = 1f, TargetDistance = 12f, TargetCount = 1, Difficulty = "Hard", IsTrackingMode = true, UseLatticePositions = false, DefaultMapId = ArenaMapId.CyberRange, PreferredWeapon = TrainingWeaponKind.Smg, Description = "High-agility strafe reversals designed to challenge reaction latency." },
        new() { Kind = ScenarioKind.TargetSwitching, Name = "Target Switching", Category = "Switching", DurationSeconds = 60, TargetRadius = 0.50f, TargetSpeed = 4.2f, SpawnRatePerSecond = 4f, TargetDistance = 15f, TargetCount = 4, Difficulty = "Standard", IsTrackingMode = false, UseLatticePositions = false, DefaultMapId = ArenaMapId.HeliosOverpass, PreferredWeapon = TrainingWeaponKind.Smg, Description = "Eliminate multi-HP moving orbs and chain directly onto the next target." },
        new() { Kind = ScenarioKind.Precision, Name = "Precision", Category = "Flicking", DurationSeconds = 60, TargetRadius = 0.20f, TargetSpeed = 1.4f, SpawnRatePerSecond = 4f, TargetDistance = 19f, TargetCount = 3, Difficulty = "Master", UseLatticePositions = false, DefaultMapId = ArenaMapId.MonolithCourtyard, PreferredWeapon = TrainingWeaponKind.Pistol, Description = "Low-tolerance micro-orbs for steady crosshair placement and minimal overshoot." },
        new() { Kind = ScenarioKind.SpeedTraining, Name = "Speed Training", Category = "Speed", DurationSeconds = 45, TargetRadius = 0.72f, TargetSpeed = 0f, SpawnRatePerSecond = 12f, TargetDistance = 12f, TargetCount = 5, Difficulty = "Beginner", UseLatticePositions = false, DefaultMapId = ArenaMapId.CyberRange, PreferredWeapon = TrainingWeaponKind.Shotgun, Description = "Oversized targets tuned to break mouse acceleration and speed plateaus." },
        new() { Kind = ScenarioKind.DummyPractice, Name = "Dummy Practice", Category = "Tracking", DurationSeconds = 60, TargetRadius = 0.56f, TargetSpeed = 4.8f, SpawnRatePerSecond = 4f, TargetDistance = 14f, TargetCount = 2, Difficulty = "Standard", IsTrackingMode = true, UseLatticePositions = false, VisualKind = TargetVisualKind.Bot, BotMaxHp = 250f, DefaultMapId = ArenaMapId.CrimsonFoundry, PreferredWeapon = TrainingWeaponKind.AssaultRifle, Description = "Strafing tactical bots with 250 HP bars you can continuously track until eliminated." },
        new() { Kind = ScenarioKind.SniperPractice, Name = "Sniper Practice", Category = "Flicking", DurationSeconds = 60, TargetRadius = 0.46f, TargetSpeed = 3.2f, SpawnRatePerSecond = 4f, TargetDistance = 23f, TargetCount = 3, Difficulty = "Hard", IsTrackingMode = false, UseLatticePositions = false, VisualKind = TargetVisualKind.Bot, BotMaxHp = 100f, DefaultMapId = ArenaMapId.CobaltBunker, PreferredWeapon = TrainingWeaponKind.Sniper, Description = "Long-range peeking bots (100 HP). Use Right-Click ADS zoom for 1-tap headshots or 2-tap body kills." },
        new() { Kind = ScenarioKind.TacticalSlideCombat, Name = "Tactical Slide & Combat", Category = "Combat", DurationSeconds = 60, TargetRadius = 0.50f, TargetSpeed = 4.8f, SpawnRatePerSecond = 2.5f, TargetDistance = 12f, TargetCount = 4, Difficulty = "Hard", IsTrackingMode = false, IsMovementCombatMode = true, UseLatticePositions = false, VisualKind = TargetVisualKind.Bot, BotMaxHp = 120f, DefaultMapId = ArenaMapId.NocturneTokyo, PreferredWeapon = TrainingWeaponKind.AssaultRifle, Description = "Full first-person move & slide duel. Reposition around cover and eliminate 360° flanking bots that fire back from front and behind." },
        new() { Kind = ScenarioKind.Custom, Name = "Custom Scenario", Category = "Custom", DurationSeconds = 60, TargetRadius = 0.48f, TargetSpeed = 2.5f, SpawnRatePerSecond = 5f, TargetDistance = 14f, TargetCount = 3, Difficulty = "Custom", UseLatticePositions = false, DefaultMapId = ArenaMapId.ObsidianGrid, PreferredWeapon = TrainingWeaponKind.AssaultRifle, Description = "Fully parameterized scenario with user-defined target scale, velocity, and spawn rules." },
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
    public float BotFacingYaw;
    public float FireCooldownTimer;
    public float FireChargeTimer;
    public int BurstShotsRemaining;
    public float MuzzleFlashTimer;
    public float StrafeSign = 1f;
    public BotAiState AiState = BotAiState.Advancing;
    public bool Active;
}

public sealed class EnemyProjectile
{
    public Vector3 Position;
    public Vector3 Velocity;
    public Vector3 OriginPos;
    public float Life;
    public float MaxLife = 2.4f;
    public float Damage = 14f;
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
