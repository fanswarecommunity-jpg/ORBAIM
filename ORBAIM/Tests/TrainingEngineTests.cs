using OpenTK.Mathematics;
using ORBAIM.Core;
using ORBAIM.Input;
using ORBAIM.Scenarios;
using ORBAIM.Training;
using Xunit;

namespace ORBAIM.Tests;

public sealed class TrainingEngineTests
{
    [Fact]
    public void StartsAllThirteenScenarios_WithExpectedTargetCounts()
    {
        Assert.Equal(13, ScenarioPresets.All.Count);
        var engine = new TrainingEngine();

        foreach (var preset in ScenarioPresets.All)
        {
            engine.Start(preset);
            Assert.True(engine.IsRunning);
            Assert.False(engine.IsPaused);
            Assert.False(engine.IsCompleted);
            Assert.Equal(preset.TargetCount, engine.ActiveTargets.Count);
            Assert.Equal(100.0, engine.Metrics.AccuracyPercent);

            engine.Update(0.016f, 0, 0, firePressed: false, fireHeld: false);
            Assert.True(engine.Metrics.ElapsedSeconds > 0);
        }
    }

    [Fact]
    public void AimingDirectlyAtTarget_RegistersHitDestroySparksAndCompletion()
    {
        var engine = new TrainingEngine();
        var gridshot = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.Gridshot);
        engine.Start(gridshot);

        var target = engine.ActiveTargets[0];
        Vector3 dir = Vector3.Normalize(target.Position - new Vector3(0f, 1.75f, 0f));
        float pitch = MathF.Asin(dir.Y);
        float yaw = MathF.Atan2(dir.X, -dir.Z);

        bool completedFired = false;
        engine.SessionCompleted += () => completedFired = true;

        engine.Update(0.016f, yaw, pitch, firePressed: true, fireHeld: false);

        Assert.Equal(1, engine.Metrics.Hits);
        Assert.Equal(0, engine.Metrics.Misses);
        Assert.Equal(1, engine.Metrics.TargetsDestroyed);
        Assert.True(engine.Metrics.Score > 0);
        Assert.True(engine.HitmarkerTimer > 0f);
        Assert.Contains(engine.Sparks, s => s.Active);

