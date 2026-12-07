using System.Globalization;
using ORBAIM.Configuration.Decoding;
using ORBAIM.Configuration.Detection;
using ORBAIM.Configuration.Parsing;
using ORBAIM.Core;

namespace ORBAIM.Configuration;

public sealed record ConfigApplyResult(
    UserSettings UpdatedSettings,
    string ProfileName,
    IReadOnlyList<string> AppliedChanges);

public static class ConfigProfileApplier
{
    public static ConfigApplyResult Apply(
        IReadOnlyList<ParsedConfigEntry> entries,
        UserSettings current,
        string profileName = "")
    {
        if (entries.Count == 0)
            return new ConfigApplyResult(current, profileName, []);

        var map = new Dictionary<string, ParsedConfigEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            if (!string.IsNullOrWhiteSpace(entry.Key))
                map[entry.Key.Trim()] = entry;
        }

        var changes = new List<string>();
        double sens = current.Sensitivity;
        double sensX = current.SensitivityX;
        double sensY = current.SensitivityY;
        bool invertX = current.InvertX;
        bool invertY = current.InvertY;
        float fov = current.Fov;
        float masterVol = current.MasterVolume;

        var ads = current.Ads;
        var mv = current.Movement;
        var ch = current.Crosshair;

        // Camera & Aim
        if (TryGetDouble(map, out double camSens, "Camera Sensitivity", "Sensitivity", "MouseSensitivity", "Sens") && camSens > 0)
        {
            sens = Math.Round(Math.Clamp(camSens, 0.05, 5.0), 3);
            changes.Add($"Sensitivity -> {sens:F2}");
        }
        if (TryGetDouble(map, out double camSensX, "Camera Sensitivity X", "Sensitivity X", "SensX") && camSensX > 0)
        {
            sensX = Math.Round(Math.Clamp(camSensX, 0.1, 5.0), 3);
            changes.Add($"Sens X -> {sensX:F2}x");
        }
        if (TryGetDouble(map, out double camSensY, "Camera Sensitivity Y", "Sensitivity Y", "SensY") && camSensY > 0)
        {
            sensY = Math.Round(Math.Clamp(camSensY, 0.1, 5.0), 3);
            changes.Add($"Sens Y -> {sensY:F2}x");
        }
        if (TryGetBool(map, out bool invX, "Camera Inverted X", "Invert X", "InvertX"))
        {
            invertX = invX;
            changes.Add($"Invert X -> {(invX ? "On" : "Off")}");
        }
        if (TryGetBool(map, out bool invY, "Camera Inverted Y", "Invert Y", "InvertY"))
        {
            invertY = invY;
            changes.Add($"Invert Y -> {(invY ? "On" : "Off")}");
        }
        if (TryGetDouble(map, out double camFov, "Camera FOV", "FOV", "FieldOfView", "Field Of View"))
        {
            fov = MathF.Round(Math.Clamp((float)camFov, 70f, 120f));
            changes.Add($"FOV -> {fov:F0}°");
        }

        // ADS
        if (TryGetDouble(map, out double adsSens, "Camera Sensitivity ADS", "ADS Sensitivity Multiplier", "AdsSensitivity") && adsSens > 0)
        {
            ads = ads with { SensitivityMultiplier = MathF.Round(Math.Clamp((float)adsSens, 0.20f, 1.50f), 2) };
            changes.Add($"ADS Sens -> {ads.SensitivityMultiplier:F2}x");
        }
        if (TryGetDouble(map, out double zoomEff, "Camera Zoom Effects", "ADS FOV Multiplier", "AdsFovMultiplier"))
        {
            float fovMult = map.ContainsKey("Camera Zoom Effects")
                ? MathF.Round(Math.Clamp(1.0f - (float)zoomEff * 0.45f, 0.45f, 0.98f), 2)
                : MathF.Round(Math.Clamp((float)zoomEff, 0.45f, 1.00f), 2);
            ads = ads with { FovMultiplier = fovMult };
            changes.Add($"ADS FOV -> {ads.FovMultiplier:F2}x");
        }
        if (TryGetBool(map, out bool toggleAim, "Toggle Aim", "ADS Toggle", "ToggleAds"))
        {
            ads = ads with { Mode = toggleAim ? AdsActivationMode.Toggle : AdsActivationMode.Hold };
            changes.Add($"ADS Mode -> {ads.Mode}");
        }
        if (TryGetString(map, out string? aimBind, "Hotkey MouseKeyboardAim1", "ADS Key", "Aim Key"))
        {
            var btn = ParseAdsActivationButton(aimBind, ads.ActivationButton);
            ads = ads with { ActivationButton = btn };
            changes.Add($"ADS Bind -> {aimBind}");
        }

