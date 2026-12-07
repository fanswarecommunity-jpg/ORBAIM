using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using ImGuiNET;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Common.Input;
using OpenTK.Windowing.Desktop;
using OpenTK.Windowing.GraphicsLibraryFramework;
using ORBAIM.Audio;
using ORBAIM.Configuration;
using ORBAIM.Configuration.Parsing;
using ORBAIM.Core;
using ORBAIM.Graphics;
using ORBAIM.Input;
using ORBAIM.Overlay;
using ORBAIM.Platform;
using ORBAIM.Scenarios;
using ORBAIM.Security;
using ORBAIM.Storage;
using ORBAIM.Training;
using ORBAIM.UI.Views;
using NumVec2 = System.Numerics.Vector2;
using NumVec4 = System.Numerics.Vector4;

namespace ORBAIM.UI;

public sealed class OrbaimWindow : GameWindow
{
    private const int SW_HIDE = 0;
    private const int SW_SHOWMAXIMIZED = 3;
    private const int SW_RESTORE = 9;

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    private readonly SqliteRepository _db;
    private readonly TrainingEngine _engine = new();
    private readonly AdsController _adsController = new();
    private readonly HighPrecisionTimer _timer = new();
    private readonly RawInputManager _rawInput = new();
    private readonly NativeSoundEngine _sound = new();
    private readonly NativeTrayService _trayService = new();
    private readonly ConcurrentQueue<Action> _pendingUiActions = new();

    private readonly TrainingView _trainingView = new();
    private readonly RankedView _rankedView = new();
    private readonly CrosshairOverlayView _crosshairOverlayView = new();
    private readonly ConfigurationLabView _configLabView = new();
    private readonly StatisticsView _statisticsView = new();
    private readonly LeaderboardsView _leaderboardsView = new();
    private readonly SettingsView _settingsView;
    private readonly OverlayCoordinator _overlayCoordinator;
    private readonly AutoUpdaterService _autoUpdater = new();
    private readonly OnlineRankService _onlineRank = new();
    private readonly AppIconHelper _iconHelper = new();

    private ArenaSceneRenderer? _arenaRenderer;
    private ImGuiController? _imgui;
    private IntPtr _hwnd;

    private UserSettings _settings;
    private NavSection _activeNav = NavSection.Home;
    private PlayPhase _playPhase = PlayPhase.Ready;
    private ScenarioConfig _selectedScenario = ScenarioPresets.All[0];
    private AdsFrameOutput _adsState;
    private RankedProfile _rankedProfile = new();
    private EloMatchOutcome? _lastEloOutcome;
    private AntiCheatReport _lastAntiCheatReport = AntiCheatMonitor.CreateCleanBaseline();

    private List<TrainingSessionRecord> _sessions = [];
    private List<TrainingSessionRecord> _topRuns = [];
    private List<ScenarioBestSummary> _scenarioBests = [];
    private List<SavedProfileRecord> _profiles = [];

    private OpenTK.Mathematics.Vector2 _lastMousePos;
    private bool _hasLastMouse;
    private bool _isDraggingTitleBar;
    private OpenTK.Mathematics.Vector2 _dragStartMouse;
    private float _frameDelta = 1f / 60f;
    private float _smoothedFps = 60f;
    private float _smoothedFrameMs = 16.7f;

    // System Tray & Restore Geometry State
    private OpenTK.Mathematics.Vector2i _savedLocation;
    private OpenTK.Mathematics.Vector2i _savedSize = new(1440, 900);
    private bool _wasMaximizedBeforeTray;
    private bool _hiddenToTray;
    private bool _trayBalloonShownOnce;
    private bool _forceExit;
    private bool _lastTrayOverlayEnabled;
    private bool _lastTrayWindowVisible = true;

    public OrbaimWindow(GameWindowSettings gwSettings, NativeWindowSettings nwSettings, SqliteRepository db)
        : base(gwSettings, nwSettings)
    {
        _db = db;
        _settings = _db.LoadSettings();
        _autoUpdater.SetIncludeBetaUpdates(_settings.IncludeBetaUpdates);
        _settingsView = new SettingsView(_settings);
        _overlayCoordinator = new OverlayCoordinator(_db, _settings.Crosshair);
        RefreshCachedData();
        _lastAntiCheatReport = AntiCheatMonitor.CreateCleanBaseline(_db.IsRankedIntegrityValid());
        TryApplyRuntimeWindowIcon();
    }

    protected override void OnLoad()
    {
        base.OnLoad();
        GL.ClearColor(0.027f, 0.035f, 0.055f, 1.0f);
        GL.Enable(EnableCap.DepthTest);

        string shaderRoot = Path.Combine(AppContext.BaseDirectory, "Shaders");
        _arenaRenderer = new ArenaSceneRenderer(shaderRoot);
        _imgui = new ImGuiController(ClientSize.X, ClientSize.Y);
        ThemePalette.SetRankBadgeAtlas(_imgui.RankBadgeAtlasTextureId, _imgui.RankBadgeAtlas);
        ThemePalette.ApplyStyle(_settings.AccentPreset);

        unsafe
        {
            if (OperatingSystem.IsWindows())
            {
                _hwnd = GLFW.GetWin32Window(WindowPtr);
                if (_hwnd != IntPtr.Zero)
                    _rawInput.Register(_hwnd);
            }
        }

        ApplySettings(_settings, applyWindowGeometry: true);
        TryApplyRuntimeWindowIcon();
        _iconHelper.ApplyToWin32Window(_hwnd);

        _savedLocation = Location;
        _savedSize = ClientSize;
        _overlayCoordinator.Start(_hwnd);

        _trayService.OpenRequested += () => _pendingUiActions.Enqueue(RestoreFromTray);
        _trayService.ShowHideRequested += () => _pendingUiActions.Enqueue(ToggleTrayVisibility);
        _trayService.ToggleOverlayRequested += () => _pendingUiActions.Enqueue(ToggleOverlayFromTray);
        _trayService.SettingsRequested += () => _pendingUiActions.Enqueue(() =>
        {
            RestoreFromTray();
            NavigateTo(NavSection.Settings);
        });
        _trayService.ExitRequested += () => _pendingUiActions.Enqueue(ForceExitApplication);

        _trayService.Start(_iconHelper.GetTrayIconHandle());
        SyncTrayState(force: true);

        _engine.HitOccurred += destroyed => _sound.PlayHit(destroyed);
        _engine.MissOccurred += () => _sound.PlayMiss();
        _engine.SlideOccurred += () => _sound.PlaySlide();
        _engine.PlayerDamaged += () => _sound.PlayDamage();
        _engine.SessionCompleted += HandleSessionCompleted;
        var initialMap = ArenaMapCatalog.ResolveForScenario(_selectedScenario, _settings.SelectedMapId);
        _engine.PreparePreview(_selectedScenario, initialMap.Id);

        if (_settings.AutoCheckForUpdates)
        {
            _autoUpdater.CheckForUpdatesAsync();
        }

        if (_settings.OnlineRank.AutoSyncArchnemesis)
        {
            TriggerOnlineRefresh();
        }

        if (_settings.SystemTray.StartMinimizedToTray && OperatingSystem.IsWindows())
        {
            HideToTray(showBalloon: false);
        }
    }

