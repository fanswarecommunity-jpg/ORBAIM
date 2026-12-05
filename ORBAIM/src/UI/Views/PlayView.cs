using System.Globalization;
using System.Numerics;
using ImGuiNET;
using ORBAIM.Core;
using ORBAIM.Graphics;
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
        Action<WeaponViewmodelSettings>? onWeaponChanged = null)
    {
        var accent = ThemePalette.AccentPrimary(settings.AccentPreset);
        var softAccent = ThemePalette.AccentSoft(settings.AccentPreset);
        var m = engine.Metrics;

        // 1. Floating World-Space HP Bars above Bot Targets + Crosshair & Headshot Cue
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

                float dist = MathF.Max(8f, -target.Position.Z);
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
                bgDl.AddRect(barMin - new Vector2(1f, 1f), barMax + new Vector2(1f, 1f), ImGui.GetColorU32(ThemePalette.BorderSubtle), 2f);

                string hpText = $"{MathF.Ceiling(target.Health):F0} HP";
                var textSize = ImGui.CalcTextSize(hpText);
                bgDl.AddText(new Vector2(anchor.X - textSize.X * 0.5f, barMin.Y - textSize.Y - 3f), ImGui.GetColorU32(ThemePalette.TextPrimary), hpText);
            }
        }

        if (phase == PlayPhase.Playing)
        {
            var fg = ImGui.GetForegroundDrawList();
            var center = new Vector2(viewW * 0.5f, viewH * 0.5f);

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
                if (settings.Weapon.ShowWeapon && settings.Weapon.WeaponKind == TrainingWeaponKind.Sniper && adsState.BlendFactor > 0.55f)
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
            ImGui.TextColored(ThemePalette.TextMuted, "SCENARIO");
            ImGui.TextUnformatted(scenario.Name);
            ImGui.NextColumn();
            ImGui.TextColored(ThemePalette.TextMuted, "SCORE");
            ImGui.PushFont(imgui.MonoFont);
            ImGui.TextColored(softAccent, m.Score.ToString("N0", CultureInfo.InvariantCulture));
            ImGui.PopFont();
            ImGui.NextColumn();
            ImGui.TextColored(ThemePalette.TextMuted, "ACCURACY");
            ImGui.PushFont(imgui.MonoFont);
            ImGui.TextColored(ThemePalette.Emerald, string.Format(CultureInfo.InvariantCulture, "{0:F1}%", m.AccuracyPercent));
            ImGui.PopFont();
            ImGui.NextColumn();
            ImGui.TextColored(ThemePalette.TextMuted, "REACTION");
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
            string topLbl = adsState.BlendFactor > 0.1f
                ? $"ADS · {effectiveFov:F0}°"
                : "REMAINING";
            float topW = ImGui.CalcTextSize(topLbl).X;
            ImGui.SetCursorPosX(MathF.Max(8f, (timeBarW - topW) * 0.5f));
            ImGui.TextColored(adsState.BlendFactor > 0.1f ? ThemePalette.Sky : ThemePalette.TextMuted, topLbl);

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
            ImGui.TextColored(ThemePalette.TextSecondary, $"{fps:F0} FPS | {frameMs:F1}ms");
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

        // Bottom Status Strip
        ImGui.SetNextWindowPos(new Vector2(margin, viewH - 50f), ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(viewW - margin * 2f, 36f), ImGuiCond.Always);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, hudBg);
        if (ImGui.Begin("##hud_bottom", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoSavedSettings))
        {
            ImGui.PushFont(imgui.MonoFont);
            string hsSummary = scenario.VisualKind == TargetVisualKind.Bot ? $"  ·  Headshots {m.Headshots}" : string.Empty;
            ImGui.TextColored(ThemePalette.TextSecondary,
                $"Hits {m.Hits}  ·  Misses {m.Misses}  ·  Elims {m.TargetsDestroyed}{hsSummary}  ·  {m.HitsPerMinute:F1} HPM");
            ImGui.PopFont();

            string adsHint = settings.Ads.Enabled
                ? $"{FormatAdsBind(settings.Ads.ActivationButton)} ADS ({settings.Ads.Mode}) · "
                : string.Empty;
            string hint = $"{adsHint}Raw Input · Esc/P Pause · R Restart";
            float hw = ImGui.CalcTextSize(hint).X;
            ImGui.SameLine(MathF.Max(420f, viewW - hw - 56f));
            ImGui.TextColored(ThemePalette.TextMuted, hint);
        }
        ImGui.End();
        ImGui.PopStyleColor();
        ImGui.PopStyleVar();

        // 3. Modals (Ready / Paused / Results)
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(22f, 18f));
        if (phase == PlayPhase.Ready)
        {
            var resolvedMap = ArenaMapCatalog.ResolveForScenario(scenario, settings.SelectedMapId);
            ImGui.SetNextWindowPos(new Vector2(viewW * 0.5f, viewH * 0.5f), ImGuiCond.Always, new Vector2(0.5f, 0.5f));
            ImGui.SetNextWindowSize(new Vector2(520f, 366f), ImGuiCond.Always);
            ImGui.PushStyleColor(ImGuiCol.WindowBg, ThemePalette.BgCard);
            if (ImGui.Begin("##play_ready", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings))
            {
                ThemePalette.DrawTopAccentStripe(ImGui.GetWindowDrawList(), ImGui.GetWindowPos(), 520f, accent, 2f);
                ImGui.TextColored(ThemePalette.DifficultyColor(scenario.Difficulty), $"{scenario.Category.ToUpperInvariant()} · {scenario.Difficulty.ToUpperInvariant()}");
                ImGui.SameLine(270f);
                ImGui.TextColored(ThemePalette.Emerald, "ORBAIM Anti-Cheat Shield Active");
                ImGui.PushFont(imgui.DisplayFont);
                ImGui.TextUnformatted(scenario.Name);
                ImGui.PopFont();
                ImGui.PushTextWrapPos(476f);
                ImGui.TextColored(ThemePalette.TextSecondary, scenario.Description);
                ImGui.PopTextWrapPos();
                ImGui.Spacing();

                // Quick Map & Training Weapon Selector Row
                string mapBtnText = $"Map: {resolvedMap.Name}";
                if (ThemePalette.SecondaryButton(mapBtnText, new Vector2(232f, 28f)) && onMapChanged is not null)
                {
                    int curIdx = -1;
                    for (int i = 0; i < ArenaMapCatalog.All.Count; i++)
                    {
                        if (ArenaMapCatalog.All[i].Id == resolvedMap.Id)
                        {
                            curIdx = i;
                            break;
                        }
                    }
                    var nextMap = ArenaMapCatalog.All[(curIdx + 1) % ArenaMapCatalog.All.Count];
                    onMapChanged(nextMap.Id.ToString());
                }
                ImGui.SameLine(0, 8f);
                string weaponLabel = !settings.Weapon.ShowWeapon || settings.Weapon.WeaponKind == TrainingWeaponKind.None
                    ? "Weapon: Hidden"
                    : (settings.Weapon.WeaponKind == TrainingWeaponKind.Sniper ? "Weapon: Sniper Rifle" : "Weapon: Assault Rifle");
                if (ThemePalette.SecondaryButton(weaponLabel, new Vector2(232f, 28f)) && onWeaponChanged is not null)
                {
                    WeaponViewmodelSettings nextWeapon = !settings.Weapon.ShowWeapon || settings.Weapon.WeaponKind == TrainingWeaponKind.None
                        ? settings.Weapon with { ShowWeapon = true, WeaponKind = TrainingWeaponKind.AssaultRifle }
                        : settings.Weapon.WeaponKind == TrainingWeaponKind.AssaultRifle
                            ? settings.Weapon with { ShowWeapon = true, WeaponKind = TrainingWeaponKind.Sniper }
                            : settings.Weapon with { ShowWeapon = false, WeaponKind = TrainingWeaponKind.None };
                    onWeaponChanged(nextWeapon);
                }
                ImGui.Spacing();

                float miniW = 152f;
                ThemePalette.DrawStatCard("rdy_dur", "Duration", $"{scenario.DurationSeconds}s", "Ranked active", ThemePalette.TextPrimary, imgui, miniW, 86f, accent);
                ImGui.SameLine();
                string tgtSub = scenario.VisualKind == TargetVisualKind.Bot ? $"{scenario.BotMaxHp:F0} HP Bots" : "Concurrent";
                ThemePalette.DrawStatCard("rdy_cnt", "Targets", $"{scenario.TargetCount}", tgtSub, ThemePalette.TextPrimary, imgui, miniW, 86f, softAccent);
                ImGui.SameLine();
                string adsSub = settings.Ads.Enabled ? $"{FormatAdsBind(settings.Ads.ActivationButton)} ({settings.Ads.Mode})" : "ADS Off";
                ThemePalette.DrawStatCard("rdy_fov", "FOV / ADS", $"{settings.Fov:F0}°", adsSub, ThemePalette.Sky, imgui, miniW, 86f, ThemePalette.Sky);
                ImGui.Spacing();

                if (ThemePalette.PrimaryButton("Start Drill (Space / Enter)", settings.AccentPreset, new Vector2(334f, 38f)))
                    onStartDrill();
                ImGui.SameLine();
                if (ThemePalette.SecondaryButton("Scenarios", new Vector2(130f, 38f)))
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
                ImGui.TextColored(ThemePalette.TextSecondary, scenario.Name);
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
                bool acClean = lastAntiCheatReport is null || lastAntiCheatReport.IsRankedEligible;
                Vector4 topCol = acClean ? ThemePalette.Emerald : ThemePalette.Rose;
                ThemePalette.DrawTopAccentStripe(ImGui.GetWindowDrawList(), ImGui.GetWindowPos(), 536f, topCol, 2f);
                ImGui.TextColored(topCol, acClean ? "Saved to SQLite · Anti-Cheat Verified" : "Saved to SQLite · Anti-Cheat Flagged");
                if (m.IsPersonalBest)
                {
                    ImGui.SameLine(356f);
                    ImGui.TextColored(ThemePalette.Amber, "PERSONAL RECORD");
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
                        ImGui.TextColored(lastEloOutcome.RankAfter.AccentColor, $"{lastEloOutcome.RankAfter.DisplayName} ({lastEloOutcome.EloAfter:N0} ELO)");
                        float deltaW = ImGui.CalcTextSize(deltaLabel).X;
                        ImGui.SameLine(MathF.Max(310f, 490f - deltaW - 16f));
                        ImGui.TextColored(deltaCol, deltaLabel);
                        ImGui.PushTextWrapPos(476f);
                        ImGui.TextColored(acClean ? ThemePalette.TextSecondary : ThemePalette.Rose, lastEloOutcome.Reason);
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
