using System.Numerics;
using Android.Opengl;
using Java.Nio;
using Javax.Microedition.Khronos.Opengles;
using ORBAIMobile.Core;
using ORBAIMobile.Engine;
using ORBAIMobile.Scenarios;
using EglConfig = Javax.Microedition.Khronos.Egl.EGLConfig;

namespace ORBAIMobile.Rendering;

public sealed class ArenaGlRenderer : Java.Lang.Object, GLSurfaceView.IRenderer
{
    private const int GlCullFaceCap = 0x0B44;

    private readonly MobileTrainingEngine _engine;
    private readonly Func<UserSettings> _getSettings;
    private readonly Func<bool> _isAdsActive;
    private readonly Action<float> _onFrameTick;

    private int _skyProg;
    private int _arenaProg;
    private int _targetProg;

    private GlMesh? _sphereMesh;
    private GlMesh? _ringMesh;
    private GlMesh? _boxMesh;
    private GlMesh? _floorMesh;

    private long _lastFrameTicks;
    private readonly float[] _matBuf = new float[16];
    public int ViewportWidth { get; private set; } = 1;
    public int ViewportHeight { get; private set; } = 1;
    public float EffectiveFovDegrees { get; private set; } = 98f;

    public ArenaGlRenderer(
        MobileTrainingEngine engine,
        Func<UserSettings> getSettings,
        Func<bool> isAdsActive,
        Action<float> onFrameTick)
    {
        _engine = engine;
        _getSettings = getSettings;
        _isAdsActive = isAdsActive;
        _onFrameTick = onFrameTick;
    }

    public void OnSurfaceCreated(IGL10? gl, EglConfig? config)
    {
        GLES30.GlClearColor(0.03f, 0.04f, 0.08f, 1f);
        GLES30.GlEnable(GLES30.GlDepthTest);

        _skyProg = CompileProgram(SkyVert, SkyFrag);
        _arenaProg = CompileProgram(ArenaVert, ArenaFrag);
        _targetProg = CompileProgram(TargetVert, TargetFrag);

        _sphereMesh = CreateSphereMesh();
        _ringMesh = CreateTorusMesh();
        _boxMesh = CreateBoxMesh();
        _floorMesh = CreatePlaneMesh(52f, 52f);

        _lastFrameTicks = System.Diagnostics.Stopwatch.GetTimestamp();
    }

    public void OnSurfaceChanged(IGL10? gl, int width, int height)
    {
        ViewportWidth = Math.Max(1, width);
        ViewportHeight = Math.Max(1, height);
        GLES30.GlViewport(0, 0, ViewportWidth, ViewportHeight);
    }

    public void OnDrawFrame(IGL10? gl)
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        float dt = Math.Clamp((float)(now - _lastFrameTicks) / System.Diagnostics.Stopwatch.Frequency, 0.001f, 0.05f);
        _lastFrameTicks = now;

        _onFrameTick(dt);

        GLES30.GlClear(GLES30.GlColorBufferBit | GLES30.GlDepthBufferBit);

        var settings = _getSettings();
        var map = ArenaMapCatalog.ResolveForScenario(_engine.ActiveConfig, settings.SelectedMapId);
        bool ads = _isAdsActive();
        TrainingWeaponKind resolvedWeapon = WeaponCatalog.ResolveForScenario(_engine.ActiveConfig, settings.Weapon);
        float adsFovScale = ads ? Math.Clamp(settings.Controls.AdsFovMultiplier, 0.25f, 1f) : 1f;
        if (ads && resolvedWeapon == TrainingWeaponKind.Sniper) adsFovScale = Math.Min(adsFovScale, 0.42f);

        float baseFov = Math.Clamp(settings.Fov * adsFovScale + _engine.SlideFovBoost * (ads ? 0.35f : 1f), 28f, 128f);
        EffectiveFovDegrees = baseFov;

        float aspect = ViewportWidth / (float)Math.Max(1, ViewportHeight);
        Matrix4x4 proj = Matrix4x4.CreatePerspectiveFieldOfView(baseFov * (MathF.PI / 180f), aspect, 0.1f, 200f);
        Vector3 camPos = _engine.GetCameraPosition();
        Vector3 lookDir = _engine.GetLookDirection();
        Matrix4x4 view = Matrix4x4.CreateLookAt(camPos, camPos + lookDir, Vector3.UnitY);
        if (MathF.Abs(_engine.CameraRollRadians) > 0.0005f)
            view *= Matrix4x4.CreateRotationZ(_engine.CameraRollRadians);

        Vector3 gridAccent = map.UseAccentOverride ? map.AccentOverride : ColorUtils.AccentRgb(settings.AccentPreset);

        // 0. Sky Dome
        GLES30.GlDisable(GLES30.GlDepthTest);
        GLES30.GlDepthMask(false);
        GLES30.GlDisable(GlCullFaceCap);
        GLES30.GlUseProgram(_skyProg);
        SetMatrix4(_skyProg, "uModel", Matrix4x4.CreateScale(95f) * Matrix4x4.CreateTranslation(camPos));
        SetMatrix4(_skyProg, "uView", view);
        SetMatrix4(_skyProg, "uProjection", proj);
        SetVec3(_skyProg, "uSkyTopColor", map.SkyTopColor);
        SetVec3(_skyProg, "uSkyHorizonColor", map.SkyHorizonColor);
        SetVec3(_skyProg, "uSunGlowColor", map.SunGlowColor);
        SetVec3(_skyProg, "uLightDir", map.LightDirection);
        _sphereMesh?.Draw();

