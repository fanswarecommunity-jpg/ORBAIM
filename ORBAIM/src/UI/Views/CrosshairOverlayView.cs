using System.Globalization;
using System.Numerics;
using System.Text.Json;
using ImGuiNET;
using ORBAIM.Core;
using ORBAIM.Graphics;
using ORBAIM.Overlay;
using ORBAIM.Platform;

namespace ORBAIM.UI.Views;

public sealed class CrosshairOverlayView
{
    private static readonly string[] ScopeLabels =
    [
        "Auto-Detect Active Game",
        "Always On Active Monitor",
        "Manual Game Lock"
    ];

    private static readonly (string Label, uint Vk)[] HotkeyChoices =
    [
        ("F6", 0x75),
        ("F7", 0x76),
        ("F8", 0x77),
        ("F9", 0x78),
        ("F10", 0x79),
        ("F11", 0x7A),
        ("Insert", 0x2D),
        ("Home", 0x24),
        ("End", 0x23),
        ("Delete", 0x2E),
        ("X", 0x58),
        ("Z", 0x5A),
        ("C", 0x43),
        ("Numpad 0", 0x60)
    ];

    private static readonly string[] CompatibilityLabels = ["Supported", "Limited", "Blocked"];

    private readonly CrosshairStudioPanel _studioPanel = new();

    private string? _previewPresetId;
    private string? _previewGameId;
    private string? _editingGameId;
    private float _pulseTime;
    private int _previewBackdropIdx;
    private string _feedbackMessage = string.Empty;
    private Vector4 _feedbackColor = ThemePalette.Emerald;
    private float _feedbackTimer;

    // Add Custom Game form state
    private string _customName = string.Empty;
    private string _customProcesses = string.Empty;
    private string _customExePath = string.Empty;
    private string _customTitleHint = string.Empty;
    private int _customCompatIdx;
    private int _customPresetIdx;

