using System.Numerics;
using ImGuiNET;
using ORBAIM.Core;
using ORBAIM.Graphics;
using ORBAIM.Input;
using ORBAIM.Platform;
using ORBAIM.Security;

namespace ORBAIM.UI.Views;

public sealed class SettingsView
{
    public enum SettingsCategory
    {
        Appearance,
        Weapons,
        AimingAds,
        OnlineAntiCheat,
        SystemTray,
        Crosshair,
        Performance,
        Input,
        Audio,
        Updates
    }

    private static readonly (SettingsCategory Category, string Title, string Subtitle)[] Categories =
    [
        (SettingsCategory.Appearance, "Appearance", "Theme accent colors, display mode, and target resolution"),
        (SettingsCategory.Weapons, "Training Weapons", "First-person Assault Rifle or Sniper Rifle shown during arena drills"),
        (SettingsCategory.AimingAds, "Aiming / ADS", "Right-click aiming down sights, zoom FOV, and transition speed"),
        (SettingsCategory.OnlineAntiCheat, "Online & Anti-Cheat", "Anti-Cheat fair-play shield and Archnemesis Top 100 (#100-#1) identity"),
        (SettingsCategory.SystemTray, "System Tray", "Background tray icon, minimize behavior, and close action"),
        (SettingsCategory.Crosshair, "Crosshair", "Reticle geometry, colors, outlines, dynamic spread, and presets"),
        (SettingsCategory.Performance, "Performance", "Frame rate cap, VSync, and OpenGL arena rendering quality"),
        (SettingsCategory.Input, "Input", "Base sensitivity, mouse DPI, cm/360° math, and Windows Raw Input"),
        (SettingsCategory.Audio, "Audio", "Master volume and procedural hit / miss audio feedback"),
        (SettingsCategory.Updates, "Updates", "Built-in GitHub Releases AutoUpdater with SHA-256 checksum verification")
    ];

    private static readonly string[] DisplayModes = ["Fullscreen", "Borderless Windowed", "Windowed"];
    private static readonly string[] Resolutions = ["1280x720", "1920x1080", "2560x1440", "3840x2160"];
    private static readonly int[] FpsValues = [144, 240, 360, 0];
    private static readonly string[] FpsLabels = ["144 FPS", "240 FPS", "360 FPS", "Uncapped"];
    private static readonly string[] QualityLevels = ["Low", "Medium", "High"];
    private static readonly string[] AccentPresets = ["Indigo", "Blue", "Violet"];
    private static readonly string[] AdsButtonLabels = ["Right Mouse Button", "Mouse Side Button 1 (X1)", "Mouse Side Button 2 (X2)", "Left Shift"];
    private static readonly string[] AdsModeLabels = ["Hold", "Toggle"];
    private static readonly string[] CloseBehaviorLabels = ["Minimize to Tray", "Exit Application"];

    private SettingsCategory _activeCategory = SettingsCategory.Appearance;
    private UserSettings _draft;
    private float _savedBannerTimer;
    private readonly CrosshairStudioPanel _studioPanel = new();

    public SettingsView(UserSettings initial)
    {
        _draft = initial;
    }

    public void SyncFromSaved(UserSettings saved)
    {
        _draft = saved;
    }

    public void SelectCategory(SettingsCategory category)
    {
        _activeCategory = category;
    }

