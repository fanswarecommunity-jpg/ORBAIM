using System.Text.Json;
using ORBAIM.Core;
using ORBAIM.Overlay;
using ORBAIM.Storage;
using Xunit;

namespace ORBAIM.Tests;

public sealed class CrosshairOverlayTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _dbPath;

    public CrosshairOverlayTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"orbaim_overlay_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _dbPath = Path.Combine(_tempDir, "orbaim_overlay_test.db");
    }

    [Fact]
    public void MatchesBuiltInGamesAndNormalizesExecutables()
    {
        var catalog = DefaultOverlayCatalog.BuiltInGames;

        Assert.Equal("roblox-rivals", OverlayProfileResolver.MatchGame("RobloxPlayerBeta.exe", "Roblox", catalog)?.Id);
        Assert.Equal("roblox-rivals", OverlayProfileResolver.MatchGame("Windows10Universal", "Roblox", catalog)?.Id);
        Assert.Null(OverlayProfileResolver.MatchGame("Windows10Universal", "Microsoft Store", catalog));
        Assert.Equal("cs2", OverlayProfileResolver.MatchGame("cs2", "Counter-Strike 2", catalog)?.Id);
        Assert.Equal("valorant", OverlayProfileResolver.MatchGame("VALORANT-Win64-Shipping", "VALORANT", catalog)?.Id);
        Assert.Equal("fortnite", OverlayProfileResolver.MatchGame("FortniteClient-Win64-Shipping.exe", "Fortnite", catalog)?.Id);
        Assert.Equal("apex-legends", OverlayProfileResolver.MatchGame("r5apex_dx12", "Apex Legends", catalog)?.Id);
        Assert.Equal("overwatch-2", OverlayProfileResolver.MatchGame("Overwatch", "Overwatch", catalog)?.Id);
        Assert.Equal("call-of-duty", OverlayProfileResolver.MatchGame("cod", "Call of Duty", catalog)?.Id);
        Assert.Null(OverlayProfileResolver.MatchGame("notepad.exe", "Untitled - Notepad", catalog));
    }

    [Fact]
    public void ResolvesGameSwitchingClosingAndAntiCheatBlocking()
    {
        var presets = DefaultOverlayCatalog.BuiltInPresets;
        var games = DefaultOverlayCatalog.BuiltInGames;
        var config = new OverlayConfiguration
        {
            OverlayEnabled = true,
            AutoSwitchProfiles = true,
            ScaleWithMonitorDpi = true,
            HideWhenGameMinimizedOrBackground = true,
            DisplayScope = OverlayDisplayScope.AutoDetectedGames
        };
        var studio = new CrosshairSettings { BarColor = "#112233" };

        // 1. Roblox foreground -> displays overlay centered on secondary monitor client rect with Rivals preset
        var robloxSnap = new DetectedGameSnapshot
        {
            HasForegroundWindow = true,
            MatchedGame = games.First(g => g.Id == "roblox-rivals"),
            ProcessName = "RobloxPlayerBeta",
            ClientLeft = 1920,
            ClientTop = 0,
            ClientWidth = 2560,
            ClientHeight = 1440,
            MonitorDpi = 144,
            MonitorLeft = 1920,
            MonitorTop = 0,
            MonitorWidth = 2560,
            MonitorHeight = 1440
        };

        var r1 = OverlayProfileResolver.Resolve(config, presets, games, robloxSnap, studio, hotkeyPaused: false, orbaimPlayArenaActive: false);
        Assert.True(r1.ShouldDisplayOverlay);
        Assert.False(r1.IsBlockedByAntiCheat);
        Assert.Equal("Rivals Violet Precision", r1.ActiveProfileLabel);
        Assert.Equal(1920 + 1280, r1.TargetCenterX);
        Assert.Equal(720, r1.TargetCenterY);
        Assert.Equal(1.5f, r1.DpiScale);

        // 2. Switch to CS2 -> switches to CS2 Crisp Green
        var cs2Snap = robloxSnap with
        {
            MatchedGame = games.First(g => g.Id == "cs2"),
            ProcessName = "cs2",
            ClientLeft = 0,
            ClientTop = 0,
            ClientWidth = 1920,
            ClientHeight = 1080,
            MonitorDpi = 96
        };
        var r2 = OverlayProfileResolver.Resolve(config, presets, games, cs2Snap, studio, hotkeyPaused: false, orbaimPlayArenaActive: false);
        Assert.True(r2.ShouldDisplayOverlay);
        Assert.Equal("CS2 Crisp Green", r2.ActiveProfileLabel);
        Assert.Equal("#22FF66", r2.Crosshair.BarColor);
        Assert.Equal(960, r2.TargetCenterX);
        Assert.Equal(540, r2.TargetCenterY);

        // 3. Switch to VALORANT (Blocked) -> disables overlay and flags warning
        var valSnap = cs2Snap with
        {
            MatchedGame = games.First(g => g.Id == "valorant"),
            ProcessName = "VALORANT-Win64-Shipping"
        };
        var r3 = OverlayProfileResolver.Resolve(config, presets, games, valSnap, studio, hotkeyPaused: false, orbaimPlayArenaActive: false);
        Assert.False(r3.ShouldDisplayOverlay);
        Assert.True(r3.IsBlockedByAntiCheat);
        Assert.NotNull(r3.WarningMessage);

        // 4. Game closes / minimized -> hides overlay automatically
        var closedSnap = new DetectedGameSnapshot
        {
            HasForegroundWindow = true,
            ProcessName = "explorer",
            MatchedGame = null,
            MonitorWidth = 1920,
            MonitorHeight = 1080
        };
        var r4 = OverlayProfileResolver.Resolve(config, presets, games, closedSnap, studio, hotkeyPaused: false, orbaimPlayArenaActive: false);
        Assert.False(r4.ShouldDisplayOverlay);

        // 5. Hotkey pause hides active overlay cleanly
        var r5 = OverlayProfileResolver.Resolve(config, presets, games, cs2Snap, studio, hotkeyPaused: true, orbaimPlayArenaActive: false);
        Assert.False(r5.ShouldDisplayOverlay);
    }

    [Fact]
    public void PersistsPresetsGameProfilesResetAndImportExportInSqlite()
    {
        using var repo = new SqliteRepository(_dbPath);

        var presets = repo.GetCrosshairPresets();
        var games = repo.GetGameOverlayProfiles();
        Assert.True(presets.Count >= 7);
        Assert.True(games.Count >= 7);

        // Blocked games remain disabled even if persisted with OverlayEnabledForGame = true
        var val = games.First(g => g.Id == "valorant");
        repo.SaveGameOverlayProfile(val with { OverlayEnabledForGame = true });
        var valReloaded = repo.GetGameOverlayProfiles().First(g => g.Id == "valorant");
        Assert.False(valReloaded.OverlayEnabledForGame);

        // Custom preset CRUD & per-game assignment + reset
        var customPreset = new CrosshairPreset
        {
            Id = "preset_custom_aqua",
            Name = "Aqua Laser",
            Description = "Test custom preset",
            IsBuiltIn = false,
            Crosshair = new CrosshairSettings { Shape = "T-Shape", BarColor = "#00FFFF", Opacity = 0.85f }
        };
        repo.SaveCrosshairPreset(customPreset);

        var cs2 = games.First(g => g.Id == "cs2");
        repo.SaveGameOverlayProfile(cs2 with { AssignedPresetId = customPreset.Id });
        Assert.Equal(customPreset.Id, repo.GetGameOverlayProfiles().First(g => g.Id == "cs2").AssignedPresetId);

        Assert.True(repo.ResetGameOverlayProfile("cs2"));
        Assert.Equal("preset_cs2_green", repo.GetGameOverlayProfiles().First(g => g.Id == "cs2").AssignedPresetId);

        // Export & Parse Import bundle round-trip
        var cfg = repo.LoadOverlayConfig() with { OverlayEnabled = true };
        repo.SaveOverlayConfig(cfg);
        Assert.True(repo.LoadOverlayConfig().OverlayEnabled);

        var bundle = OverlayProfileResolver.CreateExportBundle(cfg, repo.GetCrosshairPresets(), repo.GetGameOverlayProfiles());
        string json = JsonSerializer.Serialize(bundle);
        var parsed = OverlayProfileResolver.ParseImportBundle(json);
        Assert.NotNull(parsed);
        Assert.Contains(parsed!.Presets, p => p.Id == "preset_custom_aqua");

        Assert.True(repo.DeleteCrosshairPreset("preset_custom_aqua"));
        Assert.False(repo.DeleteCrosshairPreset("preset_orbaim_indigo")); // built-in protected
    }

    [Fact]
    public void RasterizerProducesPremultipliedAlphaPixelsWithoutOverflows()
    {
        const int size = CrosshairRasterizer.DefaultCanvasSize;
        uint[] pixels = new uint[size * size];

        CrosshairRasterizer.Rasterize(pixels, size, size, new CrosshairSettings
        {
            Enabled = true,
            Shape = "Cross",
            DotEnabled = true,
            DotSize = 4f,
            DotColor = "#FFFFFF",
            BarsEnabled = true,
            BarColor = "#818CF8",
            Opacity = 0.8f
        }, dpiScale: 1.0f);

        // Center pixel must have strong alpha and R,G,B <= A (premultiplied invariant)
        uint centerPx = pixels[(size / 2) * size + (size / 2)];
        uint a = (centerPx >> 24) & 0xFF;
        uint r = (centerPx >> 16) & 0xFF;
        uint g = (centerPx >> 8) & 0xFF;
        uint b = centerPx & 0xFF;
        Assert.True(a > 120);
        Assert.True(r <= a && g <= a && b <= a);

        // Corner pixel far away must remain 100% transparent
        Assert.Equal(0u, pixels[0]);

        // Disabled crosshair must clear all pixels
        CrosshairRasterizer.Rasterize(pixels, size, size, new CrosshairSettings { Enabled = false });
        Assert.All(pixels, px => Assert.Equal(0u, px));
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
