using System.Text.Json;
using ORBAIM.Core;

namespace ORBAIM.Overlay;

/// <summary>
/// Pure, deterministic state resolver for matching games, selecting per-game vs default
/// crosshair profiles, enforcing anti-cheat blocking rules, and centering on viewports.
/// </summary>
public static class OverlayProfileResolver
{
    public static GameOverlayProfile? MatchGame(
        string? processName,
        string? windowTitle,
        IReadOnlyList<GameOverlayProfile> catalog)
    {
        if (catalog.Count == 0) return null;

        string cleanProc = NormalizeProcessName(processName);
        string title = windowTitle?.Trim() ?? string.Empty;

        // 1. Exact executable/process name match (excluding generic UWP host wrappers first)
        if (!string.IsNullOrEmpty(cleanProc))
        {
            foreach (var game in catalog)
            {
                if (game.ProcessNames.Any(p => string.Equals(NormalizeProcessName(p), cleanProc, StringComparison.OrdinalIgnoreCase)))
                {
                    // If UWP wrapper like Windows10Universal, confirm title hint when hints exist
                    if (string.Equals(cleanProc, "windows10universal", StringComparison.OrdinalIgnoreCase) &&
                        game.WindowTitleHints.Length > 0 &&
                        !game.WindowTitleHints.Any(h => title.Contains(h, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }
                    return game;
                }
            }
        }

        // 2. Fallback window title hint match (helps UWP ApplicationFrameHost or renamed launchers)
        if (!string.IsNullOrEmpty(title))
        {
            foreach (var game in catalog)
            {
                if (game.WindowTitleHints.Length > 0 &&
                    game.WindowTitleHints.Any(h => !string.IsNullOrWhiteSpace(h) && title.Contains(h, StringComparison.OrdinalIgnoreCase)))
                {
                    return game;
                }
            }
        }

        return null;
    }

    public static string NormalizeProcessName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return string.Empty;
        string clean = Path.GetFileName(name.Trim());
        if (clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            clean = clean[..^4];
        return clean.Trim();
    }

    public static ResolvedOverlayState Resolve(
        OverlayConfiguration config,
        IReadOnlyList<CrosshairPreset> presets,
        IReadOnlyList<GameOverlayProfile> games,
        DetectedGameSnapshot snapshot,
        CrosshairSettings studioCrosshair,
        bool hotkeyPaused,
        bool orbaimPlayArenaActive)
    {
        var defaultPreset = presets.FirstOrDefault(p => p.Id == config.DefaultPresetId)
            ?? presets.FirstOrDefault();

        // Base default crosshair: if Studio Live bind is enabled, use live Studio crosshair; otherwise saved default preset
        CrosshairSettings defaultCrosshair = config.BindStudioLiveToOverlay
            ? studioCrosshair
            : (defaultPreset?.Crosshair ?? studioCrosshair);
        string defaultLabel = config.BindStudioLiveToOverlay
            ? "Studio Live Crosshair"
            : (defaultPreset?.Name ?? "ORBAIM Default");

        GameOverlayProfile? effectiveGame = config.DisplayScope == OverlayDisplayScope.ManualGameLock && !string.IsNullOrWhiteSpace(config.ManualGameId)
            ? games.FirstOrDefault(g => g.Id == config.ManualGameId) ?? snapshot.MatchedGame
            : snapshot.MatchedGame;

        // Resolve crosshair for the active game when auto-switch (or manual game lock) applies
        CrosshairSettings resolvedCrosshair = defaultCrosshair;
        string activeLabel = defaultLabel;

        if (effectiveGame is not null && (config.AutoSwitchProfiles || config.DisplayScope == OverlayDisplayScope.ManualGameLock))
        {
            if (effectiveGame.CustomCrosshair is not null)
            {
                resolvedCrosshair = effectiveGame.CustomCrosshair;
                activeLabel = $"{effectiveGame.DisplayName} (Custom)";
            }
            else if (!string.IsNullOrWhiteSpace(effectiveGame.AssignedPresetId))
            {
                var preset = presets.FirstOrDefault(p => p.Id == effectiveGame.AssignedPresetId);
                if (preset is not null)
                {
                    resolvedCrosshair = preset.Crosshair;
                    activeLabel = preset.Name;
                }
            }
        }

        // Security & Anti-Cheat Gate: NEVER render over Blocked games!
        if (effectiveGame is not null && effectiveGame.Compatibility == OverlayCompatibility.Blocked)
        {
            return new ResolvedOverlayState
            {
                ShouldDisplayOverlay = false,
                IsBlockedByAntiCheat = true,
                ActiveProfileLabel = activeLabel,
                DetectionStatus = $"Blocked ({effectiveGame.DisplayName})",
                WarningMessage = effectiveGame.CompatibilityNote,
                Crosshair = resolvedCrosshair,
                EffectiveGame = effectiveGame,
                TargetCenterX = snapshot.MonitorLeft + snapshot.MonitorWidth / 2,
                TargetCenterY = snapshot.MonitorTop + snapshot.MonitorHeight / 2,
                DpiScale = config.ScaleWithMonitorDpi ? Math.Clamp(snapshot.MonitorDpi / 96f, 0.75f, 3.0f) : 1f
            };
        }

        // Compute viewport center accurately (client center if target game rect is valid, else monitor center)
        bool hasValidClientRect = snapshot.ClientWidth >= 100 && snapshot.ClientHeight >= 100 && !snapshot.IsTargetMinimized;
        int centerX = hasValidClientRect && effectiveGame is not null && !snapshot.IsOrbaimForeground
            ? snapshot.ClientLeft + snapshot.ClientWidth / 2
            : snapshot.MonitorLeft + snapshot.MonitorWidth / 2;
        int centerY = hasValidClientRect && effectiveGame is not null && !snapshot.IsOrbaimForeground
            ? snapshot.ClientTop + snapshot.ClientHeight / 2
            : snapshot.MonitorTop + snapshot.MonitorHeight / 2;

        float dpiScale = config.ScaleWithMonitorDpi
            ? Math.Clamp(snapshot.MonitorDpi / 96f, 0.75f, 3.0f)
            : 1f;

        if (orbaimPlayArenaActive)
        {
            return new ResolvedOverlayState
            {
                ShouldDisplayOverlay = false,
                IsBlockedByAntiCheat = false,
                ActiveProfileLabel = activeLabel,
                DetectionStatus = "Paused (ORBAIM Aim Arena Active)",
                Crosshair = resolvedCrosshair,
                EffectiveGame = effectiveGame,
                TargetCenterX = centerX,
                TargetCenterY = centerY,
                DpiScale = dpiScale
            };
        }

        if (!config.OverlayEnabled || hotkeyPaused || !resolvedCrosshair.Enabled)
        {
            string status = !config.OverlayEnabled
                ? "Overlay Disabled"
                : hotkeyPaused
                    ? $"Paused via Hotkey ({config.Hotkey.FormatDisplay()})"
                    : "Crosshair Hidden";
            return new ResolvedOverlayState
            {
                ShouldDisplayOverlay = false,
                IsBlockedByAntiCheat = false,
                ActiveProfileLabel = activeLabel,
                DetectionStatus = status,
                Crosshair = resolvedCrosshair,
                EffectiveGame = effectiveGame,
                TargetCenterX = centerX,
                TargetCenterY = centerY,
                DpiScale = dpiScale
            };
        }

        bool perGameAllowed = effectiveGame is null || effectiveGame.OverlayEnabledForGame;
        bool shouldShow;
        string detectionStatus;
        string? warning = effectiveGame?.Compatibility == OverlayCompatibility.Limited
            ? effectiveGame.CompatibilityNote
            : null;

        switch (config.DisplayScope)
        {
            case OverlayDisplayScope.AlwaysOnActiveMonitor:
                shouldShow = perGameAllowed && !(config.HideWhenGameMinimizedOrBackground && snapshot.IsTargetMinimized && effectiveGame is not null);
                detectionStatus = effectiveGame is not null
                    ? $"Active: {effectiveGame.DisplayName}"
                    : "Active on Desktop / Monitor";
                break;

            case OverlayDisplayScope.ManualGameLock:
                bool manualRunning = snapshot.MatchedGame is not null && !snapshot.IsTargetMinimized;
                shouldShow = perGameAllowed && manualRunning && (!config.HideWhenGameMinimizedOrBackground || !snapshot.IsOrbaimForeground);
                detectionStatus = effectiveGame is null
                    ? "Manual Mode (Select Game)"
                    : manualRunning
                        ? $"Locked: {effectiveGame.DisplayName}"
                        : $"Waiting for {effectiveGame.DisplayName}...";
                break;

            case OverlayDisplayScope.AutoDetectedGames:
            default:
                bool autoActive = effectiveGame is not null
                    && perGameAllowed
                    && !snapshot.IsTargetMinimized
                    && (!config.HideWhenGameMinimizedOrBackground || !snapshot.IsOrbaimForeground);
                shouldShow = autoActive;
                detectionStatus = effectiveGame is not null
                    ? (snapshot.IsTargetMinimized
                        ? $"{effectiveGame.DisplayName} Minimized (Hidden)"
                        : snapshot.IsOrbaimForeground
                            ? $"Detected {effectiveGame.DisplayName} (Alt-Tabbed)"
                            : $"Detected: {effectiveGame.DisplayName}")
                    : "Scanning for supported games...";
                break;
        }

        return new ResolvedOverlayState
        {
            ShouldDisplayOverlay = shouldShow,
            IsBlockedByAntiCheat = false,
            ActiveProfileLabel = activeLabel,
            DetectionStatus = detectionStatus,
            WarningMessage = warning,
            Crosshair = resolvedCrosshair,
            EffectiveGame = effectiveGame,
            TargetCenterX = centerX,
            TargetCenterY = centerY,
            DpiScale = dpiScale
        };
    }

    public static OverlayExportBundle CreateExportBundle(
        OverlayConfiguration config,
        IReadOnlyList<CrosshairPreset> presets,
        IReadOnlyList<GameOverlayProfile> games) =>
        new()
        {
            SchemaVersion = 1,
            ExportedAtUtc = DateTime.UtcNow.ToString("O"),
            DefaultPresetId = config.DefaultPresetId,
            Presets = presets.ToList(),
            GameProfiles = games.ToList()
        };

    public static OverlayExportBundle? ParseImportBundle(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var bundle = JsonSerializer.Deserialize<OverlayExportBundle>(json);
            if (bundle is not null && (bundle.Presets.Count > 0 || bundle.GameProfiles.Count > 0))
                return bundle;

            // Also support importing a single CrosshairPreset or single CrosshairSettings JSON
            var singlePreset = JsonSerializer.Deserialize<CrosshairPreset>(json);
            if (singlePreset is not null && !string.IsNullOrWhiteSpace(singlePreset.Name))
            {
                return new OverlayExportBundle
                {
                    Presets = [singlePreset with { IsBuiltIn = false }]
                };
            }
        }
        catch
        {
            return null;
        }
        return null;
    }
}