        // Movement & Slide (Critical for Tactical Slide & Combat)
        if (TryGetString(map, out string? fwd, "Hotkey MouseKeyboardWalkForward1", "Move Forward", "ForwardKey"))
        {
            mv = mv with { MoveForwardKey = NormalizeKeyLabel(fwd) };
            changes.Add($"Forward -> {mv.MoveForwardKey}");
        }
        if (TryGetString(map, out string? back, "Hotkey MouseKeyboardWalkBackward1", "Move Backward", "BackwardKey"))
        {
            mv = mv with { MoveBackwardKey = NormalizeKeyLabel(back) };
            changes.Add($"Backward -> {mv.MoveBackwardKey}");
        }
        if (TryGetString(map, out string? left, "Hotkey MouseKeyboardWalkLeftward1", "Move Left", "LeftKey"))
        {
            mv = mv with { MoveLeftKey = NormalizeKeyLabel(left) };
            changes.Add($"Left -> {mv.MoveLeftKey}");
        }
        if (TryGetString(map, out string? right, "Hotkey MouseKeyboardWalkRightward1", "Move Right", "RightKey"))
        {
            mv = mv with { MoveRightKey = NormalizeKeyLabel(right) };
            changes.Add($"Right -> {mv.MoveRightKey}");
        }
        if (TryGetString(map, out string? jump, "Hotkey MouseKeyboardJump1", "Jump", "JumpKey"))
        {
            mv = mv with { JumpKey = NormalizeKeyLabel(jump) };
            changes.Add($"Jump -> {mv.JumpKey}");
        }

        // Resolve primary & alternate slide keys (supporting Slide1/Slide2 and Crouch1/Crouch2)
        TryGetString(map, out string? slide1, "Hotkey MouseKeyboardSlide1", "Slide", "SlideKey");
        TryGetString(map, out string? slide2, "Hotkey MouseKeyboardSlide2", "Alternate Slide", "AlternateSlideKey");
        TryGetString(map, out string? crouch1, "Hotkey MouseKeyboardCrouch1", "Crouch");
        TryGetString(map, out string? crouch2, "Hotkey MouseKeyboardCrouch2");

        string? chosenPrimarySlide = slide1 ?? crouch1;
        if (!string.IsNullOrWhiteSpace(chosenPrimarySlide))
        {
            mv = mv with { SlideKey = NormalizeKeyLabel(chosenPrimarySlide) };
            changes.Add($"Slide -> {mv.SlideKey}");
        }

        string? chosenAltSlide = slide2;
        if (string.IsNullOrWhiteSpace(chosenAltSlide) && !string.IsNullOrWhiteSpace(crouch2) &&
            !string.Equals(NormalizeKeyLabel(crouch2), mv.SlideKey, StringComparison.OrdinalIgnoreCase))
        {
            chosenAltSlide = crouch2;
        }
        else if (string.IsNullOrWhiteSpace(chosenAltSlide) && !string.IsNullOrWhiteSpace(crouch1) &&
                 !string.Equals(NormalizeKeyLabel(crouch1), mv.SlideKey, StringComparison.OrdinalIgnoreCase))
        {
            chosenAltSlide = crouch1;
        }
        if (!string.IsNullOrWhiteSpace(chosenAltSlide))
        {
            mv = mv with { AlternateSlideKey = NormalizeKeyLabel(chosenAltSlide) };
            changes.Add($"Alt Slide -> {mv.AlternateSlideKey}");
        }

