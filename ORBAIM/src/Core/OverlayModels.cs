namespace ORBAIM.Core;

public enum OverlayCompatibility
{
    Supported,
    Limited,
    Blocked
}

public enum OverlayDisplayScope
{
    AutoDetectedGames,
    AlwaysOnActiveMonitor,
    ManualGameLock
}

public sealed record OverlayHotkeyConfig
{
    public uint VirtualKey { get; init; } = 0x77; // VK_F8
    public bool Ctrl { get; init; } = false;
    public bool Alt { get; init; } = false;
    public bool Shift { get; init; } = false;
    public string KeyLabel { get; init; } = "F8";

    public string FormatDisplay()
    {
        var parts = new List<string>(4);
        if (Ctrl) parts.Add("Ctrl");
        if (Alt) parts.Add("Alt");
        if (Shift) parts.Add("Shift");
        parts.Add(string.IsNullOrWhiteSpace(KeyLabel) ? $"0x{VirtualKey:X2}" : KeyLabel);
        return string.Join(" + ", parts);
    }
}

public sealed record CrosshairPreset
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = "Untitled Preset";
    public string Description { get; init; } = string.Empty;
    public bool IsBuiltIn { get; init; }
    public CrosshairSettings Crosshair { get; init; } = new();
    public string UpdatedAtUtc { get; init; } = DateTime.UtcNow.ToString("O");
}

public sealed record GameOverlayProfile
{
    public string Id { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string[] ProcessNames { get; init; } = [];
    public string[] WindowTitleHints { get; init; } = [];
    public string ExecutablePath { get; init; } = string.Empty;
    public OverlayCompatibility Compatibility { get; init; } = OverlayCompatibility.Limited;
    public string CompatibilityNote { get; init; } = string.Empty;
    public string? AssignedPresetId { get; init; }
    public CrosshairSettings? CustomCrosshair { get; init; }
    public bool OverlayEnabledForGame { get; init; } = true;
    public bool IsBuiltIn { get; init; }
    public string? DefaultPresetId { get; init; }
    public string UpdatedAtUtc { get; init; } = DateTime.UtcNow.ToString("O");
}

public sealed record OverlayConfiguration
{
    public bool OverlayEnabled { get; init; } = false;
    public bool AutoSwitchProfiles { get; init; } = true;
    public bool ScaleWithMonitorDpi { get; init; } = true;
    public bool HideWhenGameMinimizedOrBackground { get; init; } = true;
    public bool BindStudioLiveToOverlay { get; init; } = true;
    public OverlayDisplayScope DisplayScope { get; init; } = OverlayDisplayScope.AutoDetectedGames;
    public string? ManualGameId { get; init; }
    public string DefaultPresetId { get; init; } = "preset_orbaim_indigo";
    public OverlayHotkeyConfig Hotkey { get; init; } = new();
    public string PreviewBackground { get; init; } = "Dark Arena";
}

public sealed record DetectedGameSnapshot
{
    public bool HasForegroundWindow { get; init; }
    public bool IsOrbaimForeground { get; init; }
    public IntPtr WindowHandle { get; init; }
    public int ProcessId { get; init; }
    public string ProcessName { get; init; } = string.Empty;
    public string WindowTitle { get; init; } = string.Empty;
    public string ExecutablePath { get; init; } = string.Empty;
    public GameOverlayProfile? MatchedGame { get; init; }
    public bool IsManualSelection { get; init; }
    public bool IsTargetMinimized { get; init; }
    public bool IsBorderlessOrFullscreenRect { get; init; }
    public int ClientLeft { get; init; }
    public int ClientTop { get; init; }
    public int ClientWidth { get; init; }
    public int ClientHeight { get; init; }
    public uint MonitorDpi { get; init; } = 96;
    public int MonitorLeft { get; init; }
    public int MonitorTop { get; init; }
    public int MonitorWidth { get; init; } = 1920;
    public int MonitorHeight { get; init; } = 1080;
    public string StatusMessage { get; init; } = "Scanning foreground windows...";
}

public sealed record RunningProcessWindowInfo(
    int ProcessId,
    string ProcessName,
    string WindowTitle,
    string ExecutablePath,
    IntPtr WindowHandle);

public sealed record OverlayExportBundle
{
    public int SchemaVersion { get; init; } = 1;
    public string ExportedAtUtc { get; init; } = DateTime.UtcNow.ToString("O");
    public string DefaultPresetId { get; init; } = "preset_orbaim_indigo";
    public List<CrosshairPreset> Presets { get; init; } = [];
    public List<GameOverlayProfile> GameProfiles { get; init; } = [];
}

public sealed record ResolvedOverlayState
{
    public bool ShouldDisplayOverlay { get; init; }
    public bool IsBlockedByAntiCheat { get; init; }
    public string ActiveProfileLabel { get; init; } = "Default";
    public string DetectionStatus { get; init; } = "Idle";
    public string? WarningMessage { get; init; }
    public CrosshairSettings Crosshair { get; init; } = new();
    public GameOverlayProfile? EffectiveGame { get; init; }
    public int TargetCenterX { get; init; }
    public int TargetCenterY { get; init; }
    public float DpiScale { get; init; } = 1f;
}
