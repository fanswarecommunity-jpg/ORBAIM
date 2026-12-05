using OpenTK.Mathematics;
using ORBAIM.Core;
using ORBAIM.Scenarios;
using ORBAIM.Security;

namespace ORBAIM.Training;

public sealed class SessionMetrics
{
    public string ScenarioId { get; set; } = string.Empty;
    public string ScenarioName { get; set; } = string.Empty;
    public string Difficulty { get; set; } = "Standard";
    public int Score { get; set; }
    public int Hits { get; set; }
    public int Misses { get; set; }
    public int TargetsDestroyed { get; set; }
    public int Headshots { get; set; }
    public double AccuracyPercent => (Hits + Misses) == 0 ? 100.0 : Math.Round(100.0 * Hits / (Hits + Misses), 2);
    public double AverageReactionMs { get; set; }
    public double HitsPerMinute { get; set; }
    public double ElapsedSeconds { get; set; }
    public double TimeRemainingSeconds { get; set; }
    public bool IsPersonalBest { get; set; }
}

public sealed class TrainingEngine
{
    private readonly ObjectPool<TargetEntity> _targetPool;
    private readonly List<TargetEntity> _activeTargets = new(16);
    private readonly SparkParticle[] _sparks;
    private int _sparkCursor;
    private readonly Random _rng = new();
    private readonly List<double> _reactionSamplesMs = new(256);

    private ScenarioConfig _config = ScenarioPresets.All[0];
    private int _nextTargetId = 1;
    private float _elapsed;
    private float _spawnCooldown;
    private double _trackingTickAccum;

    public IReadOnlyList<TargetEntity> ActiveTargets => _activeTargets;
    public IReadOnlyList<SparkParticle> Sparks => _sparks;
    public ScenarioConfig ActiveConfig => _config;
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

    public event Action<bool>? HitOccurred;
    public event Action? MissOccurred;
    public event Action? SessionCompleted;

    public TrainingEngine()
    {
        _targetPool = new ObjectPool<TargetEntity>(24, () => new TargetEntity(), t =>
        {
            t.Active = false;
            t.HitFlash = 0f;
            t.Health = 1f;
            t.DisplayHpNormalized = 1f;
            t.LastHitWasHeadshot = false;
        });
        _sparks = Array.ConvertAll(new SparkParticle[96], _ => new SparkParticle());
    }

    public void Start(ScenarioConfig config)
    {
        _config = config;
        ClearActiveTargets();
        foreach (var s in _sparks) s.Active = false;
        _reactionSamplesMs.Clear();
        _elapsed = 0f;
        _spawnCooldown = 0f;
        _trackingTickAccum = 0;
        HitmarkerTimer = 0f;
        HeadshotTimer = 0f;
        WeaponRecoilTimer = 0f;
        YawRadians = 0f;
        PitchRadians = 0f;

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
        {
            SpawnTarget();
        }
    }

    public void PreparePreview(ScenarioConfig config)
    {
        Start(config);
        IsRunning = false;
    }

