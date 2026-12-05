using System.Numerics;
using ImGuiNET;
using ORBAIM.Core;
using ORBAIM.Graphics;
using ORBAIM.Scenarios;

namespace ORBAIM.UI.Views;

public sealed class TrainingView
{
    private int _categoryIdx;
    private static readonly string[] Categories = ["All", "Flicking", "Tracking", "Switching", "Speed", "Custom"];
    private static readonly string[] Difficulties = ["Beginner", "Standard", "Hard", "Master", "Custom"];

    public void Render(
        ImGuiController imgui,
        float deltaSeconds,
        string accentPreset,
        ref ScenarioConfig selectedScenario,
        IReadOnlyList<ScenarioBestSummary> scenarioBests,
        Action<ScenarioConfig> onLaunchScenario,
        string selectedMapId = "Auto",
        Action<string>? onMapChanged = null)
    {
        float availW = ImGui.GetContentRegionAvail().X;
        var accent = ThemePalette.AccentPrimary(accentPreset);
        var softAccent = ThemePalette.AccentSoft(accentPreset);

        // Header + Category Filter Strip
        ImGui.PushFont(imgui.HeadingFont);
        ImGui.TextUnformatted("Training Scenarios");
        ImGui.PopFont();
        ImGui.TextColored(ThemePalette.TextSecondary,
            $"Select from {ScenarioPresets.All.Count} calibrated scenarios across {ArenaMapCatalog.All.Count} 3D arena maps, or customize parameters live.");
        ImGui.Spacing();

        for (int i = 0; i < Categories.Length; i++)
        {
            if (i > 0) ImGui.SameLine(0, 8f);
            bool active = _categoryIdx == i;
            if (active)
            {
                if (ThemePalette.PrimaryButton($"{Categories[i]}##cat_{i}", accentPreset, new Vector2(96f, 30f)))
                    _categoryIdx = i;
            }
            else
            {
                if (ThemePalette.SecondaryButton($"{Categories[i]}##cat_{i}", new Vector2(96f, 30f)))
                    _categoryIdx = i;
            }
        }
        ImGui.Spacing();

        string filter = Categories[_categoryIdx];
        var visible = filter == "All"
            ? ScenarioPresets.All
            : ScenarioPresets.All.Where(s => string.Equals(s.Category, filter, StringComparison.OrdinalIgnoreCase)).ToList();

        float leftW = MathF.Max(480f, availW * 0.59f);
        float rightW = MathF.Max(320f, availW - leftW - 14f);
        float bodyH = MathF.Max(430f, ImGui.GetContentRegionAvail().Y);

        // Left: Scenario Cards Grid with Tactical Thumbnails & Quick Play
        ImGui.BeginChild("training_grid", new Vector2(leftW, bodyH), ImGuiChildFlags.None);
        float cardW = (leftW - 22f) * 0.5f;
        const float cardH = 162f;

        for (int i = 0; i < visible.Count; i++)
        {
            var sc = visible[i];
            if (i % 2 == 1) ImGui.SameLine(0, 10f);
            bool isSelected = selectedScenario.Kind == sc.Kind;
            var pb = scenarioBests.FirstOrDefault(b => b.ScenarioId == sc.Id || b.ScenarioName == sc.Name);
            var diffCol = ThemePalette.DifficultyColor(sc.Difficulty);

            bool hovered = ImGui.IsMouseHoveringRect(ImGui.GetCursorScreenPos(), ImGui.GetCursorScreenPos() + new Vector2(cardW, cardH));
            float wHover = ThemePalette.SmoothWeight($"tr_card_{sc.Id}", hovered || isSelected, deltaSeconds, 14f);
            var bgCol = isSelected
                ? ThemePalette.BgElevated
                : ThemePalette.LerpColor(ThemePalette.BgCard, ThemePalette.BgElevated, wHover * 0.55f);
            var borderCol = isSelected
                ? accent
                : ThemePalette.LerpColor(ThemePalette.Border, softAccent, wHover * 0.65f);

            ImGui.PushStyleColor(ImGuiCol.ChildBg, bgCol);
            ImGui.PushStyleColor(ImGuiCol.Border, borderCol);
            if (ImGui.BeginChild($"tr_card_{sc.Id}", new Vector2(cardW, cardH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
            {
                var p0 = ImGui.GetWindowPos();
                var dl = ImGui.GetWindowDrawList();
                if (isSelected)
                    ThemePalette.DrawTopAccentStripe(dl, p0, cardW, accent, 2f);
                else if (sc.VisualKind == TargetVisualKind.Bot)
                    ThemePalette.DrawTopAccentStripe(dl, p0, cardW, ThemePalette.Sky, 1.5f);

                float thumbW = 86f;
                float thumbH = 50f;
                var thumbMin = new Vector2(p0.X + cardW - thumbW - 12f, p0.Y + 12f);
                var thumbMax = new Vector2(thumbMin.X + thumbW, thumbMin.Y + thumbH);
                ThemePalette.DrawScenarioThumbnail(dl, thumbMin, thumbMax, sc, accentPreset);

                ImGui.TextColored(diffCol, sc.Difficulty.ToUpperInvariant());
                ImGui.SameLine();
                ImGui.TextColored(ThemePalette.TextMuted, $"· {sc.Category}");

                ImGui.PushFont(imgui.HeadingFont);
                ImGui.TextUnformatted(sc.Name);
                ImGui.PopFont();

                ImGui.PushTextWrapPos(cardW - thumbW - 24f);
                ImGui.TextColored(ThemePalette.TextSecondary, sc.Description);
                ImGui.PopTextWrapPos();

                // Bottom footer row inside card
                ImGui.SetCursorPosY(cardH - 38f);
                ImGui.PushFont(imgui.MonoFont);
                string unit = sc.VisualKind == TargetVisualKind.Bot
                    ? $"bot{(sc.TargetCount > 1 ? "s" : "")} · {sc.BotMaxHp:F0}HP"
                    : $"orb{(sc.TargetCount > 1 ? "s" : "")}";
                string statText = pb is not null
                    ? $"PB {pb.BestScore:N0} · {sc.DurationSeconds}s"
                    : $"{sc.DurationSeconds}s · {sc.TargetCount} {unit}";
                ImGui.TextColored(pb is not null ? softAccent : ThemePalette.TextMuted, statText);
                ImGui.PopFont();

                ImGui.SameLine(MathF.Max(140f, cardW - 92f));
                ImGui.SetCursorPosY(cardH - 41f);
                bool playClicked = isSelected
                    ? ThemePalette.PrimaryButton($"Play##tr_play_{sc.Id}", accentPreset, new Vector2(76f, 26f))
                    : ThemePalette.SecondaryButton($"Play##tr_play_{sc.Id}", new Vector2(76f, 26f));

                if (playClicked)
                {
                    selectedScenario = sc;
                    onLaunchScenario(sc);
                }
                else if (ImGui.IsWindowHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                {
                    selectedScenario = sc;
                }
            }
            ImGui.EndChild();
            ImGui.PopStyleColor(2);
        }
        ImGui.EndChild();

        ImGui.SameLine();

        // Right: Parameter Customizer & Inspector
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("training_inspector", new Vector2(rightW, bodyH), ImGuiChildFlags.Border))
        {
            var currentScenario = selectedScenario;
            var resolvedMap = ArenaMapCatalog.ResolveForScenario(selectedScenario, selectedMapId);
            var p0 = ImGui.GetWindowPos();
            var dl = ImGui.GetWindowDrawList();
            ThemePalette.DrawTopAccentStripe(dl, p0, rightW, softAccent, 2f);

            ImGui.TextColored(softAccent, "SCENARIO INSPECTOR");
            ImGui.SameLine(MathF.Max(160f, rightW - 102f));
            if (ThemePalette.SecondaryButton("Reset", new Vector2(78f, 26f)))
            {
                selectedScenario = ScenarioPresets.All.First(s => s.Kind == currentScenario.Kind);
            }

            ImGui.PushFont(imgui.DisplayFont);
            ImGui.TextUnformatted(selectedScenario.Name);
            ImGui.PopFont();

            var selectedPb = scenarioBests.FirstOrDefault(b => b.ScenarioId == currentScenario.Id || b.ScenarioName == currentScenario.Name);
            if (selectedPb is not null)
            {
                ImGui.PushFont(imgui.MonoFont);
                ImGui.TextColored(ThemePalette.Emerald, $"Personal Best: {selectedPb.BestScore:N0} · Best Acc: {selectedPb.BestAccuracy:F1}%");
                ImGui.PopFont();
            }

            ImGui.Spacing();
            var previewPos = ImGui.GetCursorScreenPos();
            float previewW = MathF.Max(180f, rightW - 34f);
            ThemePalette.DrawScenarioThumbnail(dl, previewPos, previewPos + new Vector2(previewW, 74f), selectedScenario, accentPreset);
            ImGui.Dummy(new Vector2(previewW, 80f));

            ImGui.Separator();
            ImGui.Spacing();

            float sliderW = MathF.Max(140f, rightW * 0.50f);

            // Arena Map Selector
            var mapLabels = new string[ArenaMapCatalog.All.Count + 1];
            mapLabels[0] = "Auto (Scenario Default)";
            int mapIdx = 0;
            for (int i = 0; i < ArenaMapCatalog.All.Count; i++)
            {
                var m = ArenaMapCatalog.All[i];
                mapLabels[i + 1] = m.Name;
                if (string.Equals(selectedMapId, m.Id.ToString(), StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(selectedMapId, m.Name, StringComparison.OrdinalIgnoreCase))
                {
                    mapIdx = i + 1;
                }
            }
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.Combo("Arena Map", ref mapIdx, mapLabels, mapLabels.Length))
            {
                string nextMapId = mapIdx == 0 ? "Auto" : ArenaMapCatalog.All[mapIdx - 1].Id.ToString();
                onMapChanged?.Invoke(nextMapId);
            }
            ImGui.TextColored(ThemePalette.TextMuted, $"Active Environment: {resolvedMap.Name}");

            int dur = selectedScenario.DurationSeconds;
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.SliderInt("Duration (s)", ref dur, 10, 180))
                selectedScenario = selectedScenario with { DurationSeconds = dur };

            float size = selectedScenario.TargetRadius;
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.SliderFloat("Target Scale (m)", ref size, 0.15f, 1.0f, "%.2f"))
                selectedScenario = selectedScenario with { TargetRadius = size };

            float speed = selectedScenario.TargetSpeed;
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.SliderFloat("Move Speed (m/s)", ref speed, 0f, 12f, "%.1f"))
                selectedScenario = selectedScenario with { TargetSpeed = speed };

            int count = selectedScenario.TargetCount;
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.SliderInt("Target Count", ref count, 1, 8))
                selectedScenario = selectedScenario with { TargetCount = count };

            float dist = selectedScenario.TargetDistance;
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.SliderFloat("Distance (m)", ref dist, 8f, 25f, "%.0f"))
                selectedScenario = selectedScenario with { TargetDistance = dist };

