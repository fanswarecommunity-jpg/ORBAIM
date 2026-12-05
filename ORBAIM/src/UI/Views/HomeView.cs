using System.Globalization;
using System.Numerics;
using ImGuiNET;
using ORBAIM.Core;
using ORBAIM.Graphics;
using ORBAIM.Platform;
using ORBAIM.Scenarios;

namespace ORBAIM.UI.Views;

public static class HomeView
{
    public static void Render(
        ImGuiController imgui,
        float deltaSeconds,
        string accentPreset,
        UserSettings settings,
        RankedProfile rankedProfile,
        UpdaterStatusSnapshot updaterSnap,
        IReadOnlyList<TrainingSessionRecord> sessions,
        IReadOnlyList<SavedProfileRecord> profiles,
        bool overlayActive,
        Action<NavSection> onNavigate,
        Action<ScenarioConfig> onLaunchScenario,
        Action onTriggerUpdate)
    {
        int totalRuns = sessions.Count;
        int bestScore = totalRuns > 0 ? sessions.Max(s => s.Score) : 0;
        double meanAcc = totalRuns > 0 ? Math.Round(sessions.Average(s => s.AccuracyPercent), 1) : 0.0;
        var softAccent = ThemePalette.AccentSoft(accentPreset);
        var accent = ThemePalette.AccentPrimary(accentPreset);
        var secondary = ThemePalette.AccentSecondary(accentPreset);
        var rankInfo = RankCalculator.ResolveRank(rankedProfile.Elo, rankedProfile.MatchesPlayed);

        float availW = ImGui.GetContentRegionAvail().X;

        // Optional clean update notification strip when a newer GitHub Release exists
        if (updaterSnap.UpdateAvailable)
        {
            ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgNested);
            ImGui.PushStyleColor(ImGuiCol.Border, ThemePalette.Emerald);
            if (ImGui.BeginChild("home_update_banner", new Vector2(availW, 44f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
            {
                float btnX = MathF.Max(320f, availW - 210f);
                ImGui.SetCursorPosY(11f);
                ImGui.PushTextWrapPos(btnX - 16f);
                string summaryText = updaterSnap.State is AutoUpdaterState.Downloading or AutoUpdaterState.Verifying
                    ? updaterSnap.StatusMessage
                    : $"Update {updaterSnap.LatestTag} available  ·  {updaterSnap.InstallerFileName}";
                ImGui.TextColored(ThemePalette.Emerald, summaryText);
                ImGui.PopTextWrapPos();
                ImGui.SameLine(btnX);
                ImGui.SetCursorPosY(7f);
                bool busy = updaterSnap.State is AutoUpdaterState.Downloading or AutoUpdaterState.Verifying;
                string cta = busy ? $"{updaterSnap.DownloadProgress * 100f:F0}% Downloading..." : "Install Update";
                if (ThemePalette.PrimaryButton(cta, accentPreset, new Vector2(186f, 28f)) && !busy)
                    onTriggerUpdate();
            }
            ImGui.EndChild();
            ImGui.PopStyleColor(2);
            ImGui.Spacing();
        }

        float heroLeftW = MathF.Max(430f, availW * 0.56f);
        float heroRightW = MathF.Max(310f, availW - heroLeftW - 14f);

        // 1. Primary Esports Launcher Hero Split
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("home_hero", new Vector2(availW, 276f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            var heroPos = ImGui.GetWindowPos();
            var dl = ImGui.GetWindowDrawList();
            ThemePalette.DrawTopAccentStripe(dl, heroPos, availW, accent, 2f);

            var decorCenter = new Vector2(heroPos.X + heroLeftW - 58f, heroPos.Y + 54f);
            dl.AddCircle(decorCenter, 34f, ImGui.GetColorU32(new Vector4(accent.X, accent.Y, accent.Z, 0.16f)), 32, 1.4f);
            dl.AddCircle(decorCenter, 21f, ImGui.GetColorU32(new Vector4(secondary.X, secondary.Y, secondary.Z, 0.22f)), 24, 1.2f);
            dl.AddLine(new Vector2(decorCenter.X - 44f, decorCenter.Y), new Vector2(decorCenter.X + 44f, decorCenter.Y), ImGui.GetColorU32(new Vector4(secondary.X, secondary.Y, secondary.Z, 0.12f)), 1f);

            ImGui.BeginGroup();
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(6f, 6f));
            if (ImGui.BeginChild("hero_copy", new Vector2(heroLeftW - 26f, 244f), ImGuiChildFlags.None, ImGuiWindowFlags.NoScrollbar))
            {
                ImGui.TextColored(secondary, "PRECISION AIM ARENA  ·  RANKED ELO  ·  CROSSHAIR OVERLAY");
                ImGui.Spacing();
                ImGui.PushFont(imgui.DisplayFont);
                ImGui.PushTextWrapPos(heroLeftW - 44f);
                ImGui.TextUnformatted("Train raw mechanical aim and climb the Ranked ladder.");
                ImGui.PopTextWrapPos();
                ImGui.PopFont();
                ImGui.Spacing();
                ImGui.PushTextWrapPos(heroLeftW - 44f);
                ImGui.TextColored(ThemePalette.TextSecondary,
                    "Native OpenGL 3D training across 5 Arena Maps with Assault Rifle / Sniper viewmodels, Dummy & Sniper Bots, Anti-Cheat verified Ranked ELO (No Rank to Online Archnemesis Top 100 - #1), ADS, Overlay, and Config Lab.");
                ImGui.PopTextWrapPos();

                ImGui.SetCursorPosY(194f);
                if (ThemePalette.PrimaryButton("Launch Gridshot Arena", accentPreset, new Vector2(184f, 36f)))
                    onLaunchScenario(ScenarioPresets.All[0]);
                ImGui.SameLine();
                if (ThemePalette.SecondaryButton("Open Ranked", new Vector2(132f, 36f)))
                    onNavigate(NavSection.Ranked);
                ImGui.SameLine();
                if (ThemePalette.SecondaryButton($"All {ScenarioPresets.All.Count} Scenarios", new Vector2(146f, 36f)))
                    onNavigate(NavSection.Training);
            }
            ImGui.EndChild();
            ImGui.PopStyleVar();
            ImGui.EndGroup();

            ImGui.SameLine(heroLeftW);

            // 2x2 KPI Cards
            float cardW = (heroRightW - 22f) * 0.5f;
            ImGui.BeginGroup();
            ThemePalette.DrawStatCard("kpi_rank", "Ranked Standing",
                rankInfo.DisplayName,
                rankedProfile.MatchesPlayed > 0 ? $"{rankedProfile.Elo:N0} ELO · {rankedProfile.MatchesPlayed} drills" : "Play 1 drill to calibrate",
                rankInfo.AccentColor, imgui, cardW, 114f, rankInfo.PrimaryColor);
            ImGui.SameLine();
            ThemePalette.DrawStatCard("kpi_peak", "Peak Score",
                bestScore.ToString("N0", CultureInfo.InvariantCulture),
                $"{totalRuns} completed runs", softAccent, imgui, cardW, 114f, softAccent);
            ThemePalette.DrawStatCard("kpi_acc", "Mean Accuracy",
                totalRuns > 0 ? string.Format(CultureInfo.InvariantCulture, "{0:F1}%", meanAcc) : "—",
                "Across logged sessions", ThemePalette.Emerald, imgui, cardW, 114f, ThemePalette.Emerald);
            ImGui.SameLine();
            ThemePalette.DrawStatCard("kpi_prof", "Saved Config Profiles",
                profiles.Count.ToString(CultureInfo.InvariantCulture),
                settings.Ads.Enabled ? "Right-Click ADS Ready" : "ADS Disabled", ThemePalette.Sky, imgui, cardW, 114f, ThemePalette.Sky);
            ImGui.EndGroup();
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.Spacing();

        // 2. Spotlight Scenarios (Gridshot, Dummy Practice Bots, Sniper Practice Bots, Tracking)
        ImGui.PushFont(imgui.HeadingFont);
        ImGui.TextUnformatted("Featured Training Scenarios");
        ImGui.PopFont();
        ImGui.SameLine(MathF.Max(260f, availW - 154f));
        if (ThemePalette.SecondaryButton($"Browse All {ScenarioPresets.All.Count} >", new Vector2(154f, 28f)))
            onNavigate(NavSection.Training);
        ImGui.TextColored(ThemePalette.TextSecondary, "Includes Dummy Practice tracking bots with live HP bars and Sniper Practice headshot bots.");
        ImGui.Spacing();

        ScenarioConfig[] spotlight =
        [
            ScenarioPresets.All.First(s => s.Kind == ScenarioKind.Gridshot),
            ScenarioPresets.All.First(s => s.Kind == ScenarioKind.DummyPractice),
            ScenarioPresets.All.First(s => s.Kind == ScenarioKind.SniperPractice),
            ScenarioPresets.All.First(s => s.Kind == ScenarioKind.Tracking),
        ];

        float scCardW = (availW - 36f) * 0.25f;
        const float scCardH = 236f;
        for (int i = 0; i < spotlight.Length; i++)
        {
            var sc = spotlight[i];
            if (i > 0) ImGui.SameLine();
            bool cardHovered = ImGui.IsMouseHoveringRect(ImGui.GetCursorScreenPos(), ImGui.GetCursorScreenPos() + new Vector2(scCardW, scCardH));
            float wHover = ThemePalette.SmoothWeight($"home_sc_{sc.Id}", cardHovered, deltaSeconds, 14f);
            var bgCol = ThemePalette.LerpColor(ThemePalette.BgCard, ThemePalette.BgElevated, wHover * 0.65f);
            var borderCol = ThemePalette.LerpColor(ThemePalette.Border, accent, wHover * 0.75f);

            ImGui.PushStyleColor(ImGuiCol.ChildBg, bgCol);
            ImGui.PushStyleColor(ImGuiCol.Border, borderCol);
            if (ImGui.BeginChild($"home_sc_{sc.Id}", new Vector2(scCardW, scCardH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
            {
                var p0 = ImGui.GetWindowPos();
                var dl = ImGui.GetWindowDrawList();
                var diffCol = ThemePalette.DifficultyColor(sc.Difficulty);
                ThemePalette.DrawTopAccentStripe(dl, p0, scCardW, sc.VisualKind == TargetVisualKind.Bot ? ThemePalette.Sky : accent, 2f);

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

                ImGui.SetCursorPosY(scCardH - 44f);
                if (ThemePalette.SecondaryButton($"Start {sc.Name}##home_{sc.Id}", new Vector2(scCardW - 28f, 30f)))
                    onLaunchScenario(sc);
            }
            ImGui.EndChild();
            ImGui.PopStyleColor(2);
        }

        ImGui.Spacing();

        // 3. System Modules & Recent Activity
        float triW = (availW - 24f) / 3f;
        const float modH = 174f;
        DrawModuleCard(
            id: "home_feat_lab",
            width: triW,
            height: modH,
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
            height: modH,
            icon: NavSection.CrosshairOverlay,
            title: overlayActive ? "Crosshair Overlay (Active)" : "Crosshair Overlay",
            accentColor: overlayActive ? ThemePalette.Emerald : ThemePalette.Sky,
            body: "Transparent click-through Windows crosshair overlay with automatic foreground game detection, per-game profiles, and compatibility status.",
            ctaLabel: "Configure Overlay & Games >",
            onClick: () => onNavigate(NavSection.CrosshairOverlay));

        ImGui.SameLine();

        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("home_recent", new Vector2(triW, modH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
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
                ImGui.TextColored(ThemePalette.TextSecondary, "No runs recorded yet. Launch any scenario to record your baseline score, accuracy, and ELO.");
                ImGui.PopTextWrapPos();
            }
            else
            {
                ImGui.PushFont(imgui.MonoFont);
                foreach (var run in sessions.Take(3))
                {
                    string deltaPart = run.EloDelta != 0
                        ? (run.EloDelta > 0 ? $" +{run.EloDelta}" : $" {run.EloDelta}")
                        : string.Empty;
                    string rowText = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0,-14} {1,6:N0} {2,5:F1}%{3}",
                        run.ScenarioName.Length > 14 ? run.ScenarioName[..14] : run.ScenarioName,
                        run.Score,
                        run.AccuracyPercent,
                        deltaPart);
                    ImGui.TextColored(ThemePalette.TextPrimary, rowText);
                }
                ImGui.PopFont();
            }
            ImGui.SetCursorPosY(modH - 44f);
            if (ThemePalette.SecondaryButton("View Analytics & Charts >", new Vector2(triW - 32f, 30f)))
                onNavigate(NavSection.Statistics);
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }

    private static void DrawModuleCard(
        string id,
        float width,
        float height,
        NavSection icon,
        string title,
        Vector4 accentColor,
        string body,
        string ctaLabel,
        Action onClick)
    {
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild(id, new Vector2(width, height), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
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
            ImGui.SetCursorPosY(height - 44f);
            if (ThemePalette.SecondaryButton(ctaLabel, new Vector2(width - 32f, 30f)))
                onClick();
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }
}
