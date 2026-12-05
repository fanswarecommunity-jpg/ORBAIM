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
            if (ImGui.BeginChild("home_update_banner", new Vector2(availW, 46f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
            {
                const float btnW = 186f;
                float innerW = availW - 32f;
                float btnX = 16f + MathF.Max(260f, innerW - btnW);
                ImGui.SetCursorPosY(13f);
                string summaryText = updaterSnap.State is AutoUpdaterState.Downloading or AutoUpdaterState.Verifying
                    ? updaterSnap.StatusMessage
                    : $"Update {updaterSnap.LatestTag} available  ·  {updaterSnap.InstallerFileName}";
                ThemePalette.TextWrappedColored(ThemePalette.Emerald, summaryText, btnX - 16f);
                ImGui.SameLine(btnX);
                ImGui.SetCursorPosY(9f);
                bool busy = updaterSnap.State is AutoUpdaterState.Downloading or AutoUpdaterState.Verifying;
                string cta = busy ? $"{updaterSnap.DownloadProgress * 100f:F0}% Downloading..." : "Install Update";
                if (ThemePalette.PrimaryButton(cta, accentPreset, new Vector2(btnW, 28f)) && !busy)
                    onTriggerUpdate();
            }
            ImGui.EndChild();
            ImGui.PopStyleColor(2);
            ImGui.Dummy(new Vector2(0, ThemePalette.SpaceSm));
        }

        // 1. Primary Esports Launcher Hero Split
        const float heroH = 264f;
        const float heroPad = 16f;
        const float heroColsGap = 18f;
        float heroInnerW = MathF.Max(480f, availW - heroPad * 2f);
        float heroInnerH = heroH - heroPad * 2f;
        float heroLeftW = MathF.Floor((heroInnerW - heroColsGap) * 0.56f);
        float heroRightW = heroInnerW - heroColsGap - heroLeftW;

        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("home_hero", new Vector2(availW, heroH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            var heroPos = ImGui.GetWindowPos();
            var dl = ImGui.GetWindowDrawList();
            ThemePalette.DrawTopAccentStripe(dl, heroPos, availW, accent, 2f);

            var decorCenter = new Vector2(heroPos.X + heroPad + heroLeftW - 44f, heroPos.Y + 48f);
            dl.AddCircle(decorCenter, 32f, ImGui.GetColorU32(new Vector4(accent.X, accent.Y, accent.Z, 0.16f)), 32, 1.4f);
            dl.AddCircle(decorCenter, 19f, ImGui.GetColorU32(new Vector4(secondary.X, secondary.Y, secondary.Z, 0.22f)), 24, 1.2f);
            dl.AddLine(new Vector2(decorCenter.X - 40f, decorCenter.Y), new Vector2(decorCenter.X + 40f, decorCenter.Y), ImGui.GetColorU32(new Vector4(secondary.X, secondary.Y, secondary.Z, 0.12f)), 1f);

            ImGui.BeginGroup();
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
            if (ImGui.BeginChild("hero_copy", new Vector2(heroLeftW, heroInnerH), ImGuiChildFlags.None, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoBackground))
            {
                ThemePalette.TextColored(secondary, "PRECISION AIM ARENA  ·  RANKED ELO  ·  CROSSHAIR OVERLAY");
                ImGui.Dummy(new Vector2(0, 6f));
                ImGui.PushFont(imgui.DisplayFont);
                ImGui.PushTextWrapPos(0f);
                ImGui.TextUnformatted("Train raw mechanical aim and climb the Ranked ladder.");
                ImGui.PopTextWrapPos();
                ImGui.PopFont();
                ImGui.Dummy(new Vector2(0, 6f));
                ThemePalette.TextWrappedColored(
                    ThemePalette.TextSecondary,
                    $"Native OpenGL 3D training across {ArenaMapCatalog.All.Count} lit Arena Maps with 5 auto-matched weapons, Move & Slide 360° Combat Bots, Anti-Cheat Ranked ELO, ADS, Overlay, and Config Lab.");

                const float ctaH = 36f;
                const float ctaGap = 8f;
                float cta1W = MathF.Min(190f, MathF.Floor((heroLeftW - ctaGap * 2f) * 0.40f));
                float cta2W = MathF.Min(132f, MathF.Floor((heroLeftW - ctaGap * 2f) * 0.28f));
                float cta3W = MathF.Min(152f, heroLeftW - cta1W - cta2W - ctaGap * 2f);

                ImGui.SetCursorPos(new Vector2(0f, heroInnerH - ctaH));
                if (ThemePalette.PrimaryButton("Launch Gridshot Arena", accentPreset, new Vector2(cta1W, ctaH)))
                    onLaunchScenario(ScenarioPresets.All[0]);
                ImGui.SameLine(0f, ctaGap);
                if (ThemePalette.SecondaryButton("Open Ranked", new Vector2(cta2W, ctaH)))
                    onNavigate(NavSection.Ranked);
                ImGui.SameLine(0f, ctaGap);
                if (ThemePalette.SecondaryButton($"All {ScenarioPresets.All.Count} Scenarios", new Vector2(cta3W, ctaH)))
                    onNavigate(NavSection.Training);
            }
            ImGui.EndChild();
            ImGui.PopStyleVar();
            ImGui.EndGroup();

            ImGui.SameLine(heroPad + heroLeftW + heroColsGap);

            // 2x2 KPI Cards aligned to heroInnerH (112 + 8 + 112 = 232)
            const float kpiGapX = 10f;
            const float kpiGapY = 8f;
            float cardW = MathF.Floor((heroRightW - kpiGapX) * 0.5f);
            float cardRightW = heroRightW - cardW - kpiGapX;
            const float cardH = 112f;

            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(kpiGapX, kpiGapY));
            ImGui.BeginGroup();
            ThemePalette.DrawStatCard("kpi_rank", "Ranked Standing",
                rankInfo.DisplayName,
                rankedProfile.MatchesPlayed > 0 ? $"{rankedProfile.Elo:N0} ELO · {rankedProfile.MatchesPlayed} drills" : "Play 1 drill to calibrate",
                rankInfo.AccentColor, imgui, cardW, cardH, rankInfo.PrimaryColor);
            ImGui.SameLine(0f, kpiGapX);
            ThemePalette.DrawStatCard("kpi_peak", "Peak Score",
                bestScore.ToString("N0", CultureInfo.InvariantCulture),
                $"{totalRuns} completed runs", softAccent, imgui, cardRightW, cardH, softAccent);
            ThemePalette.DrawStatCard("kpi_acc", "Mean Accuracy",
                totalRuns > 0 ? string.Format(CultureInfo.InvariantCulture, "{0:F1}%", meanAcc) : "—",
                "Across logged sessions", ThemePalette.Emerald, imgui, cardW, cardH, ThemePalette.Emerald);
            ImGui.SameLine(0f, kpiGapX);
            ThemePalette.DrawStatCard("kpi_prof", "Saved Config Profiles",
                profiles.Count.ToString(CultureInfo.InvariantCulture),
                settings.Ads.Enabled ? "Right-Click ADS Ready" : "ADS Disabled", ThemePalette.Sky, imgui, cardRightW, cardH, ThemePalette.Sky);
            ImGui.EndGroup();
            ImGui.PopStyleVar();
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.Dummy(new Vector2(0, ThemePalette.SpaceMd));

        // 2. Spotlight Scenarios (Gridshot, Tactical Slide & Combat, Dummy Practice Bots, Sniper Practice Bots)
        float headerStartX = ImGui.GetCursorPosX();
        const float browseBtnW = 156f;
        ImGui.BeginGroup();
        ImGui.PushFont(imgui.HeadingFont);
        ImGui.TextUnformatted("Featured Training Scenarios");
        ImGui.PopFont();
        ThemePalette.TextColored(ThemePalette.TextSecondary, "Move & slide 360° Tactical Combat, Dummy tracking bots with live HP, and Sniper headshot bots.");
        ImGui.EndGroup();

        ImGui.SameLine(headerStartX + MathF.Max(280f, availW - browseBtnW));
        if (ThemePalette.SecondaryButton($"Browse All {ScenarioPresets.All.Count} >", new Vector2(browseBtnW, 30f)))
            onNavigate(NavSection.Training);

        ImGui.Dummy(new Vector2(0, ThemePalette.SpaceXs));

        ScenarioConfig[] spotlight =
        [
            ScenarioPresets.All.First(s => s.Kind == ScenarioKind.Gridshot),
            ScenarioPresets.All.First(s => s.Kind == ScenarioKind.TacticalSlideCombat),
            ScenarioPresets.All.First(s => s.Kind == ScenarioKind.DummyPractice),
            ScenarioPresets.All.First(s => s.Kind == ScenarioKind.SniperPractice),
        ];

        const float scGap = 12f;
        float scCardW = MathF.Floor((availW - scGap * 3f) / 4f);
        const float scCardH = 248f;
        for (int i = 0; i < spotlight.Length; i++)
        {
            var sc = spotlight[i];
            float thisCardW = i == spotlight.Length - 1
                ? availW - (scCardW + scGap) * 3f
                : scCardW;
            if (i > 0) ImGui.SameLine(0f, scGap);
            bool cardHovered = ImGui.IsMouseHoveringRect(ImGui.GetCursorScreenPos(), ImGui.GetCursorScreenPos() + new Vector2(thisCardW, scCardH));
            float wHover = ThemePalette.SmoothWeight($"home_sc_{sc.Id}", cardHovered, deltaSeconds, 14f);
            var bgCol = ThemePalette.LerpColor(ThemePalette.BgCard, ThemePalette.BgElevated, wHover * 0.65f);
            var borderCol = ThemePalette.LerpColor(ThemePalette.Border, accent, wHover * 0.75f);

            ImGui.PushStyleColor(ImGuiCol.ChildBg, bgCol);
            ImGui.PushStyleColor(ImGuiCol.Border, borderCol);
            if (ImGui.BeginChild($"home_sc_{sc.Id}", new Vector2(thisCardW, scCardH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
            {
                var p0 = ImGui.GetWindowPos();
                var dl = ImGui.GetWindowDrawList();
                var diffCol = ThemePalette.DifficultyColor(sc.Difficulty);
                ThemePalette.DrawTopAccentStripe(dl, p0, thisCardW, sc.VisualKind == TargetVisualKind.Bot ? ThemePalette.Sky : accent, 2f);

                var thumbMin = new Vector2(p0.X + 14f, p0.Y + 14f);
                var thumbMax = new Vector2(p0.X + thisCardW - 14f, p0.Y + 68f);
                ThemePalette.DrawScenarioThumbnail(dl, thumbMin, thumbMax, sc, accentPreset);

                float innerW = thisCardW - 28f;
                ImGui.SetCursorPos(new Vector2(14f, 76f));
                ThemePalette.TextColored(diffCol, sc.Difficulty.ToUpperInvariant());
                ImGui.SameLine(0f, 6f);
                ThemePalette.TextColored(
                    ThemePalette.TextMuted,
                    ThemePalette.TrimToWidth($"· {sc.Category} · {sc.DurationSeconds}s", MathF.Max(40f, innerW - ImGui.CalcTextSize(sc.Difficulty.ToUpperInvariant()).X - 6f)));

                ImGui.SetCursorPosX(14f);
                ImGui.PushFont(imgui.HeadingFont);
                ImGui.TextUnformatted(ThemePalette.TrimToWidth(sc.Name, innerW));
                ImGui.PopFont();

                ImGui.SetCursorPosX(14f);
                ThemePalette.TextWrappedColored(ThemePalette.TextSecondary, sc.Description);

                ImGui.SetCursorPos(new Vector2(14f, scCardH - 46f));
                if (ThemePalette.SecondaryButton($"Start {sc.Name}##home_{sc.Id}", new Vector2(innerW, 32f)))
                    onLaunchScenario(sc);
            }
            ImGui.EndChild();
            ImGui.PopStyleColor(2);
        }

        ImGui.Dummy(new Vector2(0, ThemePalette.SpaceMd));

        // 3. System Modules & Recent Activity
        const float triGap = 12f;
        float triW = MathF.Floor((availW - triGap * 2f) / 3f);
        float triLastW = availW - (triW + triGap) * 2f;
        const float modH = 188f;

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

        ImGui.SameLine(0f, triGap);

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

        ImGui.SameLine(0f, triGap);

        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("home_recent", new Vector2(triLastW, modH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            var p0 = ImGui.GetWindowPos();
            var dl = ImGui.GetWindowDrawList();
            ThemePalette.DrawNavIcon(dl, new Vector2(p0.X + 24f, p0.Y + 25f), 7f, NavSection.Statistics, ImGui.GetColorU32(ThemePalette.Emerald));
            ImGui.SetCursorPos(new Vector2(40f, 16f));
            ThemePalette.TextColored(ThemePalette.Emerald, "Recent Training Activity");
            ImGui.SetCursorPos(new Vector2(16f, 44f));

            float recentInnerW = triLastW - 32f;
            if (sessions.Count == 0)
            {
                ThemePalette.TextWrappedColored(
                    ThemePalette.TextSecondary,
                    "No runs recorded yet. Launch any scenario to record your baseline score, accuracy, and ELO.");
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
                    ImGui.SetCursorPosX(16f);
                    ThemePalette.TextColored(ThemePalette.TextPrimary, ThemePalette.TrimToWidth(rowText, recentInnerW));
                }
                ImGui.PopFont();
            }
            ImGui.SetCursorPos(new Vector2(16f, modH - 46f));
            if (ThemePalette.SecondaryButton("View Analytics & Charts >", new Vector2(recentInnerW, 32f)))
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
            float innerW = width - 32f;
            ThemePalette.DrawNavIcon(dl, new Vector2(p0.X + 24f, p0.Y + 25f), 7f, icon, ImGui.GetColorU32(accentColor));
            ImGui.SetCursorPos(new Vector2(40f, 16f));
            ThemePalette.TextColored(accentColor, ThemePalette.TrimToWidth(title, width - 56f));
            ImGui.SetCursorPos(new Vector2(16f, 44f));
            ThemePalette.TextWrappedColored(ThemePalette.TextSecondary, body);
            ImGui.SetCursorPos(new Vector2(16f, height - 46f));
            if (ThemePalette.SecondaryButton(ctaLabel, new Vector2(innerW, 32f)))
                onClick();
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }
}
