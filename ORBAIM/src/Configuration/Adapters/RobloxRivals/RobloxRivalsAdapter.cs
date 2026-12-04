using ORBAIM.Configuration.Parsing;

namespace ORBAIM.Configuration.Adapters.RobloxRivals;

public enum MeaningConfidence
{
    Confirmed,
    Inferred,
    Unknown
}

public sealed record AnalyzedConfigField(
    int Index,
    string Key,
    string Category,
    object? RawValue,
    string DisplayValue,
    string InterpretedValue,
    ConfigValueType ValueType,
    bool IsNullLike,
    bool? IsEnabledState,
    string Description,
    string? KnownRange,
    MeaningConfidence Confidence,
    bool IsKnownField);

public interface IGameConfigAdapter
{
    string AdapterId { get; }
    string GameName { get; }
    bool IsSupported { get; }
    string FormatSummary { get; }
    IReadOnlyList<AnalyzedConfigField> Analyze(IReadOnlyList<ParsedConfigEntry> entries);
}

public sealed class RobloxRivalsAdapter : IGameConfigAdapter
{
    public string AdapterId => "roblox-rivals";
    public string GameName => "Roblox Rivals";
    public bool IsSupported => true;
    public string FormatSummary => "Reversed string + ASCII shift (-1) -> JSON array of [key, value] tuples.";

    private sealed record FieldSpec(string Category, string Description, string? Range, MeaningConfidence Confidence);

