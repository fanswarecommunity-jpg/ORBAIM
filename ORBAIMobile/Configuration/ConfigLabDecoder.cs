using System.Globalization;
using System.Text;
using System.Text.Json;
using ORBAIMobile.Core;

namespace ORBAIMobile.Configuration;

public sealed record DecodedConfigField(string Key, string Value, string Category, string Explanation);

public sealed record ConfigDecodeResult(
    bool Success,
    string DetectedFormat,
    string PrettyJson,
    IReadOnlyList<DecodedConfigField> Fields,
    string ErrorMessage);

public sealed record MobileConfigApplyResult(
    UserSettings UpdatedSettings,
    string ProfileName,
    IReadOnlyList<string> AppliedChanges);

public static class ConfigLabDecoder
{
    public const string SampleRivalsJson = """
        [
          ["Camera FOV", 104],
          ["Camera Sensitivity", 1.18],
          ["Camera Sensitivity X", 1.05],
          ["Camera Sensitivity Y", 0.92],
          ["Camera Inverted Y", false],
          ["Camera Sensitivity ADS", 0.64],
          ["Camera Zoom Effects", 0.55],
          ["Toggle Aim", true],
          ["Easy Slide", true],
          ["Auto Sprint", true],
          ["Crosshair Disabled", false],
          ["Crosshair Scale", 1.1],
          ["Crosshair Dot Enabled", true],
          ["Crosshair Dot Color", "#FFFFFF"],
          ["Crosshair Bars Enabled", true],
          ["Crosshair Bars Color", "#22D3EE"],
          ["Crosshair Bars Length", 9],
          ["Crosshair Bars Spacing", 5],
          ["Crosshair Bars Transparency", 0.05],
          ["Master Volume", 0.7]
        ]
        """;

    public static string SampleRivalsEncoded => EncodeRobloxRivals(SampleRivalsJson);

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
        foreach (string rawLine in trimmed.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#') || line.StartsWith("//", StringComparison.Ordinal))
                continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
                continue;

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
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in kvFields)
                dict[f.Key] = f.Value;
            string kvJson = JsonSerializer.Serialize(dict, new JsonSerializerOptions { WriteIndented = true });
            return new ConfigDecodeResult(true, "Key-Value / INI Config", kvJson, kvFields, string.Empty);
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
                // Recognize Roblox Rivals tuple arrays: [ ["Camera FOV", 92], ... ]
                if (item.ValueKind == JsonValueKind.Array &&
                    item.GetArrayLength() == 2 &&
                    item[0].ValueKind == JsonValueKind.String)
                {
                    string tupleKey = item[0].GetString() ?? $"{prefix}[{idx}]";
                    FlattenJson(item[1], tupleKey, fields);
                }
                else
                {
                    FlattenJson(item, $"{prefix}[{idx}]", fields);
                }
                idx++;
            }
        }
        else
        {
            string val = el.ValueKind == JsonValueKind.Null ? "null" : el.ToString();
            fields.Add(new DecodedConfigField(prefix, val, ClassifyKey(prefix), ExplainField(prefix)));
        }
    }

    private static string ClassifyKey(string key)
    {
        string lower = key.ToLowerInvariant();
        if (lower.Contains("sens") || lower.Contains("aim") || lower.Contains("fov") || lower.Contains("invert")) return "Aim & Camera";
        if (lower.Contains("slide") || lower.Contains("sprint") || lower.Contains("move") || lower.Contains("left")) return "Movement & Touch";
        if (lower.Contains("crosshair") || lower.Contains("dot") || lower.Contains("color")) return "Crosshair";
        if (lower.Contains("graphics") || lower.Contains("shadow") || lower.Contains("quality") || lower.Contains("fps")) return "Video";
        return "General";
    }

    private static string ExplainField(string key)
    {
        string lower = key.ToLowerInvariant();
        if (lower.Contains("sens")) return "Scales angular camera rotation per swipe/input unit.";
        if (lower.Contains("fov")) return "Sets camera field of view in degrees.";
        if (lower.Contains("ads")) return "Controls ADS magnification and aiming sensitivity ratio.";
        if (lower.Contains("crosshair")) return "Defines reticle geometry, gap, opacity, or tint.";
        if (lower.Contains("slide") || lower.Contains("sprint") || lower.Contains("move")) return "Configures Tactical Slide & Combat movement behavior.";
        return "Game profile setting preserved during lossless re-export.";
    }
}

