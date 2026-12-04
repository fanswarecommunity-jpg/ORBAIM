using ImGuiNET;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using ORBAIM.Core;
using ORBAIM.Training;
using NumVec2 = System.Numerics.Vector2;
using NumVec4 = System.Numerics.Vector4;

namespace ORBAIM.Graphics;

public sealed class ArenaSceneRenderer : IDisposable
{
    private readonly ShaderProgram _targetShader;
    private readonly ShaderProgram _arenaShader;
    private readonly MeshBuffer _sphereMesh;
    private readonly MeshBuffer _ringMesh;
    private readonly MeshBuffer _boxMesh;
    private readonly MeshBuffer _floorMesh;

    private sealed record PillarSpec(Vector3 Position, Vector3 Scale, float StripSideSign);

    private static readonly PillarSpec[] Pillars =
    [
        new(new Vector3(-7.5f, 3.5f, -10f), new Vector3(0.9f, 7f, 0.9f), 1f),
        new(new Vector3( 7.5f, 3.5f, -10f), new Vector3(0.9f, 7f, 0.9f), -1f),
        new(new Vector3(-9.5f, 3.5f, -20f), new Vector3(0.9f, 7f, 0.9f), 1f),
        new(new Vector3( 9.5f, 3.5f, -20f), new Vector3(0.9f, 7f, 0.9f), -1f),
        new(new Vector3(-4.2f, 3.5f, -25.8f), new Vector3(0.9f, 7f, 0.9f), 0f),
        new(new Vector3( 4.2f, 3.5f, -25.8f), new Vector3(0.9f, 7f, 0.9f), 0f),
    ];

    public ArenaSceneRenderer(string shaderRoot)
    {
        _targetShader = new ShaderProgram(Path.Combine(shaderRoot, "target.vert"), Path.Combine(shaderRoot, "target.frag"));
        _arenaShader = new ShaderProgram(Path.Combine(shaderRoot, "arena.vert"), Path.Combine(shaderRoot, "arena.frag"));
        _sphereMesh = MeshBuffer.CreateSphere();
        _ringMesh = MeshBuffer.CreateTorus();
        _boxMesh = MeshBuffer.CreateBox();
        _floorMesh = MeshBuffer.CreatePlane(36f, 36f);
    }

