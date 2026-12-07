using System.Globalization;
using System.Numerics;

namespace ORBAIM.Core;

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

public sealed record CrosshairSettings
{
    public bool Enabled { get; init; } = true;
    public string Shape { get; init; } = "Classic";
    public float Scale { get; init; } = 1.0f;
    public float Opacity { get; init; } = 1.0f;
    public bool DotEnabled { get; init; } = true;
    public float DotSize { get; init; } = 3f;
    public string DotColor { get; init; } = "#FFFFFF";
    public bool BarsEnabled { get; init; } = true;
    public bool HorizontalLinesEnabled { get; init; } = true;
    public bool VerticalLinesEnabled { get; init; } = true;
    public float BarLength { get; init; } = 7f;
    public float BarThickness { get; init; } = 2f;
    public float BarGap { get; init; } = 4f;
    public string BarColor { get; init; } = "#818CF8";
    public bool CircleEnabled { get; init; } = false;
    public float CircleSize { get; init; } = 16f;
    public float CircleThickness { get; init; } = 1.5f;
    public bool OutlineEnabled { get; init; } = true;
    public float OutlineThickness { get; init; } = 1.0f;
    public float OutlineOpacity { get; init; } = 0.92f;
    public bool HitmarkerEnabled { get; init; } = true;
    public bool DynamicMode { get; init; } = false;
    public float DynamicSpread { get; init; } = 4f;
    public float OffsetX { get; init; } = 0f;
    public float OffsetY { get; init; } = 0f;
}

public enum AdsActivationButton
{
    RightMouseButton,
    MouseSideButton1,
    MouseSideButton2,
    LeftShift
}

public enum AdsActivationMode
{
    Hold,
    Toggle
}

public enum CloseButtonBehavior
{
    MinimizeToTray,
    ExitApplication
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

public sealed record WeaponViewmodelSettings
{
    public bool ShowWeapon { get; init; } = true;
    public TrainingWeaponKind WeaponKind { get; init; } = TrainingWeaponKind.AssaultRifle;
    public bool AutoMatchScenario { get; init; } = true;
    public bool LeftHanded { get; init; } = false;
}

public sealed record MovementSettings
{
    public string MoveForwardKey { get; init; } = "W";
    public string MoveBackwardKey { get; init; } = "S";
    public string MoveLeftKey { get; init; } = "A";
    public string MoveRightKey { get; init; } = "D";
    public string SlideKey { get; init; } = "LeftControl";
    public string AlternateSlideKey { get; init; } = "C";
    public string JumpKey { get; init; } = "Space";
    public float MoveSpeed { get; init; } = 7.4f;
    public float SlideBoostSpeed { get; init; } = 14.2f;
    public bool EasySlide { get; init; } = true;
    public bool ToggleSlide { get; init; } = false;
    public bool AutoSprint { get; init; } = true;
}

public sealed record OnlineRankSettings
{
    public string PlayerHandle { get; init; } = "ORBAIM_Player";
    public string LeaderboardEndpointUrl { get; init; } = string.Empty;
    public bool AutoSyncArchnemesis { get; init; } = true;
}

public sealed record AdsSettings
{
    public bool Enabled { get; init; } = true;
    public AdsActivationButton ActivationButton { get; init; } = AdsActivationButton.RightMouseButton;
    public AdsActivationMode Mode { get; init; } = AdsActivationMode.Hold;
    public float SensitivityMultiplier { get; init; } = 0.70f;
    public float FovMultiplier { get; init; } = 0.78f;
    public float TransitionSpeed { get; init; } = 16.0f;
}

public sealed record SystemTraySettings
{
    public bool MinimizeToTray { get; init; } = true;
    public bool StartMinimizedToTray { get; init; } = false;
    public CloseButtonBehavior CloseBehavior { get; init; } = CloseButtonBehavior.MinimizeToTray;
}

public sealed record UserSettings
{
    public double Sensitivity { get; init; } = 0.95;
    public double SensitivityX { get; init; } = 1.0;
    public double SensitivityY { get; init; } = 1.0;
    public bool InvertX { get; init; } = false;
    public bool InvertY { get; init; } = false;
    public int Dpi { get; init; } = 800;
    public float Fov { get; init; } = 103f;
    public int FpsLimit { get; init; } = 240;
    public bool VSync { get; init; } = false;
    public string DisplayMode { get; init; } = "Borderless Windowed";
    public string Resolution { get; init; } = "1920x1080";
    public string GraphicsQuality { get; init; } = "High";
    public float MasterVolume { get; init; } = 0.65f;
    public string AccentPreset { get; init; } = "Indigo";
    public bool AutoCheckForUpdates { get; init; } = true;
    public bool IncludeBetaUpdates { get; init; } = false;
    public string SelectedMapId { get; init; } = "Auto";
    public SessionPlayMode PlayMode { get; init; } = SessionPlayMode.Ranked;
    public string ActiveConfigProfileName { get; init; } = string.Empty;
    public CrosshairSettings Crosshair { get; init; } = new();
    public AdsSettings Ads { get; init; } = new();
    public WeaponViewmodelSettings Weapon { get; init; } = new();
    public MovementSettings Movement { get; init; } = new();
    public SystemTraySettings SystemTray { get; init; } = new();
    public OnlineRankSettings OnlineRank { get; init; } = new();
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

public static class ColorUtils
{
    public static Vector4 FromHex(string? hex, float alpha = 1f)
    {
        if (string.IsNullOrWhiteSpace(hex)) return new Vector4(1f, 1f, 1f, alpha);
        string clean = hex.Trim().TrimStart('#');
        if (clean.Length == 3)
        {
            clean = $"{clean[0]}{clean[0]}{clean[1]}{clean[1]}{clean[2]}{clean[2]}";
        }
        if (clean.Length != 6) return new Vector4(1f, 1f, 1f, alpha);

        if (byte.TryParse(clean.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte r) &&
            byte.TryParse(clean.AsSpan(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte g) &&
            byte.TryParse(clean.AsSpan(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
        {
            return new Vector4(r / 255f, g / 255f, b / 255f, alpha);
        }
        return new Vector4(1f, 1f, 1f, alpha);
    }

    public static string ToHex(Vector3 rgb)
    {
        byte r = (byte)Math.Clamp((int)MathF.Round(rgb.X * 255f), 0, 255);
        byte g = (byte)Math.Clamp((int)MathF.Round(rgb.Y * 255f), 0, 255);
        byte b = (byte)Math.Clamp((int)MathF.Round(rgb.Z * 255f), 0, 255);
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    public static Vector3 ToVector3(string? hex)
    {
        var v4 = FromHex(hex);
        return new Vector3(v4.X, v4.Y, v4.Z);
    }
}
