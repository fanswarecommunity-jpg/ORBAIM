using System.Globalization;
using System.Numerics;
using ImGuiNET;
using ORBAIM.Core;
using ORBAIM.Graphics;
using ORBAIM.Scenarios;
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
        Action onStartDrill,
        Action onResume,
        Action onPause,
        Action onRestart,
        Action onFinishAndSave,
        Action onExitToTraining,
        Action onMinimizeWindow,
        Action onToggleMaximizeWindow,
        Action onCloseWindow)
    {
        var accent = ThemePalette.AccentPrimary(settings.AccentPreset);
        var softAccent = ThemePalette.AccentSoft(settings.AccentPreset);
        var m = engine.Metrics;

        // 1. Subtle unobtrusive ADS peripheral framing + Center Crosshair when playing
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
        }

        // 2. Top Perimeter Telemetry Bar (sleek translucent esports HUD)
        var hudBg = new Vector4(0.043f, 0.059f, 0.094f, 0.86f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(16f, 10f));
        ImGui.SetNextWindowPos(new Vector2(18f, 16f), ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(MathF.Min(540f, viewW - 440f), 62f), ImGuiCond.Always);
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

        // Top-Center Timer + optional ADS Zoom indicator
        ImGui.SetNextWindowPos(new Vector2(viewW * 0.5f - 70f, 16f), ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(140f, 62f), ImGuiCond.Always);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, hudBg);
        ImGui.PushStyleColor(ImGuiCol.Border, adsState.IsAiming ? ThemePalette.Sky : ThemePalette.Border);
        if (ImGui.Begin("##hud_time", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoSavedSettings))
        {
            string topLbl = adsState.BlendFactor > 0.1f
                ? $"ADS · {effectiveFov:F0}°"
                : "REMAINING";
            ImGui.TextColored(adsState.BlendFactor > 0.1f ? ThemePalette.Sky : ThemePalette.TextMuted, $"  {topLbl}");
            ImGui.PushFont(imgui.HeadingFont);
            ImGui.TextUnformatted($"    {Math.Ceiling(m.TimeRemainingSeconds):F0}s");
            ImGui.PopFont();
        }
        ImGui.End();
        ImGui.PopStyleColor(2);

        // Top-Right FPS + Controls
        float rightBarW = phase == PlayPhase.Playing ? 326f : 400f;
        ImGui.SetNextWindowPos(new Vector2(viewW - rightBarW - 18f, 16f), ImGuiCond.Always);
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
                if (ThemePalette.SecondaryButton("Exit", new Vector2(58f, 28f)))
                    onExitToTraining();
                ImGui.SameLine(rightBarW - 128f);
                ImGui.SetCursorPosY(14f);
                ThemePalette.DrawWindowControlButtons(isMaximized, onMinimizeWindow, onToggleMaximizeWindow, onCloseWindow);
            }
        }
        ImGui.End();
        ImGui.PopStyleColor();

        // Bottom Status Strip
        ImGui.SetNextWindowPos(new Vector2(18f, viewH - 52f), ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(viewW - 36f, 36f), ImGuiCond.Always);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, hudBg);
        if (ImGui.Begin("##hud_bottom", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoSavedSettings))
        {
            ImGui.PushFont(imgui.MonoFont);
            ImGui.TextColored(ThemePalette.TextSecondary,
                $"Hits {m.Hits}  ·  Misses {m.Misses}  ·  Destroyed {m.TargetsDestroyed}  ·  {m.HitsPerMinute:F1} HPM");
            ImGui.PopFont();

            string adsHint = settings.Ads.Enabled
                ? $"{FormatAdsBind(settings.Ads.ActivationButton)} ADS ({settings.Ads.Mode}) · "
                : string.Empty;
            string hint = $"{adsHint}Raw Input · Esc/P Pause · R Restart";
            float hw = ImGui.CalcTextSize(hint).X;
            ImGui.SameLine(MathF.Max(380f, viewW - hw - 58f));
            ImGui.TextColored(ThemePalette.TextMuted, hint);
        }
        ImGui.End();
        ImGui.PopStyleColor();
        ImGui.PopStyleVar();

        // 3. Modals (Ready / Paused / Results)
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(22f, 18f));
        if (phase == PlayPhase.Ready)
        {
            ImGui.SetNextWindowPos(new Vector2(viewW * 0.5f, viewH * 0.5f), ImGuiCond.Always, new Vector2(0.5f, 0.5f));
            ImGui.SetNextWindowSize(new Vector2(490f, 326f), ImGuiCond.Always);
            ImGui.PushStyleColor(ImGuiCol.WindowBg, ThemePalette.BgCard);
            if (ImGui.Begin("##play_ready", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings))
            {
                ThemePalette.DrawTopAccentStripe(ImGui.GetWindowDrawList(), ImGui.GetWindowPos(), 490f, accent, 2f);
                ImGui.TextColored(ThemePalette.DifficultyColor(scenario.Difficulty), $"{scenario.Category.ToUpperInvariant()} · {scenario.Difficulty.ToUpperInvariant()}");
                ImGui.PushFont(imgui.DisplayFont);
                ImGui.TextUnformatted(scenario.Name);
                ImGui.PopFont();
                ImGui.PushTextWrapPos(444f);
                ImGui.TextColored(ThemePalette.TextSecondary, scenario.Description);
                ImGui.PopTextWrapPos();
                ImGui.Spacing();

                float miniW = 141f;
                ThemePalette.DrawStatCard("rdy_dur", "Duration", $"{scenario.DurationSeconds}s", "Seconds", ThemePalette.TextPrimary, imgui, miniW, 88f, accent);
                ImGui.SameLine();
                ThemePalette.DrawStatCard("rdy_cnt", "Targets", $"{scenario.TargetCount}", "Concurrent", ThemePalette.TextPrimary, imgui, miniW, 88f, softAccent);
                ImGui.SameLine();
                string adsSub = settings.Ads.Enabled ? $"{FormatAdsBind(settings.Ads.ActivationButton)} ({settings.Ads.Mode})" : "ADS Off";
                ThemePalette.DrawStatCard("rdy_fov", "FOV / ADS", $"{settings.Fov:F0}°", adsSub, ThemePalette.Sky, imgui, miniW, 88f, ThemePalette.Sky);
                ImGui.Spacing();

                if (ThemePalette.PrimaryButton("Start Drill (Space / Enter)", settings.AccentPreset, new Vector2(310f, 38f)))
                    onStartDrill();
                ImGui.SameLine();
                if (ThemePalette.SecondaryButton("Scenarios", new Vector2(124f, 38f)))
                    onExitToTraining();
            }
            ImGui.End();
            ImGui.PopStyleColor();
        }
        else if (phase == PlayPhase.Paused)
        {
            ImGui.SetNextWindowPos(new Vector2(viewW * 0.5f, viewH * 0.5f), ImGuiCond.Always, new Vector2(0.5f, 0.5f));
            ImGui.SetNextWindowSize(new Vector2(396f, 340f), ImGuiCond.Always);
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
            ImGui.SetNextWindowPos(new Vector2(viewW * 0.5f, viewH * 0.5f), ImGuiCond.Always, new Vector2(0.5f, 0.5f));
            ImGui.SetNextWindowSize(new Vector2(524f, 390f), ImGuiCond.Always);
            ImGui.PushStyleColor(ImGuiCol.WindowBg, ThemePalette.BgCard);
            if (ImGui.Begin("##play_results", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings))
            {
                ThemePalette.DrawTopAccentStripe(ImGui.GetWindowDrawList(), ImGui.GetWindowPos(), 524f, ThemePalette.Emerald, 2f);
                ImGui.TextColored(ThemePalette.Emerald, "Saved to SQLite Statistics");
                if (m.IsPersonalBest)
                {
                    ImGui.SameLine(348f);
                    ImGui.TextColored(ThemePalette.Amber, "PERSONAL RECORD");
                }
                ImGui.PushFont(imgui.DisplayFont);
                ImGui.TextUnformatted($"{m.ScenarioName} Complete");
                ImGui.PopFont();
                ImGui.Spacing();

                float cw = 154f;
                ThemePalette.DrawStatCard("rs_sc", "Final Score", m.Score.ToString("N0", CultureInfo.InvariantCulture), "Points", softAccent, imgui, cw, 88f, accent);
                ImGui.SameLine();
                ThemePalette.DrawStatCard("rs_ac", "Accuracy", string.Format(CultureInfo.InvariantCulture, "{0:F1}%", m.AccuracyPercent), "Hit rate", ThemePalette.Emerald, imgui, cw, 88f, ThemePalette.Emerald);
                ImGui.SameLine();
                ThemePalette.DrawStatCard("rs_rt", "Avg Reaction", m.AverageReactionMs > 0 ? $"{m.AverageReactionMs:F0}ms" : "—", "Latency", ThemePalette.TextPrimary, imgui, cw, 88f, ThemePalette.Sky);

                ThemePalette.DrawStatCard("rs_hm", "Hits / Misses", $"{m.Hits} / {m.Misses}", "Shots", ThemePalette.TextPrimary, imgui, cw, 88f);
                ImGui.SameLine();
                ThemePalette.DrawStatCard("rs_hpm", "Hits / Min", string.Format(CultureInfo.InvariantCulture, "{0:F1}", m.HitsPerMinute), "Tempo", ThemePalette.TextPrimary, imgui, cw, 88f);
                ImGui.SameLine();
                ThemePalette.DrawStatCard("rs_dur", "Duration", string.Format(CultureInfo.InvariantCulture, "{0:F1}s", m.ElapsedSeconds), "Elapsed", ThemePalette.TextPrimary, imgui, cw, 88f);
                ImGui.Spacing();

                if (ThemePalette.PrimaryButton("Play Again", settings.AccentPreset, new Vector2(308f, 38f)))
                    onRestart();
                ImGui.SameLine();
                if (ThemePalette.SecondaryButton("Back to Scenarios", new Vector2(162f, 38f)))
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