    private static readonly Dictionary<string, FieldSpec> KnownFields = new(StringComparer.Ordinal)
    {
        ["Shadows Disabled"] = new("Graphics", "Disables real-time world and character shadows to improve frame rate.", "true / false", MeaningConfidence.Confirmed),
        ["Textures Disabled"] = new("Graphics", "Disables surface textures in favor of flat shading for higher FPS and visual clarity.", "true / false", MeaningConfidence.Confirmed),
        ["Wraps Disabled"] = new("Graphics", "Disables cosmetic weapon wraps.", "true / false", MeaningConfidence.Confirmed),

        ["Camera Sensitivity"] = new("Camera", "Controls how much the camera rotates in response to mouse or look movement.", "0.05 – 5.0", MeaningConfidence.Confirmed),
        ["Camera Sensitivity ADS"] = new("Camera", "Multiplier applied to camera sensitivity while aiming down sights.", "0.05 – 5.0", MeaningConfidence.Confirmed),
        ["Camera Sensitivity Scoped"] = new("Camera", "Multiplier applied to camera sensitivity while looking through a magnified scope.", "0.05 – 5.0", MeaningConfidence.Confirmed),
        ["Camera Sensitivity X"] = new("Camera", "Horizontal axis sensitivity multiplier.", "0.1 – 5.0", MeaningConfidence.Confirmed),
        ["Camera Sensitivity Y"] = new("Camera", "Vertical axis sensitivity multiplier.", "0.1 – 5.0", MeaningConfidence.Confirmed),
        ["Camera Inverted X"] = new("Camera", "Inverts horizontal camera look input.", "true / false", MeaningConfidence.Confirmed),
        ["Camera Inverted Y"] = new("Camera", "Inverts vertical camera look input.", "true / false", MeaningConfidence.Confirmed),
        ["Camera FOV"] = new("Camera", "Controls the field of view of the camera. A higher value generally shows more of the surrounding environment.", "70 – 120", MeaningConfidence.Confirmed),
        ["Camera FOV Effects"] = new("Camera", "Enables dynamic field-of-view shifts during sprinting or abilities.", "true / false", MeaningConfidence.Confirmed),
        ["Camera Zoom Effects"] = new("Camera", "Controls camera zoom intensity during aiming transitions.", "0.0 – 1.0", MeaningConfidence.Confirmed),
        ["Camera Zoom Effects Scoped"] = new("Camera", "Controls camera zoom intensity while scoped.", "0.0 – 1.0", MeaningConfidence.Confirmed),
        ["Camera Shake"] = new("Camera", "Toggles screen/camera shake from explosions, recoil, or impacts.", "true / false", MeaningConfidence.Confirmed),

        ["Master Volume"] = new("Audio", "Master output volume multiplier across all game sound channels.", "0.0 – 1.0", MeaningConfidence.Confirmed),
        ["Music Volume"] = new("Audio", "Volume level for lobby and match background music.", "0.0 – 1.0", MeaningConfidence.Confirmed),
        ["Finisher Volume"] = new("Audio", "Volume level for elimination finisher audio cues.", "0.0 – 1.0", MeaningConfidence.Confirmed),
        ["Mute Finishers From Others"] = new("Audio", "Mutes finisher audio triggered by other players.", "true / false", MeaningConfidence.Confirmed),
        ["Emote Volume"] = new("Audio", "Volume level for player emotes.", "0.0 – 1.0", MeaningConfidence.Confirmed),
        ["Mute Emotes From Others"] = new("Audio", "Mutes emote audio triggered by other players.", "true / false", MeaningConfidence.Confirmed),
        ["Other Volume"] = new("Audio", "Volume level for miscellaneous UI and environmental effects.", "0.0 – 1.0", MeaningConfidence.Confirmed),

        ["Auto Sprint"] = new("Gameplay", "Automatically sprints when moving forward without holding the sprint key.", "true / false", MeaningConfidence.Confirmed),
        ["Easy Slide"] = new("Gameplay", "Simplifies slide input activation while moving.", "true / false", MeaningConfidence.Confirmed),
        ["Toggle Aim"] = new("Gameplay", "Switches Aim Down Sights from hold-to-aim to toggle.", "true / false", MeaningConfidence.Confirmed),
        ["Toggle Crouch"] = new("Gameplay", "Switches crouch from hold to toggle.", "true / false", MeaningConfidence.Confirmed),
        ["Toggle Sprint"] = new("Gameplay", "Switches sprint from hold to toggle.", "true / false", MeaningConfidence.Confirmed),
        ["Projectile Smoothing"] = new("Gameplay", "Smooths visual interpolation of networked projectiles.", "true / false", MeaningConfidence.Confirmed),
        ["Damage Numbers"] = new("Gameplay", "Displays floating damage indicators on hit.", "true / false", MeaningConfidence.Confirmed),
        ["Damage Numbers Color"] = new("Gameplay", "Hex color used for standard damage numbers.", "Hex (#RRGGBB)", MeaningConfidence.Confirmed),
        ["Damage Numbers Critical Color"] = new("Gameplay", "Hex color used for critical/headshot damage numbers.", "Hex (#RRGGBB)", MeaningConfidence.Confirmed),

        ["Crosshair Disabled"] = new("Crosshair", "Hides the custom in-game crosshair entirely.", "true / false", MeaningConfidence.Confirmed),
        ["Crosshair Scale"] = new("Crosshair", "Overall size multiplier for the crosshair.", "0.25 – 3.0", MeaningConfidence.Confirmed),
        ["Crosshair Rotation"] = new("Crosshair", "Rotates crosshair bars in degrees.", "0 – 360", MeaningConfidence.Confirmed),
        ["Crosshair Static"] = new("Crosshair", "Keeps crosshair spread static regardless of movement or firing.", "true / false", MeaningConfidence.Confirmed),
        ["Crosshair Dot Enabled"] = new("Crosshair", "Enables the center dot of the crosshair.", "true / false", MeaningConfidence.Confirmed),
        ["Crosshair Dot Color"] = new("Crosshair", "Color of the center crosshair dot.", "Hex (#RRGGBB)", MeaningConfidence.Confirmed),
        ["Crosshair Dot Thickness"] = new("Crosshair", "Controls the thickness of the central crosshair dot.", "1 – 16 px", MeaningConfidence.Confirmed),
        ["Crosshair Circle Enabled"] = new("Crosshair", "Enables a circular reticle ring around the center.", "true / false", MeaningConfidence.Confirmed),
        ["Crosshair Circle Size"] = new("Crosshair", "Radius/diameter size of the crosshair circle.", "1 – 64 px", MeaningConfidence.Confirmed),
        ["Crosshair Outline Enabled"] = new("Crosshair", "Draws a dark outline around crosshair elements for contrast.", "true / false", MeaningConfidence.Confirmed),
        ["Crosshair Hitmarker Enabled"] = new("Crosshair", "Displays a hitmarker indicator on target impact.", "true / false", MeaningConfidence.Confirmed),
    };

