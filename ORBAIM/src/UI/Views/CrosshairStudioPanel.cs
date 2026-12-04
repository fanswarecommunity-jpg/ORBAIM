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

        // 1. Live Interactive Preview + Background Selector
        DrawPreviewBox("studio_ch_preview", new Vector2(width, 152f), ch, PreviewBackgrounds[_previewBgIdx], _pulseTime);

        ImGui.SetNextItemWidth(width * 0.48f);
        ImGui.Combo("Preview Backdrop", ref _previewBgIdx, PreviewBackgrounds, PreviewBackgrounds.Length);

        // Quick Preset Picker
        if (presets is { Count: > 0 })
        {
            ImGui.Spacing();
            string[] presetNames = presets.Select(p => p.Name).ToArray();
            _selectedPresetIdx = Math.Clamp(_selectedPresetIdx, 0, presetNames.Length - 1);
            ImGui.SetNextItemWidth(MathF.Max(160f, width - 115f));
            ImGui.Combo("##studio_preset_combo", ref _selectedPresetIdx, presetNames, presetNames.Length);
            ImGui.SameLine();
            if (ImGui.Button("Load Preset", new Vector2(102f, 28f)))
            {
                ch = presets[_selectedPresetIdx].Crosshair;
                _presetFeedback = $"Loaded '{presets[_selectedPresetIdx].Name}'";
                _presetFeedbackTimer = 2.5f;
            }
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        // 2. Shape & Visibility Switches
        int shapeIdx = Math.Max(0, Array.FindIndex(ShapeOptions, s => string.Equals(s, ch.Shape, StringComparison.OrdinalIgnoreCase)));
        ImGui.SetNextItemWidth(width * 0.52f);
        if (ImGui.Combo("Crosshair Shape", ref shapeIdx, ShapeOptions, ShapeOptions.Length))
            ch = ch with { Shape = ShapeOptions[shapeIdx] };

        bool enabled = ch.Enabled;
        if (ImGui.Checkbox("Enable Crosshair", ref enabled))
            ch = ch with { Enabled = enabled };
        if (showHitmarkerOption)
        {
            ImGui.SameLine();
            bool hitmarker = ch.HitmarkerEnabled;
            if (ImGui.Checkbox("Aim Hitmarker", ref hitmarker))
                ch = ch with { HitmarkerEnabled = hitmarker };
        }

        bool dotEnabled = ch.DotEnabled;
        if (ImGui.Checkbox("Center Dot", ref dotEnabled))
            ch = ch with { DotEnabled = dotEnabled };
        ImGui.SameLine();
        bool barsEnabled = ch.BarsEnabled;
        if (ImGui.Checkbox("Bars / Shape", ref barsEnabled))
            ch = ch with { BarsEnabled = barsEnabled };
        ImGui.SameLine();
        bool circleEnabled = ch.CircleEnabled;
        if (ImGui.Checkbox("Outer Ring", ref circleEnabled))
            ch = ch with { CircleEnabled = circleEnabled };

        bool horizEnabled = ch.HorizontalLinesEnabled;
        if (ImGui.Checkbox("Horizontal Lines", ref horizEnabled))
            ch = ch with { HorizontalLinesEnabled = horizEnabled };
        ImGui.SameLine();
        bool vertEnabled = ch.VerticalLinesEnabled;
        if (ImGui.Checkbox("Vertical Lines", ref vertEnabled))
            ch = ch with { VerticalLinesEnabled = vertEnabled };

        bool outlineEnabled = ch.OutlineEnabled;
        if (ImGui.Checkbox("Dark Outline", ref outlineEnabled))
            ch = ch with { OutlineEnabled = outlineEnabled };
        ImGui.SameLine();
        bool dynamicMode = ch.DynamicMode;
        if (ImGui.Checkbox("Dynamic Pulse", ref dynamicMode))
            ch = ch with { DynamicMode = dynamicMode };

        ImGui.Spacing();

        // 3. Colors
        float sliderW = MathF.Max(150f, width * 0.50f);

        Vector3 dotCol = ColorUtils.ToVector3(ch.DotColor);
        ImGui.SetNextItemWidth(sliderW);
        if (ImGui.ColorEdit3("Dot Color", ref dotCol))
            ch = ch with { DotColor = ColorUtils.ToHex(dotCol) };

        Vector3 barCol = ColorUtils.ToVector3(ch.BarColor);
        ImGui.SetNextItemWidth(sliderW);
        if (ImGui.ColorEdit3("Reticle Color", ref barCol))
            ch = ch with { BarColor = ColorUtils.ToHex(barCol) };

        // 4. Geometry & Opacity Sliders
        float scale = ch.Scale;
        ImGui.SetNextItemWidth(sliderW);
        if (ImGui.SliderFloat("Overall Size", ref scale, 0.4f, 2.5f, "%.2fx"))
            ch = ch with { Scale = MathF.Round(scale, 2) };

        float opacityPct = ch.Opacity * 100f;
        ImGui.SetNextItemWidth(sliderW);
        if (ImGui.SliderFloat("Opacity", ref opacityPct, 10f, 100f, "%.0f%%"))
            ch = ch with { Opacity = Math.Clamp(MathF.Round(opacityPct) / 100f, 0.1f, 1f) };

        float dotSize = ch.DotSize;
        ImGui.SetNextItemWidth(sliderW);
        if (ImGui.SliderFloat("Dot Size", ref dotSize, 1f, 12f, "%.1f px"))
            ch = ch with { DotSize = MathF.Round(dotSize, 1) };

        float barLen = ch.BarLength;
        ImGui.SetNextItemWidth(sliderW);
        if (ImGui.SliderFloat("Line Length", ref barLen, 2f, 24f, "%.0f px"))
            ch = ch with { BarLength = MathF.Round(barLen) };

        float barThick = ch.BarThickness;
        ImGui.SetNextItemWidth(sliderW);
        if (ImGui.SliderFloat("Line Thickness", ref barThick, 1f, 8f, "%.1f px"))
            ch = ch with { BarThickness = MathF.Round(barThick, 1) };

        float barGap = ch.BarGap;
        ImGui.SetNextItemWidth(sliderW);
        if (ImGui.SliderFloat("Center Gap", ref barGap, 0f, 20f, "%.0f px"))
            ch = ch with { BarGap = MathF.Round(barGap) };

        if (ch.CircleEnabled || string.Equals(ch.Shape, "Circle", StringComparison.OrdinalIgnoreCase))
        {
            float circleSize = ch.CircleSize;
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.SliderFloat("Ring Radius", ref circleSize, 6f, 44f, "%.0f px"))
                ch = ch with { CircleSize = MathF.Round(circleSize) };

            float circleThick = ch.CircleThickness;
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.SliderFloat("Ring Thickness", ref circleThick, 1f, 5f, "%.1f px"))
                ch = ch with { CircleThickness = MathF.Round(circleThick, 1) };
        }

        if (ch.OutlineEnabled)
        {
            float outThick = ch.OutlineThickness;
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.SliderFloat("Outline Width", ref outThick, 0.5f, 3.0f, "%.1f px"))
                ch = ch with { OutlineThickness = MathF.Round(outThick, 1) };
        }

        if (ch.DynamicMode)
        {
            float spread = ch.DynamicSpread;
            ImGui.SetNextItemWidth(sliderW);
            if (ImGui.SliderFloat("Dynamic Spread", ref spread, 1f, 14f, "+%.1f px"))
                ch = ch with { DynamicSpread = MathF.Round(spread, 1) };
        }

        float offX = ch.OffsetX;
        ImGui.SetNextItemWidth(sliderW);
        if (ImGui.SliderFloat("Center Offset X", ref offX, -24f, 24f, "%.0f px"))
            ch = ch with { OffsetX = MathF.Round(offX) };

        float offY = ch.OffsetY;
        ImGui.SetNextItemWidth(sliderW);
        if (ImGui.SliderFloat("Center Offset Y", ref offY, -24f, 24f, "%.0f px"))
            ch = ch with { OffsetY = MathF.Round(offY) };

        // 5. Save Current Design as Reusable Preset
        if (onSavePreset is not null)
        {
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();
            ImGui.SetNextItemWidth(MathF.Max(140f, width - 135f));
            ImGui.InputText("##new_preset_name", ref _newPresetName, 64);
            ImGui.SameLine();
            if (ThemePalette.PrimaryButton("Save as Preset", accentPreset, new Vector2(120f, 28f)))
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
            ImGui.TextColored(ThemePalette.Emerald, _presetFeedback);
        }

        return ch;
    }
}
