using ImGuiNET;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using ORBAIM.Core;
using ORBAIM.Scenarios;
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
        => Render(
            engine,
            width,
            height,
            fovDegrees,
            graphicsQuality,
            accentPreset,
            ArenaMapCatalog.All[0],
            new WeaponViewmodelSettings(),
            default);

    public void Render(
        TrainingEngine engine,
        int width,
        int height,
        float fovDegrees,
        string graphicsQuality,
        string accentPreset,
        ArenaMapDefinition map,
        WeaponViewmodelSettings weaponSettings,
        AdsFrameOutput adsState)
    {
        GL.Enable(EnableCap.DepthTest);
        GL.Enable(EnableCap.CullFace);

        float aspect = width / (float)Math.Max(1, height);
        var proj = Matrix4.CreatePerspectiveFieldOfView(MathHelper.DegreesToRadians(Math.Clamp(fovDegrees, 30f, 125f)), aspect, 0.1f, 180f);
        var camPos = new Vector3(0f, 1.75f, 0f);
        var lookDir = engine.GetLookDirection();
        var view = Matrix4.LookAt(camPos, camPos + lookDir, Vector3.UnitY);

        Vector3 userAccent = accentPreset switch
        {
            "Blue" => new Vector3(0.23f, 0.51f, 0.96f),
            "Violet" => new Vector3(0.55f, 0.36f, 0.96f),
            _ => new Vector3(0.39f, 0.40f, 0.95f)
        };
        Vector3 gridAccent = map.UseAccentOverride ? map.AccentOverride : userAccent;

        // 1. Tactical Arena Floor
        _arenaShader.Use();
        _arenaShader.SetMatrix4("uModel", Matrix4.Identity);
        _arenaShader.SetMatrix4("uView", view);
        _arenaShader.SetMatrix4("uProjection", proj);
        _arenaShader.SetVector3("uSurfaceColor", map.FloorColor);
        _arenaShader.SetVector3("uGridColor", gridAccent);
        _arenaShader.SetFloat("uGridScale", map.GridScale);
        _arenaShader.SetVector3("uCameraPos", camPos);
        _floorMesh.Draw();

        // 2. Map-Specific Architecture (Medium / High quality; target lane stays completely clear)
        _targetShader.Use();
        _targetShader.SetMatrix4("uView", view);
        _targetShader.SetMatrix4("uProjection", proj);
        _targetShader.SetVector3("uCameraPos", camPos);
        _targetShader.SetVector3("uLightDir", new Vector3(-0.35f, -0.85f, -0.45f));

        if (!string.Equals(graphicsQuality, "Low", StringComparison.OrdinalIgnoreCase))
        {
            bool isHigh = string.Equals(graphicsQuality, "High", StringComparison.OrdinalIgnoreCase);
            RenderMapEnvironment(map, gridAccent, isHigh);
        }

        // 3. Composite 3D Targets (Orbs + Humanoid Tactical Bots)
        foreach (var target in engine.ActiveTargets)
        {
            if (!target.Active) continue;

            float hpRatio = target.MaxHealth > 0f ? Math.Clamp(target.Health / target.MaxHealth, 0f, 1f) : 1f;

            if (target.VisualKind == TargetVisualKind.Bot)
            {
                DrawTacticalBot(target, hpRatio, gridAccent);
            }
            else
            {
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

        // 5. First-Person 3D Weapon Viewmodel (Assault Rifle / Sniper Rifle)
        if (weaponSettings.ShowWeapon && weaponSettings.WeaponKind != TrainingWeaponKind.None)
        {
            DrawWeaponViewmodel(engine, aspect, weaponSettings, adsState, gridAccent);
        }

        GL.Disable(EnableCap.CullFace);
    }

    private void DrawBoxPart(Vector3 pos, Vector3 scale, Vector3 baseColor, Vector3 emissive, float flash = 0f)
    {
        _targetShader.SetMatrix4("uModel", Matrix4.CreateScale(scale) * Matrix4.CreateTranslation(pos));
        _targetShader.SetVector3("uBaseColor", baseColor);
        _targetShader.SetVector3("uEmissiveColor", emissive);
        _targetShader.SetFloat("uHitFlash", flash);
        _boxMesh.Draw();
    }

    private void RenderMapEnvironment(ArenaMapDefinition map, Vector3 gridAccent, bool isHigh)
    {
        switch (map.Id)
        {
            case ArenaMapId.CobaltBunker:
                // Heavy armored range wall & recessed blast doors
                DrawBoxPart(new Vector3(0f, 4.5f, -29.0f), new Vector3(32f, 9f, 0.8f), map.WallColor, gridAccent * 0.25f);
                DrawBoxPart(new Vector3(0f, 8.6f, -15.0f), new Vector3(26f, 0.7f, 1.4f), map.WallColor * 1.1f, gridAccent * 0.35f);
                DrawBoxPart(new Vector3(0f, 8.6f, -24.0f), new Vector3(26f, 0.7f, 1.4f), map.WallColor * 1.1f, gridAccent * 0.35f);
                for (int side = -1; side <= 1; side += 2)
                {
                    DrawBoxPart(new Vector3(side * 12.8f, 4.3f, -15.0f), new Vector3(1.1f, 8.6f, 1.6f), map.WallColor, gridAccent * 0.3f);
                    DrawBoxPart(new Vector3(side * 12.8f, 4.3f, -24.0f), new Vector3(1.1f, 8.6f, 1.6f), map.WallColor, gridAccent * 0.3f);
                    // Side concrete barriers & supply crates outside target lane
                    DrawBoxPart(new Vector3(side * 11.4f, 0.9f, -9.0f), new Vector3(1.8f, 1.8f, 3.2f), map.WallColor * 1.15f, gridAccent * 0.2f);
                    DrawBoxPart(new Vector3(side * 12.2f, 0.7f, -19.5f), new Vector3(1.5f, 1.4f, 2.0f), map.WallColor * 1.25f, gridAccent * 0.2f);
                    if (isHigh)
                    {
                        DrawBoxPart(new Vector3(side * 12.1f, 4.3f, -15.0f), new Vector3(0.08f, 7.2f, 0.15f), new Vector3(0.8f, 0.95f, 1f), gridAccent, 0.7f);
                        DrawBoxPart(new Vector3(side * 12.1f, 4.3f, -24.0f), new Vector3(0.08f, 7.2f, 0.15f), new Vector3(0.8f, 0.95f, 1f), gridAccent, 0.7f);
                    }
                }
                break;

            case ArenaMapId.HeliosOverpass:
                // Open skyline overpass deck: low guardrails, horizon towers, & suspended steel trusses
                DrawBoxPart(new Vector3(0f, 0.65f, -28.5f), new Vector3(34f, 1.3f, 0.9f), map.WallColor, gridAccent * 0.55f);
                DrawBoxPart(new Vector3(0f, 1.45f, -28.5f), new Vector3(34f, 0.14f, 0.25f), new Vector3(1f, 0.85f, 0.55f), gridAccent, 0.65f);
                for (int side = -1; side <= 1; side += 2)
                {
                    DrawBoxPart(new Vector3(side * 13.5f, 0.65f, -14f), new Vector3(0.6f, 1.3f, 28f), map.WallColor, gridAccent * 0.35f);
                    // Horizon industrial towers far behind target wall
                    DrawBoxPart(new Vector3(side * 11.5f, 6.5f, -31.5f), new Vector3(2.8f, 13f, 2.8f), map.WallColor * 0.9f, gridAccent * 0.25f);
                    DrawBoxPart(new Vector3(side * 5.8f, 8.2f, -33.5f), new Vector3(2.2f, 16.4f, 2.2f), map.WallColor * 0.8f, gridAccent * 0.22f);
                    // Overhead gantry arms
                    DrawBoxPart(new Vector3(side * 12.8f, 5.2f, -18f), new Vector3(0.8f, 10.4f, 0.8f), map.WallColor * 1.1f, gridAccent * 0.3f);
                    if (isHigh)
                    {
                        DrawBoxPart(new Vector3(side * 11.5f, 12.5f, -30.0f), new Vector3(2.2f, 0.18f, 0.12f), new Vector3(1f, 0.85f, 0.5f), gridAccent, 0.8f);
                        DrawBoxPart(new Vector3(side * 12.8f, 7.6f, -18f), new Vector3(0.10f, 4.0f, 0.10f), new Vector3(1f, 0.85f, 0.5f), gridAccent, 0.7f);
                    }
                }
                DrawBoxPart(new Vector3(0f, 10.0f, -18f), new Vector3(26.4f, 0.55f, 0.8f), map.WallColor, gridAccent * 0.45f);
                break;

            case ArenaMapId.CyberRange:
                // Holo-grid canyon with floating prism frames and glowing floor rails
                DrawBoxPart(new Vector3(0f, 4.4f, -29.5f), new Vector3(30f, 8.8f, 0.35f), map.WallColor * 0.8f, gridAccent * 0.45f);
                DrawBoxPart(new Vector3(0f, 8.7f, -29.3f), new Vector3(28f, 0.18f, 0.2f), new Vector3(0.75f, 1f, 0.95f), gridAccent, 0.75f);
                for (int i = 0; i < 3; i++)
                {
                    float zDepth = -9f - i * 8f;
                    float spanX = 11.4f + i * 1.1f;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        DrawBoxPart(new Vector3(side * spanX, 3.8f, zDepth), new Vector3(0.35f, 7.6f, 0.35f), map.WallColor, gridAccent * 0.85f, isHigh ? 0.45f : 0f);
                        DrawBoxPart(new Vector3(side * (spanX - 0.5f), 0.12f, zDepth), new Vector3(1.4f, 0.24f, 4.5f), map.WallColor, gridAccent * 0.65f, 0.35f);
                    }
                    if (isHigh)
                    {
                        DrawBoxPart(new Vector3(0f, 7.6f, zDepth), new Vector3(spanX * 2f, 0.14f, 0.14f), new Vector3(0.6f, 1f, 0.9f), gridAccent, 0.75f);
                    }
                }
                break;

            case ArenaMapId.MonolithCourtyard:
                // Brutalist stepped temple walls & crimson-accented monolith columns
                DrawBoxPart(new Vector3(0f, 4.8f, -28.0f), new Vector3(28f, 9.6f, 0.8f), map.WallColor, gridAccent * 0.22f);
                DrawBoxPart(new Vector3(0f, 0.55f, -26.8f), new Vector3(24f, 1.1f, 1.8f), map.WallColor * 1.12f, gridAccent * 0.18f);
                float[] colZ = [-10f, -17f, -24f];
                foreach (float cz in colZ)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float cx = side * 11.8f;
                        DrawBoxPart(new Vector3(cx, 4.2f, cz), new Vector3(1.6f, 8.4f, 1.6f), map.WallColor * 1.08f, gridAccent * 0.22f);
                        DrawBoxPart(new Vector3(cx, 0.5f, cz), new Vector3(2.2f, 1.0f, 2.2f), map.WallColor * 1.18f, gridAccent * 0.18f);
                        if (isHigh)
                        {
                            DrawBoxPart(new Vector3(cx - side * 0.83f, 4.5f, cz), new Vector3(0.08f, 6.2f, 0.22f), new Vector3(1f, 0.7f, 0.75f), gridAccent, 0.75f);
                        }
                    }
                }
                if (isHigh)
                {
                    DrawBoxPart(new Vector3(0f, 7.2f, -27.4f), new Vector3(12f, 0.22f, 0.2f), new Vector3(1f, 0.72f, 0.78f), gridAccent, 0.7f);
                }
                break;

            default:
                // Obsidian Grid (Classic Default)
                DrawBoxPart(new Vector3(0f, 4f, -26.5f), new Vector3(26f, 8f, 0.5f), map.WallColor, gridAccent * 0.35f);
                foreach (var p in Pillars)
                {
                    DrawBoxPart(p.Position, p.Scale, new Vector3(0.08f, 0.10f, 0.15f), gridAccent * 0.2f);
                    if (isHigh)
                    {
                        var stripOffset = p.StripSideSign == 0f
                            ? new Vector3(0f, 0f, 0.47f)
                            : new Vector3(p.StripSideSign * 0.46f, 0f, 0f);
                        var stripScale = p.StripSideSign == 0f
                            ? new Vector3(0.09f, 5.2f, 0.05f)
                            : new Vector3(0.05f, 5.2f, 0.09f);
                        DrawBoxPart(p.Position + stripOffset, stripScale, new Vector3(0.75f, 0.80f, 1.0f), gridAccent, 0.65f);
                    }
                }
                break;
        }
    }

    private void DrawWeaponViewmodel(
        TrainingEngine engine,
        float aspect,
        WeaponViewmodelSettings weaponSettings,
        AdsFrameOutput adsState,
        Vector3 gridAccent)
    {
        GL.Clear(ClearBufferMask.DepthBufferBit);
        GL.Disable(EnableCap.CullFace);

        var vmProj = Matrix4.CreatePerspectiveFieldOfView(MathHelper.DegreesToRadians(60f), aspect, 0.04f, 12f);
        _targetShader.Use();
        _targetShader.SetMatrix4("uView", Matrix4.Identity);
        _targetShader.SetMatrix4("uProjection", vmProj);
        _targetShader.SetVector3("uCameraPos", Vector3.Zero);
        _targetShader.SetVector3("uLightDir", new Vector3(-0.3f, -0.75f, -0.6f));

        float mirrorX = weaponSettings.LeftHanded ? -1f : 1f;
        float ads = Math.Clamp(adsState.BlendFactor, 0f, 1f);
        float swayScale = 1f - ads * 0.72f;
        float t = engine.AmbientTimeSeconds;
        float swayX = MathF.Sin(t * 1.9f) * 0.0045f * swayScale;
        float swayY = MathF.Cos(t * 3.1f) * 0.0030f * swayScale;

        bool isSniper = weaponSettings.WeaponKind == TrainingWeaponKind.Sniper;
        float recoilMax = isSniper ? 0.28f : (engine.ActiveConfig.IsTrackingMode ? 0.085f : 0.14f);
        float recoilProgress = Math.Clamp(engine.WeaponRecoilTimer / MathF.Max(0.01f, recoilMax), 0f, 1f);
        float kickZ = recoilProgress * (isSniper ? 0.085f : 0.038f);
        float kickPitch = recoilProgress * (isSniper ? 0.11f : 0.042f);

        // Hipfire -> ADS root transform in camera view space (-Z is forward)
        Vector3 hipOffset = isSniper
            ? new Vector3(0.28f * mirrorX, -0.23f, -0.54f)
            : new Vector3(0.26f * mirrorX, -0.21f, -0.52f);
        Vector3 adsOffset = isSniper
            ? new Vector3(0.02f * mirrorX, -0.175f, -0.44f)
            : new Vector3(0.03f * mirrorX, -0.135f, -0.42f);

        Vector3 rootPos = Vector3.Lerp(hipOffset, adsOffset, ads) + new Vector3(swayX, swayY, kickZ);
        float hipCant = -0.05f * mirrorX * (1f - ads);
        var rootMat =
            Matrix4.CreateRotationX(kickPitch) *
            Matrix4.CreateRotationY(hipCant) *
            Matrix4.CreateTranslation(rootPos);

        void DrawPart(Vector3 localPos, Vector3 localScale, Vector3 color, Vector3 emissive, float flash = 0f, float rotX = 0f)
        {
            Vector3 p = new(localPos.X * mirrorX, localPos.Y, localPos.Z);
            var local =
                Matrix4.CreateScale(localScale) *
                (rotX != 0f ? Matrix4.CreateRotationX(rotX) : Matrix4.Identity) *
                Matrix4.CreateTranslation(p);
            _targetShader.SetMatrix4("uModel", local * rootMat);
            _targetShader.SetVector3("uBaseColor", color);
            _targetShader.SetVector3("uEmissiveColor", emissive);
            _targetShader.SetFloat("uHitFlash", flash);
            _boxMesh.Draw();
        }

        void DrawSpherePart(Vector3 localPos, Vector3 localScale, Vector3 color, Vector3 emissive, float flash = 0f)
        {
            Vector3 p = new(localPos.X * mirrorX, localPos.Y, localPos.Z);
            var local = Matrix4.CreateScale(localScale) * Matrix4.CreateTranslation(p);
            _targetShader.SetMatrix4("uModel", local * rootMat);
            _targetShader.SetVector3("uBaseColor", color);
            _targetShader.SetVector3("uEmissiveColor", emissive);
            _targetShader.SetFloat("uHitFlash", flash);
            _sphereMesh.Draw();
        }

        Vector3 receiverDark = new(0.11f, 0.13f, 0.18f);
        Vector3 polymerSlate = new(0.16f, 0.19f, 0.25f);
        Vector3 barrelSteel = new(0.24f, 0.28f, 0.35f);
        Vector3 opticGlass = new(0.22f, 0.78f, 0.98f);

        if (isSniper)
        {
            // Precision Bolt-Action Sniper Rifle
            DrawPart(new Vector3(0f, -0.010f, 0.04f), new Vector3(0.056f, 0.072f, 0.36f), receiverDark, gridAccent * 0.22f); // Receiver
            DrawPart(new Vector3(0f, -0.032f, 0.25f), new Vector3(0.044f, 0.090f, 0.18f), polymerSlate, gridAccent * 0.12f); // Stock body
            DrawPart(new Vector3(0f, -0.035f, -0.18f), new Vector3(0.050f, 0.048f, 0.24f), polymerSlate, gridAccent * 0.18f); // Forend chassis
            DrawPart(new Vector3(0f, -0.088f, 0.01f), new Vector3(0.036f, 0.090f, 0.072f), receiverDark, gridAccent * 0.10f); // Box mag
            DrawPart(new Vector3(0f, -0.095f, 0.14f), new Vector3(0.034f, 0.095f, 0.045f), polymerSlate, gridAccent * 0.10f, rotX: 0.28f); // Grip
            DrawPart(new Vector3(0f, 0.004f, -0.45f), new Vector3(0.024f, 0.024f, 0.48f), barrelSteel, gridAccent * 0.14f); // Long fluted barrel
            DrawPart(new Vector3(0f, 0.004f, -0.71f), new Vector3(0.038f, 0.038f, 0.085f), receiverDark, gridAccent * 0.45f); // Muzzle brake / suppressor collar
            // Bolt handle assembly (animates back cleanly during recoil)
            float boltPull = MathF.Sin(recoilProgress * MathF.PI) * 0.055f;
            DrawPart(new Vector3(0.042f, 0.012f, 0.05f + boltPull), new Vector3(0.046f, 0.014f, 0.018f), barrelSteel, gridAccent * 0.25f);
            DrawSpherePart(new Vector3(0.068f, 0.005f, 0.05f + boltPull), new Vector3(0.015f, 0.015f, 0.015f), barrelSteel, gridAccent * 0.35f);
            // Elevated tactical scope mount & multi-stage optical scope
            DrawPart(new Vector3(0f, 0.038f, 0.02f), new Vector3(0.032f, 0.024f, 0.20f), receiverDark, gridAccent * 0.28f);
            DrawPart(new Vector3(0f, 0.066f, -0.03f), new Vector3(0.044f, 0.044f, 0.26f), new Vector3(0.09f, 0.11f, 0.15f), gridAccent * 0.32f);
            DrawPart(new Vector3(0f, 0.066f, -0.17f), new Vector3(0.058f, 0.058f, 0.075f), new Vector3(0.09f, 0.11f, 0.15f), gridAccent * 0.38f);
            DrawPart(new Vector3(0f, 0.066f, 0.10f), new Vector3(0.052f, 0.052f, 0.045f), receiverDark, gridAccent * 0.30f);
            DrawSpherePart(new Vector3(0f, 0.066f, 0.122f), new Vector3(0.020f, 0.020f, 0.008f), opticGlass, gridAccent * 1.4f, 0.45f);
            // Muzzle flash on shot
            if (recoilProgress > 0.72f)
            {
                DrawSpherePart(new Vector3(0f, 0.004f, -0.78f), new Vector3(0.065f, 0.065f, 0.11f), new Vector3(1.0f, 0.88f, 0.55f), gridAccent * 1.8f, 1.0f);
            }
        }
        else
        {
            // Modular Esports Assault Rifle
            DrawPart(new Vector3(0f, -0.008f, 0.03f), new Vector3(0.054f, 0.068f, 0.30f), receiverDark, gridAccent * 0.24f); // Upper + lower receiver
            DrawPart(new Vector3(0f, -0.004f, -0.22f), new Vector3(0.046f, 0.052f, 0.24f), polymerSlate, gridAccent * 0.32f); // M-LOK handguard
            DrawPart(new Vector3(0f, 0.002f, -0.40f), new Vector3(0.022f, 0.022f, 0.18f), barrelSteel, gridAccent * 0.16f); // Barrel
            DrawPart(new Vector3(0f, 0.002f, -0.49f), new Vector3(0.032f, 0.032f, 0.055f), receiverDark, gridAccent * 0.50f); // Compensator
            DrawPart(new Vector3(0f, 0.022f, -0.18f), new Vector3(0.007f, 0.008f, 0.26f), new Vector3(0.75f, 0.88f, 1f), gridAccent * 1.25f, 0.55f); // Accent rail strip
            DrawPart(new Vector3(0f, -0.022f, 0.23f), new Vector3(0.042f, 0.082f, 0.16f), polymerSlate, gridAccent * 0.12f); // Buttstock
            DrawPart(new Vector3(0f, -0.095f, -0.02f), new Vector3(0.032f, 0.115f, 0.058f), polymerSlate, gridAccent * 0.15f, rotX: -0.20f); // Angled magazine
            DrawPart(new Vector3(0f, -0.088f, 0.12f), new Vector3(0.032f, 0.090f, 0.042f), receiverDark, gridAccent * 0.10f, rotX: 0.26f); // Pistol grip
            // Holographic Reflex Sight
            DrawPart(new Vector3(0f, 0.044f, 0.01f), new Vector3(0.044f, 0.034f, 0.082f), receiverDark, gridAccent * 0.45f);
            DrawPart(new Vector3(-0.020f, 0.062f, 0.01f), new Vector3(0.006f, 0.028f, 0.068f), polymerSlate, gridAccent * 0.4f);
            DrawPart(new Vector3(0.020f, 0.062f, 0.01f), new Vector3(0.006f, 0.028f, 0.068f), polymerSlate, gridAccent * 0.4f);
            DrawPart(new Vector3(0f, 0.075f, 0.01f), new Vector3(0.044f, 0.006f, 0.068f), polymerSlate, gridAccent * 0.4f);
            DrawSpherePart(new Vector3(0f, 0.060f, 0.01f), new Vector3(0.0045f, 0.0045f, 0.0045f), opticGlass, gridAccent * 1.8f, 0.9f);
            // Muzzle flash
            if (recoilProgress > 0.62f)
            {
                DrawSpherePart(new Vector3(0f, 0.002f, -0.54f), new Vector3(0.052f, 0.052f, 0.085f), new Vector3(1.0f, 0.88f, 0.55f), gridAccent * 1.8f, 1.0f);
            }
        }
    }

    private void DrawTacticalBot(TargetEntity target, float hpRatio, Vector3 gridAccent)
    {
        float r = target.Radius;
        float stride = MathF.Abs(target.Velocity.X) > 0.1f ? MathF.Sin(target.StridePhase) * (r * 0.18f) : 0f;

        Vector3 armorColor = hpRatio < 0.35f
            ? new Vector3(0.88f, 0.34f, 0.42f)
            : (hpRatio < 0.68f ? new Vector3(0.92f, 0.65f, 0.28f) : new Vector3(0.24f, 0.34f, 0.62f));
        Vector3 darkLimb = new(0.11f, 0.15f, 0.24f);
        Vector3 headColor = target.LastHitWasHeadshot && target.HitFlash > 0.1f
            ? new Vector3(1.00f, 0.84f, 0.32f)
            : new Vector3(0.84f, 0.90f, 1.00f);

        // Torso armor
        var torsoModel = Matrix4.CreateScale(r * 1.10f, r * 1.35f, r * 0.64f) * Matrix4.CreateTranslation(target.Position);
        _targetShader.SetMatrix4("uModel", torsoModel);
        _targetShader.SetVector3("uBaseColor", armorColor);
        _targetShader.SetVector3("uEmissiveColor", gridAccent * 0.75f);
        _targetShader.SetFloat("uHitFlash", target.HitFlash);
        _boxMesh.Draw();

        // Glowing chest plate core
        var coreModel = Matrix4.CreateScale(r * 0.48f, r * 0.48f, r * 0.12f) *
                        Matrix4.CreateTranslation(target.Position + new Vector3(0f, r * 0.12f, r * 0.33f));
        _targetShader.SetMatrix4("uModel", coreModel);
        _targetShader.SetVector3("uBaseColor", new Vector3(0.32f, 0.82f, 1.0f));
        _targetShader.SetVector3("uEmissiveColor", gridAccent * 1.4f);
        _targetShader.SetFloat("uHitFlash", MathF.Max(0.25f, target.HitFlash));
        _boxMesh.Draw();

        // Left & Right Arms
        for (int side = -1; side <= 1; side += 2)
        {
            var armPos = target.Position + new Vector3(side * r * 0.74f, -r * 0.06f, side * stride * 0.5f);
            var armModel = Matrix4.CreateScale(r * 0.32f, r * 1.15f, r * 0.34f) * Matrix4.CreateTranslation(armPos);
            _targetShader.SetMatrix4("uModel", armModel);
            _targetShader.SetVector3("uBaseColor", darkLimb);
            _targetShader.SetVector3("uEmissiveColor", gridAccent * 0.25f);
            _targetShader.SetFloat("uHitFlash", target.HitFlash * 0.5f);
            _boxMesh.Draw();
        }

        // Left & Right Legs with gentle stride
        for (int side = -1; side <= 1; side += 2)
        {
            var legPos = target.Position + new Vector3(side * r * 0.30f, -r * 1.24f, -side * stride);
            var legModel = Matrix4.CreateScale(r * 0.36f, r * 1.20f, r * 0.38f) * Matrix4.CreateTranslation(legPos);
            _targetShader.SetMatrix4("uModel", legModel);
            _targetShader.SetVector3("uBaseColor", darkLimb);
            _targetShader.SetVector3("uEmissiveColor", gridAccent * 0.2f);
            _targetShader.SetFloat("uHitFlash", target.HitFlash * 0.4f);
            _boxMesh.Draw();
        }

        // Head Sphere & Precision Visor
        var headPos = TrainingEngine.GetBotHeadCenter(target);
        float headR = TrainingEngine.GetBotHeadRadius(target);
        var headModel = Matrix4.CreateScale(headR) * Matrix4.CreateTranslation(headPos);
        _targetShader.SetMatrix4("uModel", headModel);
        _targetShader.SetVector3("uBaseColor", headColor);
        _targetShader.SetVector3("uEmissiveColor", new Vector3(0.45f, 0.78f, 1.0f));
        _targetShader.SetFloat("uHitFlash", target.HitFlash);
        _sphereMesh.Draw();

        var visorModel = Matrix4.CreateScale(headR * 1.35f, headR * 0.38f, headR * 0.35f) *
                         Matrix4.CreateTranslation(headPos + new Vector3(0f, headR * 0.06f, headR * 0.78f));
        _targetShader.SetMatrix4("uModel", visorModel);
        _targetShader.SetVector3("uBaseColor", new Vector3(0.98f, 0.78f, 0.28f));
        _targetShader.SetVector3("uEmissiveColor", new Vector3(0.98f, 0.78f, 0.28f));
        _targetShader.SetFloat("uHitFlash", MathF.Max(0.45f, target.HitFlash));
        _boxMesh.Draw();
    }

    public static bool TryProjectWorldToScreen(
        Vector3 worldPos,
        TrainingEngine engine,
        int width,
        int height,
        float fovDegrees,
        out NumVec2 screenPos)
    {
        float aspect = width / (float)Math.Max(1, height);
        var proj = Matrix4.CreatePerspectiveFieldOfView(
            MathHelper.DegreesToRadians(Math.Clamp(fovDegrees, 30f, 125f)),
            aspect,
            0.1f,
            180f);
        var camPos = new Vector3(0f, 1.75f, 0f);
        var view = Matrix4.LookAt(camPos, camPos + engine.GetLookDirection(), Vector3.UnitY);

        var clip = new Vector4(worldPos, 1f) * view * proj;
        if (clip.W <= 0.05f)
        {
            screenPos = NumVec2.Zero;
            return false;
        }

        float invW = 1f / clip.W;
        float ndcX = clip.X * invW;
        float ndcY = clip.Y * invW;
        if (ndcX < -1.15f || ndcX > 1.15f || ndcY < -1.15f || ndcY > 1.15f)
        {
            screenPos = NumVec2.Zero;
            return false;
        }

        screenPos = new NumVec2(
            (ndcX * 0.5f + 0.5f) * width,
            (0.5f - ndcY * 0.5f) * height);
        return true;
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
