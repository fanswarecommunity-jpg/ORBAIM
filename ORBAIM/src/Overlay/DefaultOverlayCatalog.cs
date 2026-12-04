using ORBAIM.Core;

namespace ORBAIM.Overlay;

public static class DefaultOverlayCatalog
{
    public static IReadOnlyList<CrosshairPreset> BuiltInPresets { get; } =
    [
        new CrosshairPreset
        {
            Id = "preset_orbaim_indigo",
            Name = "ORBAIM Indigo",
            Description = "Balanced default dot + 4-bar cross with subtle indigo accent.",
            IsBuiltIn = true,
            Crosshair = new CrosshairSettings
            {
                Shape = "Classic",
                DotEnabled = true,
                DotSize = 3f,
                DotColor = "#FFFFFF",
                BarsEnabled = true,
                HorizontalLinesEnabled = true,
                VerticalLinesEnabled = true,
                BarLength = 7f,
                BarThickness = 2f,
                BarGap = 4f,
                BarColor = "#818CF8",
                CircleEnabled = false,
                OutlineEnabled = true,
                OutlineThickness = 1f,
                Opacity = 1f
            }
        },
        new CrosshairPreset
        {
            Id = "preset_rivals_purple",
            Name = "Rivals Violet Precision",
            Description = "Tight electric-violet cross with crisp white center point.",
            IsBuiltIn = true,
            Crosshair = new CrosshairSettings
            {
                Shape = "Classic",
                DotEnabled = true,
                DotSize = 2.8f,
                DotColor = "#FFFFFF",
                BarsEnabled = true,
                HorizontalLinesEnabled = true,
                VerticalLinesEnabled = true,
                BarLength = 6f,
                BarThickness = 2f,
                BarGap = 3f,
                BarColor = "#C084FC",
                CircleEnabled = false,
                OutlineEnabled = true,
                OutlineThickness = 1f,
                Opacity = 0.98f
            }
        },
        new CrosshairPreset
        {
            Id = "preset_cs2_green",
            Name = "CS2 Crisp Green",
            Description = "Tournament-style classic green 4-bar cross with clear center gap.",
            IsBuiltIn = true,
            Crosshair = new CrosshairSettings
            {
                Shape = "Cross",
                DotEnabled = false,
                DotSize = 2f,
                DotColor = "#22FF66",
                BarsEnabled = true,
                HorizontalLinesEnabled = true,
                VerticalLinesEnabled = true,
                BarLength = 6f,
                BarThickness = 2f,
                BarGap = 3f,
                BarColor = "#22FF66",
                CircleEnabled = false,
                OutlineEnabled = true,
                OutlineThickness = 1f,
                Opacity = 1f
            }
        },
        new CrosshairPreset
        {
            Id = "preset_val_white",
            Name = "Tactical Clean White",
            Description = "High-contrast white tactical cross with micro center dot.",
            IsBuiltIn = true,
            Crosshair = new CrosshairSettings
            {
                Shape = "Cross",
                DotEnabled = true,
                DotSize = 2.2f,
                DotColor = "#FFFFFF",
                BarsEnabled = true,
                HorizontalLinesEnabled = true,
                VerticalLinesEnabled = true,
                BarLength = 5f,
                BarThickness = 2f,
                BarGap = 3f,
                BarColor = "#FFFFFF",
                CircleEnabled = false,
                OutlineEnabled = true,
                OutlineThickness = 1f,
                Opacity = 0.96f
            }
        },
        new CrosshairPreset
        {
            Id = "preset_fortnite_cyan",
            Name = "Fortnite Cyan Dynamic",
            Description = "Bright cyan tracking cross with subtle dynamic click pulse.",
            IsBuiltIn = true,
            Crosshair = new CrosshairSettings
            {
                Shape = "Classic",
                DotEnabled = true,
                DotSize = 3f,
                DotColor = "#FFFFFF",
                BarsEnabled = true,
                HorizontalLinesEnabled = true,
                VerticalLinesEnabled = true,
                BarLength = 8f,
                BarThickness = 2.2f,
                BarGap = 4f,
                BarColor = "#22D3EE",
                CircleEnabled = false,
                OutlineEnabled = true,
                OutlineThickness = 1f,
                DynamicMode = true,
                DynamicSpread = 4f,
                Opacity = 0.95f
            }
        },
        new CrosshairPreset
        {
            Id = "preset_apex_ring",
            Name = "Apex Magenta Ring",
            Description = "Clean outer tracking ring with precision center dot.",
            IsBuiltIn = true,
            Crosshair = new CrosshairSettings
            {
                Shape = "Circle",
                DotEnabled = true,
                DotSize = 3.2f,
                DotColor = "#FFFFFF",
                BarsEnabled = false,
                BarColor = "#F472B6",
                CircleEnabled = true,
                CircleSize = 14f,
                CircleThickness = 1.6f,
                OutlineEnabled = true,
                OutlineThickness = 1f,
                Opacity = 0.95f
            }
        },
        new CrosshairPreset
        {
            Id = "preset_ow_yellow",
            Name = "Overwatch Yellow T-Cross",
            Description = "Top-open T-Shape yellow reticle for clear headshot visibility.",
            IsBuiltIn = true,
            Crosshair = new CrosshairSettings
            {
                Shape = "T-Shape",
                DotEnabled = true,
                DotSize = 2.8f,
                DotColor = "#FACC15",
                BarsEnabled = true,
                HorizontalLinesEnabled = true,
                VerticalLinesEnabled = true,
                BarLength = 7f,
                BarThickness = 2f,
                BarGap = 4f,
                BarColor = "#FACC15",
                CircleEnabled = false,
                OutlineEnabled = true,
                OutlineThickness = 1f,
                Opacity = 0.98f
            }
        }
    ];

