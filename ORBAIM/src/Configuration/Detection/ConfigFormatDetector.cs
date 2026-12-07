namespace ORBAIM.Configuration.Detection;

public enum DetectedFormatKind
{
    PlainJsonObject,
    PlainJsonTupleArray,
    RobloxRivalsReversedShifted,
    Base64Encoded,
    HexEncoded,
    ReversedText,
    KeyValuePlainText,
    EncryptedOrOpaque,
    InvalidOrEmpty
}

public sealed record FormatDetectionResult(
    DetectedFormatKind FormatKind,
    double Confidence,
    string Summary,
    bool IsEncryptedOrUnsupported);

public static class ConfigFormatDetector
{
    public static FormatDetectionResult Analyze(string rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return new FormatDetectionResult(DetectedFormatKind.InvalidOrEmpty, 1.0,
                "Input is empty or contains only whitespace.", false);
        }

        string trimmed = rawText.Trim();

        // 1. Direct JSON check
        if ((trimmed.StartsWith('{') && trimmed.EndsWith('}')) ||
            (trimmed.StartsWith('[') && trimmed.EndsWith(']')))
        {
            return new FormatDetectionResult(
                trimmed.StartsWith('[') ? DetectedFormatKind.PlainJsonTupleArray : DetectedFormatKind.PlainJsonObject,
                0.95,
                "Detected standard JSON structure without transport obfuscation.",
                false);
        }

        // 2. Roblox Rivals reversible obfuscation signature:
        // Reversed + ASCII shift +1 on original => ends with "\\\\" or "\\", starts with "^^"
        if (trimmed.StartsWith("^^") || trimmed.EndsWith("\\\\") || trimmed.Contains("#-^"))
        {
            return new FormatDetectionResult(
                DetectedFormatKind.RobloxRivalsReversedShifted,
                0.98,
                "Detected reversed + ASCII character-shifted (+1 encoded / -1 decode) Roblox Rivals tuple array signature.",
                false);
        }

        // 3. Reversed plain JSON
        if ((trimmed.StartsWith('}') && trimmed.EndsWith('{')) ||
            (trimmed.StartsWith("]]") && trimmed.EndsWith("[[")))
        {
            return new FormatDetectionResult(
                DetectedFormatKind.ReversedText,
                0.90,
                "Detected reversed JSON string structure.",
                false);
        }

        // 4. Hexadecimal stream
        if (trimmed.Length >= 8 && trimmed.Length % 2 == 0 && trimmed.All(Uri.IsHexDigit))
        {
            return new FormatDetectionResult(
                DetectedFormatKind.HexEncoded,
                0.85,
                "Detected hexadecimal-encoded payload.",
                false);
        }

        // 5. Base64 stream
        if (trimmed.Length >= 8 && trimmed.Length % 4 == 0 && IsLikelyBase64(trimmed))
        {
            return new FormatDetectionResult(
                DetectedFormatKind.Base64Encoded,
                0.80,
                "Detected Base64-encoded payload.",
                false);
        }

        // 6. Plain key=value, key:value, or INI section text
        if (trimmed.Contains('=') || (trimmed.Contains('\n') && trimmed.Contains(':')))
        {
            return new FormatDetectionResult(
                DetectedFormatKind.KeyValuePlainText,
                0.78,
                "Detected key/value or INI plain-text configuration.",
                false);
        }

        return new FormatDetectionResult(
            DetectedFormatKind.EncryptedOrOpaque,
            0.0,
            "Format could not be matched to a known reversible encoding. If the file is encrypted with a secret key, ORBAIM cannot decrypt it without authorization/key.",
            true);
    }

    private static bool IsLikelyBase64(string s)
    {
        foreach (char c in s)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c == '+' || c == '/' || c == '='))
                return false;
        }
        return true;
    }
}
