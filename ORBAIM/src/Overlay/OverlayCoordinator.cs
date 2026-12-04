using ORBAIM.Core;
using ORBAIM.Storage;

namespace ORBAIM.Overlay;

/// <summary>
/// Thread-safe coordinator linking SQLite overlay storage, WindowsGameDetector,
/// Crosshair Studio live edits, and NativeOverlayWindow so the overlay operates
/// smoothly even when ORBAIM's main window is minimized or in the background.
/// </summary>
public sealed class OverlayCoordinator : IDisposable
{
    private readonly SqliteRepository _db;
    private readonly WindowsGameDetector _detector = new();
    private readonly NativeOverlayWindow _overlayWindow = new();
    private readonly object _stateLock = new();

    private IntPtr _orbaimHwnd;
    private bool _playArenaActive;
    private bool _hotkeyPaused;

    private OverlayConfiguration _config;
    private List<CrosshairPreset> _presets;
    private List<GameOverlayProfile> _games;
    private CrosshairSettings _studioCrosshair;

    private DetectedGameSnapshot _latestSnapshot = new();
    private ResolvedOverlayState _latestResolved = new();
    private List<RunningProcessWindowInfo> _runningWindows = [];

    public OverlayCoordinator(SqliteRepository db, CrosshairSettings initialStudioCrosshair)
    {
        _db = db;
        _studioCrosshair = initialStudioCrosshair;
        _config = _db.LoadOverlayConfig();
        _presets = _db.GetCrosshairPresets();
        _games = _db.GetGameOverlayProfiles();

        _overlayWindow.HotkeyTriggered += HandleHotkeyTriggered;
        _overlayWindow.PollRequested += RefreshDetectionAndOverlay;
    }

    public void Start(IntPtr orbaimHwnd)
    {
        _orbaimHwnd = orbaimHwnd;
        _overlayWindow.Start();
        _overlayWindow.UpdateHotkey(_config.Hotkey);
        RefreshDetectionAndOverlay();
    }

    public void SetPlayArenaActive(bool active)
    {
        bool changed;
        lock (_stateLock)
        {
            changed = _playArenaActive != active;
            _playArenaActive = active;
        }
        if (changed) RefreshDetectionAndOverlay();
    }

    public void NotifyStudioCrosshairChanged(CrosshairSettings studioCrosshair)
    {
        lock (_stateLock)
        {
            _studioCrosshair = studioCrosshair;
        }
        RefreshDetectionAndOverlay();
    }

    public (
        OverlayConfiguration Config,
        IReadOnlyList<CrosshairPreset> Presets,
        IReadOnlyList<GameOverlayProfile> Games,
        DetectedGameSnapshot Snapshot,
        ResolvedOverlayState Resolved,
        bool HotkeyPaused,
        bool HotkeyRegistered,
        string HotkeyStatus) GetUiSnapshot()
    {
        lock (_stateLock)
        {
            return (
                _config,
                _presets.ToList(),
                _games.ToList(),
                _latestSnapshot,
                _latestResolved,
                _hotkeyPaused,
                _overlayWindow.HotkeyRegistered,
                _overlayWindow.HotkeyStatusMessage);
        }
    }

    public IReadOnlyList<RunningProcessWindowInfo> GetRunningWindows(bool forceRefresh = false)
    {
        if (forceRefresh || _runningWindows.Count == 0)
        {
            var list = _detector.EnumerateRunningWindows(_orbaimHwnd, _overlayWindow.WindowHandle);
            lock (_stateLock)
            {
                _runningWindows = list;
            }
        }

        lock (_stateLock)
        {
            return _runningWindows.ToList();
        }
    }

    public void UpdateConfig(OverlayConfiguration nextConfig)
    {
        bool hotkeyChanged;
        lock (_stateLock)
        {
            hotkeyChanged = _config.Hotkey != nextConfig.Hotkey;
            if (!nextConfig.OverlayEnabled)
                _hotkeyPaused = false;
            _config = nextConfig;
            _db.SaveOverlayConfig(nextConfig);
        }

        if (hotkeyChanged)
            _overlayWindow.UpdateHotkey(nextConfig.Hotkey);

        RefreshDetectionAndOverlay();
    }

    public void SavePreset(CrosshairPreset preset)
    {
        _db.SaveCrosshairPreset(preset);
        ReloadCatalogAndRefresh();
    }

