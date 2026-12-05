using System.Globalization;
using System.Numerics;
using ImGuiNET;
using ORBAIM.Core;
using ORBAIM.Graphics;
using ORBAIM.Platform;
using ORBAIM.Scenarios;
using ORBAIM.Security;

namespace ORBAIM.UI.Views;

public sealed class RankedView
{
    private bool _confirmReset;
    private int _bottomTabIdx;
    private float _copiedTimer;

    public void Render(
        ImGuiController imgui,
        string accentPreset,
        RankedProfile profile,
        IReadOnlyList<TrainingSessionRecord> sessions,
        ScenarioConfig activeScenario,
        Action<ScenarioConfig> onLaunchScenario,
        Action onResetSeason,
        OnlineLeaderboardSnapshot? onlineSnap = null,
        AntiCheatReport? antiCheatReport = null,
        Action? onRefreshOnline = null,
        Action? onSubmitOnline = null)
    {
        if (_copiedTimer > 0f)
            _copiedTimer = MathF.Max(0f, _copiedTimer - 1f / 60f);

        float availW = ImGui.GetContentRegionAvail().X;
        var accent = ThemePalette.AccentPrimary(accentPreset);
        var softAccent = ThemePalette.AccentSoft(accentPreset);
        var rankInfo = RankCalculator.ResolveRank(profile.Elo, profile.MatchesPlayed);
        var peakInfo = RankCalculator.ResolveRank(profile.PeakElo, Math.Max(profile.MatchesPlayed, profile.PeakElo > 0 ? 1 : 0));
        var ac = antiCheatReport ?? AntiCheatMonitor.CreateCleanBaseline();
        Vector4 acCol = ac.Verdict switch
        {
            AntiCheatVerdict.Clean when ac.IntegrityValid => ThemePalette.Emerald,
            AntiCheatVerdict.Flagged => ThemePalette.Rose,
            _ => ThemePalette.Amber
        };

        // 1. Top Ranked Hero Card (Rank Emblem + ELO Progress + Peak Standing)
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("rk_hero", new Vector2(availW, 186f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            var p0 = ImGui.GetWindowPos();
            var dl = ImGui.GetWindowDrawList();
            ThemePalette.DrawTopAccentStripe(dl, p0, availW, rankInfo.PrimaryColor, 2.5f);

            // Rank Emblem (Silver Unranked ring when NoRank, 21-slot atlas)
            var badgeCenter = new Vector2(p0.X + 76f, p0.Y + 92f);
            ThemePalette.DrawRankBadge(dl, badgeCenter, 46f, rankInfo);

            // Rank Details Column
            ImGui.SetCursorPos(new Vector2(148f, 18f));
            ImGui.BeginGroup();
            ImGui.TextColored(ThemePalette.TextMuted, "COMPETITIVE STANDING");
            ImGui.PushFont(imgui.DisplayFont);
            ImGui.TextColored(rankInfo.AccentColor, rankInfo.DisplayName);
            ImGui.PopFont();

            if (rankInfo.Tier == RankTier.NoRank)
            {
                ImGui.TextColored(ThemePalette.TextSecondary,
                    "Play any calibrated scenario for at least 10 seconds to unlock your starting ELO placement.");
            }
            else if (rankInfo.Tier == RankTier.Archnemesis)
            {
                ImGui.PushFont(imgui.MonoFont);
                int onlinePos = onlineSnap?.LocalOnlineStanding ?? rankInfo.ArchnemesisStanding ?? 100;
                ImGui.TextColored(ThemePalette.Amber,
                    $"ONLINE ARCHEMESIS #{onlinePos} (TOP 100 - #1)  ·  {rankInfo.Elo:N0} ELO");
                ImGui.PopFont();
            }
            else
            {
                ImGui.PushFont(imgui.MonoFont);
                int remaining = Math.Max(0, rankInfo.NextTierElo - rankInfo.Elo);
                ImGui.TextColored(ThemePalette.TextSecondary,
                    $"{rankInfo.Elo:N0} ELO  ·  {remaining} ELO to next division ({rankInfo.NextTierElo:N0})");
                ImGui.PopFont();
            }

            ImGui.Spacing();
            // Smooth ELO Progress Bar
            float rightStatsW = 296f;
            bool showInlineStats = availW >= 950f;
            float leftMaxW = showInlineStats ? MathF.Max(220f, availW - rightStatsW - 196f) : MathF.Max(220f, availW - 180f);
            float barW = MathF.Min(410f, leftMaxW);
            var barPos = ImGui.GetCursorScreenPos();
            dl.AddRectFilled(barPos, new Vector2(barPos.X + barW, barPos.Y + 10f), ImGui.GetColorU32(ThemePalette.BgNested), 5f);
            float fillW = MathF.Max(rankInfo.Tier == RankTier.NoRank ? 0f : 8f, barW * rankInfo.ProgressToNext);
            if (fillW > 0f)
            {
                dl.AddRectFilled(
                    barPos,
                    new Vector2(barPos.X + fillW, barPos.Y + 10f),
                    ImGui.GetColorU32(rankInfo.PrimaryColor),
                    5f);
            }
            dl.AddRect(barPos, new Vector2(barPos.X + barW, barPos.Y + 10f), ImGui.GetColorU32(ThemePalette.BorderSubtle), 5f);
            ImGui.Dummy(new Vector2(barW, 14f));

            ImGui.Spacing();
            string playLbl = activeScenario.Name.Length > 15 ? "Play Active Drill" : $"Play {activeScenario.Name}";
            if (ThemePalette.PrimaryButton(playLbl, accentPreset, new Vector2(188f, 34f)))
                onLaunchScenario(activeScenario);
            ImGui.SameLine(0, 8f);
            if (ThemePalette.SecondaryButton("Sniper Bots", new Vector2(114f, 34f)))
                onLaunchScenario(ScenarioPresets.All.First(s => s.Kind == ScenarioKind.SniperPractice));
            ImGui.SameLine(0, 8f);
            if (!_confirmReset)
            {
                if (ThemePalette.SecondaryButton("Reset Rank", new Vector2(96f, 34f)))
                    _confirmReset = true;
            }
            else
            {
                if (ThemePalette.PrimaryButton("Confirm", "Violet", new Vector2(78f, 34f)))
                {
                    onResetSeason();
                    _confirmReset = false;
                }
                ImGui.SameLine(0, 6f);
                if (ThemePalette.SecondaryButton("Cancel", new Vector2(68f, 34f)))
                    _confirmReset = false;
            }
            ImGui.EndGroup();

            // Right KPI Column inside Hero
            if (showInlineStats)
            {
                ImGui.SetCursorPos(new Vector2(availW - rightStatsW - 18f, 18f));
                ImGui.BeginGroup();
                float miniW = (rightStatsW - 10f) * 0.5f;
                ThemePalette.DrawStatCard("rk_elo", "Current ELO",
                    profile.MatchesPlayed > 0 ? profile.Elo.ToString("N0", CultureInfo.InvariantCulture) : "—",
                    profile.MatchesPlayed > 0 ? rankInfo.DivisionGroup : "Uncalibrated",
                    rankInfo.AccentColor, imgui, miniW, 70f, rankInfo.PrimaryColor);
                ImGui.SameLine();
                ThemePalette.DrawStatCard("rk_peak", "Peak ELO",
                    profile.PeakElo > 0 ? profile.PeakElo.ToString("N0", CultureInfo.InvariantCulture) : "—",
                    profile.PeakElo > 0 ? peakInfo.DisplayName : "No Peak Yet",
                    ThemePalette.Amber, imgui, miniW, 70f, ThemePalette.Amber);

                ThemePalette.DrawStatCard("rk_matches", "Ranked Drills",
                    profile.MatchesPlayed.ToString("N0", CultureInfo.InvariantCulture),
                    $"Shield: {ac.BadgeLabel}", acCol, imgui, miniW, 70f, acCol);
                ImGui.SameLine();
                var ratedRuns = sessions.Where(s => s.EloDelta != 0 || s.EloAfter > 0).ToList();
                int lastDelta = ratedRuns.Count > 0 ? ratedRuns[0].EloDelta : 0;
                string deltaText = ratedRuns.Count == 0 ? "—" : (lastDelta >= 0 ? $"+{lastDelta}" : $"{lastDelta}");
                ThemePalette.DrawStatCard("rk_last", "Last Match",
                    deltaText,
                    ratedRuns.Count > 0 ? ratedRuns[0].ScenarioName : "Play a drill",
                    lastDelta >= 0 ? ThemePalette.Emerald : ThemePalette.Rose, imgui, miniW, 70f,
                    lastDelta >= 0 ? ThemePalette.Emerald : ThemePalette.Rose);
                ImGui.EndGroup();
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.Spacing();

        // 2. Dual Status Row: ORBAIM Anti-Cheat Shield + Online Rank (ONLY Archnemesis Top 100 - #1)
        float halfW = (availW - 12f) * 0.5f;
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        ImGui.PushStyleColor(ImGuiCol.Border, acCol);
        if (ImGui.BeginChild("rk_ac_card", new Vector2(halfW, 92f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            ImGui.TextColored(acCol, $"ORBAIM ANTI-CHEAT SHIELD  ·  {ac.BadgeLabel.ToUpperInvariant()}");
            ImGui.PushTextWrapPos(halfW - 22f);
            ImGui.TextColored(ThemePalette.TextSecondary, ac.Summary);
            ImGui.PopTextWrapPos();
            ImGui.PushFont(imgui.MonoFont);
            ImGui.TextColored(ThemePalette.TextMuted,
                $"Raw Hardware Input: {ac.HardwareInputRatio * 100.0:F0}%  ·  Integrity: {(ac.IntegrityValid ? "Sealed" : "Mismatch")}");
            ImGui.PopFont();
        }
        ImGui.EndChild();
        ImGui.PopStyleColor(2);

        ImGui.SameLine(0, 12f);

        bool archUnlocked = rankInfo.Tier == RankTier.Archnemesis && ac.IsOnlineEligible;
        Vector4 onlineBorder = archUnlocked ? ThemePalette.Amber : ThemePalette.Border;
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        ImGui.PushStyleColor(ImGuiCol.Border, onlineBorder);
        if (ImGui.BeginChild("rk_online_card", new Vector2(halfW, 92f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            string onlineHeader = archUnlocked
                ? $"ONLINE ARCHEMESIS (#{onlineSnap?.LocalOnlineStanding ?? rankInfo.ArchnemesisStanding ?? 100} / TOP 100)"
                : "ONLINE RANK · ARCHEMESIS TOP 100 - #1 ONLY";
            ImGui.TextColored(archUnlocked ? ThemePalette.Amber : ThemePalette.TextMuted, onlineHeader);

            string onlineMsg = onlineSnap?.StatusMessage ??
                (archUnlocked
                    ? "Verified Archnemesis standing ready for Top 100 - #1 sync."
                    : "Exclusive to verified Archnemesis players (2,500+ ELO).");
            ImGui.PushTextWrapPos(halfW - 22f);
            ImGui.TextColored(ThemePalette.TextSecondary, onlineMsg);
            ImGui.PopTextWrapPos();

            ImGui.SetCursorPosY(56f);
            if (ThemePalette.SecondaryButton("Sync Online", new Vector2(114f, 26f)))
            {
                _bottomTabIdx = 1;
                onRefreshOnline?.Invoke();
            }
            if (archUnlocked)
            {
                ImGui.SameLine(0, 8f);
                if (ThemePalette.PrimaryButton("Claim / Submit Top 100", accentPreset, new Vector2(180f, 26f)))
                {
                    _bottomTabIdx = 1;
                    onSubmitOnline?.Invoke();
                }
                if (onlineSnap is not null && !string.IsNullOrWhiteSpace(onlineSnap.SignedClaimPayload))
                {
                    ImGui.SameLine(0, 8f);
                    string copyLbl = _copiedTimer > 0f ? "Copied!" : "Copy Proof";
                    if (ThemePalette.SecondaryButton(copyLbl, new Vector2(96f, 26f)))
                    {
                        ImGui.SetClipboardText(onlineSnap.SignedClaimPayload);
                        _copiedTimer = 2.0f;
                    }
                }
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor(2);

        ImGui.Spacing();

        // 3. Full Rank Ladder Showcase
        ImGui.PushFont(imgui.HeadingFont);
        ImGui.TextUnformatted("Competitive Rank Ladder");
        ImGui.PopFont();
        ImGui.TextColored(ThemePalette.TextSecondary,
            "ELO adjusts after every clean scenario (10s+ minimum). Flagged runs receive 0 ELO and are excluded from Online Rank.");
        ImGui.Spacing();

        int cols = availW >= 1110f ? 7 : 6;
        int rows = (RankCalculator.Ladder.Count + cols - 1) / cols;
        const float tileH = 52f;
        float ladderBoxH = rows * tileH + Math.Max(0, rows - 1) * 8f + 28f;

        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("rk_ladder_box", new Vector2(availW, ladderBoxH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            float tileW = MathF.Max(120f, (availW - 36f - (cols - 1) * 8f) / cols);
            for (int i = 0; i < RankCalculator.Ladder.Count; i++)
            {
                var tierDef = RankCalculator.Ladder[i];
                if (i % cols != 0) ImGui.SameLine(0, 8f);
                bool isCurrent = rankInfo.Tier == tierDef.Tier;
                bool hovered = ImGui.IsMouseHoveringRect(ImGui.GetCursorScreenPos(), ImGui.GetCursorScreenPos() + new Vector2(tileW, tileH));
                float wHover = ThemePalette.SmoothWeight($"rk_tile_{tierDef.Tier}", hovered || isCurrent, 1f / 60f, 14f);

                var tileBg = isCurrent
                    ? ThemePalette.BgElevated
                    : ThemePalette.LerpColor(ThemePalette.BgNested, ThemePalette.BgElevated, wHover * 0.65f);
                var tileBorder = isCurrent
                    ? tierDef.AccentColor
                    : ThemePalette.LerpColor(ThemePalette.Border, tierDef.PrimaryColor, wHover * 0.65f);

                ImGui.PushStyleColor(ImGuiCol.ChildBg, tileBg);
                ImGui.PushStyleColor(ImGuiCol.Border, tileBorder);
                if (ImGui.BeginChild($"rk_tile_{tierDef.Tier}", new Vector2(tileW, tileH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
                {
                    var tp0 = ImGui.GetWindowPos();
                    var tdl = ImGui.GetWindowDrawList();
                    if (isCurrent)
                        ThemePalette.DrawTopAccentStripe(tdl, tp0, tileW, tierDef.AccentColor, 2f);

                    ThemePalette.DrawRankBadge(
                        tdl,
                        new Vector2(tp0.X + 22f, tp0.Y + tileH * 0.5f),
                        15f,
                        tierDef.Tier,
                        tierDef.PrimaryColor,
                        tierDef.AccentColor,
                        drawBackdropFrame: false);

                    ImGui.SetCursorPos(new Vector2(42f, 8f));
                    ImGui.TextColored(isCurrent ? ThemePalette.TextPrimary : tierDef.AccentColor, tierDef.Name);
                    ImGui.SetCursorPos(new Vector2(42f, 26f));
                    ImGui.PushFont(imgui.MonoFont);
                    string eloLbl = tierDef.Tier switch
                    {
                        RankTier.NoRank => "0 drills",
                        RankTier.Archnemesis => "Top 100 - #1",
                        _ => $"{tierDef.MinElo}+ ELO"
                    };
                    ImGui.TextColored(ThemePalette.TextMuted, eloLbl);
                    ImGui.PopFont();
                }
                ImGui.EndChild();
                ImGui.PopStyleColor(2);
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.Spacing();

        // 4. Bottom Switcher: Recent Ranked Matches OR Online Archnemesis Top 100 (#100 - #1)
        float tableH = MathF.Max(190f, ImGui.GetContentRegionAvail().Y);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("rk_history", new Vector2(availW, tableH), ImGuiChildFlags.Border))
        {
            if (_bottomTabIdx == 0
                    ? ThemePalette.PrimaryButton("Recent Ranked ELO Matches", accentPreset, new Vector2(224f, 30f))
                    : ThemePalette.SecondaryButton("Recent Ranked ELO Matches", new Vector2(224f, 30f)))
                _bottomTabIdx = 0;

            ImGui.SameLine(0, 8f);
            if (_bottomTabIdx == 1
                    ? ThemePalette.PrimaryButton("Online Archnemesis (Top 100 - #1)", accentPreset, new Vector2(268f, 30f))
                    : ThemePalette.SecondaryButton("Online Archnemesis (Top 100 - #1)", new Vector2(268f, 30f)))
            {
                _bottomTabIdx = 1;
                onRefreshOnline?.Invoke();
            }

            ImGui.Spacing();

            if (_bottomTabIdx == 1)
            {
                RenderOnlineArchnemesisTable(imgui, availW, tableH, softAccent, onlineSnap, archUnlocked);
            }
            else
            {
                RenderRecentMatchesTable(imgui, availW, tableH, softAccent, sessions);
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }

    private static void RenderOnlineArchnemesisTable(
        ImGuiController imgui,
        float availW,
        float tableH,
        Vector4 softAccent,
        OnlineLeaderboardSnapshot? onlineSnap,
        bool archUnlocked)
    {
        var entries = onlineSnap?.Entries ?? [];
        if (entries.Count == 0)
        {
            ImGui.TextColored(archUnlocked ? ThemePalette.Amber : ThemePalette.TextSecondary,
                archUnlocked
                    ? "No verified Archnemesis standings published yet — click 'Claim / Submit Top 100' above to register your spot."
                    : "The Online Rank ladder exclusively displays verified Archnemesis players (2,500+ ELO, Top 100 - #1). Reach 2,500 ELO with clean telemetry to qualify.");
            return;
        }

        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.ScrollY;
        if (ImGui.BeginTable("rk_online_table", 7, flags, new Vector2(availW - 34f, tableH - 64f)))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Standing", ImGuiTableColumnFlags.WidthFixed, 86f);
            ImGui.TableSetupColumn("Player", ImGuiTableColumnFlags.WidthStretch, 1.35f);
            ImGui.TableSetupColumn("ELO", ImGuiTableColumnFlags.WidthStretch, 0.8f);
            ImGui.TableSetupColumn("Peak ELO", ImGuiTableColumnFlags.WidthStretch, 0.8f);
            ImGui.TableSetupColumn("Avg Acc", ImGuiTableColumnFlags.WidthStretch, 0.75f);
            ImGui.TableSetupColumn("Matches", ImGuiTableColumnFlags.WidthStretch, 0.7f);
            ImGui.TableSetupColumn("Anti-Cheat", ImGuiTableColumnFlags.WidthStretch, 0.9f);
            ImGui.TableHeadersRow();

            foreach (var entry in entries)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.PushFont(imgui.MonoFont);
                Vector4 standCol = entry.Standing == 1 ? ThemePalette.Amber : (entry.Standing <= 10 ? ThemePalette.Sky : softAccent);
                ImGui.TextColored(standCol, $"#{entry.Standing}");
                ImGui.PopFont();

                ImGui.TableNextColumn();
                ImGui.TextColored(entry.IsLocalPlayer ? ThemePalette.Emerald : ThemePalette.TextPrimary,
                    entry.IsLocalPlayer ? $"{entry.PlayerHandle} (You)" : entry.PlayerHandle);

                ImGui.TableNextColumn();
                ImGui.PushFont(imgui.MonoFont);
                ImGui.TextColored(ThemePalette.Amber, $"{entry.Elo:N0}");
                ImGui.PopFont();

                ImGui.TableNextColumn();
                ImGui.PushFont(imgui.MonoFont);
                ImGui.TextUnformatted($"{entry.PeakElo:N0}");
                ImGui.PopFont();

                ImGui.TableNextColumn();
                ImGui.PushFont(imgui.MonoFont);
                ImGui.TextUnformatted($"{entry.AvgAccuracy:F1}%");
                ImGui.PopFont();

                ImGui.TableNextColumn();
                ImGui.PushFont(imgui.MonoFont);
                ImGui.TextUnformatted($"{entry.MatchesPlayed:N0}");
                ImGui.PopFont();

                ImGui.TableNextColumn();
                ImGui.TextColored(ThemePalette.Emerald, entry.AntiCheatBadge);
            }

            ImGui.EndTable();
        }
    }

    private static void RenderRecentMatchesTable(
        ImGuiController imgui,
        float availW,
        float tableH,
        Vector4 softAccent,
        IReadOnlyList<TrainingSessionRecord> sessions)
    {
        var recent = sessions.Take(30).ToList();
        if (recent.Count == 0)
        {
            ImGui.TextColored(ThemePalette.TextSecondary,
                "No ranked matches recorded yet. Launch any scenario to establish your initial placement.");
            return;
        }

        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.ScrollY;
        if (ImGui.BeginTable("rk_table", 8, flags, new Vector2(availW - 34f, tableH - 64f)))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Scenario", ImGuiTableColumnFlags.WidthStretch, 1.35f);
            ImGui.TableSetupColumn("Score", ImGuiTableColumnFlags.WidthStretch, 0.75f);
            ImGui.TableSetupColumn("Accuracy", ImGuiTableColumnFlags.WidthStretch, 0.75f);
            ImGui.TableSetupColumn("ELO Change", ImGuiTableColumnFlags.WidthStretch, 0.8f);
            ImGui.TableSetupColumn("Updated ELO", ImGuiTableColumnFlags.WidthStretch, 0.8f);
            ImGui.TableSetupColumn("Rank", ImGuiTableColumnFlags.WidthStretch, 1.05f);
            ImGui.TableSetupColumn("Anti-Cheat", ImGuiTableColumnFlags.WidthStretch, 0.8f);
            ImGui.TableSetupColumn("Date", ImGuiTableColumnFlags.WidthStretch, 0.85f);
            ImGui.TableHeadersRow();

            foreach (var row in recent)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(row.ScenarioName);

                ImGui.TableNextColumn();
                ImGui.PushFont(imgui.MonoFont);
                ImGui.TextColored(softAccent, $"{row.Score:N0}");
                ImGui.PopFont();

                ImGui.TableNextColumn();
                ImGui.PushFont(imgui.MonoFont);
                ImGui.TextUnformatted($"{row.AccuracyPercent:F1}%");
                ImGui.PopFont();

                ImGui.TableNextColumn();
                ImGui.PushFont(imgui.MonoFont);
                string deltaStr = row.EloDelta > 0 ? $"+{row.EloDelta}" : row.EloDelta.ToString(CultureInfo.InvariantCulture);
                Vector4 deltaCol = row.EloDelta > 0
                    ? ThemePalette.Emerald
                    : (row.EloDelta < 0 ? ThemePalette.Rose : ThemePalette.TextMuted);
                ImGui.TextColored(deltaCol, row.EloAfter == 0 && row.EloDelta == 0 ? "—" : deltaStr);
                ImGui.PopFont();

                ImGui.TableNextColumn();
                ImGui.PushFont(imgui.MonoFont);
                ImGui.TextUnformatted(row.EloAfter > 0 ? $"{row.EloAfter:N0}" : "—");
                ImGui.PopFont();

                ImGui.TableNextColumn();
                ImGui.TextUnformatted(string.IsNullOrWhiteSpace(row.RankLabel) ? "No Rank" : row.RankLabel);

                ImGui.TableNextColumn();
                string acStatus = string.IsNullOrWhiteSpace(row.AntiCheatStatus) ? "Verified" : row.AntiCheatStatus;
                Vector4 stCol = acStatus == "Verified" ? ThemePalette.Emerald : (acStatus == "Flagged" ? ThemePalette.Rose : ThemePalette.Amber);
                ImGui.TextColored(stCol, acStatus);

                ImGui.TableNextColumn();
                string date = DateTime.TryParse(row.CreatedAtUtc, out var dt) ? dt.ToLocalTime().ToString("yyyy-MM-dd") : row.CreatedAtUtc;
                ImGui.PushFont(imgui.MonoFont);
                ImGui.TextColored(ThemePalette.TextMuted, date);
                ImGui.PopFont();
            }

            ImGui.EndTable();
        }
    }
}
