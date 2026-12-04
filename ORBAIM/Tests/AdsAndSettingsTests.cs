using ORBAIM.Core;
using ORBAIM.Storage;
using ORBAIM.Training;
using Xunit;

namespace ORBAIM.Tests;

public sealed class AdsAndSettingsTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _dbPath;

    public AdsAndSettingsTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"orbaim_ads_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _dbPath = Path.Combine(_tempDir, "orbaim_ads_test.db");
    }

    [Fact]
    public void HoldMode_InterpolatesZoomAndSensitivitySmoothlyAndResetsOnRelease()
    {
        var ads = new AdsController();
        var cfg = new AdsSettings
        {
            Enabled = true,
            Mode = AdsActivationMode.Hold,
            SensitivityMultiplier = 0.60f,
            FovMultiplier = 0.75f,
            TransitionSpeed = 18f
        };

        AdsFrameOutput state = default;
        for (int i = 0; i < 60; i++)
        {
            state = ads.Update(0.016f, cfg, inputDown: true, inputJustPressed: i == 0);
        }

        Assert.True(state.IsAiming);
        Assert.Equal(1.0f, state.BlendFactor, 2);
        Assert.Equal(0.60f, state.EffectiveSensitivityMultiplier, 2);
        Assert.Equal(0.75f, state.EffectiveFovMultiplier, 2);
        Assert.Equal(75.0f, AdsController.ComputeEffectiveFov(100f, state), 1);

        // Release right mouse button -> should smoothly return to hipfire
        for (int i = 0; i < 60; i++)
        {
            state = ads.Update(0.016f, cfg, inputDown: false, inputJustPressed: false);
        }

        Assert.False(state.IsAiming);
        Assert.Equal(0.0f, state.BlendFactor, 2);
        Assert.Equal(1.0f, state.EffectiveSensitivityMultiplier, 2);
        Assert.Equal(1.0f, state.EffectiveFovMultiplier, 2);
        Assert.Equal(100.0f, AdsController.ComputeEffectiveFov(100f, state), 1);
    }

    [Fact]
    public void ToggleMode_EntersOnFirstPressStaysOnReleaseAndExitsOnSecondPress()
    {
        var ads = new AdsController();
        var cfg = new AdsSettings
        {
            Enabled = true,
            Mode = AdsActivationMode.Toggle,
            SensitivityMultiplier = 0.70f,
            FovMultiplier = 0.80f,
            TransitionSpeed = 24f
        };

        // Press 1 -> enters ADS even after button is released
        var s1 = ads.Update(0.016f, cfg, inputDown: true, inputJustPressed: true);
        Assert.True(s1.IsAiming);

        var sHeld = ads.Update(0.05f, cfg, inputDown: true, inputJustPressed: false);
        Assert.True(sHeld.IsAiming);

        var sReleased = ads.Update(0.10f, cfg, inputDown: false, inputJustPressed: false);
        Assert.True(sReleased.IsAiming);
        Assert.True(sReleased.BlendFactor > 0.8f);

        // Press 2 -> exits ADS cleanly
        var s2 = ads.Update(0.016f, cfg, inputDown: true, inputJustPressed: true);
        Assert.False(s2.IsAiming);

        ads.Reset();
        Assert.False(ads.IsAiming);
        Assert.Equal(0f, ads.BlendFactor);
    }

    [Fact]
    public void DisabledAds_IgnoresInputAndPreservesHipfireScaling()
    {
        var ads = new AdsController();
        var cfg = new AdsSettings
        {
            Enabled = false,
            Mode = AdsActivationMode.Hold,
            SensitivityMultiplier = 0.50f,
            FovMultiplier = 0.65f,
            TransitionSpeed = 16f
        };

        var state = ads.Update(0.016f, cfg, inputDown: true, inputJustPressed: true);
        Assert.False(state.IsAiming);
        Assert.Equal(0f, state.BlendFactor);
        Assert.Equal(1f, state.EffectiveSensitivityMultiplier);
        Assert.Equal(1f, state.EffectiveFovMultiplier);
    }

    [Fact]
    public void PersistsAdsAndSystemTraySettingsInSqlite()
    {
        using var repo = new SqliteRepository(_dbPath);
        var settings = new UserSettings
        {
            Sensitivity = 0.85,
            Fov = 105f,
            Ads = new AdsSettings
            {
                Enabled = true,
                ActivationButton = AdsActivationButton.MouseSideButton1,
                Mode = AdsActivationMode.Toggle,
                SensitivityMultiplier = 0.65f,
                FovMultiplier = 0.72f,
                TransitionSpeed = 22f
            },
            SystemTray = new SystemTraySettings
            {
                MinimizeToTray = true,
                StartMinimizedToTray = true,
                CloseBehavior = CloseButtonBehavior.ExitApplication
            }
        };

        repo.SaveSettings(settings);
        var loaded = repo.LoadSettings();

        Assert.True(loaded.Ads.Enabled);
        Assert.Equal(AdsActivationButton.MouseSideButton1, loaded.Ads.ActivationButton);
        Assert.Equal(AdsActivationMode.Toggle, loaded.Ads.Mode);
        Assert.Equal(0.65f, loaded.Ads.SensitivityMultiplier);
        Assert.Equal(0.72f, loaded.Ads.FovMultiplier);
        Assert.Equal(22f, loaded.Ads.TransitionSpeed);

        Assert.True(loaded.SystemTray.MinimizeToTray);
        Assert.True(loaded.SystemTray.StartMinimizedToTray);
        Assert.Equal(CloseButtonBehavior.ExitApplication, loaded.SystemTray.CloseBehavior);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Ignore transient cleanup lock
        }
    }
}
