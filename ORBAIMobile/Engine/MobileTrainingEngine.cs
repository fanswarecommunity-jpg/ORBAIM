using System.Diagnostics;
using System.Numerics;
using ORBAIMobile.Core;
using ORBAIMobile.Scenarios;
using ORBAIMobile.Security;

namespace ORBAIMobile.Engine;

public readonly record struct MobileMoveInput(
    float MoveX,
    float MoveForward,
    bool SlidePressed,
    bool SlideHeld,
    bool JumpPressed,
    float MoveSpeed = 7.4f,
    float SlideBoostSpeed = 14.2f,
    TrainingWeaponKind ActiveWeapon = TrainingWeaponKind.AssaultRifle,
    bool EasySlide = true,
    bool AutoSprint = true);

public sealed class MobileTrainingEngine
{
    public const float StandEyeHeight = 1.75f;
    public const float SlideEyeHeight = 0.98f;
    public const float PlayerRadius = 0.55f;

    private readonly List<TargetEntity> _activeTargets = new(16);
    private readonly EnemyProjectile[] _enemyProjectiles;
    private int _projectileCursor;
    private readonly SparkParticle[] _sparks;
    private int _sparkCursor;
    private readonly Random _rng = new();
    private readonly List<double> _reactionSamplesMs = new(256);

    private ScenarioConfig _config = ScenarioPresets.All[0];
    private int _nextTargetId = 1;
    private float _elapsed;
    private float _spawnCooldown;
    private double _trackingTickAccum;

    private Vector3 _playerHorizontalVel;
    private Vector3 _slideDir;
    private float _eyeHeight = StandEyeHeight;
    private float _verticalVel;
    private float _groundOffset;
    private float _invulnTimer;
    private float _timeSinceDamaged = 5f;
    private float _headbobPhase;

    public IReadOnlyList<TargetEntity> ActiveTargets => _activeTargets;
    public IReadOnlyList<EnemyProjectile> EnemyProjectiles => _enemyProjectiles;
    public IReadOnlyList<SparkParticle> Sparks => _sparks;
    public ScenarioConfig ActiveConfig => _config;
    public ArenaMapId ActiveMapId { get; private set; } = ArenaMapId.ObsidianGrid;
    public SessionMetrics Metrics { get; } = new();
    public bool IsRunning { get; private set; }
    public bool IsPaused { get; private set; }
    public bool IsCompleted { get; private set; }
    public float YawRadians { get; set; }
    public float PitchRadians { get; set; }
    public float HitmarkerTimer { get; private set; }
    public float HeadshotTimer { get; private set; }
    public float WeaponRecoilTimer { get; private set; }
    public float AmbientTimeSeconds { get; private set; }
    public AntiCheatMonitor AntiCheat { get; } = new();

    public Vector3 PlayerPosition { get; private set; } = new(0f, StandEyeHeight, 0f);
    public bool IsSliding { get; private set; }
    public float SlideTimer { get; private set; }
    public float SlideCooldownTimer { get; private set; }
    public float CameraRollRadians { get; private set; }
    public float SlideFovBoost { get; private set; }
    public float PlayerHealth { get; private set; } = 100f;
    public float MaxPlayerHealth { get; private set; } = 100f;
    public float PlayerDamageFlashTimer { get; private set; }
    public Vector3 LastDamageSourcePos { get; private set; }
    public float LastDamageIndicatorTimer { get; private set; }
    public TrainingWeaponKind LastActiveWeapon { get; private set; } = TrainingWeaponKind.AssaultRifle;

    public event Action<bool>? HitOccurred;
    public event Action? MissOccurred;
    public event Action? SessionCompleted;
    public event Action? SlideOccurred;
    public event Action? PlayerDamaged;

    public MobileTrainingEngine()
    {
        _sparks = Array.ConvertAll(new SparkParticle[96], _ => new SparkParticle());
        _enemyProjectiles = Array.ConvertAll(new EnemyProjectile[64], _ => new EnemyProjectile());
    }

    public Vector3 GetCameraPosition() => PlayerPosition;

    public void SetActiveMap(ArenaMapId mapId)
    {
        ActiveMapId = mapId;
        if (_config.IsMovementCombatMode)
            PlayerPosition = ResolveCircleArenaCollision(PlayerPosition, PlayerRadius);
    }

    public void PreparePreview(ScenarioConfig config, ArenaMapId? mapId = null)
    {
        Start(config, mapId);
        IsRunning = false;
    }

    public void Start(ScenarioConfig config, ArenaMapId? mapId = null)
    {
        _config = config;
        ActiveMapId = mapId ?? config.DefaultMapId;
        _activeTargets.Clear();
        foreach (var s in _sparks) s.Active = false;
        foreach (var p in _enemyProjectiles) p.Active = false;
        _reactionSamplesMs.Clear();
        _elapsed = 0f;
        _spawnCooldown = 0f;
        _trackingTickAccum = 0;
        HitmarkerTimer = 0f;
        HeadshotTimer = 0f;
        WeaponRecoilTimer = 0f;
        YawRadians = 0f;
        PitchRadians = 0f;

        PlayerPosition = ResolveCircleArenaCollision(new Vector3(0f, StandEyeHeight, 0f), PlayerRadius);
        _playerHorizontalVel = Vector3.Zero;
        _slideDir = Vector3.Zero;
        _eyeHeight = StandEyeHeight;
        _verticalVel = 0f;
        _groundOffset = 0f;
        IsSliding = false;
        SlideTimer = 0f;
        SlideCooldownTimer = 0f;
        CameraRollRadians = 0f;
        SlideFovBoost = 0f;
        MaxPlayerHealth = 100f;
        PlayerHealth = 100f;
        PlayerDamageFlashTimer = 0f;
        LastDamageIndicatorTimer = 0f;
        LastDamageSourcePos = Vector3.Zero;
        _invulnTimer = 0.6f;
        _timeSinceDamaged = 5f;
        _headbobPhase = 0f;
        LastActiveWeapon = config.PreferredWeapon == TrainingWeaponKind.None ? TrainingWeaponKind.AssaultRifle : config.PreferredWeapon;

        Metrics.ScenarioId = config.Id;
        Metrics.ScenarioName = config.Name;
        Metrics.Difficulty = config.Difficulty;
        Metrics.Score = 0;
        Metrics.Hits = 0;
        Metrics.Misses = 0;
        Metrics.TargetsDestroyed = 0;
        Metrics.Headshots = 0;
        Metrics.AverageReactionMs = 0;
        Metrics.HitsPerMinute = 0;
        Metrics.ElapsedSeconds = 0;
        Metrics.TimeRemainingSeconds = config.DurationSeconds;
        Metrics.IsPersonalBest = false;

        IsRunning = true;
        IsPaused = false;
        IsCompleted = false;
        AntiCheat.BeginSession();

        for (int i = 0; i < config.TargetCount; i++)
            SpawnTarget();
    }