    protected override void OnUpdateFrame(FrameEventArgs args)
    {
        base.OnUpdateFrame(args);

        while (_pendingUiActions.TryDequeue(out var action))
        {
            action();
        }

        if (WindowState == WindowState.Minimized)
        {
            if (_settings.SystemTray.MinimizeToTray && OperatingSystem.IsWindows() && !_hiddenToTray)
            {
                HideToTray(showBalloon: true);
            }
            Thread.Sleep(25);
            return;
        }

        if (_hiddenToTray || !IsVisible)
        {
            Thread.Sleep(25);
            return;
        }

        _frameDelta = Math.Clamp((float)_timer.StepSeconds(), 0.0001f, 0.1f);
        float instantMs = MathF.Max(0.1f, (float)args.Time * 1000f);
        float instantFps = 1000f / instantMs;
        _smoothedFrameMs = _smoothedFrameMs * 0.90f + instantMs * 0.10f;
        _smoothedFps = _smoothedFps * 0.90f + instantFps * 0.10f;

        SyncTrayState(force: false);

        if (_activeNav == NavSection.Play && _playPhase == PlayPhase.Playing)
        {
            var rawState = _rawInput.ConsumeDetailedFrameState();
            double dx = rawState.DeltaX;
            double dy = rawState.DeltaY;

            if (!_rawInput.IsRegistered)
            {
                var pos = MouseState.Position;
                if (_hasLastMouse)
                {
                    dx = pos.X - _lastMousePos.X;
                    dy = pos.Y - _lastMousePos.Y;
                }
                _lastMousePos = pos;
                _hasLastMouse = true;
            }

            (bool adsDown, bool adsJustPressed) = ReadAdsButtonState(rawState);
            _adsState = _adsController.Update(_frameDelta, _settings.Ads, adsDown, adsJustPressed);

            double xSign = _settings.InvertX ? -1.0 : 1.0;
            double ySign = _settings.InvertY ? -1.0 : 1.0;
            double effectiveSens = _settings.Sensitivity * _adsState.EffectiveSensitivityMultiplier;
            double yawDelta = MouseSensitivityConverter.DeltaToRadians((int)dx, effectiveSens * _settings.SensitivityX) * xSign;
            double pitchDelta = -MouseSensitivityConverter.DeltaToRadians((int)dy, effectiveSens * _settings.SensitivityY) * ySign;
            bool firePressed = rawState.LeftJustPressed || (!_rawInput.IsRegistered && MouseState.IsButtonPressed(MouseButton.Left));
            bool fireHeld = rawState.LeftDown || MouseState.IsButtonDown(MouseButton.Left);

            var mv = _settings.Movement;
            var activeWeapon = WeaponCatalog.ResolveForScenario(_selectedScenario, _settings.Weapon);
            bool slidePressed =
                InputBindResolver.IsBindPressed(mv.SlideKey, KeyboardState, MouseState, rawState, _rawInput.IsRegistered, Keys.LeftControl) ||
                (!string.IsNullOrWhiteSpace(mv.AlternateSlideKey) &&
                 InputBindResolver.IsBindPressed(mv.AlternateSlideKey, KeyboardState, MouseState, rawState, _rawInput.IsRegistered, Keys.Unknown));
            bool slideHeld =
                InputBindResolver.IsBindDown(mv.SlideKey, KeyboardState, MouseState, rawState, _rawInput.IsRegistered, Keys.LeftControl) ||
                (!string.IsNullOrWhiteSpace(mv.AlternateSlideKey) &&
                 InputBindResolver.IsBindDown(mv.AlternateSlideKey, KeyboardState, MouseState, rawState, _rawInput.IsRegistered, Keys.Unknown));

            var moveInput = new MoveInputState(
                Forward: InputBindResolver.IsBindDown(mv.MoveForwardKey, KeyboardState, MouseState, rawState, _rawInput.IsRegistered, Keys.W),
                Backward: InputBindResolver.IsBindDown(mv.MoveBackwardKey, KeyboardState, MouseState, rawState, _rawInput.IsRegistered, Keys.S),
                Left: InputBindResolver.IsBindDown(mv.MoveLeftKey, KeyboardState, MouseState, rawState, _rawInput.IsRegistered, Keys.A),
                Right: InputBindResolver.IsBindDown(mv.MoveRightKey, KeyboardState, MouseState, rawState, _rawInput.IsRegistered, Keys.D),
                SlidePressed: slidePressed,
                SlideHeld: slideHeld,
                JumpPressed: InputBindResolver.IsBindPressed(mv.JumpKey, KeyboardState, MouseState, rawState, _rawInput.IsRegistered, Keys.Space),
                MoveSpeed: mv.MoveSpeed,
                SlideBoostSpeed: mv.SlideBoostSpeed,
                ActiveWeapon: activeWeapon,
                EasySlide: mv.EasySlide,
                ToggleSlide: mv.ToggleSlide,
                AutoSprint: mv.AutoSprint);

            _engine.Update(_frameDelta, yawDelta, pitchDelta, firePressed, fireHeld, moveInput);
        }
        else
        {
            _adsState = _adsController.Update(_frameDelta, _settings.Ads with { Enabled = false }, inputDown: false, inputJustPressed: false);
            _engine.Update(_frameDelta, 0, 0, firePressed: false, fireHeld: false);
        }
    }