        if (TryGetBool(map, out bool easySlide, "Easy Slide", "EasySlide"))
        {
            mv = mv with { EasySlide = easySlide };
            changes.Add($"Easy Slide -> {(easySlide ? "On" : "Off")}");
        }
        if (TryGetBool(map, out bool toggleCrouch, "Toggle Crouch", "Toggle Slide", "ToggleSlide"))
        {
            mv = mv with { ToggleSlide = toggleCrouch };
            changes.Add($"Toggle Slide -> {(toggleCrouch ? "On" : "Off")}");
        }
        if (TryGetBool(map, out bool autoSprint, "Auto Sprint", "AutoSprint"))
        {
            mv = mv with { AutoSprint = autoSprint };
            changes.Add($"Auto Sprint -> {(autoSprint ? "On" : "Off")}");
        }
        if (TryGetDouble(map, out double moveSpd, "Move Speed", "Walk Speed", "MoveSpeed"))
        {
            mv = mv with { MoveSpeed = MathF.Round(Math.Clamp((float)moveSpd, 4.5f, 12.0f), 1) };
            changes.Add($"Walk Speed -> {mv.MoveSpeed:F1}");
        }
        if (TryGetDouble(map, out double slideSpd, "Slide Boost Speed", "Slide Speed", "SlideBoostSpeed"))
        {
            mv = mv with { SlideBoostSpeed = MathF.Round(Math.Clamp((float)slideSpd, 8.5f, 22.0f), 1) };
            changes.Add($"Slide Speed -> {mv.SlideBoostSpeed:F1}");
        }

        // Crosshair
        bool chChanged = false;
        if (TryGetBool(map, out bool chDisabled, "Crosshair Disabled"))
        {
            ch = ch with { Enabled = !chDisabled };
            chChanged = true;
        }
        if (TryGetDouble(map, out double chScale, "Crosshair Scale"))
        {
            ch = ch with { Scale = MathF.Round(Math.Clamp((float)chScale, 0.25f, 3.0f), 2) };
            chChanged = true;
        }
        if (TryGetBool(map, out bool chStatic, "Crosshair Static"))
        {
            ch = ch with { DynamicMode = !chStatic };
            chChanged = true;
        }
        if (TryGetBool(map, out bool chDotEn, "Crosshair Dot Enabled"))
        {
            ch = ch with { DotEnabled = chDotEn };
            chChanged = true;
        }
        if (TryGetString(map, out string? chDotCol, "Crosshair Dot Color"))
        {
            ch = ch with { DotColor = NormalizeHexColor(chDotCol, ch.DotColor) };
            chChanged = true;
        }
        if (TryGetDouble(map, out double chDotThick, "Crosshair Dot Thickness"))
        {
            ch = ch with { DotSize = MathF.Round(Math.Clamp((float)chDotThick, 1f, 16f), 1) };
            chChanged = true;
        }
        if (TryGetBool(map, out bool chBarsEn, "Crosshair Bars Enabled"))
        {
            ch = ch with { BarsEnabled = chBarsEn };
            chChanged = true;
        }
        if (TryGetString(map, out string? chBarCol, "Crosshair Bars Color"))
        {
            ch = ch with { BarColor = NormalizeHexColor(chBarCol, ch.BarColor) };
            chChanged = true;
        }
        if (TryGetDouble(map, out double chBarLen, "Crosshair Bars Length"))
        {
            ch = ch with { BarLength = MathF.Round(Math.Clamp((float)chBarLen, 1f, 32f), 1) };
            chChanged = true;
        }
        if (TryGetDouble(map, out double chBarThick, "Crosshair Bars Thickness"))
        {
            ch = ch with { BarThickness = MathF.Round(Math.Clamp((float)chBarThick, 1f, 12f), 1) };
            chChanged = true;
        }
        if (TryGetDouble(map, out double chBarGap, "Crosshair Bars Spacing"))
        {
            ch = ch with { BarGap = MathF.Round(Math.Clamp((float)chBarGap, 0f, 32f), 1) };
            chChanged = true;
        }
        if (TryGetDouble(map, out double chBarTransp, "Crosshair Bars Transparency"))
        {
            ch = ch with { Opacity = MathF.Round(Math.Clamp(1.0f - (float)chBarTransp, 0.05f, 1.0f), 2) };
            chChanged = true;
        }
        bool hasTopOrBot = TryGetBool(map, out bool chTop, "Crosshair Bars Top Enabled") |
                           TryGetBool(map, out bool chBot, "Crosshair Bars Bottom Enabled");
        if (hasTopOrBot)
        {
            ch = ch with { VerticalLinesEnabled = chTop || chBot };
            chChanged = true;
        }
        bool hasLeftOrRight = TryGetBool(map, out bool chLeft, "Crosshair Bars Left Enabled") |
                              TryGetBool(map, out bool chRight, "Crosshair Bars Right Enabled");
        if (hasLeftOrRight)
        {
            ch = ch with { HorizontalLinesEnabled = chLeft || chRight };
            chChanged = true;
        }
        if (TryGetBool(map, out bool chCircEn, "Crosshair Circle Enabled"))
        {
            ch = ch with { CircleEnabled = chCircEn };
            chChanged = true;
        }
        if (TryGetDouble(map, out double chCircSize, "Crosshair Circle Size"))
        {
            ch = ch with { CircleSize = MathF.Round(Math.Clamp((float)chCircSize, 4f, 64f), 1) };
            chChanged = true;
        }
        if (TryGetDouble(map, out double chCircThick, "Crosshair Circle Thickness"))
        {
            ch = ch with { CircleThickness = MathF.Round(Math.Clamp((float)chCircThick, 1f, 10f), 1) };
            chChanged = true;
        }
        if (TryGetBool(map, out bool chOutEn, "Crosshair Outline Enabled"))
        {
            ch = ch with { OutlineEnabled = chOutEn };
            chChanged = true;
        }
        if (TryGetDouble(map, out double chOutThick, "Crosshair Outline Thickness"))
        {
            ch = ch with { OutlineThickness = MathF.Round(Math.Clamp((float)chOutThick * 0.5f, 0.5f, 4f), 2) };
            chChanged = true;
        }
        if (TryGetDouble(map, out double chOutTransp, "Crosshair Outline Transparency"))
        {
            ch = ch with { OutlineOpacity = MathF.Round(Math.Clamp(1.0f - (float)chOutTransp, 0.05f, 1.0f), 2) };
            chChanged = true;
        }
        if (TryGetBool(map, out bool chHmEn, "Crosshair Hitmarker Enabled"))
        {
            ch = ch with { HitmarkerEnabled = chHmEn };
            chChanged = true;
        }
        if (chChanged)
            changes.Add("Crosshair Updated");