    public void SetPaused(bool paused)
    {
        if (IsRunning && !IsCompleted)
        {
            IsPaused = paused;
            AntiCheat.SetPaused(paused);
        }
    }

    public void FinishEarly()
    {
        if (IsCompleted) return;
        IsRunning = false;
        IsPaused = false;
        IsCompleted = true;
        double actualElapsed = Math.Max(1.0, _elapsed);
        Metrics.ElapsedSeconds = Math.Round(actualElapsed, 1);
        Metrics.TimeRemainingSeconds = Math.Max(0, _config.DurationSeconds - _elapsed);
        Metrics.HitsPerMinute = Math.Round(Metrics.Hits / (actualElapsed / 60.0), 1);
        SessionCompleted?.Invoke();
    }

    public void Update(float dt, float yawDeltaRad, float pitchDeltaRad, bool firePressed, bool fireHeld, MobileMoveInput move)
    {
        AmbientTimeSeconds += MathF.Max(0f, dt);
        if (HitmarkerTimer > 0f) HitmarkerTimer = MathF.Max(0f, HitmarkerTimer - dt);
        if (HeadshotTimer > 0f) HeadshotTimer = MathF.Max(0f, HeadshotTimer - dt);
        if (WeaponRecoilTimer > 0f) WeaponRecoilTimer = MathF.Max(0f, WeaponRecoilTimer - dt);
        if (PlayerDamageFlashTimer > 0f) PlayerDamageFlashTimer = MathF.Max(0f, PlayerDamageFlashTimer - dt);
        if (LastDamageIndicatorTimer > 0f) LastDamageIndicatorTimer = MathF.Max(0f, LastDamageIndicatorTimer - dt);
        UpdateSparks(dt);

        if (!IsRunning || IsPaused || IsCompleted) return;

        if (move.ActiveWeapon != TrainingWeaponKind.None)
            LastActiveWeapon = move.ActiveWeapon;

        AntiCheat.RecordFrame(dt);
        YawRadians += yawDeltaRad;
        PitchRadians = Math.Clamp(PitchRadians + pitchDeltaRad, -1.45f, 1.45f);

        _elapsed += dt;
        Metrics.ElapsedSeconds = _elapsed;
        Metrics.TimeRemainingSeconds = Math.Max(0, _config.DurationSeconds - _elapsed);
        if (_elapsed >= _config.DurationSeconds)
        {
            FinishSession();
            return;
        }

        if (_config.IsMovementCombatMode)
        {
            UpdatePlayerMovementAndSlide(dt, move);
            UpdateEnemyProjectiles(dt);
        }

        UpdateTargets(dt);

        if (_config.IsTrackingMode)
        {
            if (fireHeld)
            {
                _trackingTickAccum += dt;
                if (_trackingTickAccum >= 0.05)
                {
                    _trackingTickAccum -= 0.05;
                    EvaluateShot(isTrackingSample: true, move.ActiveWeapon);
                }
            }
        }
        else if (firePressed)
        {
            EvaluateShot(isTrackingSample: false, move.ActiveWeapon);
        }

        if (_activeTargets.Count < _config.TargetCount)
        {
            _spawnCooldown -= dt;
            if (_spawnCooldown <= 0f)
            {
                SpawnTarget();
                _spawnCooldown = 1f / Math.Max(0.5f, _config.SpawnRatePerSecond);
            }
        }

        Metrics.HitsPerMinute = _elapsed > 0.5f ? Math.Round(Metrics.Hits / (_elapsed / 60.0), 1) : 0;
    }

    public static Vector3 GetBotHeadCenter(TargetEntity target) => target.Position + new Vector3(0f, target.Radius * 1.18f, 0f);
    public static float GetBotHeadRadius(TargetEntity target) => target.Radius * 0.44f;

    public Vector3 GetLookDirection()
    {
        float cosPitch = MathF.Cos(PitchRadians);
        return Vector3.Normalize(new Vector3(MathF.Sin(YawRadians) * cosPitch, MathF.Sin(PitchRadians), -MathF.Cos(YawRadians) * cosPitch));
    }