public static class MobileConfigApplier
{
    public static MobileConfigApplyResult Apply(ConfigDecodeResult decoded, UserSettings current, string profileName = "")
    {
        if (!decoded.Success || decoded.Fields.Count == 0)
            return new MobileConfigApplyResult(current, profileName, []);

        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in decoded.Fields)
        {
            if (!string.IsNullOrWhiteSpace(f.Key))
                map[f.Key.Trim()] = f.Value.Trim();
        }

        var changes = new List<string>();
        float fov = current.Fov;
        float masterVol = current.MasterVolume;
        var ctrl = current.Controls;
        var ch = current.Crosshair;

        if (TryGetDouble(map, out double sens, "TouchSensitivity", "Camera Sensitivity", "Sensitivity", "Sens") && sens > 0)
        {
            ctrl = ctrl with { TouchSensitivity = Math.Round(Math.Clamp(sens, 0.25, 4.0), 2) };
            changes.Add($"Touch Sens -> {ctrl.TouchSensitivity:F2}");
        }
        if (TryGetDouble(map, out double sx, "Camera Sensitivity X", "Sensitivity X", "SensX") && sx > 0)
        {
            ctrl = ctrl with { SensitivityX = MathF.Round(Math.Clamp((float)sx, 0.25f, 3.0f), 2) };
            changes.Add($"Sens X -> {ctrl.SensitivityX:F2}x");
        }
        if (TryGetDouble(map, out double sy, "Camera Sensitivity Y", "Sensitivity Y", "SensY") && sy > 0)
        {
            ctrl = ctrl with { SensitivityY = MathF.Round(Math.Clamp((float)sy, 0.25f, 3.0f), 2) };
            changes.Add($"Sens Y -> {ctrl.SensitivityY:F2}x");
        }
        if (TryGetBool(map, out bool invY, "Camera Inverted Y", "Invert Y", "InvertY"))
        {
            ctrl = ctrl with { InvertY = invY };
            changes.Add($"Invert Y -> {(invY ? "On" : "Off")}");
        }
        if (TryGetDouble(map, out double camFov, "Camera FOV", "FOV", "FieldOfView", "Field Of View"))
        {
            fov = MathF.Round(Math.Clamp((float)camFov, 70f, 120f));
            changes.Add($"FOV -> {fov:F0}°");
        }
        if (TryGetDouble(map, out double adsSens, "Camera Sensitivity ADS", "ADS Sensitivity Multiplier", "AdsSensitivity") && adsSens > 0)
        {
            ctrl = ctrl with { AdsSensitivityMultiplier = MathF.Round(Math.Clamp((float)adsSens, 0.20f, 1.50f), 2) };
            changes.Add($"ADS Sens -> {ctrl.AdsSensitivityMultiplier:F2}x");
        }
        if (TryGetDouble(map, out double zoomEff, "Camera Zoom Effects", "ADS FOV Multiplier", "AdsFovMultiplier"))
        {
            float fovMult = map.ContainsKey("Camera Zoom Effects")
                ? MathF.Round(Math.Clamp(1.0f - (float)zoomEff * 0.45f, 0.45f, 0.98f), 2)
                : MathF.Round(Math.Clamp((float)zoomEff, 0.45f, 1.00f), 2);
            ctrl = ctrl with { AdsFovMultiplier = fovMult };
            changes.Add($"ADS FOV -> {ctrl.AdsFovMultiplier:F2}x");
        }
        if (TryGetBool(map, out bool toggleAim, "Toggle Aim", "ADS Toggle", "AdsModeToggle"))
        {
            ctrl = ctrl with { AdsModeToggle = toggleAim };
            changes.Add($"ADS Mode -> {(toggleAim ? "Toggle" : "Hold")}");
        }
        if (TryGetBool(map, out bool easySlide, "Easy Slide", "Easy Slide Mobile", "EasySlide"))
        {
            ctrl = ctrl with { EasySlide = easySlide };
            changes.Add($"Easy Slide -> {(easySlide ? "On" : "Off")}");
        }
        if (TryGetBool(map, out bool autoSprint, "Auto Sprint", "AutoSprint"))
        {
            ctrl = ctrl with { AutoSprint = autoSprint };
            changes.Add($"Auto Sprint -> {(autoSprint ? "On" : "Off")}");
        }
        if (TryGetBool(map, out bool leftHanded, "Left Handed", "Left Handed Touch Controls", "LeftHandedControls"))
        {
            ctrl = ctrl with { LeftHandedControls = leftHanded };
            changes.Add($"Left-Handed -> {(leftHanded ? "On" : "Off")}");
        }
        if (TryGetBool(map, out bool autoFire, "Auto Shoot", "Auto Fire", "AutoFireOnAds"))
        {
            ctrl = ctrl with { AutoFireOnAds = autoFire };
            changes.Add($"Auto-Fire on ADS -> {(autoFire ? "On" : "Off")}");
        }
        if (TryGetDouble(map, out double moveSpd, "Move Speed", "Walk Speed", "MoveSpeed"))
        {
            ctrl = ctrl with { MoveSpeed = MathF.Round(Math.Clamp((float)moveSpd, 4.5f, 12.0f), 1) };
            changes.Add($"Move Speed -> {ctrl.MoveSpeed:F1}");
        }
        if (TryGetDouble(map, out double slideSpd, "Slide Boost Speed", "Slide Speed", "SlideBoostSpeed"))
        {
            ctrl = ctrl with { SlideBoostSpeed = MathF.Round(Math.Clamp((float)slideSpd, 8.5f, 22.0f), 1) };
            changes.Add($"Slide Speed -> {ctrl.SlideBoostSpeed:F1}");
        }

