using ORBAIM.Core;
using ORBAIM.Platform;
using ORBAIM.Scenarios;
using ORBAIM.Training;
using Xunit;

namespace ORBAIM.Tests;

public sealed class RankAndUpdaterTests
{
    [Fact]
    public void ResolveRank_MapsAllDivisionsAndArchnemesisStandingsAccurately()
    {
        var unranked = RankCalculator.ResolveRank(1200, matchesPlayed: 0);
        Assert.Equal(RankTier.NoRank, unranked.Tier);
        Assert.Equal("No Rank", unranked.DisplayName);
        Assert.Null(unranked.ArchnemesisStanding);

        var bronze1 = RankCalculator.ResolveRank(250, matchesPlayed: 1);
        Assert.Equal(RankTier.Bronze1, bronze1.Tier);
        Assert.Equal("Bronze 1", bronze1.DisplayName);

        var gold2 = RankCalculator.ResolveRank(1250, matchesPlayed: 5);
        Assert.Equal(RankTier.Gold2, gold2.Tier);
        Assert.Equal("Gold 2", gold2.DisplayName);

        var onyx3 = RankCalculator.ResolveRank(2240, matchesPlayed: 20);
        Assert.Equal(RankTier.Onyx3, onyx3.Tier);
        Assert.Equal("Onyx 3", onyx3.DisplayName);

        var nemesis = RankCalculator.ResolveRank(2410, matchesPlayed: 30);
        Assert.Equal(RankTier.Nemesis, nemesis.Tier);
        Assert.Equal("Nemesis", nemesis.DisplayName);

        var arch100 = RankCalculator.ResolveRank(2500, matchesPlayed: 40);
        Assert.Equal(RankTier.Archnemesis, arch100.Tier);
        Assert.Equal(100, arch100.ArchnemesisStanding);
        Assert.Equal("Archnemesis #100", arch100.DisplayName);

        var arch50 = RankCalculator.ResolveRank(3000, matchesPlayed: 45);
        Assert.Equal(50, arch50.ArchnemesisStanding);
        Assert.Equal("Archnemesis #50", arch50.DisplayName);

        var arch1 = RankCalculator.ResolveRank(3600, matchesPlayed: 80);
        Assert.Equal(1, arch1.ArchnemesisStanding);
        Assert.Equal("Archnemesis #1", arch1.DisplayName);
    }

    [Fact]
    public void EvaluateMatchElo_SkipsShortOrEmptyRunsAndCalibratesValidRuns()
    {
        var gridshot = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.Gridshot);
        var tooShort = new SessionMetrics
        {
            ScenarioId = gridshot.Id,
            ScenarioName = gridshot.Name,
            Difficulty = gridshot.Difficulty,
            Score = 500,
            Hits = 5,
            Misses = 0,
            ElapsedSeconds = 5.0
        };

        var skipped = RankCalculator.EvaluateMatchElo(0, 0, tooShort, gridshot);
        Assert.False(skipped.Applied);
        Assert.Equal(0, skipped.EloDelta);
        Assert.Equal(RankTier.NoRank, skipped.RankAfter.Tier);

        var strongCalibration = new SessionMetrics
        {
            ScenarioId = gridshot.Id,
            ScenarioName = gridshot.Name,
            Difficulty = gridshot.Difficulty,
            Score = 8800,
            Hits = 92,
            Misses = 4,
            AverageReactionMs = 210,
            HitsPerMinute = 92.0,
            ElapsedSeconds = 60.0
        };

        var calibrated = RankCalculator.EvaluateMatchElo(0, 0, strongCalibration, gridshot);
        Assert.True(calibrated.Applied);
        Assert.True(calibrated.IsCalibrationMatch);
        Assert.InRange(calibrated.EloAfter, 450, 1450);
        Assert.NotEqual(RankTier.NoRank, calibrated.RankAfter.Tier);

        var dummy = ScenarioPresets.All.Single(s => s.Kind == ScenarioKind.DummyPractice);
        var followUp = new SessionMetrics
        {
            ScenarioId = dummy.Id,
            ScenarioName = dummy.Name,
            Difficulty = dummy.Difficulty,
            Score = 11200,
            Hits = 420,
            Misses = 18,
            AverageReactionMs = 195,
            HitsPerMinute = 420.0,
            ElapsedSeconds = 60.0
        };

