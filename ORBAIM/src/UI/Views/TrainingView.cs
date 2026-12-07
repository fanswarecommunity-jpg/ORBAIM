using System.Globalization;
using System.Numerics;
using ImGuiNET;
using ORBAIM.Core;
using ORBAIM.Graphics;
using ORBAIM.Scenarios;

namespace ORBAIM.UI.Views;

public sealed class TrainingView
{
    private int _categoryIdx;
    private static readonly string[] Categories = ["All", "Flicking", "Tracking", "Switching", "Speed", "Combat", "Custom"];
    private static readonly string[] Difficulties = ["Beginner", "Standard", "Hard", "Master", "Custom"];

    public void Render(
        ImGuiController imgui,
        float deltaSeconds,
        string accentPreset,
        ref ScenarioConfig selectedScenario,
        IReadOnlyList<ScenarioBestSummary> scenarioBests,
        Action<ScenarioConfig> onLaunchScenario,
        string selectedMapId = "Auto",
        Action<string>? onMapChanged = null,
        WeaponViewmodelSettings? weaponSettings = null,
        Action<WeaponViewmodelSettings>? onWeaponChanged = null,
        SessionPlayMode playMode = SessionPlayMode.Ranked,
        Action<SessionPlayMode>? onPlayModeChanged = null)
    {
        float availW = ImGui.GetContentRegionAvail().X;
        var accent = ThemePalette.AccentPrimary(accentPreset);
        var softAccent = ThemePalette.AccentSoft(accentPreset);

        // Header + Category Filter Strip
        ThemePalette.DrawPageHeader(
            imgui,
            "Training Scenarios",
            $"Select from {ScenarioPresets.All.Count} calibrated scenarios across {ArenaMapCatalog.All.Count} 3D arena maps, or customize parameters live.");
        ImGui.Dummy(new Vector2(0, ThemePalette.SpaceSm));

        float catBtnW = MathF.Min(96f, MathF.Max(72f, MathF.Floor((availW - 8f * (Categories.Length - 1)) / Categories.Length)));
        for (int i = 0; i < Categories.Length; i++)
        {
            if (i > 0) ImGui.SameLine(0f, 8f);
            bool active = _categoryIdx == i;
            if (active)
            {
                if (ThemePalette.PrimaryButton($"{Categories[i]}##cat_{i}", accentPreset, new Vector2(catBtnW, 30f)))
                    _categoryIdx = i;
            }
            else
            {
                if (ThemePalette.SecondaryButton($"{Categories[i]}##cat_{i}", new Vector2(catBtnW, 30f)))
                    _categoryIdx = i;
            }
        }
        ImGui.Dummy(new Vector2(0, ThemePalette.SpaceSm));

        string filter = Categories[_categoryIdx];
        var visible = filter == "All"
            ? ScenarioPresets.All
            : ScenarioPresets.All.Where(s => string.Equals(s.Category, filter, StringComparison.OrdinalIgnoreCase)).ToList();

        const float colsGap = 16f;
        float leftW = MathF.Max(440f, MathF.Floor((availW - colsGap) * 0.56f));
        float rightW = MathF.Max(320f, availW - colsGap - leftW);
        float bodyH = MathF.Max(460f, ImGui.GetContentRegionAvail().Y);

        // Left: Scenario Cards Grid with Tactical Thumbnails & Quick Play
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.BeginChild("training_grid", new Vector2(leftW, bodyH), ImGuiChildFlags.None);
        ImGui.PopStyleVar();

        const float gridScrollReserve = 12f;
        const float cardGap = 10f;
        float gridUsableW = MathF.Max(380f, leftW - gridScrollReserve);
        float cardW = MathF.Floor((gridUsableW - cardGap) * 0.5f);
        float cardRightColW = gridUsableW - cardW - cardGap;
        const float cardH = 184f;

        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(cardGap, cardGap));
        for (int i = 0; i < visible.Count; i++)
        {
            var sc = visible[i];
            float thisCardW = (i % 2 == 0) ? cardW : cardRightColW;
            if (i % 2 == 1) ImGui.SameLine(0f, cardGap);
            bool isSelected = selectedScenario.Kind == sc.Kind;
            var pb = scenarioBests.FirstOrDefault(b => b.ScenarioId == sc.Id || b.ScenarioName == sc.Name);
            var diffCol = ThemePalette.DifficultyColor(sc.Difficulty);

            bool hovered = ImGui.IsMouseHoveringRect(ImGui.GetCursorScreenPos(), ImGui.GetCursorScreenPos() + new Vector2(thisCardW, cardH));
            float wHover = ThemePalette.SmoothWeight($"tr_card_{sc.Id}", hovered || isSelected, deltaSeconds, 14f);
            var bgCol = isSelected
                ? ThemePalette.BgElevated
                : ThemePalette.LerpColor(ThemePalette.BgCard, ThemePalette.BgElevated, wHover * 0.55f);
            var borderCol = isSelected
                ? accent
                : ThemePalette.LerpColor(ThemePalette.Border, softAccent, wHover * 0.65f);

            ImGui.PushStyleColor(ImGuiCol.ChildBg, bgCol);
            ImGui.PushStyleColor(ImGuiCol.Border, borderCol);
            if (ImGui.BeginChild($"tr_card_{sc.Id}", new Vector2(thisCardW, cardH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
            {
                var p0 = ImGui.GetWindowPos();
                var dl = ImGui.GetWindowDrawList();
                if (isSelected)
                    ThemePalette.DrawTopAccentStripe(dl, p0, thisCardW, accent, 2f);
                else if (sc.VisualKind == TargetVisualKind.Bot)
                    ThemePalette.DrawTopAccentStripe(dl, p0, thisCardW, ThemePalette.Sky, 1.5f);

                const float padX = 14f;
                const float thumbW = 86f;
                const float thumbH = 48f;
                var thumbMin = new Vector2(p0.X + thisCardW - thumbW - padX, p0.Y + 12f);
                var thumbMax = new Vector2(thumbMin.X + thumbW, thumbMin.Y + thumbH);
                ThemePalette.DrawScenarioThumbnail(dl, thumbMin, thumbMax, sc, accentPreset);

                float headerLeftW = MathF.Max(100f, thisCardW - padX * 2f - thumbW - 10f);
                string diffUpper = sc.Difficulty.ToUpperInvariant();
                ImGui.SetCursorPos(new Vector2(padX, 12f));
                ThemePalette.TextColored(diffCol, diffUpper);
                ImGui.SameLine(0f, 6f);
                float diffUsedW = ImGui.CalcTextSize(diffUpper).X + 6f;
                ThemePalette.TextColored(
                    ThemePalette.TextMuted,
                    ThemePalette.TrimToWidth($"· {sc.Category}", MathF.Max(24f, headerLeftW - diffUsedW)));

                ImGui.SetCursorPos(new Vector2(padX, 34f));
                ImGui.PushFont(imgui.HeadingFont);
                ImGui.TextUnformatted(ThemePalette.TrimToWidth(sc.Name, headerLeftW));
                ImGui.PopFont();

                // Full-width description area safely bounded above the bottom footer
                float innerW = thisCardW - padX * 2f;
                float descTopY = 68f;
                float footerTopY = cardH - 42f;
                dl.PushClipRect(
                    new Vector2(p0.X + padX, p0.Y + descTopY),
                    new Vector2(p0.X + thisCardW - padX, p0.Y + footerTopY - 4f),
                    true);
                ImGui.SetCursorPos(new Vector2(padX, descTopY));
                ThemePalette.TextWrappedColored(ThemePalette.TextSecondary, sc.Description, padX + innerW);
                dl.PopClipRect();

                // Bottom footer row inside card
                const float playBtnW = 76f;
                const float playBtnH = 28f;
                ImGui.SetCursorPos(new Vector2(padX, cardH - 36f));
                ImGui.PushFont(imgui.MonoFont);
                string unit = sc.VisualKind == TargetVisualKind.Bot
                    ? $"bot{(sc.TargetCount > 1 ? "s" : "")} · {sc.BotMaxHp:F0}HP"
                    : $"orb{(sc.TargetCount > 1 ? "s" : "")}";
                string statText = pb is not null
                    ? string.Format(CultureInfo.InvariantCulture, "PB {0:N0} · {1}s", pb.BestScore, sc.DurationSeconds)
                    : string.Format(CultureInfo.InvariantCulture, "{0}s · {1} {2}", sc.DurationSeconds, sc.TargetCount, unit);
                ThemePalette.TextColored(
                    pb is not null ? softAccent : ThemePalette.TextMuted,
                    ThemePalette.TrimToWidth(statText, MathF.Max(60f, innerW - playBtnW - 8f)));
                ImGui.PopFont();

                ImGui.SetCursorPos(new Vector2(thisCardW - padX - playBtnW, cardH - 40f));
                bool playClicked = isSelected
                    ? ThemePalette.PrimaryButton($"Play##tr_play_{sc.Id}", accentPreset, new Vector2(playBtnW, playBtnH))
                    : ThemePalette.SecondaryButton($"Play##tr_play_{sc.Id}", new Vector2(playBtnW, playBtnH));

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
        ImGui.PopStyleVar();
        ImGui.EndChild();

        ImGui.SameLine(0f, colsGap);

        // Right: Parameter Customizer & Inspector
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("training_inspector", new Vector2(rightW, bodyH), ImGuiChildFlags.Border))
        {
            var currentScenario = selectedScenario;
            var resolvedMap = ArenaMapCatalog.ResolveForScenario(selectedScenario, selectedMapId);
            var p0 = ImGui.GetWindowPos();
            var dl = ImGui.GetWindowDrawList();
            ThemePalette.DrawTopAccentStripe(dl, p0, rightW, softAccent, 2f);

            const float inspPad = 16f;
            float inspInnerW = MathF.Max(260f, rightW - inspPad * 2f - 10f);

            ImGui.SetCursorPosY(inspPad + 2f);
            ThemePalette.TextColored(softAccent, "SCENARIO INSPECTOR");
            const float resetBtnW = 78f;
            ImGui.SameLine(inspPad + MathF.Max(140f, inspInnerW - resetBtnW));
            ImGui.SetCursorPosY(inspPad - 2f);
            if (ThemePalette.SecondaryButton("Reset", new Vector2(resetBtnW, 26f)))
            {
                selectedScenario = ScenarioPresets.All.First(s => s.Kind == currentScenario.Kind);
            }

            ImGui.PushFont(imgui.DisplayFont);
            ImGui.TextUnformatted(ThemePalette.TrimToWidth(selectedScenario.Name, inspInnerW));
            ImGui.PopFont();

            var selectedPb = scenarioBests.FirstOrDefault(b => b.ScenarioId == currentScenario.Id || b.ScenarioName == currentScenario.Name);
            if (selectedPb is not null)
            {
                ImGui.PushFont(imgui.MonoFont);
                ThemePalette.TextColored(
                    ThemePalette.Emerald,
                    string.Format(CultureInfo.InvariantCulture, "Personal Best: {0:N0} · Best Acc: {1:F1}%", selectedPb.BestScore, selectedPb.BestAccuracy));
                ImGui.PopFont();
            }

            ImGui.Dummy(new Vector2(0, 6f));
            var previewPos = ImGui.GetCursorScreenPos();
            ThemePalette.DrawScenarioThumbnail(dl, previewPos, previewPos + new Vector2(inspInnerW, 74f), selectedScenario, accentPreset);
            ImGui.Dummy(new Vector2(inspInnerW, 78f));

            ImGui.Separator();
            ImGui.Dummy(new Vector2(0, 6f));

            float labelW = Math.Clamp(MathF.Floor(inspInnerW * 0.44f), 140f, 198f);
            const float colGap = 10f;
            const float valBoxW = 68f;
            const float valGap = 6f;
            float ctrlStartX = inspPad + labelW + colGap;
            float ctrlW = MathF.Max(110f, inspInnerW - labelW - colGap);
            float sliderW = MathF.Max(56f, ctrlW - valBoxW - valGap);

            void DrawFormLabel(string text)
            {
                ImGui.SetCursorPosX(inspPad);
                ImGui.AlignTextToFramePadding();
                ThemePalette.TextColored(ThemePalette.TextSecondary, ThemePalette.TrimToWidth(text, labelW));
                ImGui.SameLine(ctrlStartX);
            }

            void DrawValueBox(string formattedValue)
            {
                ImGui.SameLine(ctrlStartX + sliderW + valGap);
                var boxMin = ImGui.GetCursorScreenPos();
                var boxMax = boxMin + new Vector2(valBoxW, ImGui.GetFrameHeight());
                dl.AddRectFilled(boxMin, boxMax, ImGui.GetColorU32(ThemePalette.BgNested), 5f);
                dl.AddRect(boxMin, boxMax, ImGui.GetColorU32(ThemePalette.Border), 5f);

                ImGui.PushFont(imgui.MonoFont);
                var ts = ImGui.CalcTextSize(formattedValue);
                float tx = boxMin.X + MathF.Max(6f, (valBoxW - ts.X) * 0.5f);
                float ty = boxMin.Y + (ImGui.GetFrameHeight() - ts.Y) * 0.5f;
                dl.AddText(new Vector2(tx, ty), ImGui.GetColorU32(ThemePalette.TextPrimary), formattedValue);
                ImGui.PopFont();
                ImGui.Dummy(new Vector2(valBoxW, ImGui.GetFrameHeight()));
            }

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
            DrawFormLabel("Arena Map");
            ImGui.SetNextItemWidth(ctrlW);
            if (ImGui.Combo("##ArenaMap", ref mapIdx, mapLabels, mapLabels.Length))
            {
                string nextMapId = mapIdx == 0 ? "Auto" : ArenaMapCatalog.All[mapIdx - 1].Id.ToString();
                onMapChanged?.Invoke(nextMapId);
            }
            ImGui.SetCursorPosX(ctrlStartX);
            ThemePalette.TextColored(ThemePalette.TextMuted, ThemePalette.TrimToWidth($"Env: {resolvedMap.Name} · Auto Wpn: {WeaponCatalog.GetDisplayName(selectedScenario.PreferredWeapon)}", ctrlW));

            // Pre-game Weapon Loadout Selector
            var curWeapon = weaponSettings ?? new WeaponViewmodelSettings();
            int wpnIdx = WeaponCatalog.GetChoiceIndex(curWeapon);
            DrawFormLabel("Weapon Loadout");
            ImGui.SetNextItemWidth(ctrlW);
            if (ImGui.Combo("##WeaponLoadout", ref wpnIdx, WeaponCatalog.ChoiceLabels, WeaponCatalog.ChoiceLabels.Length))
            {
                onWeaponChanged?.Invoke(WeaponCatalog.ApplyChoiceIndex(curWeapon, wpnIdx));
            }

            // Pre-game Match Mode (Ranked vs Normal)
            DrawFormLabel("Match Mode");
            float modeBtnW = MathF.Floor((ctrlW - 6f) * 0.5f);
            bool isRanked = playMode == SessionPlayMode.Ranked;
            if (isRanked
                    ? ThemePalette.PrimaryButton("Ranked (ELO)##tr_ranked", accentPreset, new Vector2(modeBtnW, 28f))
                    : ThemePalette.SecondaryButton("Ranked (ELO)##tr_ranked", new Vector2(modeBtnW, 28f)))
            {
                onPlayModeChanged?.Invoke(SessionPlayMode.Ranked);
            }
            ImGui.SameLine(0f, 6f);
            if (!isRanked
                    ? ThemePalette.PrimaryButton("Normal##tr_normal", accentPreset, new Vector2(ctrlW - modeBtnW - 6f, 28f))
                    : ThemePalette.SecondaryButton("Normal##tr_normal", new Vector2(ctrlW - modeBtnW - 6f, 28f)))
            {
                onPlayModeChanged?.Invoke(SessionPlayMode.Normal);
            }
            ImGui.Dummy(new Vector2(0, 2f));

            int dur = selectedScenario.DurationSeconds;
            DrawFormLabel("Duration (s)");
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.SliderInt("##Duration (s)", ref dur, 10, 180, " "))
                selectedScenario = selectedScenario with { DurationSeconds = dur };
            DrawValueBox($"{dur} s");

            float size = selectedScenario.TargetRadius;
            DrawFormLabel("Target Scale (m)");
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.SliderFloat("##Target Scale (m)", ref size, 0.15f, 1.0f, " "))
                selectedScenario = selectedScenario with { TargetRadius = size };
            DrawValueBox(string.Format(CultureInfo.InvariantCulture, "{0:F2} m", size));

            float speed = selectedScenario.TargetSpeed;
            DrawFormLabel("Move Speed (m/s)");
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.SliderFloat("##Move Speed (m/s)", ref speed, 0f, 12f, " "))
                selectedScenario = selectedScenario with { TargetSpeed = speed };
            DrawValueBox(string.Format(CultureInfo.InvariantCulture, "{0:F1} m/s", speed));

            int count = selectedScenario.TargetCount;
            DrawFormLabel("Target Count");
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.SliderInt("##Target Count", ref count, 1, 8, " "))
                selectedScenario = selectedScenario with { TargetCount = count };
            DrawValueBox($"{count}");

            float dist = selectedScenario.TargetDistance;
            DrawFormLabel("Distance (m)");
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.SliderFloat("##Distance (m)", ref dist, 8f, 25f, " "))
                selectedScenario = selectedScenario with { TargetDistance = dist };
            DrawValueBox(string.Format(CultureInfo.InvariantCulture, "{0:F0} m", dist));