        GLES30.GlDepthMask(true);
        GLES30.GlEnable(GLES30.GlDepthTest);
        GLES30.GlEnable(GlCullFaceCap);

        // 1. Floor
        GLES30.GlUseProgram(_arenaProg);
        SetMatrix4(_arenaProg, "uModel", Matrix4x4.Identity);
        SetMatrix4(_arenaProg, "uView", view);
        SetMatrix4(_arenaProg, "uProjection", proj);
        SetVec3(_arenaProg, "uSurfaceColor", map.FloorColor);
        SetVec3(_arenaProg, "uGridColor", gridAccent);
        GLES30.GlUniform1f(GLES30.GlGetUniformLocation(_arenaProg, "uGridScale"), map.GridScale);
        SetVec3(_arenaProg, "uCameraPos", camPos);
        SetVec3(_arenaProg, "uFogColor", map.FogColor);
        SetVec3(_arenaProg, "uAmbientColor", map.AmbientColor);
        SetVec3(_arenaProg, "uLightDir", map.LightDirection);
        SetVec3(_arenaProg, "uLightColor", map.LightColor);
        GLES30.GlUniform1f(GLES30.GlGetUniformLocation(_arenaProg, "uAmbientStrength"), map.AmbientStrength);
        _floorMesh?.Draw();

        // 2. Map Architecture, Obstacles & Combat Bounds
        GLES30.GlUseProgram(_targetProg);
        SetMatrix4(_targetProg, "uView", view);
        SetMatrix4(_targetProg, "uProjection", proj);
        SetVec3(_targetProg, "uCameraPos", camPos);
        SetVec3(_targetProg, "uLightDir", map.LightDirection);
        SetVec3(_targetProg, "uAmbientColor", map.AmbientColor);
        SetVec3(_targetProg, "uLightColor", map.LightColor);
        SetVec3(_targetProg, "uFogColor", map.FogColor);
        GLES30.GlUniform1f(GLES30.GlGetUniformLocation(_targetProg, "uAmbientStrength"), map.AmbientStrength);

        bool isHigh = !string.Equals(settings.GraphicsQuality, "Low", StringComparison.OrdinalIgnoreCase);
        RenderMapEnvironment(map, gridAccent, isHigh);
        if (_engine.ActiveConfig.IsMovementCombatMode)
            RenderCombatCoverAndBounds(map, gridAccent);

        // 3. Active Targets
        foreach (var target in _engine.ActiveTargets)
        {
            if (!target.Active) continue;
            float hpRatio = target.MaxHealth > 0f ? Math.Clamp(target.Health / target.MaxHealth, 0f, 1f) : 1f;
            if (target.VisualKind == TargetVisualKind.Bot)
            {
                DrawTacticalBot(target, hpRatio, gridAccent);
            }
            else
            {
                Vector3 orbCol = hpRatio < 0.7f ? new(0.92f, 0.48f, 0.35f) : new(0.32f, 0.46f, 0.98f);
                DrawMesh(_sphereMesh, Matrix4x4.CreateScale(target.Radius) * Matrix4x4.CreateTranslation(target.Position), orbCol, gridAccent * 1.25f, target.HitFlash);
                DrawMesh(_ringMesh, Matrix4x4.CreateScale(target.Radius) * Matrix4x4.CreateTranslation(target.Position), new(0.07f, 0.09f, 0.14f), gridAccent * 0.85f, target.HitFlash * 0.8f);
            }
        }

        // 4. Enemy Projectiles
        foreach (var bolt in _engine.EnemyProjectiles)
        {
            if (!bolt.Active || bolt.Velocity.LengthSquared() < 0.01f) continue;
            Vector3 fwd = Vector3.Normalize(bolt.Velocity);
            Vector3 upRef = MathF.Abs(fwd.Y) > 0.92f ? Vector3.UnitX : Vector3.UnitY;
            Vector3 right = Vector3.Normalize(Vector3.Cross(upRef, fwd));
            Vector3 up = Vector3.Cross(fwd, right);
            const float w = 0.065f;
            const float len = 0.62f;
            var model = new Matrix4x4(
                right.X * w, right.Y * w, right.Z * w, 0f,
                up.X * w, up.Y * w, up.Z * w, 0f,
                fwd.X * len, fwd.Y * len, fwd.Z * len, 0f,
                bolt.Position.X, bolt.Position.Y, bolt.Position.Z, 1f);
            DrawMesh(_boxMesh, model, new(1f, 0.35f, 0.22f), new(1f, 0.52f, 0.18f), 0.72f);
        }

