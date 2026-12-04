using System.Numerics;
using ImGuiNET;
using ORBAIM.Core;
using ORBAIM.Graphics;
using ORBAIM.Scenarios;

namespace ORBAIM.UI.Views;

public sealed class StatisticsView
{
    private int _filterIdx;

    public void Render(
        ImGuiController imgui,
        string accentPreset,
        IReadOnlyList<TrainingSessionRecord> sessions,
        Action<ScenarioConfig> onLaunchDefault)
    {
        var softAccent = ThemePalette.AccentSoft(accentPreset);
        float availW = ImGui.GetContentRegionAvail().X;

        // Filter Options
        var filterLabels = new string[ScenarioPresets.All.Count + 1];
        filterLabels[0] = "All Scenarios";
        for (int i = 0; i < ScenarioPresets.All.Count; i++)
            filterLabels[i + 1] = ScenarioPresets.All[i].Name;

        if (_filterIdx >= filterLabels.Length) _filterIdx = 0;

        ImGui.BeginGroup();
        ImGui.PushFont(imgui.HeadingFont);
        ImGui.TextUnformatted("Statistics & Performance");
        ImGui.PopFont();
        ImGui.TextColored(ThemePalette.TextSecondary,
            "Persistent SQLite analytics across accuracy, reaction time, hits per minute, and score progression.");
        ImGui.EndGroup();

        ImGui.SameLine(MathF.Max(420f, availW - 235f));
        ImGui.SetNextItemWidth(220f);
        ImGui.Combo("##stats_filter", ref _filterIdx, filterLabels, filterLabels.Length);
        ImGui.Spacing();

        string selectedScenarioId = _filterIdx == 0 ? "ALL" : ScenarioPresets.All[_filterIdx - 1].Id;
        var filtered = selectedScenarioId == "ALL"
            ? sessions.ToList()
            : sessions.Where(s => s.ScenarioId == selectedScenarioId || s.ScenarioName == filterLabels[_filterIdx]).ToList();

        if (filtered.Count == 0)
        {
            ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
            if (ImGui.BeginChild("stats_empty", new Vector2(availW, 195f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
            {
                ImGui.Dummy(new Vector2(0, 18f));
                ImGui.PushFont(imgui.HeadingFont);
                ImGui.TextUnformatted("No training sessions recorded yet");
                ImGui.PopFont();
                ImGui.TextColored(ThemePalette.TextSecondary,
                    "Complete or finish a 3D training drill in Play to record real accuracy, reaction latency, and score history into SQLite.");
                ImGui.Dummy(new Vector2(0, 12f));
                if (ThemePalette.PrimaryButton("Run First Gridshot Session", accentPreset, new Vector2(230f, 36f)))
                    onLaunchDefault(ScenarioPresets.All[0]);
            }
            ImGui.EndChild();
            ImGui.PopStyleColor();
            return;
        }

        // Compute KPI Summary
        double avgAcc = Math.Round(filtered.Average(r => r.AccuracyPercent), 1);
        var reactionRuns = filtered.Where(r => r.AvgReactionMs > 0).ToList();
        int avgReact = reactionRuns.Count > 0 ? (int)Math.Round(reactionRuns.Average(r => r.AvgReactionMs)) : 0;
        double avgHpm = Math.Round(filtered.Average(r => r.HitsPerMinute), 1);
        int totalDestroyed = filtered.Sum(r => r.TargetsDestroyed);
        int totalMisses = filtered.Sum(r => r.Misses);
        int bestScore = filtered.Max(r => r.Score);
        double totalMinutes = Math.Round(filtered.Sum(r => r.DurationSeconds) / 60.0, 1);

        // 6 KPI Cards
        var accent = ThemePalette.AccentPrimary(accentPreset);
        float kpiW = (availW - 50f) / 6f;
        ThemePalette.DrawStatCard("st_acc", "Mean Accuracy", $"{avgAcc:F1}%", "Session average", ThemePalette.Emerald, imgui, kpiW, 104f, ThemePalette.Emerald);
        ImGui.SameLine();
        ThemePalette.DrawStatCard("st_rt", "Avg Reaction", avgReact > 0 ? $"{avgReact}ms" : "—", "Target acquisition", softAccent, imgui, kpiW, 104f, accent);
        ImGui.SameLine();
        ThemePalette.DrawStatCard("st_hpm", "Hits / Min", $"{avgHpm:F1}", "Pace index", ThemePalette.TextPrimary, imgui, kpiW, 104f);
        ImGui.SameLine();
        ThemePalette.DrawStatCard("st_dst", "Destroyed", $"{totalDestroyed:N0}", "Total targets", ThemePalette.TextPrimary, imgui, kpiW, 104f);
        ImGui.SameLine();
        ThemePalette.DrawStatCard("st_best", "Best Score", $"{bestScore:N0}", "Peak run", ThemePalette.Sky, imgui, kpiW, 104f, ThemePalette.Sky);
        ImGui.SameLine();
        ThemePalette.DrawStatCard("st_time", "Training Time", $"{totalMinutes:F1} min", $"{filtered.Count} runs", ThemePalette.TextPrimary, imgui, kpiW, 104f);

        ImGui.Spacing();

        // Charts Row
        var chartRuns = filtered.Take(20).Reverse().ToList();
        int maxScore = Math.Max(100, chartRuns.Max(r => r.Score));
        float chartW = (availW - 14f) * 0.5f;

        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("st_score_chart", new Vector2(chartW, 210f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            ThemePalette.DrawTopAccentStripe(ImGui.GetWindowDrawList(), ImGui.GetWindowPos(), chartW, accent, 2f);
            ImGui.TextUnformatted($"Score Progression (Last {chartRuns.Count} Runs)");
            string peakLabel = $"Peak {maxScore:N0}";
            ImGui.SameLine(MathF.Max(180f, chartW - ImGui.CalcTextSize(peakLabel).X - 24f));
            ImGui.TextColored(ThemePalette.TextSecondary, peakLabel);
            ImGui.Separator();

            var dl = ImGui.GetWindowDrawList();
            var origin = ImGui.GetCursorScreenPos();
            float plotW = chartW - 36f;
            float plotH = 148f;

            uint gridCol = ImGui.GetColorU32(ThemePalette.Border);
            uint barCol = ImGui.GetColorU32(accent);
            uint capCol = ImGui.GetColorU32(softAccent);
            dl.AddLine(new Vector2(origin.X, origin.Y + plotH), new Vector2(origin.X + plotW, origin.Y + plotH), gridCol, 1f);

            int n = chartRuns.Count;
            float slotW = plotW / Math.Max(1, n);
            float barW = MathF.Min(36f, MathF.Max(6f, slotW - 6f));
            for (int i = 0; i < n; i++)
            {
                float ratio = Math.Clamp(chartRuns[i].Score / (float)maxScore, 0.06f, 1f);
                float h = ratio * (plotH - 8f);
                float x0 = origin.X + i * slotW + (slotW - barW) * 0.5f;
                float y0 = origin.Y + plotH - h;
                dl.AddRectFilled(new Vector2(x0, y0), new Vector2(x0 + barW, origin.Y + plotH), barCol, 3f);
                dl.AddRectFilled(new Vector2(x0, y0), new Vector2(x0 + barW, MathF.Min(origin.Y + plotH, y0 + 3f)), capCol, 2f);
            }
            ImGui.Dummy(new Vector2(plotW, plotH + 4f));
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.SameLine();

        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("st_acc_chart", new Vector2(chartW, 210f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            ThemePalette.DrawTopAccentStripe(ImGui.GetWindowDrawList(), ImGui.GetWindowPos(), chartW, ThemePalette.Sky, 2f);
            ImGui.TextUnformatted("Accuracy Trend (%)");
            const string targetText = "Target 100%";
            ImGui.SameLine(MathF.Max(180f, chartW - ImGui.CalcTextSize(targetText).X - 24f));
            ImGui.TextColored(ThemePalette.TextSecondary, targetText);
            ImGui.Separator();

            var dl = ImGui.GetWindowDrawList();
            var origin = ImGui.GetCursorScreenPos();
            float plotW = chartW - 36f;
            float plotH = 148f;

            uint gridCol = ImGui.GetColorU32(ThemePalette.Border);
            uint lineCol = ImGui.GetColorU32(ThemePalette.Sky);
            uint dotCol = ImGui.GetColorU32(ThemePalette.TextPrimary);

            dl.AddLine(new Vector2(origin.X, origin.Y + 12f), new Vector2(origin.X + plotW, origin.Y + 12f), gridCol, 1f);
            dl.AddLine(new Vector2(origin.X, origin.Y + plotH * 0.5f), new Vector2(origin.X + plotW, origin.Y + plotH * 0.5f), gridCol, 1f);
            dl.AddLine(new Vector2(origin.X, origin.Y + plotH), new Vector2(origin.X + plotW, origin.Y + plotH), gridCol, 1f);

            int n = chartRuns.Count;
            var pts = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                float x = n == 1 ? origin.X + plotW * 0.5f : origin.X + 8f + (i / (float)(n - 1)) * (plotW - 16f);
                float pct = (float)Math.Clamp(chartRuns[i].AccuracyPercent, 0.0, 100.0) / 100f;
                float y = origin.Y + plotH - pct * (plotH - 12f);
                pts[i] = new Vector2(x, y);
            }

            for (int i = 1; i < n; i++)
                dl.AddLine(pts[i - 1], pts[i], lineCol, 2.5f);
            for (int i = 0; i < n; i++)
                dl.AddCircleFilled(pts[i], 4f, dotCol);

            ImGui.Dummy(new Vector2(plotW, plotH + 4f));
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.Spacing();

        // Session History Table
        float tableCardH = MathF.Max(220f, ImGui.GetContentRegionAvail().Y);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("st_history", new Vector2(availW, tableCardH), ImGuiChildFlags.Border))
        {
            ImGui.TextUnformatted("Session History");
            string meta = $"{filtered.Count} sessions · Total Misses: {totalMisses}";
            ImGui.SameLine(MathF.Max(240f, availW - ImGui.CalcTextSize(meta).X - 28f));
            ImGui.TextColored(ThemePalette.TextSecondary, meta);
            ImGui.Spacing();

            const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.ScrollY;
            if (ImGui.BeginTable("st_table", 8, flags, new Vector2(availW - 34f, tableCardH - 64f)))
            {
                ImGui.TableSetupScrollFreeze(0, 1);
                ImGui.TableSetupColumn("Scenario", ImGuiTableColumnFlags.WidthStretch, 1.5f);
                ImGui.TableSetupColumn("Difficulty", ImGuiTableColumnFlags.WidthStretch, 0.9f);
                ImGui.TableSetupColumn("Score", ImGuiTableColumnFlags.WidthStretch, 0.9f);
                ImGui.TableSetupColumn("Accuracy", ImGuiTableColumnFlags.WidthStretch, 0.9f);
                ImGui.TableSetupColumn("Reaction", ImGuiTableColumnFlags.WidthStretch, 0.9f);
                ImGui.TableSetupColumn("HPM", ImGuiTableColumnFlags.WidthStretch, 0.8f);
                ImGui.TableSetupColumn("Hits / Misses", ImGuiTableColumnFlags.WidthStretch, 1.0f);
                ImGui.TableSetupColumn("Date", ImGuiTableColumnFlags.WidthStretch, 1.0f);
                ImGui.TableHeadersRow();

                foreach (var row in filtered)
                {
                    ImGui.TableNextRow();

                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(row.ScenarioName);

                    ImGui.TableNextColumn();
                    ImGui.TextColored(ThemePalette.TextSecondary, row.Difficulty);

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
                    ImGui.TextUnformatted(row.AvgReactionMs > 0 ? $"{Math.Round(row.AvgReactionMs)}ms" : "—");
                    ImGui.PopFont();

                    ImGui.TableNextColumn();
                    ImGui.PushFont(imgui.MonoFont);
                    ImGui.TextUnformatted($"{row.HitsPerMinute:F1}");
                    ImGui.PopFont();

                    ImGui.TableNextColumn();
                    ImGui.PushFont(imgui.MonoFont);
                    ImGui.TextColored(ThemePalette.TextSecondary, $"{row.Hits} / {row.Misses}");
                    ImGui.PopFont();

                    ImGui.TableNextColumn();
                    string date = DateTime.TryParse(row.CreatedAtUtc, out var dt) ? dt.ToLocalTime().ToString("yyyy-MM-dd") : row.CreatedAtUtc;
                    ImGui.PushFont(imgui.MonoFont);
                    ImGui.TextColored(ThemePalette.TextMuted, date);
                    ImGui.PopFont();
                }

                ImGui.EndTable();
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }
}
