using System.Text;
using System.Text.Json;

namespace ORBAIMobile.Configuration;

public sealed record DecodedConfigField(string Key, string Value, string Category, string Explanation);

public sealed record ConfigDecodeResult(
    bool Success,
    string DetectedFormat,
    string PrettyJson,
    IReadOnlyList<DecodedConfigField> Fields,
    string ErrorMessage);

public static class ConfigLabDecoder
{
    public static ConfigDecodeResult Decode(string rawInput)
    {
        if (string.IsNullOrWhiteSpace(rawInput))
            return new ConfigDecodeResult(false, "Empty", string.Empty, [], "Paste a Roblox Rivals, JSON, Base64, or Hex configuration string.");

        string trimmed = rawInput.Trim();

        // 1. Plain JSON
        if (TryParseJson(trimmed, "Plain JSON", out var plain))
            return plain;

        // 2. Roblox Rivals Encoding (Reverse string -> subtract 1 from each ASCII char code)
        string reversedShifted = DecodeRobloxRivals(trimmed);
        if (TryParseJson(reversedShifted, "Roblox Rivals (Reverse + ASCII -1)", out var rivals))
            return rivals;

        // 3. Base64 -> JSON or Rivals
        try
        {
            byte[] b64 = Convert.FromBase64String(trimmed);
            string b64Str = Encoding.UTF8.GetString(b64);
            if (TryParseJson(b64Str, "Base64 JSON", out var b64Res))
                return b64Res;
            if (TryParseJson(DecodeRobloxRivals(b64Str), "Base64 + Roblox Rivals", out var b64Rivals))
                return b64Rivals;
        }
        catch { }

        // 4. Hex -> JSON
        if (trimmed.Length % 2 == 0 && trimmed.All(c => Uri.IsHexDigit(c)))
        {
            try
            {
                byte[] hexBytes = Convert.FromHexString(trimmed);
                string hexStr = Encoding.UTF8.GetString(hexBytes);
                if (TryParseJson(hexStr, "Hex Encoded JSON", out var hexRes))
                    return hexRes;
            }
            catch { }
        }

        // 5. Fallback key=value / INI inspector
        var kvFields = new List<DecodedConfigField>();
        foreach (string line in trimmed.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = line.IndexOf('=');
            if (eq > 0)
            {
                string k = line[..eq].Trim();
                string v = line[(eq + 1)..].Trim();
                kvFields.Add(new DecodedConfigField(k, v, ClassifyKey(k), ExplainField(k)));
            }
        }
        if (kvFields.Count > 0)
        {
            string kvJson = JsonSerializer.Serialize(kvFields.ToDictionary(f => f.Key, f => f.Value), new JsonSerializerOptions { WriteIndented = true });
            return new ConfigDecodeResult(true, "Key-Value Config", kvJson, kvFields, string.Empty);
        }

        return new ConfigDecodeResult(false, "Unknown", reversedShifted, [], "Could not parse as JSON, Roblox Rivals export, Base64, Hex, or key=value.");
    }

    public static string EncodeRobloxRivals(string json)
    {
        if (string.IsNullOrEmpty(json)) return string.Empty;
        char[] arr = new char[json.Length];
        for (int i = 0; i < json.Length; i++)
        {
            arr[json.Length - 1 - i] = (char)(json[i] + 1);
        }
        return new string(arr);
    }

    private static string DecodeRobloxRivals(string encoded)
    {
        char[] arr = new char[encoded.Length];
        for (int i = 0; i < encoded.Length; i++)
        {
            arr[encoded.Length - 1 - i] = (char)(encoded[i] - 1);
        }
        return new string(arr);
    }

    private static bool TryParseJson(string candidate, string format, out ConfigDecodeResult result)
    {
        try
        {
            using var doc = JsonDocument.Parse(candidate);
            string pretty = JsonSerializer.Serialize(doc.RootElement, new JsonSerializerOptions { WriteIndented = true });
            var fields = new List<DecodedConfigField>();
            FlattenJson(doc.RootElement, string.Empty, fields);
            result = new ConfigDecodeResult(true, format, pretty, fields, string.Empty);
            return true;
        }
        catch
        {
            result = new ConfigDecodeResult(false, format, string.Empty, [], string.Empty);
            return false;
        }
    }

    private static void FlattenJson(JsonElement el, string prefix, List<DecodedConfigField> fields)
    {
        if (el.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in el.EnumerateObject())
            {
                string path = string.IsNullOrEmpty(prefix) ? prop.Name : $"{prefix}.{prop.Name}";
                FlattenJson(prop.Value, path, fields);
            }
        }
        else if (el.ValueKind == JsonValueKind.Array)
        {
            int idx = 0;
            foreach (var item in el.EnumerateArray())
            {
                FlattenJson(item, $"{prefix}[{idx++}]", fields);
            }
        }
        else
        {
            string val = el.ToString();
            fields.Add(new DecodedConfigField(prefix, val, ClassifyKey(prefix), ExplainField(prefix)));
        }
    }

    private static string ClassifyKey(string key)
    {
        string lower = key.ToLowerInvariant();
        if (lower.Contains("sens") || lower.Contains("aim") || lower.Contains("fov")) return "Aim & Camera";
        if (lower.Contains("crosshair") || lower.Contains("dot") || lower.Contains("color")) return "Crosshair";
        if (lower.Contains("graphics") || lower.Contains("shadow") || lower.Contains("quality") || lower.Contains("fps")) return "Video";
        return "General";
    }

    private static string ExplainField(string key)
    {
        string lower = key.ToLowerInvariant();
        if (lower.Contains("sens")) return "Scales angular camera rotation per input unit.";
        if (lower.Contains("fov")) return "Sets horizontal/vertical camera field of view.";
        if (lower.Contains("ads")) return "Controls zoom magnification and ADS sensitivity ratio.";
        if (lower.Contains("crosshair")) return "Defines reticle geometry, gap, opacity, or tint.";
        if (lower.Contains("slide") || lower.Contains("bind") || lower.Contains("key")) return "Maps movement or combat input behavior.";
        return "Game profile setting preserved during lossless re-export.";
    }
}
