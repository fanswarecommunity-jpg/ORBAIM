using System.Globalization;
using System.Numerics;
using ImGuiNET;
using ORBAIM.Core;
using ORBAIM.Graphics;

namespace ORBAIM.UI.Views;

public sealed class CrosshairStudioPanel
{
    public static readonly string[] ShapeOptions =
    [
        "Classic",
        "Cross",
        "Dot",
        "Circle",
        "T-Shape",
        "Chevron",
        "Square"
    ];

    public static readonly string[] PreviewBackgrounds =
    [
        "Dark Arena",
        "Bright Sky",
        "Dust / Sand",
        "Foliage Green",
        "Checkerboard"
    ];

    private int _previewBgIdx;
    private int _selectedPresetIdx;
    private string _newPresetName = "Custom Tactical";
    private string _presetFeedback = string.Empty;
    private float _presetFeedbackTimer;
    private float _pulseTime;

    public static void DrawPreviewBox(
        string id,
        Vector2 size,
        CrosshairSettings crosshair,
        string backgroundName,
        float pulseTimeSeconds = 0f)
    {
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgApp);
        if (ImGui.BeginChild(id, size, ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            var p0 = ImGui.GetWindowPos();
            var sz = ImGui.GetWindowSize();
            var p1 = p0 + sz;
            var center = p0 + sz * 0.5f;
            var dl = ImGui.GetWindowDrawList();

            switch (backgroundName)
            {
                case "Bright Sky":
                    dl.AddRectFilledMultiColor(
                        p0, p1,
                        ImGui.GetColorU32(new Vector4(0.38f, 0.65f, 0.94f, 1f)),
                        ImGui.GetColorU32(new Vector4(0.45f, 0.72f, 0.96f, 1f)),
                        ImGui.GetColorU32(new Vector4(0.80f, 0.90f, 0.98f, 1f)),
                        ImGui.GetColorU32(new Vector4(0.75f, 0.87f, 0.97f, 1f)));
                    dl.AddCircleFilled(center, 26f, ImGui.GetColorU32(new Vector4(0.16f, 0.22f, 0.30f, 0.35f)), 28);
                    break;

                case "Dust / Sand":
                    dl.AddRectFilledMultiColor(
                        p0, p1,
                        ImGui.GetColorU32(new Vector4(0.64f, 0.54f, 0.41f, 1f)),
                        ImGui.GetColorU32(new Vector4(0.68f, 0.58f, 0.44f, 1f)),
                        ImGui.GetColorU32(new Vector4(0.46f, 0.38f, 0.28f, 1f)),
                        ImGui.GetColorU32(new Vector4(0.49f, 0.40f, 0.30f, 1f)));
                    dl.AddRectFilled(
                        new Vector2(center.X - 24f, center.Y - 34f),
                        new Vector2(center.X + 24f, center.Y + 38f),
                        ImGui.GetColorU32(new Vector4(0.24f, 0.20f, 0.16f, 0.55f)));
                    break;

                case "Foliage Green":
                    dl.AddRectFilledMultiColor(
                        p0, p1,
                        ImGui.GetColorU32(new Vector4(0.11f, 0.31f, 0.22f, 1f)),
                        ImGui.GetColorU32(new Vector4(0.15f, 0.38f, 0.27f, 1f)),
                        ImGui.GetColorU32(new Vector4(0.07f, 0.20f, 0.14f, 1f)),
                        ImGui.GetColorU32(new Vector4(0.09f, 0.23f, 0.16f, 1f)));
                    dl.AddCircleFilled(center, 28f, ImGui.GetColorU32(new Vector4(0.95f, 0.45f, 0.28f, 0.28f)), 28);
                    break;

                case "Checkerboard":
                    const float tile = 16f;
                    uint c1 = ImGui.GetColorU32(new Vector4(0.16f, 0.18f, 0.22f, 1f));
                    uint c2 = ImGui.GetColorU32(new Vector4(0.24f, 0.26f, 0.31f, 1f));
                    int cols = (int)MathF.Ceiling(sz.X / tile);
                    int rows = (int)MathF.Ceiling(sz.Y / tile);
                    for (int r = 0; r < rows; r++)
                    {
                        for (int c = 0; c < cols; c++)
                        {
                            var rMin = new Vector2(p0.X + c * tile, p0.Y + r * tile);
                            var rMax = new Vector2(MathF.Min(p1.X, rMin.X + tile), MathF.Min(p1.Y, rMin.Y + tile));
                            dl.AddRectFilled(rMin, rMax, ((r + c) & 1) == 0 ? c1 : c2);
                        }
                    }
                    break;

                default: // Dark Arena
                    dl.AddCircleFilled(center, 30f, ImGui.GetColorU32(new Vector4(0.31f, 0.28f, 0.90f, 0.28f)), 32);
                    dl.AddCircle(center, 30f, ImGui.GetColorU32(new Vector4(0.51f, 0.55f, 0.97f, 0.50f)), 32, 1.5f);
                    break;
            }

            float dynamicExtra = crosshair.DynamicMode
                ? MathF.Max(0f, MathF.Sin(pulseTimeSeconds * 3.5f)) * crosshair.DynamicSpread
                : 0f;

            ArenaSceneRenderer.DrawCrosshair(dl, center, crosshair, hitmarkerActive: false, dynamicExtraGap: dynamicExtra);
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }

    public CrosshairSettings Render(
        ImGuiController imgui,
        string accentPreset,
        CrosshairSettings current,
        float deltaSeconds,
        float width,
        IReadOnlyList<CrosshairPreset>? presets = null,
        Action<CrosshairPreset>? onSavePreset = null,
        bool showHitmarkerOption = true)
    {
        _pulseTime += deltaSeconds;
        if (_presetFeedbackTimer > 0f)
            _presetFeedbackTimer = MathF.Max(0f, _presetFeedbackTimer - deltaSeconds);

        var ch = current;
        var dl = ImGui.GetWindowDrawList();
        float startX = ImGui.GetCursorPosX();
        float usableW = MathF.Max(260f, width);
        float labelW = MathF.Clamp(MathF.Floor(usableW * 0.35f), 118f, 168f);
        const float colGap = 10f;
        const float valBoxW = 68f;
        const float valGap = 6f;
        float ctrlStartX = startX + labelW + colGap;
        float ctrlW = MathF.Max(120f, usableW - labelW - colGap);
        float sliderW = MathF.Max(64f, ctrlW - valBoxW - valGap);

        void DrawRowLabel(string label)
        {
            ImGui.SetCursorPosX(startX);
            ImGui.AlignTextToFramePadding();
            ThemePalette.TextColored(ThemePalette.TextSecondary, ThemePalette.TrimToWidth(label, labelW));
            ImGui.SameLine(ctrlStartX);
        }

        void DrawValuePill(string formatted)
        {
            ImGui.SameLine(ctrlStartX + sliderW + valGap);
            var boxMin = ImGui.GetCursorScreenPos();
            var boxMax = boxMin + new Vector2(valBoxW, ImGui.GetFrameHeight());
            dl.AddRectFilled(boxMin, boxMax, ImGui.GetColorU32(ThemePalette.BgNested), 5f);
            dl.AddRect(boxMin, boxMax, ImGui.GetColorU32(ThemePalette.Border), 5f);

            ImGui.PushFont(imgui.MonoFont);
            var ts = ImGui.CalcTextSize(formatted);
            float tx = boxMin.X + MathF.Max(6f, (valBoxW - ts.X) * 0.5f);
            float ty = boxMin.Y + (ImGui.GetFrameHeight() - ts.Y) * 0.5f;
            dl.AddText(new Vector2(tx, ty), ImGui.GetColorU32(ThemePalette.TextPrimary), formatted);
            ImGui.PopFont();
            ImGui.Dummy(new Vector2(valBoxW, ImGui.GetFrameHeight()));
        }

        // 1. Proportional Live Interactive Preview + Background Selector
        float previewH = MathF.Clamp(MathF.Floor(usableW * 0.32f), 134f, 164f);
        DrawPreviewBox("studio_ch_preview", new Vector2(usableW, previewH), ch, PreviewBackgrounds[_previewBgIdx], _pulseTime);
        ImGui.Dummy(new Vector2(0, 4f));

        DrawRowLabel("Preview Backdrop");
        ImGui.SetNextItemWidth(ctrlW);
        ImGui.Combo("##Preview Backdrop", ref _previewBgIdx, PreviewBackgrounds, PreviewBackgrounds.Length);

        // Quick Preset Picker
        if (presets is { Count: > 0 })
        {
            string[] presetNames = presets.Select(p => p.Name).ToArray();
            _selectedPresetIdx = Math.Clamp(_selectedPresetIdx, 0, presetNames.Length - 1);
            const float loadBtnW = 104f;
            float presetComboW = MathF.Max(80f, ctrlW - loadBtnW - 8f);
            DrawRowLabel("Crosshair Preset");
            ImGui.SetNextItemWidth(presetComboW);
            ImGui.Combo("##studio_preset_combo", ref _selectedPresetIdx, presetNames, presetNames.Length);
            ImGui.SameLine(ctrlStartX + presetComboW + 8f);
            if (ThemePalette.SecondaryButton("Load Preset", new Vector2(loadBtnW, ImGui.GetFrameHeight())))
            {
                ch = presets[_selectedPresetIdx].Crosshair;
                _presetFeedback = $"Loaded '{presets[_selectedPresetIdx].Name}'";
                _presetFeedbackTimer = 2.5f;
            }
        }

        ImGui.Dummy(new Vector2(0, 4f));
        ImGui.Separator();
        ImGui.Dummy(new Vector2(0, 4f));

        // 2. Shape Selector + Equal-Column Visibility Checkboxes
        int shapeIdx = Math.Max(0, Array.FindIndex(ShapeOptions, s => string.Equals(s, ch.Shape, StringComparison.OrdinalIgnoreCase)));
        DrawRowLabel("Crosshair Shape");
        ImGui.SetNextItemWidth(ctrlW);
        if (ImGui.Combo("##Crosshair Shape", ref shapeIdx, ShapeOptions, ShapeOptions.Length))
            ch = ch with { Shape = ShapeOptions[shapeIdx] };

        ImGui.Dummy(new Vector2(0, 4f));
        float checkCol2X = startX + MathF.Floor((usableW + 12f) * 0.5f);

        bool enabled = ch.Enabled;
        ImGui.SetCursorPosX(startX);
        if (ImGui.Checkbox("Enable Crosshair", ref enabled))
            ch = ch with { Enabled = enabled };
        if (showHitmarkerOption)
        {
            ImGui.SameLine(checkCol2X);
            bool hitmarker = ch.HitmarkerEnabled;
            if (ImGui.Checkbox("Aim Hitmarker", ref hitmarker))
                ch = ch with { HitmarkerEnabled = hitmarker };
        }

        bool dotEnabled = ch.DotEnabled;
        ImGui.SetCursorPosX(startX);
        if (ImGui.Checkbox("Center Dot", ref dotEnabled))
            ch = ch with { DotEnabled = dotEnabled };
        ImGui.SameLine(checkCol2X);
        bool barsEnabled = ch.BarsEnabled;
        if (ImGui.Checkbox("Bars / Shape", ref barsEnabled))
            ch = ch with { BarsEnabled = barsEnabled };

        bool circleEnabled = ch.CircleEnabled;
        ImGui.SetCursorPosX(startX);
        if (ImGui.Checkbox("Outer Ring", ref circleEnabled))
            ch = ch with { CircleEnabled = circleEnabled };
        ImGui.SameLine(checkCol2X);
        bool outlineEnabled = ch.OutlineEnabled;
        if (ImGui.Checkbox("Dark Outline", ref outlineEnabled))
            ch = ch with { OutlineEnabled = outlineEnabled };

        bool horizEnabled = ch.HorizontalLinesEnabled;
        ImGui.SetCursorPosX(startX);
        if (ImGui.Checkbox("Horizontal Lines", ref horizEnabled))
            ch = ch with { HorizontalLinesEnabled = horizEnabled };
        ImGui.SameLine(checkCol2X);
        bool vertEnabled = ch.VerticalLinesEnabled;
        if (ImGui.Checkbox("Vertical Lines", ref vertEnabled))
            ch = ch with { VerticalLinesEnabled = vertEnabled };

        bool dynamicMode = ch.DynamicMode;
        ImGui.SetCursorPosX(startX);
        if (ImGui.Checkbox("Dynamic Pulse", ref dynamicMode))
            ch = ch with { DynamicMode = dynamicMode };

        ImGui.Dummy(new Vector2(0, 6f));

        // 3. Colors (Aligned RGB inputs + Color Swatch row)
        Vector3 dotCol = ColorUtils.ToVector3(ch.DotColor);
        DrawRowLabel("Dot Color");
        ImGui.SetNextItemWidth(ctrlW);
        if (ImGui.ColorEdit3("##Dot Color", ref dotCol))
            ch = ch with { DotColor = ColorUtils.ToHex(dotCol) };

        Vector3 barCol = ColorUtils.ToVector3(ch.BarColor);
        DrawRowLabel("Reticle Color");
        ImGui.SetNextItemWidth(ctrlW);
        if (ImGui.ColorEdit3("##Reticle Color", ref barCol))
            ch = ch with { BarColor = ColorUtils.ToHex(barCol) };

        ImGui.Dummy(new Vector2(0, 2f));

        // 4. Geometry & Opacity Sliders (Aligned 3-Column Form)
        float scale = ch.Scale;
        DrawRowLabel("Overall Size");
        ImGui.SetNextItemWidth(sliderW);
        if (ImGui.SliderFloat("##Overall Size", ref scale, 0.4f, 2.5f, " "))
            ch = ch with { Scale = MathF.Round(scale, 2) };
        DrawValuePill(string.Format(CultureInfo.InvariantCulture, "{0:F2}x", scale));

        float opacityPct = ch.Opacity * 100f;
        DrawRowLabel("Opacity");
        ImGui.SetNextItemWidth(sliderW);
        if (ImGui.SliderFloat("##Opacity", ref opacityPct, 10f, 100f, " "))
            ch = ch with { Opacity = Math.Clamp(MathF.Round(opacityPct) / 100f, 0.1f, 1f) };
        DrawValuePill(string.Format(CultureInfo.InvariantCulture, "{0:F0}%", MathF.Round(opacityPct)));

        float dotSize = ch.DotSize;
        DrawRowLabel("Dot Size");
        ImGui.SetNextItemWidth(sliderW);
        if (ImGui.SliderFloat("##Dot Size", ref dotSize, 1f, 12f, " "))
            ch = ch with { DotSize = MathF.Round(dotSize, 1) };
        DrawValuePill(string.Format(CultureInfo.InvariantCulture, "{0:F1} px", dotSize));

        float barLen = ch.BarLength;
        DrawRowLabel("Line Length");
        ImGui.SetNextItemWidth(sliderW);
        if (ImGui.SliderFloat("##Line Length", ref barLen, 2f, 24f, " "))
            ch = ch with { BarLength = MathF.Round(barLen) };
        DrawValuePill(string.Format(CultureInfo.InvariantCulture, "{0:F0} px", MathF.Round(barLen)));

        float barThick = ch.BarThickness;
        DrawRowLabel("Line Thickness");
        ImGui.SetNextItemWidth(sliderW);
        if (ImGui.SliderFloat("##Line Thickness", ref barThick, 1f, 8f, " "))
            ch = ch with { BarThickness = MathF.Round(barThick, 1) };
        DrawValuePill(string.Format(CultureInfo.InvariantCulture, "{0:F1} px", barThick));

        float barGap = ch.BarGap;
        DrawRowLabel("Center Gap");
        ImGui.SetNextItemWidth(sliderW);
        if (ImGui.SliderFloat("##Center Gap", ref barGap, 0f, 20f, " "))
            ch = ch with { BarGap = MathF.Round(barGap) };
        DrawValuePill(string.Format(CultureInfo.InvariantCulture, "{0:F0} px", MathF.Round(barGap)));

        if (ch.CircleEnabled || string.Equals(ch.Shape, "Circle", StringComparison.OrdinalIgnoreCase))
        {
            float circleSize = ch.CircleSize;
            DrawRowLabel("Ring Radius");
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.SliderFloat("##Ring Radius", ref circleSize, 6f, 44f, " "))
                ch = ch with { CircleSize = MathF.Round(circleSize) };
            DrawValuePill(string.Format(CultureInfo.InvariantCulture, "{0:F0} px", MathF.Round(circleSize)));

            float circleThick = ch.CircleThickness;
            DrawRowLabel("Ring Thickness");
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.SliderFloat("##Ring Thickness", ref circleThick, 1f, 5f, " "))
                ch = ch with { CircleThickness = MathF.Round(circleThick, 1) };
            DrawValuePill(string.Format(CultureInfo.InvariantCulture, "{0:F1} px", circleThick));
        }