    public void Render(
        TrainingEngine engine,
        int width,
        int height,
        float fovDegrees,
        string graphicsQuality,
        string accentPreset)
    {
        GL.Enable(EnableCap.DepthTest);
        GL.Enable(EnableCap.CullFace);

        float aspect = width / (float)Math.Max(1, height);
        var proj = Matrix4.CreatePerspectiveFieldOfView(MathHelper.DegreesToRadians(Math.Clamp(fovDegrees, 30f, 125f)), aspect, 0.1f, 180f);
        var camPos = new Vector3(0f, 1.75f, 0f);
        var lookDir = engine.GetLookDirection();
        var view = Matrix4.LookAt(camPos, camPos + lookDir, Vector3.UnitY);

        Vector3 gridAccent = accentPreset switch
        {
            "Blue" => new Vector3(0.23f, 0.51f, 0.96f),
            "Violet" => new Vector3(0.55f, 0.36f, 0.96f),
            _ => new Vector3(0.39f, 0.40f, 0.95f)
        };

        // 1. Tactical Arena Floor
        _arenaShader.Use();
        _arenaShader.SetMatrix4("uModel", Matrix4.Identity);
        _arenaShader.SetMatrix4("uView", view);
        _arenaShader.SetMatrix4("uProjection", proj);
        _arenaShader.SetVector3("uSurfaceColor", new Vector3(0.06f, 0.08f, 0.12f));
        _arenaShader.SetVector3("uGridColor", gridAccent);
        _arenaShader.SetFloat("uGridScale", 0.5f);
        _arenaShader.SetVector3("uCameraPos", camPos);
        _floorMesh.Draw();

        // 2. Tactical Backdrop Wall & Architectural Pillars (Medium / High quality)
        _targetShader.Use();
        _targetShader.SetMatrix4("uView", view);
        _targetShader.SetMatrix4("uProjection", proj);
        _targetShader.SetVector3("uCameraPos", camPos);
        _targetShader.SetVector3("uLightDir", new Vector3(-0.35f, -0.85f, -0.45f));

        if (!string.Equals(graphicsQuality, "Low", StringComparison.OrdinalIgnoreCase))
        {
            var wallModel = Matrix4.CreateScale(26f, 8f, 0.5f) * Matrix4.CreateTranslation(0f, 4f, -26.5f);
            _targetShader.SetMatrix4("uModel", wallModel);
            _targetShader.SetVector3("uBaseColor", new Vector3(0.09f, 0.11f, 0.16f));
            _targetShader.SetVector3("uEmissiveColor", gridAccent * 0.35f);
            _targetShader.SetFloat("uHitFlash", 0f);
            _boxMesh.Draw();

            foreach (var p in Pillars)
            {
                var pModel = Matrix4.CreateScale(p.Scale) * Matrix4.CreateTranslation(p.Position);
                _targetShader.SetMatrix4("uModel", pModel);
                _targetShader.SetVector3("uBaseColor", new Vector3(0.08f, 0.10f, 0.15f));
                _targetShader.SetVector3("uEmissiveColor", gridAccent * 0.2f);
                _targetShader.SetFloat("uHitFlash", 0f);
                _boxMesh.Draw();

                if (string.Equals(graphicsQuality, "High", StringComparison.OrdinalIgnoreCase))
                {
                    var stripOffset = p.StripSideSign == 0f
                        ? new Vector3(0f, 0f, 0.47f)
                        : new Vector3(p.StripSideSign * 0.46f, 0f, 0f);
                    var stripScale = p.StripSideSign == 0f
                        ? new Vector3(0.09f, 5.2f, 0.05f)
                        : new Vector3(0.05f, 5.2f, 0.09f);
                    var stripModel = Matrix4.CreateScale(stripScale) * Matrix4.CreateTranslation(p.Position + stripOffset);
                    _targetShader.SetMatrix4("uModel", stripModel);
                    _targetShader.SetVector3("uBaseColor", new Vector3(0.75f, 0.80f, 1.0f));
                    _targetShader.SetVector3("uEmissiveColor", gridAccent);
                    _targetShader.SetFloat("uHitFlash", 0.65f);
                    _boxMesh.Draw();
                }
            }
        }

        // 3. Composite 3D Orb Targets (Core + Equator Halo Ring)
        foreach (var target in engine.ActiveTargets)
        {
            if (!target.Active) continue;

            float hpRatio = target.MaxHealth > 0f ? Math.Clamp(target.Health / target.MaxHealth, 0f, 1f) : 1f;
            Vector3 orbColor = hpRatio < 0.7f
                ? new Vector3(0.92f, 0.48f, 0.35f)
                : new Vector3(0.32f, 0.46f, 0.98f);

            var sphereModel = Matrix4.CreateScale(target.Radius) * Matrix4.CreateTranslation(target.Position);
            _targetShader.SetMatrix4("uModel", sphereModel);
            _targetShader.SetVector3("uBaseColor", orbColor);
            _targetShader.SetVector3("uEmissiveColor", gridAccent * 1.25f);
            _targetShader.SetFloat("uHitFlash", target.HitFlash);
            _sphereMesh.Draw();

            var ringModel = Matrix4.CreateScale(target.Radius) * Matrix4.CreateTranslation(target.Position);
            _targetShader.SetMatrix4("uModel", ringModel);
            _targetShader.SetVector3("uBaseColor", new Vector3(0.07f, 0.09f, 0.14f));
            _targetShader.SetVector3("uEmissiveColor", gridAccent * 0.85f);
            _targetShader.SetFloat("uHitFlash", target.HitFlash * 0.8f);
            _ringMesh.Draw();
        }

        // 4. Pooled Hit Spark Particles
        foreach (var spark in engine.Sparks)
        {
            if (!spark.Active) continue;
            float t = 1f - Math.Clamp(spark.Life / Math.Max(0.01f, spark.MaxLife), 0f, 1f);
            float scale = 0.085f * t;
            if (scale <= 0.005f) continue;

            var sparkModel = Matrix4.CreateScale(scale) * Matrix4.CreateTranslation(spark.Position);
            _targetShader.SetMatrix4("uModel", sparkModel);
            _targetShader.SetVector3("uBaseColor", new Vector3(0.75f, 0.82f, 1f));
            _targetShader.SetVector3("uEmissiveColor", new Vector3(0.65f, 0.70f, 1f));
            _targetShader.SetFloat("uHitFlash", 0.85f);
            _boxMesh.Draw();
        }

        GL.Disable(EnableCap.CullFace);
    }