    protected override void OnRenderFrame(FrameEventArgs args)
    {
        base.OnRenderFrame(args);
        if (_hiddenToTray || !IsVisible || WindowState == WindowState.Minimized)
            return;

        int viewW = Math.Max(1, ClientSize.X);
        int viewH = Math.Max(1, ClientSize.Y);
        GL.Viewport(0, 0, viewW, viewH);
        GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

        bool allowImGuiMouse = _activeNav != NavSection.Play || _playPhase != PlayPhase.Playing;
        _imgui?.Update(this, _frameDelta, allowImGuiMouse);

        if (_imgui is not null)
        {
            if (_activeNav == NavSection.Play)
            {
                float effectiveFov = AdsController.ComputeEffectiveFov(_settings.Fov, _adsState);
                var activeMap = ArenaMapCatalog.ResolveForScenario(_selectedScenario, _settings.SelectedMapId);
                _arenaRenderer?.Render(
                    _engine,
                    viewW,
                    viewH,
                    effectiveFov,
                    _settings.GraphicsQuality,
                    _settings.AccentPreset,
                    activeMap,
                    _settings.Weapon,
                    _adsState);
                PlayView.RenderHudAndModals(
                    _imgui,
                    _engine,
                    _settings,
                    _selectedScenario,
                    _playPhase,
                    _adsState,
                    effectiveFov,
                    _smoothedFps,
                    _smoothedFrameMs,
                    viewW,
                    viewH,
                    isMaximized: WindowState == WindowState.Maximized,
                    lastEloOutcome: _lastEloOutcome,
                    onStartDrill: StartPlaySession,
                    onResume: ResumePlaySession,
                    onPause: PausePlaySession,
                    onRestart: StartPlaySession,
                    onFinishAndSave: FinishAndSavePlaySession,
                    onExitToTraining: ExitPlayToTraining,
                    onMinimizeWindow: HandleMinimizeButtonClicked,
                    onToggleMaximizeWindow: ToggleMaximizeWindow,
                    onCloseWindow: HandleCloseButtonClicked,
                    lastAntiCheatReport: _lastAntiCheatReport,
                    onMapChanged: mapId =>
                    {
                        var next = _settings with { SelectedMapId = mapId };
                        ApplySettings(next, applyWindowGeometry: false, persist: true);
                        _settingsView.SyncFromSaved(next);
                        _engine.SetActiveMap(ArenaMapCatalog.ResolveForScenario(_selectedScenario, mapId).Id);
                    },
                    onWeaponChanged: weapon =>
                    {
                        var next = _settings with { Weapon = weapon };
                        ApplySettings(next, applyWindowGeometry: false, persist: true);
                        _settingsView.SyncFromSaved(next);
                    },
                    onPlayModeChanged: playMode =>
                    {
                        var next = _settings with { PlayMode = playMode };
                        ApplySettings(next, applyWindowGeometry: false, persist: true);
                        _settingsView.SyncFromSaved(next);
                    },
                    savedProfiles: _profiles,
                    onApplySavedProfile: ApplySavedProfile,
                    onOpenConfigLab: () =>
                    {
                        _overlayCoordinator.SetPlayArenaActive(false);
                        SetPlayInputCapture(false);
                        NavigateTo(NavSection.ConfigLab);
                    });
            }
            else
            {
                RenderDesktopShell(viewW, viewH);
            }

            _imgui.Render();
        }

        SwapBuffers();
    }

    private (bool Down, bool JustPressed) ReadAdsButtonState(RawInputManager.DetailedMouseState raw)
    {
        if (!_settings.Ads.Enabled)
            return (false, false);

        return _settings.Ads.ActivationButton switch
        {
            AdsActivationButton.RightMouseButton => (
                raw.RightDown || MouseState.IsButtonDown(MouseButton.Right),
                raw.RightJustPressed || (!_rawInput.IsRegistered && MouseState.IsButtonPressed(MouseButton.Right))),
            AdsActivationButton.MouseSideButton1 => (
                raw.XButton1Down || MouseState.IsButtonDown(MouseButton.Button4),
                raw.XButton1JustPressed || (!_rawInput.IsRegistered && MouseState.IsButtonPressed(MouseButton.Button4))),
            AdsActivationButton.MouseSideButton2 => (
                raw.XButton2Down || MouseState.IsButtonDown(MouseButton.Button5),
                raw.XButton2JustPressed || (!_rawInput.IsRegistered && MouseState.IsButtonPressed(MouseButton.Button5))),
            AdsActivationButton.LeftShift => (
                KeyboardState.IsKeyDown(Keys.LeftShift),
                KeyboardState.IsKeyPressed(Keys.LeftShift)),
            _ => (false, false)
        };
    }

