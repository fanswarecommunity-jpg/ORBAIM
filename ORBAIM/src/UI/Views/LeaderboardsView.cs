using System.Globalization;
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
    private float _copiedTimer;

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
        if (_copiedTimer > 0f)
            _copiedTimer = MathF.Max(0f, _copiedTimer - 1f / 60f);

        var accent = ThemePalette.AccentPrimary(accentPreset);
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

        float headerStartX = ImGui.GetCursorPosX();
        const float comboW = 228f;
        ThemePalette.DrawPageHeader(
            imgui,
            "Leaderboards & Online Archnemesis Top 100",
            string.Format(
                CultureInfo.InvariantCulture,
                "Current Rank: {0} ({1:N0} ELO) · Online Rank is exclusively for verified Archnemesis (#100 - #1).",
                rankInfo.DisplayName,
                rankedProfile.Elo),
            rightReservedWidth: _tabIdx == 0 ? comboW + 12f : 0f);

        if (_tabIdx == 0)
        {
            ImGui.SameLine(headerStartX + MathF.Max(360f, availW - comboW));
            ImGui.SetNextItemWidth(comboW);
            ImGui.Combo("##lb_filter", ref _filterIdx, filterLabels, filterLabels.Length);
        }
        ImGui.Dummy(new Vector2(0, ThemePalette.SpaceSm));

        if (_tabIdx == 0
                ? ThemePalette.PrimaryButton("Local Recorded Runs", accentPreset, new Vector2(188f, 32f))
                : ThemePalette.SecondaryButton("Local Recorded Runs", new Vector2(188f, 32f)))
        {
            _tabIdx = 0;
        }
        ImGui.SameLine(0, 8f);
        if (_tabIdx == 1
                ? ThemePalette.PrimaryButton("Online Archnemesis (Top 100 - #1)", accentPreset, new Vector2(268f, 32f))
                : ThemePalette.SecondaryButton("Online Archnemesis (Top 100 - #1)", new Vector2(268f, 32f)))
        {
            _tabIdx = 1;
            onRefreshOnline?.Invoke();
        }
        ImGui.Dummy(new Vector2(0, ThemePalette.SpaceSm));

        if (_tabIdx == 1)
        {
            float cardH = MathF.Max(340f, ImGui.GetContentRegionAvail().Y);
            ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
            if (ImGui.BeginChild("lb_online_card", new Vector2(availW, cardH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
            {
                ThemePalette.DrawTopAccentStripe(ImGui.GetWindowDrawList(), ImGui.GetWindowPos(), availW, archEligible ? ThemePalette.Amber : ThemePalette.Border, 2f);

                float cardInnerW = availW - 32f;
                ThemePalette.TextWrappedColored(
                    archEligible ? ThemePalette.Amber : ThemePalette.TextMuted,
                    archEligible
                        ? $"ARCHNEMESIS ONLINE STANDING: #{onlineSnap?.LocalOnlineStanding ?? rankInfo.ArchnemesisStanding ?? 100}"
                        : "ARCHNEMESIS EXCLUSIVE ONLINE LADDER (2,500+ ELO & ANTI-CHEAT VERIFIED REQUIRED)",
                    ImGui.GetCursorPosX() + cardInnerW);

                ImGui.Dummy(new Vector2(0, 2f));
                ThemePalette.TextWrappedColored(
                    onlineSnap?.State == OnlineSyncState.Error ? ThemePalette.Rose : ThemePalette.TextSecondary,
                    onlineSnap?.StatusMessage ?? "Sync to load verified Archnemesis Top 100 - #1 standings.",
                    ImGui.GetCursorPosX() + cardInnerW);
                ImGui.Dummy(new Vector2(0, 8f));

                bool fetching = onlineSnap?.State == OnlineSyncState.Fetching;
                if (ThemePalette.SecondaryButton(fetching ? "Syncing..." : "Refresh Board", new Vector2(142f, 32f)) && !fetching)
                    onRefreshOnline?.Invoke();
                if (archEligible)
                {
                    ImGui.SameLine(0, 8f);
                    if (ThemePalette.PrimaryButton("Submit / Claim Top 100 Spot", accentPreset, new Vector2(236f, 32f)))
                        onSubmitOnline?.Invoke();

                    if (onlineSnap is not null && !string.IsNullOrWhiteSpace(onlineSnap.SignedClaimPayload))
                    {
                        ImGui.SameLine(0, 8f);
                        if (ThemePalette.SecondaryButton(_copiedTimer > 0f ? "Copied!" : "Copy Proof JSON", new Vector2(142f, 32f)))
                        {
                            ImGui.SetClipboardText(onlineSnap.SignedClaimPayload);
                            _copiedTimer = 2.0f;
                        }
                    }
                }
                ImGui.Dummy(new Vector2(0, 8f));

                var entries = onlineSnap?.Entries ?? [];
                if (entries.Count == 0)
                {
                    ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgNested);
                    if (ImGui.BeginChild("lb_online_empty", new Vector2(cardInnerW, 130f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
                    {
                        float msgW = MathF.Min(560f, MathF.Max(220f, cardInnerW - 48f));
                        ImGui.SetCursorPos(new Vector2((cardInnerW - msgW) * 0.5f, 38f));
                        ImGui.BeginGroup();
                        ThemePalette.TextWrappedColored(
                            ThemePalette.TextSecondary,
                            archEligible
                                ? "No verified entries in remote snapshot yet. Click 'Submit / Claim Top 100 Spot' to publish your verified Archnemesis score."
                                : "Lower tiers (No Rank through Nemesis) compete locally. Reach Archnemesis (2,500+ ELO) with clean telemetry to enter Top 100 - #1.",
                            ImGui.GetCursorPosX() + msgW);
                        ImGui.EndGroup();
                    }
                    ImGui.EndChild();
                    ImGui.PopStyleColor();
                }
                else
                {
                    const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.ScrollY;
                    float tableInnerH = MathF.Max(160f, ImGui.GetContentRegionAvail().Y);
                    if (ImGui.BeginTable("lb_online_table", 7, flags, new Vector2(cardInnerW, tableInnerH)))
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
                            ThemePalette.TextColored(e.Standing == 1 ? ThemePalette.Amber : softAccent, $"#{e.Standing}");
                            ImGui.PopFont();

                            ImGui.TableNextColumn();
                            ThemePalette.TextColored(e.IsLocalPlayer ? ThemePalette.Emerald : ThemePalette.TextPrimary,
                                e.IsLocalPlayer ? $"{e.PlayerHandle} (You)" : e.PlayerHandle);

                            ImGui.TableNextColumn();
                            ImGui.PushFont(imgui.MonoFont);
                            RenderRightCell(e.Elo.ToString("N0", CultureInfo.InvariantCulture), ThemePalette.Amber);
                            ImGui.PopFont();

                            ImGui.TableNextColumn();
                            ImGui.PushFont(imgui.MonoFont);
                            RenderRightCell(e.PeakElo.ToString("N0", CultureInfo.InvariantCulture));
                            ImGui.PopFont();

                            ImGui.TableNextColumn();
                            ImGui.PushFont(imgui.MonoFont);
                            RenderRightCell(string.Format(CultureInfo.InvariantCulture, "{0:F1}%", e.AvgAccuracy));
                            ImGui.PopFont();

                            ImGui.TableNextColumn();
                            ImGui.PushFont(imgui.MonoFont);
                            RenderRightCell(e.MatchesPlayed.ToString("N0", CultureInfo.InvariantCulture));
                            ImGui.PopFont();

                            ImGui.TableNextColumn();
                            ThemePalette.TextColored(ThemePalette.Emerald, e.AntiCheatBadge);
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
            const float pbGap = 12f;
            float pbCardW = MathF.Floor((availW - pbGap * 3f) / 4f);
            float pbLastW = availW - (pbCardW + pbGap) * 3f;
            const float pbCardH = 114f;

            for (int i = 0; i < scenarioBests.Count; i++)
            {
                var pb = scenarioBests[i];
                int col = i % 4;
                if (col != 0) ImGui.SameLine(0f, pbGap);
                else if (i > 0) ImGui.Dummy(new Vector2(0, 4f));

                float cardW = col == 3 ? pbLastW : pbCardW;
                ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
                if (ImGui.BeginChild($"lb_pb_{pb.ScenarioId}_{i}", new Vector2(cardW, pbCardH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
                {
                    ThemePalette.DrawTopAccentStripe(ImGui.GetWindowDrawList(), ImGui.GetWindowPos(), cardW, accent, 2f);

                    float innerW = cardW - 32f;
                    string pbTag = "PB";
                    float tagW = ImGui.CalcTextSize(pbTag).X;
                    string trimmedTitle = ThemePalette.TrimToWidth(pb.ScenarioName, MathF.Max(60f, innerW - tagW - 10f));
                    ThemePalette.TextColored(ThemePalette.TextSecondary, trimmedTitle);
                    if (trimmedTitle != pb.ScenarioName && ImGui.IsItemHovered())
                        ImGui.SetTooltip(pb.ScenarioName);

                    ImGui.SameLine(16f + MathF.Max(80f, innerW - tagW));
                    ThemePalette.TextColored(ThemePalette.Amber, pbTag);

                    ImGui.PushFont(imgui.DisplayFont);
                    ThemePalette.TextColored(softAccent, pb.BestScore.ToString("N0", CultureInfo.InvariantCulture));
                    ImGui.PopFont();

                    ImGui.PushFont(imgui.MonoFont);
                    string accText = string.Format(
                        CultureInfo.InvariantCulture,
                        "Best Acc {0:F1}% · {1} runs",
                        pb.BestAccuracy,
                        pb.TotalRuns);
                    string trimmedAcc = ThemePalette.TrimToWidth(accText, innerW);
                    ThemePalette.TextColored(ThemePalette.TextSecondary, trimmedAcc);
                    ImGui.PopFont();
                }
                ImGui.EndChild();
                ImGui.PopStyleColor();
            }
            ImGui.Dummy(new Vector2(0, ThemePalette.SpaceSm));
        }

        string selectedScenarioId = _filterIdx == 0 ? "ALL" : ScenarioPresets.All[_filterIdx - 1].Id;
        var filteredRuns = selectedScenarioId == "ALL"
            ? topRuns.ToList()
            : topRuns.Where(r => r.ScenarioId == selectedScenarioId || r.ScenarioName == filterLabels[_filterIdx]).ToList();

        float tableCardH = MathF.Max(280f, ImGui.GetContentRegionAvail().Y);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("lb_runs_card", new Vector2(availW, tableCardH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            float cardInnerW = availW - 32f;
            ImGui.PushFont(imgui.HeadingFont);
            ImGui.TextUnformatted("Top Recorded Runs");
            ImGui.PopFont();
            string countText = $"{filteredRuns.Count} entries";
            ImGui.SameLine(16f + MathF.Max(200f, cardInnerW - ImGui.CalcTextSize(countText).X));
            ThemePalette.TextColored(ThemePalette.TextSecondary, countText);
            ImGui.Dummy(new Vector2(0, 4f));

            if (filteredRuns.Count == 0)
            {
                ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgNested);
                if (ImGui.BeginChild("lb_runs_empty", new Vector2(cardInnerW, 110f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
                {
                    float msgW = MathF.Min(520f, MathF.Max(220f, cardInnerW - 48f));
                    ImGui.SetCursorPos(new Vector2((cardInnerW - msgW) * 0.5f, 38f));
                    ThemePalette.TextWrappedColored(
                        ThemePalette.TextSecondary,
                        "No runs logged for this filter yet. Finish a training drill to claim the #1 rank.",
                        ImGui.GetCursorPosX() + msgW);
                }
                ImGui.EndChild();
                ImGui.PopStyleColor();
            }
            else
            {
                const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.ScrollY;
                float tableInnerH = MathF.Max(160f, ImGui.GetContentRegionAvail().Y);
                if (ImGui.BeginTable("lb_table", 10, flags, new Vector2(cardInnerW, tableInnerH)))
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
                        ThemePalette.TextColored(rankCol, $"#{i + 1}");
                        ImGui.PopFont();

                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted(run.ScenarioName);

                        ImGui.TableNextColumn();
                        ThemePalette.TextColored(ThemePalette.TextSecondary, run.Difficulty);

                        ImGui.TableNextColumn();
                        ImGui.PushFont(imgui.MonoFont);
                        RenderRightCell(run.Score.ToString("N0", CultureInfo.InvariantCulture), softAccent);
                        ImGui.PopFont();

                        ImGui.TableNextColumn();
                        ImGui.PushFont(imgui.MonoFont);
                        RenderRightCell(string.Format(CultureInfo.InvariantCulture, "{0:F1}%", run.AccuracyPercent));
                        ImGui.PopFont();

                        ImGui.TableNextColumn();
                        ImGui.PushFont(imgui.MonoFont);
                        RenderRightCell(run.AvgReactionMs > 0 ? string.Format(CultureInfo.InvariantCulture, "{0:F0} ms", Math.Round(run.AvgReactionMs)) : "—");
                        ImGui.PopFont();

                        ImGui.TableNextColumn();
                        ImGui.PushFont(imgui.MonoFont);
                        RenderRightCell(string.Format(CultureInfo.InvariantCulture, "{0:F1}", run.HitsPerMinute));
                        ImGui.PopFont();

                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted(string.IsNullOrWhiteSpace(run.RankLabel) ? "No Rank" : run.RankLabel);

                        ImGui.TableNextColumn();
                        string acBadge = string.IsNullOrWhiteSpace(run.AntiCheatStatus) ? "Verified" : run.AntiCheatStatus;
                        Vector4 acCol = acBadge == "Verified" ? ThemePalette.Emerald : (acBadge == "Flagged" ? ThemePalette.Rose : ThemePalette.Amber);
                        ThemePalette.TextColored(acCol, acBadge);

                        ImGui.TableNextColumn();
                        string date = DateTime.TryParse(run.CreatedAtUtc, out var dt) ? dt.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : run.CreatedAtUtc;
                        ImGui.PushFont(imgui.MonoFont);
                        ThemePalette.TextColored(ThemePalette.TextMuted, date);
                        ImGui.PopFont();
                    }

                    ImGui.EndTable();
                }
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }

    private static void RenderRightCell(string text, Vector4? color = null)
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
}
