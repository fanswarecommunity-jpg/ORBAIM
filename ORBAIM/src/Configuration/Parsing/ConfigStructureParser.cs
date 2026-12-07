using System.Text.Json;

namespace ORBAIM.Configuration.Parsing;

public enum ConfigValueType
{
    Boolean,
    Number,
    String,
    ColorHex,
    NullLike,
    Unknown
}

public sealed record ParsedConfigEntry(
    int Index,
    string Key,
    object? RawValue,
    string DisplayValue,
    ConfigValueType ValueType,
    bool IsNullLike);

public sealed record ParseResult(
    bool Success,
    string StructureType,
    IReadOnlyList<ParsedConfigEntry> Entries,
    string? ErrorMessage = null);

public static class ConfigStructureParser
{
    public static ParseResult Parse(string decodedText)
    {
        if (string.IsNullOrWhiteSpace(decodedText))
            return new ParseResult(false, "Empty", [], "Decoded text is empty.");

        string trimmed = decodedText.Trim();

        // 1. JSON parsing (tuple array [[k,v], ...] or object {"k":v})
        if (trimmed.StartsWith('[') || trimmed.StartsWith('{'))
        {
            try
            {
                using var doc = JsonDocument.Parse(trimmed);
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    var entries = new List<ParsedConfigEntry>();
                    int idx = 0;
                    foreach (var elem in doc.RootElement.EnumerateArray())
                    {
                        if (elem.ValueKind != JsonValueKind.Array || elem.GetArrayLength() < 2)
                            return new ParseResult(false, "InvalidJsonTupleArray", [],
                                $"Expected 2-element [key, value] array at index {idx}.");

                        string key = elem[0].GetString() ?? $"unknown_{idx}";
                        entries.Add(BuildEntry(idx++, key, elem[1]));
                    }
                    return new ParseResult(true, "JsonTupleArray", entries);
                }

                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    var entries = new List<ParsedConfigEntry>();
                    int idx = 0;
                    foreach (var prop in doc.RootElement.EnumerateObject())
                    {
                        entries.Add(BuildEntry(idx++, prop.Name, prop.Value));
                    }
                    return new ParseResult(true, "JsonObject", entries);
                }
            }
            catch (JsonException ex)
            {
                return new ParseResult(false, "MalformedJson", [], $"JSON parse error: {ex.Message}");
            }
        }

        // 2. Plain text key=value / key:value / INI fallback
        var plainEntries = new List<ParsedConfigEntry>();
        int lineIdx = 0;
        string currentSection = string.Empty;
        foreach (string rawLine in trimmed.Split('\n'))
        {
            string line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#') || line.StartsWith(';') || line.StartsWith("//"))
                continue;

            if (line.StartsWith('[') && line.EndsWith(']') && !line.Contains('='))
            {
                currentSection = line[1..^1].Trim();
                continue;
            }

            int sep = line.IndexOf('=');
            if (sep < 0) sep = line.IndexOf(':');
            if (sep <= 0)
                return new ParseResult(false, "UnrecognizedText", [], $"Could not parse line: {line}");

            string rawKey = line[..sep].Trim().Trim('"');
            string k = string.IsNullOrEmpty(currentSection) ? rawKey : rawKey;
            string v = line[(sep + 1)..].Trim().Trim('"');
            var (valType, parsedObj, isNullLike) = ClassifyScalarString(v);
            plainEntries.Add(new ParsedConfigEntry(lineIdx++, k, parsedObj, v, valType, isNullLike));
        }

        return plainEntries.Count > 0
            ? new ParseResult(true, "PlainKeyValue", plainEntries)
            : new ParseResult(false, "Empty", [], "No configuration entries found.");
    }

    private static ParsedConfigEntry BuildEntry(int index, string key, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.True:
            case JsonValueKind.False:
                bool b = value.GetBoolean();
                return new ParsedConfigEntry(index, key, b, b ? "true" : "false", ConfigValueType.Boolean, false);

            case JsonValueKind.Number:
                double d = value.GetDouble();
                return new ParsedConfigEntry(index, key, d, d.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ConfigValueType.Number, false);

            case JsonValueKind.String:
                string s = value.GetString() ?? "";
                bool isNullLike = s.Equals("nil", StringComparison.OrdinalIgnoreCase) ||
                                  s.Equals("null", StringComparison.OrdinalIgnoreCase) ||
                                  s.Equals("none", StringComparison.OrdinalIgnoreCase);
                ConfigValueType type = isNullLike
                    ? ConfigValueType.NullLike
                    : (s.StartsWith('#') && (s.Length == 7 || s.Length == 4) ? ConfigValueType.ColorHex : ConfigValueType.String);
                return new ParsedConfigEntry(index, key, s, s, type, isNullLike);

            case JsonValueKind.Null:
                return new ParsedConfigEntry(index, key, null, "null", ConfigValueType.NullLike, true);

            default:
                return new ParsedConfigEntry(index, key, value.GetRawText(), value.GetRawText(), ConfigValueType.Unknown, false);
        }
    }

    private static (ConfigValueType Type, object? Value, bool IsNullLike) ClassifyScalarString(string v)
    {
        if (v.Equals("true", StringComparison.OrdinalIgnoreCase)) return (ConfigValueType.Boolean, true, false);
        if (v.Equals("false", StringComparison.OrdinalIgnoreCase)) return (ConfigValueType.Boolean, false, false);
        if (double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d))
            return (ConfigValueType.Number, d, false);
        if (v.Equals("nil", StringComparison.OrdinalIgnoreCase) || v.Equals("null", StringComparison.OrdinalIgnoreCase))
            return (ConfigValueType.NullLike, v, true);
        if (v.StartsWith('#') && (v.Length == 7 || v.Length == 4))
            return (ConfigValueType.ColorHex, v, false);
        return (ConfigValueType.String, v, false);
    }
}