    private void UpdatePlayerMovementAndSlide(float dt, MobileMoveInput move)
    {
        if (SlideCooldownTimer > 0f) SlideCooldownTimer = MathF.Max(0f, SlideCooldownTimer - dt);
        if (_invulnTimer > 0f) _invulnTimer = MathF.Max(0f, _invulnTimer - dt);

        _timeSinceDamaged += dt;
        if (_timeSinceDamaged >= 3.2f && PlayerHealth < MaxPlayerHealth)
            PlayerHealth = MathF.Min(MaxPlayerHealth, PlayerHealth + 14f * dt);

        Vector3 forwardXZ = new(MathF.Sin(YawRadians), 0f, -MathF.Cos(YawRadians));
        Vector3 rightXZ = new(MathF.Cos(YawRadians), 0f, MathF.Sin(YawRadians));
        Vector3 wishDir = forwardXZ * move.MoveForward + rightXZ * move.MoveX;
        if (wishDir.LengthSquared() > 0.001f)
            wishDir = Vector3.Normalize(wishDir);

        float baseWalkSpeed = Math.Clamp(move.MoveSpeed, 3.5f, 14f);
        float walkSpeed = move.AutoSprint ? baseWalkSpeed : baseWalkSpeed * 0.72f;
        float slideSpeed = Math.Clamp(move.SlideBoostSpeed, 8f, 22f);
        float slideDuration = move.EasySlide ? 0.62f : 0.56f;

        bool canSlide = move.EasySlide || wishDir.LengthSquared() > 0.01f || _playerHorizontalVel.LengthSquared() > 1.0f;
        if (move.SlidePressed && !IsSliding && SlideCooldownTimer <= 0f && canSlide)
        {
            IsSliding = true;
            SlideTimer = slideDuration;
            SlideCooldownTimer = move.EasySlide ? 0.68f : 0.85f;
            _slideDir = wishDir.LengthSquared() > 0.01f ? wishDir : forwardXZ;
            _playerHorizontalVel = _slideDir * slideSpeed;
            SlideOccurred?.Invoke();
        }

        if (move.JumpPressed && _groundOffset <= 0.02f)
        {
            _verticalVel = 6.6f;
            if (IsSliding)
            {
                IsSliding = false;
                SlideTimer = 0f;
            }
        }

        if (IsSliding)
        {
            SlideTimer -= dt;
            _playerHorizontalVel = _playerHorizontalVel * MathF.Exp(-2.25f * dt) + wishDir * (2.6f * dt);
            float elapsedSlide = slideDuration - SlideTimer;
            bool releaseCancels = !move.EasySlide && !move.SlideHeld && elapsedSlide > 0.16f;
            if (SlideTimer <= 0f || releaseCancels)
            {
                IsSliding = false;
                SlideTimer = 0f;
            }
        }
        else
        {
            Vector3 targetVel = wishDir * walkSpeed;
            _playerHorizontalVel += (targetVel - _playerHorizontalVel) * (1f - MathF.Exp(-14.5f * dt));
        }

        _verticalVel -= 18.5f * dt;
        _groundOffset = MathF.Max(0f, _groundOffset + _verticalVel * dt);
        if (_groundOffset <= 0f)
        {
            _groundOffset = 0f;
            if (_verticalVel < 0f) _verticalVel = 0f;
        }

        float horizSpeed = _playerHorizontalVel.Length();
        float bob = (!IsSliding && _groundOffset <= 0.02f && horizSpeed > 1.2f)
            ? MathF.Sin(_headbobPhase) * 0.028f * MathF.Min(1f, horizSpeed / walkSpeed) : 0f;
        if (!IsSliding && _groundOffset <= 0.02f && horizSpeed > 1.2f)
            _headbobPhase += dt * 11.5f;

        float targetEye = (IsSliding ? SlideEyeHeight : StandEyeHeight) + _groundOffset + bob;
        _eyeHeight += (targetEye - _eyeHeight) * (1f - MathF.Exp(-(IsSliding ? 18f : 12f) * dt));

        float lateralSpeed = Vector3.Dot(_playerHorizontalVel, rightXZ);
        float targetRoll = -Math.Clamp(lateralSpeed / slideSpeed, -1f, 1f) * (IsSliding ? 0.058f : 0.018f);
        CameraRollRadians += (targetRoll - CameraRollRadians) * (1f - MathF.Exp(-14f * dt));
        SlideFovBoost += ((IsSliding ? 5.5f : 0f) - SlideFovBoost) * (1f - MathF.Exp(-12f * dt));

        Vector3 nextPos = new(PlayerPosition.X + _playerHorizontalVel.X * dt, _eyeHeight, PlayerPosition.Z + _playerHorizontalVel.Z * dt);
        PlayerPosition = ResolveCircleArenaCollision(nextPos, PlayerRadius);
    }

    private Vector3 ResolveCircleArenaCollision(Vector3 pos, float radius)
    {
        float x = Math.Clamp(pos.X, ArenaCoverLayout.ArenaMinX + radius, ArenaCoverLayout.ArenaMaxX - radius);
        float z = Math.Clamp(pos.Z, ArenaCoverLayout.ArenaMinZ + radius, ArenaCoverLayout.ArenaMaxZ - radius);

        var obstacles = ArenaCoverLayout.GetObstaclesForMap(ActiveMapId, _config.IsMovementCombatMode);
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (var box in obstacles)
            {
                float minX = box.Center.X - box.HalfExtents.X;
                float maxX = box.Center.X + box.HalfExtents.X;
                float minZ = box.Center.Z - box.HalfExtents.Z;
                float maxZ = box.Center.Z + box.HalfExtents.Z;

                float closestX = Math.Clamp(x, minX, maxX);
                float closestZ = Math.Clamp(z, minZ, maxZ);
                float dx = x - closestX;
                float dz = z - closestZ;
                float distSq = dx * dx + dz * dz;

                if (distSq < radius * radius)
                {
                    if (distSq > 0.00001f)
                    {
                        float dist = MathF.Sqrt(distSq);
                        float push = radius - dist;
                        x += (dx / dist) * push;
                        z += (dz / dist) * push;
                    }
                    else
                    {
                        float penLeft = MathF.Abs(x - minX);
                        float penRight = MathF.Abs(maxX - x);
                        float penTop = MathF.Abs(z - minZ);
                        float penBot = MathF.Abs(maxZ - z);
                        float minPen = MathF.Min(MathF.Min(penLeft, penRight), MathF.Min(penTop, penBot));
                        if (minPen == penLeft) x = minX - radius;
                        else if (minPen == penRight) x = maxX + radius;
                        else if (minPen == penTop) z = minZ - radius;
                        else z = maxZ + radius;
                    }
                }
            }

            x = Math.Clamp(x, ArenaCoverLayout.ArenaMinX + radius, ArenaCoverLayout.ArenaMaxX - radius);
            z = Math.Clamp(z, ArenaCoverLayout.ArenaMinZ + radius, ArenaCoverLayout.ArenaMaxZ - radius);
        }

