using System.Text;
using ORBAIM.Configuration.Detection;

namespace ORBAIM.Configuration.Decoding;

public interface ITextTransformStep
{
    string Name { get; }
    string Description { get; }
    string Apply(string input);
}

public sealed class ReverseStringTransform : ITextTransformStep
{
    public string Name => "Reverse String";
    public string Description => "Reverses character order from end to start.";
    public string Apply(string input)
    {
        char[] arr = input.ToCharArray();
        Array.Reverse(arr);
        return new string(arr);
    }
}

public sealed class AsciiShiftTransform(int offset) : ITextTransformStep
{
    public string Name => $"ASCII Character Shift ({(offset >= 0 ? "+" : "")}{offset})";
    public string Description => $"Shifts each character code point by {offset}.";
    public string Apply(string input)
    {
        var sb = new StringBuilder(input.Length);
        foreach (char c in input)
        {
            sb.Append((char)(c + offset));
        }
        return sb.ToString();
    }
}

public sealed class Base64DecodeTransform : ITextTransformStep
{
    public string Name => "Base64 Decode";
    public string Description => "Decodes Base64 payload to UTF-8 text.";
    public string Apply(string input)
    {
        byte[] bytes = Convert.FromBase64String(input.Trim());
        return Encoding.UTF8.GetString(bytes);
    }
}

public sealed class HexDecodeTransform : ITextTransformStep
{
    public string Name => "Hexadecimal Decode";
    public string Description => "Decodes hex pairs to UTF-8 text.";
    public string Apply(string input)
    {
        byte[] bytes = Convert.FromHexString(input.Trim());
        return Encoding.UTF8.GetString(bytes);
    }
}

public sealed record DecodePipelineResult(
    bool Success,
    string DecodedText,
    IReadOnlyList<string> AppliedSteps,
    bool IsEncryptedOrUnsupported,
    string Explanation,
    string? ErrorMessage = null);

public sealed class DecoderPipeline
{
    public DecodePipelineResult Decode(string rawText, FormatDetectionResult detection)
    {
        if (detection.FormatKind == DetectedFormatKind.InvalidOrEmpty)
        {
            return new DecodePipelineResult(false, string.Empty, [], false,
                "Cannot decode empty input.", "Empty configuration file.");
        }

        if (detection.IsEncryptedOrUnsupported)
        {
            return new DecodePipelineResult(false, string.Empty, [], true,
                "Content appears encrypted or uses an unrecognized format. ORBAIM does not brute-force or bypass encryption without a valid key.",
                "Unrecognized or encrypted payload.");
        }

        var steps = new List<ITextTransformStep>();
        switch (detection.FormatKind)
        {
            case DetectedFormatKind.RobloxRivalsReversedShifted:
                steps.Add(new ReverseStringTransform());
                steps.Add(new AsciiShiftTransform(-1));
                break;
            case DetectedFormatKind.ReversedText:
                steps.Add(new ReverseStringTransform());
                break;
            case DetectedFormatKind.Base64Encoded:
                steps.Add(new Base64DecodeTransform());
                break;
            case DetectedFormatKind.HexEncoded:
                steps.Add(new HexDecodeTransform());
                break;
            case DetectedFormatKind.PlainJsonObject:
            case DetectedFormatKind.PlainJsonTupleArray:
            case DetectedFormatKind.KeyValuePlainText:
                return new DecodePipelineResult(true, rawText.Trim(), ["Identity (No Obfuscation)"], false,
                    "Configuration was already readable plain text / JSON; no deobfuscation transform needed.");
        }

        try
        {
            string current = rawText;
            var applied = new List<string>(steps.Count);
            foreach (var step in steps)
            {
                current = step.Apply(current);
                applied.Add(step.Name);
            }

            return new DecodePipelineResult(true, current, applied, false,
                $"Applied reversible transformation pipeline: {string.Join(" -> ", applied)}. Note: this is deobfuscation/decoding, not cryptographic decryption.");
        }
        catch (Exception ex)
        {
            return new DecodePipelineResult(false, string.Empty, [], false,
                "Transformation pipeline failed on malformed input.", ex.Message);
        }
    }
}