    public IReadOnlyList<AnalyzedConfigField> Analyze(IReadOnlyList<ParsedConfigEntry> entries)
    {
        var results = new List<AnalyzedConfigField>(entries.Count);
        foreach (var entry in entries)
        {
            if (KnownFields.TryGetValue(entry.Key, out var spec))
            {
                results.Add(BuildAnalyzed(entry, spec.Category, spec.Description, spec.Range, spec.Confidence, true));
                continue;
            }

            // Pattern-based conservative inference for structured Roblox Rivals families (Hotkeys, MobileButtons, Crosshair sub-keys)
            if (TryInferStructuredFamily(entry.Key, out string cat, out string desc, out string? range))
            {
                results.Add(BuildAnalyzed(entry, cat, desc, range, MeaningConfidence.Inferred, true));
                continue;
            }

            // Unknown key: NEVER invent an explanation!
            results.Add(BuildAnalyzed(
                entry,
                "Unknown",
                "Unrecognized configuration key. Meaning is not documented; preserved verbatim without speculation.",
                null,
                MeaningConfidence.Unknown,
                false));
        }

        return results;
    }

    private static AnalyzedConfigField BuildAnalyzed(
        ParsedConfigEntry entry,
        string category,
        string description,
        string? range,
        MeaningConfidence confidence,
        bool isKnown)
    {
        string interpreted = entry.IsNullLike
            ? "Unbound / Not Set (nil)"
            : entry.DisplayValue;

        bool? enabledState = entry.ValueType == ConfigValueType.Boolean && entry.RawValue is bool b
            ? (entry.Key.Contains("Disabled", StringComparison.OrdinalIgnoreCase) ? !b : b)
            : null;

        return new AnalyzedConfigField(
            entry.Index,
            entry.Key,
            category,
            entry.RawValue,
            entry.DisplayValue,
            interpreted,
            entry.ValueType,
            entry.IsNullLike,
            enabledState,
            description,
            range,
            confidence,
            isKnown);
    }

    private static bool TryInferStructuredFamily(string key, out string category, out string description, out string? range)
    {
        if (key.StartsWith("Hotkey MouseKeyboard", StringComparison.Ordinal))
        {
            category = "Controls";
            description = $"Mouse/Keyboard keybinding slot for action '{key["Hotkey MouseKeyboard".Length..]}'.";
            range = "KeyCode / MouseButton / nil";
            return true;
        }
        if (key.StartsWith("Hotkey Gamepad", StringComparison.Ordinal))
        {
            category = "Controls";
            description = $"Gamepad binding slot for action '{key["Hotkey Gamepad".Length..]}'.";
            range = "Gamepad Button / nil";
            return true;
        }
        if (key.StartsWith("MobileButton ", StringComparison.Ordinal))
        {
            category = "Controls";
            description = $"Touch HUD button layout property ({key["MobileButton ".Length..]}).";
            range = null;
            return true;
        }
        if (key.StartsWith("Crosshair ", StringComparison.Ordinal))
        {
            category = "Crosshair";
            description = $"Crosshair visual property '{key["Crosshair ".Length..]}'.";
            range = null;
            return true;
        }
        if (key.StartsWith("Staff Team ", StringComparison.Ordinal))
        {
            category = "Social & Account";
            description = $"Moderation/staff interface preference '{key["Staff Team ".Length..]}'.";
            range = "true / false";
            return true;
        }
        if (key.Contains("HUD", StringComparison.Ordinal) || key.StartsWith("Hotbar ", StringComparison.Ordinal) ||
            key.StartsWith("Equipped Weapon ", StringComparison.Ordinal) || key.EndsWith("Display", StringComparison.Ordinal))
        {
            category = "HUD & Interface";
            description = $"HUD layout/visibility setting for '{key}'.";
            range = null;
            return true;
        }

        category = "Unknown";
        description = string.Empty;
        range = null;
        return false;
    }
}