        var gained = RankCalculator.EvaluateMatchElo(900, 1, followUp, dummy);
        Assert.True(gained.Applied);
        Assert.False(gained.IsCalibrationMatch);
        Assert.True(gained.EloDelta > 0);
        Assert.True(gained.EloAfter > 900);
    }

    [Fact]
    public void UpdateManifestLogic_ParsesSemverTagsUrlsAndSha256Manifests()
    {
        Assert.True(UpdateManifestLogic.TryParseSemver("1.0.2+abc1234", out var v102));
        Assert.Equal(new Version(1, 0, 2), v102);
        Assert.True(UpdateManifestLogic.TryParseSemver("1.0.4-beta+deadbeef", out var v104, out string pre104));
        Assert.Equal(new Version(1, 0, 4), v104);
        Assert.Equal("beta", pre104);

        Assert.True(UpdateManifestLogic.IsNewerVersion("1.0.2", "v1.0.3"));
        Assert.True(UpdateManifestLogic.IsNewerVersion("1.0.3", "v1.0.4-beta"));
        Assert.True(UpdateManifestLogic.IsNewerVersion("1.0.4-beta", "v1.0.4"));
        Assert.False(UpdateManifestLogic.IsNewerVersion("1.0.4-beta", "v1.0.4-beta"));
        Assert.False(UpdateManifestLogic.IsNewerVersion("1.0.4-beta", "v1.0.3"));
        Assert.False(UpdateManifestLogic.IsNewerVersion("1.0.3", "v1.0.3"));
        Assert.False(UpdateManifestLogic.IsNewerVersion("1.0.3", "v1.0.2"));
        Assert.True(UpdateManifestLogic.CompareVersions("1.0.3", "1.0.4-beta") < 0);
        Assert.True(UpdateManifestLogic.CompareVersions("1.0.4-beta", "1.0.4") < 0);

        Assert.True(UpdateManifestLogic.IsPrereleaseVersion("1.0.4-beta"));
        Assert.True(UpdateManifestLogic.IsPrereleaseVersion("v1.0.6-beta"));
        Assert.False(UpdateManifestLogic.IsPrereleaseVersion("1.0.5"));

        // Stable users (IncludeBetaUpdates = false) never receive -beta / prerelease updates
        Assert.False(UpdateManifestLogic.ShouldOfferUpdate("1.0.5", "v1.0.6-beta", candidateIsGitHubPrerelease: true, includeBetaUpdates: false));
        Assert.False(UpdateManifestLogic.ShouldOfferUpdate("1.0.5", "v1.0.6-beta", candidateIsGitHubPrerelease: false, includeBetaUpdates: false));
        Assert.True(UpdateManifestLogic.ShouldOfferUpdate("1.0.5", "v1.0.6-beta", candidateIsGitHubPrerelease: true, includeBetaUpdates: true));
        Assert.True(UpdateManifestLogic.ShouldOfferUpdate("1.0.4-beta", "v1.0.5", candidateIsGitHubPrerelease: false, includeBetaUpdates: false));
        Assert.False(UpdateManifestLogic.ShouldOfferUpdate("1.0.5", "v1.0.5", candidateIsGitHubPrerelease: false, includeBetaUpdates: true));

        Assert.Equal(
            "v1.0.5",
            UpdateManifestLogic.ExtractTagFromLocation("https://github.com/fanswarecommunity-jpg/ORBAIM/releases/tag/v1.0.5"));
        Assert.Equal(
            "releases",
            UpdateManifestLogic.ExtractTagFromLocation("https://github.com/fanswarecommunity-jpg/ORBAIM/releases"));

        const string sums = """
            0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef  ORBAIM-Portable.zip
            fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210 *ORBAIM-Setup-v1.0.5.exe
            """;
        Assert.True(UpdateManifestLogic.TryExtractInstallerEntry(sums, "v1.0.5", out string fileName, out string sha));
        Assert.Equal("ORBAIM-Setup-v1.0.5.exe", fileName);
        Assert.Equal("fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210", sha);
    }

    [Fact]
    public void RankBadgeAtlasLayout_ParsesHeaderAndMapsAllTwentyOneRankSpritesUniquely()
    {
        byte[] validHeaderPlusPixels = new byte[RankBadgeAtlasLayout.HeaderBytes + 672 * 288 * 4];
        BitConverter.GetBytes(672).CopyTo(validHeaderPlusPixels, 0);
        BitConverter.GetBytes(288).CopyTo(validHeaderPlusPixels, 4);
        BitConverter.GetBytes(7).CopyTo(validHeaderPlusPixels, 8);
        BitConverter.GetBytes(3).CopyTo(validHeaderPlusPixels, 12);
        BitConverter.GetBytes(96).CopyTo(validHeaderPlusPixels, 16);

        Assert.True(RankBadgeAtlasLayout.TryParseHeader(validHeaderPlusPixels, out var header));
        Assert.Equal(672, header.Width);
        Assert.Equal(288, header.Height);
        Assert.Equal(7, header.Cols);
        Assert.Equal(3, header.Rows);
        Assert.Equal(96, header.CellSize);

        Assert.False(RankBadgeAtlasLayout.TryParseHeader(validHeaderPlusPixels.AsSpan(0, 12), out _));
        Assert.False(RankBadgeAtlasLayout.TryParseHeader(validHeaderPlusPixels.AsSpan(0, 100), out _));

        Assert.Equal(0, RankBadgeAtlasLayout.GetSlotIndex(RankTier.NoRank));
        Assert.True(RankBadgeAtlasLayout.TryGetTileUv(RankTier.NoRank, header, out var noRankMin, out var noRankMax));
        Assert.InRange(noRankMin.X, 0f, 1f);
        Assert.True(noRankMax.X > noRankMin.X && noRankMax.Y > noRankMin.Y);

        var seenSlots = new HashSet<int>();
        foreach (var def in RankCalculator.Ladder)
        {
            int slot = RankBadgeAtlasLayout.GetSlotIndex(def.Tier);
            Assert.InRange(slot, 0, RankBadgeAtlasLayout.SpriteSlotCount - 1);
            Assert.True(seenSlots.Add(slot), $"Duplicate slot index {slot} for {def.Tier}");

            Assert.True(RankBadgeAtlasLayout.TryGetTileUv(def.Tier, header, out var uvMin, out var uvMax));
            Assert.InRange(uvMin.X, 0f, 1f);
            Assert.InRange(uvMin.Y, 0f, 1f);
            Assert.InRange(uvMax.X, 0f, 1f);
            Assert.InRange(uvMax.Y, 0f, 1f);
            Assert.True(uvMax.X > uvMin.X && uvMax.Y > uvMin.Y);
        }

        Assert.Equal(RankBadgeAtlasLayout.SpriteSlotCount, seenSlots.Count);
        Assert.Equal(21, RankBadgeAtlasLayout.SpriteSlotCount);
        Assert.Equal(19, RankBadgeAtlasLayout.GetSlotIndex(RankTier.Nemesis));
        Assert.Equal(20, RankBadgeAtlasLayout.GetSlotIndex(RankTier.Archnemesis));
    }

    [Fact]
    public void UpdateManifestLogic_ParsesReleasesAtomAndExpandedAssetsExcludingMobileTags()
    {
        const string atomXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <feed xmlns="http://www.w3.org/2005/Atom">
              <entry>
                <id>tag:github.com,2008:Repository/1/v1.0.5-beta</id>
                <updated>2026-12-07T09:00:00Z</updated>
                <link rel="alternate" type="text/html" href="https://github.com/fanswarecommunity-jpg/ORBAIM/releases/tag/v1.0.5-beta"/>
                <title>ORBAIM v1.0.5-beta</title>
              </entry>
              <entry>
                <id>tag:github.com,2008:Repository/1/ORBAIMobile-1.0.0-beta</id>
                <updated>2026-12-07T09:05:00Z</updated>
                <link rel="alternate" type="text/html" href="https://github.com/fanswarecommunity-jpg/ORBAIM/releases/tag/ORBAIMobile-1.0.0-beta"/>
                <title>ORBAIMobile 1.0.0-beta</title>
              </entry>
              <entry>
                <id>tag:github.com,2008:Repository/1/ORBAIMOBILE-1.0.6</id>
                <updated>2026-12-07T09:10:00Z</updated>
                <link rel="alternate" type="text/html" href="https://github.com/fanswarecommunity-jpg/ORBAIM/releases/tag/ORBAIMOBILE-1.0.6"/>
                <title>ORBAIMobile 1.0.6</title>
              </entry>
              <entry>
                <id>tag:github.com,2008:Repository/1/v1.0.5</id>
                <updated>2026-12-06T09:00:00Z</updated>
                <link rel="alternate" type="text/html" href="https://github.com/fanswarecommunity-jpg/ORBAIM/releases/tag/v1.0.5"/>
                <title>ORBAIM v1.0.5</title>
              </entry>
            </feed>
            """;

        var parsed = UpdateManifestLogic.ParseReleasesAtom(atomXml);
        Assert.Equal(2, parsed.Count);
        Assert.DoesNotContain(parsed, r => r.TagName.StartsWith("ORBAIMobile", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("v1.0.5", parsed[0].TagName);
        Assert.False(parsed[0].IsPrerelease);
        Assert.Equal("v1.0.5-beta", parsed[1].TagName);
        Assert.True(parsed[1].IsPrerelease);

        const string expandedHtml = """
            <a href="/fanswarecommunity-jpg/ORBAIM/releases/download/v1.0.5-beta/ORBAIM-Setup-v1.0.5-beta.exe">Setup</a>
            <a href="/fanswarecommunity-jpg/ORBAIM/releases/download/v1.0.5-beta/SHA256SUMS.txt">Sums</a>
            """;
        Assert.True(UpdateManifestLogic.TryParseExpandedAssetsHtml(expandedHtml, "v1.0.5-beta", out string exeName, out string exeUrl, out string shaUrl));
        Assert.Equal("ORBAIM-Setup-v1.0.5-beta.exe", exeName);
        Assert.Contains("ORBAIM-Setup-v1.0.5-beta.exe", exeUrl);
        Assert.EndsWith("SHA256SUMS.txt", shaUrl);
    }
}
