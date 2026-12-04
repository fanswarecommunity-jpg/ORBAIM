using System.Numerics;
using ImGuiNET;
using ORBAIM.Core;
using ORBAIM.Graphics;
using ORBAIM.Scenarios;

namespace ORBAIM.UI.Views;

public sealed class LeaderboardsView
{
    private int _filterIdx;

    public void Render(
        ImGuiController imgui,
        string accentPreset,
        RankedProfile rankedProfile,
        IReadOnlyList<TrainingSessionRecord> topRuns,
        IReadOnlyList<ScenarioBestSummary> scenarioBests)
    {
        var softAccent = ThemePalette.AccentSoft(accentPreset);
        float availW = ImGui.GetContentRegionAvail().X;
        var rankInfo = RankCalculator.ResolveRank(rankedProfile.Elo, rankedProfile.MatchesPlayed);

        var filterLabels = new string[ScenarioPresets.All.Count + 1];
        filterLabels[0] = "All Scenarios";
        for (int i = 0; i < ScenarioPresets.All.Count; i++)
            filterLabels[i + 1] = ScenarioPresets.All[i].Name;

        if (_filterIdx >= filterLabels.Length) _filterIdx = 0;

        ImGui.BeginGroup();
        ImGui.PushFont(imgui.HeadingFont);
        ImGui.TextUnformatted("Local Leaderboards & Ranked Records");
        ImGui.PopFont();
        ImGui.TextColored(ThemePalette.TextSecondary,
            $"Current Rank: {rankInfo.DisplayName} ({rankedProfile.Elo:N0} ELO) · Offline SQLite personal best rankings.");
        ImGui.EndGroup();

        ImGui.SameLine(MathF.Max(420f, availW - 235f));
        ImGui.SetNextItemWidth(220f);
        ImGui.Combo("##lb_filter", ref _filterIdx, filterLabels, filterLabels.Length);
        ImGui.Spacing();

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
                if (ImGui.BeginTable("lb_table", 9, flags, new Vector2(availW - 34f, tableCardH - 64f)))
                {
                    ImGui.TableSetupScrollFreeze(0, 1);
                    ImGui.TableSetupColumn("Pos", ImGuiTableColumnFlags.WidthFixed, 54f);
                    ImGui.TableSetupColumn("Scenario", ImGuiTableColumnFlags.WidthStretch, 1.4f);
                    ImGui.TableSetupColumn("Difficulty", ImGuiTableColumnFlags.WidthStretch, 0.8f);
                    ImGui.TableSetupColumn("Score", ImGuiTableColumnFlags.WidthStretch, 0.85f);
                    ImGui.TableSetupColumn("Accuracy", ImGuiTableColumnFlags.WidthStretch, 0.8f);
                    ImGui.TableSetupColumn("Reaction", ImGuiTableColumnFlags.WidthStretch, 0.8f);
                    ImGui.TableSetupColumn("HPM", ImGuiTableColumnFlags.WidthStretch, 0.7f);
                    ImGui.TableSetupColumn("Rank", ImGuiTableColumnFlags.WidthStretch, 1.1f);
                    ImGui.TableSetupColumn("Recorded", ImGuiTableColumnFlags.WidthStretch, 0.9f);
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
