using ORBAIM.Configuration.Adapters.RobloxRivals;
using ORBAIM.Configuration.Comparison;
using ORBAIM.Configuration.Decoding;
using ORBAIM.Configuration.Detection;
using ORBAIM.Configuration.Export;
using ORBAIM.Configuration.Import;
using ORBAIM.Configuration.Parsing;
using Xunit;

namespace ORBAIM.Tests;

public sealed class RobloxRivalsDecoderTests
{
    private static string FixturePath => Path.Combine(AppContext.BaseDirectory, "Fixtures", "roblox_rivals_sample.txt");

    [Fact]
    public void DecodesSuppliedRobloxRivalsFixture_PreservesOriginalAndExtractsAllEntries()
    {
        var imported = ConfigFileImporter.ImportFromFile(FixturePath);
        Assert.NotEmpty(imported.RawBytes);
        Assert.StartsWith("^^fvsu-#hojlojT", imported.RawText);

        var detection = ConfigFormatDetector.Analyze(imported.RawText);
        Assert.Equal(DetectedFormatKind.RobloxRivalsReversedShifted, detection.FormatKind);
        Assert.False(detection.IsEncryptedOrUnsupported);

        var pipeline = new DecoderPipeline();
        var decoded = pipeline.Decode(imported.RawText, detection);
        Assert.True(decoded.Success);
        Assert.StartsWith("[[\"Shadows Disabled\",true]", decoded.DecodedText);

        var parsed = ConfigStructureParser.Parse(decoded.DecodedText);
        Assert.True(parsed.Success);
        Assert.Equal(350, parsed.Entries.Count);

        var adapter = new RobloxRivalsAdapter();
        var analyzed = adapter.Analyze(parsed.Entries);
        Assert.Equal(350, analyzed.Count);

        var sens = analyzed.Single(f => f.Key == "Camera Sensitivity");
        Assert.Equal(0.95, Convert.ToDouble(sens.RawValue));
        Assert.Equal(ConfigValueType.Number, sens.ValueType);
        Assert.Equal(MeaningConfidence.Confirmed, sens.Confidence);

        var fov = analyzed.Single(f => f.Key == "Camera FOV");
        Assert.Equal(92.0, Convert.ToDouble(fov.RawValue));

        var autoSprint = analyzed.Single(f => f.Key == "Auto Sprint");
        Assert.Equal(true, autoSprint.RawValue);
        Assert.Equal(ConfigValueType.Boolean, autoSprint.ValueType);

        var nilKey = analyzed.Single(f => f.Key == "Hotkey GamepadShoot2");
        Assert.True(nilKey.IsNullLike);
        Assert.Equal(ConfigValueType.NullLike, nilKey.ValueType);
    }

    [Fact]
    public void PreservesUnknownKeys_AndNeverInventsExplanations()
    {
        const string json = """[["Camera FOV",103],["Custom Unverified Flag",42]]""";
        var parsed = ConfigStructureParser.Parse(json);
        Assert.True(parsed.Success);

        var adapter = new RobloxRivalsAdapter();
        var analyzed = adapter.Analyze(parsed.Entries);
        var unknown = analyzed.Single(f => f.Key == "Custom Unverified Flag");
        Assert.False(unknown.IsKnownField);
        Assert.Equal(MeaningConfidence.Unknown, unknown.Confidence);
        Assert.Contains("Unrecognized", unknown.Description);

        string exported = ConfigExporter.BuildDecodedTupleJson(parsed.Entries);
        var reparsed = ConfigStructureParser.Parse(exported);
        Assert.True(reparsed.Success);
        Assert.Equal(2, reparsed.Entries.Count);
    }

    [Fact]
    public void RejectsCorruptedOrEncryptedInput_WithoutSilentFallback()
    {
        var emptyDetect = ConfigFormatDetector.Analyze("   ");
        Assert.Equal(DetectedFormatKind.InvalidOrEmpty, emptyDetect.FormatKind);

        var opaqueDetect = ConfigFormatDetector.Analyze("x9!kP2#mQ8$vL1@zR7*wN4");
        Assert.True(opaqueDetect.IsEncryptedOrUnsupported);

        var pipeline = new DecoderPipeline();
        var res = pipeline.Decode("x9!kP2#mQ8$vL1@zR7*wN4", opaqueDetect);
        Assert.False(res.Success);
        Assert.True(res.IsEncryptedOrUnsupported);

        var brokenJson = ConfigStructureParser.Parse("[[\"Camera FOV\",");
        Assert.False(brokenJson.Success);
    }

    [Fact]
    public void ComparesTwoConfigs_AccuratelyDetectsModifiedAndAddedFields()
    {
        var adapter = new RobloxRivalsAdapter();
        var left = adapter.Analyze(ConfigStructureParser.Parse("""[["Camera FOV",92],["Auto Sprint",true]]""").Entries);
        var right = adapter.Analyze(ConfigStructureParser.Parse("""[["Camera FOV",103],["Auto Sprint",true],["New Flag",false]]""").Entries);

        var report = ConfigComparator.Compare(left, right);
        Assert.Equal(1, report.AddedCount);
        Assert.Equal(1, report.ModifiedCount);
        Assert.Equal(1, report.IdenticalCount);
        Assert.Equal(0, report.RemovedCount);
    }
}
