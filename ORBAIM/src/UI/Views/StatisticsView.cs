using System.Globalization;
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

        float headerStartX = ImGui.GetCursorPosX();
        const float comboW = 228f;
        ThemePalette.DrawPageHeader(
            imgui,
            "Statistics & Performance",
            "Persistent SQLite analytics across accuracy, reaction time, hits per minute, and score progression.",
            rightReservedWidth: comboW + 12f);

        ImGui.SameLine(headerStartX + MathF.Max(340f, availW - comboW));
        ImGui.SetNextItemWidth(comboW);
        ImGui.Combo("##stats_filter", ref _filterIdx, filterLabels, filterLabels.Length);
        ImGui.Dummy(new Vector2(0, ThemePalette.SpaceSm));

        string selectedScenarioId = _filterIdx == 0 ? "ALL" : ScenarioPresets.All[_filterIdx - 1].Id;
        var filtered = selectedScenarioId == "ALL"
            ? sessions.ToList()
            : sessions.Where(s => s.ScenarioId == selectedScenarioId || s.ScenarioName == filterLabels[_filterIdx]).ToList();

        if (filtered.Count == 0)
        {
            const float emptyH = 220f;
            ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
            if (ImGui.BeginChild("stats_empty", new Vector2(availW, emptyH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
            {
                var dl = ImGui.GetWindowDrawList();
                ThemePalette.DrawTopAccentStripe(dl, ImGui.GetWindowPos(), availW, softAccent, 2f);

                float blockW = MathF.Min(500f, MathF.Max(240f, availW - 64f));
                ImGui.SetCursorPos(new Vector2((availW - blockW) * 0.5f, 44f));
                ImGui.BeginGroup();
                ImGui.PushFont(imgui.HeadingFont);
                ImGui.TextUnformatted("No training sessions recorded yet");
                ImGui.PopFont();
                ImGui.Dummy(new Vector2(0, 4f));
                ThemePalette.TextWrappedColored(ThemePalette.TextSecondary,
                    "Complete or finish a 3D training drill in Play to record real accuracy, reaction latency, and score history into SQLite.",
                    ImGui.GetCursorPosX() + blockW);
                ImGui.Dummy(new Vector2(0, 12f));
                if (ThemePalette.PrimaryButton("Run First Gridshot Session", accentPreset, new Vector2(230f, 36f)))
                    onLaunchDefault(ScenarioPresets.All[0]);
                ImGui.EndGroup();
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

        // 6 KPI Cards aligned to exact availW
        var accent = ThemePalette.AccentPrimary(accentPreset);
        const float kpiGap = 10f;
        float kpiW = MathF.Floor((availW - kpiGap * 5f) / 6f);
        float kpiLastW = availW - (kpiW + kpiGap) * 5f;
        const float kpiH = 108f;

        ThemePalette.DrawStatCard("st_acc", "Mean Accuracy", string.Format(CultureInfo.InvariantCulture, "{0:F1}%", avgAcc), "Session average", ThemePalette.Emerald, imgui, kpiW, kpiH, ThemePalette.Emerald);
        ImGui.SameLine(0f, kpiGap);
        ThemePalette.DrawStatCard("st_rt", "Avg Reaction", avgReact > 0 ? $"{avgReact} ms" : "—", "Target acquisition", softAccent, imgui, kpiW, kpiH, accent);
        ImGui.SameLine(0f, kpiGap);
        ThemePalette.DrawStatCard("st_hpm", "Hits / Min", string.Format(CultureInfo.InvariantCulture, "{0:F1}", avgHpm), "Pace index", ThemePalette.TextPrimary, imgui, kpiW, kpiH);
        ImGui.SameLine(0f, kpiGap);
        ThemePalette.DrawStatCard("st_dst", "Destroyed", totalDestroyed.ToString("N0", CultureInfo.InvariantCulture), "Total targets", ThemePalette.TextPrimary, imgui, kpiW, kpiH);
        ImGui.SameLine(0f, kpiGap);
        ThemePalette.DrawStatCard("st_best", "Best Score", bestScore.ToString("N0", CultureInfo.InvariantCulture), "Peak run", ThemePalette.Sky, imgui, kpiW, kpiH, ThemePalette.Sky);
        ImGui.SameLine(0f, kpiGap);
        ThemePalette.DrawStatCard("st_time", "Training Time", string.Format(CultureInfo.InvariantCulture, "{0:F1} min", totalMinutes), $"{filtered.Count} runs", ThemePalette.TextPrimary, imgui, kpiLastW, kpiH);

        ImGui.Dummy(new Vector2(0, ThemePalette.SpaceSm));

        // Charts Row (Equal Height & Tightly Scaled Y-Axes)
        var chartRuns = filtered.Take(20).Reverse().ToList();
        int maxScore = Math.Max(100, chartRuns.Max(r => r.Score));
        const float chartGap = 14f;
        float chartW = MathF.Floor((availW - chartGap) * 0.5f);
        float chartRightW = availW - chartGap - chartW;
        const float chartH = 224f;
        const float plotPadTop = 10f;
        const float plotH = 150f;
        const float yAxisW = 46f;

        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("st_score_chart", new Vector2(chartW, chartH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            var dl = ImGui.GetWindowDrawList();
            ThemePalette.DrawTopAccentStripe(dl, ImGui.GetWindowPos(), chartW, accent, 2f);
            ImGui.TextUnformatted($"Score Progression (Last {chartRuns.Count} Runs)");
            string peakLabel = string.Format(CultureInfo.InvariantCulture, "Peak {0:N0}", maxScore);
            ImGui.SameLine(16f + MathF.Max(160f, chartW - 32f - ImGui.CalcTextSize(peakLabel).X));
            ThemePalette.TextColored(ThemePalette.TextSecondary, peakLabel);
            ImGui.Separator();

            var origin = ImGui.GetCursorScreenPos();
            float plotX = origin.X + yAxisW;
            float plotW = MathF.Max(120f, chartW - 32f - yAxisW);
            float yTop = origin.Y + plotPadTop;
            float yMid = yTop + (plotH - plotPadTop) * 0.5f;
            float yBot = origin.Y + plotH;

            uint gridCol = ImGui.GetColorU32(ThemePalette.Border);
            uint labelCol = ImGui.GetColorU32(ThemePalette.TextMuted);
            uint barCol = ImGui.GetColorU32(accent);
            uint capCol = ImGui.GetColorU32(softAccent);

            dl.AddLine(new Vector2(plotX, yTop), new Vector2(plotX + plotW, yTop), gridCol, 1f);
            dl.AddLine(new Vector2(plotX, yMid), new Vector2(plotX + plotW, yMid), gridCol, 1f);
            dl.AddLine(new Vector2(plotX, yBot), new Vector2(plotX + plotW, yBot), gridCol, 1f);

            ImGui.PushFont(imgui.MonoFont);
            dl.AddText(new Vector2(origin.X, yTop - 7f), labelCol, maxScore.ToString("N0", CultureInfo.InvariantCulture));
            dl.AddText(new Vector2(origin.X, yMid - 7f), labelCol, (maxScore / 2).ToString("N0", CultureInfo.InvariantCulture));
            dl.AddText(new Vector2(origin.X, yBot - 7f), labelCol, "0");
            ImGui.PopFont();

            int n = chartRuns.Count;
            float slotW = plotW / Math.Max(1, n);
            float barW = MathF.Min(36f, MathF.Max(6f, slotW - 6f));
            for (int i = 0; i < n; i++)
            {
                float ratio = Math.Clamp(chartRuns[i].Score / (float)maxScore, 0.04f, 1f);
                float h = ratio * (plotH - plotPadTop);
                float x0 = plotX + i * slotW + (slotW - barW) * 0.5f;
                float y0 = yBot - h;
                dl.AddRectFilled(new Vector2(x0, y0), new Vector2(x0 + barW, yBot), barCol, 3f);
                dl.AddRectFilled(new Vector2(x0, y0), new Vector2(x0 + barW, MathF.Min(yBot, y0 + 3f)), capCol, 2f);
            }
            ImGui.Dummy(new Vector2(chartW - 32f, plotH + 4f));
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.SameLine(0f, chartGap);

        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("st_acc_chart", new Vector2(chartRightW, chartH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            var dl = ImGui.GetWindowDrawList();
            ThemePalette.DrawTopAccentStripe(dl, ImGui.GetWindowPos(), chartRightW, ThemePalette.Sky, 2f);
            ImGui.TextUnformatted("Accuracy Trend (%)");
            const string targetText = "Target 100%";
            ImGui.SameLine(16f + MathF.Max(160f, chartRightW - 32f - ImGui.CalcTextSize(targetText).X));
            ThemePalette.TextColored(ThemePalette.TextSecondary, targetText);
            ImGui.Separator();

            // Tight Y-axis scaling so accuracy points fill the plot height meaningfully
            double minRawAcc = chartRuns.Min(r => r.AccuracyPercent);
            double maxRawAcc = chartRuns.Max(r => r.AccuracyPercent);
            float accMax = maxRawAcc > 95.0 ? 100f : MathF.Min(100f, MathF.Ceiling((float)(maxRawAcc + 3.0) / 5f) * 5f);
            float accMin = MathF.Max(0f, MathF.Floor((float)(minRawAcc - 5.0) / 5f) * 5f);
            if (accMax - accMin < 15f)
                accMin = MathF.Max(0f, accMax - 15f);
            float accSpan = MathF.Max(15f, accMax - accMin);

            var origin = ImGui.GetCursorScreenPos();
            float plotX = origin.X + yAxisW;
            float plotW = MathF.Max(120f, chartRightW - 32f - yAxisW);
            float yTop = origin.Y + plotPadTop;
            float yMid = yTop + (plotH - plotPadTop) * 0.5f;
            float yBot = origin.Y + plotH;

            uint gridCol = ImGui.GetColorU32(ThemePalette.Border);
            uint labelCol = ImGui.GetColorU32(ThemePalette.TextMuted);
            uint lineCol = ImGui.GetColorU32(ThemePalette.Sky);
            uint fillCol = ImGui.GetColorU32(new Vector4(ThemePalette.Sky.X, ThemePalette.Sky.Y, ThemePalette.Sky.Z, 0.14f));
            uint dotCol = ImGui.GetColorU32(ThemePalette.TextPrimary);

            dl.AddLine(new Vector2(plotX, yTop), new Vector2(plotX + plotW, yTop), gridCol, 1f);
            dl.AddLine(new Vector2(plotX, yMid), new Vector2(plotX + plotW, yMid), gridCol, 1f);
            dl.AddLine(new Vector2(plotX, yBot), new Vector2(plotX + plotW, yBot), gridCol, 1f);

            ImGui.PushFont(imgui.MonoFont);
            dl.AddText(new Vector2(origin.X, yTop - 7f), labelCol, string.Format(CultureInfo.InvariantCulture, "{0:F0}%", accMax));
            dl.AddText(new Vector2(origin.X, yMid - 7f), labelCol, string.Format(CultureInfo.InvariantCulture, "{0:F0}%", (accMin + accMax) * 0.5f));
            dl.AddText(new Vector2(origin.X, yBot - 7f), labelCol, string.Format(CultureInfo.InvariantCulture, "{0:F0}%", accMin));
            ImGui.PopFont();

            int n = chartRuns.Count;
            var pts = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                float x = n == 1 ? plotX + plotW * 0.5f : plotX + 10f + (i / (float)(n - 1)) * (plotW - 20f);
                float norm = Math.Clamp(((float)chartRuns[i].AccuracyPercent - accMin) / accSpan, 0f, 1f);
                float y = yBot - norm * (plotH - plotPadTop);
                pts[i] = new Vector2(x, y);
            }

            for (int i = 1; i < n; i++)
            {
                dl.AddQuadFilled(
                    pts[i - 1],
                    pts[i],
                    new Vector2(pts[i].X, yBot),
                    new Vector2(pts[i - 1].X, yBot),
                    fillCol);
                dl.AddLine(pts[i - 1], pts[i], lineCol, 2.5f);
            }
            for (int i = 0; i < n; i++)
                dl.AddCircleFilled(pts[i], 4f, dotCol);

            ImGui.Dummy(new Vector2(chartRightW - 32f, plotH + 4f));
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.Dummy(new Vector2(0, ThemePalette.SpaceSm));

        // Session History Table (Fixed Header + Consistent Right-Aligned Numeric Columns)
        float tableCardH = MathF.Max(260f, ImGui.GetContentRegionAvail().Y);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("st_history", new Vector2(availW, tableCardH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            ImGui.PushFont(imgui.HeadingFont);
            ImGui.TextUnformatted("Session History");
            ImGui.PopFont();
            string meta = $"{filtered.Count} sessions · Total Misses: {totalMisses}";
            ImGui.SameLine(16f + MathF.Max(240f, availW - 32f - ImGui.CalcTextSize(meta).X));
            ThemePalette.TextColored(ThemePalette.TextSecondary, meta);
            ImGui.Dummy(new Vector2(0, 4f));

            const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.ScrollY;
            float tableInnerH = MathF.Max(140f, ImGui.GetContentRegionAvail().Y);
            if (ImGui.BeginTable("st_table", 8, flags, new Vector2(availW - 32f, tableInnerH)))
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

                static void RenderRightCell(string text, Vector4? color = null)
                {
                    float cellAvailW = ImGui.GetContentRegionAvail().X;
                    float textW = ImGui.CalcTextSize(text).X;
                    if (cellAvailW > textW)
                        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + cellAvailW - textW);
                    if (color.HasValue)
                        ThemePalette.TextColored(color.Value, text);
                    else
                        ImGui.TextUnformatted(text);
                }

                foreach (var row in filtered)
                {
                    ImGui.TableNextRow();

                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(row.ScenarioName);

                    ImGui.TableNextColumn();
                    ThemePalette.TextColored(ThemePalette.TextSecondary, row.Difficulty);

                    ImGui.TableNextColumn();
                    ImGui.PushFont(imgui.MonoFont);
                    RenderRightCell(row.Score.ToString("N0", CultureInfo.InvariantCulture), softAccent);
                    ImGui.PopFont();

                    ImGui.TableNextColumn();
                    ImGui.PushFont(imgui.MonoFont);
                    RenderRightCell(string.Format(CultureInfo.InvariantCulture, "{0:F1}%", row.AccuracyPercent));
                    ImGui.PopFont();

                    ImGui.TableNextColumn();
                    ImGui.PushFont(imgui.MonoFont);
                    RenderRightCell(row.AvgReactionMs > 0 ? string.Format(CultureInfo.InvariantCulture, "{0:F0} ms", Math.Round(row.AvgReactionMs)) : "—");
                    ImGui.PopFont();

                    ImGui.TableNextColumn();
                    ImGui.PushFont(imgui.MonoFont);
                    RenderRightCell(string.Format(CultureInfo.InvariantCulture, "{0:F1}", row.HitsPerMinute));
                    ImGui.PopFont();

                    ImGui.TableNextColumn();
                    ImGui.PushFont(imgui.MonoFont);
                    RenderRightCell(string.Format(CultureInfo.InvariantCulture, "{0} / {1}", row.Hits, row.Misses), ThemePalette.TextSecondary);
                    ImGui.PopFont();

                    ImGui.TableNextColumn();
                    string date = DateTime.TryParse(row.CreatedAtUtc, out var dt) ? dt.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : row.CreatedAtUtc;
                    ImGui.PushFont(imgui.MonoFont);
                    ThemePalette.TextColored(ThemePalette.TextMuted, date);
                    ImGui.PopFont();
                }

                ImGui.EndTable();
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }
}