            float spawn = selectedScenario.SpawnRatePerSecond;
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.SliderFloat("Spawn Rate (/s)", ref spawn, 1f, 16f, "%.0f"))
                selectedScenario = selectedScenario with { SpawnRatePerSecond = spawn };

            int diffIdx = Array.IndexOf(Difficulties, selectedScenario.Difficulty);
            if (diffIdx < 0) diffIdx = 1;
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.Combo("Difficulty Tag", ref diffIdx, Difficulties, Difficulties.Length))
                selectedScenario = selectedScenario with { Difficulty = Difficulties[diffIdx] };

            int visIdx = (int)selectedScenario.VisualKind;
            string[] visLabels = ["3D Orbs", "Tactical Bots (with HP)"];
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.Combo("Target Model", ref visIdx, visLabels, visLabels.Length))
                selectedScenario = selectedScenario with { VisualKind = (TargetVisualKind)visIdx };

            if (selectedScenario.VisualKind == TargetVisualKind.Bot)
            {
                float hp = selectedScenario.BotMaxHp;
                ImGui.SetNextItemWidth(sliderW);
                if (ImGui.SliderFloat("Bot Health (HP)", ref hp, 50f, 500f, "%.0f HP"))
                    selectedScenario = selectedScenario with { BotMaxHp = MathF.Round(hp / 10f) * 10f };
            }

            bool trackingMode = selectedScenario.IsTrackingMode;
            if (ImGui.Checkbox("Continuous Tracking Scoring", ref trackingMode))
                selectedScenario = selectedScenario with { IsTrackingMode = trackingMode };

            bool latticeMode = selectedScenario.UseLatticePositions;
            if (ImGui.Checkbox("Structured 5x3 Lattice Grid", ref latticeMode))
                selectedScenario = selectedScenario with { UseLatticePositions = latticeMode };

            ImGui.Dummy(new Vector2(0, 8f));
            if (ThemePalette.PrimaryButton($"Launch {selectedScenario.Name}", accentPreset, new Vector2(rightW - 36f, 40f)))
            {
                onLaunchScenario(selectedScenario);
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }
}