            float spawn = selectedScenario.SpawnRatePerSecond;
            DrawFormLabel("Spawn Rate (/s)");
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.SliderFloat("##Spawn Rate (/s)", ref spawn, 1f, 16f, " "))
                selectedScenario = selectedScenario with { SpawnRatePerSecond = spawn };
            DrawValueBox(string.Format(CultureInfo.InvariantCulture, "{0:F0} /s", spawn));

            int diffIdx = Array.IndexOf(Difficulties, selectedScenario.Difficulty);
            if (diffIdx < 0) diffIdx = 1;
            DrawFormLabel("Difficulty Tag");
            ImGui.SetNextItemWidth(ctrlW);
            if (ImGui.Combo("##Difficulty Tag", ref diffIdx, Difficulties, Difficulties.Length))
                selectedScenario = selectedScenario with { Difficulty = Difficulties[diffIdx] };

            int visIdx = (int)selectedScenario.VisualKind;
            string[] visLabels = ["3D Orbs", "Tactical Bots (with HP)"];
            DrawFormLabel("Target Model");
            ImGui.SetNextItemWidth(ctrlW);
            if (ImGui.Combo("##Target Model", ref visIdx, visLabels, visLabels.Length))
                selectedScenario = selectedScenario with { VisualKind = (TargetVisualKind)visIdx };

            if (selectedScenario.VisualKind == TargetVisualKind.Bot)
            {
                float hp = selectedScenario.BotMaxHp;
                DrawFormLabel("Bot Health (HP)");
                ImGui.SetNextItemWidth(sliderW);
                if (ImGui.SliderFloat("##Bot Health (HP)", ref hp, 50f, 500f, " "))
                    selectedScenario = selectedScenario with { BotMaxHp = MathF.Round(hp / 10f) * 10f };
                DrawValueBox(string.Format(CultureInfo.InvariantCulture, "{0:F0} HP", MathF.Round(hp / 10f) * 10f));
            }

            bool trackingMode = selectedScenario.IsTrackingMode;
            DrawFormLabel("Continuous Tracking Scoring");
            if (ImGui.Checkbox("##Continuous Tracking Scoring", ref trackingMode))
                selectedScenario = selectedScenario with { IsTrackingMode = trackingMode };

            bool latticeMode = selectedScenario.UseLatticePositions;
            DrawFormLabel("Structured 5x3 Lattice Grid");
            if (ImGui.Checkbox("##Structured 5x3 Lattice Grid", ref latticeMode))
                selectedScenario = selectedScenario with { UseLatticePositions = latticeMode };

            ImGui.Dummy(new Vector2(0, 8f));
            ImGui.SetCursorPosX(inspPad);
            string modeTag = playMode == SessionPlayMode.Ranked ? "Ranked" : "Normal";
            if (ThemePalette.PrimaryButton($"Launch {selectedScenario.Name} ({modeTag})", accentPreset, new Vector2(inspInnerW, 40f)))
            {
                onLaunchScenario(selectedScenario);
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }
}