        // 5. Hit Sparks
        foreach (var s in _engine.Sparks)
        {
            if (!s.Active) continue;
            float t = 1f - Math.Clamp(s.Life / Math.Max(0.01f, s.MaxLife), 0f, 1f);
            float scale = 0.085f * t;
            if (scale <= 0.005f) continue;
            DrawMesh(_boxMesh, Matrix4x4.CreateScale(scale) * Matrix4x4.CreateTranslation(s.Position), new(0.75f, 0.82f, 1f), new(0.65f, 0.70f, 1f), 0.85f);
        }

        // 6. First-person 3D Weapon Viewmodel
        if (resolvedWeapon != TrainingWeaponKind.None && !(ads && resolvedWeapon == TrainingWeaponKind.Sniper))
        {
            DrawWeaponViewmodel(aspect, settings.Weapon, resolvedWeapon, ads, gridAccent);
        }

        GLES30.GlDisable(GlCullFaceCap);
    }

    private void RenderMapEnvironment(ArenaMapDefinition map, Vector3 gridAccent, bool isHigh)
    {
        // Draw canonical obstacles for this map cleanly plus back backdrop & overhead accent lighting
        foreach (var obs in ArenaCoverLayout.GetObstaclesForMap(map.Id, false))
        {
            DrawBoxPart(obs.Center, obs.HalfExtents * 2f, map.WallColor * 1.08f, gridAccent * 0.32f, isHigh ? 0.12f : 0f);
            DrawBoxPart(new Vector3(obs.Center.X, obs.Center.Y + obs.HalfExtents.Y + 0.03f, obs.Center.Z),
                new Vector3(obs.HalfExtents.X * 1.85f, 0.07f, obs.HalfExtents.Z * 1.85f),
                new Vector3(0.82f, 0.90f, 1f), gridAccent * 0.9f, isHigh ? 0.35f : 0f);
        }

        // Iconic back arch & skyline accent per map
        DrawBoxPart(new Vector3(0f, 4.4f, -29.0f), new Vector3(32f, 8.8f, 0.65f), map.WallColor * 0.92f, gridAccent * 0.28f);
        DrawBoxPart(new Vector3(0f, 8.9f, -28.8f), new Vector3(30f, 0.22f, 0.30f), new(0.88f, 0.94f, 1f), gridAccent * 1.1f, isHigh ? 0.6f : 0.25f);
        if (isHigh)
        {
            DrawBoxPart(new Vector3(0f, 8.6f, -15f), new Vector3(25f, 0.28f, 0.45f), map.WallColor * 1.1f, gridAccent * 0.65f, 0.3f);
        }
    }

    private void RenderCombatCoverAndBounds(ArenaMapDefinition map, Vector3 gridAccent)
    {
        foreach (var c in ArenaCoverLayout.CombatCover)
        {
            Vector3 full = c.HalfExtents * 2f;
            DrawBoxPart(c.Center, full, map.WallColor * 1.18f, gridAccent * 0.28f);
            DrawBoxPart(new Vector3(c.Center.X, c.Center.Y + c.HalfExtents.Y + 0.03f, c.Center.Z),
                new Vector3(full.X * 0.92f, 0.06f, full.Z * 0.92f),
                new Vector3(0.78f, 0.88f, 1f), gridAccent * 0.85f, 0.35f);
        }

        float midX = (ArenaCoverLayout.ArenaMinX + ArenaCoverLayout.ArenaMaxX) * 0.5f;
        float midZ = (ArenaCoverLayout.ArenaMinZ + ArenaCoverLayout.ArenaMaxZ) * 0.5f;
        float spanX = ArenaCoverLayout.ArenaMaxX - ArenaCoverLayout.ArenaMinX;
        float spanZ = ArenaCoverLayout.ArenaMaxZ - ArenaCoverLayout.ArenaMinZ;
        DrawBoxPart(new Vector3(midX, 0.25f, ArenaCoverLayout.ArenaMinZ), new Vector3(spanX, 0.5f, 0.3f), map.WallColor, gridAccent * 0.65f);
        DrawBoxPart(new Vector3(midX, 0.25f, ArenaCoverLayout.ArenaMaxZ), new Vector3(spanX, 0.5f, 0.3f), map.WallColor, gridAccent * 0.55f);
        DrawBoxPart(new Vector3(ArenaCoverLayout.ArenaMinX, 0.25f, midZ), new Vector3(0.3f, 0.5f, spanZ), map.WallColor, gridAccent * 0.55f);
        DrawBoxPart(new Vector3(ArenaCoverLayout.ArenaMaxX, 0.25f, midZ), new Vector3(0.3f, 0.5f, spanZ), map.WallColor, gridAccent * 0.55f);
    }

    private void DrawTacticalBot(TargetEntity target, float hpRatio, Vector3 gridAccent)
    {
        float r = target.Radius;
        float moveMag = MathF.Sqrt(target.Velocity.X * target.Velocity.X + target.Velocity.Z * target.Velocity.Z);
        float stride = moveMag > 0.1f ? MathF.Sin(target.StridePhase) * (r * 0.18f) : 0f;
        bool isThreat = target.AiState is BotAiState.AimingTelegraph or BotAiState.FiringBurst;

        Vector3 armorCol = hpRatio < 0.35f ? new(0.88f, 0.34f, 0.42f) : (hpRatio < 0.68f ? new(0.92f, 0.65f, 0.28f) : new(0.24f, 0.34f, 0.62f));
        Vector3 darkLimb = new(0.11f, 0.15f, 0.24f);
        Vector3 headCol = target.LastHitWasHeadshot && target.HitFlash > 0.1f ? new(1f, 0.84f, 0.32f) : new(0.84f, 0.90f, 1f);

        Matrix4x4 botRoot = Matrix4x4.CreateRotationY(target.BotFacingYaw) * Matrix4x4.CreateTranslation(target.Position);
        void DrawLocal(Vector3 pos, Vector3 scale, Vector3 col, Vector3 em, float flash)
            => DrawMesh(_boxMesh, Matrix4x4.CreateScale(scale) * Matrix4x4.CreateTranslation(pos) * botRoot, col, em, flash);

        DrawLocal(Vector3.Zero, new(r * 1.1f, r * 1.35f, r * 0.64f), armorCol, gridAccent * 0.75f, target.HitFlash);
        DrawLocal(new(0f, r * 0.12f, r * 0.33f), new(r * 0.48f, r * 0.48f, r * 0.12f),
            isThreat ? new(1f, 0.38f, 0.25f) : new(0.32f, 0.82f, 1f),
            isThreat ? new Vector3(1f, 0.42f, 0.22f) * 1.5f : gridAccent * 1.4f, MathF.Max(0.25f, target.HitFlash));

        for (int side = -1; side <= 1; side += 2)
        {
            DrawLocal(new(side * r * 0.74f, -r * 0.06f, side * stride * 0.4f), new(r * 0.32f, r * 1.12f, r * 0.34f), darkLimb, gridAccent * 0.25f, target.HitFlash * 0.5f);
            DrawLocal(new(side * r * 0.30f, -r * 1.24f, -side * stride), new(r * 0.36f, r * 1.20f, r * 0.38f), darkLimb, gridAccent * 0.20f, target.HitFlash * 0.4f);
        }

        DrawLocal(new(r * 0.52f, r * 0.06f, r * 0.72f), new(r * 0.16f, r * 0.20f, r * 1.15f), new(0.08f, 0.10f, 0.15f), isThreat ? new(1f, 0.42f, 0.22f) : gridAccent * 0.4f, target.HitFlash * 0.4f);
        if (target.MuzzleFlashTimer > 0f)
            DrawMesh(_sphereMesh, Matrix4x4.CreateScale(r * 0.36f) * Matrix4x4.CreateTranslation(new Vector3(r * 0.52f, r * 0.08f, r * 1.38f)) * botRoot, new Vector3(1f, 0.78f, 0.32f), new Vector3(1f, 0.55f, 0.15f) * 2f, 0.95f);

        float headY = r * 1.18f;
        float headR = MobileTrainingEngine.GetBotHeadRadius(target);
        DrawMesh(_sphereMesh, Matrix4x4.CreateScale(headR) * Matrix4x4.CreateTranslation(new(0f, headY, 0f)) * botRoot, headCol, new(0.45f, 0.78f, 1f), target.HitFlash);
        Vector3 visorCol = isThreat ? new(1f, 0.28f, 0.22f) : new(0.98f, 0.78f, 0.28f);
        DrawLocal(new(0f, headY + headR * 0.06f, headR * 0.78f), new(headR * 1.35f, headR * 0.38f, headR * 0.35f), visorCol, visorCol * (isThreat ? 1.6f : 1f), MathF.Max(0.45f, target.HitFlash));
    }

    private void DrawWeaponViewmodel(float aspect, WeaponViewmodelSettings cfg, TrainingWeaponKind weapon, bool ads, Vector3 gridAccent)
    {
        GLES30.GlClear(GLES30.GlDepthBufferBit);
        Matrix4x4 viewProj = Matrix4x4.CreatePerspectiveFieldOfView(54f * (MathF.PI / 180f), aspect, 0.03f, 12f);
        SetMatrix4(_targetProg, "uView", Matrix4x4.Identity);
        SetMatrix4(_targetProg, "uProjection", viewProj);
        SetVec3(_targetProg, "uCameraPos", Vector3.Zero);
        SetVec3(_targetProg, "uLightDir", Vector3.Normalize(new(-0.3f, -0.8f, -0.5f)));

        float sideSign = cfg.LeftHanded ? -1f : 1f;
        float recoilMax = WeaponCatalog.GetRecoilDuration(weapon, _engine.ActiveConfig.IsTrackingMode);
        float recoil = recoilMax > 0.001f ? Math.Clamp(_engine.WeaponRecoilTimer / recoilMax, 0f, 1f) : 0f;
        float kickBack = MathF.Sin(recoil * MathF.PI) * (weapon is TrainingWeaponKind.Sniper or TrainingWeaponKind.Shotgun ? 0.07f : 0.036f);
        float kickUp = MathF.Sin(recoil * MathF.PI) * 0.015f;
        float adsBlend = ads ? 1f : 0f;

        Vector3 hipPos = new(0.24f * sideSign, -0.21f, -0.45f);
        Vector3 adsPos = new(0.0f, -0.09f, -0.34f);
        Vector3 basePos = Vector3.Lerp(hipPos, adsPos, adsBlend) + new Vector3(0f, kickUp, kickBack);
        Matrix4x4 gunRoot = Matrix4x4.CreateRotationX(recoil * 0.06f) * Matrix4x4.CreateTranslation(basePos);

        void Part(Vector3 pos, Vector3 scale, Vector3 col, Vector3 em, float flash = 0f, float rotX = 0f)
        {
            Matrix4x4 m = Matrix4x4.CreateScale(scale) * (MathF.Abs(rotX) > 0.001f ? Matrix4x4.CreateRotationX(rotX) : Matrix4x4.Identity) * Matrix4x4.CreateTranslation(pos) * gunRoot;
            DrawMesh(_boxMesh, m, col, em, flash);
        }

        Vector3 receiver = new(0.11f, 0.13f, 0.18f);
        Vector3 polymer = new(0.17f, 0.20f, 0.26f);
        Vector3 steel = new(0.26f, 0.30f, 0.38f);
        Vector3 optic = new(0.22f, 0.78f, 0.98f);

        switch (weapon)
        {
            case TrainingWeaponKind.Pistol:
                Part(new(0f, -0.025f, 0.01f), new(0.036f, 0.030f, 0.21f), polymer, gridAccent * 0.18f);
                Part(new(0f, -0.085f, 0.075f), new(0.034f, 0.105f, 0.046f), receiver, gridAccent * 0.12f, 0f, 0.22f);
                Part(new(0f, 0.012f, -0.01f + kickBack * 0.7f), new(0.034f, 0.034f, 0.235f), steel, gridAccent * 0.26f);
                Part(new(0f, 0.032f, -0.11f), new(0.008f, 0.010f, 0.010f), optic, gridAccent * 1.5f, 0.7f);
                break;
            case TrainingWeaponKind.Smg:
                Part(new(0f, -0.006f, 0.03f), new(0.050f, 0.064f, 0.24f), receiver, gridAccent * 0.25f);
                Part(new(0f, -0.004f, -0.15f), new(0.042f, 0.050f, 0.14f), polymer, gridAccent * 0.35f);
                Part(new(0f, 0f, -0.29f), new(0.034f, 0.034f, 0.16f), new(0.13f, 0.16f, 0.22f), gridAccent * 0.30f);
                Part(new(0f, -0.108f, -0.05f), new(0.024f, 0.138f, 0.036f), polymer, gridAccent * 0.20f, 0f, -0.14f);
                Part(new(0f, 0.044f, 0.02f), new(0.034f, 0.030f, 0.058f), receiver, gridAccent * 0.45f);
                break;
            case TrainingWeaponKind.Shotgun:
                Part(new(0f, -0.006f, 0.04f), new(0.058f, 0.068f, 0.28f), receiver, gridAccent * 0.24f);
                Part(new(0f, 0.012f, -0.30f), new(0.028f, 0.028f, 0.42f), steel, gridAccent * 0.18f);
                Part(new(0f, -0.022f, -0.22f + kickBack * 0.9f), new(0.052f, 0.048f, 0.17f), receiver, gridAccent * 0.38f);
                Part(new(0f, -0.024f, 0.25f), new(0.046f, 0.088f, 0.19f), polymer, gridAccent * 0.14f);
                break;
            case TrainingWeaponKind.Sniper:
                Part(new(0f, -0.010f, 0.04f), new(0.056f, 0.072f, 0.36f), receiver, gridAccent * 0.22f);
                Part(new(0f, 0.004f, -0.45f), new(0.024f, 0.024f, 0.48f), steel, gridAccent * 0.14f);
                Part(new(0f, 0.066f, -0.03f), new(0.046f, 0.046f, 0.26f), new(0.09f, 0.11f, 0.15f), gridAccent * 0.34f);
                break;
            default:
                Part(new(0f, -0.008f, 0.03f), new(0.054f, 0.068f, 0.30f), receiver, gridAccent * 0.24f);
                Part(new(0f, -0.004f, -0.22f), new(0.046f, 0.052f, 0.24f), polymer, gridAccent * 0.32f);
                Part(new(0f, 0.002f, -0.40f), new(0.022f, 0.022f, 0.18f), steel, gridAccent * 0.16f);
                Part(new(0f, 0.022f, -0.18f), new(0.007f, 0.008f, 0.26f), new(0.75f, 0.88f, 1f), gridAccent * 1.25f, 0.55f);
                Part(new(0f, -0.095f, -0.02f), new(0.032f, 0.115f, 0.058f), polymer, gridAccent * 0.15f, 0f, -0.20f);
                Part(new(0f, 0.044f, 0.01f), new(0.044f, 0.034f, 0.082f), receiver, gridAccent * 0.45f);
                break;
        }
    }

    private void DrawBoxPart(Vector3 pos, Vector3 scale, Vector3 baseColor, Vector3 emissive, float flash = 0f)
        => DrawMesh(_boxMesh, Matrix4x4.CreateScale(scale) * Matrix4x4.CreateTranslation(pos), baseColor, emissive, flash);

    private void DrawMesh(GlMesh? mesh, Matrix4x4 model, Vector3 baseColor, Vector3 emissive, float flash)
    {
        if (mesh is null) return;
        SetMatrix4(_targetProg, "uModel", model);
        SetVec3(_targetProg, "uBaseColor", baseColor);
        SetVec3(_targetProg, "uEmissiveColor", emissive);
        GLES30.GlUniform1f(GLES30.GlGetUniformLocation(_targetProg, "uHitFlash"), flash);
        mesh.Draw();
    }

    public static bool TryProjectWorldToScreen(
        Vector3 worldPos,
        MobileTrainingEngine engine,
        int width,
        int height,
        float fovDegrees,
        out Vector2 screenPos)
    {
        float aspect = width / (float)Math.Max(1, height);
        Matrix4x4 proj = Matrix4x4.CreatePerspectiveFieldOfView(Math.Clamp(fovDegrees, 28f, 128f) * (MathF.PI / 180f), aspect, 0.1f, 200f);
        Vector3 camPos = engine.GetCameraPosition();
        Matrix4x4 view = Matrix4x4.CreateLookAt(camPos, camPos + engine.GetLookDirection(), Vector3.UnitY);
        if (MathF.Abs(engine.CameraRollRadians) > 0.0005f)
            view *= Matrix4x4.CreateRotationZ(engine.CameraRollRadians);

        Vector4 clip = Vector4.Transform(Vector4.Transform(new Vector4(worldPos, 1f), view), proj);
        if (clip.W <= 0.05f)
        {
            screenPos = Vector2.Zero;
            return false;
        }
        float invW = 1f / clip.W;
        float ndcX = clip.X * invW;
        float ndcY = clip.Y * invW;
        if (ndcX < -1.15f || ndcX > 1.15f || ndcY < -1.15f || ndcY > 1.15f)
        {
            screenPos = Vector2.Zero;
            return false;
        }
        screenPos = new Vector2((ndcX * 0.5f + 0.5f) * width, (0.5f - ndcY * 0.5f) * height);
        return true;
    }

    private void SetMatrix4(int prog, string name, Matrix4x4 m)
    {
        _matBuf[0] = m.M11; _matBuf[1] = m.M12; _matBuf[2] = m.M13; _matBuf[3] = m.M14;
        _matBuf[4] = m.M21; _matBuf[5] = m.M22; _matBuf[6] = m.M23; _matBuf[7] = m.M24;
        _matBuf[8] = m.M31; _matBuf[9] = m.M32; _matBuf[10] = m.M33; _matBuf[11] = m.M34;
        _matBuf[12] = m.M41; _matBuf[13] = m.M42; _matBuf[14] = m.M43; _matBuf[15] = m.M44;
        GLES30.GlUniformMatrix4fv(GLES30.GlGetUniformLocation(prog, name), 1, false, _matBuf, 0);
    }

    private static void SetVec3(int prog, string name, Vector3 v)
        => GLES30.GlUniform3f(GLES30.GlGetUniformLocation(prog, name), v.X, v.Y, v.Z);

    private static int CompileProgram(string vertSrc, string fragSrc)
    {
        int vs = CompileShader(GLES30.GlVertexShader, vertSrc);
        int fs = CompileShader(GLES30.GlFragmentShader, fragSrc);
        int prog = GLES30.GlCreateProgram();
        GLES30.GlAttachShader(prog, vs);
        GLES30.GlAttachShader(prog, fs);
        GLES30.GlLinkProgram(prog);
        GLES30.GlDeleteShader(vs);
        GLES30.GlDeleteShader(fs);
        return prog;
    }

    private static int CompileShader(int type, string src)
    {
        int s = GLES30.GlCreateShader(type);
        GLES30.GlShaderSource(s, src);
        GLES30.GlCompileShader(s);
        return s;
    }

    private sealed class GlMesh
    {
        private readonly int _vao;
        private readonly int _indexCount;
        public GlMesh(float[] vertices, int[] indices)
        {
            _indexCount = indices.Length;
            int[] vaos = new int[1], bufs = new int[2];
            GLES30.GlGenVertexArrays(1, vaos, 0);
            GLES30.GlGenBuffers(2, bufs, 0);
            _vao = vaos[0];
            GLES30.GlBindVertexArray(_vao);

            var vBuf = ByteBuffer.AllocateDirect(vertices.Length * 4).Order(ByteOrder.NativeOrder()!).AsFloatBuffer();
            vBuf.Put(vertices); vBuf.Position(0);
            GLES30.GlBindBuffer(GLES30.GlArrayBuffer, bufs[0]);
            GLES30.GlBufferData(GLES30.GlArrayBuffer, vertices.Length * 4, vBuf, GLES30.GlStaticDraw);

            var iBuf = ByteBuffer.AllocateDirect(indices.Length * 4).Order(ByteOrder.NativeOrder()!).AsIntBuffer();
            iBuf.Put(indices); iBuf.Position(0);
            GLES30.GlBindBuffer(GLES30.GlElementArrayBuffer, bufs[1]);
            GLES30.GlBufferData(GLES30.GlElementArrayBuffer, indices.Length * 4, iBuf, GLES30.GlStaticDraw);

            const int stride = 6 * 4;
            GLES30.GlEnableVertexAttribArray(0);
            GLES30.GlVertexAttribPointer(0, 3, GLES30.GlFloat, false, stride, 0);
            GLES30.GlEnableVertexAttribArray(1);
            GLES30.GlVertexAttribPointer(1, 3, GLES30.GlFloat, false, stride, 3 * 4);
            GLES30.GlBindVertexArray(0);
        }

        public void Draw()
        {
            GLES30.GlBindVertexArray(_vao);
            GLES30.GlDrawElements(GLES30.GlTriangles, _indexCount, GLES30.GlUnsignedInt, 0);
            GLES30.GlBindVertexArray(0);
        }
    }

    private static GlMesh CreateBoxMesh()
    {
        float[] v =
        [
            -0.5f,-0.5f, 0.5f, 0,0,1,  0.5f,-0.5f, 0.5f, 0,0,1,  0.5f, 0.5f, 0.5f, 0,0,1, -0.5f, 0.5f, 0.5f, 0,0,1,
             0.5f,-0.5f,-0.5f, 0,0,-1,-0.5f,-0.5f,-0.5f, 0,0,-1,-0.5f, 0.5f,-0.5f, 0,0,-1, 0.5f, 0.5f,-0.5f, 0,0,-1,
            -0.5f, 0.5f, 0.5f, 0,1,0,  0.5f, 0.5f, 0.5f, 0,1,0,  0.5f, 0.5f,-0.5f, 0,1,0, -0.5f, 0.5f,-0.5f, 0,1,0,
            -0.5f,-0.5f,-0.5f, 0,-1,0, 0.5f,-0.5f,-0.5f, 0,-1,0, 0.5f,-0.5f, 0.5f, 0,-1,0,-0.5f,-0.5f, 0.5f, 0,-1,0,
             0.5f,-0.5f, 0.5f, 1,0,0,  0.5f,-0.5f,-0.5f, 1,0,0,  0.5f, 0.5f,-0.5f, 1,0,0,  0.5f, 0.5f, 0.5f, 1,0,0,
            -0.5f,-0.5f,-0.5f,-1,0,0, -0.5f,-0.5f, 0.5f,-1,0,0, -0.5f, 0.5f, 0.5f,-1,0,0, -0.5f, 0.5f,-0.5f,-1,0,0,
        ];
        int[] idx = new int[36];
        for (int f = 0; f < 6; f++)
        {
            int b = f * 4, o = f * 6;
            idx[o] = b; idx[o + 1] = b + 1; idx[o + 2] = b + 2;
            idx[o + 3] = b; idx[o + 4] = b + 2; idx[o + 5] = b + 3;
        }
        return new GlMesh(v, idx);
    }

    private static GlMesh CreatePlaneMesh(float w, float d)
    {
        float hw = w * 0.5f, hd = d * 0.5f;
        float[] v = [-hw, 0, hd, 0, 1, 0, hw, 0, hd, 0, 1, 0, hw, 0, -hd, 0, 1, 0, -hw, 0, -hd, 0, 1, 0];
        int[] idx = [0, 1, 2, 0, 2, 3];
        return new GlMesh(v, idx);
    }

    private static GlMesh CreateSphereMesh(int seg = 20, int rings = 14)
    {
        var v = new List<float>();
        var idx = new List<int>();
        for (int y = 0; y <= rings; y++)
        {
            float phi = MathF.PI * y / rings;
            for (int x = 0; x <= seg; x++)
            {
                float theta = MathF.Tau * x / seg;
                float nx = MathF.Sin(phi) * MathF.Cos(theta);
                float ny = MathF.Cos(phi);
                float nz = MathF.Sin(phi) * MathF.Sin(theta);
                v.Add(nx); v.Add(ny); v.Add(nz); v.Add(nx); v.Add(ny); v.Add(nz);
            }
        }
        int row = seg + 1;
        for (int y = 0; y < rings; y++)
            for (int x = 0; x < seg; x++)
            {
                int a = y * row + x, b = a + row;
                idx.Add(a); idx.Add(b); idx.Add(a + 1);
                idx.Add(b); idx.Add(b + 1); idx.Add(a + 1);
            }
        return new GlMesh([.. v], [.. idx]);
    }

    private static GlMesh CreateTorusMesh(int mainSeg = 28, int tubeSeg = 8, float major = 1.18f, float minor = 0.045f)
    {
        var v = new List<float>();
        var idx = new List<int>();
        for (int i = 0; i <= mainSeg; i++)
        {
            float u = MathF.Tau * i / mainSeg;
            float cu = MathF.Cos(u), su = MathF.Sin(u);
            for (int j = 0; j <= tubeSeg; j++)
            {
                float tv = MathF.Tau * j / tubeSeg;
                float cv = MathF.Cos(tv), sv = MathF.Sin(tv);
                float x = (major + minor * cv) * cu, y = minor * sv, z = (major + minor * cv) * su;
                v.Add(x); v.Add(y); v.Add(z); v.Add(cv * cu); v.Add(sv); v.Add(cv * su);
            }
        }
        int row = tubeSeg + 1;
        for (int i = 0; i < mainSeg; i++)
            for (int j = 0; j < tubeSeg; j++)
            {
                int a = i * row + j, b = (i + 1) * row + j;
                idx.Add(a); idx.Add(b); idx.Add(a + 1);
                idx.Add(b); idx.Add(b + 1); idx.Add(a + 1);
            }
        return new GlMesh([.. v], [.. idx]);
    }

    private const string SkyVert = """
        #version 300 es
        layout(location = 0) in vec3 aPos;
        uniform mat4 uModel;
        uniform mat4 uView;
        uniform mat4 uProjection;
        out vec3 vDir;
        void main() {
            vDir = normalize(aPos);
            gl_Position = uProjection * uView * uModel * vec4(aPos, 1.0);
        }
        """;

    private const string SkyFrag = """
        #version 300 es
        precision highp float;
        in vec3 vDir;
        uniform vec3 uSkyTopColor;
        uniform vec3 uSkyHorizonColor;
        uniform vec3 uSunGlowColor;
        uniform vec3 uLightDir;
        out vec4 FragColor;
        void main() {
            vec3 dir = normalize(vDir);
            float h = clamp(dir.y * 0.5 + 0.5, 0.0, 1.0);
            vec3 col = mix(uSkyHorizonColor, uSkyTopColor, pow(h, 0.85));
            float sunDot = max(dot(dir, normalize(-uLightDir)), 0.0);
            col += uSunGlowColor * pow(sunDot, 22.0) * 0.65;
            FragColor = vec4(col, 1.0);
        }
        """;

    private const string ArenaVert = """
        #version 300 es
        layout(location = 0) in vec3 aPos;
        layout(location = 1) in vec3 aNormal;
        uniform mat4 uModel;
        uniform mat4 uView;
        uniform mat4 uProjection;
        out vec3 vWorldPos;
        void main() {
            vec4 wp = uModel * vec4(aPos, 1.0);
            vWorldPos = wp.xyz;
            gl_Position = uProjection * uView * wp;
        }
        """;

    private const string ArenaFrag = """
        #version 300 es
        precision highp float;
        in vec3 vWorldPos;
        uniform vec3 uSurfaceColor;
        uniform vec3 uGridColor;
        uniform float uGridScale;
        uniform vec3 uCameraPos;
        uniform vec3 uFogColor;
        uniform vec3 uAmbientColor;
        uniform vec3 uLightDir;
        uniform vec3 uLightColor;
        uniform float uAmbientStrength;
        out vec4 FragColor;
        void main() {
            vec2 coord = vWorldPos.xz * uGridScale;
            vec2 grid = abs(fract(coord - 0.5) - 0.5) / fwidth(coord);
            float line = 1.0 - min(min(grid.x, grid.y), 1.0);
            vec2 maj = abs(fract(coord * 0.2 - 0.5) - 0.5) / fwidth(coord * 0.2);
            float majLine = 1.0 - min(min(maj.x, maj.y), 1.0);
            float ndl = max(dot(vec3(0.0, 1.0, 0.0), normalize(-uLightDir)), 0.0);
            vec3 lit = uSurfaceColor * (uAmbientColor * uAmbientStrength + uLightColor * ndl * 0.72);
            lit = mix(lit, uGridColor * 0.75, clamp(line * 0.35 + majLine * 0.65, 0.0, 1.0));
            float dist = length(vWorldPos - uCameraPos);
            float fog = 1.0 - exp(-pow(dist * 0.022, 2.0));
            FragColor = vec4(mix(lit, uFogColor, clamp(fog, 0.0, 0.85)), 1.0);
        }
        """;

    private const string TargetVert = """
        #version 300 es
        layout(location = 0) in vec3 aPos;
        layout(location = 1) in vec3 aNormal;
        uniform mat4 uModel;
        uniform mat4 uView;
        uniform mat4 uProjection;
        out vec3 vWorldPos;
        out vec3 vNormal;
        void main() {
            vec4 wp = uModel * vec4(aPos, 1.0);
            vWorldPos = wp.xyz;
            vNormal = normalize(mat3(uModel) * aNormal);
            gl_Position = uProjection * uView * wp;
        }
        """;

    private const string TargetFrag = """
        #version 300 es
        precision highp float;
        in vec3 vWorldPos;
        in vec3 vNormal;
        uniform vec3 uBaseColor;
        uniform vec3 uEmissiveColor;
        uniform float uHitFlash;
        uniform vec3 uCameraPos;
        uniform vec3 uLightDir;
        uniform vec3 uAmbientColor;
        uniform vec3 uLightColor;
        uniform vec3 uFogColor;
        uniform float uAmbientStrength;
        out vec4 FragColor;
        void main() {
            vec3 n = normalize(vNormal);
            float ndl = max(dot(n, normalize(-uLightDir)), 0.0);
            vec3 lit = uBaseColor * (uAmbientColor * uAmbientStrength + uLightColor * (ndl * 0.85 + 0.15)) + uEmissiveColor * 0.35;
            lit = mix(lit, vec3(1.0, 0.96, 0.85), clamp(uHitFlash, 0.0, 1.0));
            float dist = length(vWorldPos - uCameraPos);
            float fog = clamp(1.0 - exp(-pow(dist * 0.018, 2.0)), 0.0, 0.82);
            FragColor = vec4(mix(lit, uFogColor, fog), 1.0);
        }
        """;
}