        engine.FinishEarly();
        Assert.True(engine.IsCompleted);
        Assert.False(engine.IsRunning);
        Assert.True(completedFired);
    }

    [Fact]
    public void DummyPracticeBotsTakeTrackingDamageAndRespawnAtZeroHp()
    {
        var engine = new TrainingEngine();
        var dummy = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.DummyPractice) with
        {
            TargetSpeed = 0f,
            BotMaxHp = 50f
        };
        engine.Start(dummy);

        var bot = engine.ActiveTargets[0];
        Assert.Equal(TargetVisualKind.Bot, bot.VisualKind);
        Assert.Equal(50f, bot.Health);

        // Aim at bot head for higher damage per tracking tick
        Vector3 dir = Vector3.Normalize(TrainingEngine.GetBotHeadCenter(bot) - new Vector3(0f, 1.75f, 0f));
        engine.YawRadians = MathF.Atan2(dir.X, -dir.Z);
        engine.PitchRadians = MathF.Asin(dir.Y);

        for (int i = 0; i < 6; i++)
            engine.Update(0.06f, 0, 0, firePressed: false, fireHeld: true);

        Assert.True(engine.Metrics.Hits >= 3);
        Assert.True(engine.Metrics.TargetsDestroyed >= 1);
    }

    [Fact]
    public void SniperPracticeOneTapsHeadAndTwoTapsBody()
    {
        var engine = new TrainingEngine();
        var sniper = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.SniperPractice) with
        {
            TargetSpeed = 0f,
            TargetCount = 2
        };
        engine.Start(sniper);

        // Body shot deals 55 damage on 100 HP bot
        var bodyBot = engine.ActiveTargets[0];
        Vector3 bodyDir = Vector3.Normalize(bodyBot.Position - new Vector3(0f, 1.75f, 0f));
        engine.YawRadians = MathF.Atan2(bodyDir.X, -bodyDir.Z);
        engine.PitchRadians = MathF.Asin(bodyDir.Y);
        engine.Update(0.016f, 0, 0, firePressed: true, fireHeld: false);
        Assert.Equal(1, engine.Metrics.Hits);
        Assert.Equal(0, engine.Metrics.TargetsDestroyed);
        Assert.True(bodyBot.Health < 100f);

        // Second body shot eliminates
        engine.Update(0.016f, 0, 0, firePressed: true, fireHeld: false);
        Assert.Equal(1, engine.Metrics.TargetsDestroyed);

        // Headshot eliminates full-HP sniper bot immediately
        var nextBot = engine.ActiveTargets[0];
        Vector3 headDir = Vector3.Normalize(TrainingEngine.GetBotHeadCenter(nextBot) - new Vector3(0f, 1.75f, 0f));
        engine.YawRadians = MathF.Atan2(headDir.X, -headDir.Z);
        engine.PitchRadians = MathF.Asin(headDir.Y);
        engine.Update(0.016f, 0, 0, firePressed: true, fireHeld: false);
        Assert.True(engine.Metrics.Headshots >= 1);
        Assert.Equal(2, engine.Metrics.TargetsDestroyed);
    }

    [Fact]
    public void TacticalSlideCombat_SupportsMoveSlideAndCombatBots()
    {
        var engine = new TrainingEngine();
        var combat = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.TacticalSlideCombat);
        engine.Start(combat);

        Assert.Equal(4, engine.ActiveTargets.Count);
        Assert.Equal(100f, engine.PlayerHealth);

        bool slid = false;
        bool playerHit = false;
        engine.SlideOccurred += () => slid = true;
        engine.PlayerDamaged += () => playerHit = true;

        // Forward + tactical slide drop lowers eye height and translates along -Z
        for (int i = 0; i < 10; i++)
        {
            var slideMove = new MoveInputState(
                Forward: true,
                Backward: false,
                Left: false,
                Right: false,
                SlidePressed: i == 0,
                SlideHeld: true,
                JumpPressed: false,
                ActiveWeapon: TrainingWeaponKind.AssaultRifle);
            engine.Update(0.016f, 0, 0, firePressed: false, fireHeld: false, slideMove);
        }

        Assert.True(slid);
        Assert.True(engine.IsSliding);
        Assert.True(engine.PlayerPosition.Z < -0.2f);
        Assert.True(engine.PlayerPosition.Y < TrainingEngine.StandEyeHeight - 0.1f);

        // Place one tactical bot in clear front lane and stand up so enemy projectiles land cleanly after initial invuln
        var leadBot = engine.ActiveTargets[0];
        leadBot.Position = new Vector3(engine.PlayerPosition.X, 1.52f, engine.PlayerPosition.Z - 6.5f);
        leadBot.FireCooldownTimer = 0.05f;

        var idleMove = new MoveInputState(false, false, false, false, false, false, false);
        for (int i = 0; i < 160; i++)
        {
            engine.Update(0.02f, 0, 0, firePressed: false, fireHeld: false, idleMove);
            if (playerHit) break;
        }

        Assert.True(playerHit);
        Assert.True(engine.PlayerHealth < 100f);
        Assert.True(engine.LastDamageIndicatorTimer > 0f);
    }

    [Fact]
    public void ShotgunSpreadBlast_CanHitTargetsWithMultiPelletCone()
    {
        var engine = new TrainingEngine();
        var speed = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.SpeedTraining);
        engine.Start(speed);

        var target = engine.ActiveTargets[0];
        Vector3 dir = Vector3.Normalize(target.Position - new Vector3(0f, 1.75f, 0f));
        engine.YawRadians = MathF.Atan2(dir.X, -dir.Z);
        engine.PitchRadians = MathF.Asin(dir.Y);

        var move = new MoveInputState(false, false, false, false, false, false, false, ActiveWeapon: TrainingWeaponKind.Shotgun);
        engine.Update(0.016f, 0, 0, firePressed: true, fireHeld: false, move);

        Assert.Equal(1, engine.Metrics.Hits);
        Assert.Equal(1, engine.Metrics.TargetsDestroyed);
        Assert.True(engine.Metrics.Score > 0);
        Assert.Contains(engine.Sparks, s => s.Active);
    }

    [Fact]
    public void TargetSwitchingRequiresMultipleHitsBeforeDestruction()
    {
        var engine = new TrainingEngine();
        var switching = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.TargetSwitching);
        engine.Start(switching);

        var target = engine.ActiveTargets[0];
        Vector3 dir = Vector3.Normalize(target.Position - new Vector3(0f, 1.75f, 0f));
        engine.YawRadians = MathF.Atan2(dir.X, -dir.Z);
        engine.PitchRadians = MathF.Asin(dir.Y);

        engine.Update(0.016f, 0, 0, firePressed: true, fireHeld: false);
        Assert.Equal(1, engine.Metrics.Hits);
        Assert.Equal(0, engine.Metrics.TargetsDestroyed);
    }

    [Fact]
    public void ComputesCmPer360Accurately()
    {
        double cm360 = MouseSensitivityConverter.ComputeCmPer360(sensitivity: 1.0, dpi: 800);
        Assert.Equal(51.95, cm360);
    }

    [Fact]
    public void TacticalSlideCombat_RespectsMapObstaclesAndAllFourPerimeterWalls()
    {
        foreach (ArenaMapId mapId in Enum.GetValues<ArenaMapId>())
        {
            var combatObstacles = ArenaCoverLayout.GetObstaclesForMap(mapId, isCombatMode: true);
            Assert.True(combatObstacles.Count > ArenaCoverLayout.CombatCover.Count);
        }

        var engine = new TrainingEngine();
        var combat = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.TacticalSlideCombat);
        engine.Start(combat, ArenaMapId.NocturneTokyo);

        // Drive player straight forward (-Z) into the arena for several seconds:
        // must stop against the center_crate obstacle or negative-Z perimeter curb rather than escaping.
        var fwdMove = new MoveInputState(true, false, false, false, false, false, false, MoveSpeed: 12f);
        for (int i = 0; i < 180; i++)
            engine.Update(0.03f, 0, 0, false, false, fwdMove);

        Assert.True(engine.PlayerPosition.Z >= ArenaCoverLayout.ArenaMinZ + TrainingEngine.PlayerRadius - 0.01f);
        // Center crate occupies z = [-12.2, -10.8] and x = [-1.3, 1.3], so moving along x=0 must stop in front of z = -10.8 + PlayerRadius
        Assert.True(engine.PlayerPosition.Z >= -10.85f);
    }

    [Fact]
    public void TacticalSlideCombat_AdaptsToConfig_EasySlideToggleSlideAutoSprintAndSpeed()
    {
        var combat = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.TacticalSlideCombat);

        // 1. AutoSprint = true covers more distance than AutoSprint = false for identical MoveSpeed
        var sprintEngine = new TrainingEngine();
        sprintEngine.Start(combat);
        var slowEngine = new TrainingEngine();
        slowEngine.Start(combat);

        for (int i = 0; i < 20; i++)
        {
            sprintEngine.Update(0.02f, 0, 0, false, false, new MoveInputState(true, false, false, false, false, false, false, MoveSpeed: 8f, AutoSprint: true));
            slowEngine.Update(0.02f, 0, 0, false, false, new MoveInputState(true, false, false, false, false, false, false, MoveSpeed: 8f, AutoSprint: false));
        }
        Assert.True(MathF.Abs(sprintEngine.PlayerPosition.Z) > MathF.Abs(slowEngine.PlayerPosition.Z) * 1.15f);

        // 2. EasySlide = false refuses stationary slide and cancels active slide on key release
        var manualEngine = new TrainingEngine();
        manualEngine.Start(combat);
        manualEngine.Update(0.02f, 0, 0, false, false, new MoveInputState(false, false, false, false, SlidePressed: true, SlideHeld: true, JumpPressed: false, EasySlide: false, ToggleSlide: false));
        Assert.False(manualEngine.IsSliding);

        // With forward motion, manual slide starts, then cancels after releasing SlideHeld (> 0.16s)
        manualEngine.Update(0.02f, 0, 0, false, false, new MoveInputState(true, false, false, false, SlidePressed: true, SlideHeld: true, JumpPressed: false, EasySlide: false, ToggleSlide: false));
        Assert.True(manualEngine.IsSliding);
        for (int i = 0; i < 12; i++)
            manualEngine.Update(0.02f, 0, 0, false, false, new MoveInputState(true, false, false, false, SlidePressed: false, SlideHeld: false, JumpPressed: false, EasySlide: false, ToggleSlide: false));
        Assert.False(manualEngine.IsSliding);

        // 3. EasySlide = true triggers stationary 1-tap lunge and stays sliding after release; ToggleSlide toggles off on second press
        var toggleEngine = new TrainingEngine();
        toggleEngine.Start(combat);
        toggleEngine.Update(0.02f, 0, 0, false, false, new MoveInputState(false, false, false, false, SlidePressed: true, SlideHeld: false, JumpPressed: false, EasySlide: true, ToggleSlide: true));
        Assert.True(toggleEngine.IsSliding);
        toggleEngine.Update(0.02f, 0, 0, false, false, new MoveInputState(false, false, false, false, SlidePressed: true, SlideHeld: false, JumpPressed: false, EasySlide: true, ToggleSlide: true));
        Assert.False(toggleEngine.IsSliding);
    }
}
