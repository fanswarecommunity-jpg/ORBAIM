using System.Numerics;
using ImGuiNET;
using ORBAIM.Core;
using ORBAIM.Graphics;
using ORBAIM.Platform;
using ORBAIM.Scenarios;
using ORBAIM.Security;

namespace ORBAIM.UI.Views;

public sealed class LeaderboardsView
{
    private int _filterIdx;
    private int _tabIdx;

    public void Render(
        ImGuiController imgui,
        string accentPreset,
        RankedProfile rankedProfile,
        IReadOnlyList<TrainingSessionRecord> topRuns,
        IReadOnlyList<ScenarioBestSummary> scenarioBests,
        OnlineLeaderboardSnapshot? onlineSnap = null,
        AntiCheatReport? antiCheatReport = null,
        Action? onRefreshOnline = null,
        Action? onSubmitOnline = null)
    {
        var softAccent = ThemePalette.AccentSoft(accentPreset);
        float availW = ImGui.GetContentRegionAvail().X;
        var rankInfo = RankCalculator.ResolveRank(rankedProfile.Elo, rankedProfile.MatchesPlayed);
        var ac = antiCheatReport ?? AntiCheatMonitor.CreateCleanBaseline();
        bool archEligible = rankInfo.Tier == RankTier.Archnemesis && ac.IsOnlineEligible;

        var filterLabels = new string[ScenarioPresets.All.Count + 1];
        filterLabels[0] = "All Scenarios";
        for (int i = 0; i < ScenarioPresets.All.Count; i++)
            filterLabels[i + 1] = ScenarioPresets.All[i].Name;

        if (_filterIdx >= filterLabels.Length) _filterIdx = 0;

        ImGui.BeginGroup();
        ImGui.PushFont(imgui.HeadingFont);
        ImGui.TextUnformatted("Leaderboards & Online Archnemesis Top 100");
        ImGui.PopFont();
        ImGui.TextColored(ThemePalette.TextSecondary,
            $"Current Rank: {rankInfo.DisplayName} ({rankedProfile.Elo:N0} ELO)  ·  Online Rank is exclusively for verified Archnemesis (#100 - #1).");
        ImGui.EndGroup();

        if (_tabIdx == 0)
        {
            ImGui.SameLine(MathF.Max(420f, availW - 235f));
            ImGui.SetNextItemWidth(220f);
            ImGui.Combo("##lb_filter", ref _filterIdx, filterLabels, filterLabels.Length);
        }
        ImGui.Spacing();

        if (_tabIdx == 0
                ? ThemePalette.PrimaryButton("Local Recorded Runs", accentPreset, new Vector2(188f, 30f))
                : ThemePalette.SecondaryButton("Local Recorded Runs", new Vector2(188f, 30f)))
        {
            _tabIdx = 0;
        }
        ImGui.SameLine(0, 8f);
        if (_tabIdx == 1
                ? ThemePalette.PrimaryButton("Online Archnemesis (Top 100 - #1)", accentPreset, new Vector2(268f, 30f))
                : ThemePalette.SecondaryButton("Online Archnemesis (Top 100 - #1)", new Vector2(268f, 30f)))
        {
            _tabIdx = 1;
            onRefreshOnline?.Invoke();
        }
        ImGui.Spacing();

        if (_tabIdx == 1)
        {
            float cardH = MathF.Max(320f, ImGui.GetContentRegionAvail().Y);
            ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
            if (ImGui.BeginChild("lb_online_card", new Vector2(availW, cardH), ImGuiChildFlags.Border))
            {
                ThemePalette.DrawTopAccentStripe(ImGui.GetWindowDrawList(), ImGui.GetWindowPos(), availW, archEligible ? ThemePalette.Amber : ThemePalette.Border, 2f);
                ImGui.TextColored(archEligible ? ThemePalette.Amber : ThemePalette.TextMuted,
                    archEligible
                        ? $"ARCHEMESIS ONLINE STANDING: #{onlineSnap?.LocalOnlineStanding ?? rankInfo.ArchnemesisStanding ?? 100}"
                        : "ARCHEMESIS EXCLUSIVE ONLINE LADDER (2,500+ ELO & ANTI-CHEAT VERIFIED REQUIRED)");

                ImGui.TextColored(ThemePalette.TextSecondary,
                    onlineSnap?.StatusMessage ?? "Sync to load verified Archnemesis Top 100 - #1 standings.");
                ImGui.Spacing();

                if (ThemePalette.SecondaryButton("Refresh Board", new Vector2(142f, 30f)))
                    onRefreshOnline?.Invoke();
                if (archEligible)
                {
                    ImGui.SameLine(0, 8f);
                    if (ThemePalette.PrimaryButton("Submit / Claim Top 100 Spot", accentPreset, new Vector2(228f, 30f)))
                        onSubmitOnline?.Invoke();
                }
                ImGui.Spacing();

                var entries = onlineSnap?.Entries ?? [];
                if (entries.Count == 0)
                {
                    ImGui.TextColored(ThemePalette.TextSecondary,
                        archEligible
                            ? "No verified entries in remote snapshot yet. Click 'Submit / Claim Top 100 Spot' to publish your verified Archnemesis score."
                            : "Lower tiers (No Rank through Nemesis) compete locally. Reach Archnemesis (2,500+ ELO) with clean telemetry to enter Top 100 - #1.");
                }
                else
                {
                    const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.ScrollY;
                    if (ImGui.BeginTable("lb_online_table", 7, flags, new Vector2(availW - 34f, cardH - 134f)))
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

                        foreach (var e in entries)
                        {
                            ImGui.TableNextRow();
                            ImGui.TableNextColumn();
                            ImGui.PushFont(imgui.MonoFont);
                            ImGui.TextColored(e.Standing == 1 ? ThemePalette.Amber : softAccent, $"#{e.Standing}");
                            ImGui.PopFont();

                            ImGui.TableNextColumn();
                            ImGui.TextColored(e.IsLocalPlayer ? ThemePalette.Emerald : ThemePalette.TextPrimary,
                                e.IsLocalPlayer ? $"{e.PlayerHandle} (You)" : e.PlayerHandle);

                            ImGui.TableNextColumn();
                            ImGui.PushFont(imgui.MonoFont);
                            ImGui.TextColored(ThemePalette.Amber, $"{e.Elo:N0}");
                            ImGui.PopFont();

                            ImGui.TableNextColumn();
                            ImGui.PushFont(imgui.MonoFont);
                            ImGui.TextUnformatted($"{e.PeakElo:N0}");
                            ImGui.PopFont();

                            ImGui.TableNextColumn();
                            ImGui.PushFont(imgui.MonoFont);
                            ImGui.TextUnformatted($"{e.AvgAccuracy:F1}%");
                            ImGui.PopFont();

                            ImGui.TableNextColumn();
                            ImGui.PushFont(imgui.MonoFont);
                            ImGui.TextUnformatted($"{e.MatchesPlayed:N0}");
                            ImGui.PopFont();

                            ImGui.TableNextColumn();
                            ImGui.TextColored(ThemePalette.Emerald, e.AntiCheatBadge);
                        }
                        ImGui.EndTable();
                    }
                }
            }
            ImGui.EndChild();
            ImGui.PopStyleColor();
            return;
        }