    public static void DrawCrosshair(ImDrawListPtr dl, NumVec2 center, CrosshairSettings cfg, bool hitmarkerActive, float dynamicExtraGap = 0f)
    {
        if (!cfg.Enabled || cfg.Opacity <= 0.01f) return;

        float scale = Math.Clamp(cfg.Scale, 0.35f, 3.0f);
        float alpha = Math.Clamp(cfg.Opacity, 0.05f, 1.0f);
        float outThickness = cfg.OutlineEnabled ? Math.Clamp(cfg.OutlineThickness, 0.5f, 3.5f) : 0f;
        uint outlineCol = ImGui.GetColorU32(new NumVec4(0f, 0f, 0f, Math.Clamp(cfg.OutlineOpacity, 0.1f, 1f) * alpha));
        uint barCol = ImGui.GetColorU32(ColorUtils.FromHex(cfg.BarColor, 0.96f * alpha));
        uint dotCol = ImGui.GetColorU32(ColorUtils.FromHex(cfg.DotColor, 0.99f * alpha));

        var pt = center + new NumVec2(cfg.OffsetX, cfg.OffsetY);
        string shape = string.IsNullOrWhiteSpace(cfg.Shape) ? "Classic" : cfg.Shape;

        float gap = (cfg.BarGap + (cfg.DynamicMode ? dynamicExtraGap : 0f)) * scale;
        float len = MathF.Max(1f, cfg.BarLength * scale);
        float thick = MathF.Max(1f, cfg.BarThickness * scale);
        float halfT = thick * 0.5f;

        bool drawCircle = cfg.CircleEnabled || string.Equals(shape, "Circle", StringComparison.OrdinalIgnoreCase);
        bool drawBars = cfg.BarsEnabled && !string.Equals(shape, "Dot", StringComparison.OrdinalIgnoreCase);

        if (drawCircle)
        {
            float r = MathF.Max(3f, cfg.CircleSize * scale);
            float ringT = MathF.Max(1f, cfg.CircleThickness * scale);
            if (cfg.OutlineEnabled)
                dl.AddCircle(pt, r, outlineCol, 36, ringT + outThickness * 2f);
            dl.AddCircle(pt, r, barCol, 36, ringT);
        }

        void DrawBar(NumVec2 min, NumVec2 max)
        {
            if (cfg.OutlineEnabled)
                dl.AddRectFilled(min - new NumVec2(outThickness, outThickness), max + new NumVec2(outThickness, outThickness), outlineCol);
            dl.AddRectFilled(min, max, barCol);
        }

        if (string.Equals(shape, "Square", StringComparison.OrdinalIgnoreCase) && drawBars)
        {
            float boxR = gap + len * 0.75f;
            if (cfg.HorizontalLinesEnabled)
            {
                DrawBar(new NumVec2(pt.X - boxR, pt.Y - boxR - halfT), new NumVec2(pt.X + boxR, pt.Y - boxR + halfT));
                DrawBar(new NumVec2(pt.X - boxR, pt.Y + boxR - halfT), new NumVec2(pt.X + boxR, pt.Y + boxR + halfT));
            }
            if (cfg.VerticalLinesEnabled)
            {
                DrawBar(new NumVec2(pt.X - boxR - halfT, pt.Y - boxR), new NumVec2(pt.X - boxR + halfT, pt.Y + boxR));
                DrawBar(new NumVec2(pt.X + boxR - halfT, pt.Y - boxR), new NumVec2(pt.X + boxR + halfT, pt.Y + boxR));
            }
        }
        else if (string.Equals(shape, "Chevron", StringComparison.OrdinalIgnoreCase) && drawBars)
        {
            float span = MathF.Max(4f, (gap + len) * 0.9f);
            float apexY = pt.Y + gap * 0.45f;
            float legBottomY = apexY + span * 0.85f;
            var left = new NumVec2(pt.X - span, legBottomY);
            var apex = new NumVec2(pt.X, apexY);
            var right = new NumVec2(pt.X + span, legBottomY);
            if (cfg.OutlineEnabled)
            {
                dl.AddLine(left, apex, outlineCol, thick + outThickness * 2f);
                dl.AddLine(apex, right, outlineCol, thick + outThickness * 2f);
            }
            dl.AddLine(left, apex, barCol, thick);
            dl.AddLine(apex, right, barCol, thick);
        }
        else if (drawBars)
        {
            bool isTShape = string.Equals(shape, "T-Shape", StringComparison.OrdinalIgnoreCase);
            if (cfg.VerticalLinesEnabled)
            {
                if (!isTShape)
                    DrawBar(new NumVec2(pt.X - halfT, pt.Y - gap - len), new NumVec2(pt.X + halfT, pt.Y - gap));
                DrawBar(new NumVec2(pt.X - halfT, pt.Y + gap), new NumVec2(pt.X + halfT, pt.Y + gap + len));
            }
            if (cfg.HorizontalLinesEnabled)
            {
                DrawBar(new NumVec2(pt.X - gap - len, pt.Y - halfT), new NumVec2(pt.X - gap, pt.Y + halfT));
                DrawBar(new NumVec2(pt.X + gap, pt.Y - halfT), new NumVec2(pt.X + gap + len, pt.Y + halfT));
            }
        }

        bool drawDot = cfg.DotEnabled || string.Equals(shape, "Dot", StringComparison.OrdinalIgnoreCase);
        if (drawDot)
        {
            float r = MathF.Max(1.1f, cfg.DotSize * 0.5f * scale);
            if (cfg.OutlineEnabled)
                dl.AddCircleFilled(pt, r + outThickness, outlineCol, 18);
            dl.AddCircleFilled(pt, r, dotCol, 18);
        }

        if (cfg.HitmarkerEnabled && hitmarkerActive)
        {
            uint hitCol = ImGui.GetColorU32(new NumVec4(0.97f, 0.44f, 0.44f, alpha));
            dl.AddLine(pt + new NumVec2(-11f, -11f), pt + new NumVec2(-5f, -5f), hitCol, 2f);
            dl.AddLine(pt + new NumVec2(11f, -11f), pt + new NumVec2(5f, -5f), hitCol, 2f);
            dl.AddLine(pt + new NumVec2(-11f, 11f), pt + new NumVec2(-5f, 5f), hitCol, 2f);
            dl.AddLine(pt + new NumVec2(11f, 11f), pt + new NumVec2(5f, 5f), hitCol, 2f);
        }
    }

    public void Dispose()
    {
        _sphereMesh.Dispose();
        _ringMesh.Dispose();
        _boxMesh.Dispose();
        _floorMesh.Dispose();
        _targetShader.Dispose();
        _arenaShader.Dispose();
    }
}
