using System.Globalization;
using System.Numerics;
using ImGuiNET;
using ORBAIM.Core;
using ORBAIM.Graphics;
using ORBAIM.Scenarios;

namespace ORBAIM.UI.Views;

public static class HomeView
{
    public static void Render(
        ImGuiController imgui,
        string accentPreset,
        UserSettings settings,
        IReadOnlyList<TrainingSessionRecord> sessions,
        IReadOnlyList<SavedProfileRecord> profiles,
        bool overlayActive,
        Action<NavSection> onNavigate,
        Action<ScenarioConfig> onLaunchScenario)
    {
        int totalRuns = sessions.Count;
        int bestScore = totalRuns > 0 ? sessions.Max(s => s.Score) : 0;
        double meanAcc = totalRuns > 0 ? Math.Round(sessions.Average(s => s.AccuracyPercent), 1) : 0.0;
        var softAccent = ThemePalette.AccentSoft(accentPreset);
        var accent = ThemePalette.AccentPrimary(accentPreset);
        var secondary = ThemePalette.AccentSecondary(accentPreset);

        float availW = ImGui.GetContentRegionAvail().X;
        float heroLeftW = MathF.Max(430f, availW * 0.56f);
        float heroRightW = MathF.Max(310f, availW - heroLeftW - 14f);

        // 1. Primary Esports Launcher Hero Split
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("home_hero", new Vector2(availW, 274f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            var heroPos = ImGui.GetWindowPos();
            var dl = ImGui.GetWindowDrawList();
            ThemePalette.DrawTopAccentStripe(dl, heroPos, availW, accent, 2f);

            // Subtle architectural reticle graphic in top-right of hero copy pane
            var decorCenter = new Vector2(heroPos.X + heroLeftW - 62f, heroPos.Y + 54f);
            dl.AddCircle(decorCenter, 36f, ImGui.GetColorU32(new Vector4(accent.X, accent.Y, accent.Z, 0.16f)), 32, 1.4f);
            dl.AddCircle(decorCenter, 22f, ImGui.GetColorU32(new Vector4(secondary.X, secondary.Y, secondary.Z, 0.22f)), 24, 1.2f);
            dl.AddLine(new Vector2(decorCenter.X - 46f, decorCenter.Y), new Vector2(decorCenter.X + 46f, decorCenter.Y), ImGui.GetColorU32(new Vector4(secondary.X, secondary.Y, secondary.Z, 0.12f)), 1f);

            ImGui.BeginGroup();
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(6f, 6f));
            if (ImGui.BeginChild("hero_copy", new Vector2(heroLeftW - 26f, 240f), ImGuiChildFlags.None, ImGuiWindowFlags.NoScrollbar))
            {
                ImGui.TextColored(secondary, "PRECISION AIM ARENA  ·  CROSSHAIR OVERLAY  ·  CONFIG LAB");
                ImGui.Spacing();
                ImGui.PushFont(imgui.DisplayFont);
                ImGui.PushTextWrapPos(heroLeftW - 44f);
                ImGui.TextUnformatted("Train raw mechanical aim and decode game configurations with clarity.");
                ImGui.PopTextWrapPos();
                ImGui.PopFont();
                ImGui.Spacing();
                ImGui.PushTextWrapPos(heroLeftW - 44f);
                ImGui.TextColored(ThemePalette.TextSecondary,
                    "Native OpenGL 3D training with Windows Raw Input, smooth right-click ADS aiming, live Crosshair Overlay for desktop games, and a read-only Configuration Lab.");
                ImGui.PopTextWrapPos();
                ImGui.Dummy(new Vector2(0, 12f));

                if (ThemePalette.PrimaryButton("Launch Gridshot Arena", accentPreset, new Vector2(188f, 36f)))
                    onLaunchScenario(ScenarioPresets.All[0]);
                ImGui.SameLine();
                if (ThemePalette.SecondaryButton("Open Configuration Lab", new Vector2(186f, 36f)))
                    onNavigate(NavSection.ConfigLab);
                ImGui.SameLine();
                if (ThemePalette.SecondaryButton("All 10 Scenarios", new Vector2(138f, 36f)))
                    onNavigate(NavSection.Training);
            }
            ImGui.EndChild();
            ImGui.PopStyleVar();
            ImGui.EndGroup();

            ImGui.SameLine(heroLeftW);

            // 2x2 KPI Cards
            float cardW = (heroRightW - 22f) * 0.5f;
            ImGui.BeginGroup();
            ThemePalette.DrawStatCard("kpi_drills", "Completed Drills",
                totalRuns.ToString("N0", CultureInfo.InvariantCulture),
                "Persisted locally in SQLite", ThemePalette.TextPrimary, imgui, cardW, 112f, accent);
            ImGui.SameLine();
            ThemePalette.DrawStatCard("kpi_peak", "Peak Score",
                bestScore.ToString("N0", CultureInfo.InvariantCulture),
                "Personal best across drills", softAccent, imgui, cardW, 112f, softAccent);
            ThemePalette.DrawStatCard("kpi_acc", "Mean Accuracy",
                totalRuns > 0 ? string.Format(CultureInfo.InvariantCulture, "{0:F1}%", meanAcc) : "—",
                "Across logged sessions", ThemePalette.Emerald, imgui, cardW, 112f, ThemePalette.Emerald);
            ImGui.SameLine();
            ThemePalette.DrawStatCard("kpi_prof", "Saved Config Profiles",
                profiles.Count.ToString(CultureInfo.InvariantCulture),
                settings.Ads.Enabled ? "Right-Click ADS Ready" : "ADS Disabled", ThemePalette.Sky, imgui, cardW, 112f, ThemePalette.Sky);
            ImGui.EndGroup();
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.Spacing();

        // 2. Core Training Scenarios with Tactical Vector Thumbnails
        ImGui.PushFont(imgui.HeadingFont);
        ImGui.TextUnformatted("Core Training Scenarios");
        ImGui.PopFont();
        ImGui.SameLine(MathF.Max(260f, availW - 148f));
        if (ThemePalette.SecondaryButton("Browse All 10 >", new Vector2(148f, 28f)))
            onNavigate(NavSection.Training);
        ImGui.TextColored(ThemePalette.TextSecondary, "Launch directly into calibrated 3D drills with instant Raw Input and optional ADS zoom.");
        ImGui.Spacing();

        float scCardW = (availW - 36f) * 0.25f;
        for (int i = 0; i < 4; i++)
        {
            var sc = ScenarioPresets.All[i];
            if (i > 0) ImGui.SameLine();
            ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
            if (ImGui.BeginChild($"home_sc_{sc.Id}", new Vector2(scCardW, 224f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
            {
                var p0 = ImGui.GetWindowPos();
                var dl = ImGui.GetWindowDrawList();
                var diffCol = ThemePalette.DifficultyColor(sc.Difficulty);
                ThemePalette.DrawTopAccentStripe(dl, p0, scCardW, accent, 2f);

                // Visual scenario thumbnail inside card
                var thumbMin = new Vector2(p0.X + 14f, p0.Y + 14f);
                var thumbMax = new Vector2(p0.X + scCardW - 14f, p0.Y + 68f);
                ThemePalette.DrawScenarioThumbnail(dl, thumbMin, thumbMax, sc, accentPreset);

                ImGui.SetCursorPosY(74f);
                ImGui.TextColored(diffCol, sc.Difficulty.ToUpperInvariant());
                ImGui.SameLine();
                ImGui.TextColored(ThemePalette.TextMuted, $"· {sc.Category} · {sc.DurationSeconds}s");

                ImGui.PushFont(imgui.HeadingFont);
                ImGui.TextUnformatted(sc.Name);
                ImGui.PopFont();

                ImGui.PushTextWrapPos(scCardW - 22f);
                ImGui.TextColored(ThemePalette.TextSecondary, sc.Description);
                ImGui.PopTextWrapPos();

                ImGui.SetCursorPosY(178f);
                if (ThemePalette.SecondaryButton($"Start {sc.Name}##home_{sc.Id}", new Vector2(scCardW - 28f, 32f)))
                    onLaunchScenario(sc);
            }
            ImGui.EndChild();
            ImGui.PopStyleColor();
        }

        ImGui.Spacing();

        // 3. System Modules & Recent Activity
        float triW = (availW - 24f) / 3f;
        DrawModuleCard(
            id: "home_feat_lab",
            width: triW,
            icon: NavSection.ConfigLab,
            title: "Configuration Lab",
            accentColor: softAccent,
            body: "Reversible pipeline for Roblox Rivals exports (reverse + ASCII -1), plain JSON, Base64, Hex, Learning Mode explanations, and lossless diffing.",
            ctaLabel: "Inspect Configurations >",
            onClick: () => onNavigate(NavSection.ConfigLab));

        ImGui.SameLine();

        DrawModuleCard(
            id: "home_feat_overlay",
            width: triW,
            icon: NavSection.CrosshairOverlay,
            title: overlayActive ? "Crosshair Overlay (Active)" : "Crosshair Overlay",
            accentColor: overlayActive ? ThemePalette.Emerald : ThemePalette.Sky,
            body: "Transparent click-through Windows crosshair overlay with automatic foreground game detection, per-game profiles, and anti-cheat compatibility rules.",
            ctaLabel: "Configure Overlay & Games >",
            onClick: () => onNavigate(NavSection.CrosshairOverlay));

        ImGui.SameLine();

        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("home_recent", new Vector2(triW, 162f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            var p0 = ImGui.GetWindowPos();
            var dl = ImGui.GetWindowDrawList();
            ThemePalette.DrawNavIcon(dl, new Vector2(p0.X + 24f, p0.Y + 23f), 7f, NavSection.Statistics, ImGui.GetColorU32(ThemePalette.Emerald));
            ImGui.SetCursorPosX(38f);
            ImGui.TextColored(ThemePalette.Emerald, "Recent Training Activity");
            ImGui.Spacing();
            if (sessions.Count == 0)
            {
                ImGui.PushTextWrapPos(triW - 24f);
                ImGui.TextColored(ThemePalette.TextSecondary, "No runs recorded yet. Launch any scenario to record your baseline score and reaction latency.");
                ImGui.PopTextWrapPos();
            }
            else
            {
                ImGui.PushFont(imgui.MonoFont);
                foreach (var run in sessions.Take(3))
                {
                    string rowText = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0,-15} {1,7:N0} pts  {2,5:F1}%",
                        run.ScenarioName.Length > 15 ? run.ScenarioName[..15] : run.ScenarioName,
                        run.Score,
                        run.AccuracyPercent);
                    ImGui.TextColored(ThemePalette.TextPrimary, rowText);
                }
                ImGui.PopFont();
            }
            ImGui.SetCursorPosY(116f);
            if (ThemePalette.SecondaryButton("View Analytics & Charts >", new Vector2(triW - 32f, 30f)))
                onNavigate(NavSection.Statistics);
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }

    private static void DrawModuleCard(
        string id,
        float width,
        NavSection icon,
        string title,
        Vector4 accentColor,
        string body,
        string ctaLabel,
        Action onClick)
    {
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild(id, new Vector2(width, 162f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            var p0 = ImGui.GetWindowPos();
            var dl = ImGui.GetWindowDrawList();
            ThemePalette.DrawNavIcon(dl, new Vector2(p0.X + 24f, p0.Y + 23f), 7f, icon, ImGui.GetColorU32(accentColor));
            ImGui.SetCursorPosX(38f);
            ImGui.TextColored(accentColor, title);
            ImGui.Spacing();
            ImGui.PushTextWrapPos(width - 24f);
            ImGui.TextColored(ThemePalette.TextSecondary, body);
            ImGui.PopTextWrapPos();
            ImGui.SetCursorPosY(116f);
            if (ThemePalette.SecondaryButton(ctaLabel, new Vector2(width - 32f, 30f)))
                onClick();
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }
}