    private void RenderDesktopShell(int viewW, int viewH)
    {
        var ovUi = _overlayCoordinator.GetUiSnapshot();
        bool overlayActive = ovUi.Config.OverlayEnabled && !ovUi.HotkeyPaused;

        ImGui.SetNextWindowPos(NumVec2.Zero, ImGuiCond.Always);
        ImGui.SetNextWindowSize(new NumVec2(viewW, viewH), ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, NumVec2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);

        const ImGuiWindowFlags shellFlags =
            ImGuiWindowFlags.NoTitleBar |
            ImGuiWindowFlags.NoResize |
            ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.NoCollapse |
            ImGuiWindowFlags.NoBringToFrontOnFocus |
            ImGuiWindowFlags.NoScrollbar |
            ImGuiWindowFlags.NoSavedSettings;

        bool shellOpen = ImGui.Begin("##orbaim_shell", shellFlags);
        ImGui.PopStyleVar(3);

        if (shellOpen)
        {
            const float sidebarW = 260f;
            const float topbarH = 58f;
            float contentW = MathF.Max(400f, viewW - sidebarW);

            // 1. Left Navigation Sidebar
            ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 0f);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new NumVec2(16f, 16f));
            ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgSidebar);
            if (ImGui.BeginChild("##sidebar", new NumVec2(sidebarW, viewH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
            {
                var p0 = ImGui.GetWindowPos();
                var emblemCenter = new NumVec2(p0.X + 34f, p0.Y + 34f);
                ThemePalette.DrawBrandEmblem(ImGui.GetWindowDrawList(), emblemCenter, 15f, _settings.AccentPreset);

                ImGui.SetCursorPos(new NumVec2(58f, 14f));
                ImGui.BeginGroup();
                ImGui.PushFont(_imgui!.DisplayFont);
                ImGui.TextUnformatted("ORBAIM");
                ImGui.PopFont();
                ThemePalette.TextColored(ThemePalette.TextSecondary, "Esports Aim & Overlay");
                ImGui.EndGroup();

                ImGui.Dummy(new NumVec2(0, 8f));
                ImGui.Separator();
                ImGui.Spacing();

                ThemePalette.TextColored(ThemePalette.TextMuted, "TRAINING");
                RenderSidebarButton("Home", NavSection.Home);
                RenderSidebarButton("Play Arena", NavSection.Play);
                RenderSidebarButton("Scenarios", NavSection.Training);
                RenderSidebarButton("Ranked", NavSection.Ranked);

                ImGui.Spacing();
                ThemePalette.TextColored(ThemePalette.TextMuted, "TOOLS & ANALYTICS");
                RenderSidebarButton("Crosshair Overlay", NavSection.CrosshairOverlay);
                RenderSidebarButton("Configuration Lab", NavSection.ConfigLab);
                RenderSidebarButton("Statistics", NavSection.Statistics);
                RenderSidebarButton("Leaderboards", NavSection.Leaderboards);

                ImGui.Spacing();
                ThemePalette.TextColored(ThemePalette.TextMuted, "SYSTEM");
                RenderSidebarButton("Settings", NavSection.Settings);

                // Bottom Active Profile Summary Card (with Ranked Standing + Overlay State)
                const float footerH = 148f;
                float footerW = sidebarW - 32f;
                float footerY = MathF.Max(ImGui.GetCursorPosY() + 12f, viewH - (footerH + 16f));
                ImGui.SetCursorPosY(footerY);
                ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 8f);
                ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new NumVec2(14f, 12f));
                ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new NumVec2(8f, 4f));
                ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
                if (ImGui.BeginChild("##sidebar_status", new NumVec2(footerW, footerH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
                {
                    var rankInfo = RankCalculator.ResolveRank(_rankedProfile.Elo, _rankedProfile.MatchesPlayed);
                    ThemePalette.DrawTopAccentStripe(ImGui.GetWindowDrawList(), ImGui.GetWindowPos(), footerW,
                        overlayActive ? ThemePalette.Emerald : rankInfo.PrimaryColor, 2f);

                    float innerW = footerW - 28f;
                    ThemePalette.TextColored(ThemePalette.TextMuted, "RANKED & LOADOUT");
                    ThemePalette.TextWrappedColored(
                        rankInfo.AccentColor,
                        _rankedProfile.MatchesPlayed > 0 ? $"{rankInfo.DisplayName} ({_rankedProfile.Elo:N0} ELO)" : "No Rank (Uncalibrated)");
                    ImGui.TextUnformatted(ThemePalette.TrimToWidth(_selectedScenario.Name, innerW));
                    ThemePalette.TextColored(
                        ThemePalette.TextSecondary,
                        string.Format(CultureInfo.InvariantCulture, "FOV {0:F0}° · Sens {1:F2}", _settings.Fov, _settings.Sensitivity));
                    ThemePalette.TextWrappedColored(
                        overlayActive ? ThemePalette.Emerald : ThemePalette.TextMuted,
                        overlayActive ? "Overlay: Active · Tray Ready" : "Overlay: Off · Tray Ready");
                }
                ImGui.EndChild();
                ImGui.PopStyleColor();
                ImGui.PopStyleVar(3);
            }
            ImGui.EndChild();
            ImGui.PopStyleColor();
            ImGui.PopStyleVar(2);

            ImGui.SameLine(sidebarW, 0f);

            // 2. Right Workspace Column (Top Bar + Active View)
            var updaterSnap = _autoUpdater.GetSnapshot();
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new NumVec2(0f, 0f));
            ImGui.BeginGroup();
            ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 0f);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new NumVec2(24f, 12f));
            ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgSidebar);
            if (ImGui.BeginChild("##topbar", new NumVec2(contentW, topbarH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
            {
                ImGui.SetCursorPosY(19f);
                ThemePalette.TextColored(ThemePalette.TextMuted, "ORBAIM  /  ");
                ImGui.SameLine(0, 0);
                ImGui.TextUnformatted(GetNavTitle(_activeNav));

                string playCta = $"Play {_selectedScenario.Name}";
                float playBtnW = MathF.Max(150f, ImGui.CalcTextSize(playCta).X + 28f);
                float updBtnW = updaterSnap.UpdateAvailable ? 132f : 0f;
                float updGap = updaterSnap.UpdateAvailable ? 10f : 0f;
                const float winCtrlsW = 34f * 3f + 12f;
                const float ctrlsGap = 14f;
                const float rightMargin = 24f;
                float totalRightW = updBtnW + updGap + playBtnW + ctrlsGap + winCtrlsW + rightMargin;
                float rightBlockX = MathF.Max(260f, contentW - totalRightW);

                ImGui.SameLine(rightBlockX);
                if (updaterSnap.UpdateAvailable)
                {
                    ImGui.SetCursorPosY(12f);
                    if (ThemePalette.SecondaryButton($"Update {updaterSnap.LatestTag}", new NumVec2(updBtnW, 34f)))
                    {
                        _settingsView.SelectCategory(SettingsView.SettingsCategory.Updates);
                        NavigateTo(NavSection.Settings);
                    }
                    ImGui.SameLine(0, updGap);
                }

                ImGui.SetCursorPosY(12f);
                if (ThemePalette.PrimaryButton(playCta, _settings.AccentPreset, new NumVec2(playBtnW, 34f)))
                {
                    EnterPlayReady(_selectedScenario);
                }

                ImGui.SameLine(0, ctrlsGap);
                ImGui.SetCursorPosY(15f);
                ThemePalette.DrawWindowControlButtons(
                    isMaximized: WindowState == WindowState.Maximized,
                    onMinimize: HandleMinimizeButtonClicked,
                    onToggleMaximize: ToggleMaximizeWindow,
                    onClose: HandleCloseButtonClicked);

                HandleTopBarWindowDrag();
            }
            ImGui.EndChild();
            ImGui.PopStyleColor();
            ImGui.PopStyleVar(2);
            ImGui.PopStyleVar(); // restore ItemSpacing after topbar so page content keeps normal spacing

            float bodyH = MathF.Max(200f, viewH - topbarH);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, ThemePalette.PagePadding);
            if (ImGui.BeginChild("##main_content", new NumVec2(contentW, bodyH), ImGuiChildFlags.AlwaysUseWindowPadding))
            {
                var onlineSnap = _onlineRank.GetSnapshot();
                switch (_activeNav)
                {
                    case NavSection.Home:
                        HomeView.Render(
                            _imgui!,
                            _frameDelta,
                            _settings.AccentPreset,
                            _settings,
                            _rankedProfile,
                            updaterSnap,
                            _sessions,
                            _profiles,
                            overlayActive,
                            onNavigate: NavigateTo,
                            onLaunchScenario: EnterPlayReady,
                            onTriggerUpdate: () => _autoUpdater.DownloadAndLaunchAsync(() => _pendingUiActions.Enqueue(ForceExitApplication)));
                        break;

                    case NavSection.Training:
                        _trainingView.Render(
                            _imgui!,
                            _frameDelta,
                            _settings.AccentPreset,
                            ref _selectedScenario,
                            _scenarioBests,
                            onLaunchScenario: EnterPlayReady,
                            selectedMapId: _settings.SelectedMapId,
                            onMapChanged: mapId =>
                            {
                                var next = _settings with { SelectedMapId = mapId };
                                ApplySettings(next, applyWindowGeometry: false, persist: true);
                                _settingsView.SyncFromSaved(next);
                                _engine.SetActiveMap(ArenaMapCatalog.ResolveForScenario(_selectedScenario, mapId).Id);
                            },
                            weaponSettings: _settings.Weapon,
                            onWeaponChanged: weapon =>
                            {
                                var next = _settings with { Weapon = weapon };
                                ApplySettings(next, applyWindowGeometry: false, persist: true);
                                _settingsView.SyncFromSaved(next);
                            },
                            playMode: _settings.PlayMode,
                            onPlayModeChanged: playMode =>
                            {
                                var next = _settings with { PlayMode = playMode };
                                ApplySettings(next, applyWindowGeometry: false, persist: true);
                                _settingsView.SyncFromSaved(next);
                            });
                        break;

                    case NavSection.Ranked:
                        _rankedView.Render(
                            _imgui!,
                            _settings.AccentPreset,
                            _rankedProfile,
                            _sessions,
                            _selectedScenario,
                            onLaunchScenario: EnterPlayReady,
                            onResetSeason: () =>
                            {
                                _db.ResetRankedProfile();
                                RefreshCachedData();
                                _lastAntiCheatReport = AntiCheatMonitor.CreateCleanBaseline(_db.IsRankedIntegrityValid());
                                TriggerOnlineRefresh();
                            },
                            onlineSnap: onlineSnap,
                            antiCheatReport: _lastAntiCheatReport,
                            onRefreshOnline: TriggerOnlineRefresh,
                            onSubmitOnline: TriggerOnlineSubmit);
                        break;

                    case NavSection.CrosshairOverlay:
                        _crosshairOverlayView.Render(
                            _imgui!,
                            _frameDelta,
                            _settings.AccentPreset,
                            _hwnd,
                            _settings,
                            _overlayCoordinator,
                            onStudioCrosshairChanged: ch =>
                            {
                                _settings = _settings with { Crosshair = ch };
                                _settingsView.SyncFromSaved(_settings);
                                _overlayCoordinator.NotifyStudioCrosshairChanged(ch);
                                _db.SaveSettings(_settings);
                            },
                            onNavigate: NavigateTo);
                        break;

                    case NavSection.ConfigLab:
                        _configLabView.Render(
                            _imgui!,
                            _settings.AccentPreset,
                            _hwnd,
                            _db,
                            _profiles,
                            onProfilesChanged: RefreshCachedData,
                            onApplyConfig: ApplyParsedConfigProfile);
                        break;

                    case NavSection.Statistics:
                        _statisticsView.Render(
                            _imgui!,
                            _settings.AccentPreset,
                            _sessions,
                            onLaunchDefault: EnterPlayReady);
                        break;

                    case NavSection.Leaderboards:
                        _leaderboardsView.Render(
                            _imgui!,
                            _settings.AccentPreset,
                            _rankedProfile,
                            _topRuns,
                            _scenarioBests,
                            onlineSnap: onlineSnap,
                            antiCheatReport: _lastAntiCheatReport,
                            onRefreshOnline: TriggerOnlineRefresh,
                            onSubmitOnline: TriggerOnlineSubmit);
                        break;

                    case NavSection.Settings:
                        _settingsView.Render(
                            _imgui!,
                            _frameDelta,
                            onSaveSettings: next => ApplySettings(next, applyWindowGeometry: true, persist: true),
                            onLiveCrosshairChanged: ch =>
                            {
                                _settings = _settings with { Crosshair = ch };
                                _overlayCoordinator.NotifyStudioCrosshairChanged(ch);
                            },
                            presets: ovUi.Presets,
                            onSavePreset: preset => _overlayCoordinator.SavePreset(preset),
                            onOpenOverlayTab: () => NavigateTo(NavSection.CrosshairOverlay),
                            updaterSnap: updaterSnap,
                            onCheckUpdates: () => _autoUpdater.CheckForUpdatesAsync(),
                            onDownloadInstallUpdate: () => _autoUpdater.DownloadAndLaunchAsync(() => _pendingUiActions.Enqueue(ForceExitApplication)),
                            antiCheatReport: _lastAntiCheatReport,
                            rankedProfile: _rankedProfile,
                            onRefreshOnlineBoard: TriggerOnlineRefresh,
                            releaseCatalog: _autoUpdater.GetReleaseCatalogSnapshot(),
                            onFetchReleases: () => _autoUpdater.FetchAvailableReleasesAsync(),
                            onInstallSpecificRelease: rel => _autoUpdater.DownloadAndLaunchSpecificReleaseAsync(rel, () => _pendingUiActions.Enqueue(ForceExitApplication)),
                            onBetaChannelChanged: enabled =>
                            {
                                _settings = _settings with { IncludeBetaUpdates = enabled };
                                _db.SaveSettings(_settings);
                                _autoUpdater.SetIncludeBetaUpdates(enabled);
                                _autoUpdater.CheckForUpdatesAsync();
                            },
                            onLiveSettingsChanged: next => ApplySettings(next, applyWindowGeometry: false, persist: true));
                        break;
                }
            }
            ImGui.EndChild();
            ImGui.PopStyleVar();
            ImGui.EndGroup();
        }
        ImGui.End();
    }

    private void RenderSidebarButton(string label, NavSection section)
    {
        bool active = _activeNav == section;
        const float btnW = 228f;
        const float btnH = 34f;

        var cursor = ImGui.GetCursorScreenPos();
        if (ImGui.InvisibleButton($"##nav_{section}", new NumVec2(btnW, btnH)))
            NavigateTo(section);

        bool hovered = ImGui.IsItemHovered();
        float animWeight = ThemePalette.SmoothWeight($"nav_{section}", active || hovered, _frameDelta, 16f);
        var dl = ImGui.GetWindowDrawList();
        var accent = ThemePalette.AccentPrimary(_settings.AccentPreset);
        var softAccent = ThemePalette.AccentSoft(_settings.AccentPreset);

        var rMin = cursor;
        var rMax = new NumVec2(cursor.X + btnW, cursor.Y + btnH);

        if (active)
        {
            dl.AddRectFilled(rMin, rMax, ImGui.GetColorU32(new NumVec4(accent.X, accent.Y, accent.Z, 0.20f)), 5f);
            dl.AddRect(rMin, rMax, ImGui.GetColorU32(new NumVec4(accent.X, accent.Y, accent.Z, 0.55f)), 5f);
            dl.AddRectFilled(
                new NumVec2(rMin.X + 2f, rMin.Y + 6f),
                new NumVec2(rMin.X + 5f, rMax.Y - 6f),
                ImGui.GetColorU32(softAccent),
                1.5f);
        }
        else if (animWeight > 0.01f)
        {
            var hoverFill = new NumVec4(ThemePalette.BgElevated.X, ThemePalette.BgElevated.Y, ThemePalette.BgElevated.Z, animWeight * 0.95f);
            var hoverBorder = new NumVec4(ThemePalette.BorderSubtle.X, ThemePalette.BorderSubtle.Y, ThemePalette.BorderSubtle.Z, animWeight * 0.7f);
            dl.AddRectFilled(rMin, rMax, ImGui.GetColorU32(hoverFill), 5f);
            dl.AddRect(rMin, rMax, ImGui.GetColorU32(hoverBorder), 5f);
        }

        uint iconCol = ImGui.GetColorU32(active
            ? softAccent
            : ThemePalette.LerpColor(ThemePalette.TextSecondary, ThemePalette.TextPrimary, animWeight));
        uint textCol = ImGui.GetColorU32(active
            ? ThemePalette.TextPrimary
            : ThemePalette.LerpColor(ThemePalette.TextSecondary, ThemePalette.TextPrimary, animWeight));

        ThemePalette.DrawNavIcon(dl, new NumVec2(rMin.X + 20f, rMin.Y + btnH * 0.5f), 6.8f, section, iconCol);
        float textY = rMin.Y + (btnH - ImGui.GetFontSize()) * 0.5f;
        dl.AddText(new NumVec2(rMin.X + 38f, textY), textCol, label);
    }

    private void HandleTopBarWindowDrag()
    {
        if (WindowState == WindowState.Fullscreen)
        {
            _isDraggingTitleBar = false;
            return;
        }

        if (ImGui.IsWindowHovered() && !ImGui.IsAnyItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            _isDraggingTitleBar = true;
            _dragStartMouse = MouseState.Position;
        }

        if (_isDraggingTitleBar)
        {
            if (ImGui.IsMouseDown(ImGuiMouseButton.Left))
            {
                var delta = MouseState.Position - _dragStartMouse;
                if (MathF.Abs(delta.X) > 0.5f || MathF.Abs(delta.Y) > 0.5f)
                {
                    if (WindowState == WindowState.Maximized)
                        WindowState = WindowState.Normal;
                    Location = new OpenTK.Mathematics.Vector2i(
                        Location.X + (int)delta.X,
                        Location.Y + (int)delta.Y);
                }
            }
            else
            {
                _isDraggingTitleBar = false;
            }
        }
    }

    private void HandleMinimizeButtonClicked()
    {
        if (_settings.SystemTray.MinimizeToTray && OperatingSystem.IsWindows())
            HideToTray(showBalloon: true);
        else
            WindowState = WindowState.Minimized;
    }

    private void HandleCloseButtonClicked()
    {
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_forceExit && _settings.SystemTray.CloseBehavior == CloseButtonBehavior.MinimizeToTray && OperatingSystem.IsWindows())
        {
            e.Cancel = true;
            HideToTray(showBalloon: true);
            return;
        }
        base.OnClosing(e);
    }

    private void HideToTray(bool showBalloon)
    {
        if (_hiddenToTray)
            return;

        if (_activeNav == NavSection.Play && _playPhase == PlayPhase.Playing)
            PausePlaySession();

        _wasMaximizedBeforeTray = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal && ClientSize.X >= 600 && ClientSize.Y >= 400)
        {
            _savedLocation = Location;
            _savedSize = ClientSize;
        }

        _hiddenToTray = true;
        IsVisible = false;
        if (OperatingSystem.IsWindows() && _hwnd != IntPtr.Zero)
            ShowWindow(_hwnd, SW_HIDE);

        SyncTrayState(force: true);

        if (showBalloon && !_trayBalloonShownOnce)
        {
            _trayBalloonShownOnce = true;
            _trayService.ShowBalloon(
                "ORBAIM is running in the background",
                "Click the tray icon to restore ORBAIM or right-click to toggle the Crosshair Overlay.");
        }
    }

    private void RestoreFromTray()
    {
        if (!_hiddenToTray && IsVisible && WindowState != WindowState.Minimized)
        {
            if (OperatingSystem.IsWindows() && _hwnd != IntPtr.Zero)
            {
                ShowWindow(_hwnd, SW_RESTORE);
                BringWindowToTop(_hwnd);
                SetForegroundWindow(_hwnd);
            }
            return;
        }

        _hiddenToTray = false;
        IsVisible = true;
        WindowState = _wasMaximizedBeforeTray ? WindowState.Maximized : WindowState.Normal;
        if (!_wasMaximizedBeforeTray && _savedSize.X >= 600 && _savedSize.Y >= 400)
        {
            ClientSize = _savedSize;
            Location = _savedLocation;
        }

        if (OperatingSystem.IsWindows() && _hwnd != IntPtr.Zero)
        {
            ShowWindow(_hwnd, _wasMaximizedBeforeTray ? SW_SHOWMAXIMIZED : SW_RESTORE);
            BringWindowToTop(_hwnd);
            SetForegroundWindow(_hwnd);
            _iconHelper.ApplyToWin32Window(_hwnd);
        }

        SyncTrayState(force: true);
    }

    private void ToggleTrayVisibility()
    {
        if (_hiddenToTray || !IsVisible || WindowState == WindowState.Minimized)
            RestoreFromTray();
        else
            HideToTray(showBalloon: false);
    }

    private void ToggleOverlayFromTray()
    {
        _overlayCoordinator.ToggleOverlayFromHotkey();
        SyncTrayState(force: true);
    }

    private void ForceExitApplication()
    {
        _forceExit = true;
        Close();
    }

    private void SyncTrayState(bool force)
    {
        var ovUi = _overlayCoordinator.GetUiSnapshot();
        bool overlayEnabled = ovUi.Config.OverlayEnabled && !ovUi.HotkeyPaused;
        bool visible = !_hiddenToTray && IsVisible;
        if (force || overlayEnabled != _lastTrayOverlayEnabled || visible != _lastTrayWindowVisible)
        {
            _lastTrayOverlayEnabled = overlayEnabled;
            _lastTrayWindowVisible = visible;
            _trayService.UpdateState(visible, overlayEnabled);
        }
    }

    private void ToggleMaximizeWindow()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void NavigateTo(NavSection section)
    {
        if (section == NavSection.Play)
        {
            EnterPlayReady(_selectedScenario);
            return;
        }

        _activeNav = section;
        _adsController.Reset();
        _adsState = default;
        _overlayCoordinator.SetPlayArenaActive(false);
        SetPlayInputCapture(false);
        if (section == NavSection.Settings)
            _settingsView.SyncFromSaved(_settings);
        if (section is NavSection.Leaderboards or NavSection.Ranked &&
            _onlineRank.GetSnapshot().State == OnlineSyncState.Idle)
        {
            TriggerOnlineRefresh();
        }
    }

    private void EnterPlayReady(ScenarioConfig scenario)
    {
        _selectedScenario = scenario;
        _activeNav = NavSection.Play;
        _playPhase = PlayPhase.Ready;
        _lastEloOutcome = null;
        _adsController.Reset();
        _adsState = default;
        _rawInput.Reset();
        _overlayCoordinator.SetPlayArenaActive(true);
        var map = ArenaMapCatalog.ResolveForScenario(_selectedScenario, _settings.SelectedMapId);
        _engine.PreparePreview(_selectedScenario, map.Id);
        SetPlayInputCapture(false);
    }

    private void StartPlaySession()
    {
        _activeNav = NavSection.Play;
        _playPhase = PlayPhase.Playing;
        _lastEloOutcome = null;
        _adsController.Reset();
        _adsState = default;
        _rawInput.Reset();
        var map = ArenaMapCatalog.ResolveForScenario(_selectedScenario, _settings.SelectedMapId);
        _engine.Start(_selectedScenario, map.Id);
        _hasLastMouse = false;
        SetPlayInputCapture(true);
    }

    private void PausePlaySession()
    {
        if (_playPhase != PlayPhase.Playing) return;
        _engine.SetPaused(true);
        _playPhase = PlayPhase.Paused;
        _adsController.Reset();
        _adsState = default;
        SetPlayInputCapture(false);
    }

    private void ResumePlaySession()
    {
        if (_playPhase != PlayPhase.Paused) return;
        _engine.SetPaused(false);
        _playPhase = PlayPhase.Playing;
        _adsController.Reset();
        _adsState = default;
        _hasLastMouse = false;
        SetPlayInputCapture(true);
    }

    private void FinishAndSavePlaySession()
    {
        if (_playPhase is PlayPhase.Playing or PlayPhase.Paused)
        {
            _adsController.Reset();
            _adsState = default;
            _engine.FinishEarly();
        }
    }

    private void ExitPlayToTraining()
    {
        _activeNav = NavSection.Training;
        _playPhase = PlayPhase.Ready;
        _adsController.Reset();
        _adsState = default;
        _overlayCoordinator.SetPlayArenaActive(false);
        SetPlayInputCapture(false);
    }

    private void HandleSessionCompleted()
    {
        _sound.PlayComplete();
        _lastAntiCheatReport = _engine.AntiCheat.EvaluateSession(
            _engine.Metrics,
            _selectedScenario,
            _rawInput.GetInputAuthenticitySnapshot(),
            _db.IsRankedIntegrityValid());
        var (_, eloOutcome) = _db.SaveSessionWithRank(_engine.Metrics, _selectedScenario, _lastAntiCheatReport, _settings.PlayMode);
        _lastEloOutcome = eloOutcome;
        RefreshCachedData();
        if (_settings.OnlineRank.AutoSyncArchnemesis)
        {
            TriggerOnlineRefresh();
        }
        _playPhase = PlayPhase.Results;
        _adsController.Reset();
        _adsState = default;
        SetPlayInputCapture(false);
    }

    private double ComputeAverageAccuracy()
        => _sessions.Count > 0 ? Math.Round(_sessions.Average(s => s.AccuracyPercent), 1) : 100.0;

    private void TriggerOnlineRefresh()
        => _onlineRank.RefreshBoardAsync(_rankedProfile, ComputeAverageAccuracy(), _lastAntiCheatReport, _settings.OnlineRank);

    private void TriggerOnlineSubmit()
        => _onlineRank.SubmitStandingAsync(_rankedProfile, ComputeAverageAccuracy(), _lastAntiCheatReport, _settings.OnlineRank);

    private void SetPlayInputCapture(bool captured)
    {
        CursorState = captured ? CursorState.Grabbed : CursorState.Normal;
        _rawInput.SetCaptureEnabled(captured);
    }

    private void RefreshCachedData()
    {
        _rankedProfile = _db.GetRankedProfile();
        _sessions = _db.GetSessions(limit: 200);
        _topRuns = _db.GetTopRuns(limit: 50);
        _scenarioBests = _db.GetScenarioBests();
        _profiles = _db.GetSavedProfiles();
    }

    private void TryApplyRuntimeWindowIcon()
    {
        var icon = _iconHelper.LoadWindowIcon();
        if (icon is not null)
            Icon = icon;
    }

    private void ApplySettings(UserSettings next, bool applyWindowGeometry, bool persist = false)
    {
        _settings = next;
        _autoUpdater.SetIncludeBetaUpdates(next.IncludeBetaUpdates);
        _sound.SetVolume(next.MasterVolume);
        ThemePalette.ApplyStyle(next.AccentPreset);
        _overlayCoordinator.NotifyStudioCrosshairChanged(next.Crosshair);

        VSync = next.VSync ? VSyncMode.On : VSyncMode.Off;
        UpdateFrequency = next.VSync ? 0.0 : (next.FpsLimit > 0 ? next.FpsLimit : 0.0);

        if (applyWindowGeometry && !_hiddenToTray)
        {
            (int targetW, int targetH) = ParseResolution(next.Resolution);
            if (string.Equals(next.DisplayMode, "Fullscreen", StringComparison.OrdinalIgnoreCase))
            {
                WindowBorder = WindowBorder.Hidden;
                WindowState = WindowState.Fullscreen;
            }
            else if (string.Equals(next.DisplayMode, "Borderless Windowed", StringComparison.OrdinalIgnoreCase))
            {
                WindowState = WindowState.Normal;
                WindowBorder = WindowBorder.Hidden;
                var monitor = Monitors.GetPrimaryMonitor();
                if (monitor is not null)
                {
                    Location = new OpenTK.Mathematics.Vector2i(0, 0);
                    ClientSize = new OpenTK.Mathematics.Vector2i(monitor.HorizontalResolution, monitor.VerticalResolution);
                }
            }
            else
            {
                WindowState = WindowState.Normal;
                WindowBorder = WindowBorder.Resizable;
                var monitor = Monitors.GetPrimaryMonitor();
                int maxW = monitor?.HorizontalResolution ?? 1920;
                int maxH = monitor?.VerticalResolution ?? 1080;
                int w = Math.Clamp(targetW, 1280, maxW);
                int h = Math.Clamp(targetH, 720, maxH);
                ClientSize = new OpenTK.Mathematics.Vector2i(w, h);
                if (monitor is not null)
                {
                    Location = new OpenTK.Mathematics.Vector2i(
                        Math.Max(0, (maxW - w) / 2),
                        Math.Max(0, (maxH - h) / 2));
                }
            }

            _iconHelper.ApplyToWin32Window(_hwnd);
        }

        if (persist)
            _db.SaveSettings(next);
    }

    private static (int W, int H) ParseResolution(string resolution)
    {
        string[] parts = resolution.Split('x', 'X');
        if (parts.Length == 2 &&
            int.TryParse(parts[0], out int w) &&
            int.TryParse(parts[1], out int h))
        {
            return (w, h);
        }
        return (1440, 900);
    }

    private static string GetNavTitle(NavSection section) => section switch
    {
        NavSection.Home => "Home",
        NavSection.Play => "Play Arena",
        NavSection.Training => "Training Scenarios",
        NavSection.Ranked => "Ranked ELO",
        NavSection.CrosshairOverlay => "Crosshair Overlay",
        NavSection.ConfigLab => "Configuration Lab",
        NavSection.Statistics => "Statistics & Performance",
        NavSection.Leaderboards => "Leaderboards",
        NavSection.Settings => "Settings",
        _ => "ORBAIM"
    };

    private ConfigApplyResult ApplyParsedConfigProfile(IReadOnlyList<ParsedConfigEntry> entries, string profileName)
    {
        var result = ConfigProfileApplier.Apply(entries, _settings, profileName);
        ApplySettings(result.UpdatedSettings, applyWindowGeometry: false, persist: true);
        _settingsView.SyncFromSaved(result.UpdatedSettings);
        return result;
    }

    private void ApplySavedProfile(SavedProfileRecord profile)
    {
        var result = ConfigProfileApplier.ApplyFromProfile(profile, _settings);
        ApplySettings(result.UpdatedSettings, applyWindowGeometry: false, persist: true);
        _settingsView.SyncFromSaved(result.UpdatedSettings);
    }

    private static bool IsAnyMovementBind(Keys key, MovementSettings mv) =>
        InputBindResolver.IsBoundToKey(mv.MoveForwardKey, key) ||
        InputBindResolver.IsBoundToKey(mv.MoveBackwardKey, key) ||
        InputBindResolver.IsBoundToKey(mv.MoveLeftKey, key) ||
        InputBindResolver.IsBoundToKey(mv.MoveRightKey, key) ||
        InputBindResolver.IsBoundToKey(mv.SlideKey, key) ||
        InputBindResolver.IsBoundToKey(mv.AlternateSlideKey, key) ||
        InputBindResolver.IsBoundToKey(mv.JumpKey, key);

    protected override void OnKeyDown(KeyboardKeyEventArgs e)
    {
        base.OnKeyDown(e);
        _imgui?.KeyEvent(e.Key, isDown: true);

        if (_activeNav == NavSection.Settings && _settingsView.IsCapturingKeybind)
        {
            if (_settingsView.TryHandleKeybindCapture(e.Key))
                return;
        }

        if (_activeNav == NavSection.Play)
        {
            bool isMoveBind = _playPhase == PlayPhase.Playing && IsAnyMovementBind(e.Key, _settings.Movement);
            if (e.Key == Keys.Escape || (e.Key == Keys.P && !isMoveBind))
            {
                if (_playPhase == PlayPhase.Playing) PausePlaySession();
                else if (_playPhase == PlayPhase.Paused) ResumePlaySession();
            }
            else if (e.Key == Keys.R && !isMoveBind && _playPhase is PlayPhase.Playing or PlayPhase.Paused or PlayPhase.Results)
            {
                StartPlaySession();
            }
            else if ((e.Key is Keys.Space or Keys.Enter or Keys.KeyPadEnter) && _playPhase == PlayPhase.Ready)
            {
                StartPlaySession();
            }
        }
    }

    protected override void OnKeyUp(KeyboardKeyEventArgs e)
    {
        base.OnKeyUp(e);
        _imgui?.KeyEvent(e.Key, isDown: false);
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        _imgui?.PressChar((char)e.Unicode);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        _imgui?.MouseScroll(e.Offset);
    }

    protected override void OnFileDrop(FileDropEventArgs e)
    {
        base.OnFileDrop(e);
        if (e.FileNames.Length > 0)
        {
            _configLabView.StageFileFromPath(e.FileNames[0], switchToLab: true);
            NavigateTo(NavSection.ConfigLab);
        }
    }

    protected override void OnResize(ResizeEventArgs e)
    {
        base.OnResize(e);
        GL.Viewport(0, 0, Math.Max(1, e.Width), Math.Max(1, e.Height));
        _imgui?.WindowResized(Math.Max(1, e.Width), Math.Max(1, e.Height));
    }

    protected override void OnUnload()
    {
        _autoUpdater.Dispose();
        _onlineRank.Dispose();
        _trayService.Dispose();
        _overlayCoordinator.Dispose();
        _rawInput.Dispose();
        _sound.Dispose();
        _arenaRenderer?.Dispose();
        ThemePalette.ClearRankBadgeAtlas();
        _imgui?.Dispose();
        _iconHelper.Dispose();
        base.OnUnload();
    }
}
