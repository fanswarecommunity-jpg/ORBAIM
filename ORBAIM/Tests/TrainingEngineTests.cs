using OpenTK.Mathematics;
using ORBAIM.Input;
using ORBAIM.Scenarios;
using ORBAIM.Training;
using Xunit;

namespace ORBAIM.Tests;

public sealed class TrainingEngineTests
{
    [Fact]
    public void StartsAllTenScenarios_WithExpectedTargetCounts()
    {
        Assert.Equal(10, ScenarioPresets.All.Count);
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
}
