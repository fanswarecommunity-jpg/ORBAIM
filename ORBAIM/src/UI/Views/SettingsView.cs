using System.Globalization;
using System.Numerics;
using ImGuiNET;
using OpenTK.Windowing.GraphicsLibraryFramework;
using ORBAIM.Core;
using ORBAIM.Graphics;
using ORBAIM.Input;
using ORBAIM.Platform;
using ORBAIM.Scenarios;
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
        (SettingsCategory.Weapons, "Training Weapons", "Auto-match weapons per scenario or pick Rifle, Sniper, Pistol, SMG, or Shotgun"),
        (SettingsCategory.AimingAds, "Aiming / ADS", "Right-click aiming down sights, zoom FOV, and transition speed"),
        (SettingsCategory.OnlineAntiCheat, "Online & Anti-Cheat", "Anti-Cheat fair-play shield and Archnemesis Top 100 (#100-#1) identity"),
        (SettingsCategory.SystemTray, "System Tray", "Background tray icon, minimize behavior, and close action"),
        (SettingsCategory.Crosshair, "Crosshair", "Reticle geometry, colors, outlines, dynamic spread, and presets"),
        (SettingsCategory.Performance, "Performance", "Frame rate cap, VSync, and OpenGL arena rendering quality"),
        (SettingsCategory.Input, "Input & Movement", "Sensitivity, DPI, cm/360°, Raw Input, and Move/Slide/Jump keybinds"),
        (SettingsCategory.Audio, "Audio", "Master volume and procedural hit, slide, damage, and completion feedback"),
        (SettingsCategory.Updates, "Updates", "GitHub Releases AutoUpdater with SHA-256 verification and opt-in downgrade")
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
    private string? _capturingBindSlot;
    private string _selectedReleaseTag = string.Empty;
    private bool _confirmDowngradeOptIn;
    private bool _hasPendingLiveSync;

    public bool IsCapturingKeybind => _capturingBindSlot is not null;

    private readonly struct FormGrid
    {
        public readonly float StartX;
        public readonly float PanelInnerW;
        public readonly float LabelW;
        public readonly float CtrlStartX;
        public readonly float CtrlW;
        public readonly float WideCtrlW;
        public readonly float SliderW;
        public readonly float ValBoxW;
        public readonly float ValGap;

        public FormGrid(float startX, float panelInnerW)
        {
            StartX = startX;
            PanelInnerW = MathF.Max(260f, panelInnerW);
            LabelW = Math.Clamp(MathF.Floor(PanelInnerW * 0.34f), 175f, 244f);
            const float formColGap = 12f;
            ValBoxW = 74f;
            ValGap = 8f;
            CtrlStartX = StartX + LabelW + formColGap;
            float remainingW = MathF.Max(180f, PanelInnerW - LabelW - formColGap);
            CtrlW = MathF.Min(360f, remainingW);
            WideCtrlW = MathF.Min(480f, remainingW);
            SliderW = MathF.Max(100f, CtrlW - ValBoxW - ValGap);
        }

        public void DrawRowLabel(string label)
        {
            ImGui.SetCursorPosX(StartX);
            ImGui.AlignTextToFramePadding();
            ThemePalette.TextColored(ThemePalette.TextSecondary, ThemePalette.TrimToWidth(label, LabelW));
            ImGui.SameLine(CtrlStartX);
        }

        public void DrawValuePill(ImGuiController imgui, string formatted)
        {
            var dl = ImGui.GetWindowDrawList();
            ImGui.SameLine(CtrlStartX + SliderW + ValGap);
            var boxMin = ImGui.GetCursorScreenPos();
            var boxMax = boxMin + new Vector2(ValBoxW, ImGui.GetFrameHeight());
            dl.AddRectFilled(boxMin, boxMax, ImGui.GetColorU32(ThemePalette.BgNested), 5f);
            dl.AddRect(boxMin, boxMax, ImGui.GetColorU32(ThemePalette.Border), 5f);

            ImGui.PushFont(imgui.MonoFont);
            var ts = ImGui.CalcTextSize(formatted);
            float tx = boxMin.X + MathF.Max(6f, (ValBoxW - ts.X) * 0.5f);
            float ty = boxMin.Y + (ImGui.GetFrameHeight() - ts.Y) * 0.5f;
            dl.AddText(new Vector2(tx, ty), ImGui.GetColorU32(ThemePalette.TextPrimary), formatted);
            ImGui.PopFont();
            ImGui.Dummy(new Vector2(ValBoxW, ImGui.GetFrameHeight()));
        }
    }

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

    public bool TryHandleKeybindCapture(Keys key)
    {
        if (_capturingBindSlot is null)
            return false;

        if (key == Keys.Escape)
        {
            _capturingBindSlot = null;
            return true;
        }

        if (key == Keys.Unknown)
            return true;

        string keyName = key.ToString();
        var m = _draft.Movement;
        _draft = _draft with
        {
            Movement = _capturingBindSlot switch
            {
                "Forward" => m with { MoveForwardKey = keyName },
                "Backward" => m with { MoveBackwardKey = keyName },
                "Left" => m with { MoveLeftKey = keyName },
                "Right" => m with { MoveRightKey = keyName },
                "Slide" => m with { SlideKey = keyName },
                "AltSlide" => m with { AlternateSlideKey = keyName },
                "Jump" => m with { JumpKey = keyName },
                _ => m
            }
        };
        _capturingBindSlot = null;
        _hasPendingLiveSync = true;
        return true;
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
        Action? onRefreshOnlineBoard = null,
        ReleaseCatalogSnapshot? releaseCatalog = null,
        Action? onFetchReleases = null,
        Action<ReleaseEntryInfo>? onInstallSpecificRelease = null,
        Action<bool>? onBetaChannelChanged = null,
        Action<UserSettings>? onLiveSettingsChanged = null)
    {
        var draftBeforeRender = _draft;
        bool resetClicked = false;

        if (_savedBannerTimer > 0f)
            _savedBannerTimer = MathF.Max(0f, _savedBannerTimer - deltaSeconds);

        float availW = ImGui.GetContentRegionAvail().X;
        var accent = ThemePalette.AccentPrimary(_draft.AccentPreset);
        var softAccent = ThemePalette.AccentSoft(_draft.AccentPreset);

        // Header + Reset All + Save Settings CTA (never clipped on right window edge)
        const float resetW = 160f;
        const float saveW = 174f;
        const float btnGap = 8f;
        const float rightBtnsW = resetW + btnGap + saveW;
        float headerStartX = ImGui.GetCursorPosX();
        bool stackHeaderBtns = availW < 760f;

        ThemePalette.DrawPageHeader(
            imgui,
            "Settings",
            "All configuration categories persist offline inside SQLite and apply immediately upon saving.",
            rightReservedWidth: stackHeaderBtns ? 0f : rightBtnsW + 16f);

        if (stackHeaderBtns)
            ImGui.Dummy(new Vector2(0, 4f));
        else
            ImGui.SameLine(headerStartX + availW - rightBtnsW);

        if (ThemePalette.SecondaryButton("Reset All Defaults", new Vector2(resetW, 36f)))
        {
            _draft = new UserSettings();
            _capturingBindSlot = null;
            resetClicked = true;
            onLiveCrosshairChanged?.Invoke(_draft.Crosshair);
            onSaveSettings(_draft);
            _savedBannerTimer = 2.5f;
        }
        ImGui.SameLine(0f, btnGap);
        string btnLabel = _savedBannerTimer > 0f ? "Settings Saved" : "Save Settings";
        if (ThemePalette.PrimaryButton(btnLabel, _draft.AccentPreset, new Vector2(saveW, 36f)))
        {
            onSaveSettings(_draft);
            _savedBannerTimer = 2.5f;
        }
        ImGui.Dummy(new Vector2(0, ThemePalette.SpaceSm));

        const float navW = 224f;
        const float colGap = 14f;
        float contentW = MathF.Max(360f, availW - navW - colGap);
        float bodyH = MathF.Max(460f, ImGui.GetContentRegionAvail().Y);

        // Left Category Navigation Rail (Left-Aligned Pill + Accent Bar)
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("set_category_rail", new Vector2(navW, bodyH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            ThemePalette.TextColored(ThemePalette.TextMuted, "CATEGORIES");
            ImGui.Dummy(new Vector2(0, 4f));

            var dl = ImGui.GetWindowDrawList();
            float rowW = navW - 32f;
            const float rowH = 36f;

            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8f, 4f));
            foreach (var cat in Categories)
            {
                bool active = _activeCategory == cat.Category;
                var rowStart = ImGui.GetCursorScreenPos();
                var rowMax = new Vector2(rowStart.X + rowW, rowStart.Y + rowH);

                if (ImGui.InvisibleButton($"##set_cat_{cat.Category}", new Vector2(rowW, rowH)))
                {
                    _activeCategory = cat.Category;
                    _capturingBindSlot = null;
                }

                bool hovered = ImGui.IsItemHovered();
                float weight = ThemePalette.SmoothWeight($"set_cat_{cat.Category}", active || hovered, deltaSeconds, 16f);

                if (active)
                {
                    dl.AddRectFilled(rowStart, rowMax, ImGui.GetColorU32(new Vector4(accent.X, accent.Y, accent.Z, 0.20f)), 6f);
                    dl.AddRect(rowStart, rowMax, ImGui.GetColorU32(new Vector4(accent.X, accent.Y, accent.Z, 0.55f)), 6f);
                    dl.AddRectFilled(
                        new Vector2(rowStart.X + 2f, rowStart.Y + 6f),
                        new Vector2(rowStart.X + 5f, rowMax.Y - 6f),
                        ImGui.GetColorU32(softAccent),
                        1.5f);
                }
                else if (weight > 0.01f)
                {
                    dl.AddRectFilled(
                        rowStart,
                        rowMax,
                        ImGui.GetColorU32(new Vector4(ThemePalette.BgElevated.X, ThemePalette.BgElevated.Y, ThemePalette.BgElevated.Z, weight * 0.95f)),
                        6f);
                    dl.AddRect(
                        rowStart,
                        rowMax,
                        ImGui.GetColorU32(new Vector4(ThemePalette.BorderSubtle.X, ThemePalette.BorderSubtle.Y, ThemePalette.BorderSubtle.Z, weight * 0.7f)),
                        6f);
                }

                string titleText = cat.Category == SettingsCategory.Updates && (updaterSnap?.UpdateAvailable ?? false)
                    ? $"{cat.Title} *"
                    : cat.Title;
                string trimmedTitle = ThemePalette.TrimToWidth(titleText, rowW - 22f);
                var ts = ImGui.CalcTextSize(trimmedTitle);
                uint textCol = ImGui.GetColorU32(active ? ThemePalette.TextPrimary : (hovered ? ThemePalette.TextPrimary : ThemePalette.TextSecondary));
                dl.AddText(new Vector2(rowStart.X + 14f, rowStart.Y + (rowH - ts.Y) * 0.5f), textCol, trimmedTitle);
            }
            ImGui.PopStyleVar();
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.SameLine(0f, colGap);

        // Right Active Settings Panel (reserving scrollbar width so controls never clip)
        var activeMeta = Categories.First(c => c.Category == _activeCategory);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("set_category_panel", new Vector2(contentW, bodyH), ImGuiChildFlags.Border))
        {
            ThemePalette.DrawTopAccentStripe(ImGui.GetWindowDrawList(), ImGui.GetWindowPos(), contentW, accent, 2f);

            float panelInnerW = MathF.Max(260f, contentW - 44f);
            float panelStartX = ImGui.GetCursorPosX();
            var form = new FormGrid(panelStartX, panelInnerW);

            ImGui.PushFont(imgui.HeadingFont);
            ImGui.TextUnformatted(activeMeta.Title);
            ImGui.PopFont();
            ThemePalette.TextWrappedColored(ThemePalette.TextSecondary, activeMeta.Subtitle, panelStartX + panelInnerW);
            ImGui.Dummy(new Vector2(0, 4f));
            ImGui.Separator();
            ImGui.Dummy(new Vector2(0, 6f));

            switch (_activeCategory)
            {
                case SettingsCategory.Appearance:
                    RenderAppearanceSection(form);
                    break;
                case SettingsCategory.Weapons:
                    RenderWeaponsSection(panelInnerW, softAccent);
                    break;
                case SettingsCategory.AimingAds:
                    RenderAimingAdsSection(imgui, form, softAccent);
                    break;
                case SettingsCategory.OnlineAntiCheat:
                    RenderOnlineAntiCheatSection(imgui, form, softAccent, antiCheatReport, rankedProfile, onRefreshOnlineBoard);
                    break;
                case SettingsCategory.SystemTray:
                    RenderSystemTraySection(form, softAccent);
                    break;
                case SettingsCategory.Crosshair:
                    RenderCrosshairSection(imgui, deltaSeconds, panelInnerW, onLiveCrosshairChanged, presets, onSavePreset, onOpenOverlayTab);
                    break;
                case SettingsCategory.Performance:
                    RenderPerformanceSection(form, softAccent);
                    break;
                case SettingsCategory.Input:
                    RenderInputSection(imgui, form, softAccent);
                    break;
                case SettingsCategory.Audio:
                    RenderAudioSection(imgui, form);
                    break;
                case SettingsCategory.Updates:
                    RenderUpdatesSection(imgui, panelInnerW, softAccent, updaterSnap, onCheckUpdates, onDownloadInstallUpdate, releaseCatalog, onFetchReleases, onInstallSpecificRelease, onBetaChannelChanged);
                    break;
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        if (!resetClicked && (_hasPendingLiveSync || _draft != draftBeforeRender) && onLiveSettingsChanged is not null)
        {
            _hasPendingLiveSync = false;
            bool geometryChanged = !string.Equals(_draft.DisplayMode, draftBeforeRender.DisplayMode, StringComparison.Ordinal) ||
                                   !string.Equals(_draft.Resolution, draftBeforeRender.Resolution, StringComparison.Ordinal);
            if (!geometryChanged)
                onLiveSettingsChanged(_draft);
        }
    }

    private void RenderAppearanceSection(FormGrid form)
    {
        int accIdx = Math.Max(0, Array.IndexOf(AccentPresets, _draft.AccentPreset));
        form.DrawRowLabel("Theme Accent");
        ImGui.SetNextItemWidth(form.CtrlW);
        if (ImGui.Combo("##Theme Accent", ref accIdx, AccentPresets, AccentPresets.Length))
            _draft = _draft with { AccentPreset = AccentPresets[accIdx] };

        int modeIdx = Math.Max(0, Array.IndexOf(DisplayModes, _draft.DisplayMode));
        form.DrawRowLabel("Display Mode");
        ImGui.SetNextItemWidth(form.CtrlW);
        if (ImGui.Combo("##Display Mode", ref modeIdx, DisplayModes, DisplayModes.Length))
            _draft = _draft with { DisplayMode = DisplayModes[modeIdx] };

        int resIdx = Math.Max(0, Array.IndexOf(Resolutions, _draft.Resolution));
        form.DrawRowLabel("Windowed Target Resolution");
        ImGui.SetNextItemWidth(form.CtrlW);
        if (ImGui.Combo("##Windowed Target Resolution", ref resIdx, Resolutions, Resolutions.Length))
            _draft = _draft with { Resolution = Resolutions[resIdx] };

        ImGui.Dummy(new Vector2(0, 6f));
        ImGui.SetCursorPosX(form.StartX);
        ThemePalette.TextWrappedColored(
            ThemePalette.TextMuted,
            "Accent preview applies across sidebar selection, cards, and 3D arena grid glow.",
            form.StartX + form.PanelInnerW);
    }

    private void RenderWeaponsSection(float panelInnerW, Vector4 softAccent)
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

        if (showWeapon)
        {
            bool autoMatch = wpn.AutoMatchScenario;
            if (ImGui.Checkbox("Auto-match appropriate weapon to each scenario", ref autoMatch))
            {
                _draft = _draft with { Weapon = wpn with { AutoMatchScenario = autoMatch } };
                wpn = _draft.Weapon;
            }
        }

        ImGui.Dummy(new Vector2(0, 4f));
        ThemePalette.TextColored(ThemePalette.TextSecondary, "Select Loadout Mode / Manual Weapon:");
        ImGui.Dummy(new Vector2(0, 4f));

        float boxW = MathF.Min(700f, panelInnerW);
        const float btnGap = 8f;
        int cols = boxW >= 540f ? 3 : 2;
        float btnW = MathF.Floor((boxW - btnGap * (cols - 1)) / cols);

        bool isAuto = showWeapon && wpn.AutoMatchScenario;
        var choices = new (string Label, bool Selected, WeaponViewmodelSettings NextState)[]
        {
            ("Auto (Scenario Match)", isAuto, wpn with { ShowWeapon = true, AutoMatchScenario = true, WeaponKind = wpn.WeaponKind == TrainingWeaponKind.None ? TrainingWeaponKind.AssaultRifle : wpn.WeaponKind }),
            ("Assault Rifle", showWeapon && !wpn.AutoMatchScenario && wpn.WeaponKind == TrainingWeaponKind.AssaultRifle, wpn with { ShowWeapon = true, AutoMatchScenario = false, WeaponKind = TrainingWeaponKind.AssaultRifle }),
            ("Sniper Rifle", showWeapon && !wpn.AutoMatchScenario && wpn.WeaponKind == TrainingWeaponKind.Sniper, wpn with { ShowWeapon = true, AutoMatchScenario = false, WeaponKind = TrainingWeaponKind.Sniper }),
            ("Tactical Pistol", showWeapon && !wpn.AutoMatchScenario && wpn.WeaponKind == TrainingWeaponKind.Pistol, wpn with { ShowWeapon = true, AutoMatchScenario = false, WeaponKind = TrainingWeaponKind.Pistol }),
            ("Tactical SMG", showWeapon && !wpn.AutoMatchScenario && wpn.WeaponKind == TrainingWeaponKind.Smg, wpn with { ShowWeapon = true, AutoMatchScenario = false, WeaponKind = TrainingWeaponKind.Smg }),
            ("Combat Shotgun", showWeapon && !wpn.AutoMatchScenario && wpn.WeaponKind == TrainingWeaponKind.Shotgun, wpn with { ShowWeapon = true, AutoMatchScenario = false, WeaponKind = TrainingWeaponKind.Shotgun }),
            ("Hide Weapon", !showWeapon, wpn with { ShowWeapon = false, AutoMatchScenario = false, WeaponKind = TrainingWeaponKind.None }),
        };

        for (int i = 0; i < choices.Length; i++)
        {
            if (i % cols != 0)
                ImGui.SameLine(0f, btnGap);

            var choice = choices[i];
            string presetOverride = !showWeapon && choice.NextState.WeaponKind == TrainingWeaponKind.None
                ? "Violet"
                : _draft.AccentPreset;
            bool clicked = choice.Selected
                ? ThemePalette.PrimaryButton($"{choice.Label}##wpn_{i}", presetOverride, new Vector2(btnW, 34f))
                : ThemePalette.SecondaryButton($"{choice.Label}##wpn_{i}", new Vector2(btnW, 34f));

            if (clicked)
                _draft = _draft with { Weapon = choice.NextState };
        }

        ImGui.Dummy(new Vector2(0, 6f));
        bool leftHanded = _draft.Weapon.LeftHanded;
        if (ImGui.Checkbox("Left-Handed Weapon Viewmodel", ref leftHanded))
            _draft = _draft with { Weapon = _draft.Weapon with { LeftHanded = leftHanded } };

        ImGui.Dummy(new Vector2(0, 6f));
        float infoBoxH = boxW < 540f ? 268f : 230f;
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgNested);
        if (ImGui.BeginChild("weapon_info_box", new Vector2(boxW, infoBoxH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            float wrapRight = ImGui.GetCursorPosX() + boxW - 32f;
            ThemePalette.TextColored(softAccent, "5-Weapon Arsenal & Scenario Auto-Match");
            ImGui.Dummy(new Vector2(0, 4f));
            ThemePalette.TextWrappedColored(
                ThemePalette.TextSecondary,
                "• Tactical Pistol: Lightweight high-clarity sidearm auto-selected for Gridshot, Microshot, Sixshot, Flicking, and Precision.",
                wrapRight);
            ThemePalette.TextWrappedColored(
                ThemePalette.TextSecondary,
                "• Tactical SMG: Fast-cycling PDW with extended foregrip & laser module for Reactive Tracking and Target Switching.",
                wrapRight);
            ThemePalette.TextWrappedColored(
                ThemePalette.TextSecondary,
                "• Assault Rifle: Balanced carbine with reflex optic tuned for Tracking, Dummy Practice, and Tactical Slide & Combat.",
                wrapRight);
            ThemePalette.TextWrappedColored(
                ThemePalette.TextSecondary,
                "• Combat Shotgun: Heavy multi-pellet pump shotgun firing a 5-pellet spread cone, auto-matched for Speed Training.",
                wrapRight);
            ThemePalette.TextWrappedColored(
                ThemePalette.TextSecondary,
                "• Sniper Rifle: Long-barrel bolt-action with elevated optical scope stadia on Right-Click ADS for Sniper Practice.",
                wrapRight);
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }

    private void RenderOnlineAntiCheatSection(
        ImGuiController imgui,
        FormGrid form,
        Vector4 softAccent,
        AntiCheatReport? report,
        RankedProfile? rankedProfile,
        Action? onRefreshOnlineBoard)
    {
        var online = _draft.OnlineRank;

        string handleBuf = online.PlayerHandle ?? "ORBAIM_Player";
        form.DrawRowLabel("Archnemesis Online Handle");
        ImGui.SetNextItemWidth(form.CtrlW);
        if (ImGui.InputText("##Archnemesis Online Handle", ref handleBuf, 24))
            _draft = _draft with { OnlineRank = online with { PlayerHandle = OnlineLeaderboardLogic.SanitizeHandle(handleBuf) } };

        string endpointBuf = online.LeaderboardEndpointUrl ?? string.Empty;
        form.DrawRowLabel("Leaderboard Feed URL (Optional HTTPS)");
        ImGui.SetNextItemWidth(form.WideCtrlW);
        if (ImGui.InputTextWithHint("##Leaderboard Feed URL (Optional HTTPS)", OnlineLeaderboardLogic.DefaultSnapshotUrl, ref endpointBuf, 256))
            _draft = _draft with { OnlineRank = _draft.OnlineRank with { LeaderboardEndpointUrl = endpointBuf.Trim() } };

        ImGui.Dummy(new Vector2(0, 2f));
        ImGui.SetCursorPosX(form.StartX);
        bool autoSync = _draft.OnlineRank.AutoSyncArchnemesis;
        if (ImGui.Checkbox("Auto-sync Online Archnemesis Top 100 (#100 - #1) leaderboard", ref autoSync))
            _draft = _draft with { OnlineRank = _draft.OnlineRank with { AutoSyncArchnemesis = autoSync } };

        ImGui.Dummy(new Vector2(0, 6f));

        var acReport = report ?? AntiCheatMonitor.CreateCleanBaseline();
        Vector4 acCol = acReport.Verdict switch
        {
            AntiCheatVerdict.Clean when acReport.IntegrityValid => ThemePalette.Emerald,
            AntiCheatVerdict.Flagged => ThemePalette.Rose,
            _ => ThemePalette.Amber
        };

        float boxW = MathF.Min(680f, form.PanelInnerW);
        float boxH = boxW < 540f ? 248f : 224f;
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgNested);
        ImGui.PushStyleColor(ImGuiCol.Border, acCol);
        if (ImGui.BeginChild("ac_shield_box", new Vector2(boxW, boxH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            float wrapRight = ImGui.GetCursorPosX() + boxW - 32f;
            ThemePalette.TextWrappedColored(acCol, $"ORBAIM ANTI-CHEAT SHIELD · {acReport.BadgeLabel.ToUpperInvariant()}", wrapRight);
            ImGui.Dummy(new Vector2(0, 2f));
            ThemePalette.TextWrappedColored(ThemePalette.TextPrimary, acReport.Summary, wrapRight);

            ImGui.Dummy(new Vector2(0, 4f));
            ImGui.PushFont(imgui.MonoFont);
            ThemePalette.TextWrappedColored(
                ThemePalette.TextSecondary,
                string.Format(
                    CultureInfo.InvariantCulture,
                    "Hardware Raw Input Ratio: {0:F1}% · Injected Events: {1} · Clock Drift: {2:F1}%",
                    acReport.HardwareInputRatio * 100.0,
                    acReport.InjectedEvents,
                    acReport.ClockDriftRatio * 100.0),
                wrapRight);
            ThemePalette.TextColored(
                ThemePalette.TextSecondary,
                $"SQLite Integrity Seal: {(acReport.IntegrityValid ? "Valid (SHA-256 Verified)" : "Mismatch Detected")}");
            ImGui.PopFont();

            bool isArch = rankedProfile is not null &&
                          RankCalculator.ResolveRank(rankedProfile.Elo, rankedProfile.MatchesPlayed).Tier == RankTier.Archnemesis;
            ImGui.Dummy(new Vector2(0, 4f));
            ThemePalette.TextWrappedColored(
                isArch ? softAccent : ThemePalette.TextMuted,
                isArch
                    ? "Archnemesis (2,500+ ELO) unlocked: Your verified matches qualify for Online Rank Top 100 - #1."
                    : "Online Rank Exclusion Policy: Players below Archnemesis (2,500 ELO) or flagged by Anti-Cheat cannot appear on the Online Top 100 - #1 ladder.",
                wrapRight);

            if (onRefreshOnlineBoard is not null)
            {
                ImGui.Dummy(new Vector2(0, 8f));
                if (ThemePalette.SecondaryButton("Sync Online Archnemesis Board", new Vector2(246f, 32f)))
                    onRefreshOnlineBoard();
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor(2);
    }

    private void RenderAimingAdsSection(ImGuiController imgui, FormGrid form, Vector4 softAccent)
    {
        var ads = _draft.Ads;

        bool enabled = ads.Enabled;
        if (ImGui.Checkbox("Enable Aim Down Sights (ADS)", ref enabled))
            _draft = _draft with { Ads = ads with { Enabled = enabled } };

        ImGui.Dummy(new Vector2(0, 4f));

        int btnIdx = (int)ads.ActivationButton;
        form.DrawRowLabel("ADS Activation Button");
        ImGui.SetNextItemWidth(form.CtrlW);
        if (ImGui.Combo("##ADS Activation Button", ref btnIdx, AdsButtonLabels, AdsButtonLabels.Length))
            _draft = _draft with { Ads = ads with { ActivationButton = (AdsActivationButton)btnIdx } };

        int modeIdx = (int)ads.Mode;
        form.DrawRowLabel("Activation Mode");
        ImGui.SetNextItemWidth(form.CtrlW);
        if (ImGui.Combo("##Activation Mode", ref modeIdx, AdsModeLabels, AdsModeLabels.Length))
            _draft = _draft with { Ads = ads with { Mode = (AdsActivationMode)modeIdx } };

        float sensMult = ads.SensitivityMultiplier;
        form.DrawRowLabel("ADS Sensitivity Multiplier");
        ImGui.SetNextItemWidth(form.SliderW);
        if (ImGui.SliderFloat("##ADS Sensitivity Multiplier", ref sensMult, 0.20f, 1.50f, " "))
            _draft = _draft with { Ads = ads with { SensitivityMultiplier = MathF.Round(sensMult, 2) } };
        form.DrawValuePill(imgui, string.Format(CultureInfo.InvariantCulture, "{0:F2}x", sensMult));

        float fovMult = ads.FovMultiplier;
        form.DrawRowLabel("ADS FOV / Zoom Multiplier");
        ImGui.SetNextItemWidth(form.SliderW);
        if (ImGui.SliderFloat("##ADS FOV / Zoom Multiplier", ref fovMult, 0.45f, 1.00f, " "))
            _draft = _draft with { Ads = ads with { FovMultiplier = MathF.Round(fovMult, 2) } };
        form.DrawValuePill(imgui, string.Format(CultureInfo.InvariantCulture, "{0:F2}x", fovMult));

        float speed = ads.TransitionSpeed;
        form.DrawRowLabel("Transition Speed");
        ImGui.SetNextItemWidth(form.SliderW);
        if (ImGui.SliderFloat("##Transition Speed", ref speed, 4f, 36f, " "))
            _draft = _draft with { Ads = ads with { TransitionSpeed = MathF.Round(speed) } };
        form.DrawValuePill(imgui, string.Format(CultureInfo.InvariantCulture, "{0:F0}", MathF.Round(speed)));

        float baseFov = _draft.Fov;
        form.DrawRowLabel("Base Hipfire FOV (deg)");
        ImGui.SetNextItemWidth(form.SliderW);
        if (ImGui.SliderFloat("##Base Hipfire FOV (deg)", ref baseFov, 70f, 120f, " "))
            _draft = _draft with { Fov = MathF.Round(baseFov) };
        form.DrawValuePill(imgui, string.Format(CultureInfo.InvariantCulture, "{0:F0}°", MathF.Round(baseFov)));

        ImGui.Dummy(new Vector2(0, 6f));
        float zoomedFov = Math.Clamp(_draft.Fov * _draft.Ads.FovMultiplier, 30f, 125f);
        double adsCm360 = MouseSensitivityConverter.ComputeCmPer360(_draft.Sensitivity * _draft.Ads.SensitivityMultiplier, _draft.Dpi);
        ImGui.SetCursorPosX(form.StartX);
        ImGui.PushFont(imgui.MonoFont);
        ThemePalette.TextWrappedColored(
            softAccent,
            string.Format(CultureInfo.InvariantCulture, "Effective ADS FOV: {0:F1}° · ADS cm/360°: {1:F2} cm", zoomedFov, adsCm360),
            form.StartX + form.PanelInnerW);
        ImGui.PopFont();

        ImGui.Dummy(new Vector2(0, 6f));
        ImGui.SetCursorPosX(form.StartX);
        if (ThemePalette.SecondaryButton("Reset ADS to Defaults", new Vector2(196f, 34f)))
        {
            _draft = _draft with { Ads = new AdsSettings() };
        }
    }

    private void RenderSystemTraySection(FormGrid form, Vector4 softAccent)
    {
        var tray = _draft.SystemTray;

        bool minToTray = tray.MinimizeToTray;
        if (ImGui.Checkbox("Minimize to System Tray", ref minToTray))
            _draft = _draft with { SystemTray = tray with { MinimizeToTray = minToTray } };

        bool startMin = tray.StartMinimizedToTray;
        if (ImGui.Checkbox("Start Minimized to System Tray", ref startMin))
            _draft = _draft with { SystemTray = tray with { StartMinimizedToTray = startMin } };

        ImGui.Dummy(new Vector2(0, 4f));
        int closeIdx = (int)tray.CloseBehavior;
        form.DrawRowLabel("Close Button Behavior (X)");
        ImGui.SetNextItemWidth(form.CtrlW);
        if (ImGui.Combo("##Close Button Behavior (X)", ref closeIdx, CloseBehaviorLabels, CloseBehaviorLabels.Length))
            _draft = _draft with { SystemTray = tray with { CloseBehavior = (CloseButtonBehavior)closeIdx } };

        ImGui.Dummy(new Vector2(0, 6f));
        float boxW = MathF.Min(680f, form.PanelInnerW);
        float boxH = boxW < 520f ? 136f : 118f;
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgNested);
        if (ImGui.BeginChild("tray_info_box", new Vector2(boxW, boxH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            ThemePalette.TextColored(softAccent, "Tray Integration Behavior");
            ImGui.Dummy(new Vector2(0, 2f));
            ThemePalette.TextWrappedColored(
                ThemePalette.TextSecondary,
                "Left-clicking the ORBAIM tray icon restores your previous window size and position cleanly. Right-clicking opens quick actions for Open ORBAIM, Show/Hide Window, Crosshair Overlay toggle, Settings, and Exit.",
                ImGui.GetCursorPosX() + boxW - 32f);
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.Dummy(new Vector2(0, 6f));
        ImGui.SetCursorPosX(form.StartX);
        if (ThemePalette.SecondaryButton("Reset System Tray Defaults", new Vector2(220f, 34f)))
        {
            _draft = _draft with { SystemTray = new SystemTraySettings() };
        }
    }

    private void RenderCrosshairSection(
        ImGuiController imgui,
        float deltaSeconds,
        float panelInnerW,
        Action<CrosshairSettings>? onLiveCrosshairChanged,
        IReadOnlyList<CrosshairPreset>? presets,
        Action<CrosshairPreset>? onSavePreset,
        Action? onOpenOverlayTab)
    {
        if (onOpenOverlayTab is not null)
        {
            if (ThemePalette.SecondaryButton("Open External Crosshair Overlay Manager >", new Vector2(MathF.Min(316f, panelInnerW), 32f)))
                onOpenOverlayTab();
            ImGui.Dummy(new Vector2(0, 6f));
        }

        float studioW = MathF.Min(720f, panelInnerW);
        var updatedCh = _studioPanel.Render(
            imgui,
            _draft.AccentPreset,
            _draft.Crosshair,
            deltaSeconds,
            studioW,
            presets,
            onSavePreset,
            showHitmarkerOption: true);

        if (updatedCh != _draft.Crosshair)
        {
            _draft = _draft with { Crosshair = updatedCh };
            onLiveCrosshairChanged?.Invoke(updatedCh);
        }
    }

    private void RenderPerformanceSection(FormGrid form, Vector4 softAccent)
    {
        int fpsIdx = Math.Max(0, Array.IndexOf(FpsValues, _draft.FpsLimit));
        form.DrawRowLabel("FPS Limit Target");
        ImGui.SetNextItemWidth(form.CtrlW);
        if (ImGui.Combo("##FPS Limit Target", ref fpsIdx, FpsLabels, FpsLabels.Length))
            _draft = _draft with { FpsLimit = FpsValues[fpsIdx] };

        int qualIdx = Math.Max(0, Array.IndexOf(QualityLevels, _draft.GraphicsQuality));
        form.DrawRowLabel("3D Arena Graphics Quality");
        ImGui.SetNextItemWidth(form.CtrlW);
        if (ImGui.Combo("##3D Arena Graphics Quality", ref qualIdx, QualityLevels, QualityLevels.Length))
            _draft = _draft with { GraphicsQuality = QualityLevels[qualIdx] };

        ImGui.Dummy(new Vector2(0, 2f));
        ImGui.SetCursorPosX(form.StartX);
        bool vsync = _draft.VSync;
        if (ImGui.Checkbox("Enable VSync (Synchronize to Monitor Refresh)", ref vsync))
            _draft = _draft with { VSync = vsync };

        ImGui.Dummy(new Vector2(0, 6f));
        ImGui.SetCursorPosX(form.StartX);
        ThemePalette.TextWrappedColored(
            softAccent,
            "Tray & Minimized Power Saving: OpenGL rendering pauses automatically when minimized or hidden to tray.",
            form.StartX + form.PanelInnerW);
    }

    private void RenderInputSection(ImGuiController imgui, FormGrid form, Vector4 softAccent)
    {
        if (!string.IsNullOrWhiteSpace(_draft.ActiveConfigProfileName))
        {
            ImGui.SetCursorPosX(form.StartX);
            ThemePalette.TextColored(ThemePalette.Emerald, $"Active Config Profile: {_draft.ActiveConfigProfileName}");
            ImGui.SameLine(0f, 12f);
            if (ThemePalette.SecondaryButton("Clear Profile Tag", new Vector2(128f, 24f)))
                _draft = _draft with { ActiveConfigProfileName = string.Empty };
            ImGui.Dummy(new Vector2(0, 4f));
        }

        float sens = (float)_draft.Sensitivity;
        form.DrawRowLabel("Base Hipfire Sensitivity");
        ImGui.SetNextItemWidth(form.SliderW);
        if (ImGui.SliderFloat("##Base Hipfire Sensitivity", ref sens, 0.05f, 5.0f, " "))
            _draft = _draft with { Sensitivity = Math.Round(sens, 3) };
        form.DrawValuePill(imgui, string.Format(CultureInfo.InvariantCulture, "{0:F2}", sens));

        float sensX = (float)_draft.SensitivityX;
        form.DrawRowLabel("Horizontal Sensitivity Scale (X)");
        ImGui.SetNextItemWidth(form.SliderW);
        if (ImGui.SliderFloat("##Horizontal Sensitivity Scale (X)", ref sensX, 0.10f, 3.00f, " "))
            _draft = _draft with { SensitivityX = Math.Round(sensX, 2) };
        form.DrawValuePill(imgui, string.Format(CultureInfo.InvariantCulture, "{0:F2}x", sensX));

        float sensY = (float)_draft.SensitivityY;
        form.DrawRowLabel("Vertical Sensitivity Scale (Y)");
        ImGui.SetNextItemWidth(form.SliderW);
        if (ImGui.SliderFloat("##Vertical Sensitivity Scale (Y)", ref sensY, 0.10f, 3.00f, " "))
            _draft = _draft with { SensitivityY = Math.Round(sensY, 2) };
        form.DrawValuePill(imgui, string.Format(CultureInfo.InvariantCulture, "{0:F2}x", sensY));

        ImGui.SetCursorPosX(form.StartX);
        bool invertX = _draft.InvertX;
        if (ImGui.Checkbox("Invert Look X", ref invertX))
            _draft = _draft with { InvertX = invertX };
        ImGui.SameLine(0f, 20f);
        bool invertY = _draft.InvertY;
        if (ImGui.Checkbox("Invert Look Y", ref invertY))
            _draft = _draft with { InvertY = invertY };

        int dpi = _draft.Dpi;
        form.DrawRowLabel("Mouse DPI");
        ImGui.SetNextItemWidth(form.CtrlW);
        if (ImGui.InputInt("##Mouse DPI", ref dpi, 50, 200))
            _draft = _draft with { Dpi = Math.Clamp(dpi, 100, 16000) };

        float fov = _draft.Fov;
        form.DrawRowLabel("Camera FOV (deg)");
        ImGui.SetNextItemWidth(form.SliderW);
        if (ImGui.SliderFloat("##Camera FOV (deg)", ref fov, 70f, 120f, " "))
            _draft = _draft with { Fov = MathF.Round(fov) };
        form.DrawValuePill(imgui, string.Format(CultureInfo.InvariantCulture, "{0:F0}°", MathF.Round(fov)));

        ImGui.Dummy(new Vector2(0, 6f));
        double cm360 = MouseSensitivityConverter.ComputeCmPer360(_draft.Sensitivity * _draft.SensitivityX, _draft.Dpi);
        ImGui.SetCursorPosX(form.StartX);
        ImGui.PushFont(imgui.MonoFont);
        ThemePalette.TextWrappedColored(
            softAccent,
            string.Format(CultureInfo.InvariantCulture, "Hipfire cm/360°: {0:F2} cm · Yaw Scale: 0.022° per raw count", cm360),
            form.StartX + form.PanelInnerW);
        ImGui.PopFont();
        ImGui.Dummy(new Vector2(0, 2f));
        ImGui.SetCursorPosX(form.StartX);
        ThemePalette.TextWrappedColored(
            ThemePalette.Emerald,
            "Windows Raw Input (WM_INPUT) is active during drills, bypassing OS pointer acceleration.",
            form.StartX + form.PanelInnerW);

        ImGui.Dummy(new Vector2(0, 10f));
        ImGui.Separator();
        ImGui.Dummy(new Vector2(0, 8f));

        ImGui.SetCursorPosX(form.StartX);
        ThemePalette.TextColored(softAccent, "Movement & Slide Controls (Tactical Slide & Combat)");
        ImGui.Dummy(new Vector2(0, 4f));

        var mv = _draft.Movement;
        DrawKeybindRow(form, "Move Forward", "Forward", mv.MoveForwardKey);
        DrawKeybindRow(form, "Move Backward", "Backward", mv.MoveBackwardKey);
        DrawKeybindRow(form, "Move Left", "Left", mv.MoveLeftKey);
        DrawKeybindRow(form, "Move Right", "Right", mv.MoveRightKey);
        DrawKeybindRow(form, "Primary Slide", "Slide", mv.SlideKey);
        DrawKeybindRow(form, "Alternate Slide", "AltSlide", mv.AlternateSlideKey);
        DrawKeybindRow(form, "Jump", "Jump", mv.JumpKey);

        ImGui.Dummy(new Vector2(0, 2f));
        ImGui.SetCursorPosX(form.StartX);
        bool easySlide = mv.EasySlide;
        if (ImGui.Checkbox("Easy Slide (Tap triggers full kinetic slide lunge without holding)", ref easySlide))
            _draft = _draft with { Movement = _draft.Movement with { EasySlide = easySlide } };

        ImGui.SetCursorPosX(form.StartX);
        bool toggleSlide = mv.ToggleSlide;
        if (ImGui.Checkbox("Toggle Slide / Crouch (Press again to cancel active slide)", ref toggleSlide))
            _draft = _draft with { Movement = _draft.Movement with { ToggleSlide = toggleSlide } };

        ImGui.SetCursorPosX(form.StartX);
        bool autoSprint = mv.AutoSprint;
        if (ImGui.Checkbox("Auto Sprint (Full tactical run speed by default)", ref autoSprint))
            _draft = _draft with { Movement = _draft.Movement with { AutoSprint = autoSprint } };

        ImGui.Dummy(new Vector2(0, 4f));
        float moveSpd = _draft.Movement.MoveSpeed;
        form.DrawRowLabel("Walk Speed (m/s)");
        ImGui.SetNextItemWidth(form.SliderW);
        if (ImGui.SliderFloat("##Walk Speed (m/s)", ref moveSpd, 4.5f, 12.0f, " "))
            _draft = _draft with { Movement = _draft.Movement with { MoveSpeed = MathF.Round(moveSpd, 1) } };
        form.DrawValuePill(imgui, string.Format(CultureInfo.InvariantCulture, "{0:F1}", _draft.Movement.MoveSpeed));

        float slideSpd = _draft.Movement.SlideBoostSpeed;
        form.DrawRowLabel("Slide Boost Speed (m/s)");
        ImGui.SetNextItemWidth(form.SliderW);
        if (ImGui.SliderFloat("##Slide Boost Speed (m/s)", ref slideSpd, 9.0f, 20.0f, " "))
            _draft = _draft with { Movement = _draft.Movement with { SlideBoostSpeed = MathF.Round(slideSpd, 1) } };
        form.DrawValuePill(imgui, string.Format(CultureInfo.InvariantCulture, "{0:F1}", _draft.Movement.SlideBoostSpeed));

        ImGui.Dummy(new Vector2(0, 6f));
        ImGui.SetCursorPosX(form.StartX);
        if (ThemePalette.SecondaryButton("Reset Movement & Slide Defaults", new Vector2(246f, 34f)))
        {
            _capturingBindSlot = null;
            _draft = _draft with { Movement = new MovementSettings() };
        }
    }

    private void DrawKeybindRow(FormGrid form, string label, string slotId, string currentKey)
    {
        bool capturing = string.Equals(_capturingBindSlot, slotId, StringComparison.Ordinal);
        form.DrawRowLabel(label);
        string btnText = capturing
            ? $"Press any key (Esc to cancel)##bind_{slotId}"
            : $"{currentKey}  (Click to Rebind)##bind_{slotId}";
        bool clicked = capturing
            ? ThemePalette.PrimaryButton(btnText, _draft.AccentPreset, new Vector2(form.CtrlW, 30f))
            : ThemePalette.SecondaryButton(btnText, new Vector2(form.CtrlW, 30f));

        if (clicked)
            _capturingBindSlot = capturing ? null : slotId;
    }

    private void RenderAudioSection(ImGuiController imgui, FormGrid form)
    {
        float volPct = _draft.MasterVolume * 100f;
        form.DrawRowLabel("Master Volume");
        ImGui.SetNextItemWidth(form.SliderW);
        if (ImGui.SliderFloat("##Master Volume", ref volPct, 0f, 100f, " "))
            _draft = _draft with { MasterVolume = Math.Clamp(volPct / 100f, 0f, 1f) };
        form.DrawValuePill(imgui, string.Format(CultureInfo.InvariantCulture, "{0:F0}%", MathF.Round(volPct)));

        ImGui.Dummy(new Vector2(0, 6f));
        ImGui.SetCursorPosX(form.StartX);
        ThemePalette.TextWrappedColored(
            ThemePalette.TextSecondary,
            "Synthesizes low-latency hit confirmation, target destruction chime, tactical slide whoosh, incoming hit thud, miss tick, and session completion cues via native Windows Audio.",
            form.StartX + form.PanelInnerW);
    }

    private void RenderUpdatesSection(
        ImGuiController imgui,
        float panelInnerW,
        Vector4 softAccent,
        UpdaterStatusSnapshot? snap,
        Action? onCheckUpdates,
        Action? onDownloadInstallUpdate,
        ReleaseCatalogSnapshot? releaseCatalog,
        Action? onFetchReleases,
        Action<ReleaseEntryInfo>? onInstallSpecificRelease,
        Action<bool>? onBetaChannelChanged)
    {
        bool autoCheck = _draft.AutoCheckForUpdates;
        if (ImGui.Checkbox("Automatically check for updates on launch", ref autoCheck))
            _draft = _draft with { AutoCheckForUpdates = autoCheck };

        bool includeBeta = _draft.IncludeBetaUpdates;
        if (ImGui.Checkbox("Receive Beta (-beta Pre-release) updates", ref includeBeta))
        {
            _draft = _draft with { IncludeBetaUpdates = includeBeta };
            onBetaChannelChanged?.Invoke(includeBeta);
        }

        ImGui.Dummy(new Vector2(0, 6f));

        float boxW = MathF.Min(680f, panelInnerW);
        float cardH = boxW < 520f ? 250f : 230f;
        string curVer = snap?.CurrentVersion ?? UpdateManifestLogic.GetAssemblySemver();
        bool busy = snap is not null && snap.State is AutoUpdaterState.Checking or AutoUpdaterState.Downloading or AutoUpdaterState.Verifying;

        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgNested);
        if (ImGui.BeginChild("upd_status_card", new Vector2(boxW, cardH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            float wrapRight = ImGui.GetCursorPosX() + boxW - 32f;
            ThemePalette.TextColored(ThemePalette.TextMuted, "INSTALLED VERSION");
            ImGui.PushFont(imgui.DisplayFont);
            ThemePalette.TextColored(softAccent, $"ORBAIM v{curVer}");
            ImGui.PopFont();
            ThemePalette.TextColored(
                _draft.IncludeBetaUpdates ? ThemePalette.Amber : ThemePalette.Emerald,
                _draft.IncludeBetaUpdates
                    ? "Update Channel: Beta Pre-releases Enabled (-beta)"
                    : "Update Channel: Stable Releases Only (Beta skipped)");

            if (snap is not null)
            {
                Vector4 tone = snap.State switch
                {
                    AutoUpdaterState.UpToDate or AutoUpdaterState.ReadyToInstall => ThemePalette.Emerald,
                    AutoUpdaterState.UpdateAvailable => ThemePalette.Sky,
                    AutoUpdaterState.Error => ThemePalette.Rose,
                    _ => ThemePalette.TextSecondary
                };
                ThemePalette.TextWrappedColored(tone, snap.StatusMessage, wrapRight);

                if (snap.State is AutoUpdaterState.Downloading or AutoUpdaterState.Verifying)
                {
                    ImGui.Dummy(new Vector2(0, 4f));
                    ImGui.ProgressBar(snap.DownloadProgress, new Vector2(boxW - 32f, 20f));
                }
                else if (!string.IsNullOrWhiteSpace(snap.ExpectedSha256))
                {
                    ImGui.PushFont(imgui.MonoFont);
                    ThemePalette.TextColored(ThemePalette.TextMuted, $"SHA-256: {snap.ExpectedSha256[..Math.Min(32, snap.ExpectedSha256.Length)]}...");
                    ImGui.PopFont();
                }

                ImGui.Dummy(new Vector2(0, 8f));
                if (ThemePalette.SecondaryButton(busy ? "Working..." : "Check for Updates", new Vector2(180f, 34f)) && !busy)
                    onCheckUpdates?.Invoke();

                if (snap.UpdateAvailable)
                {
                    ImGui.SameLine(0f, 8f);
                    if (ThemePalette.PrimaryButton($"Download & Install {snap.LatestTag}", _draft.AccentPreset, new Vector2(246f, 34f)) && !busy)
                        onDownloadInstallUpdate?.Invoke();
                }
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.Dummy(new Vector2(0, 10f));

        // Opt-In Version History & Manual Downgrade Card
        float downgradeCardH = 312f;
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgNested);
        if (ImGui.BeginChild("upd_downgrade_card", new Vector2(boxW, downgradeCardH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            float wrapRight = ImGui.GetCursorPosX() + boxW - 32f;
            ThemePalette.TextColored(ThemePalette.Amber, "OPT-IN VERSION SWITCHER & DOWNGRADE");
            ThemePalette.TextWrappedColored(
                ThemePalette.TextSecondary,
                "ORBAIM never downgrades automatically. Only load and install an older version below if you explicitly want to roll back; your SQLite orbaim.db database is preserved.",
                wrapRight);
            ImGui.Dummy(new Vector2(0, 4f));

            bool loadingCatalog = releaseCatalog?.IsLoading ?? false;
            if (ThemePalette.SecondaryButton(loadingCatalog ? "Loading Releases..." : "Load Published Releases", new Vector2(210f, 30f)) && !loadingCatalog)
            {
                _confirmDowngradeOptIn = false;
                onFetchReleases?.Invoke();
            }

            if (releaseCatalog is not null && !string.IsNullOrWhiteSpace(releaseCatalog.ErrorMessage))
            {
                ImGui.SameLine(0f, 10f);
                ThemePalette.TextColored(ThemePalette.Amber, releaseCatalog.ErrorMessage);
            }

            ImGui.Dummy(new Vector2(0, 4f));
            var releases = releaseCatalog?.Releases ?? [];
            ReleaseEntryInfo? selectedRel = null;

            ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
            if (ImGui.BeginChild("upd_release_list", new Vector2(boxW - 32f, 128f), ImGuiChildFlags.Border))
            {
                if (releases.Count == 0)
                {
                    ThemePalette.TextColored(ThemePalette.TextMuted, loadingCatalog
                        ? "Fetching GitHub release history..."
                        : "Click 'Load Published Releases' to view downloadable versions for opt-in downgrade.");
                }
                else
                {
                    foreach (var rel in releases)
                    {
                        int cmp = UpdateManifestLogic.CompareVersions(rel.VersionLabel, curVer);
                        string betaTag = rel.IsPrerelease ? " [Beta]" : string.Empty;
                        string badge = cmp == 0
                            ? $"Installed{betaTag}"
                            : cmp < 0
                                ? $"Downgrade{betaTag}"
                                : $"Upgrade{betaTag}";
                        string sizeStr = rel.InstallerSizeBytes > 0
                            ? $"{rel.InstallerSizeBytes / (1024.0 * 1024.0):F1} MB"
                            : "Installer";
                        string datePart = rel.PublishedAtIso.Length >= 10 ? rel.PublishedAtIso[..10] : "";
                        string rowText = $"{rel.TagName,-15} · {badge,-19} · {sizeStr,-8} · {datePart}";

                        bool isSel = string.Equals(_selectedReleaseTag, rel.TagName, StringComparison.OrdinalIgnoreCase);
                        if (isSel)
                            selectedRel = rel;

                        if (ImGui.Selectable($"{rowText}##rel_{rel.TagName}", isSel))
                        {
                            _selectedReleaseTag = rel.TagName;
                            _confirmDowngradeOptIn = false;
                            selectedRel = rel;
                        }
                    }
                }
            }
            ImGui.EndChild();
            ImGui.PopStyleColor();

            ImGui.Dummy(new Vector2(0, 4f));
            bool canSelectTarget = selectedRel is not null &&
                                   UpdateManifestLogic.CompareVersions(selectedRel.VersionLabel, curVer) != 0;

            if (canSelectTarget)
            {
                bool isDowngrade = UpdateManifestLogic.CompareVersions(selectedRel!.VersionLabel, curVer) < 0;
                string optLabel = isDowngrade
                    ? $"I want to manually downgrade ORBAIM from v{curVer} to {selectedRel.TagName}"
                    : $"I want to manually install {selectedRel.TagName}";
                ImGui.Checkbox(optLabel, ref _confirmDowngradeOptIn);

                if (_confirmDowngradeOptIn && !busy)
                {
                    string cta = isDowngrade
                        ? $"Install Downgrade ({selectedRel.TagName})"
                        : $"Install {selectedRel.TagName}";
                    if (ThemePalette.PrimaryButton(cta, "Violet", new Vector2(260f, 32f)))
                    {
                        _confirmDowngradeOptIn = false;
                        onInstallSpecificRelease?.Invoke(selectedRel);
                    }
                }
            }
            else if (selectedRel is not null)
            {
                ThemePalette.TextColored(ThemePalette.Emerald, $"{selectedRel.TagName} is already installed.");
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.Dummy(new Vector2(0, 6f));
        ThemePalette.TextWrappedColored(
            ThemePalette.TextMuted,
            "Stable mode checks /releases/latest and ignores -beta pre-releases; enabling Beta opts into GitHub Pre-releases. All updates verify SHA256SUMS.txt and preserve %LOCALAPPDATA%\\ORBAIM\\orbaim.db.",
            ImGui.GetCursorPosX() + boxW);
    }
}