        // Audio
        if (TryGetDouble(map, out double vol, "Master Volume", "MasterVolume", "Volume"))
        {
            masterVol = MathF.Round(Math.Clamp((float)vol, 0f, 1f), 2);
            changes.Add($"Master Volume -> {masterVol * 100f:F0}%");
        }

        string resolvedName = string.IsNullOrWhiteSpace(profileName) ? "Custom Config" : profileName.Trim();
        var updated = current with
        {
            Sensitivity = sens,
            SensitivityX = sensX,
            SensitivityY = sensY,
            InvertX = invertX,
            InvertY = invertY,
            Fov = fov,
            MasterVolume = masterVol,
            ActiveConfigProfileName = resolvedName,
            Ads = ads,
            Movement = mv,
            Crosshair = ch
        };

        return new ConfigApplyResult(updated, resolvedName, changes);
    }

    public static ConfigApplyResult ApplyFromText(string rawOrDecodedText, UserSettings current, string profileName = "")
    {
        if (string.IsNullOrWhiteSpace(rawOrDecodedText))
            return new ConfigApplyResult(current, profileName, []);

        var parse = ConfigStructureParser.Parse(rawOrDecodedText);
        if (!parse.Success || parse.Entries.Count == 0)
        {
            var detection = ConfigFormatDetector.Analyze(rawOrDecodedText);
            var decoded = new DecoderPipeline().Decode(rawOrDecodedText, detection);
            if (!decoded.Success)
                return new ConfigApplyResult(current, profileName, []);
            parse = ConfigStructureParser.Parse(decoded.DecodedText);
        }

        return parse.Success
            ? Apply(parse.Entries, current, profileName)
            : new ConfigApplyResult(current, profileName, []);
    }

    public static ConfigApplyResult ApplyFromProfile(SavedProfileRecord profile, UserSettings current)
    {
        var res = ApplyFromText(profile.DecodedJson, current, profile.Name);
        if (res.AppliedChanges.Count == 0 && !string.IsNullOrWhiteSpace(profile.OriginalText))
            res = ApplyFromText(profile.OriginalText, current, profile.Name);
        return res;
    }

    private static AdsActivationButton ParseAdsActivationButton(string raw, AdsActivationButton fallback)
    {
        string clean = raw.Trim().Replace(" ", string.Empty).Replace("_", string.Empty).ToLowerInvariant();
        return clean switch
        {
            "mousebutton2" or "rmb" or "mouse2" or "rightmousebutton" => AdsActivationButton.RightMouseButton,
            "mousebutton4" or "mouse4" or "xbutton1" or "mousesidebutton1" => AdsActivationButton.MouseSideButton1,
            "mousebutton5" or "mouse5" or "xbutton2" or "mousesidebutton2" => AdsActivationButton.MouseSideButton2,
            "leftshift" or "lshift" or "shift" => AdsActivationButton.LeftShift,
            _ => fallback
        };
    }

    private static string NormalizeKeyLabel(string raw)
    {
        string trimmed = raw.Trim();
        return trimmed switch
        {
            "One" => "D1",
            "Two" => "D2",
            "Three" => "D3",
            "Four" => "D4",
            "Five" => "D5",
            "Six" => "D6",
            "Seven" => "D7",
            "Eight" => "D8",
            "Nine" => "D9",
            "Zero" => "D0",
            "LShift" => "LeftShift",
            "LCtrl" or "Ctrl" => "LeftControl",
            _ => trimmed
        };
    }

    private static string NormalizeHexColor(string? raw, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        string clean = raw.Trim();
        if (!clean.StartsWith('#')) clean = "#" + clean;
        return clean.Length is 4 or 7 ? clean.ToUpperInvariant() : fallback;
    }

    private static bool TryGetEntry(
        Dictionary<string, ParsedConfigEntry> map,
        out ParsedConfigEntry entry,
        params string[] keys)
    {
        foreach (string k in keys)
        {
            if (map.TryGetValue(k, out var found) && !found.IsNullLike)
            {
                entry = found;
                return true;
            }
        }
        entry = null!;
        return false;
    }

    private static bool TryGetBool(Dictionary<string, ParsedConfigEntry> map, out bool val, params string[] keys)
    {
        if (TryGetEntry(map, out var e, keys))
        {
            if (e.RawValue is bool b)
            {
                val = b;
                return true;
            }
            if (bool.TryParse(e.DisplayValue, out bool parsed))
            {
                val = parsed;
                return true;
            }
            if (double.TryParse(e.DisplayValue, NumberStyles.Float, CultureInfo.InvariantCulture, out double num))
            {
                val = Math.Abs(num) > 0.0001;
                return true;
            }
        }
        val = false;
        return false;
    }

    private static bool TryGetDouble(Dictionary<string, ParsedConfigEntry> map, out double val, params string[] keys)
    {
        if (TryGetEntry(map, out var e, keys))
        {
            if (e.RawValue is double d)
            {
                val = d;
                return true;
            }
            if (e.RawValue is float f)
            {
                val = f;
                return true;
            }
            if (e.RawValue is int i)
            {
                val = i;
                return true;
            }
            if (double.TryParse(e.DisplayValue, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
            {
                val = parsed;
                return true;
            }
        }
        val = 0;
        return false;
    }

    private static bool TryGetString(Dictionary<string, ParsedConfigEntry> map, out string val, params string[] keys)
    {
        if (TryGetEntry(map, out var e, keys) && !string.IsNullOrWhiteSpace(e.DisplayValue))
        {
            val = e.DisplayValue.Trim();
            if (!val.Equals("nil", StringComparison.OrdinalIgnoreCase) &&
                !val.Equals("null", StringComparison.OrdinalIgnoreCase) &&
                !val.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        val = string.Empty;
        return false;
    }
}