    public static IReadOnlyList<GameOverlayProfile> BuiltInGames { get; } =
    [
        new GameOverlayProfile
        {
            Id = "roblox-rivals",
            DisplayName = "Roblox / Roblox Rivals",
            ProcessNames = ["RobloxPlayerBeta", "RobloxPlayerLauncher", "Windows10Universal"],
            WindowTitleHints = ["Roblox"],
            Compatibility = OverlayCompatibility.Supported,
            CompatibilityNote = "Supported in Windowed and Borderless Fullscreen (Alt+Enter). True hardware Exclusive Fullscreen may hide external layered windows.",
            AssignedPresetId = "preset_rivals_purple",
            DefaultPresetId = "preset_rivals_purple",
            OverlayEnabledForGame = true,
            IsBuiltIn = true
        },
        new GameOverlayProfile
        {
            Id = "cs2",
            DisplayName = "Counter-Strike 2",
            ProcessNames = ["cs2"],
            Compatibility = OverlayCompatibility.Limited,
            CompatibilityNote = "Limited: Requires Fullscreen Windowed mode. Exclusive Fullscreen hides external DWM overlays. ORBAIM never injects or hooks game memory (Trusted Mode external window).",
            AssignedPresetId = "preset_cs2_green",
            DefaultPresetId = "preset_cs2_green",
            OverlayEnabledForGame = true,
            IsBuiltIn = true
        },
        new GameOverlayProfile
        {
            Id = "valorant",
            DisplayName = "VALORANT",
            ProcessNames = ["VALORANT-Win64-Shipping", "VALORANT"],
            Compatibility = OverlayCompatibility.Blocked,
            CompatibilityNote = "Blocked by Anti-Cheat Policy: Riot Vanguard enforces strict overlay & fullscreen isolation. ORBAIM automatically disables the live overlay for VALORANT and will never attempt anti-cheat bypass.",
            AssignedPresetId = "preset_val_white",
            DefaultPresetId = "preset_val_white",
            OverlayEnabledForGame = false,
            IsBuiltIn = true
        },
        new GameOverlayProfile
        {
            Id = "fortnite",
            DisplayName = "Fortnite",
            ProcessNames = ["FortniteClient-Win64-Shipping", "FortniteClient-Win64-Shipping_BE", "FortniteClient-Win64-Shipping_EAC"],
            Compatibility = OverlayCompatibility.Limited,
            CompatibilityNote = "Limited: Requires Windowed Fullscreen display mode. EAC / BattlEye blocks injected hooks; ORBAIM uses only a non-invasive external window.",
            AssignedPresetId = "preset_fortnite_cyan",
            DefaultPresetId = "preset_fortnite_cyan",
            OverlayEnabledForGame = true,
            IsBuiltIn = true
        },
        new GameOverlayProfile
        {
            Id = "apex-legends",
            DisplayName = "Apex Legends",
            ProcessNames = ["r5apex", "r5apex_dx12"],
            Compatibility = OverlayCompatibility.Supported,
            CompatibilityNote = "Supported in Borderless Window or Windowed mode. Exclusive Fullscreen bypasses Windows DWM and hides external overlays.",
            AssignedPresetId = "preset_apex_ring",
            DefaultPresetId = "preset_apex_ring",
            OverlayEnabledForGame = true,
            IsBuiltIn = true
        },
        new GameOverlayProfile
        {
            Id = "overwatch-2",
            DisplayName = "Overwatch 2",
            ProcessNames = ["Overwatch"],
            Compatibility = OverlayCompatibility.Supported,
            CompatibilityNote = "Supported in Borderless Windowed and Windowed display modes. Switch away from Exclusive Fullscreen if hidden.",
            AssignedPresetId = "preset_ow_yellow",
            DefaultPresetId = "preset_ow_yellow",
            OverlayEnabledForGame = true,
            IsBuiltIn = true
        },
        new GameOverlayProfile
        {
            Id = "call-of-duty",
            DisplayName = "Call of Duty",
            ProcessNames = ["cod", "cod22-cod", "BlackOps6", "ModernWarfare", "Warzone"],
            Compatibility = OverlayCompatibility.Limited,
            CompatibilityNote = "Limited: Requires Fullscreen Borderless mode. RICOCHET anti-cheat protects rendering pipelines; Exclusive Fullscreen hides external overlays.",
            AssignedPresetId = "preset_val_white",
            DefaultPresetId = "preset_val_white",
            OverlayEnabledForGame = true,
            IsBuiltIn = true
        }
    ];
}