    public void Render(
        ImGuiController imgui,
        float deltaSeconds,
        string accentPreset,
        IntPtr hwnd,
        UserSettings userSettings,
        OverlayCoordinator coordinator,
        Action<CrosshairSettings> onStudioCrosshairChanged,
        Action<NavSection> onNavigate)
    {
        _pulseTime += deltaSeconds;
        if (_feedbackTimer > 0f)
            _feedbackTimer = MathF.Max(0f, _feedbackTimer - deltaSeconds);

        var ui = coordinator.GetUiSnapshot();
        var config = ui.Config;
        var presets = ui.Presets;
        var games = ui.Games;
        var snapshot = ui.Snapshot;
        var resolved = ui.Resolved;

        float availW = ImGui.GetContentRegionAvail().X;
        var softAccent = ThemePalette.AccentSoft(accentPreset);

        // 1. Header + Master Enable Switch + Quick Studio Jump
        float headerStartX = ImGui.GetCursorPosX();
        const float hdrBtn1W = 150f;
        const float hdrBtn2W = 190f;
        const float hdrGap = 10f;
        const float hdrRightW = hdrBtn1W + hdrGap + hdrBtn2W;

        ThemePalette.DrawPageHeader(
            imgui,
            "Crosshair Overlay",
            "External transparent click-through crosshair overlay with automatic game detection, per-game profiles, and anti-cheat awareness.",
            rightReservedWidth: hdrRightW);

        ImGui.SameLine(headerStartX + MathF.Max(320f, availW - hdrRightW));
        if (ThemePalette.SecondaryButton("Open Full Settings", new Vector2(hdrBtn1W, 36f)))
            onNavigate(NavSection.Settings);
        ImGui.SameLine(0f, hdrGap);
        string masterLabel = config.OverlayEnabled
            ? (ui.HotkeyPaused ? "Overlay: PAUSED" : "Overlay: ENABLED")
            : "Overlay: DISABLED";
        if (config.OverlayEnabled && !ui.HotkeyPaused)
        {
            if (ThemePalette.PrimaryButton($"{masterLabel}##master_toggle", accentPreset, new Vector2(hdrBtn2W, 36f)))
                coordinator.UpdateConfig(config with { OverlayEnabled = false });
        }
        else
        {
            if (ThemePalette.SecondaryButton($"{masterLabel}##master_toggle", new Vector2(hdrBtn2W, 36f)))
            {
                if (config.OverlayEnabled && ui.HotkeyPaused)
                    coordinator.ToggleOverlayFromHotkey();
                else
                    coordinator.UpdateConfig(config with { OverlayEnabled = true });
            }
        }

        ImGui.Dummy(new Vector2(0, ThemePalette.SpaceSm));

        // 2. Top 4 Live Telemetry KPI Cards (Exact fit within availW, even 10px gaps)
        const float kpiGap = 10f;
        float cardW = MathF.Floor((availW - kpiGap * 3f) / 4f);
        float cardLastW = availW - (cardW + kpiGap) * 3f;
        const float cardH = 108f;

        Vector4 statusCol = resolved.IsBlockedByAntiCheat
            ? ThemePalette.Rose
            : resolved.ShouldDisplayOverlay
                ? ThemePalette.Emerald
                : config.OverlayEnabled
                    ? ThemePalette.Amber
                    : ThemePalette.TextMuted;

        string statusHeadline = resolved.IsBlockedByAntiCheat
            ? "BLOCKED"
            : resolved.ShouldDisplayOverlay
                ? "ACTIVE"
                : config.OverlayEnabled
                    ? (ui.HotkeyPaused ? "PAUSED" : "STANDBY")
                    : "OFF";

        ThemePalette.DrawStatCard("ov_stat_state", "Overlay Engine", statusHeadline, resolved.DetectionStatus, statusCol, imgui, cardW, cardH, statusCol);
        ImGui.SameLine(0f, kpiGap);

        string detectedName = resolved.EffectiveGame?.DisplayName ?? (string.IsNullOrWhiteSpace(snapshot.ProcessName) ? "None" : snapshot.ProcessName);
        string detectedSub = resolved.EffectiveGame is not null
            ? $"{resolved.EffectiveGame.Compatibility} · {(snapshot.ClientWidth > 0 ? $"{snapshot.ClientWidth}x{snapshot.ClientHeight}" : "Not focused")}"
            : snapshot.HasForegroundWindow ? "Unmapped foreground app" : "Waiting for game";
        ThemePalette.DrawStatCard("ov_stat_game", "Detected Game", detectedName, detectedSub, ThemePalette.TextPrimary, imgui, cardW, cardH, ThemePalette.AccentPrimary(accentPreset));
        ImGui.SameLine(0f, kpiGap);

        string chSub = string.Format(
            CultureInfo.InvariantCulture,
            "{0} · {1:F0}% · {2:F1}x",
            resolved.Crosshair.Shape,
            MathF.Round(resolved.Crosshair.Opacity * 100f),
            resolved.Crosshair.Scale);
        ThemePalette.DrawStatCard("ov_stat_ch", "Active Crosshair", resolved.ActiveProfileLabel, chSub, softAccent, imgui, cardW, cardH, softAccent);
        ImGui.SameLine(0f, kpiGap);

        ThemePalette.DrawStatCard("ov_stat_hk", "Toggle Hotkey", config.Hotkey.FormatDisplay(),
            ui.HotkeyRegistered ? "Global hotkey active" : "Check hotkey conflict",
            ui.HotkeyRegistered ? ThemePalette.Sky : ThemePalette.Amber, imgui, cardLastW, cardH, ui.HotkeyRegistered ? ThemePalette.Sky : ThemePalette.Amber);

        // 3. Anti-Cheat / Compatibility Warning Banner when applicable
        if (resolved.IsBlockedByAntiCheat || !string.IsNullOrWhiteSpace(resolved.WarningMessage))
        {
            ImGui.Dummy(new Vector2(0, ThemePalette.SpaceXs));
            Vector4 warnBg = resolved.IsBlockedByAntiCheat ? new Vector4(0.24f, 0.08f, 0.11f, 1f) : new Vector4(0.22f, 0.16f, 0.07f, 1f);
            Vector4 warnFg = resolved.IsBlockedByAntiCheat ? ThemePalette.Rose : ThemePalette.Amber;
            ImGui.PushStyleColor(ImGuiCol.ChildBg, warnBg);
            ImGui.PushStyleColor(ImGuiCol.Border, warnFg);
            if (ImGui.BeginChild("ov_warn_banner", new Vector2(availW, 60f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
            {
                ThemePalette.TextColored(warnFg, resolved.IsBlockedByAntiCheat
                    ? "ANTI-CHEAT PROTECTION NOTICE — OVERLAY DISABLED FOR THIS GAME"
                    : "COMPATIBILITY NOTE");
                ThemePalette.TextWrappedColored(ThemePalette.TextPrimary, resolved.WarningMessage ?? string.Empty);
            }
            ImGui.EndChild();
            ImGui.PopStyleColor(2);
        }

        if (_feedbackTimer > 0f && !string.IsNullOrEmpty(_feedbackMessage))
        {
            ImGui.Dummy(new Vector2(0, 4f));
            ThemePalette.TextWrappedColored(_feedbackColor, _feedbackMessage);
        }

        ImGui.Dummy(new Vector2(0, ThemePalette.SpaceSm));

        // 4. Tabbed Workspace
        if (ImGui.BeginTabBar("##overlay_workspace_tabs"))
        {
            if (ImGui.BeginTabItem("Live Overlay & Studio"))
            {
                RenderLiveAndStudioTab(imgui, deltaSeconds, accentPreset, userSettings, config, presets, games, snapshot, resolved, ui.HotkeyStatus, coordinator, onStudioCrosshairChanged);
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Crosshair Profiles"))
            {
                RenderProfilesTab(imgui, deltaSeconds, accentPreset, hwnd, config, presets, games, resolved, coordinator, onStudioCrosshairChanged);
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Games & Compatibility"))
            {
                RenderGamesAndCompatibilityTab(imgui, accentPreset, hwnd, presets, games, coordinator);
                ImGui.EndTabItem();
            }

            ImGui.EndTabBar();
        }
    }

    private void RenderLiveAndStudioTab(
        ImGuiController imgui,
        float deltaSeconds,
        string accentPreset,
        UserSettings userSettings,
        OverlayConfiguration config,
        IReadOnlyList<CrosshairPreset> presets,
        IReadOnlyList<GameOverlayProfile> games,
        DetectedGameSnapshot snapshot,
        ResolvedOverlayState resolved,
        string hotkeyStatus,
        OverlayCoordinator coordinator,
        Action<CrosshairSettings> onStudioCrosshairChanged)
    {
        float availW = ImGui.GetContentRegionAvail().X;
        const float colsGap = 14f;
        float leftW = MathF.Max(390f, MathF.Floor((availW - colsGap) * 0.48f));
        float rightW = MathF.Max(340f, availW - colsGap - leftW);
        float bodyH = MathF.Max(460f, ImGui.GetContentRegionAvail().Y);
        var softAccent = ThemePalette.AccentSoft(accentPreset);

        // Left: Detection Scope, Hotkey, Manual Selection, Viewport Telemetry (scrollable column)
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.BeginChild("ov_live_left", new Vector2(leftW, bodyH), ImGuiChildFlags.None);
        ImGui.PopStyleVar();

        float leftCardW = MathF.Max(320f, leftW - 10f);
        const float cardPad = 16f;
        float cardInnerW = leftCardW - cardPad * 2f;

        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("ov_behavior_card", new Vector2(leftCardW, 354f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            ImGui.PushFont(imgui.HeadingFont);
            ImGui.TextUnformatted("Detection, Positioning & Hotkey");
            ImGui.PopFont();
            ImGui.Separator();
            ImGui.Dummy(new Vector2(0, 4f));

            float labelW = MathF.Clamp(MathF.Floor(cardInnerW * 0.36f), 118f, 160f);
            float ctrlX = cardPad + labelW + 10f;
            float ctrlW = MathF.Max(140f, cardInnerW - labelW - 10f);

            ImGui.AlignTextToFramePadding();
            ThemePalette.TextColored(ThemePalette.TextSecondary, "Visibility Mode");
            ImGui.SameLine(ctrlX);
            int scopeIdx = (int)config.DisplayScope;
            ImGui.SetNextItemWidth(ctrlW);
            if (ImGui.Combo("##Visibility Mode", ref scopeIdx, ScopeLabels, ScopeLabels.Length))
            {
                coordinator.UpdateConfig(config with { DisplayScope = (OverlayDisplayScope)scopeIdx });
            }

            // Manual Game Selection
            string[] gameOptions = new[] { "(None — Automatic Foreground)" }.Concat(games.Select(g => g.DisplayName)).ToArray();
            int manualIdx = 0;
            if (!string.IsNullOrWhiteSpace(config.ManualGameId))
            {
                int found = games.ToList().FindIndex(g => g.Id == config.ManualGameId);
                if (found >= 0) manualIdx = found + 1;
            }
            ImGui.AlignTextToFramePadding();
            ThemePalette.TextColored(ThemePalette.TextSecondary, "Manual Game Override");
            ImGui.SameLine(ctrlX);
            ImGui.SetNextItemWidth(ctrlW);
            if (ImGui.Combo("##Manual Game Override", ref manualIdx, gameOptions, gameOptions.Length))
            {
                string? nextManualId = manualIdx == 0 ? null : games[manualIdx - 1].Id;
                var nextScope = manualIdx > 0 ? OverlayDisplayScope.ManualGameLock : OverlayDisplayScope.AutoDetectedGames;
                coordinator.UpdateConfig(config with { ManualGameId = nextManualId, DisplayScope = nextScope });
            }

            // Hotkey Configuration row
            int hkIdx = Array.FindIndex(HotkeyChoices, h => h.Vk == config.Hotkey.VirtualKey);
            if (hkIdx < 0) hkIdx = 2; // F8
            string[] hkLabels = HotkeyChoices.Select(h => h.Label).ToArray();
            ImGui.AlignTextToFramePadding();
            ThemePalette.TextColored(ThemePalette.TextSecondary, "Toggle Key");
            ImGui.SameLine(ctrlX);
            float comboHkW = MathF.Max(82f, ctrlW - 168f);
            ImGui.SetNextItemWidth(comboHkW);
            if (ImGui.Combo("##Toggle Key", ref hkIdx, hkLabels, hkLabels.Length))
            {
                var nextHk = config.Hotkey with { VirtualKey = HotkeyChoices[hkIdx].Vk, KeyLabel = HotkeyChoices[hkIdx].Label };
                coordinator.UpdateConfig(config with { Hotkey = nextHk });
            }
            ImGui.SameLine(0f, 8f);
            bool ctrl = config.Hotkey.Ctrl;
            if (ImGui.Checkbox("Ctrl", ref ctrl))
                coordinator.UpdateConfig(config with { Hotkey = config.Hotkey with { Ctrl = ctrl } });
            ImGui.SameLine(0f, 6f);
            bool alt = config.Hotkey.Alt;
            if (ImGui.Checkbox("Alt", ref alt))
                coordinator.UpdateConfig(config with { Hotkey = config.Hotkey with { Alt = alt } });
            ImGui.SameLine(0f, 6f);
            bool shift = config.Hotkey.Shift;
            if (ImGui.Checkbox("Shift", ref shift))
                coordinator.UpdateConfig(config with { Hotkey = config.Hotkey with { Shift = shift } });

            ImGui.SetCursorPosX(ctrlX);
            ThemePalette.TextColored(ThemePalette.TextSecondary, ThemePalette.TrimToWidth(hotkeyStatus, ctrlW));

            ImGui.Dummy(new Vector2(0, 4f));
            ImGui.Separator();
            ImGui.Dummy(new Vector2(0, 4f));

            bool autoSwitch = config.AutoSwitchProfiles;
            if (ImGui.Checkbox("Auto-Switch Per-Game Crosshair Profiles", ref autoSwitch))
                coordinator.UpdateConfig(config with { AutoSwitchProfiles = autoSwitch });

            bool bindStudio = config.BindStudioLiveToOverlay;
            if (ImGui.Checkbox("Sync Crosshair Studio Edits Live to Overlay", ref bindStudio))
                coordinator.UpdateConfig(config with { BindStudioLiveToOverlay = bindStudio });

            bool scaleDpi = config.ScaleWithMonitorDpi;
            if (ImGui.Checkbox("Scale Crosshair with Monitor DPI", ref scaleDpi))
                coordinator.UpdateConfig(config with { ScaleWithMonitorDpi = scaleDpi });

            bool hideBg = config.HideWhenGameMinimizedOrBackground;
            if (ImGui.Checkbox("Hide Overlay When Game Minimized or Alt-Tabbed", ref hideBg))
                coordinator.UpdateConfig(config with { HideWhenGameMinimizedOrBackground = hideBg });
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.Dummy(new Vector2(0, ThemePalette.SpaceSm));

        // Viewport & Multi-Monitor Telemetry Card
        float telH = MathF.Max(228f, bodyH - 366f);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("ov_telemetry_card", new Vector2(leftCardW, telH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            ImGui.PushFont(imgui.HeadingFont);
            ImGui.TextUnformatted("Detected Window & Monitor Telemetry");
            ImGui.PopFont();
            const float refreshBtnW = 132f;
            ImGui.SameLine(cardPad + MathF.Max(180f, cardInnerW - refreshBtnW));
            if (ThemePalette.SecondaryButton("Refresh Detection", new Vector2(refreshBtnW, 26f)))
                coordinator.RefreshDetectionAndOverlay();
            ImGui.Separator();
            ImGui.Dummy(new Vector2(0, 4f));

            ImGui.PushFont(imgui.MonoFont);
            ThemePalette.TextColored(ThemePalette.TextSecondary,
                ThemePalette.TrimToWidth($"Foreground Process : {(string.IsNullOrEmpty(snapshot.ProcessName) ? "None" : snapshot.ProcessName)} (PID {snapshot.ProcessId})", cardInnerW));
            ThemePalette.TextColored(ThemePalette.TextSecondary,
                ThemePalette.TrimToWidth($"Window Title       : {(string.IsNullOrEmpty(snapshot.WindowTitle) ? "—" : snapshot.WindowTitle)}", cardInnerW));
            ThemePalette.TextColored(ThemePalette.TextSecondary,
                ThemePalette.TrimToWidth(string.Format(CultureInfo.InvariantCulture, "Client Viewport    : {0}x{1} at ({2}, {3})",
                    snapshot.ClientWidth, snapshot.ClientHeight, snapshot.ClientLeft, snapshot.ClientTop), cardInnerW));
            ThemePalette.TextColored(ThemePalette.TextSecondary,
                ThemePalette.TrimToWidth(string.Format(CultureInfo.InvariantCulture, "Target Monitor     : {0}x{1} · DPI {2} ({3:F0}%)",
                    snapshot.MonitorWidth, snapshot.MonitorHeight, snapshot.MonitorDpi, snapshot.MonitorDpi / 96f * 100f), cardInnerW));
            ThemePalette.TextColored(softAccent,
                ThemePalette.TrimToWidth(string.Format(CultureInfo.InvariantCulture, "Overlay Center     : ({0}, {1}) · Scale {2:F2}x",
                    resolved.TargetCenterX, resolved.TargetCenterY, resolved.DpiScale), cardInnerW));
            ImGui.PopFont();

            ImGui.Dummy(new Vector2(0, 4f));
            ThemePalette.TextWrappedColored(
                ThemePalette.TextMuted,
                "External HWND mode: Uses WS_EX_LAYERED + WS_EX_TRANSPARENT + WS_EX_NOACTIVATE. Never steals input or injects code into games.");
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
        ImGui.EndChild();

        ImGui.SameLine(0f, colsGap);

        // Right: Live Crosshair Studio / Active Overlay Customizer (scrollable with scrollbar allowance)
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("ov_live_studio", new Vector2(rightW, bodyH), ImGuiChildFlags.Border))
        {
            bool editingGameCustom = !string.IsNullOrWhiteSpace(_editingGameId);
            var targetGame = editingGameCustom ? games.FirstOrDefault(g => g.Id == _editingGameId) : null;
            float studioInnerW = MathF.Max(260f, rightW - 44f);

            ImGui.PushFont(imgui.HeadingFont);
            ImGui.TextUnformatted(ThemePalette.TrimToWidth(
                targetGame is not null ? $"Customizing: {targetGame.DisplayName}" : "Live Crosshair Preview & Studio",
                targetGame is not null ? studioInnerW - 140f : studioInnerW));
            ImGui.PopFont();

            if (targetGame is not null)
            {
                ImGui.SameLine(16f + MathF.Max(180f, studioInnerW - 130f));
                if (ThemePalette.SecondaryButton("Back to Studio", new Vector2(130f, 26f)))
                    _editingGameId = null;
            }

            ImGui.Separator();
            ImGui.Dummy(new Vector2(0, 4f));

            if (targetGame is not null)
            {
                CrosshairSettings currentGameCh = targetGame.CustomCrosshair
                    ?? presets.FirstOrDefault(p => p.Id == targetGame.AssignedPresetId)?.Crosshair
                    ?? userSettings.Crosshair;

                var updated = _studioPanel.Render(
                    imgui,
                    accentPreset,
                    currentGameCh,
                    deltaSeconds,
                    studioInnerW,
                    presets,
                    onSavePreset: p =>
                    {
                        coordinator.SavePreset(p);
                        ShowFeedback($"Saved preset '{p.Name}'.", ThemePalette.Emerald);
                    },
                    showHitmarkerOption: false);

                if (updated != currentGameCh)
                {
                    coordinator.SaveGameProfile(targetGame with { CustomCrosshair = updated });
                }
            }
            else
            {
                var updated = _studioPanel.Render(
                    imgui,
                    accentPreset,
                    userSettings.Crosshair,
                    deltaSeconds,
                    studioInnerW,
                    presets,
                    onSavePreset: p =>
                    {
                        coordinator.SavePreset(p);
                        ShowFeedback($"Saved preset '{p.Name}'.", ThemePalette.Emerald);
                    },
                    showHitmarkerOption: true);

                if (updated != userSettings.Crosshair)
                {
                    onStudioCrosshairChanged(updated);
                }
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }

    private void RenderProfilesTab(
        ImGuiController imgui,
        float deltaSeconds,
        string accentPreset,
        IntPtr hwnd,
        OverlayConfiguration config,
        IReadOnlyList<CrosshairPreset> presets,
        IReadOnlyList<GameOverlayProfile> games,
        ResolvedOverlayState resolved,
        OverlayCoordinator coordinator,
        Action<CrosshairSettings> onStudioCrosshairChanged)
    {
        float availW = ImGui.GetContentRegionAvail().X;
        const float colsGap = 14f;
        float leftW = MathF.Max(440f, MathF.Floor((availW - colsGap) * 0.57f));
        float rightW = MathF.Max(320f, availW - colsGap - leftW);
        float bodyH = MathF.Max(460f, ImGui.GetContentRegionAvail().Y);
        var softAccent = ThemePalette.AccentSoft(accentPreset);

        // Left: Per-Game Profile Assignment List
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("ov_profiles_games", new Vector2(leftW, bodyH), ImGuiChildFlags.Border))
        {
            float leftInnerW = MathF.Max(320f, leftW - 44f);
            ImGui.PushFont(imgui.HeadingFont);
            ImGui.TextUnformatted("Per-Game Crosshair Profiles");
            ImGui.PopFont();
            ThemePalette.TextWrappedColored(ThemePalette.TextSecondary,
                "Assign a preset or custom crosshair per game. Auto-switching applies it immediately when you launch or switch games.");
            ImGui.Dummy(new Vector2(0, 4f));

            // Default fallback crosshair row
            string[] presetIds = presets.Select(p => p.Id).ToArray();
            string[] presetNames = presets.Select(p => p.Name).ToArray();
            int defIdx = Math.Max(0, Array.IndexOf(presetIds, config.DefaultPresetId));
            ImGui.AlignTextToFramePadding();
            ThemePalette.TextColored(ThemePalette.TextSecondary, "Default Fallback Crosshair");
            ImGui.SameLine(0f, 12f);
            ImGui.SetNextItemWidth(MathF.Min(260f, leftInnerW - 190f));
            if (presets.Count > 0 && ImGui.Combo("##Default Fallback Crosshair", ref defIdx, presetNames, presetNames.Length))
            {
                coordinator.UpdateConfig(config with { DefaultPresetId = presetIds[defIdx] });
                ShowFeedback($"Default crosshair set to '{presetNames[defIdx]}'.", softAccent);
            }

            ImGui.Separator();
            ImGui.Dummy(new Vector2(0, 4f));

            foreach (var game in games)
            {
                bool isBlocked = game.Compatibility == OverlayCompatibility.Blocked;
                Vector4 badgeCol = game.Compatibility switch
                {
                    OverlayCompatibility.Supported => ThemePalette.Emerald,
                    OverlayCompatibility.Limited => ThemePalette.Amber,
                    _ => ThemePalette.Rose
                };

                ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgNested);
                if (ImGui.BeginChild($"gp_card_{game.Id}", new Vector2(leftInnerW, 108f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
                {
                    float cardInnerW = leftInnerW - 28f;
                    ImGui.TextUnformatted(game.DisplayName);
                    ImGui.SameLine(0f, 8f);
                    ThemePalette.TextColored(badgeCol, $"[{game.Compatibility}]");
                    ImGui.SameLine(0f, 8f);
                    ThemePalette.TextColored(ThemePalette.TextMuted, ThemePalette.TrimToWidth(string.Join(", ", game.ProcessNames.Take(2)), MathF.Max(80f, cardInnerW - 220f)));

                    string[] gamePresetOptions = new[] { "Use Default" }
                        .Concat(presetNames)
                        .Concat(game.CustomCrosshair is not null ? new[] { "(Custom Override)" } : Array.Empty<string>())
                        .ToArray();

                    int selIdx = 0;
                    if (game.CustomCrosshair is not null)
                        selIdx = gamePresetOptions.Length - 1;
                    else if (!string.IsNullOrWhiteSpace(game.AssignedPresetId))
                    {
                        int pIdx = Array.IndexOf(presetIds, game.AssignedPresetId);
                        if (pIdx >= 0) selIdx = pIdx + 1;
                    }

                    const float btnsTotalW = 74f + 6f + 84f + 6f + 64f;
                    float comboW = MathF.Max(140f, cardInnerW - btnsTotalW - 10f);
                    ImGui.SetNextItemWidth(comboW);
                    if (ImGui.Combo($"##gp_preset_{game.Id}", ref selIdx, gamePresetOptions, gamePresetOptions.Length))
                    {
                        if (selIdx == 0)
                        {
                            coordinator.SaveGameProfile(game with { AssignedPresetId = null, CustomCrosshair = null });
                        }
                        else if (selIdx <= presetIds.Length)
                        {
                            coordinator.SaveGameProfile(game with { AssignedPresetId = presetIds[selIdx - 1], CustomCrosshair = null });
                        }
                    }

                    ImGui.SameLine(0f, 8f);
                    if (ThemePalette.SecondaryButton($"Preview##gp_prev_{game.Id}", new Vector2(74f, 26f)))
                    {
                        _previewGameId = game.Id;
                        _previewPresetId = null;
                    }

                    ImGui.SameLine(0f, 6f);
                    if (ThemePalette.SecondaryButton($"Customize##gp_edit_{game.Id}", new Vector2(84f, 26f)))
                    {
                        _editingGameId = game.Id;
                        ShowFeedback($"Select 'Live Overlay & Studio' tab to edit {game.DisplayName}.", softAccent);
                    }

                    ImGui.SameLine(0f, 6f);
                    if (ThemePalette.SecondaryButton($"Reset##gp_rst_{game.Id}", new Vector2(64f, 26f)))
                    {
                        coordinator.ResetGameProfile(game.Id);
                        ShowFeedback($"Reset '{game.DisplayName}' profile to defaults.", ThemePalette.Sky);
                    }

                    if (isBlocked)
                    {
                        ThemePalette.TextColored(ThemePalette.Rose, "Auto-disabled by anti-cheat compatibility policy.");
                    }
                    else
                    {
                        bool perGameEnabled = game.OverlayEnabledForGame;
                        if (ImGui.Checkbox($"Allow overlay for this game##gp_en_{game.Id}", ref perGameEnabled))
                        {
                            coordinator.SaveGameProfile(game with { OverlayEnabledForGame = perGameEnabled });
                        }
                    }
                }
                ImGui.EndChild();
                ImGui.PopStyleColor();
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.SameLine(0f, colsGap);

        // Right: Profile Preview Before Applying + Preset Library + Import/Export
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("ov_profiles_presets", new Vector2(rightW, bodyH), ImGuiChildFlags.Border))
        {
            float rightInnerW = MathF.Max(240f, rightW - 44f);
            ImGui.PushFont(imgui.HeadingFont);
            ImGui.TextUnformatted("Preset Library & Profile Preview");
            ImGui.PopFont();
            ImGui.Separator();
            ImGui.Dummy(new Vector2(0, 4f));

            // Resolve what's being previewed
            CrosshairPreset? previewPreset = !string.IsNullOrWhiteSpace(_previewPresetId)
                ? presets.FirstOrDefault(p => p.Id == _previewPresetId)
                : null;
            GameOverlayProfile? previewGame = !string.IsNullOrWhiteSpace(_previewGameId)
                ? games.FirstOrDefault(g => g.Id == _previewGameId)
                : null;

            CrosshairSettings previewCh = resolved.Crosshair;
            string previewTitle = $"Currently Active: {resolved.ActiveProfileLabel}";
            if (previewPreset is not null)
            {
                previewCh = previewPreset.Crosshair;
                previewTitle = $"Previewing Preset: {previewPreset.Name}";
            }
            else if (previewGame is not null)
            {
                previewCh = previewGame.CustomCrosshair
                    ?? presets.FirstOrDefault(p => p.Id == previewGame.AssignedPresetId)?.Crosshair
                    ?? presets.FirstOrDefault(p => p.Id == config.DefaultPresetId)?.Crosshair
                    ?? resolved.Crosshair;
                previewTitle = $"Previewing Game: {previewGame.DisplayName}";
            }

            ThemePalette.TextColored(softAccent, ThemePalette.TrimToWidth(previewTitle, rightInnerW));
            CrosshairStudioPanel.DrawPreviewBox(
                "ov_profile_preview_box",
                new Vector2(rightInnerW, 138f),
                previewCh,
                CrosshairStudioPanel.PreviewBackgrounds[_previewBackdropIdx],
                _pulseTime);

            ImGui.AlignTextToFramePadding();
            ThemePalette.TextColored(ThemePalette.TextSecondary, "Backdrop");
            ImGui.SameLine(0f, 10f);
            ImGui.SetNextItemWidth(MathF.Max(140f, rightInnerW - 84f));
            ImGui.Combo("##prof_bg", ref _previewBackdropIdx, CrosshairStudioPanel.PreviewBackgrounds, CrosshairStudioPanel.PreviewBackgrounds.Length);

            if (previewPreset is not null)
            {
                if (ThemePalette.PrimaryButton("Apply to Studio & Default", accentPreset, new Vector2(185f, 30f)))
                {
                    onStudioCrosshairChanged(previewPreset.Crosshair);
                    coordinator.UpdateConfig(config with { DefaultPresetId = previewPreset.Id });
                    ShowFeedback($"Applied '{previewPreset.Name}' as active studio & default crosshair.", ThemePalette.Emerald);
                }
                ImGui.SameLine(0f, 8f);
                if (!previewPreset.IsBuiltIn && ThemePalette.SecondaryButton("Delete Preset", new Vector2(110f, 30f)))
                {
                    coordinator.DeletePreset(previewPreset.Id);
                    _previewPresetId = null;
                    ShowFeedback("Deleted custom preset.", ThemePalette.Amber);
                }
            }

            ImGui.Dummy(new Vector2(0, 4f));

            // Import & Export Buttons
            float halfBtnW = MathF.Floor((rightInnerW - 8f) * 0.5f);
            if (ThemePalette.SecondaryButton("Export Profiles (.json)", new Vector2(halfBtnW, 30f)))
            {
                ExportProfiles(hwnd, config, presets, games);
            }
            ImGui.SameLine(0f, 8f);
            if (ThemePalette.SecondaryButton("Import Profiles (.json)", new Vector2(rightInnerW - halfBtnW - 8f, 30f)))
            {
                ImportProfiles(hwnd, coordinator);
            }

            ImGui.Dummy(new Vector2(0, 4f));
            ImGui.Separator();
            ImGui.Dummy(new Vector2(0, 4f));
            ThemePalette.TextColored(ThemePalette.TextSecondary, "Saved Crosshair Presets (Click to preview):");

            foreach (var preset in presets)
            {
                bool selected = _previewPresetId == preset.Id;
                if (selected)
                {
                    if (ThemePalette.PrimaryButton($"{preset.Name}##pr_btn_{preset.Id}", accentPreset, new Vector2(rightInnerW, 30f)))
                    {
                        _previewPresetId = preset.Id;
                        _previewGameId = null;
                    }
                }
                else
                {
                    if (ThemePalette.SecondaryButton($"{preset.Name}{(preset.IsBuiltIn ? "" : " (Custom)")}##pr_btn_{preset.Id}", new Vector2(rightInnerW, 30f)))
                    {
                        _previewPresetId = preset.Id;
                        _previewGameId = null;
                    }
                }
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }

    private void RenderGamesAndCompatibilityTab(
        ImGuiController imgui,
        string accentPreset,
        IntPtr hwnd,
        IReadOnlyList<CrosshairPreset> presets,
        IReadOnlyList<GameOverlayProfile> games,
        OverlayCoordinator coordinator)
    {
        float availW = ImGui.GetContentRegionAvail().X;
        const float colsGap = 14f;
        float leftW = MathF.Max(390f, MathF.Floor((availW - colsGap) * 0.44f));
        float rightW = MathF.Max(340f, availW - colsGap - leftW);
        float bodyH = MathF.Max(460f, ImGui.GetContentRegionAvail().Y);

        // Left: Add Custom Game + Running Windows Picker
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.BeginChild("ov_games_left", new Vector2(leftW, bodyH), ImGuiChildFlags.None);
        ImGui.PopStyleVar();

        float leftCardW = MathF.Max(320f, leftW - 10f);
        const float cardPad = 16f;
        float formInnerW = leftCardW - cardPad * 2f;

        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("ov_add_custom_game", new Vector2(leftCardW, 296f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            ImGui.PushFont(imgui.HeadingFont);
            ImGui.TextUnformatted("Add Custom Game");
            ImGui.PopFont();
            ImGui.Separator();
            ImGui.Dummy(new Vector2(0, 4f));

            float labelW = MathF.Clamp(MathF.Floor(formInnerW * 0.34f), 108f, 140f);
            float ctrlX = cardPad + labelW + 10f;
            float ctrlW = MathF.Max(130f, formInnerW - labelW - 10f);

            ImGui.AlignTextToFramePadding();
            ThemePalette.TextColored(ThemePalette.TextSecondary, "Display Name");
            ImGui.SameLine(ctrlX);
            ImGui.SetNextItemWidth(ctrlW);
            ImGui.InputText("##Display Name", ref _customName, 64);

            ImGui.AlignTextToFramePadding();
            ThemePalette.TextColored(ThemePalette.TextSecondary, "Process(es)");
            ImGui.SameLine(ctrlX);
            ImGui.SetNextItemWidth(ctrlW);
            ImGui.InputText("##Process(es)", ref _customProcesses, 160);

            ImGui.AlignTextToFramePadding();
            ThemePalette.TextColored(ThemePalette.TextSecondary, "Exe Path (opt)");
            ImGui.SameLine(ctrlX);
            const float browseBtnW = 76f;
            float exeInputW = MathF.Max(90f, ctrlW - browseBtnW - 8f);
            ImGui.SetNextItemWidth(exeInputW);
            ImGui.InputText("##Exe Path (opt)", ref _customExePath, 260);
            ImGui.SameLine(ctrlX + exeInputW + 8f);
            if (ThemePalette.SecondaryButton("Browse", new Vector2(browseBtnW, ImGui.GetFrameHeight())))
            {
                string? picked = NativeFileDialogs.ShowOpenDialog(
                    hwnd,
                    "Select Game Executable",
                    "Executables (*.exe)\0*.exe\0All Files (*.*)\0*.*\0\0");
                if (!string.IsNullOrWhiteSpace(picked))
                {
                    _customExePath = picked;
                    string exeName = Path.GetFileNameWithoutExtension(picked);
                    if (string.IsNullOrWhiteSpace(_customProcesses))
                        _customProcesses = exeName;
                    if (string.IsNullOrWhiteSpace(_customName))
                        _customName = exeName;
                }
            }

            ImGui.AlignTextToFramePadding();
            ThemePalette.TextColored(ThemePalette.TextSecondary, "Title Hint (opt)");
            ImGui.SameLine(ctrlX);
            ImGui.SetNextItemWidth(ctrlW);
            ImGui.InputText("##Title Hint (opt)", ref _customTitleHint, 96);

            ImGui.AlignTextToFramePadding();
            ThemePalette.TextColored(ThemePalette.TextSecondary, "Compatibility");
            ImGui.SameLine(ctrlX);
            ImGui.SetNextItemWidth(ctrlW);
            ImGui.Combo("##Compatibility", ref _customCompatIdx, CompatibilityLabels, CompatibilityLabels.Length);

            string[] presetNames = presets.Select(p => p.Name).ToArray();
            if (presetNames.Length > 0)
            {
                _customPresetIdx = Math.Clamp(_customPresetIdx, 0, presetNames.Length - 1);
                ImGui.AlignTextToFramePadding();
                ThemePalette.TextColored(ThemePalette.TextSecondary, "Assigned Preset");
                ImGui.SameLine(ctrlX);
                ImGui.SetNextItemWidth(ctrlW);
                ImGui.Combo("##Assigned Preset", ref _customPresetIdx, presetNames, presetNames.Length);
            }

            ImGui.Dummy(new Vector2(0, 6f));
            if (ThemePalette.PrimaryButton("Add Custom Game Profile", accentPreset, new Vector2(formInnerW, 32f)))
            {
                string[] procs = _customProcesses
                    .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(OverlayProfileResolver.NormalizeProcessName)
                    .Where(p => !string.IsNullOrEmpty(p))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                if (string.IsNullOrWhiteSpace(_customName) || procs.Length == 0)
                {
                    ShowFeedback("Enter both a Display Name and at least one process name.", ThemePalette.Amber);
                }
                else
                {
                    var compat = (OverlayCompatibility)_customCompatIdx;
                    string? assignedPreset = presets.Count > 0 ? presets[_customPresetIdx].Id : null;
                    string note = compat switch
                    {
                        OverlayCompatibility.Supported => "Custom game added as Supported in Windowed / Borderless Fullscreen.",
                        OverlayCompatibility.Limited => "Custom game marked Limited: requires Borderless Windowed mode.",
                        _ => "Marked Blocked: ORBAIM will keep the overlay disabled when this game is detected."
                    };

                    coordinator.SaveGameProfile(new GameOverlayProfile
                    {
                        Id = $"custom_{Guid.NewGuid():N}"[..16],
                        DisplayName = _customName.Trim(),
                        ProcessNames = procs,
                        WindowTitleHints = string.IsNullOrWhiteSpace(_customTitleHint) ? Array.Empty<string>() : new[] { _customTitleHint.Trim() },
                        ExecutablePath = _customExePath.Trim(),
                        Compatibility = compat,
                        CompatibilityNote = note,
                        AssignedPresetId = assignedPreset,
                        DefaultPresetId = assignedPreset,
                        OverlayEnabledForGame = compat != OverlayCompatibility.Blocked,
                        IsBuiltIn = false
                    });

                    ShowFeedback($"Added custom game '{_customName.Trim()}'.", ThemePalette.Emerald);
                    _customName = string.Empty;
                    _customProcesses = string.Empty;
                    _customExePath = string.Empty;
                    _customTitleHint = string.Empty;
                }
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.Dummy(new Vector2(0, ThemePalette.SpaceSm));

        // Running Windows Scanner (for fallback manual detection / 1-click populate)
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("ov_running_windows", new Vector2(leftCardW, MathF.Max(152f, bodyH - 308f)), ImGuiChildFlags.Border))
        {
            ImGui.PushFont(imgui.HeadingFont);
            ImGui.TextUnformatted("Running Windows (Manual Fallback)");
            ImGui.PopFont();
            const float scanBtnW = 96f;
            ImGui.SameLine(cardPad + MathF.Max(180f, formInnerW - scanBtnW));
            if (ThemePalette.SecondaryButton("Scan Now", new Vector2(scanBtnW, 26f)))
                _ = coordinator.GetRunningWindows(forceRefresh: true);
            ImGui.Separator();
            ImGui.Dummy(new Vector2(0, 4f));

            var windows = coordinator.GetRunningWindows(forceRefresh: false);
            if (windows.Count == 0)
            {
                ThemePalette.TextWrappedColored(ThemePalette.TextSecondary, "Click 'Scan Now' to list active desktop application windows.");
            }
            else
            {
                float winRowInnerW = MathF.Max(220f, formInnerW - 12f);
                foreach (var win in windows)
                {
                    if (ThemePalette.SecondaryButton($"Use##use_win_{win.ProcessId}_{win.WindowHandle}", new Vector2(46f, 24f)))
                    {
                        _customName = win.ProcessName;
                        _customProcesses = win.ProcessName;
                        _customExePath = win.ExecutablePath;
                        _customTitleHint = string.Empty;
                        ShowFeedback($"Populated '{win.ProcessName}' into Add Custom Game.", ThemePalette.Sky);
                    }
                    ImGui.SameLine(0f, 8f);
                    ImGui.TextUnformatted(win.ProcessName);
                    ImGui.SameLine(0f, 8f);
                    ThemePalette.TextColored(
                        ThemePalette.TextMuted,
                        ThemePalette.TrimToWidth(win.WindowTitle, MathF.Max(60f, winRowInnerW - 62f - ImGui.CalcTextSize(win.ProcessName).X)));
                }
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
        ImGui.EndChild();

        ImGui.SameLine(0f, colsGap);

        // Right: Game Compatibility Catalog & Security Policy
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("ov_compat_db", new Vector2(rightW, bodyH), ImGuiChildFlags.Border))
        {
            float rightInnerW = MathF.Max(260f, rightW - 44f);
            ImGui.PushFont(imgui.HeadingFont);
            ImGui.TextUnformatted("Game Detection Database & Anti-Cheat Policy");
            ImGui.PopFont();
            ThemePalette.TextWrappedColored(ThemePalette.TextSecondary,
                "ORBAIM uses a strictly external transparent window (zero DLL injection, zero API hooking, zero memory access).");
            ImGui.Separator();
            ImGui.Dummy(new Vector2(0, 4f));

            foreach (var game in games)
            {
                Vector4 badgeCol = game.Compatibility switch
                {
                    OverlayCompatibility.Supported => ThemePalette.Emerald,
                    OverlayCompatibility.Limited => ThemePalette.Amber,
                    _ => ThemePalette.Rose
                };

                ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgNested);
                if (ImGui.BeginChild($"db_row_{game.Id}", new Vector2(rightInnerW, 102f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
                {
                    float rowInnerW = rightInnerW - 28f;
                    ImGui.TextUnformatted(game.DisplayName);
                    ImGui.SameLine(0f, 8f);
                    ThemePalette.TextColored(badgeCol, $"[{game.Compatibility}]");
                    if (!game.IsBuiltIn)
                    {
                        const float delBtnW = 72f;
                        ImGui.SameLine(14f + MathF.Max(180f, rowInnerW - delBtnW));
                        if (ThemePalette.SecondaryButton($"Remove##del_g_{game.Id}", new Vector2(delBtnW, 22f)))
                            coordinator.DeleteCustomGame(game.Id);
                    }

                    ImGui.PushFont(imgui.MonoFont);
                    ThemePalette.TextColored(ThemePalette.Sky, ThemePalette.TrimToWidth($"Processes: {string.Join(", ", game.ProcessNames)}", rowInnerW));
                    ImGui.PopFont();

                    ThemePalette.TextWrappedColored(ThemePalette.TextSecondary, game.CompatibilityNote);
                }
                ImGui.EndChild();
                ImGui.PopStyleColor();
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }

    private void ExportProfiles(
        IntPtr hwnd,
        OverlayConfiguration config,
        IReadOnlyList<CrosshairPreset> presets,
        IReadOnlyList<GameOverlayProfile> games)
    {
        string? path = NativeFileDialogs.ShowSaveDialog(
            hwnd,
            "Export ORBAIM Crosshair Profiles",
            "orbaim-crosshair-profiles.json",
            "json",
            "JSON Files (*.json)\0*.json\0All Files (*.*)\0*.*\0\0");

        if (string.IsNullOrWhiteSpace(path)) return;

        var bundle = OverlayProfileResolver.CreateExportBundle(config, presets, games);
        string json = JsonSerializer.Serialize(bundle, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json);
        ShowFeedback($"Exported {presets.Count} presets and {games.Count} game profiles.", ThemePalette.Emerald);
    }

    private void ImportProfiles(IntPtr hwnd, OverlayCoordinator coordinator)
    {
        string? path = NativeFileDialogs.ShowOpenDialog(
            hwnd,
            "Import ORBAIM Crosshair Profiles",
            "JSON Files (*.json)\0*.json\0All Files (*.*)\0*.*\0\0");

        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;

        string json = File.ReadAllText(path);
        var bundle = OverlayProfileResolver.ParseImportBundle(json);
        if (bundle is null)
        {
            ShowFeedback("Invalid crosshair profile JSON format.", ThemePalette.Rose);
            return;
        }

        (int pCount, int gCount) = coordinator.ImportBundle(bundle);
        ShowFeedback($"Imported {pCount} preset(s) and {gCount} game profile(s).", ThemePalette.Emerald);
    }

    private void ShowFeedback(string message, Vector4 color)
    {
        _feedbackMessage = message;
        _feedbackColor = color;
        _feedbackTimer = 4.0f;
    }
}