        bool chChanged = false;
        if (TryGetBool(map, out bool chDisabled, "Crosshair Disabled")) { ch = ch with { Enabled = !chDisabled }; chChanged = true; }
        if (TryGetDouble(map, out double chScale, "Crosshair Scale")) { ch = ch with { Scale = MathF.Round(Math.Clamp((float)chScale, 0.35f, 3.0f), 2) }; chChanged = true; }
        if (TryGetBool(map, out bool chStatic, "Crosshair Static")) { ch = ch with { DynamicMode = !chStatic }; chChanged = true; }
        if (TryGetBool(map, out bool chDotEn, "Crosshair Dot Enabled")) { ch = ch with { DotEnabled = chDotEn }; chChanged = true; }
        if (TryGetString(map, out string dotCol, "Crosshair Dot Color")) { ch = ch with { DotColor = NormalizeHexColor(dotCol, ch.DotColor) }; chChanged = true; }
        if (TryGetDouble(map, out double dotThick, "Crosshair Dot Thickness")) { ch = ch with { DotSize = MathF.Round(Math.Clamp((float)dotThick, 1f, 14f), 1) }; chChanged = true; }
        if (TryGetBool(map, out bool barsEn, "Crosshair Bars Enabled")) { ch = ch with { BarsEnabled = barsEn }; chChanged = true; }
        if (TryGetString(map, out string barCol, "Crosshair Bars Color")) { ch = ch with { BarColor = NormalizeHexColor(barCol, ch.BarColor) }; chChanged = true; }
        if (TryGetDouble(map, out double barLen, "Crosshair Bars Length")) { ch = ch with { BarLength = MathF.Round(Math.Clamp((float)barLen, 1f, 28f), 1) }; chChanged = true; }
        if (TryGetDouble(map, out double barThick, "Crosshair Bars Thickness")) { ch = ch with { BarThickness = MathF.Round(Math.Clamp((float)barThick, 1f, 10f), 1) }; chChanged = true; }
        if (TryGetDouble(map, out double barGap, "Crosshair Bars Spacing")) { ch = ch with { BarGap = MathF.Round(Math.Clamp((float)barGap, 0f, 24f), 1) }; chChanged = true; }
        if (TryGetDouble(map, out double barTransp, "Crosshair Bars Transparency")) { ch = ch with { Opacity = MathF.Round(Math.Clamp(1.0f - (float)barTransp, 0.05f, 1.0f), 2) }; chChanged = true; }
        if (TryGetBool(map, out bool circEn, "Crosshair Circle Enabled")) { ch = ch with { CircleEnabled = circEn }; chChanged = true; }
        if (TryGetDouble(map, out double circSz, "Crosshair Circle Size")) { ch = ch with { CircleSize = MathF.Round(Math.Clamp((float)circSz, 4f, 48f), 1) }; chChanged = true; }
        if (TryGetBool(map, out bool outEn, "Crosshair Outline Enabled")) { ch = ch with { OutlineEnabled = outEn }; chChanged = true; }
        if (TryGetBool(map, out bool hmEn, "Crosshair Hitmarker Enabled")) { ch = ch with { HitmarkerEnabled = hmEn }; chChanged = true; }
        if (chChanged) changes.Add("Crosshair Updated");

