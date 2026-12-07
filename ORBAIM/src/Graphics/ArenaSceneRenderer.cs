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
    private readonly ShaderProgram _skyShader;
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
        _skyShader = new ShaderProgram(Path.Combine(shaderRoot, "sky.vert"), Path.Combine(shaderRoot, "sky.frag"));
        _targetShader = new ShaderProgram(Path.Combine(shaderRoot, "target.vert"), Path.Combine(shaderRoot, "target.frag"));
        _arenaShader = new ShaderProgram(Path.Combine(shaderRoot, "arena.vert"), Path.Combine(shaderRoot, "arena.frag"));
        _sphereMesh = MeshBuffer.CreateSphere();
        _ringMesh = MeshBuffer.CreateTorus();
        _boxMesh = MeshBuffer.CreateBox();
        _floorMesh = MeshBuffer.CreatePlane(52f, 52f);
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
        float aspect = width / (float)Math.Max(1, height);
        float totalFov = Math.Clamp(fovDegrees + engine.SlideFovBoost * (1f - adsState.BlendFactor * 0.6f), 30f, 128f);
        var proj = Matrix4.CreatePerspectiveFieldOfView(MathHelper.DegreesToRadians(totalFov), aspect, 0.1f, 200f);
        var camPos = engine.GetCameraPosition();
        var lookDir = engine.GetLookDirection();
        var view = Matrix4.LookAt(camPos, camPos + lookDir, Vector3.UnitY) *
                   (MathF.Abs(engine.CameraRollRadians) > 0.0005f
                       ? Matrix4.CreateRotationZ(engine.CameraRollRadians)
                       : Matrix4.Identity);

        Vector3 userAccent = accentPreset switch
        {
            "Blue" => new Vector3(0.23f, 0.51f, 0.96f),
            "Violet" => new Vector3(0.55f, 0.36f, 0.96f),
            _ => new Vector3(0.39f, 0.40f, 0.95f)
        };
        Vector3 gridAccent = map.UseAccentOverride ? map.AccentOverride : userAccent;

        // 0. Atmospheric Sky Dome
        GL.Disable(EnableCap.DepthTest);
        GL.DepthMask(false);
        GL.Disable(EnableCap.CullFace);
        _skyShader.Use();
        _skyShader.SetMatrix4("uModel", Matrix4.CreateScale(95f) * Matrix4.CreateTranslation(camPos));
        _skyShader.SetMatrix4("uView", view);
        _skyShader.SetMatrix4("uProjection", proj);
        _skyShader.SetVector3("uSkyTopColor", map.SkyTopColor);
        _skyShader.SetVector3("uSkyHorizonColor", map.SkyHorizonColor);
        _skyShader.SetVector3("uSunGlowColor", map.SunGlowColor);
        _skyShader.SetVector3("uLightDir", map.LightDirection);
        _sphereMesh.Draw();

        GL.DepthMask(true);
        GL.Enable(EnableCap.DepthTest);
        GL.Enable(EnableCap.CullFace);

        // 1. Tactical Arena Floor with Map Lighting & Fog
        _arenaShader.Use();
        _arenaShader.SetMatrix4("uModel", Matrix4.Identity);
        _arenaShader.SetMatrix4("uView", view);
        _arenaShader.SetMatrix4("uProjection", proj);
        _arenaShader.SetVector3("uSurfaceColor", map.FloorColor);
        _arenaShader.SetVector3("uGridColor", gridAccent);
        _arenaShader.SetFloat("uGridScale", map.GridScale);
        _arenaShader.SetVector3("uCameraPos", camPos);
        _arenaShader.SetVector3("uFogColor", map.FogColor);
        _arenaShader.SetVector3("uAmbientColor", map.AmbientColor);
        _arenaShader.SetVector3("uLightDir", map.LightDirection);
        _arenaShader.SetVector3("uLightColor", map.LightColor);
        _arenaShader.SetFloat("uAmbientStrength", map.AmbientStrength);
        _floorMesh.Draw();

        // 2. Map-Specific Architecture + Combat Arena Cover
        _targetShader.Use();
        _targetShader.SetMatrix4("uView", view);
        _targetShader.SetMatrix4("uProjection", proj);
        _targetShader.SetVector3("uCameraPos", camPos);
        _targetShader.SetVector3("uLightDir", map.LightDirection);
        _targetShader.SetVector3("uAmbientColor", map.AmbientColor);
        _targetShader.SetVector3("uLightColor", map.LightColor);
        _targetShader.SetVector3("uFogColor", map.FogColor);
        _targetShader.SetFloat("uAmbientStrength", map.AmbientStrength);

        bool isHigh = string.Equals(graphicsQuality, "High", StringComparison.OrdinalIgnoreCase);
        RenderMapEnvironment(map, gridAccent, isHigh, engine.ActiveConfig.IsMovementCombatMode);

        if (engine.ActiveConfig.IsMovementCombatMode)
        {
            RenderCombatCoverAndBounds(map, gridAccent);
        }

        // 3. Composite 3D Targets (Orbs + 360° Humanoid Tactical Bots)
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

        // 4. Incoming Enemy Tracer Projectiles (Tactical Slide & Combat)
        foreach (var projBolt in engine.EnemyProjectiles)
        {
            if (!projBolt.Active || projBolt.Velocity.LengthSquared < 0.01f) continue;

            Vector3 fwd = Vector3.Normalize(projBolt.Velocity);
            Vector3 upRef = MathF.Abs(fwd.Y) > 0.92f ? Vector3.UnitX : Vector3.UnitY;
            Vector3 right = Vector3.Normalize(Vector3.Cross(upRef, fwd));
            Vector3 up = Vector3.Cross(fwd, right);

            const float w = 0.065f;
            const float len = 0.62f;
            var boltModel = new Matrix4(
                right.X * w, right.Y * w, right.Z * w, 0f,
                up.X * w, up.Y * w, up.Z * w, 0f,
                fwd.X * len, fwd.Y * len, fwd.Z * len, 0f,
                projBolt.Position.X, projBolt.Position.Y, projBolt.Position.Z, 1f);

            _targetShader.SetMatrix4("uModel", boltModel);
            _targetShader.SetVector3("uBaseColor", new Vector3(1.0f, 0.35f, 0.22f));
            _targetShader.SetVector3("uEmissiveColor", new Vector3(1.0f, 0.52f, 0.18f));
            _targetShader.SetFloat("uHitFlash", 0.72f);
            _boxMesh.Draw();
        }

        // 5. Pooled Hit Spark Particles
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

        // 6. First-Person 3D Weapon Viewmodel (Auto-matched or Manual)
        TrainingWeaponKind resolvedWeapon = WeaponCatalog.ResolveForScenario(engine.ActiveConfig, weaponSettings);
        if (resolvedWeapon != TrainingWeaponKind.None)
        {
            DrawWeaponViewmodel(engine, aspect, weaponSettings, resolvedWeapon, adsState, gridAccent, map);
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

    private void RenderCombatCoverAndBounds(ArenaMapDefinition map, Vector3 gridAccent)
    {
        foreach (var c in ArenaCoverLayout.CombatCover)
        {
            Vector3 fullScale = c.HalfExtents * 2f;
            DrawBoxPart(c.Center, fullScale, map.WallColor * 1.18f, gridAccent * 0.25f);
            // Illuminated top edge strip for crisp silhouette clarity during fast slides
            DrawBoxPart(
                new Vector3(c.Center.X, c.Center.Y + c.HalfExtents.Y + 0.03f, c.Center.Z),
                new Vector3(fullScale.X * 0.92f, 0.06f, fullScale.Z * 0.92f),
                new Vector3(0.78f, 0.88f, 1.0f),
                gridAccent * 0.85f,
                0.35f);
        }

        // Low glowing arena perimeter curbs on all 4 sides (matches physical collision boundary 1:1)
        float midX = (ArenaCoverLayout.ArenaMinX + ArenaCoverLayout.ArenaMaxX) * 0.5f;
        float midZ = (ArenaCoverLayout.ArenaMinZ + ArenaCoverLayout.ArenaMaxZ) * 0.5f;
        float spanX = ArenaCoverLayout.ArenaMaxX - ArenaCoverLayout.ArenaMinX;
        float spanZ = ArenaCoverLayout.ArenaMaxZ - ArenaCoverLayout.ArenaMinZ;
        DrawBoxPart(new Vector3(midX, 0.25f, ArenaCoverLayout.ArenaMinZ), new Vector3(spanX, 0.5f, 0.3f), map.WallColor, gridAccent * 0.65f);
        DrawBoxPart(new Vector3(midX, 0.25f, ArenaCoverLayout.ArenaMaxZ), new Vector3(spanX, 0.5f, 0.3f), map.WallColor, gridAccent * 0.55f);
        DrawBoxPart(new Vector3(ArenaCoverLayout.ArenaMinX, 0.25f, midZ), new Vector3(0.3f, 0.5f, spanZ), map.WallColor, gridAccent * 0.55f);
        DrawBoxPart(new Vector3(ArenaCoverLayout.ArenaMaxX, 0.25f, midZ), new Vector3(0.3f, 0.5f, spanZ), map.WallColor, gridAccent * 0.55f);
    }

    private void RenderMapEnvironment(ArenaMapDefinition map, Vector3 gridAccent, bool isHigh, bool isCombatArena)
    {
        switch (map.Id)
        {
            case ArenaMapId.CobaltBunker:
                DrawBoxPart(new Vector3(0f, 4.5f, -29.0f), new Vector3(32f, 9f, 0.8f), map.WallColor, gridAccent * 0.25f);
                DrawBoxPart(new Vector3(0f, 8.6f, -15.0f), new Vector3(26f, 0.7f, 1.4f), map.WallColor * 1.1f, gridAccent * 0.35f);
                DrawBoxPart(new Vector3(0f, 8.6f, -24.0f), new Vector3(26f, 0.7f, 1.4f), map.WallColor * 1.1f, gridAccent * 0.35f);
                for (int side = -1; side <= 1; side += 2)
                {
                    DrawBoxPart(new Vector3(side * 12.8f, 4.3f, -15.0f), new Vector3(1.1f, 8.6f, 1.6f), map.WallColor, gridAccent * 0.3f);
                    DrawBoxPart(new Vector3(side * 12.8f, 4.3f, -24.0f), new Vector3(1.1f, 8.6f, 1.6f), map.WallColor, gridAccent * 0.3f);
                    DrawBoxPart(new Vector3(side * 11.4f, 0.9f, -9.0f), new Vector3(1.8f, 1.8f, 3.2f), map.WallColor * 1.15f, gridAccent * 0.2f);
                    DrawBoxPart(new Vector3(side * 12.2f, 0.7f, -19.5f), new Vector3(1.5f, 1.4f, 2.0f), map.WallColor * 1.25f, gridAccent * 0.2f);
                    if (isHigh)
                    {
                        DrawBoxPart(new Vector3(side * 12.1f, 4.3f, -15.0f), new Vector3(0.08f, 7.2f, 0.15f), new Vector3(0.8f, 0.95f, 1f), gridAccent, 0.7f);
                        DrawBoxPart(new Vector3(side * 12.1f, 4.3f, -24.0f), new Vector3(0.08f, 7.2f, 0.15f), new Vector3(0.8f, 0.95f, 1f), gridAccent, 0.7f);
                        DrawBoxPart(new Vector3(side * 4.5f, 8.2f, -15.0f), new Vector3(5.0f, 0.12f, 0.35f), new Vector3(0.9f, 0.98f, 1f), gridAccent, 0.85f);
                    }
                }
                break;

            case ArenaMapId.HeliosOverpass:
                DrawBoxPart(new Vector3(0f, 0.65f, -28.5f), new Vector3(34f, 1.3f, 0.9f), map.WallColor, gridAccent * 0.55f);
                DrawBoxPart(new Vector3(0f, 1.45f, -28.5f), new Vector3(34f, 0.14f, 0.25f), new Vector3(1f, 0.85f, 0.55f), gridAccent, 0.65f);
                for (int side = -1; side <= 1; side += 2)
                {
                    DrawBoxPart(new Vector3(side * 14.5f, 0.65f, -10f), new Vector3(0.6f, 1.3f, 34f), map.WallColor, gridAccent * 0.35f);
                    DrawBoxPart(new Vector3(side * 11.5f, 6.5f, -31.5f), new Vector3(2.8f, 13f, 2.8f), map.WallColor * 0.9f, gridAccent * 0.25f);
                    DrawBoxPart(new Vector3(side * 5.8f, 8.2f, -33.5f), new Vector3(2.2f, 16.4f, 2.2f), map.WallColor * 0.8f, gridAccent * 0.22f);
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
                    DrawBoxPart(new Vector3(0f, 7.2f, -27.4f), new Vector3(12f, 0.22f, 0.2f), new Vector3(1f, 0.72f, 0.78f), gridAccent, 0.7f);
                break;

            case ArenaMapId.CrimsonFoundry:
                // Molten forge trusses, glowing slag channels on sides, and foundry blast furnace towers
                DrawBoxPart(new Vector3(0f, 4.6f, -29.2f), new Vector3(34f, 9.2f, 0.9f), map.WallColor, gridAccent * 0.35f);
                for (int side = -1; side <= 1; side += 2)
                {
                    // Glowing lava trenches flush outside target lane
                    DrawBoxPart(new Vector3(side * 12.2f, 0.05f, -12f), new Vector3(1.4f, 0.10f, 28f), new Vector3(1.0f, 0.48f, 0.14f), gridAccent * 1.6f, 0.82f);
                    DrawBoxPart(new Vector3(side * 13.8f, 4.8f, -14f), new Vector3(1.2f, 9.6f, 2.2f), map.WallColor * 0.92f, gridAccent * 0.28f);
                    DrawBoxPart(new Vector3(side * 13.8f, 4.8f, -24f), new Vector3(1.2f, 9.6f, 2.2f), map.WallColor * 0.92f, gridAccent * 0.28f);
                    if (isHigh)
                    {
                        DrawBoxPart(new Vector3(side * 13.1f, 5.2f, -14f), new Vector3(0.12f, 6.8f, 0.28f), new Vector3(1f, 0.65f, 0.30f), gridAccent, 0.78f);
                    }
                }
                DrawBoxPart(new Vector3(0f, 9.2f, -14f), new Vector3(28f, 0.85f, 1.5f), map.WallColor, gridAccent * 0.35f);
                DrawBoxPart(new Vector3(0f, 9.2f, -24f), new Vector3(28f, 0.85f, 1.5f), map.WallColor, gridAccent * 0.35f);
                break;

            case ArenaMapId.ArcticObservatory:
                // Open alpine polar ridge with icy crystalline spires and aurora beacon pylons
                DrawBoxPart(new Vector3(0f, 0.9f, -29.0f), new Vector3(34f, 1.8f, 1.0f), map.WallColor, gridAccent * 0.35f);
                for (int side = -1; side <= 1; side += 2)
                {
                    DrawBoxPart(new Vector3(side * 13.2f, 3.6f, -13f), new Vector3(1.1f, 7.2f, 1.1f), map.WallColor, gridAccent * 0.45f);
                    DrawBoxPart(new Vector3(side * 13.8f, 5.6f, -25f), new Vector3(1.4f, 11.2f, 1.4f), map.WallColor * 1.1f, gridAccent * 0.40f);
                    DrawBoxPart(new Vector3(side * 8.4f, 8.8f, -32.5f), new Vector3(3.6f, 17.6f, 3.6f), map.WallColor * 0.85f, gridAccent * 0.22f);
                    if (isHigh)
                    {
                        DrawBoxPart(new Vector3(side * 13.2f, 7.4f, -13f), new Vector3(0.45f, 0.9f, 0.45f), new Vector3(0.65f, 0.98f, 1f), gridAccent * 1.5f, 0.85f);
                        DrawBoxPart(new Vector3(side * 13.8f, 11.4f, -25f), new Vector3(0.55f, 1.2f, 0.55f), new Vector3(0.50f, 1f, 0.88f), gridAccent * 1.5f, 0.85f);
                    }
                }
                break;

            case ArenaMapId.VerdantAtrium:
                // Warm sunlit courtyard walls, tiered stone colonnades & lush green planter rows
                DrawBoxPart(new Vector3(0f, 3.8f, -29.0f), new Vector3(32f, 7.6f, 0.8f), map.WallColor, gridAccent * 0.16f);
                DrawBoxPart(new Vector3(0f, 7.8f, -29.0f), new Vector3(32f, 0.4f, 1.4f), map.WallColor * 1.08f, gridAccent * 0.25f);
                for (int side = -1; side <= 1; side += 2)
                {
                    // Stone planter boxes & botanical foliage clusters on sidelines
                    DrawBoxPart(new Vector3(side * 12.6f, 0.55f, -15f), new Vector3(1.6f, 1.1f, 18f), map.WallColor, gridAccent * 0.12f);
                    DrawBoxPart(new Vector3(side * 12.6f, 1.35f, -10f), new Vector3(1.2f, 0.7f, 4.2f), new Vector3(0.18f, 0.58f, 0.34f), gridAccent * 0.45f);
                    DrawBoxPart(new Vector3(side * 12.6f, 1.35f, -20f), new Vector3(1.2f, 0.7f, 4.2f), new Vector3(0.18f, 0.62f, 0.36f), gridAccent * 0.45f);
                    DrawBoxPart(new Vector3(side * 13.5f, 4.8f, -15f), new Vector3(0.9f, 9.6f, 0.9f), map.WallColor * 1.05f, gridAccent * 0.15f);
                    DrawBoxPart(new Vector3(side * 13.5f, 4.8f, -24f), new Vector3(0.9f, 9.6f, 0.9f), map.WallColor * 1.05f, gridAccent * 0.15f);
                }
                if (isHigh)
                {
                    DrawBoxPart(new Vector3(-4.5f, 9.4f, -15f), new Vector3(1.2f, 0.35f, 22f), map.WallColor * 1.1f, gridAccent * 0.20f);
                    DrawBoxPart(new Vector3(4.5f, 9.4f, -15f), new Vector3(1.2f, 0.35f, 22f), map.WallColor * 1.1f, gridAccent * 0.20f);
                }
                break;

            case ArenaMapId.NocturneTokyo:
                // Rooftop neon parapet, dual cyan/magenta vertical signs, collidable HVAC blocks & cityscape skyline towers
                DrawBoxPart(new Vector3(0f, 0.7f, -28.5f), new Vector3(34f, 1.4f, 0.7f), map.WallColor, gridAccent * 0.4f);
                DrawBoxPart(new Vector3(0f, 1.55f, -28.5f), new Vector3(34f, 0.12f, 0.18f), new Vector3(0.35f, 0.95f, 1f), new Vector3(0.28f, 0.88f, 1f), 0.78f);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 neonCol = side < 0 ? new Vector3(0.95f, 0.28f, 0.85f) : new Vector3(0.24f, 0.88f, 1.0f);
                    DrawBoxPart(new Vector3(side * 14.0f, 4.6f, -16f), new Vector3(1.1f, 9.2f, 1.1f), map.WallColor, neonCol * 0.45f);
                    DrawBoxPart(new Vector3(side * 13.4f, 0.85f, -4.0f), new Vector3(1.4f, 1.7f, 2.7f), map.WallColor * 1.15f, neonCol * 0.28f);
                    DrawBoxPart(new Vector3(side * 13.4f, 1.73f, -4.0f), new Vector3(1.25f, 0.06f, 2.45f), neonCol, neonCol * 1.2f, 0.35f);
                    DrawBoxPart(new Vector3(side * 12.0f, 7.5f, -33.5f), new Vector3(3.4f, 15f, 3.4f), map.WallColor * 0.85f, neonCol * 0.35f);
                    DrawBoxPart(new Vector3(side * 5.2f, 9.0f, -35.5f), new Vector3(2.8f, 18f, 2.8f), map.WallColor * 0.75f, gridAccent * 0.30f);
                    if (isHigh)
                    {
                        DrawBoxPart(new Vector3(side * 13.3f, 4.8f, -16f), new Vector3(0.16f, 5.4f, 0.28f), neonCol, neonCol * 1.6f, 0.85f);
                        DrawBoxPart(new Vector3(side * 12.0f, 10.5f, -31.7f), new Vector3(2.2f, 0.45f, 0.12f), neonCol, neonCol * 1.5f, 0.85f);
                    }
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
        TrainingWeaponKind resolvedWeapon,
        AdsFrameOutput adsState,
        Vector3 gridAccent,
        ArenaMapDefinition map)
    {
        GL.Clear(ClearBufferMask.DepthBufferBit);
        GL.Disable(EnableCap.CullFace);

        var vmProj = Matrix4.CreatePerspectiveFieldOfView(MathHelper.DegreesToRadians(60f), aspect, 0.04f, 12f);
        _targetShader.Use();
        _targetShader.SetMatrix4("uView", Matrix4.Identity);
        _targetShader.SetMatrix4("uProjection", vmProj);
        _targetShader.SetVector3("uCameraPos", Vector3.Zero);
        _targetShader.SetVector3("uLightDir", new Vector3(-0.3f, -0.75f, -0.6f));
        _targetShader.SetVector3("uAmbientColor", map.AmbientColor);
        _targetShader.SetVector3("uLightColor", map.LightColor);
        _targetShader.SetVector3("uFogColor", map.FogColor);
        _targetShader.SetFloat("uAmbientStrength", MathF.Max(0.45f, map.AmbientStrength));

        float mirrorX = weaponSettings.LeftHanded ? -1f : 1f;
        float ads = Math.Clamp(adsState.BlendFactor, 0f, 1f);
        float swayScale = 1f - ads * 0.72f;
        float t = engine.AmbientTimeSeconds;
        float slideRollBias = engine.IsSliding ? 0.14f * mirrorX : 0f;
        float swayX = MathF.Sin(t * 1.9f) * 0.0045f * swayScale;
        float swayY = MathF.Cos(t * 3.1f) * 0.0030f * swayScale + (engine.IsSliding ? -0.025f : 0f);

        float recoilMax = WeaponCatalog.GetRecoilDuration(resolvedWeapon, engine.ActiveConfig.IsTrackingMode);
        float recoilProgress = Math.Clamp(engine.WeaponRecoilTimer / MathF.Max(0.01f, recoilMax), 0f, 1f);

        float kickZ = recoilProgress * resolvedWeapon switch
        {
            TrainingWeaponKind.Sniper => 0.085f,
            TrainingWeaponKind.Shotgun => 0.095f,
            TrainingWeaponKind.Pistol => 0.048f,
            TrainingWeaponKind.Smg => 0.028f,
            _ => 0.038f
        };
        float kickPitch = recoilProgress * resolvedWeapon switch
        {
            TrainingWeaponKind.Sniper => 0.11f,
            TrainingWeaponKind.Shotgun => 0.13f,
            TrainingWeaponKind.Pistol => 0.085f,
            TrainingWeaponKind.Smg => 0.035f,
            _ => 0.042f
        };

        (Vector3 hipOffset, Vector3 adsOffset) = resolvedWeapon switch
        {
            TrainingWeaponKind.Sniper => (new Vector3(0.28f * mirrorX, -0.23f, -0.54f), new Vector3(0.02f * mirrorX, -0.175f, -0.44f)),
            TrainingWeaponKind.Pistol => (new Vector3(0.21f * mirrorX, -0.20f, -0.48f), new Vector3(0.00f, -0.135f, -0.42f)),
            TrainingWeaponKind.Smg => (new Vector3(0.24f * mirrorX, -0.21f, -0.49f), new Vector3(0.02f * mirrorX, -0.140f, -0.41f)),
            TrainingWeaponKind.Shotgun => (new Vector3(0.27f * mirrorX, -0.22f, -0.52f), new Vector3(0.02f * mirrorX, -0.145f, -0.44f)),
            _ => (new Vector3(0.26f * mirrorX, -0.21f, -0.52f), new Vector3(0.03f * mirrorX, -0.135f, -0.42f))
        };

        Vector3 rootPos = Vector3.Lerp(hipOffset, adsOffset, ads) + new Vector3(swayX, swayY, kickZ);
        float hipCant = -0.05f * mirrorX * (1f - ads);
        var rootMat =
            Matrix4.CreateRotationZ(slideRollBias) *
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
        Vector3 polymerSlate = new(0.17f, 0.20f, 0.26f);
        Vector3 barrelSteel = new(0.26f, 0.30f, 0.38f);
        Vector3 opticGlass = new(0.22f, 0.78f, 0.98f);

        switch (resolvedWeapon)
        {
            case TrainingWeaponKind.Sniper:
            {
                DrawPart(new Vector3(0f, -0.010f, 0.04f), new Vector3(0.056f, 0.072f, 0.36f), receiverDark, gridAccent * 0.22f);
                DrawPart(new Vector3(0f, -0.032f, 0.25f), new Vector3(0.044f, 0.090f, 0.18f), polymerSlate, gridAccent * 0.12f);
                DrawPart(new Vector3(0f, -0.035f, -0.18f), new Vector3(0.050f, 0.048f, 0.24f), polymerSlate, gridAccent * 0.18f);
                DrawPart(new Vector3(0f, -0.088f, 0.01f), new Vector3(0.036f, 0.090f, 0.072f), receiverDark, gridAccent * 0.10f);
                DrawPart(new Vector3(0f, -0.095f, 0.14f), new Vector3(0.034f, 0.095f, 0.045f), polymerSlate, gridAccent * 0.10f, rotX: 0.28f);
                DrawPart(new Vector3(0f, 0.004f, -0.45f), new Vector3(0.024f, 0.024f, 0.48f), barrelSteel, gridAccent * 0.14f);
                DrawPart(new Vector3(0f, 0.004f, -0.71f), new Vector3(0.038f, 0.038f, 0.085f), receiverDark, gridAccent * 0.45f);
                float boltPull = MathF.Sin(recoilProgress * MathF.PI) * 0.055f;
                DrawPart(new Vector3(0.042f, 0.012f, 0.05f + boltPull), new Vector3(0.046f, 0.014f, 0.018f), barrelSteel, gridAccent * 0.25f);
                DrawSpherePart(new Vector3(0.068f, 0.005f, 0.05f + boltPull), new Vector3(0.015f, 0.015f, 0.015f), barrelSteel, gridAccent * 0.35f);
                DrawPart(new Vector3(0f, 0.038f, 0.02f), new Vector3(0.032f, 0.024f, 0.20f), receiverDark, gridAccent * 0.28f);
                DrawPart(new Vector3(0f, 0.066f, -0.03f), new Vector3(0.044f, 0.044f, 0.26f), new Vector3(0.09f, 0.11f, 0.15f), gridAccent * 0.32f);
                DrawPart(new Vector3(0f, 0.066f, -0.17f), new Vector3(0.058f, 0.058f, 0.075f), new Vector3(0.09f, 0.11f, 0.15f), gridAccent * 0.38f);
                DrawPart(new Vector3(0f, 0.066f, 0.10f), new Vector3(0.052f, 0.052f, 0.045f), receiverDark, gridAccent * 0.30f);
                DrawSpherePart(new Vector3(0f, 0.066f, 0.122f), new Vector3(0.020f, 0.020f, 0.008f), opticGlass, gridAccent * 1.4f, 0.45f);
                if (recoilProgress > 0.72f)
                    DrawSpherePart(new Vector3(0f, 0.004f, -0.78f), new Vector3(0.065f, 0.065f, 0.11f), new Vector3(1.0f, 0.88f, 0.55f), gridAccent * 1.8f, 1.0f);
                break;
            }

            case TrainingWeaponKind.Pistol:
            {
                // Sleek Tactical Combat Pistol with reciprocating slide & illuminated tritium sights
                float slideKick = MathF.Sin(recoilProgress * MathF.PI) * 0.055f;
                DrawPart(new Vector3(0f, -0.025f, 0.01f), new Vector3(0.036f, 0.030f, 0.21f), polymerSlate, gridAccent * 0.18f); // Lower frame
                DrawPart(new Vector3(0f, -0.085f, 0.075f), new Vector3(0.034f, 0.105f, 0.046f), receiverDark, gridAccent * 0.12f, rotX: 0.22f); // Grip
                DrawPart(new Vector3(0f, -0.135f, 0.085f), new Vector3(0.036f, 0.012f, 0.052f), barrelSteel, gridAccent * 0.45f); // Mag baseplate
                DrawPart(new Vector3(0f, 0.012f, -0.01f + slideKick), new Vector3(0.034f, 0.034f, 0.235f), barrelSteel, gridAccent * 0.26f); // Reciprocating top slide
                DrawPart(new Vector3(0f, 0.006f, -0.10f), new Vector3(0.018f, 0.018f, 0.14f), receiverDark, gridAccent * 0.15f); // Inner barrel
                DrawPart(new Vector3(0f, 0.032f, -0.11f + slideKick), new Vector3(0.006f, 0.009f, 0.010f), opticGlass, gridAccent * 1.5f, 0.7f); // Tritium front sight
                DrawPart(new Vector3(-0.009f, 0.032f, 0.09f + slideKick), new Vector3(0.005f, 0.008f, 0.008f), opticGlass, gridAccent * 1.3f, 0.5f); // Rear notch L
                DrawPart(new Vector3(0.009f, 0.032f, 0.09f + slideKick), new Vector3(0.005f, 0.008f, 0.008f), opticGlass, gridAccent * 1.3f, 0.5f); // Rear notch R
                if (recoilProgress > 0.65f)
                    DrawSpherePart(new Vector3(0f, 0.010f, -0.19f), new Vector3(0.042f, 0.042f, 0.068f), new Vector3(1.0f, 0.88f, 0.55f), gridAccent * 1.8f, 1.0f);
                break;
            }

            case TrainingWeaponKind.Smg:
            {
                // Compact High-Tempo Tactical PDW / SMG with shrouded suppressor & stick mag
                DrawPart(new Vector3(0f, -0.006f, 0.03f), new Vector3(0.050f, 0.064f, 0.24f), receiverDark, gridAccent * 0.25f); // Compact chassis
                DrawPart(new Vector3(0f, -0.004f, -0.15f), new Vector3(0.042f, 0.050f, 0.14f), polymerSlate, gridAccent * 0.35f); // Shroud
                DrawPart(new Vector3(0f, 0.000f, -0.29f), new Vector3(0.034f, 0.034f, 0.16f), new Vector3(0.13f, 0.16f, 0.22f), gridAccent * 0.30f); // Integrated suppressor
                DrawPart(new Vector3(0f, 0.024f, -0.14f), new Vector3(0.006f, 0.006f, 0.18f), new Vector3(0.75f, 0.90f, 1f), gridAccent * 1.35f, 0.55f); // Accent rail
                DrawPart(new Vector3(0f, -0.088f, 0.085f), new Vector3(0.030f, 0.086f, 0.040f), receiverDark, gridAccent * 0.10f, rotX: 0.24f); // Grip
                DrawPart(new Vector3(0f, -0.108f, -0.05f), new Vector3(0.024f, 0.138f, 0.036f), polymerSlate, gridAccent * 0.20f, rotX: -0.14f); // Extended stick magazine
                DrawPart(new Vector3(0f, -0.058f, -0.15f), new Vector3(0.024f, 0.065f, 0.028f), polymerSlate, gridAccent * 0.15f); // Vertical foregrip
                // Micro red-dot optic
                DrawPart(new Vector3(0f, 0.044f, 0.02f), new Vector3(0.034f, 0.030f, 0.058f), receiverDark, gridAccent * 0.45f);
                DrawSpherePart(new Vector3(0f, 0.054f, 0.02f), new Vector3(0.0045f, 0.0045f, 0.0045f), opticGlass, gridAccent * 1.8f, 0.9f);
                if (recoilProgress > 0.55f)
                    DrawSpherePart(new Vector3(0f, 0.000f, -0.39f), new Vector3(0.042f, 0.042f, 0.072f), new Vector3(1.0f, 0.88f, 0.55f), gridAccent * 1.8f, 1.0f);
                break;
            }

            case TrainingWeaponKind.Shotgun:
            {
                // Heavy Pump Tactical Combat Shotgun with animated pump forend & twin barrel/mag tube
                float pumpSlide = MathF.Sin(recoilProgress * MathF.PI) * 0.065f;
                DrawPart(new Vector3(0f, -0.006f, 0.04f), new Vector3(0.058f, 0.068f, 0.28f), receiverDark, gridAccent * 0.24f); // Receiver
                DrawPart(new Vector3(0f, -0.024f, 0.25f), new Vector3(0.046f, 0.088f, 0.19f), polymerSlate, gridAccent * 0.14f); // Heavy stock
                DrawPart(new Vector3(0f, -0.082f, 0.13f), new Vector3(0.034f, 0.086f, 0.046f), polymerSlate, gridAccent * 0.10f, rotX: 0.30f); // Grip
                DrawPart(new Vector3(0f, 0.012f, -0.30f), new Vector3(0.028f, 0.028f, 0.42f), barrelSteel, gridAccent * 0.18f); // Top heavy barrel
                DrawPart(new Vector3(0f, -0.020f, -0.27f), new Vector3(0.024f, 0.024f, 0.36f), polymerSlate, gridAccent * 0.16f); // Underbarrel tube mag
                DrawPart(new Vector3(0f, -0.022f, -0.22f + pumpSlide), new Vector3(0.052f, 0.048f, 0.17f), receiverDark, gridAccent * 0.38f); // Animated ribbed pump forend
                // Ghost ring irons & illuminated front post
                DrawPart(new Vector3(0f, 0.036f, 0.08f), new Vector3(0.030f, 0.024f, 0.026f), barrelSteel, gridAccent * 0.45f);
                DrawPart(new Vector3(0f, 0.034f, -0.49f), new Vector3(0.010f, 0.016f, 0.012f), opticGlass, gridAccent * 1.5f, 0.7f);
                if (recoilProgress > 0.72f)
                    DrawSpherePart(new Vector3(0f, 0.012f, -0.54f), new Vector3(0.085f, 0.085f, 0.11f), new Vector3(1.0f, 0.80f, 0.42f), new Vector3(1f, 0.6f, 0.2f) * 1.9f, 1.0f);
                break;
            }

            default:
            {
                // Modular Esports Assault Rifle
                DrawPart(new Vector3(0f, -0.008f, 0.03f), new Vector3(0.054f, 0.068f, 0.30f), receiverDark, gridAccent * 0.24f);
                DrawPart(new Vector3(0f, -0.004f, -0.22f), new Vector3(0.046f, 0.052f, 0.24f), polymerSlate, gridAccent * 0.32f);
                DrawPart(new Vector3(0f, 0.002f, -0.40f), new Vector3(0.022f, 0.022f, 0.18f), barrelSteel, gridAccent * 0.16f);
                DrawPart(new Vector3(0f, 0.002f, -0.49f), new Vector3(0.032f, 0.032f, 0.055f), receiverDark, gridAccent * 0.50f);
                DrawPart(new Vector3(0f, 0.022f, -0.18f), new Vector3(0.007f, 0.008f, 0.26f), new Vector3(0.75f, 0.88f, 1f), gridAccent * 1.25f, 0.55f);
                DrawPart(new Vector3(0f, -0.022f, 0.23f), new Vector3(0.042f, 0.082f, 0.16f), polymerSlate, gridAccent * 0.12f);
                DrawPart(new Vector3(0f, -0.095f, -0.02f), new Vector3(0.032f, 0.115f, 0.058f), polymerSlate, gridAccent * 0.15f, rotX: -0.20f);
                DrawPart(new Vector3(0f, -0.088f, 0.12f), new Vector3(0.032f, 0.090f, 0.042f), receiverDark, gridAccent * 0.10f, rotX: 0.26f);
                DrawPart(new Vector3(0f, 0.044f, 0.01f), new Vector3(0.044f, 0.034f, 0.082f), receiverDark, gridAccent * 0.45f);
                DrawPart(new Vector3(-0.020f, 0.062f, 0.01f), new Vector3(0.006f, 0.028f, 0.068f), polymerSlate, gridAccent * 0.4f);
                DrawPart(new Vector3(0.020f, 0.062f, 0.01f), new Vector3(0.006f, 0.028f, 0.068f), polymerSlate, gridAccent * 0.4f);
                DrawPart(new Vector3(0f, 0.075f, 0.01f), new Vector3(0.044f, 0.006f, 0.068f), polymerSlate, gridAccent * 0.4f);
                DrawSpherePart(new Vector3(0f, 0.060f, 0.01f), new Vector3(0.0045f, 0.0045f, 0.0045f), opticGlass, gridAccent * 1.8f, 0.9f);
                if (recoilProgress > 0.62f)
                    DrawSpherePart(new Vector3(0f, 0.002f, -0.54f), new Vector3(0.052f, 0.052f, 0.085f), new Vector3(1.0f, 0.88f, 0.55f), gridAccent * 1.8f, 1.0f);
                break;
            }
        }
    }

    private void DrawTacticalBot(TargetEntity target, float hpRatio, Vector3 gridAccent)
    {
        float r = target.Radius;
        float moveMag = MathF.Sqrt(target.Velocity.X * target.Velocity.X + target.Velocity.Z * target.Velocity.Z);
        float stride = moveMag > 0.1f ? MathF.Sin(target.StridePhase) * (r * 0.18f) : 0f;

        bool isThreat = target.AiState is BotAiState.AimingTelegraph or BotAiState.FiringBurst;
        Vector3 armorColor = hpRatio < 0.35f
            ? new Vector3(0.88f, 0.34f, 0.42f)
            : (hpRatio < 0.68f ? new Vector3(0.92f, 0.65f, 0.28f) : new Vector3(0.24f, 0.34f, 0.62f));
        Vector3 darkLimb = new(0.11f, 0.15f, 0.24f);
        Vector3 headColor = target.LastHitWasHeadshot && target.HitFlash > 0.1f
            ? new Vector3(1.00f, 0.84f, 0.32f)
            : new Vector3(0.84f, 0.90f, 1.00f);

        var botRoot = Matrix4.CreateRotationY(target.BotFacingYaw) * Matrix4.CreateTranslation(target.Position);

        void DrawBotBox(Vector3 localPos, Vector3 scale, Vector3 baseCol, Vector3 emissive, float flash)
        {
            _targetShader.SetMatrix4("uModel", Matrix4.CreateScale(scale) * Matrix4.CreateTranslation(localPos) * botRoot);
            _targetShader.SetVector3("uBaseColor", baseCol);
            _targetShader.SetVector3("uEmissiveColor", emissive);
            _targetShader.SetFloat("uHitFlash", flash);
            _boxMesh.Draw();
        }

        // Torso armor & Glowing chest core
        DrawBotBox(Vector3.Zero, new Vector3(r * 1.10f, r * 1.35f, r * 0.64f), armorColor, gridAccent * 0.75f, target.HitFlash);
        DrawBotBox(new Vector3(0f, r * 0.12f, r * 0.33f), new Vector3(r * 0.48f, r * 0.48f, r * 0.12f),
            isThreat ? new Vector3(1.0f, 0.38f, 0.25f) : new Vector3(0.32f, 0.82f, 1.0f),
            isThreat ? new Vector3(1.0f, 0.42f, 0.22f) * 1.5f : gridAccent * 1.4f,
            MathF.Max(0.25f, target.HitFlash));

        // Arms & Bot Rifle
        for (int side = -1; side <= 1; side += 2)
        {
            DrawBotBox(new Vector3(side * r * 0.74f, -r * 0.06f, side * stride * 0.4f),
                new Vector3(r * 0.32f, r * 1.12f, r * 0.34f), darkLimb, gridAccent * 0.25f, target.HitFlash * 0.5f);
        }

        // Tactical Bot Carbine held forward along +Z
        DrawBotBox(new Vector3(r * 0.52f, r * 0.06f, r * 0.72f), new Vector3(r * 0.16f, r * 0.20f, r * 1.15f),
            new Vector3(0.08f, 0.10f, 0.15f), isThreat ? new Vector3(1f, 0.42f, 0.22f) : gridAccent * 0.4f, target.HitFlash * 0.4f);

        if (target.MuzzleFlashTimer > 0f)
        {
            var flashModel = Matrix4.CreateScale(r * 0.36f) *
                             Matrix4.CreateTranslation(new Vector3(r * 0.52f, r * 0.08f, r * 1.38f)) *
                             botRoot;
            _targetShader.SetMatrix4("uModel", flashModel);
            _targetShader.SetVector3("uBaseColor", new Vector3(1f, 0.78f, 0.32f));
            _targetShader.SetVector3("uEmissiveColor", new Vector3(1f, 0.55f, 0.15f) * 2f);
            _targetShader.SetFloat("uHitFlash", 0.95f);
            _sphereMesh.Draw();
        }

        // Legs with stride
        for (int side = -1; side <= 1; side += 2)
        {
            DrawBotBox(new Vector3(side * r * 0.30f, -r * 1.24f, -side * stride),
                new Vector3(r * 0.36f, r * 1.20f, r * 0.38f), darkLimb, gridAccent * 0.2f, target.HitFlash * 0.4f);
        }

        // Head Sphere & Precision Visor
        float headY = r * 1.18f;
        float headR = TrainingEngine.GetBotHeadRadius(target);
        var headModel = Matrix4.CreateScale(headR) * Matrix4.CreateTranslation(new Vector3(0f, headY, 0f)) * botRoot;
        _targetShader.SetMatrix4("uModel", headModel);
        _targetShader.SetVector3("uBaseColor", headColor);
        _targetShader.SetVector3("uEmissiveColor", new Vector3(0.45f, 0.78f, 1.0f));
        _targetShader.SetFloat("uHitFlash", target.HitFlash);
        _sphereMesh.Draw();

        Vector3 visorCol = isThreat ? new Vector3(1.0f, 0.28f, 0.22f) : new Vector3(0.98f, 0.78f, 0.28f);
        DrawBotBox(new Vector3(0f, headY + headR * 0.06f, headR * 0.78f),
            new Vector3(headR * 1.35f, headR * 0.38f, headR * 0.35f),
            visorCol, visorCol * (isThreat ? 1.6f : 1.0f), MathF.Max(0.45f, target.HitFlash));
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
            MathHelper.DegreesToRadians(Math.Clamp(fovDegrees, 30f, 128f)),
            aspect,
            0.1f,
            200f);
        var camPos = engine.GetCameraPosition();
        var view = Matrix4.LookAt(camPos, camPos + engine.GetLookDirection(), Vector3.UnitY) *
                   (MathF.Abs(engine.CameraRollRadians) > 0.0005f
                       ? Matrix4.CreateRotationZ(engine.CameraRollRadians)
                       : Matrix4.Identity);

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
        _skyShader.Dispose();
        _targetShader.Dispose();
        _arenaShader.Dispose();
    }
}