        if (ch.OutlineEnabled)
        {
            float outThick = ch.OutlineThickness;
            DrawRowLabel("Outline Width");
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.SliderFloat("##Outline Width", ref outThick, 0.5f, 3.0f, " "))
                ch = ch with { OutlineThickness = MathF.Round(outThick, 1) };
            DrawValuePill(string.Format(CultureInfo.InvariantCulture, "{0:F1} px", outThick));
        }

        if (ch.DynamicMode)
        {
            float spread = ch.DynamicSpread;
            DrawRowLabel("Dynamic Spread");
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.SliderFloat("##Dynamic Spread", ref spread, 1f, 14f, " "))
                ch = ch with { DynamicSpread = MathF.Round(spread, 1) };
            DrawValuePill(string.Format(CultureInfo.InvariantCulture, "+{0:F1} px", spread));
        }

        float offX = ch.OffsetX;
        DrawRowLabel("Center Offset X");
        ImGui.SetNextItemWidth(sliderW);
        if (ImGui.SliderFloat("##Center Offset X", ref offX, -24f, 24f, " "))
            ch = ch with { OffsetX = MathF.Round(offX) };
        DrawValuePill(string.Format(CultureInfo.InvariantCulture, "{0:F0} px", MathF.Round(offX)));

        float offY = ch.OffsetY;
        DrawRowLabel("Center Offset Y");
        ImGui.SetNextItemWidth(sliderW);
        if (ImGui.SliderFloat("##Center Offset Y", ref offY, -24f, 24f, " "))
            ch = ch with { OffsetY = MathF.Round(offY) };
        DrawValuePill(string.Format(CultureInfo.InvariantCulture, "{0:F0} px", MathF.Round(offY)));

        // 5. Save Current Design as Reusable Preset
        if (onSavePreset is not null)
        {
            ImGui.Dummy(new Vector2(0, 6f));
            ImGui.Separator();
            ImGui.Dummy(new Vector2(0, 6f));

            const float saveBtnW = 128f;
            float inputW = MathF.Max(120f, usableW - saveBtnW - 8f);
            ImGui.SetCursorPosX(startX);
            ImGui.SetNextItemWidth(inputW);
            ImGui.InputText("##new_preset_name", ref _newPresetName, 64);
            ImGui.SameLine(startX + inputW + 8f);
            if (ThemePalette.PrimaryButton("Save as Preset", accentPreset, new Vector2(saveBtnW, ImGui.GetFrameHeight())))
            {
                string clean = string.IsNullOrWhiteSpace(_newPresetName)
                    ? $"Preset {DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture)}"
                    : _newPresetName.Trim();
                onSavePreset(new CrosshairPreset
                {
                    Id = $"preset_{Guid.NewGuid():N}"[..16],
                    Name = clean,
                    Description = $"Custom {ch.Shape} reticle saved from Crosshair Studio.",
                    IsBuiltIn = false,
                    Crosshair = ch,
                    UpdatedAtUtc = DateTime.UtcNow.ToString("O")
                });
                _presetFeedback = $"Saved preset '{clean}'";
                _presetFeedbackTimer = 2.5f;
            }
        }

        if (_presetFeedbackTimer > 0f && !string.IsNullOrEmpty(_presetFeedback))
        {
            ImGui.SetCursorPosX(startX);
            ThemePalette.TextColored(ThemePalette.Emerald, _presetFeedback);
        }

        return ch;
    }
}