    public void SetPaused(bool paused)
    {
        if (IsRunning && !IsCompleted) IsPaused = paused;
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

    public void Update(float dt, double yawDeltaRad, double pitchDeltaRad, bool firePressed, bool fireHeld)
    {
        AmbientTimeSeconds += MathF.Max(0f, dt);
        if (HitmarkerTimer > 0f) HitmarkerTimer = MathF.Max(0f, HitmarkerTimer - dt);
        if (HeadshotTimer > 0f) HeadshotTimer = MathF.Max(0f, HeadshotTimer - dt);
        if (WeaponRecoilTimer > 0f) WeaponRecoilTimer = MathF.Max(0f, WeaponRecoilTimer - dt);
        UpdateSparks(dt);

        if (!IsRunning || IsPaused || IsCompleted) return;

        AntiCheat.RecordFrame(dt);
        YawRadians += (float)yawDeltaRad;
        PitchRadians = Math.Clamp(PitchRadians + (float)pitchDeltaRad, -1.45f, 1.45f);

        _elapsed += dt;
        Metrics.ElapsedSeconds = _elapsed;
        Metrics.TimeRemainingSeconds = Math.Max(0, _config.DurationSeconds - _elapsed);
        if (_elapsed >= _config.DurationSeconds)
        {
            FinishSession();
            return;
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
                    EvaluateShot(isTrackingSample: true);
                }
            }
        }
        else if (firePressed)
        {
            EvaluateShot(isTrackingSample: false);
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

    public static Vector3 GetBotHeadCenter(TargetEntity target)
        => target.Position + new Vector3(0f, target.Radius * 1.18f, 0f);

    public static float GetBotHeadRadius(TargetEntity target)
        => target.Radius * 0.44f;

    private void UpdateSparks(float dt)
    {
        foreach (var s in _sparks)
        {
            if (!s.Active) continue;
            s.Life += dt;
            if (s.Life >= s.MaxLife)
            {
                s.Active = false;
                continue;
            }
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
            s.Velocity = new Vector3(
                ((float)_rng.NextDouble() - 0.5f) * 9f,
                ((float)_rng.NextDouble() - 0.2f) * 8f,
                ((float)_rng.NextDouble() - 0.5f) * 9f);
        }
    }

    private void UpdateTargets(float dt)
    {
        float halfSpanX = _config.TargetDistance * 0.42f;
        bool isBot = _config.VisualKind == TargetVisualKind.Bot;
        float minY = isBot ? 1.35f : 1.1f;
        float maxY = isBot ? 2.55f : 5.2f;

        foreach (var target in _activeTargets)
        {
            if (target.HitFlash > 0f)
                target.HitFlash = MathF.Max(0f, target.HitFlash - dt * 8f);

            float actualHpRatio = target.MaxHealth > 0f ? Math.Clamp(target.Health / target.MaxHealth, 0f, 1f) : 1f;
            float lerpFactor = 1f - MathF.Exp(-14f * dt);
            target.DisplayHpNormalized += (actualHpRatio - target.DisplayHpNormalized) * lerpFactor;

            if (_config.TargetSpeed <= 0f) continue;

            target.Position += target.Velocity * dt;
            target.DirectionTimer -= dt;
            target.StridePhase += dt * Math.Max(1.5f, MathF.Abs(target.Velocity.X) * 2.1f);

            if ((_config.Kind == ScenarioKind.ReactiveTracking || _config.Kind == ScenarioKind.DummyPractice) && target.DirectionTimer <= 0f)
            {
                target.DirectionTimer = _config.Kind == ScenarioKind.DummyPractice
                    ? 0.60f + (float)_rng.NextDouble() * 0.90f
                    : 0.35f + (float)_rng.NextDouble() * 0.65f;
                float dir = _rng.Next(0, 2) == 0 ? -1f : 1f;
                float speedScale = _config.Kind == ScenarioKind.DummyPractice
                    ? 0.72f + (float)_rng.NextDouble() * 0.40f
                    : 1.0f;
                target.Velocity.X = dir * _config.TargetSpeed * speedScale;
                target.Velocity.Y = _config.Kind == ScenarioKind.DummyPractice
                    ? ((float)_rng.NextDouble() - 0.5f) * 0.85f
                    : ((float)_rng.NextDouble() - 0.5f) * _config.TargetSpeed * 0.35f;
            }
            else if (_config.Kind == ScenarioKind.SniperPractice && target.DirectionTimer <= 0f)
            {
                target.DirectionTimer = 0.85f + (float)_rng.NextDouble() * 1.15f;
                float dir = _rng.Next(0, 3) == 0 ? 0f : (_rng.Next(0, 2) == 0 ? -1f : 1f);
                target.Velocity.X = dir * _config.TargetSpeed;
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

    private void EvaluateShot(bool isTrackingSample)
    {
        Vector3 rayOrigin = new(0f, 1.75f, 0f);
        Vector3 rayDir = GetLookDirection();

        TargetEntity? hitTarget = null;
        bool hitWasHeadshot = false;
        float bestDist = float.MaxValue;

        foreach (var target in _activeTargets)
        {
            if (!target.Active) continue;

            if (target.VisualKind == TargetVisualKind.Bot)
            {
                Vector3 headCenter = GetBotHeadCenter(target);
                float headR = GetBotHeadRadius(target);
                if (IntersectRaySphere(rayOrigin, rayDir, headCenter, headR, out float tHead) && tHead < bestDist)
                {
                    bestDist = tHead;
                    hitTarget = target;
                    hitWasHeadshot = true;
                }

                // Chest + lower torso capsules for reliable full-body hit registration
                if (IntersectRaySphere(rayOrigin, rayDir, target.Position, target.Radius * 0.78f, out float tChest) && tChest < bestDist)
                {
                    bestDist = tChest;
                    hitTarget = target;
                    hitWasHeadshot = false;
                }

                Vector3 lowerTorso = target.Position - new Vector3(0f, target.Radius * 0.85f, 0f);
                if (IntersectRaySphere(rayOrigin, rayDir, lowerTorso, target.Radius * 0.65f, out float tLower) && tLower < bestDist)
                {
                    bestDist = tLower;
                    hitTarget = target;
                    hitWasHeadshot = false;
                }
            }
            else if (IntersectRaySphere(rayOrigin, rayDir, target.Position, target.Radius, out float t) && t < bestDist)
            {
                bestDist = t;
                hitTarget = target;
                hitWasHeadshot = false;
            }
        }

        WeaponRecoilTimer = _config.Kind == ScenarioKind.SniperPractice ? 0.28f : (_config.IsTrackingMode ? 0.085f : 0.14f);

        if (hitTarget is not null)
        {
            Metrics.Hits++;
            HitmarkerTimer = 0.14f;
            hitTarget.HitFlash = 1f;
            hitTarget.LastHitWasHeadshot = hitWasHeadshot;
            if (hitWasHeadshot)
            {
                Metrics.Headshots++;
                HeadshotTimer = 0.42f;
            }

            double? reactionSample = null;
            if (!isTrackingSample)
            {
                double reaction = Math.Max(40.0, HighPrecisionTimer.NowMilliseconds() - hitTarget.SpawnTimestampMs);
                _reactionSamplesMs.Add(reaction);
                Metrics.AverageReactionMs = Math.Round(_reactionSamplesMs.Average(), 1);
                reactionSample = reaction;
            }
            AntiCheat.RecordShot(hit: true, reactionMs: reactionSample);

            float damage = ComputeHitDamage(hitTarget, hitWasHeadshot);
            hitTarget.Health = MathF.Max(0f, hitTarget.Health - damage);

            int basePts = _config.Kind switch
            {
                ScenarioKind.SniperPractice => hitWasHeadshot ? 185 : 95,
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
                _targetPool.Return(hitTarget);
                if (_activeTargets.Count < _config.TargetCount)
                    SpawnTarget();
            }
            else
            {
                if (!isTrackingSample || (Metrics.Hits & 1) == 0)
                    EmitSparks(rayOrigin + rayDir * bestDist, isTrackingSample ? 2 : 4);
                HitOccurred?.Invoke(false);
            }
        }
        else
        {
            Metrics.Misses++;
            AntiCheat.RecordShot(hit: false);
            if (!isTrackingSample)
            {
                Metrics.Score = Math.Max(0, Metrics.Score - 15);
                MissOccurred?.Invoke();
            }
        }
    }

    private float ComputeHitDamage(TargetEntity target, bool headshot)
    {
        if (target.VisualKind == TargetVisualKind.Bot)
        {
            if (_config.Kind == ScenarioKind.SniperPractice)
                return headshot ? target.MaxHealth : 55f;

            // DummyPractice tracking ticks (every 50ms)
            return headshot ? 24f : 13f;
        }

        return _config.Kind == ScenarioKind.TargetSwitching ? 0.5f : 1f;
    }

    public Vector3 GetLookDirection()
    {
        float cosPitch = MathF.Cos(PitchRadians);
        return Vector3.Normalize(new Vector3(
            MathF.Sin(YawRadians) * cosPitch,
            MathF.Sin(PitchRadians),
            -MathF.Cos(YawRadians) * cosPitch));
    }

    private static bool IntersectRaySphere(Vector3 origin, Vector3 dir, Vector3 center, float radius, out float distance)
    {
        Vector3 oc = origin - center;
        float b = Vector3.Dot(oc, dir);
        float c = Vector3.Dot(oc, oc) - radius * radius;
        float discriminant = b * b - c;
        if (discriminant < 0f)
        {
            distance = 0f;
            return false;
        }
        distance = -b - MathF.Sqrt(discriminant);
        return distance >= 0f;
    }

    private void SpawnTarget()
    {
        var target = _targetPool.Rent();
        target.Id = _nextTargetId++;
        target.Radius = _config.TargetRadius;
        target.VisualKind = _config.VisualKind;
        target.MaxHealth = _config.VisualKind == TargetVisualKind.Bot
            ? MathF.Max(20f, _config.BotMaxHp)
            : (_config.Kind == ScenarioKind.TargetSwitching ? 1.5f : 1f);
        target.Health = target.MaxHealth;
        target.DisplayHpNormalized = 1f;
        target.HitFlash = 0f;
        target.LastHitWasHeadshot = false;
        target.StridePhase = (float)_rng.NextDouble() * MathF.PI * 2f;
        target.SpawnTimestampMs = HighPrecisionTimer.NowMilliseconds();
        target.Active = true;

        float z = -_config.TargetDistance;
        if (_config.VisualKind == TargetVisualKind.Bot)
        {
            float spreadX = _config.TargetDistance * 0.36f;
            float x = 0f;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                x = ((float)_rng.NextDouble() * 2f - 1f) * spreadX;
                if (!_activeTargets.Any(t => MathF.Abs(t.Position.X - x) < target.Radius * 2.4f))
                    break;
            }
            float botY = _config.Kind == ScenarioKind.SniperPractice
                ? 1.55f + (float)_rng.NextDouble() * 0.55f
                : 1.50f + (float)_rng.NextDouble() * 0.45f;
            float botZ = _config.Kind == ScenarioKind.SniperPractice
                ? z + ((float)_rng.NextDouble() * 2f - 1f) * 2.2f
                : z + ((float)_rng.NextDouble() * 2f - 1f) * 1.4f;
            target.Position = new Vector3(x, botY, botZ);
        }
        else if (_config.UseLatticePositions)
        {
            float[] xs = [-3.2f, -1.6f, 0f, 1.6f, 3.2f];
            float[] ys = [1.85f, 3.1f, 4.35f];
            bool placed = false;
            for (int attempt = 0; attempt < 16; attempt++)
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
            float x = ((float)_rng.NextDouble() * 2f - 1f) * spreadX;
            float y = 1.65f + (float)_rng.NextDouble() * 3.1f;
            target.Position = new Vector3(x, y, z);
        }

        if (_config.TargetSpeed > 0f)
        {
            float dir = _rng.Next(0, 2) == 0 ? -1f : 1f;
            float yVel = _config.VisualKind == TargetVisualKind.Bot
                ? 0f
                : ((float)_rng.NextDouble() - 0.5f) * 1.1f;
            target.Velocity = new Vector3(dir * _config.TargetSpeed, yVel, 0f);
            target.DirectionTimer = 0.45f + (float)_rng.NextDouble() * 0.65f;
        }
        else
        {
            target.Velocity = Vector3.Zero;
        }

        _activeTargets.Add(target);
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

    private void ClearActiveTargets()
    {
        foreach (var t in _activeTargets) _targetPool.Return(t);
        _activeTargets.Clear();
    }
}