        if (TryGetDouble(map, out double vol, "Master Volume", "MasterVolume", "Volume"))
        {
            masterVol = MathF.Round(Math.Clamp((float)vol, 0f, 1f), 2);
            changes.Add($"Master Volume -> {masterVol * 100f:F0}%");
        }

        string resolvedName = string.IsNullOrWhiteSpace(profileName) ? "Custom Config" : profileName.Trim();
        var next = current with
        {
            Fov = fov,
            MasterVolume = masterVol,
            ActiveConfigProfileName = resolvedName,
            Controls = ctrl,
            Crosshair = ch
        };
        return new MobileConfigApplyResult(next, resolvedName, changes);
    }

    public static MobileConfigApplyResult ApplyFromText(string rawOrDecodedText, UserSettings current, string profileName = "")
    {
        var decoded = ConfigLabDecoder.Decode(rawOrDecodedText);
        return decoded.Success ? Apply(decoded, current, profileName) : new MobileConfigApplyResult(current, profileName, []);
    }

    public static MobileConfigApplyResult ApplyFromProfile(SavedProfileRecord profile, UserSettings current)
    {
        var res = ApplyFromText(profile.DecodedJson, current, profile.Name);
        if (res.AppliedChanges.Count == 0 && !string.IsNullOrWhiteSpace(profile.OriginalText))
            res = ApplyFromText(profile.OriginalText, current, profile.Name);
        return res;
    }

    private static string NormalizeHexColor(string? raw, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        string clean = raw.Trim();
        if (!clean.StartsWith('#')) clean = "#" + clean;
        return clean.Length is 4 or 7 ? clean.ToUpperInvariant() : fallback;
    }

    private static bool TryGetString(Dictionary<string, string> map, out string val, params string[] keys)
    {
        foreach (string k in keys)
        {
            if (map.TryGetValue(k, out string? raw) && !string.IsNullOrWhiteSpace(raw) &&
                !raw.Equals("nil", StringComparison.OrdinalIgnoreCase) &&
                !raw.Equals("null", StringComparison.OrdinalIgnoreCase))
            {
                val = raw;
                return true;
            }
        }
        val = string.Empty;
        return false;
    }

    private static bool TryGetBool(Dictionary<string, string> map, out bool val, params string[] keys)
    {
        if (TryGetString(map, out string raw, keys))
        {
            if (bool.TryParse(raw, out val)) return true;
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
            {
                val = Math.Abs(d) > 0.0001;
                return true;
            }
        }
        val = false;
        return false;
    }

    private static bool TryGetDouble(Dictionary<string, string> map, out double val, params string[] keys)
    {
        if (TryGetString(map, out string raw, keys) &&
            double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out val))
        {
            return true;
        }
        val = 0;
        return false;
    }
}