    public void Render(
        ImGuiController imgui,
        float deltaSeconds,
        Action<UserSettings> onSaveSettings,
        Action<CrosshairSettings>? onLiveCrosshairChanged = null,
        IReadOnlyList<CrosshairPreset>? presets = null,
        Action<CrosshairPreset>? onSavePreset = null,
        Action? onOpenOverlayTab = null,
        UpdaterStatusSnapshot? updaterSnap = null,
        Action? onCheckUpdates = null,
        Action? onDownloadInstallUpdate = null,
        AntiCheatReport? antiCheatReport = null,
        RankedProfile? rankedProfile = null,
        Action? onRefreshOnlineBoard = null)
    {
        if (_savedBannerTimer > 0f)
            _savedBannerTimer = MathF.Max(0f, _savedBannerTimer - deltaSeconds);

        float availW = ImGui.GetContentRegionAvail().X;
        var accent = ThemePalette.AccentPrimary(_draft.AccentPreset);
        var softAccent = ThemePalette.AccentSoft(_draft.AccentPreset);

        // Header + Reset All + Save Settings CTA
        ImGui.BeginGroup();
        ImGui.PushFont(imgui.HeadingFont);
        ImGui.TextUnformatted("Settings");
        ImGui.PopFont();
        ImGui.TextColored(ThemePalette.TextSecondary,
            "All configuration categories persist offline inside SQLite and apply immediately upon saving.");
        ImGui.EndGroup();

        ImGui.SameLine(MathF.Max(420f, availW - 348f));
        if (ThemePalette.SecondaryButton("Reset All Defaults", new Vector2(160f, 36f)))
        {
            _draft = new UserSettings();
            onLiveCrosshairChanged?.Invoke(_draft.Crosshair);
            onSaveSettings(_draft);
            _savedBannerTimer = 2.5f;
        }
        ImGui.SameLine();
        string btnLabel = _savedBannerTimer > 0f ? "Settings Saved" : "Save Settings";
        if (ThemePalette.PrimaryButton(btnLabel, _draft.AccentPreset, new Vector2(174f, 36f)))
        {
            onSaveSettings(_draft);
            _savedBannerTimer = 2.5f;
        }
        ImGui.Spacing();

        float navW = 224f;
        float contentW = MathF.Max(420f, availW - navW - 14f);
        float bodyH = MathF.Max(460f, ImGui.GetContentRegionAvail().Y);

        // Left Category Navigation Rail
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("set_category_rail", new Vector2(navW, bodyH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            ImGui.TextColored(ThemePalette.TextMuted, "CATEGORIES");
            ImGui.Spacing();

            foreach (var cat in Categories)
            {
                bool active = _activeCategory == cat.Category;
                var rowStart = ImGui.GetCursorScreenPos();
                float rowW = navW - 32f;
                if (active)
                {
                    ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(accent.X, accent.Y, accent.Z, 0.18f));
                    ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(accent.X, accent.Y, accent.Z, 0.24f));
                    ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(accent.X, accent.Y, accent.Z, 0.30f));
                    ImGui.PushStyleColor(ImGuiCol.Border, new Vector4(accent.X, accent.Y, accent.Z, 0.55f));
                }
                else
                {
                    ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0, 0, 0, 0));
                    ImGui.PushStyleColor(ImGuiCol.ButtonHovered, ThemePalette.BgElevated);
                    ImGui.PushStyleColor(ImGuiCol.ButtonActive, ThemePalette.BgNested);
                    ImGui.PushStyleColor(ImGuiCol.Border, new Vector4(0, 0, 0, 0));
                }

                string titleText = cat.Category == SettingsCategory.Updates && (updaterSnap?.UpdateAvailable ?? false)
                    ? $"{cat.Title} *"
                    : cat.Title;

                if (ImGui.Button($"{titleText}##set_cat_{cat.Category}", new Vector2(rowW, 38f)))
                    _activeCategory = cat.Category;

                if (active)
                {
                    ImGui.GetWindowDrawList().AddRectFilled(
                        new Vector2(rowStart.X, rowStart.Y + 6f),
                        new Vector2(rowStart.X + 3f, rowStart.Y + 32f),
                        ImGui.GetColorU32(softAccent),
                        1.5f);
                }

                ImGui.PopStyleColor(4);
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.SameLine();

        // Right Active Settings Panel
        var activeMeta = Categories.First(c => c.Category == _activeCategory);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("set_category_panel", new Vector2(contentW, bodyH), ImGuiChildFlags.Border))
        {
            ThemePalette.DrawTopAccentStripe(ImGui.GetWindowDrawList(), ImGui.GetWindowPos(), contentW, accent, 2f);

            ImGui.PushFont(imgui.HeadingFont);
            ImGui.TextUnformatted(activeMeta.Title);
            ImGui.PopFont();
            ImGui.TextColored(ThemePalette.TextSecondary, activeMeta.Subtitle);
            ImGui.Separator();
            ImGui.Spacing();

            float ctrlW = MathF.Min(360f, contentW * 0.52f);

            switch (_activeCategory)
            {
                case SettingsCategory.Appearance:
                    RenderAppearanceSection(ctrlW);
                    break;
                case SettingsCategory.Weapons:
                    RenderWeaponsSection(imgui, contentW, ctrlW, softAccent);
                    break;
                case SettingsCategory.AimingAds:
                    RenderAimingAdsSection(imgui, ctrlW, softAccent);
                    break;
                case SettingsCategory.OnlineAntiCheat:
                    RenderOnlineAntiCheatSection(imgui, contentW, ctrlW, softAccent, antiCheatReport, rankedProfile, onRefreshOnlineBoard);
                    break;
                case SettingsCategory.SystemTray:
                    RenderSystemTraySection(ctrlW, softAccent);
                    break;
                case SettingsCategory.Crosshair:
                    RenderCrosshairSection(imgui, deltaSeconds, contentW, onLiveCrosshairChanged, presets, onSavePreset, onOpenOverlayTab);
                    break;
                case SettingsCategory.Performance:
                    RenderPerformanceSection(ctrlW, softAccent);
                    break;
                case SettingsCategory.Input:
                    RenderInputSection(imgui, ctrlW, softAccent);
                    break;
                case SettingsCategory.Audio:
                    RenderAudioSection(ctrlW);
                    break;
                case SettingsCategory.Updates:
                    RenderUpdatesSection(imgui, contentW, softAccent, updaterSnap, onCheckUpdates, onDownloadInstallUpdate);
                    break;
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }

    private void RenderAppearanceSection(float ctrlW)
    {
        int accIdx = Math.Max(0, Array.IndexOf(AccentPresets, _draft.AccentPreset));
        ImGui.SetNextItemWidth(ctrlW);
        if (ImGui.Combo("Theme Accent", ref accIdx, AccentPresets, AccentPresets.Length))
            _draft = _draft with { AccentPreset = AccentPresets[accIdx] };

        int modeIdx = Math.Max(0, Array.IndexOf(DisplayModes, _draft.DisplayMode));
        ImGui.SetNextItemWidth(ctrlW);
        if (ImGui.Combo("Display Mode", ref modeIdx, DisplayModes, DisplayModes.Length))
            _draft = _draft with { DisplayMode = DisplayModes[modeIdx] };

        int resIdx = Math.Max(0, Array.IndexOf(Resolutions, _draft.Resolution));
        ImGui.SetNextItemWidth(ctrlW);
        if (ImGui.Combo("Windowed Target Resolution", ref resIdx, Resolutions, Resolutions.Length))
            _draft = _draft with { Resolution = Resolutions[resIdx] };

        ImGui.Spacing();
        ImGui.TextColored(ThemePalette.TextMuted, "Accent preview applies across sidebar selection, cards, and 3D arena grid glow.");
    }

    private void RenderWeaponsSection(ImGuiController imgui, float contentW, float ctrlW, Vector4 softAccent)
    {
        var wpn = _draft.Weapon;
        bool showWeapon = wpn.ShowWeapon && wpn.WeaponKind != TrainingWeaponKind.None;
        if (ImGui.Checkbox("Show Weapon When Training (3D First-Person Viewmodel)", ref showWeapon))
        {
            TrainingWeaponKind nextKind = showWeapon
                ? (wpn.WeaponKind == TrainingWeaponKind.None ? TrainingWeaponKind.AssaultRifle : wpn.WeaponKind)
                : TrainingWeaponKind.None;
            _draft = _draft with { Weapon = wpn with { ShowWeapon = showWeapon, WeaponKind = nextKind } };
            wpn = _draft.Weapon;
        }

        ImGui.Spacing();
        ImGui.TextColored(ThemePalette.TextSecondary, "Select Active Training Weapon:");
        ImGui.Spacing();

        bool isRifle = wpn.ShowWeapon && wpn.WeaponKind == TrainingWeaponKind.AssaultRifle;
        bool isSniper = wpn.ShowWeapon && wpn.WeaponKind == TrainingWeaponKind.Sniper;
        bool isHidden = !wpn.ShowWeapon || wpn.WeaponKind == TrainingWeaponKind.None;

        if (isRifle
                ? ThemePalette.PrimaryButton("Assault Rifle (Selected)", _draft.AccentPreset, new Vector2(204f, 36f))
                : ThemePalette.SecondaryButton("Assault Rifle", new Vector2(204f, 36f)))
        {
            _draft = _draft with { Weapon = wpn with { ShowWeapon = true, WeaponKind = TrainingWeaponKind.AssaultRifle } };
        }
        ImGui.SameLine(0, 10f);
        if (isSniper
                ? ThemePalette.PrimaryButton("Sniper Rifle (Selected)", _draft.AccentPreset, new Vector2(204f, 36f))
                : ThemePalette.SecondaryButton("Sniper Rifle", new Vector2(204f, 36f)))
        {
            _draft = _draft with { Weapon = wpn with { ShowWeapon = true, WeaponKind = TrainingWeaponKind.Sniper } };
        }
        ImGui.SameLine(0, 10f);
        if (isHidden
                ? ThemePalette.PrimaryButton("Hide Weapon", "Violet", new Vector2(126f, 36f))
                : ThemePalette.SecondaryButton("Hide Weapon", new Vector2(126f, 36f)))
        {
            _draft = _draft with { Weapon = wpn with { ShowWeapon = false, WeaponKind = TrainingWeaponKind.None } };
        }

        ImGui.Spacing();
        bool leftHanded = _draft.Weapon.LeftHanded;
        if (ImGui.Checkbox("Left-Handed Weapon Viewmodel", ref leftHanded))
            _draft = _draft with { Weapon = _draft.Weapon with { LeftHanded = leftHanded } };

        ImGui.Spacing();
        float boxW = MathF.Min(640f, contentW - 40f);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgNested);
        if (ImGui.BeginChild("weapon_info_box", new Vector2(boxW, 134f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            ImGui.TextColored(softAccent, "3D Viewmodel & ADS Integration");
            ImGui.PushTextWrapPos(boxW - 28f);
            ImGui.TextColored(ThemePalette.TextSecondary,
                "• Assault Rifle: Compact carbine chassis with holographic reflex sight, reactive kickback, and muzzle flash tuned for Gridshot, Tracking, and Target Switching.\n" +
                "• Sniper Rifle: Long-barrel bolt-action chassis with elevated optical scope. Right-click ADS engages tactical scope stadia framing while preserving raw crosshair precision.");
            ImGui.PopTextWrapPos();
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }

    private void RenderOnlineAntiCheatSection(
        ImGuiController imgui,
        float contentW,
        float ctrlW,
        Vector4 softAccent,
        AntiCheatReport? report,
        RankedProfile? rankedProfile,
        Action? onRefreshOnlineBoard)
    {
        var online = _draft.OnlineRank;

        string handleBuf = online.PlayerHandle ?? "ORBAIM_Player";
        ImGui.SetNextItemWidth(ctrlW);
        if (ImGui.InputText("Archnemesis Online Handle", ref handleBuf, 24))
            _draft = _draft with { OnlineRank = online with { PlayerHandle = OnlineLeaderboardLogic.SanitizeHandle(handleBuf) } };

        string endpointBuf = online.LeaderboardEndpointUrl ?? string.Empty;
        ImGui.SetNextItemWidth(MathF.Min(560f, contentW - 44f));
        if (ImGui.InputTextWithHint("Leaderboard Feed URL (Optional HTTPS)", OnlineLeaderboardLogic.DefaultSnapshotUrl, ref endpointBuf, 256))
            _draft = _draft with { OnlineRank = _draft.OnlineRank with { LeaderboardEndpointUrl = endpointBuf.Trim() } };

        bool autoSync = _draft.OnlineRank.AutoSyncArchnemesis;
        if (ImGui.Checkbox("Auto-sync Online Archnemesis Top 100 (#100 - #1) leaderboard", ref autoSync))
            _draft = _draft with { OnlineRank = _draft.OnlineRank with { AutoSyncArchnemesis = autoSync } };

        ImGui.Spacing();

        var acReport = report ?? AntiCheatMonitor.CreateCleanBaseline();
        Vector4 acCol = acReport.Verdict switch
        {
            AntiCheatVerdict.Clean when acReport.IntegrityValid => ThemePalette.Emerald,
            AntiCheatVerdict.Flagged => ThemePalette.Rose,
            _ => ThemePalette.Amber
        };

        float boxW = MathF.Min(640f, contentW - 40f);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgNested);
        ImGui.PushStyleColor(ImGuiCol.Border, acCol);
        if (ImGui.BeginChild("ac_shield_box", new Vector2(boxW, 186f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            ImGui.TextColored(acCol, $"ORBAIM ANTI-CHEAT SHIELD  ·  {acReport.BadgeLabel.ToUpperInvariant()}");
            ImGui.PushTextWrapPos(boxW - 28f);
            ImGui.TextColored(ThemePalette.TextPrimary, acReport.Summary);
            ImGui.PopTextWrapPos();

            ImGui.Spacing();
            ImGui.PushFont(imgui.MonoFont);
            ImGui.TextColored(ThemePalette.TextSecondary,
                $"Hardware Raw Input Ratio: {acReport.HardwareInputRatio * 100.0:F1}%   ·   Injected Events: {acReport.InjectedEvents}   ·   Clock Drift: {acReport.ClockDriftRatio * 100.0:F1}%");
            ImGui.TextColored(ThemePalette.TextSecondary,
                $"SQLite Integrity Seal: {(acReport.IntegrityValid ? "Valid (SHA-256 Verified)" : "Mismatch Detected")}");
            ImGui.PopFont();

            bool isArch = rankedProfile is not null &&
                          RankCalculator.ResolveRank(rankedProfile.Elo, rankedProfile.MatchesPlayed).Tier == RankTier.Archnemesis;
            ImGui.Spacing();
            ImGui.PushTextWrapPos(boxW - 28f);
            ImGui.TextColored(isArch ? softAccent : ThemePalette.TextMuted,
                isArch
                    ? "Archnemesis (2,500+ ELO) unlocked: Your verified matches qualify for Online Rank Top 100 - #1."
                    : "Online Rank Exclusion Policy: Players below Archnemesis (2,500 ELO) or flagged by Anti-Cheat cannot appear on the Online Top 100 - #1 ladder.");
            ImGui.PopTextWrapPos();

            if (onRefreshOnlineBoard is not null)
            {
                ImGui.SetCursorPosY(140f);
                if (ThemePalette.SecondaryButton("Sync Online Archnemesis Board", new Vector2(246f, 32f)))
                    onRefreshOnlineBoard();
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor(2);
    }

    private void RenderAimingAdsSection(ImGuiController imgui, float ctrlW, Vector4 softAccent)
    {
        var ads = _draft.Ads;

        bool enabled = ads.Enabled;
        if (ImGui.Checkbox("Enable Aim Down Sights (ADS)", ref enabled))
            _draft = _draft with { Ads = ads with { Enabled = enabled } };

        ImGui.Spacing();

        int btnIdx = (int)ads.ActivationButton;
        ImGui.SetNextItemWidth(ctrlW);
        if (ImGui.Combo("ADS Activation Button", ref btnIdx, AdsButtonLabels, AdsButtonLabels.Length))
            _draft = _draft with { Ads = ads with { ActivationButton = (AdsActivationButton)btnIdx } };

        int modeIdx = (int)ads.Mode;
        ImGui.SetNextItemWidth(ctrlW);
        if (ImGui.Combo("Activation Mode", ref modeIdx, AdsModeLabels, AdsModeLabels.Length))
            _draft = _draft with { Ads = ads with { Mode = (AdsActivationMode)modeIdx } };

        float sensMult = ads.SensitivityMultiplier;
        ImGui.SetNextItemWidth(ctrlW);
        if (ImGui.SliderFloat("ADS Sensitivity Multiplier", ref sensMult, 0.20f, 1.50f, "%.2fx"))
            _draft = _draft with { Ads = ads with { SensitivityMultiplier = MathF.Round(sensMult, 2) } };

        float fovMult = ads.FovMultiplier;
        ImGui.SetNextItemWidth(ctrlW);
        if (ImGui.SliderFloat("ADS FOV / Zoom Multiplier", ref fovMult, 0.45f, 1.00f, "%.2fx"))
            _draft = _draft with { Ads = ads with { FovMultiplier = MathF.Round(fovMult, 2) } };

        float speed = ads.TransitionSpeed;
        ImGui.SetNextItemWidth(ctrlW);
        if (ImGui.SliderFloat("Transition Speed", ref speed, 4f, 36f, "%.0f"))
            _draft = _draft with { Ads = ads with { TransitionSpeed = MathF.Round(speed) } };

        float baseFov = _draft.Fov;
        ImGui.SetNextItemWidth(ctrlW);
        if (ImGui.SliderFloat("Base Hipfire FOV (deg)", ref baseFov, 70f, 120f, "%.0f°"))
            _draft = _draft with { Fov = MathF.Round(baseFov) };

        ImGui.Spacing();
        float zoomedFov = Math.Clamp(_draft.Fov * _draft.Ads.FovMultiplier, 30f, 125f);
        double adsCm360 = MouseSensitivityConverter.ComputeCmPer360(_draft.Sensitivity * _draft.Ads.SensitivityMultiplier, _draft.Dpi);
        ImGui.PushFont(imgui.MonoFont);
        ImGui.TextColored(softAccent, $"Effective ADS FOV: {zoomedFov:F1}°   ·   ADS cm/360°: {adsCm360:F2} cm");
        ImGui.PopFont();

        ImGui.Spacing();
        if (ThemePalette.SecondaryButton("Reset ADS to Defaults", new Vector2(190f, 32f)))
        {
            _draft = _draft with { Ads = new AdsSettings() };
        }
    }

    private void RenderSystemTraySection(float ctrlW, Vector4 softAccent)
    {
        var tray = _draft.SystemTray;

        bool minToTray = tray.MinimizeToTray;
        if (ImGui.Checkbox("Minimize to System Tray", ref minToTray))
            _draft = _draft with { SystemTray = tray with { MinimizeToTray = minToTray } };

        bool startMin = tray.StartMinimizedToTray;
        if (ImGui.Checkbox("Start Minimized to System Tray", ref startMin))
            _draft = _draft with { SystemTray = tray with { StartMinimizedToTray = startMin } };

        ImGui.Spacing();
        int closeIdx = (int)tray.CloseBehavior;
        ImGui.SetNextItemWidth(ctrlW);
        if (ImGui.Combo("Close Button Behavior (X)", ref closeIdx, CloseBehaviorLabels, CloseBehaviorLabels.Length))
            _draft = _draft with { SystemTray = tray with { CloseBehavior = (CloseButtonBehavior)closeIdx } };

        ImGui.Spacing();
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgNested);
        if (ImGui.BeginChild("tray_info_box", new Vector2(MathF.Min(560f, ctrlW * 1.45f), 112f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            ImGui.TextColored(softAccent, "Tray Integration Behavior");
            ImGui.PushTextWrapPos(520f);
            ImGui.TextColored(ThemePalette.TextSecondary,
                "Left-clicking the ORBAIM tray icon restores your previous window size and position cleanly. Right-clicking opens quick actions for Open ORBAIM, Show/Hide Window, Crosshair Overlay toggle, Settings, and Exit.");
            ImGui.PopTextWrapPos();
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.Spacing();
        if (ThemePalette.SecondaryButton("Reset System Tray Defaults", new Vector2(215f, 32f)))
        {
            _draft = _draft with { SystemTray = new SystemTraySettings() };
        }
    }

    private void RenderCrosshairSection(
        ImGuiController imgui,
        float deltaSeconds,
        float contentW,
        Action<CrosshairSettings>? onLiveCrosshairChanged,
        IReadOnlyList<CrosshairPreset>? presets,
        Action<CrosshairPreset>? onSavePreset,
        Action? onOpenOverlayTab)
    {
        if (onOpenOverlayTab is not null)
        {
            if (ThemePalette.SecondaryButton("Open External Crosshair Overlay Manager >", new Vector2(310f, 30f)))
                onOpenOverlayTab();
            ImGui.Spacing();
        }

        float innerW = MathF.Max(280f, MathF.Min(720f, contentW - 44f));
        var updatedCh = _studioPanel.Render(
            imgui,
            _draft.AccentPreset,
            _draft.Crosshair,
            deltaSeconds,
            innerW,
            presets,
            onSavePreset,
            showHitmarkerOption: true);

        if (updatedCh != _draft.Crosshair)
        {
            _draft = _draft with { Crosshair = updatedCh };
            onLiveCrosshairChanged?.Invoke(updatedCh);
        }
    }

    private void RenderPerformanceSection(float ctrlW, Vector4 softAccent)
    {
        int fpsIdx = Math.Max(0, Array.IndexOf(FpsValues, _draft.FpsLimit));
        ImGui.SetNextItemWidth(ctrlW);
        if (ImGui.Combo("FPS Limit Target", ref fpsIdx, FpsLabels, FpsLabels.Length))
            _draft = _draft with { FpsLimit = FpsValues[fpsIdx] };

        int qualIdx = Math.Max(0, Array.IndexOf(QualityLevels, _draft.GraphicsQuality));
        ImGui.SetNextItemWidth(ctrlW);
        if (ImGui.Combo("3D Arena Graphics Quality", ref qualIdx, QualityLevels, QualityLevels.Length))
            _draft = _draft with { GraphicsQuality = QualityLevels[qualIdx] };

        bool vsync = _draft.VSync;
        if (ImGui.Checkbox("Enable VSync (Synchronize to Monitor Refresh)", ref vsync))
            _draft = _draft with { VSync = vsync };

        ImGui.Spacing();
        ImGui.TextColored(softAccent, "Tray & Minimized Power Saving: OpenGL rendering pauses automatically when minimized or hidden to tray.");
    }

    private void RenderInputSection(ImGuiController imgui, float ctrlW, Vector4 softAccent)
    {
        float sens = (float)_draft.Sensitivity;
        ImGui.SetNextItemWidth(ctrlW);
        if (ImGui.SliderFloat("Base Hipfire Sensitivity", ref sens, 0.05f, 5.0f, "%.2f"))
            _draft = _draft with { Sensitivity = Math.Round(sens, 3) };

        int dpi = _draft.Dpi;
        ImGui.SetNextItemWidth(ctrlW);
        if (ImGui.InputInt("Mouse DPI", ref dpi, 50, 200))
            _draft = _draft with { Dpi = Math.Clamp(dpi, 100, 16000) };

        float fov = _draft.Fov;
        ImGui.SetNextItemWidth(ctrlW);
        if (ImGui.SliderFloat("Camera FOV (deg)", ref fov, 70f, 120f, "%.0f°"))
            _draft = _draft with { Fov = MathF.Round(fov) };

        ImGui.Spacing();
        double cm360 = MouseSensitivityConverter.ComputeCmPer360(_draft.Sensitivity, _draft.Dpi);
        ImGui.PushFont(imgui.MonoFont);
        ImGui.TextColored(softAccent, $"Hipfire cm/360°: {cm360:F2} cm   ·   Yaw Scale: 0.022° per raw count");
        ImGui.PopFont();
        ImGui.TextColored(ThemePalette.Emerald, "Windows Raw Input (WM_INPUT) is active during drills, bypassing OS pointer acceleration.");
    }

    private void RenderAudioSection(float ctrlW)
    {
        float volPct = _draft.MasterVolume * 100f;
        ImGui.SetNextItemWidth(ctrlW);
        if (ImGui.SliderFloat("Master Volume", ref volPct, 0f, 100f, "%.0f%%"))
            _draft = _draft with { MasterVolume = Math.Clamp(volPct / 100f, 0f, 1f) };

        ImGui.Spacing();
        ImGui.TextColored(ThemePalette.TextSecondary,
            "Synthesizes low-latency hit confirmation, target destruction chime, miss tick, and session completion cues via native Windows Audio.");
    }

    private void RenderUpdatesSection(
        ImGuiController imgui,
        float contentW,
        Vector4 softAccent,
        UpdaterStatusSnapshot? snap,
        Action? onCheckUpdates,
        Action? onDownloadInstallUpdate)
    {
        bool autoCheck = _draft.AutoCheckForUpdates;
        if (ImGui.Checkbox("Automatically check for updates on launch", ref autoCheck))
            _draft = _draft with { AutoCheckForUpdates = autoCheck };

        ImGui.Spacing();

        float boxW = MathF.Min(640f, contentW - 40f);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgNested);
        if (ImGui.BeginChild("upd_status_card", new Vector2(boxW, 198f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            string curVer = snap?.CurrentVersion ?? UpdateManifestLogic.GetAssemblySemver();
            ImGui.TextColored(ThemePalette.TextMuted, "INSTALLED VERSION");
            ImGui.PushFont(imgui.DisplayFont);
            ImGui.TextColored(softAccent, $"ORBAIM v{curVer}");
            ImGui.PopFont();

            if (snap is not null)
            {
                Vector4 tone = snap.State switch
                {
                    AutoUpdaterState.UpToDate or AutoUpdaterState.ReadyToInstall => ThemePalette.Emerald,
                    AutoUpdaterState.UpdateAvailable => ThemePalette.Sky,
                    AutoUpdaterState.Error => ThemePalette.Rose,
                    _ => ThemePalette.TextSecondary
                };
                ImGui.PushTextWrapPos(boxW - 28f);
                ImGui.TextColored(tone, snap.StatusMessage);
                ImGui.PopTextWrapPos();

                if (snap.State is AutoUpdaterState.Downloading or AutoUpdaterState.Verifying)
                {
                    ImGui.Spacing();
                    ImGui.ProgressBar(snap.DownloadProgress, new Vector2(boxW - 36f, 20f));
                }
                else if (!string.IsNullOrWhiteSpace(snap.ExpectedSha256))
                {
                    ImGui.PushFont(imgui.MonoFont);
                    ImGui.TextColored(ThemePalette.TextMuted, $"SHA-256: {snap.ExpectedSha256[..Math.Min(32, snap.ExpectedSha256.Length)]}...");
                    ImGui.PopFont();
                }

                ImGui.SetCursorPosY(148f);
                bool busy = snap.State is AutoUpdaterState.Checking or AutoUpdaterState.Downloading or AutoUpdaterState.Verifying;
                if (ThemePalette.SecondaryButton(busy ? "Checking..." : "Check for Updates", new Vector2(180f, 34f)) && !busy)
                    onCheckUpdates?.Invoke();

                if (snap.UpdateAvailable)
                {
                    ImGui.SameLine();
                    if (ThemePalette.PrimaryButton($"Download & Install {snap.LatestTag}", _draft.AccentPreset, new Vector2(246f, 34f)) && !busy)
                        onDownloadInstallUpdate?.Invoke();
                }
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.Spacing();
        ImGui.PushTextWrapPos(MathF.Min(640f, contentW - 40f));
        ImGui.TextColored(ThemePalette.TextMuted,
            "AutoUpdater resolves https://github.com/fanswarecommunity-jpg/ORBAIM/releases/latest directly, verifies SHA256SUMS.txt, and preserves %LOCALAPPDATA%\\ORBAIM\\orbaim.db.");
        ImGui.PopTextWrapPos();
    }
}