        return new Vector3(x, pos.Y, z);
    }

    private void UpdateEnemyProjectiles(float dt)
    {
        foreach (var proj in _enemyProjectiles)
        {
            if (!proj.Active) continue;
            proj.Life += dt;
            if (proj.Life >= proj.MaxLife) { proj.Active = false; continue; }

            Vector3 prev = proj.Position;
            Vector3 step = proj.Velocity * dt;
            float stepLen = step.Length();
            if (stepLen <= 0.0001f) continue;

            Vector3 dir = step / stepLen;
            if (TryIntersectRayCover(prev, dir, stepLen, out float coverT))
            {
                EmitSparks(prev + dir * coverT, 4);
                proj.Active = false;
                continue;
            }

            Vector3 playerBody = new(PlayerPosition.X, MathF.Max(0.65f, PlayerPosition.Y - 0.30f), PlayerPosition.Z);
            float hitRadius = IsSliding ? 0.34f : 0.44f;
            if (IntersectRaySphere(prev, dir, playerBody, hitRadius, out float hitT) && hitT <= stepLen)
            {
                proj.Active = false;
                ApplyPlayerDamage(proj.Damage, proj.OriginPos);
                continue;
            }
            proj.Position = prev + step;
        }
    }

    private void ApplyPlayerDamage(float amount, Vector3 sourcePos)
    {
        if (_invulnTimer > 0f) return;
        PlayerHealth -= amount;
        PlayerDamageFlashTimer = 0.28f;
        LastDamageSourcePos = sourcePos;
        LastDamageIndicatorTimer = 1.15f;
        _timeSinceDamaged = 0f;
        PlayerDamaged?.Invoke();

        if (PlayerHealth <= 0f)
        {
            PlayerHealth = MaxPlayerHealth;
            _invulnTimer = 1.25f;
            Metrics.Score = Math.Max(0, Metrics.Score - 150);
        }
    }

    private void SpawnEnemyProjectile(TargetEntity bot)
    {
        var proj = _enemyProjectiles[_projectileCursor];
        _projectileCursor = (_projectileCursor + 1) % _enemyProjectiles.Length;

        Vector3 muzzleOrigin = bot.Position + new Vector3(MathF.Sin(bot.BotFacingYaw) * (bot.Radius * 0.72f), bot.Radius * 0.20f, MathF.Cos(bot.BotFacingYaw) * (bot.Radius * 0.72f));
        Vector3 targetPoint = IsSliding && _rng.NextDouble() < 0.45
            ? new Vector3(PlayerPosition.X, StandEyeHeight - 0.15f, PlayerPosition.Z)
            : new Vector3(PlayerPosition.X, PlayerPosition.Y - 0.18f, PlayerPosition.Z) - _playerHorizontalVel * 0.04f;

        Vector3 baseDir = Vector3.Normalize(targetPoint - muzzleOrigin);
        float spread = IsSliding ? 0.055f : 0.038f;
        Vector3 jitter = new(((float)_rng.NextDouble() * 2f - 1f) * spread, ((float)_rng.NextDouble() * 2f - 1f) * spread * 0.65f, ((float)_rng.NextDouble() * 2f - 1f) * spread);
        Vector3 shotDir = Vector3.Normalize(baseDir + jitter);

        proj.OriginPos = muzzleOrigin;
        proj.Position = muzzleOrigin + shotDir * 0.25f;
        proj.Velocity = shotDir * 29.5f;
        proj.Life = 0f;
        proj.MaxLife = 2.0f;
        proj.Damage = 13f;
        proj.Active = true;
        bot.MuzzleFlashTimer = 0.09f;
    }

    private void UpdateSparks(float dt)
    {
        foreach (var s in _sparks)
        {
            if (!s.Active) continue;
            s.Life += dt;
            if (s.Life >= s.MaxLife) { s.Active = false; continue; }
            s.Velocity.Y -= 16f * dt;
            s.Position += s.Velocity * dt;
        }
    }

    private void EmitSparks(Vector3 origin, int count)
    {
        for (int i = 0; i < count; i++)
        {
            var s = _sparks[_sparkCursor];
            _sparkCursor = (_sparkCursor + 1) % _sparks.Length;
            s.Active = true;
            s.Life = 0f;
            s.MaxLife = 0.22f + (float)_rng.NextDouble() * 0.16f;
            s.Position = origin;
            s.Velocity = new Vector3(((float)_rng.NextDouble() - 0.5f) * 9f, ((float)_rng.NextDouble() - 0.2f) * 8f, ((float)_rng.NextDouble() - 0.5f) * 9f);
        }
    }

    private void UpdateTargets(float dt)
    {
        if (_config.IsMovementCombatMode)
        {
            UpdateCombatBots(dt);
            return;
        }

        float halfSpanX = _config.TargetDistance * 0.42f;
        bool isBot = _config.VisualKind == TargetVisualKind.Bot;
        float minY = isBot ? 1.35f : 1.1f;
        float maxY = isBot ? 2.55f : 5.2f;

        foreach (var target in _activeTargets)
        {
            if (target.HitFlash > 0f) target.HitFlash = MathF.Max(0f, target.HitFlash - dt * 8f);
            if (target.MuzzleFlashTimer > 0f) target.MuzzleFlashTimer = MathF.Max(0f, target.MuzzleFlashTimer - dt);

            float actualHpRatio = target.MaxHealth > 0f ? Math.Clamp(target.Health / target.MaxHealth, 0f, 1f) : 1f;
            target.DisplayHpNormalized += (actualHpRatio - target.DisplayHpNormalized) * (1f - MathF.Exp(-14f * dt));
            target.BotFacingYaw = 0f;

            if (_config.TargetSpeed <= 0f) continue;

            target.Position += target.Velocity * dt;
            target.DirectionTimer -= dt;
            target.StridePhase += dt * MathF.Max(1.5f, MathF.Abs(target.Velocity.X) * 2.1f);

            if ((_config.Kind == ScenarioKind.ReactiveTracking || _config.Kind == ScenarioKind.DummyPractice) && target.DirectionTimer <= 0f)
            {
                target.DirectionTimer = _config.Kind == ScenarioKind.DummyPractice ? 0.60f + (float)_rng.NextDouble() * 0.90f : 0.35f + (float)_rng.NextDouble() * 0.65f;
                float dir = _rng.Next(0, 2) == 0 ? -1f : 1f;
                target.Velocity.X = dir * _config.TargetSpeed * (_config.Kind == ScenarioKind.DummyPractice ? 0.72f + (float)_rng.NextDouble() * 0.40f : 1f);
                target.Velocity.Y = ((float)_rng.NextDouble() - 0.5f) * 0.85f;
            }
            else if (_config.Kind == ScenarioKind.SniperPractice && target.DirectionTimer <= 0f)
            {
                target.DirectionTimer = 0.85f + (float)_rng.NextDouble() * 1.15f;
                target.Velocity.X = (_rng.Next(0, 3) == 0 ? 0f : (_rng.Next(0, 2) == 0 ? -1f : 1f)) * _config.TargetSpeed;
                target.Velocity.Y = 0f;
            }

            if (MathF.Abs(target.Position.X) > halfSpanX)
            {
                target.Position.X = Math.Clamp(target.Position.X, -halfSpanX, halfSpanX);
                target.Velocity.X = -target.Velocity.X;
            }
            if (target.Position.Y < minY || target.Position.Y > maxY)
            {
                target.Position.Y = Math.Clamp(target.Position.Y, minY, maxY);
                target.Velocity.Y = -target.Velocity.Y;
            }
        }
    }

    private void UpdateCombatBots(float dt)
    {
        float speedBase = MathF.Max(2.8f, _config.TargetSpeed);
        foreach (var bot in _activeTargets)
        {
            if (bot.HitFlash > 0f) bot.HitFlash = MathF.Max(0f, bot.HitFlash - dt * 8f);
            if (bot.MuzzleFlashTimer > 0f) bot.MuzzleFlashTimer = MathF.Max(0f, bot.MuzzleFlashTimer - dt);

            float actualHpRatio = bot.MaxHealth > 0f ? Math.Clamp(bot.Health / bot.MaxHealth, 0f, 1f) : 1f;
            bot.DisplayHpNormalized += (actualHpRatio - bot.DisplayHpNormalized) * (1f - MathF.Exp(-14f * dt));

            Vector3 toPlayerXZ = new(PlayerPosition.X - bot.Position.X, 0f, PlayerPosition.Z - bot.Position.Z);
            float distToPlayer = MathF.Max(0.1f, toPlayerXZ.Length());
            Vector3 forwardToPlayer = toPlayerXZ / distToPlayer;
            Vector3 tangent = new(-forwardToPlayer.Z, 0f, forwardToPlayer.X);

            float desiredYaw = MathF.Atan2(forwardToPlayer.X, forwardToPlayer.Z);
            bot.BotFacingYaw += WrapAngle(desiredYaw - bot.BotFacingYaw) * (1f - MathF.Exp(-10f * dt));

            Vector3 botEye = bot.Position + new Vector3(0f, bot.Radius * 0.9f, 0f);
            Vector3 playerChest = new(PlayerPosition.X, MathF.Max(0.8f, PlayerPosition.Y - 0.15f), PlayerPosition.Z);
            bool hasLos = HasLineOfSight(botEye, playerChest);

            bot.DirectionTimer -= dt;
            bot.FireCooldownTimer -= dt;

            if (bot.AiState == BotAiState.AimingTelegraph)
            {
                bot.FireChargeTimer -= dt;
                bot.Velocity *= MathF.Exp(-9f * dt);
                if (!hasLos) { bot.AiState = BotAiState.Flanking; bot.FireCooldownTimer = 0.45f; }
                else if (bot.FireChargeTimer <= 0f) { bot.AiState = BotAiState.FiringBurst; bot.BurstShotsRemaining = 3; bot.FireChargeTimer = 0f; }
            }
            else if (bot.AiState == BotAiState.FiringBurst)
            {
                bot.FireChargeTimer -= dt;
                bot.Velocity = tangent * (bot.StrafeSign * speedBase * 0.42f);
                if (bot.FireChargeTimer <= 0f && bot.BurstShotsRemaining > 0)
                {
                    if (hasLos) SpawnEnemyProjectile(bot);
                    bot.BurstShotsRemaining--;
                    bot.FireChargeTimer = 0.16f;
                }
                if (bot.BurstShotsRemaining <= 0)
                {
                    bot.AiState = BotAiState.Flanking;
                    bot.StrafeSign = _rng.Next(0, 2) == 0 ? 1f : -1f;
                    bot.DirectionTimer = 0.7f + (float)_rng.NextDouble() * 0.9f;
                    bot.FireCooldownTimer = 1.05f + (float)_rng.NextDouble() * 0.95f;
                }
            }
            else
            {
                if (bot.DirectionTimer <= 0f)
                {
                    bot.DirectionTimer = 0.65f + (float)_rng.NextDouble() * 0.95f;
                    bot.StrafeSign = _rng.Next(0, 2) == 0 ? 1f : -1f;
                    bot.AiState = distToPlayer > 11.5f ? BotAiState.Advancing : BotAiState.Flanking;
                }

                float radialScale = distToPlayer > 12f ? 0.85f : (distToPlayer < 4.5f ? -0.65f : 0.15f);
                float strafeScale = hasLos ? 0.88f : 1.05f;
                Vector3 desiredMove = forwardToPlayer * radialScale + tangent * (bot.StrafeSign * strafeScale);
                if (desiredMove.LengthSquared() > 0.001f) desiredMove = Vector3.Normalize(desiredMove) * speedBase;
                bot.Velocity += (desiredMove - bot.Velocity) * (1f - MathF.Exp(-8f * dt));

                if (hasLos && bot.FireCooldownTimer <= 0f && distToPlayer < 22f)
                {
                    bot.AiState = BotAiState.AimingTelegraph;
                    bot.FireChargeTimer = 0.42f;
                }
            }

            Vector3 nextBotPos = ResolveCircleArenaCollision(new Vector3(bot.Position.X + bot.Velocity.X * dt, 1.52f, bot.Position.Z + bot.Velocity.Z * dt), bot.Radius * 1.15f);
            foreach (var other in _activeTargets)
            {
                if (ReferenceEquals(other, bot) || !other.Active) continue;
                Vector2 sep = new(nextBotPos.X - other.Position.X, nextBotPos.Z - other.Position.Z);
                float minSep = bot.Radius + other.Radius + 0.6f;
                float dSq = sep.LengthSquared();
                if (dSq > 0.0001f && dSq < minSep * minSep)
                {
                    float d = MathF.Sqrt(dSq);
                    Vector2 push = (sep / d) * ((minSep - d) * 0.5f);
                    nextBotPos.X += push.X;
                    nextBotPos.Z += push.Y;
                }
            }
            bot.Position = nextBotPos;
            bot.StridePhase += dt * MathF.Max(1.2f, MathF.Sqrt(bot.Velocity.X * bot.Velocity.X + bot.Velocity.Z * bot.Velocity.Z) * 2.2f);
        }
    }

    private void EvaluateShot(bool isTrackingSample, TrainingWeaponKind weapon)
    {
        Vector3 rayOrigin = GetCameraPosition();
        Vector3 rayDir = GetLookDirection();
        WeaponRecoilTimer = WeaponCatalog.GetRecoilDuration(weapon, _config.IsTrackingMode);

        if (weapon == TrainingWeaponKind.Shotgun && !isTrackingSample)
        {
            EvaluateShotgunBlast(rayOrigin, rayDir);
            return;
        }

        if (TraceWeaponRay(rayOrigin, rayDir, out TargetEntity? hitTarget, out bool hs, out float bestDist))
        {
            RegisterWeaponHit(hitTarget!, hs, rayOrigin + rayDir * bestDist, isTrackingSample, 1f);
        }
        else
        {
            if (_config.IsMovementCombatMode && TryIntersectRayCover(rayOrigin, rayDir, 60f, out float wallDist))
                EmitSparks(rayOrigin + rayDir * wallDist, 4);
            Metrics.Misses++;
            AntiCheat.RecordShot(hit: false);
            if (!isTrackingSample)
            {
                Metrics.Score = Math.Max(0, Metrics.Score - 15);
                MissOccurred?.Invoke();
            }
        }
    }

    private void EvaluateShotgunBlast(Vector3 rayOrigin, Vector3 rayDir)
    {
        Vector3 worldUp = MathF.Abs(rayDir.Y) > 0.95f ? Vector3.UnitX : Vector3.UnitY;
        Vector3 right = Vector3.Normalize(Vector3.Cross(rayDir, worldUp));
        Vector3 up = Vector3.Normalize(Vector3.Cross(right, rayDir));

        const float spread = 0.028f;
        (float sx, float sy)[] offsets = [(0f, 0f), (-spread, spread * 0.55f), (spread, spread * 0.55f), (-spread * 0.65f, -spread * 0.85f), (spread * 0.65f, -spread * 0.85f)];
        var hitMap = new Dictionary<TargetEntity, (int Pellets, bool Headshot, Vector3 LastPoint)>();

        foreach (var (sx, sy) in offsets)
        {
            Vector3 pelletDir = Vector3.Normalize(rayDir + right * sx + up * sy);
            if (TraceWeaponRay(rayOrigin, pelletDir, out var tgt, out bool hs, out float dist) && tgt is not null)
            {
                Vector3 pt = rayOrigin + pelletDir * dist;
                hitMap[tgt] = hitMap.TryGetValue(tgt, out var cur) ? (cur.Pellets + 1, cur.Headshot || hs, pt) : (1, hs, pt);
            }
            else if (_config.IsMovementCombatMode && TryIntersectRayCover(rayOrigin, pelletDir, 45f, out float wDist))
                EmitSparks(rayOrigin + pelletDir * wDist, 2);
        }

        if (hitMap.Count == 0)
        {
            Metrics.Misses++;
            AntiCheat.RecordShot(hit: false);
            Metrics.Score = Math.Max(0, Metrics.Score - 15);
            MissOccurred?.Invoke();
            return;
        }

        Metrics.Hits++;
        HitmarkerTimer = 0.16f;
        if (hitMap.Values.Any(v => v.Headshot)) { Metrics.Headshots++; HeadshotTimer = 0.42f; }

        var primary = hitMap.Keys.First();
        double elapsedSinceSpawn = (Stopwatch.GetTimestamp() * 1000L / Stopwatch.Frequency) - primary.SpawnTimestampMs;
        double reaction = Math.Max(75.0, elapsedSinceSpawn);
        _reactionSamplesMs.Add(reaction);
        Metrics.AverageReactionMs = Math.Round(_reactionSamplesMs.Average(), 1);
        AntiCheat.RecordShot(hit: true, reactionMs: elapsedSinceSpawn >= 75.0 ? elapsedSinceSpawn : null);

        bool destroyedAny = false;
        foreach (var (target, info) in hitMap)
        {
            target.HitFlash = 1f;
            target.LastHitWasHeadshot = info.Headshot;
            float dmg = target.VisualKind == TargetVisualKind.Bot ? (info.Headshot ? 36f : 24f) * info.Pellets : 1.5f;
            target.Health = MathF.Max(0f, target.Health - dmg);
            int pts = target.VisualKind == TargetVisualKind.Bot ? (info.Headshot ? 140 : 90) : 100;
            Metrics.Score += (int)(pts * (0.5 + Metrics.AccuracyPercent / 100.0));

            if (target.Health <= 0f)
            {
                destroyedAny = true;
                Metrics.TargetsDestroyed++;
                EmitSparks(info.Headshot ? GetBotHeadCenter(target) : target.Position, 12);
                _activeTargets.Remove(target);
                if (_config.IsMovementCombatMode) PlayerHealth = MathF.Min(MaxPlayerHealth, PlayerHealth + 20f);
                if (_activeTargets.Count < _config.TargetCount) SpawnTarget();
            }
            else EmitSparks(info.LastPoint, 3);
        }
        HitOccurred?.Invoke(destroyedAny);
    }

    private bool TraceWeaponRay(Vector3 rayOrigin, Vector3 rayDir, out TargetEntity? hitTarget, out bool hitWasHeadshot, out float bestDist)
    {
        hitTarget = null;
        hitWasHeadshot = false;
        bestDist = float.MaxValue;

        if (_config.IsMovementCombatMode && TryIntersectRayCover(rayOrigin, rayDir, 120f, out float coverDist))
            bestDist = coverDist;

        foreach (var target in _activeTargets)
        {
            if (!target.Active) continue;
            if (target.VisualKind == TargetVisualKind.Bot)
            {
                if (IntersectRaySphere(rayOrigin, rayDir, GetBotHeadCenter(target), GetBotHeadRadius(target), out float tHead) && tHead < bestDist)
                {
                    bestDist = tHead; hitTarget = target; hitWasHeadshot = true;
                }
                if (IntersectRaySphere(rayOrigin, rayDir, target.Position, target.Radius * 0.78f, out float tChest) && tChest < bestDist)
                {
                    bestDist = tChest; hitTarget = target; hitWasHeadshot = false;
                }
                if (IntersectRaySphere(rayOrigin, rayDir, target.Position - new Vector3(0f, target.Radius * 0.85f, 0f), target.Radius * 0.65f, out float tLower) && tLower < bestDist)
                {
                    bestDist = tLower; hitTarget = target; hitWasHeadshot = false;
                }
            }
            else if (IntersectRaySphere(rayOrigin, rayDir, target.Position, target.Radius, out float t) && t < bestDist)
            {
                bestDist = t; hitTarget = target; hitWasHeadshot = false;
            }
        }
        return hitTarget is not null;
    }

    private void RegisterWeaponHit(TargetEntity hitTarget, bool hitWasHeadshot, Vector3 hitPoint, bool isTrackingSample, float damageScale)
    {
        Metrics.Hits++;
        HitmarkerTimer = 0.14f;
        hitTarget.HitFlash = 1f;
        hitTarget.LastHitWasHeadshot = hitWasHeadshot;
        if (hitWasHeadshot) { Metrics.Headshots++; HeadshotTimer = 0.42f; }

        double? reactionSample = null;
        if (!isTrackingSample)
        {
            double elapsedSinceSpawn = (Stopwatch.GetTimestamp() * 1000L / Stopwatch.Frequency) - hitTarget.SpawnTimestampMs;
            double reaction = Math.Max(75.0, elapsedSinceSpawn);
            _reactionSamplesMs.Add(reaction);
            Metrics.AverageReactionMs = Math.Round(_reactionSamplesMs.Average(), 1);
            if (elapsedSinceSpawn >= 75.0) reactionSample = elapsedSinceSpawn;
        }
        AntiCheat.RecordShot(hit: true, reactionMs: reactionSample);

        float damage = ComputeHitDamage(hitTarget, hitWasHeadshot) * damageScale;
        hitTarget.Health = MathF.Max(0f, hitTarget.Health - damage);

        int basePts = _config.Kind switch
        {
            ScenarioKind.SniperPractice => hitWasHeadshot ? 185 : 95,
            ScenarioKind.TacticalSlideCombat => (hitWasHeadshot ? 150 : 75) + (IsSliding ? 35 : 0),
            ScenarioKind.DummyPractice => hitWasHeadshot ? 42 : 26,
            _ => _config.IsTrackingMode ? 25 : 100
        };
        Metrics.Score += (int)(basePts * (0.5 + Metrics.AccuracyPercent / 100.0));

        bool canDestroy = !_config.IsTrackingMode || hitTarget.VisualKind == TargetVisualKind.Bot;
        if (hitTarget.Health <= 0f && canDestroy)
        {
            Metrics.TargetsDestroyed++;
            EmitSparks(hitWasHeadshot ? GetBotHeadCenter(hitTarget) : hitTarget.Position, hitWasHeadshot ? 14 : 10);
            HitOccurred?.Invoke(true);
            _activeTargets.Remove(hitTarget);
            if (_config.IsMovementCombatMode)
            {
                PlayerHealth = MathF.Min(MaxPlayerHealth, PlayerHealth + 20f);
                Metrics.Score += IsSliding ? 120 : 60;
            }
            if (_activeTargets.Count < _config.TargetCount) SpawnTarget();
        }
        else
        {
            if (!isTrackingSample || (Metrics.Hits & 1) == 0)
                EmitSparks(hitPoint, isTrackingSample ? 2 : 4);
            HitOccurred?.Invoke(false);
        }
    }

    private float ComputeHitDamage(TargetEntity target, bool headshot)
    {
        if (target.VisualKind == TargetVisualKind.Bot)
        {
            if (_config.Kind == ScenarioKind.SniperPractice) return headshot ? target.MaxHealth : 55f;
            if (_config.IsMovementCombatMode) return headshot ? 65f : 34f;
            return headshot ? 24f : 13f;
        }
        return _config.Kind == ScenarioKind.TargetSwitching ? 0.5f : 1f;
    }

    private bool HasLineOfSight(Vector3 from, Vector3 to)
    {
        Vector3 delta = to - from;
        float len = delta.Length();
        if (len <= 0.1f) return true;
        return !TryIntersectRayCover(from, delta / len, len, out _);
    }

    private bool TryIntersectRayCover(Vector3 origin, Vector3 dir, float maxDist, out float closestT)
    {
        closestT = maxDist;
        bool hit = false;
        foreach (var box in ArenaCoverLayout.GetObstaclesForMap(ActiveMapId, _config.IsMovementCombatMode))
        {
            if (IntersectRayAabb(origin, dir, box.Center - box.HalfExtents, box.Center + box.HalfExtents, out float t) && t >= 0f && t < closestT)
            {
                closestT = t;
                hit = true;
            }
        }
        return hit;
    }

    private static bool IntersectRayAabb(Vector3 origin, Vector3 dir, Vector3 min, Vector3 max, out float tMin)
    {
        tMin = 0f;
        float tMax = float.MaxValue;
        for (int axis = 0; axis < 3; axis++)
        {
            float o = axis == 0 ? origin.X : (axis == 1 ? origin.Y : origin.Z);
            float d = axis == 0 ? dir.X : (axis == 1 ? dir.Y : dir.Z);
            float bMin = axis == 0 ? min.X : (axis == 1 ? min.Y : min.Z);
            float bMax = axis == 0 ? max.X : (axis == 1 ? max.Y : max.Z);
            if (MathF.Abs(d) < 1e-6f)
            {
                if (o < bMin || o > bMax) return false;
            }
            else
            {
                float invD = 1f / d;
                float t1 = (bMin - o) * invD;
                float t2 = (bMax - o) * invD;
                if (t1 > t2) (t1, t2) = (t2, t1);
                tMin = MathF.Max(tMin, t1);
                tMax = MathF.Min(tMax, t2);
                if (tMin > tMax) return false;
            }
        }
        return tMin >= 0f;
    }

    private static bool IntersectRaySphere(Vector3 origin, Vector3 dir, Vector3 center, float radius, out float distance)
    {
        Vector3 oc = origin - center;
        float b = Vector3.Dot(oc, dir);
        float c = Vector3.Dot(oc, oc) - radius * radius;
        float disc = b * b - c;
        if (disc < 0f) { distance = 0f; return false; }
        distance = -b - MathF.Sqrt(disc);
        return distance >= 0f;
    }

    private void SpawnTarget()
    {
        var target = new TargetEntity
        {
            Id = _nextTargetId++,
            Radius = _config.TargetRadius,
            VisualKind = _config.VisualKind,
            MaxHealth = _config.VisualKind == TargetVisualKind.Bot ? MathF.Max(20f, _config.BotMaxHp) : (_config.Kind == ScenarioKind.TargetSwitching ? 1.5f : 1f),
            DisplayHpNormalized = 1f,
            StridePhase = (float)_rng.NextDouble() * MathF.PI * 2f,
            SpawnTimestampMs = Stopwatch.GetTimestamp() * 1000L / Stopwatch.Frequency,
            StrafeSign = _rng.Next(0, 2) == 0 ? -1f : 1f,
            AiState = BotAiState.Flanking,
            FireCooldownTimer = 0.85f + (float)_rng.NextDouble() * 0.90f,
            Active = true
        };
        target.Health = target.MaxHealth;

        float z = -_config.TargetDistance;
        if (_config.IsMovementCombatMode)
        {
            SpawnCombatBotAroundPlayer(target);
        }
        else if (_config.VisualKind == TargetVisualKind.Bot)
        {
            float spreadX = _config.TargetDistance * 0.36f;
            float x = 0f;
            for (int a = 0; a < 10; a++)
            {
                x = ((float)_rng.NextDouble() * 2f - 1f) * spreadX;
                if (!_activeTargets.Any(t => MathF.Abs(t.Position.X - x) < target.Radius * 2.4f)) break;
            }
            float botY = _config.Kind == ScenarioKind.SniperPractice ? 1.55f + (float)_rng.NextDouble() * 0.55f : 1.50f + (float)_rng.NextDouble() * 0.45f;
            float botZ = z + ((float)_rng.NextDouble() * 2f - 1f) * (_config.Kind == ScenarioKind.SniperPractice ? 2.2f : 1.4f);
            target.Position = new Vector3(x, botY, botZ);
        }
        else if (_config.UseLatticePositions)
        {
            float[] xs = [-3.2f, -1.6f, 0f, 1.6f, 3.2f];
            float[] ys = [1.85f, 3.1f, 4.35f];
            bool placed = false;
            for (int a = 0; a < 16; a++)
            {
                float cx = xs[_rng.Next(xs.Length)];
                float cy = ys[_rng.Next(ys.Length)];
                if (!_activeTargets.Any(t => MathF.Abs(t.Position.X - cx) < 0.45f && MathF.Abs(t.Position.Y - cy) < 0.45f))
                {
                    target.Position = new Vector3(cx, cy, z);
                    placed = true;
                    break;
                }
            }
            if (!placed) target.Position = new Vector3(0f, 3.1f, z);
        }
        else
        {
            float spreadX = _config.TargetDistance * 0.36f;
            target.Position = new Vector3(((float)_rng.NextDouble() * 2f - 1f) * spreadX, 1.65f + (float)_rng.NextDouble() * 3.1f, z);
        }

        if (_config.TargetSpeed > 0f && !_config.IsMovementCombatMode)
        {
            float dir = _rng.Next(0, 2) == 0 ? -1f : 1f;
            float yVel = _config.VisualKind == TargetVisualKind.Bot ? 0f : ((float)_rng.NextDouble() - 0.5f) * 1.1f;
            target.Velocity = new Vector3(dir * _config.TargetSpeed, yVel, 0f);
            target.DirectionTimer = 0.45f + (float)_rng.NextDouble() * 0.65f;
        }
        _activeTargets.Add(target);
    }

    private void SpawnCombatBotAroundPlayer(TargetEntity target)
    {
        int index = _activeTargets.Count;
        bool preferRear = index % 3 == 1 || (index > 0 && _rng.NextDouble() < 0.42);
        Vector3 chosen = new(0f, 1.52f, -10f);

        for (int a = 0; a < 16; a++)
        {
            float relDeg = preferRear ? 110f + (float)_rng.NextDouble() * 140f : ((float)_rng.NextDouble() * 300f - 150f);
            float angle = YawRadians + relDeg * (MathF.PI / 180f);
            float dist = 8.5f + (float)_rng.NextDouble() * 7.5f;
            var cand = ResolveCircleArenaCollision(new Vector3(PlayerPosition.X + MathF.Sin(angle) * dist, 1.52f, PlayerPosition.Z - MathF.Cos(angle) * dist), target.Radius * 1.3f);
            float dPlayer = new Vector2(cand.X - PlayerPosition.X, cand.Z - PlayerPosition.Z).Length();
            bool overlap = _activeTargets.Any(t => new Vector2(cand.X - t.Position.X, cand.Z - t.Position.Z).Length() < 3.0f);
            chosen = cand;
            if (dPlayer >= 6.5f && !overlap) break;
        }

        target.Position = chosen;
        Vector3 toPlayer = PlayerPosition - chosen;
        target.BotFacingYaw = MathF.Atan2(toPlayer.X, toPlayer.Z);
        target.DirectionTimer = 0.4f + (float)_rng.NextDouble() * 0.6f;
    }

    private static float WrapAngle(float angle)
    {
        while (angle > MathF.PI) angle -= MathF.Tau;
        while (angle < -MathF.PI) angle += MathF.Tau;
        return angle;
    }

    private void FinishSession()
    {
        IsRunning = false;
        IsCompleted = true;
        Metrics.ElapsedSeconds = _config.DurationSeconds;
        Metrics.TimeRemainingSeconds = 0;
        Metrics.HitsPerMinute = Math.Round(Metrics.Hits / (_config.DurationSeconds / 60.0), 1);
        SessionCompleted?.Invoke();
    }
}
