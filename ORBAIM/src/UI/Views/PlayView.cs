using System.Globalization;
using System.Numerics;
using ImGuiNET;
using ORBAIM.Core;
using ORBAIM.Graphics;
using ORBAIM.Input;
using ORBAIM.Scenarios;
using ORBAIM.Security;
using ORBAIM.Training;

namespace ORBAIM.UI.Views;

public enum PlayPhase
{
    Ready,
    Playing,
    Paused,
    Results
}

public static class PlayView
{
    public static void RenderHudAndModals(
        ImGuiController imgui,
        TrainingEngine engine,
        UserSettings settings,
        ScenarioConfig scenario,
        PlayPhase phase,
        AdsFrameOutput adsState,
        float effectiveFov,
        float fps,
        float frameMs,
        int viewW,
        int viewH,
        bool isMaximized,
        EloMatchOutcome? lastEloOutcome,
        Action onStartDrill,
        Action onResume,
        Action onPause,
        Action onRestart,
        Action onFinishAndSave,
        Action onExitToTraining,
        Action onMinimizeWindow,
        Action onToggleMaximizeWindow,
        Action onCloseWindow,
        AntiCheatReport? lastAntiCheatReport = null,
        Action<string>? onMapChanged = null,
        Action<WeaponViewmodelSettings>? onWeaponChanged = null,
        Action<SessionPlayMode>? onPlayModeChanged = null,
        IReadOnlyList<SavedProfileRecord>? savedProfiles = null,
        Action<SavedProfileRecord>? onApplySavedProfile = null,
        Action? onOpenConfigLab = null)
    {
        var accent = ThemePalette.AccentPrimary(settings.AccentPreset);
        var softAccent = ThemePalette.AccentSoft(settings.AccentPreset);
        var m = engine.Metrics;
        var activeWeapon = WeaponCatalog.ResolveForScenario(scenario, settings.Weapon);
        var camPos = engine.GetCameraPosition();

        // 1. Floating World-Space HP Bars above Bot Targets + Crosshair & Combat HUD
        if (phase is PlayPhase.Playing or PlayPhase.Ready)
        {
            var bgDl = ImGui.GetBackgroundDrawList();
            foreach (var target in engine.ActiveTargets)
            {
                if (!target.Active || target.VisualKind != TargetVisualKind.Bot)
                    continue;

                var headWorldTop = TrainingEngine.GetBotHeadCenter(target) + new OpenTK.Mathematics.Vector3(0f, TrainingEngine.GetBotHeadRadius(target) + 0.34f, 0f);
                if (!ArenaSceneRenderer.TryProjectWorldToScreen(headWorldTop, engine, viewW, viewH, effectiveFov, out var anchor))
                    continue;

                float dist = MathF.Max(4f, (target.Position - camPos).Length);
                float barW = Math.Clamp(920f / dist, 58f, 96f);
                const float barH = 8f;

                var barMin = new Vector2(anchor.X - barW * 0.5f, anchor.Y - barH * 0.5f);
                var barMax = new Vector2(anchor.X + barW * 0.5f, anchor.Y + barH * 0.5f);

                float actualRatio = target.MaxHealth > 0f ? Math.Clamp(target.Health / target.MaxHealth, 0f, 1f) : 0f;
                float trailRatio = Math.Clamp(target.DisplayHpNormalized, actualRatio, 1f);

                Vector4 hpCol = actualRatio > 0.55f
                    ? ThemePalette.Emerald
                    : (actualRatio > 0.25f ? ThemePalette.Amber : ThemePalette.Rose);

                bgDl.AddRectFilled(barMin - new Vector2(2f, 2f), barMax + new Vector2(2f, 2f), ImGui.GetColorU32(new Vector4(0.03f, 0.04f, 0.07f, 0.88f)), 3f);
                bgDl.AddRectFilled(barMin, new Vector2(barMin.X + barW * trailRatio, barMax.Y), ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.42f)), 2f);
                if (actualRatio > 0.005f)
                    bgDl.AddRectFilled(barMin, new Vector2(barMin.X + barW * actualRatio, barMax.Y), ImGui.GetColorU32(hpCol), 2f);

                bool botThreat = scenario.IsMovementCombatMode && target.AiState is BotAiState.AimingTelegraph or BotAiState.FiringBurst;
                Vector4 borderCol = botThreat ? ThemePalette.Amber : ThemePalette.BorderSubtle;
                bgDl.AddRect(barMin - new Vector2(1f, 1f), barMax + new Vector2(1f, 1f), ImGui.GetColorU32(borderCol), 2f);

                string hpText = botThreat
                    ? $"! {MathF.Ceiling(target.Health):F0} HP"
                    : $"{MathF.Ceiling(target.Health):F0} HP";
                var textSize = ImGui.CalcTextSize(hpText);
                bgDl.AddText(new Vector2(anchor.X - textSize.X * 0.5f, barMin.Y - textSize.Y - 3f),
                    ImGui.GetColorU32(botThreat ? ThemePalette.Amber : ThemePalette.TextPrimary), hpText);
            }
        }

        if (phase == PlayPhase.Playing)
        {
            var fg = ImGui.GetForegroundDrawList();
            var center = new Vector2(viewW * 0.5f, viewH * 0.5f);

            // Combat hit flash vignette + 360-degree directional incoming-fire chevron
            if (scenario.IsMovementCombatMode)
            {
                if (engine.PlayerDamageFlashTimer > 0f)
                {
                    float flashAlpha = Math.Clamp(engine.PlayerDamageFlashTimer / 0.35f, 0f, 1f) * 0.34f;
                    uint vignetteCol = ImGui.GetColorU32(new Vector4(0.95f, 0.14f, 0.22f, flashAlpha));
                    float edge = 28f;
                    fg.AddRect(new Vector2(0f, 0f), new Vector2(viewW, viewH), vignetteCol, 0f, ImDrawFlags.None, edge);
                }

                if (engine.LastDamageIndicatorTimer > 0f)
                {
                    Vector2 toAtk = new Vector2(
                        engine.LastDamageSourcePos.X - camPos.X,
                        engine.LastDamageSourcePos.Z - camPos.Z);
                    if (toAtk.LengthSquared() > 0.0001f)
                    {
                        toAtk = Vector2.Normalize(toAtk);
                        float sinYaw = MathF.Sin(engine.YawRadians);
                        float cosYaw = MathF.Cos(engine.YawRadians);
                        float fwdDot = toAtk.X * sinYaw + toAtk.Y * (-cosYaw);
                        float rightDot = toAtk.X * cosYaw + toAtk.Y * sinYaw;
                        float screenAngle = MathF.Atan2(-fwdDot, rightDot);

                        float indAlpha = Math.Clamp(engine.LastDamageIndicatorTimer / 1.15f, 0f, 1f);
                        uint indCol = ImGui.GetColorU32(new Vector4(0.98f, 0.22f, 0.28f, 0.88f * indAlpha));
                        float ringR = 116f;
                        var dir = new Vector2(MathF.Cos(screenAngle), MathF.Sin(screenAngle));
                        var perp = new Vector2(-dir.Y, dir.X);
                        var tip = center + dir * (ringR + 18f);
                        var leftWing = center + dir * (ringR - 4f) - perp * 14f;
                        var rightWing = center + dir * (ringR - 4f) + perp * 14f;
                        fg.AddTriangleFilled(tip, leftWing, rightWing, indCol);
                    }
                }
            }

            if (adsState.BlendFactor > 0.05f)
            {
                float alpha = MathF.Min(0.24f, adsState.BlendFactor * 0.24f);
                uint edgeCol = ImGui.GetColorU32(new Vector4(ThemePalette.Sky.X, ThemePalette.Sky.Y, ThemePalette.Sky.Z, alpha));
                float bracketR = 148f - adsState.BlendFactor * 26f;
                float tick = 14f;
                fg.AddLine(new Vector2(center.X - bracketR, center.Y - bracketR), new Vector2(center.X - bracketR + tick, center.Y - bracketR), edgeCol, 1.5f);
                fg.AddLine(new Vector2(center.X - bracketR, center.Y - bracketR), new Vector2(center.X - bracketR, center.Y - bracketR + tick), edgeCol, 1.5f);
                fg.AddLine(new Vector2(center.X + bracketR, center.Y - bracketR), new Vector2(center.X + bracketR - tick, center.Y - bracketR), edgeCol, 1.5f);
                fg.AddLine(new Vector2(center.X + bracketR, center.Y - bracketR), new Vector2(center.X + bracketR, center.Y - bracketR + tick), edgeCol, 1.5f);
                fg.AddLine(new Vector2(center.X - bracketR, center.Y + bracketR), new Vector2(center.X - bracketR + tick, center.Y + bracketR), edgeCol, 1.5f);
                fg.AddLine(new Vector2(center.X - bracketR, center.Y + bracketR), new Vector2(center.X - bracketR, center.Y + bracketR - tick), edgeCol, 1.5f);
                fg.AddLine(new Vector2(center.X + bracketR, center.Y + bracketR), new Vector2(center.X + bracketR - tick, center.Y + bracketR), edgeCol, 1.5f);
                fg.AddLine(new Vector2(center.X + bracketR, center.Y + bracketR), new Vector2(center.X + bracketR, center.Y + bracketR - tick), edgeCol, 1.5f);

                // Sniper optical scope ring & stadia ticks when ADS with Sniper Rifle enabled
                if (activeWeapon == TrainingWeaponKind.Sniper && adsState.BlendFactor > 0.55f)
                {
                    float scopeBlend = Math.Clamp((adsState.BlendFactor - 0.55f) / 0.45f, 0f, 1f);
                    float scopeR = MathF.Min(viewW, viewH) * 0.34f;
                    uint ringOuter = ImGui.GetColorU32(new Vector4(0.02f, 0.03f, 0.05f, 0.85f * scopeBlend));
                    uint ringBevel = ImGui.GetColorU32(new Vector4(ThemePalette.Sky.X, ThemePalette.Sky.Y, ThemePalette.Sky.Z, 0.48f * scopeBlend));
                    uint stadia = ImGui.GetColorU32(new Vector4(0.85f, 0.92f, 1f, 0.35f * scopeBlend));
                    fg.AddCircle(center, scopeR + 12f, ringOuter, 64, 24f);
                    fg.AddCircle(center, scopeR, ringBevel, 64, 2.0f);
                    fg.AddLine(new Vector2(center.X - scopeR, center.Y), new Vector2(center.X - 28f, center.Y), stadia, 1.2f);
                    fg.AddLine(new Vector2(center.X + 28f, center.Y), new Vector2(center.X + scopeR, center.Y), stadia, 1.2f);
                    fg.AddLine(new Vector2(center.X, center.Y + 28f), new Vector2(center.X, center.Y + scopeR), stadia, 1.2f);
                }
            }

            float dynGap = settings.Crosshair.DynamicMode && engine.HitmarkerTimer > 0f
                ? MathF.Min(1f, engine.HitmarkerTimer * 7f) * settings.Crosshair.DynamicSpread
                : 0f;
            ArenaSceneRenderer.DrawCrosshair(
                fg,
                center,
                settings.Crosshair,
                engine.HitmarkerTimer > 0f,
                dynGap);

            if (engine.HeadshotTimer > 0f)
            {
                const string hsLabel = "HEADSHOT";
                var hsSize = ImGui.CalcTextSize(hsLabel);
                float hsAlpha = Math.Clamp(engine.HeadshotTimer * 2.4f, 0f, 1f);
                uint hsCol = ImGui.GetColorU32(new Vector4(ThemePalette.Amber.X, ThemePalette.Amber.Y, ThemePalette.Amber.Z, hsAlpha));
                fg.AddText(new Vector2(center.X - hsSize.X * 0.5f, center.Y + 26f), hsCol, hsLabel);
            }
        }

        // 2. Non-Overlapping Responsive Top Perimeter Telemetry Bar
        const float margin = 16f;
        const float timeBarW = 148f;
        float rightBarW = phase == PlayPhase.Playing ? 320f : 386f;
        float centerBarX = viewW * 0.5f - timeBarW * 0.5f;
        float maxLeftAllowed = centerBarX - margin - 14f;
        float leftBarW = Math.Clamp(MathF.Min(520f, maxLeftAllowed), 260f, MathF.Max(260f, maxLeftAllowed));

        var hudBg = new Vector4(0.043f, 0.059f, 0.094f, 0.86f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(14f, 10f));
        ImGui.SetNextWindowPos(new Vector2(margin, 14f), ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(leftBarW, 62f), ImGuiCond.Always);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, hudBg);
        if (ImGui.Begin("##hud_left", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoSavedSettings))
        {
            ImGui.Columns(4, "##hud_cols", false);
            ThemePalette.TextColored(ThemePalette.TextMuted, "SCENARIO");
            ImGui.TextUnformatted(scenario.Name);
            ImGui.NextColumn();
            ThemePalette.TextColored(ThemePalette.TextMuted, "SCORE");
            ImGui.PushFont(imgui.MonoFont);
            ThemePalette.TextColored(softAccent, m.Score.ToString("N0", CultureInfo.InvariantCulture));
            ImGui.PopFont();
            ImGui.NextColumn();
            ThemePalette.TextColored(ThemePalette.TextMuted, "ACCURACY");
            ImGui.PushFont(imgui.MonoFont);
            ThemePalette.TextColored(ThemePalette.Emerald, string.Format(CultureInfo.InvariantCulture, "{0:F1}%", m.AccuracyPercent));
            ImGui.PopFont();
            ImGui.NextColumn();
            ThemePalette.TextColored(ThemePalette.TextMuted, "REACTION");
            ImGui.PushFont(imgui.MonoFont);
            ImGui.TextUnformatted(m.AverageReactionMs > 0 ? $"{m.AverageReactionMs:F0}ms" : "—");
            ImGui.PopFont();
            ImGui.Columns(1);
        }
        ImGui.End();
        ImGui.PopStyleColor();

        // Top-Center Timer + ADS indicator
        ImGui.SetNextWindowPos(new Vector2(centerBarX, 14f), ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(timeBarW, 62f), ImGuiCond.Always);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, hudBg);
        ImGui.PushStyleColor(ImGuiCol.Border, adsState.IsAiming ? ThemePalette.Sky : ThemePalette.Border);
        if (ImGui.Begin("##hud_time", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoSavedSettings))
        {
            string modeBadge = settings.PlayMode == SessionPlayMode.Normal ? "NORMAL" : "RANKED";
            string topLbl = adsState.BlendFactor > 0.1f
                ? $"ADS · {effectiveFov:F0}°"
                : $"{modeBadge} · LEFT";
            float topW = ImGui.CalcTextSize(topLbl).X;
            ImGui.SetCursorPosX(MathF.Max(8f, (timeBarW - topW) * 0.5f));
            ThemePalette.TextColored(
                adsState.BlendFactor > 0.1f
                    ? ThemePalette.Sky
                    : (settings.PlayMode == SessionPlayMode.Normal ? ThemePalette.TextMuted : ThemePalette.Amber),
                topLbl);

            string timeStr = $"{Math.Ceiling(m.TimeRemainingSeconds):F0}s";
            ImGui.PushFont(imgui.HeadingFont);
            float tmW = ImGui.CalcTextSize(timeStr).X;
            ImGui.SetCursorPosX(MathF.Max(8f, (timeBarW - tmW) * 0.5f));
            ImGui.TextUnformatted(timeStr);
            ImGui.PopFont();
        }
        ImGui.End();
        ImGui.PopStyleColor(2);

        // Top-Right FPS + Controls
        float rightX = MathF.Max(centerBarX + timeBarW + 14f, viewW - rightBarW - margin);
        ImGui.SetNextWindowPos(new Vector2(rightX, 14f), ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(rightBarW, 62f), ImGuiCond.Always);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, hudBg);
        if (ImGui.Begin("##hud_right", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoSavedSettings))
        {
            ImGui.SetCursorPosY(18f);
            ImGui.PushFont(imgui.MonoFont);
            ThemePalette.TextColored(ThemePalette.TextSecondary, $"{fps:F0} FPS | {frameMs:F1}ms");
            ImGui.PopFont();
            if (phase == PlayPhase.Playing)
            {
                ImGui.SameLine();
                ImGui.SetCursorPosY(14f);
                if (ThemePalette.SecondaryButton("Pause", new Vector2(60f, 28f)))
                    onPause();
                ImGui.SameLine();
                ImGui.SetCursorPosY(14f);
                if (ThemePalette.PrimaryButton("Finish", settings.AccentPreset, new Vector2(64f, 28f)))
                    onFinishAndSave();
            }
            else
            {
                ImGui.SameLine();
                ImGui.SetCursorPosY(14f);
                if (ThemePalette.SecondaryButton("Exit", new Vector2(56f, 28f)))
                    onExitToTraining();
                ImGui.SameLine(rightBarW - 126f);
                ImGui.SetCursorPosY(14f);
                ThemePalette.DrawWindowControlButtons(isMaximized, onMinimizeWindow, onToggleMaximizeWindow, onCloseWindow);
            }
        }
        ImGui.End();
        ImGui.PopStyleColor();

        // Tactical Combat Player Vitals & Slide Strip (above bottom status bar)
        if (scenario.IsMovementCombatMode && phase is PlayPhase.Playing or PlayPhase.Paused)
        {
            const float combatHudW = 480f;
            float combatHudX = MathF.Max(margin, (viewW - combatHudW) * 0.5f);
            ImGui.SetNextWindowPos(new Vector2(combatHudX, viewH - 98f), ImGuiCond.Always);
            ImGui.SetNextWindowSize(new Vector2(combatHudW, 42f), ImGuiCond.Always);
            ImGui.PushStyleColor(ImGuiCol.WindowBg, hudBg);
            if (ImGui.Begin("##hud_combat_vitals", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoSavedSettings))
            {
                float hpRatio = engine.MaxPlayerHealth > 0f ? Math.Clamp(engine.PlayerHealth / engine.MaxPlayerHealth, 0f, 1f) : 0f;
                Vector4 hpTone = hpRatio > 0.55f ? ThemePalette.Emerald : (hpRatio > 0.25f ? ThemePalette.Amber : ThemePalette.Rose);

                string slideBindDisp = InputBindResolver.FormatBindDisplay(settings.Movement.SlideKey);
                string slideStyleTag = settings.Movement.ToggleSlide
                    ? "TOGGLE"
                    : (settings.Movement.EasySlide ? "EASY" : "MANUAL");
                string sprintTag = settings.Movement.AutoSprint ? "SPRINT" : "WALK";

                ImGui.PushFont(imgui.MonoFont);
                ThemePalette.TextColored(hpTone, $"HP {MathF.Ceiling(engine.PlayerHealth):F0}/{engine.MaxPlayerHealth:F0}");
                ImGui.SameLine(0f, 10f);
                ImGui.PushStyleColor(ImGuiCol.PlotHistogram, hpTone);
                ImGui.ProgressBar(hpRatio, new Vector2(138f, 16f), string.Empty);
                ImGui.PopStyleColor();
                ImGui.SameLine(0f, 10f);
                if (engine.IsSliding)
                    ThemePalette.TextColored(ThemePalette.Sky, $"SLIDING ({slideStyleTag})");
                else if (engine.SlideCooldownTimer > 0f)
                    ThemePalette.TextColored(ThemePalette.Amber, $"SLIDE {engine.SlideCooldownTimer:F1}s");
                else
                    ThemePalette.TextColored(ThemePalette.Emerald, $"SLIDE [{slideBindDisp}]");
                ImGui.SameLine(0f, 8f);
                ThemePalette.TextColored(ThemePalette.TextMuted, $"{slideStyleTag}·{sprintTag}");
                ImGui.PopFont();
            }
            ImGui.End();
            ImGui.PopStyleColor();
        }

        // Bottom Status Strip
        ImGui.SetNextWindowPos(new Vector2(margin, viewH - 50f), ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(viewW - margin * 2f, 36f), ImGuiCond.Always);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, hudBg);
        if (ImGui.Begin("##hud_bottom", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoSavedSettings))
        {
            ImGui.PushFont(imgui.MonoFont);
            string hsSummary = scenario.VisualKind == TargetVisualKind.Bot ? $"  ·  Headshots {m.Headshots}" : string.Empty;
            string combatDeathSummary = scenario.IsMovementCombatMode ? $"  ·  Downs {engine.PlayerDeaths}" : string.Empty;
            ThemePalette.TextColored(ThemePalette.TextSecondary,
                $"Hits {m.Hits}  ·  Misses {m.Misses}  ·  Elims {m.TargetsDestroyed}{hsSummary}{combatDeathSummary}  ·  {m.HitsPerMinute:F1} HPM");
            ImGui.PopFont();

            string fwdDisp = InputBindResolver.FormatBindDisplay(settings.Movement.MoveForwardKey);
            string leftDisp = InputBindResolver.FormatBindDisplay(settings.Movement.MoveLeftKey);
            string backDisp = InputBindResolver.FormatBindDisplay(settings.Movement.MoveBackwardKey);
            string rightDisp = InputBindResolver.FormatBindDisplay(settings.Movement.MoveRightKey);
            string slideDisp = InputBindResolver.FormatBindDisplay(settings.Movement.SlideKey);
            string altSlideDisp = InputBindResolver.FormatBindDisplay(settings.Movement.AlternateSlideKey);
            string slideCombo = !string.IsNullOrWhiteSpace(settings.Movement.AlternateSlideKey) &&
                                altSlideDisp != "Unbound" &&
                                !string.Equals(altSlideDisp, slideDisp, StringComparison.OrdinalIgnoreCase)
                ? $"{slideDisp}/{altSlideDisp}"
                : slideDisp;
            string jumpDisp = InputBindResolver.FormatBindDisplay(settings.Movement.JumpKey);

            string profileTag = !string.IsNullOrWhiteSpace(settings.ActiveConfigProfileName)
                ? $"[{settings.ActiveConfigProfileName}] · "
                : string.Empty;
            string moveHint = scenario.IsMovementCombatMode
                ? $"{fwdDisp}/{leftDisp}/{backDisp}/{rightDisp} Move · {slideCombo} Slide · {jumpDisp} Jump · "
                : string.Empty;
            string adsHint = settings.Ads.Enabled
                ? $"{FormatAdsBind(settings.Ads.ActivationButton)} ADS ({settings.Ads.Mode}) · "
                : string.Empty;
            string hint = $"{profileTag}{moveHint}{adsHint}{WeaponCatalog.GetDisplayName(activeWeapon)} · Esc/P Pause · R Restart";
            float hw = ImGui.CalcTextSize(hint).X;
            ImGui.SameLine(MathF.Max(420f, viewW - hw - 56f));
            ThemePalette.TextColored(ThemePalette.TextMuted, hint);
        }
        ImGui.End();
        ImGui.PopStyleColor();
        ImGui.PopStyleVar();

        // 3. Modals (Ready / Paused / Results)
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(22f, 18f));
        if (phase == PlayPhase.Ready)
        {
            var resolvedMap = ArenaMapCatalog.ResolveForScenario(scenario, settings.SelectedMapId);
            const float readyW = 584f;
            float readyH = scenario.IsMovementCombatMode ? 522f : 482f;
            float readyInnerW = readyW - 44f;
            ImGui.SetNextWindowPos(new Vector2(viewW * 0.5f, viewH * 0.5f), ImGuiCond.Always, new Vector2(0.5f, 0.5f));
            ImGui.SetNextWindowSize(new Vector2(readyW, readyH), ImGuiCond.Always);
            ImGui.PushStyleColor(ImGuiCol.WindowBg, ThemePalette.BgCard);
            if (ImGui.Begin("##play_ready", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings))
            {
                ThemePalette.DrawTopAccentStripe(ImGui.GetWindowDrawList(), ImGui.GetWindowPos(), readyW, accent, 2f);
                ThemePalette.TextColored(ThemePalette.DifficultyColor(scenario.Difficulty), $"{scenario.Category.ToUpperInvariant()} · {scenario.Difficulty.ToUpperInvariant()}");
                ImGui.SameLine(320f);
                ThemePalette.TextColored(ThemePalette.Emerald, "ORBAIM Anti-Cheat Shield Active");
                ImGui.PushFont(imgui.DisplayFont);
                ImGui.TextUnformatted(scenario.Name);
                ImGui.PopFont();
                ImGui.PushTextWrapPos(readyW - 24f);
                ThemePalette.TextColored(ThemePalette.TextSecondary, scenario.Description);
                ImGui.PopTextWrapPos();
                ImGui.Spacing();

                // Match Mode Toggle: Ranked (Competitive ELO) vs Normal (Unranked Practice)
                bool isRankedMode = settings.PlayMode == SessionPlayMode.Ranked;
                float modeBtnW = MathF.Floor((readyInnerW - 10f) * 0.5f);
                if (isRankedMode
                        ? ThemePalette.PrimaryButton("Ranked Mode (ELO Active)", settings.AccentPreset, new Vector2(modeBtnW, 32f))
                        : ThemePalette.SecondaryButton("Ranked Mode (ELO Active)", new Vector2(modeBtnW, 32f)))
                {
                    onPlayModeChanged?.Invoke(SessionPlayMode.Ranked);
                }
                ImGui.SameLine(0f, 10f);
                if (!isRankedMode
                        ? ThemePalette.PrimaryButton("Normal Mode (Unranked Practice)", settings.AccentPreset, new Vector2(readyInnerW - modeBtnW - 10f, 32f))
                        : ThemePalette.SecondaryButton("Normal Mode (Unranked Practice)", new Vector2(readyInnerW - modeBtnW - 10f, 32f)))
                {
                    onPlayModeChanged?.Invoke(SessionPlayMode.Normal);
                }
                ImGui.Spacing();

                // Direct Arena Map & Weapon Loadout Combos
                float comboW = MathF.Floor((readyInnerW - 10f) * 0.5f);
                var mapLabels = new string[ArenaMapCatalog.All.Count + 1];
                mapLabels[0] = "Map: Auto (Default)";
                int mapIdx = 0;
                for (int i = 0; i < ArenaMapCatalog.All.Count; i++)
                {
                    var mInfo = ArenaMapCatalog.All[i];
                    mapLabels[i + 1] = $"Map: {mInfo.Name}";
                    if (string.Equals(settings.SelectedMapId, mInfo.Id.ToString(), StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(settings.SelectedMapId, mInfo.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        mapIdx = i + 1;
                    }
                }
                ImGui.SetNextItemWidth(comboW);
                if (ImGui.Combo("##ready_map", ref mapIdx, mapLabels, mapLabels.Length) && onMapChanged is not null)
                {
                    onMapChanged(mapIdx == 0 ? "Auto" : ArenaMapCatalog.All[mapIdx - 1].Id.ToString());
                }
                ImGui.SameLine(0f, 10f);

                int wpnIdx = WeaponCatalog.GetChoiceIndex(settings.Weapon);
                var wpnLabels = new string[WeaponCatalog.ChoiceLabels.Length];
                for (int i = 0; i < WeaponCatalog.ChoiceLabels.Length; i++)
                    wpnLabels[i] = i == 0 ? $"Weapon: Auto ({WeaponCatalog.GetDisplayName(scenario.PreferredWeapon)})" : $"Weapon: {WeaponCatalog.ChoiceLabels[i]}";
                ImGui.SetNextItemWidth(readyInnerW - comboW - 10f);
                if (ImGui.Combo("##ready_weapon", ref wpnIdx, wpnLabels, wpnLabels.Length) && onWeaponChanged is not null)
                {
                    onWeaponChanged(WeaponCatalog.ApplyChoiceIndex(settings.Weapon, wpnIdx));
                }

                // Active Config Profile Switcher
                ImGui.Spacing();
                int profCount = savedProfiles?.Count ?? 0;
                var profileLabels = new string[profCount + 1];
                profileLabels[0] = string.IsNullOrWhiteSpace(settings.ActiveConfigProfileName)
                    ? "Config: Current Settings (Manual)"
                    : $"Config: {settings.ActiveConfigProfileName}";
                int profileIdx = 0;
                if (savedProfiles is not null)
                {
                    for (int i = 0; i < savedProfiles.Count; i++)
                    {
                        var p = savedProfiles[i];
                        profileLabels[i + 1] = $"Apply Profile: {p.Name} ({p.FieldCount} keys)";
                        if (string.Equals(settings.ActiveConfigProfileName, p.Name, StringComparison.OrdinalIgnoreCase))
                            profileIdx = i + 1;
                    }
                }
                float labBtnW = onOpenConfigLab is not null ? 124f : 0f;
                float profComboW = labBtnW > 0f ? readyInnerW - labBtnW - 10f : readyInnerW;
                ImGui.SetNextItemWidth(profComboW);
                if (ImGui.Combo("##ready_config_profile", ref profileIdx, profileLabels, profileLabels.Length) &&
                    profileIdx > 0 && savedProfiles is not null && profileIdx - 1 < savedProfiles.Count)
                {
                    onApplySavedProfile?.Invoke(savedProfiles[profileIdx - 1]);
                }
                if (onOpenConfigLab is not null)
                {
                    ImGui.SameLine(0f, 10f);
                    if (ThemePalette.SecondaryButton("Config Lab", new Vector2(labBtnW, 24f)))
                        onOpenConfigLab();
                }

                if (scenario.IsMovementCombatMode)
                {
                    ImGui.Spacing();
                    string fwdDisp = InputBindResolver.FormatBindDisplay(settings.Movement.MoveForwardKey);
                    string leftDisp = InputBindResolver.FormatBindDisplay(settings.Movement.MoveLeftKey);
                    string backDisp = InputBindResolver.FormatBindDisplay(settings.Movement.MoveBackwardKey);
                    string rightDisp = InputBindResolver.FormatBindDisplay(settings.Movement.MoveRightKey);
                    string slideDisp = InputBindResolver.FormatBindDisplay(settings.Movement.SlideKey);
                    string altSlideDisp = InputBindResolver.FormatBindDisplay(settings.Movement.AlternateSlideKey);
                    string slideTxt = !string.IsNullOrWhiteSpace(settings.Movement.AlternateSlideKey) &&
                                      altSlideDisp != "Unbound" &&
                                      !string.Equals(altSlideDisp, slideDisp, StringComparison.OrdinalIgnoreCase)
                        ? $"{slideDisp} / {altSlideDisp}"
                        : slideDisp;
                    string jumpDisp = InputBindResolver.FormatBindDisplay(settings.Movement.JumpKey);
                    string slideMode = settings.Movement.ToggleSlide
                        ? "Toggle Slide"
                        : (settings.Movement.EasySlide ? "Easy Slide" : "Manual Hold Slide");

                    ThemePalette.TextColored(
                        ThemePalette.Sky,
                        $"Adapted Controls: Move ({fwdDisp}/{leftDisp}/{backDisp}/{rightDisp}) · Slide ({slideTxt}) · Jump ({jumpDisp})");
                    ThemePalette.TextColored(
                        ThemePalette.TextSecondary,
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "{0} · Auto Sprint {1} · Walk {2:F1} / Slide {3:F1} · Sens {4:F2} (X:{5:F2} Y:{6:F2})",
                            slideMode,
                            settings.Movement.AutoSprint ? "On" : "Off",
                            settings.Movement.MoveSpeed,
                            settings.Movement.SlideBoostSpeed,
                            settings.Sensitivity,
                            settings.SensitivityX,
                            settings.SensitivityY));
                }
                ImGui.Spacing();

                float miniW = MathF.Floor((readyInnerW - 16f) / 3f);
                ThemePalette.DrawStatCard("rdy_dur", "Duration", $"{scenario.DurationSeconds}s", isRankedMode ? "Ranked ELO active" : "Normal · Unranked", ThemePalette.TextPrimary, imgui, miniW, 82f, accent);
                ImGui.SameLine(0f, 8f);
                string tgtSub = scenario.VisualKind == TargetVisualKind.Bot ? $"{scenario.BotMaxHp:F0} HP · {resolvedMap.Name}" : resolvedMap.Name;
                ThemePalette.DrawStatCard("rdy_cnt", "Targets", $"{scenario.TargetCount}", tgtSub, ThemePalette.TextPrimary, imgui, miniW, 82f, softAccent);
                ImGui.SameLine(0f, 8f);
                string adsSub = settings.Ads.Enabled ? $"{FormatAdsBind(settings.Ads.ActivationButton)} ({settings.Ads.Mode})" : "ADS Off";
                ThemePalette.DrawStatCard("rdy_fov", "FOV / ADS", $"{settings.Fov:F0}°", adsSub, ThemePalette.Sky, imgui, readyInnerW - miniW * 2f - 16f, 82f, ThemePalette.Sky);
                ImGui.Spacing();

                string startLabel = isRankedMode ? "Start Ranked Drill (Space / Enter)" : "Start Normal Practice (Space / Enter)";
                if (ThemePalette.PrimaryButton(startLabel, settings.AccentPreset, new Vector2(368f, 38f)))
                    onStartDrill();
                ImGui.SameLine(0f, 10f);
                if (ThemePalette.SecondaryButton("Scenarios", new Vector2(readyInnerW - 378f, 38f)))
                    onExitToTraining();
            }
            ImGui.End();
            ImGui.PopStyleColor();
        }
        else if (phase == PlayPhase.Paused)
        {
            ImGui.SetNextWindowPos(new Vector2(viewW * 0.5f, viewH * 0.5f), ImGuiCond.Always, new Vector2(0.5f, 0.5f));
            ImGui.SetNextWindowSize(new Vector2(396f, 344f), ImGuiCond.Always);
            ImGui.PushStyleColor(ImGuiCol.WindowBg, ThemePalette.BgCard);
            if (ImGui.Begin("##play_pause", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings))
            {
                ThemePalette.DrawTopAccentStripe(ImGui.GetWindowDrawList(), ImGui.GetWindowPos(), 396f, accent, 2f);
                ImGui.PushFont(imgui.HeadingFont);
                ImGui.TextUnformatted("Session Paused");
                ImGui.PopFont();
                ThemePalette.TextColored(ThemePalette.TextSecondary, scenario.Name);
                ImGui.Spacing();

                ThemePalette.DrawStatCard("ps_sc", "Score", m.Score.ToString("N0", CultureInfo.InvariantCulture), "Current", softAccent, imgui, 169f, 88f, accent);
                ImGui.SameLine();
                ThemePalette.DrawStatCard("ps_ac", "Accuracy", string.Format(CultureInfo.InvariantCulture, "{0:F1}%", m.AccuracyPercent), "Precision", ThemePalette.Emerald, imgui, 169f, 88f, ThemePalette.Emerald);
                ImGui.Spacing();

                if (ThemePalette.PrimaryButton("Resume Drill", settings.AccentPreset, new Vector2(348f, 36f)))
                    onResume();
                if (ThemePalette.SecondaryButton("Finish & Save to SQLite", new Vector2(348f, 32f)))
                    onFinishAndSave();
                if (ThemePalette.SecondaryButton("Restart Scenario", new Vector2(348f, 32f)))
                    onRestart();
                if (ThemePalette.SecondaryButton("Exit to Training", new Vector2(348f, 32f)))
                    onExitToTraining();
            }
            ImGui.End();
            ImGui.PopStyleColor();
        }
        else if (phase == PlayPhase.Results)
        {
            bool hasRankBar = lastEloOutcome is not null;
            float modalH = hasRankBar ? 474f : 390f;
            ImGui.SetNextWindowPos(new Vector2(viewW * 0.5f, viewH * 0.5f), ImGuiCond.Always, new Vector2(0.5f, 0.5f));
            ImGui.SetNextWindowSize(new Vector2(536f, modalH), ImGuiCond.Always);
            ImGui.PushStyleColor(ImGuiCol.WindowBg, ThemePalette.BgCard);
            if (ImGui.Begin("##play_results", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings))
            {
                bool isNormalMode = settings.PlayMode == SessionPlayMode.Normal;
                bool acClean = lastAntiCheatReport is null || lastAntiCheatReport.IsRankedEligible;
                Vector4 topCol = !acClean ? ThemePalette.Rose : (isNormalMode ? ThemePalette.Sky : ThemePalette.Emerald);
                ThemePalette.DrawTopAccentStripe(ImGui.GetWindowDrawList(), ImGui.GetWindowPos(), 536f, topCol, 2f);
                string statusHeader = !acClean
                    ? "Saved to SQLite · Anti-Cheat Flagged"
                    : (isNormalMode ? "Saved to SQLite · Normal (Practice)" : "Saved to SQLite · Ranked Verified");
                ThemePalette.TextColored(topCol, statusHeader);
                if (m.IsPersonalBest)
                {
                    ImGui.SameLine(356f);
                    ThemePalette.TextColored(ThemePalette.Amber, "PERSONAL RECORD");
                }
                ImGui.PushFont(imgui.DisplayFont);
                ImGui.TextUnformatted($"{m.ScenarioName} Complete");
                ImGui.PopFont();
                ImGui.Spacing();

                if (lastEloOutcome is not null)
                {
                    ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgNested);
                    ImGui.PushStyleColor(ImGuiCol.Border, acClean ? lastEloOutcome.RankAfter.PrimaryColor : ThemePalette.Rose);
                    if (ImGui.BeginChild("rs_elo_box", new Vector2(490f, 70f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
                    {
                        var rPos = ImGui.GetWindowPos();
                        ThemePalette.DrawRankBadge(ImGui.GetWindowDrawList(), new Vector2(rPos.X + 28f, rPos.Y + 35f), 17f, lastEloOutcome.RankAfter);
                        ImGui.SetCursorPos(new Vector2(56f, 8f));
                        ImGui.BeginGroup();
                        string deltaLabel = !lastEloOutcome.Applied
                            ? "ELO Unchanged"
                            : (lastEloOutcome.EloDelta >= 0 ? $"+{lastEloOutcome.EloDelta} ELO" : $"{lastEloOutcome.EloDelta} ELO");
                        Vector4 deltaCol = !lastEloOutcome.Applied
                            ? ThemePalette.TextMuted
                            : (lastEloOutcome.EloDelta >= 0 ? ThemePalette.Emerald : ThemePalette.Rose);
                        ThemePalette.TextColored(lastEloOutcome.RankAfter.AccentColor, $"{lastEloOutcome.RankAfter.DisplayName} ({lastEloOutcome.EloAfter:N0} ELO)");
                        float deltaW = ImGui.CalcTextSize(deltaLabel).X;
                        ImGui.SameLine(MathF.Max(310f, 490f - deltaW - 16f));
                        ThemePalette.TextColored(deltaCol, deltaLabel);
                        ImGui.PushTextWrapPos(476f);
                        ThemePalette.TextColored(acClean ? ThemePalette.TextSecondary : ThemePalette.Rose, lastEloOutcome.Reason);
                        ImGui.PopTextWrapPos();
                        ImGui.EndGroup();
                    }
                    ImGui.EndChild();
                    ImGui.PopStyleColor(2);
                    ImGui.Spacing();
                }

                float cw = 158f;
                ThemePalette.DrawStatCard("rs_sc", "Final Score", m.Score.ToString("N0", CultureInfo.InvariantCulture), "Points", softAccent, imgui, cw, 88f, accent);
                ImGui.SameLine();
                ThemePalette.DrawStatCard("rs_ac", "Accuracy", string.Format(CultureInfo.InvariantCulture, "{0:F1}%", m.AccuracyPercent), "Hit rate", ThemePalette.Emerald, imgui, cw, 88f, ThemePalette.Emerald);
                ImGui.SameLine();
                ThemePalette.DrawStatCard("rs_rt", "Avg Reaction", m.AverageReactionMs > 0 ? $"{m.AverageReactionMs:F0}ms" : "—", "Latency", ThemePalette.TextPrimary, imgui, cw, 88f, ThemePalette.Sky);

                ThemePalette.DrawStatCard("rs_hm", "Hits / Misses", $"{m.Hits} / {m.Misses}", scenario.VisualKind == TargetVisualKind.Bot ? $"{m.Headshots} Headshots" : "Shots", ThemePalette.TextPrimary, imgui, cw, 88f);
                ImGui.SameLine();
                ThemePalette.DrawStatCard("rs_hpm", "Hits / Min", string.Format(CultureInfo.InvariantCulture, "{0:F1}", m.HitsPerMinute), "Tempo", ThemePalette.TextPrimary, imgui, cw, 88f);
                ImGui.SameLine();
                ThemePalette.DrawStatCard("rs_dur", "Duration", string.Format(CultureInfo.InvariantCulture, "{0:F1}s", m.ElapsedSeconds), "Elapsed", ThemePalette.TextPrimary, imgui, cw, 88f);
                ImGui.Spacing();

                if (ThemePalette.PrimaryButton("Play Again", settings.AccentPreset, new Vector2(316f, 38f)))
                    onRestart();
                ImGui.SameLine();
                if (ThemePalette.SecondaryButton("Back to Scenarios", new Vector2(166f, 38f)))
                    onExitToTraining();
            }
            ImGui.End();
            ImGui.PopStyleColor();
        }
        ImGui.PopStyleVar();
    }

    private static string FormatAdsBind(AdsActivationButton button) => button switch
    {
        AdsActivationButton.RightMouseButton => "RMB",
        AdsActivationButton.MouseSideButton1 => "Mouse4",
        AdsActivationButton.MouseSideButton2 => "Mouse5",
        AdsActivationButton.LeftShift => "LShift",
        _ => "RMB"
    };
}