        if (scenarioBests.Count > 0)
        {
            var accent = ThemePalette.AccentPrimary(accentPreset);
            float pbCardW = (availW - 36f) * 0.25f;
            for (int i = 0; i < scenarioBests.Count; i++)
            {
                var pb = scenarioBests[i];
                if (i % 4 != 0) ImGui.SameLine();

                ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
                if (ImGui.BeginChild($"lb_pb_{pb.ScenarioId}_{i}", new Vector2(pbCardW, 112f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
                {
                    ThemePalette.DrawTopAccentStripe(ImGui.GetWindowDrawList(), ImGui.GetWindowPos(), pbCardW, accent, 2f);
                    ImGui.TextColored(ThemePalette.TextSecondary, pb.ScenarioName);
                    ImGui.SameLine(MathF.Max(120f, pbCardW - 42f));
                    ImGui.TextColored(ThemePalette.Amber, "PB");
                    ImGui.PushFont(imgui.DisplayFont);
                    ImGui.TextColored(softAccent, $"{pb.BestScore:N0}");
                    ImGui.PopFont();
                    ImGui.PushFont(imgui.MonoFont);
                    ImGui.TextColored(ThemePalette.TextSecondary, $"Best Acc {pb.BestAccuracy:F1}% · {pb.TotalRuns} runs");
                    ImGui.PopFont();
                }
                ImGui.EndChild();
                ImGui.PopStyleColor();
            }
            ImGui.Spacing();
        }

        string selectedScenarioId = _filterIdx == 0 ? "ALL" : ScenarioPresets.All[_filterIdx - 1].Id;
        var filteredRuns = selectedScenarioId == "ALL"
            ? topRuns.ToList()
            : topRuns.Where(r => r.ScenarioId == selectedScenarioId || r.ScenarioName == filterLabels[_filterIdx]).ToList();

        float tableCardH = MathF.Max(260f, ImGui.GetContentRegionAvail().Y);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("lb_runs_card", new Vector2(availW, tableCardH), ImGuiChildFlags.Border))
        {
            ImGui.TextUnformatted("Top Recorded Runs");
            string countText = $"{filteredRuns.Count} entries";
            ImGui.SameLine(MathF.Max(200f, availW - ImGui.CalcTextSize(countText).X - 28f));
            ImGui.TextColored(ThemePalette.TextSecondary, countText);
            ImGui.Spacing();

            if (filteredRuns.Count == 0)
            {
                ImGui.Dummy(new Vector2(0, 24f));
                ImGui.TextColored(ThemePalette.TextSecondary,
                    "No runs logged for this filter yet. Finish a training drill to claim the #1 rank.");
            }
            else
            {
                const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.ScrollY;
                if (ImGui.BeginTable("lb_table", 10, flags, new Vector2(availW - 34f, tableCardH - 64f)))
                {
                    ImGui.TableSetupScrollFreeze(0, 1);
                    ImGui.TableSetupColumn("Pos", ImGuiTableColumnFlags.WidthFixed, 54f);
                    ImGui.TableSetupColumn("Scenario", ImGuiTableColumnFlags.WidthStretch, 1.35f);
                    ImGui.TableSetupColumn("Difficulty", ImGuiTableColumnFlags.WidthStretch, 0.75f);
                    ImGui.TableSetupColumn("Score", ImGuiTableColumnFlags.WidthStretch, 0.8f);
                    ImGui.TableSetupColumn("Accuracy", ImGuiTableColumnFlags.WidthStretch, 0.75f);
                    ImGui.TableSetupColumn("Reaction", ImGuiTableColumnFlags.WidthStretch, 0.75f);
                    ImGui.TableSetupColumn("HPM", ImGuiTableColumnFlags.WidthStretch, 0.65f);
                    ImGui.TableSetupColumn("Rank", ImGuiTableColumnFlags.WidthStretch, 1.05f);
                    ImGui.TableSetupColumn("Anti-Cheat", ImGuiTableColumnFlags.WidthStretch, 0.8f);
                    ImGui.TableSetupColumn("Recorded", ImGuiTableColumnFlags.WidthStretch, 0.85f);
                    ImGui.TableHeadersRow();

                    for (int i = 0; i < filteredRuns.Count; i++)
                    {
                        var run = filteredRuns[i];
                        ImGui.TableNextRow();

                        ImGui.TableNextColumn();
                        ImGui.PushFont(imgui.MonoFont);
                        Vector4 rankCol = i switch
                        {
                            0 => ThemePalette.Amber,
                            1 => ThemePalette.Sky,
                            2 => new Vector4(0.86f, 0.56f, 0.36f, 1f),
                            _ => ThemePalette.TextPrimary
                        };
                        ImGui.TextColored(rankCol, $"#{i + 1}");
                        ImGui.PopFont();

                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted(run.ScenarioName);

                        ImGui.TableNextColumn();
                        ImGui.TextColored(ThemePalette.TextSecondary, run.Difficulty);

                        ImGui.TableNextColumn();
                        ImGui.PushFont(imgui.MonoFont);
                        ImGui.TextColored(softAccent, $"{run.Score:N0}");
                        ImGui.PopFont();

                        ImGui.TableNextColumn();
                        ImGui.PushFont(imgui.MonoFont);
                        ImGui.TextUnformatted($"{run.AccuracyPercent:F1}%");
                        ImGui.PopFont();

                        ImGui.TableNextColumn();
                        ImGui.PushFont(imgui.MonoFont);
                        ImGui.TextUnformatted(run.AvgReactionMs > 0 ? $"{Math.Round(run.AvgReactionMs)}ms" : "—");
                        ImGui.PopFont();

                        ImGui.TableNextColumn();
                        ImGui.PushFont(imgui.MonoFont);
                        ImGui.TextUnformatted($"{run.HitsPerMinute:F1}");
                        ImGui.PopFont();

                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted(string.IsNullOrWhiteSpace(run.RankLabel) ? "No Rank" : run.RankLabel);

                        ImGui.TableNextColumn();
                        string acBadge = string.IsNullOrWhiteSpace(run.AntiCheatStatus) ? "Verified" : run.AntiCheatStatus;
                        Vector4 acCol = acBadge == "Verified" ? ThemePalette.Emerald : (acBadge == "Flagged" ? ThemePalette.Rose : ThemePalette.Amber);
                        ImGui.TextColored(acCol, acBadge);

                        ImGui.TableNextColumn();
                        string date = DateTime.TryParse(run.CreatedAtUtc, out var dt) ? dt.ToLocalTime().ToString("yyyy-MM-dd") : run.CreatedAtUtc;
                        ImGui.PushFont(imgui.MonoFont);
                        ImGui.TextColored(ThemePalette.TextMuted, date);
                        ImGui.PopFont();
                    }

                    ImGui.EndTable();
                }
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }
}