    public bool DeletePreset(string presetId)
    {
        bool deleted = _db.DeleteCrosshairPreset(presetId);
        if (deleted)
        {
            lock (_stateLock)
            {
                if (_config.DefaultPresetId == presetId)
                {
                    _config = _config with { DefaultPresetId = "preset_orbaim_indigo" };
                    _db.SaveOverlayConfig(_config);
                }
            }
            ReloadCatalogAndRefresh();
        }
        return deleted;
    }

    public void SaveGameProfile(GameOverlayProfile profile)
    {
        _db.SaveGameOverlayProfile(profile);
        ReloadCatalogAndRefresh();
    }

    public void ResetGameProfile(string gameId)
    {
        _db.ResetGameOverlayProfile(gameId);
        ReloadCatalogAndRefresh();
    }

    public bool DeleteCustomGame(string gameId)
    {
        bool deleted = _db.DeleteGameOverlayProfile(gameId);
        if (deleted)
        {
            lock (_stateLock)
            {
                if (_config.ManualGameId == gameId)
                {
                    _config = _config with { ManualGameId = null };
                    _db.SaveOverlayConfig(_config);
                }
            }
            ReloadCatalogAndRefresh();
        }
        return deleted;
    }

    public (int ImportedPresets, int ImportedGames) ImportBundle(OverlayExportBundle bundle)
    {
        int pCount = 0;
        int gCount = 0;

        foreach (var preset in bundle.Presets)
        {
            if (string.IsNullOrWhiteSpace(preset.Name)) continue;
            string safeId = preset.IsBuiltIn ? $"custom_{preset.Id}" : preset.Id;
            _db.SaveCrosshairPreset(preset with { Id = safeId, IsBuiltIn = false });
            pCount++;
        }

        foreach (var game in bundle.GameProfiles)
        {
            if (string.IsNullOrWhiteSpace(game.DisplayName) || game.ProcessNames.Length == 0) continue;
            _db.SaveGameOverlayProfile(game);
            gCount++;
        }

        ReloadCatalogAndRefresh();
        return (pCount, gCount);
    }

    public void ToggleOverlayFromHotkey() => HandleHotkeyTriggered();

    private void HandleHotkeyTriggered()
    {
        lock (_stateLock)
        {
            if (!_config.OverlayEnabled)
            {
                _config = _config with { OverlayEnabled = true };
                _hotkeyPaused = false;
                _db.SaveOverlayConfig(_config);
            }
            else
            {
                _hotkeyPaused = !_hotkeyPaused;
            }
        }
        RefreshDetectionAndOverlay();
    }

    private void ReloadCatalogAndRefresh()
    {
        var presets = _db.GetCrosshairPresets();
        var games = _db.GetGameOverlayProfiles();
        lock (_stateLock)
        {
            _presets = presets;
            _games = games;
        }
        RefreshDetectionAndOverlay();
    }

    public void RefreshDetectionAndOverlay()
    {
        OverlayConfiguration cfg;
        List<CrosshairPreset> presets;
        List<GameOverlayProfile> games;
        CrosshairSettings studio;
        bool hotkeyPaused;
        bool playActive;

        lock (_stateLock)
        {
            cfg = _config;
            presets = _presets;
            games = _games;
            studio = _studioCrosshair;
            hotkeyPaused = _hotkeyPaused;
            playActive = _playArenaActive;
        }

        var snapshot = _detector.Detect(games, cfg, _orbaimHwnd, _overlayWindow.WindowHandle);
        var resolved = OverlayProfileResolver.Resolve(cfg, presets, games, snapshot, studio, hotkeyPaused, playActive);

        lock (_stateLock)
        {
            _latestSnapshot = snapshot;
            _latestResolved = resolved;
        }

        _overlayWindow.ApplyState(
            resolved.ShouldDisplayOverlay,
            resolved.TargetCenterX,
            resolved.TargetCenterY,
            resolved.DpiScale,
            resolved.Crosshair,
            cfg.Hotkey);
    }

    public void Dispose()
    {
        _overlayWindow.HotkeyTriggered -= HandleHotkeyTriggered;
        _overlayWindow.PollRequested -= RefreshDetectionAndOverlay;
        _overlayWindow.Dispose();
    }
}
