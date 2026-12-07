using OpenTK.Windowing.GraphicsLibraryFramework;

namespace ORBAIM.Input;

public static class InputBindResolver
{
    private static readonly Dictionary<string, Keys> KeyAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ctrl"] = Keys.LeftControl,
        ["lctrl"] = Keys.LeftControl,
        ["lcontrol"] = Keys.LeftControl,
        ["leftctrl"] = Keys.LeftControl,
        ["control"] = Keys.LeftControl,
        ["rctrl"] = Keys.RightControl,
        ["rcontrol"] = Keys.RightControl,
        ["rightctrl"] = Keys.RightControl,
        ["shift"] = Keys.LeftShift,
        ["lshift"] = Keys.LeftShift,
        ["rshift"] = Keys.RightShift,
        ["alt"] = Keys.LeftAlt,
        ["lalt"] = Keys.LeftAlt,
        ["ralt"] = Keys.RightAlt,
        ["spacebar"] = Keys.Space,
        ["return"] = Keys.Enter,
        ["kp_enter"] = Keys.KeyPadEnter,
        ["esc"] = Keys.Escape,
        ["back"] = Keys.Backspace,
        ["del"] = Keys.Delete,
        ["ins"] = Keys.Insert,
        ["pgup"] = Keys.PageUp,
        ["pgdn"] = Keys.PageDown,
        ["uparrow"] = Keys.Up,
        ["downarrow"] = Keys.Down,
        ["leftarrow"] = Keys.Left,
        ["rightarrow"] = Keys.Right,
        ["zero"] = Keys.D0,
        ["one"] = Keys.D1,
        ["two"] = Keys.D2,
        ["three"] = Keys.D3,
        ["four"] = Keys.D4,
        ["five"] = Keys.D5,
        ["six"] = Keys.D6,
        ["seven"] = Keys.D7,
        ["eight"] = Keys.D8,
        ["nine"] = Keys.D9,
        ["0"] = Keys.D0,
        ["1"] = Keys.D1,
        ["2"] = Keys.D2,
        ["3"] = Keys.D3,
        ["4"] = Keys.D4,
        ["5"] = Keys.D5,
        ["6"] = Keys.D6,
        ["7"] = Keys.D7,
        ["8"] = Keys.D8,
        ["9"] = Keys.D9,
        ["tilde"] = Keys.GraveAccent,
        ["backquote"] = Keys.GraveAccent,
        ["dash"] = Keys.Minus,
        ["equals"] = Keys.Equal,
        ["plus"] = Keys.Equal,
        ["capslock"] = Keys.CapsLock
    };

    private static readonly Dictionary<string, MouseButton> MouseAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["mousebutton1"] = MouseButton.Left,
        ["lmb"] = MouseButton.Left,
        ["mouse1"] = MouseButton.Left,
        ["leftmousebutton"] = MouseButton.Left,
        ["mousebutton2"] = MouseButton.Right,
        ["rmb"] = MouseButton.Right,
        ["mouse2"] = MouseButton.Right,
        ["rightmousebutton"] = MouseButton.Right,
        ["mousebutton3"] = MouseButton.Middle,
        ["mmb"] = MouseButton.Middle,
        ["mouse3"] = MouseButton.Middle,
        ["middlemousebutton"] = MouseButton.Middle,
        ["mousebutton4"] = MouseButton.Button4,
        ["mouse4"] = MouseButton.Button4,
        ["xbutton1"] = MouseButton.Button4,
        ["mousesidebutton1"] = MouseButton.Button4,
        ["mousebutton5"] = MouseButton.Button5,
        ["mouse5"] = MouseButton.Button5,
        ["xbutton2"] = MouseButton.Button5,
        ["mousesidebutton2"] = MouseButton.Button5
    };

    public static bool TryResolveMouseButton(string? rawBind, out MouseButton button)
    {
        if (!string.IsNullOrWhiteSpace(rawBind))
        {
            string clean = rawBind.Trim().Replace(" ", string.Empty).Replace("_", string.Empty);
            if (MouseAliases.TryGetValue(clean, out button))
                return true;
        }
        button = default;
        return false;
    }

    public static Keys ResolveKey(string? rawBind, Keys fallback)
    {
        if (string.IsNullOrWhiteSpace(rawBind))
            return fallback;

        string trimmed = rawBind.Trim();
        if (trimmed.Equals("nil", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("none", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("unbound", StringComparison.OrdinalIgnoreCase))
        {
            return Keys.Unknown;
        }

        if (KeyAliases.TryGetValue(trimmed, out var alias))
            return alias;

        string compact = trimmed.Replace(" ", string.Empty).Replace("_", string.Empty);
        if (KeyAliases.TryGetValue(compact, out alias))
            return alias;

        if (Enum.TryParse<Keys>(compact, ignoreCase: true, out var parsed) && parsed != Keys.Unknown)
            return parsed;

        return fallback;
    }

    public static bool IsBoundToKey(string? rawBind, Keys key)
    {
        if (key == Keys.Unknown || string.IsNullOrWhiteSpace(rawBind) || TryResolveMouseButton(rawBind, out _))
            return false;

        return ResolveKey(rawBind, Keys.Unknown) == key;
    }

    public static bool IsBindDown(
        string? rawBind,
        KeyboardState kb,
        MouseState ms,
        RawInputManager.DetailedMouseState rawMouse,
        bool rawRegistered,
        Keys fallbackKey = Keys.Unknown)
    {
        if (TryResolveMouseButton(rawBind, out var mouseBtn))
            return IsMouseBindDown(mouseBtn, ms, rawMouse);

        var key = ResolveKey(rawBind, fallbackKey);
        return key != Keys.Unknown && kb.IsKeyDown(key);
    }

    public static bool IsBindPressed(
        string? rawBind,
        KeyboardState kb,
        MouseState ms,
        RawInputManager.DetailedMouseState rawMouse,
        bool rawRegistered,
        Keys fallbackKey = Keys.Unknown)
    {
        if (TryResolveMouseButton(rawBind, out var mouseBtn))
            return IsMouseBindPressed(mouseBtn, ms, rawMouse, rawRegistered);

        var key = ResolveKey(rawBind, fallbackKey);
        return key != Keys.Unknown && kb.IsKeyPressed(key);
    }

    public static string FormatBindDisplay(string? rawBind)
    {
        if (string.IsNullOrWhiteSpace(rawBind))
            return "Unbound";

        string clean = rawBind.Trim();
        if (clean.Equals("nil", StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("none", StringComparison.OrdinalIgnoreCase))
            return "Unbound";

        if (TryResolveMouseButton(clean, out var mb))
        {
            return mb switch
            {
                MouseButton.Left => "LMB",
                MouseButton.Right => "RMB",
                MouseButton.Middle => "MMB",
                MouseButton.Button4 => "Mouse4",
                MouseButton.Button5 => "Mouse5",
                _ => clean
            };
        }

        return ResolveKey(clean, Keys.Unknown) switch
        {
            Keys.LeftControl => "LCtrl",
            Keys.RightControl => "RCtrl",
            Keys.LeftShift => "LShift",
            Keys.RightShift => "RShift",
            Keys.LeftAlt => "LAlt",
            Keys.RightAlt => "RAlt",
            Keys.Space => "Space",
            Keys.Unknown => clean,
            var k => k.ToString()
        };
    }

    private static bool IsMouseBindDown(MouseButton btn, MouseState ms, RawInputManager.DetailedMouseState raw) => btn switch
    {
        MouseButton.Left => raw.LeftDown || ms.IsButtonDown(MouseButton.Left),
        MouseButton.Right => raw.RightDown || ms.IsButtonDown(MouseButton.Right),
        MouseButton.Button4 => raw.XButton1Down || ms.IsButtonDown(MouseButton.Button4),
        MouseButton.Button5 => raw.XButton2Down || ms.IsButtonDown(MouseButton.Button5),
        _ => ms.IsButtonDown(btn)
    };

    private static bool IsMouseBindPressed(MouseButton btn, MouseState ms, RawInputManager.DetailedMouseState raw, bool rawRegistered) => btn switch
    {
        MouseButton.Left => raw.LeftJustPressed || (!rawRegistered && ms.IsButtonPressed(MouseButton.Left)),
        MouseButton.Right => raw.RightJustPressed || (!rawRegistered && ms.IsButtonPressed(MouseButton.Right)),
        MouseButton.Button4 => raw.XButton1JustPressed || (!rawRegistered && ms.IsButtonPressed(MouseButton.Button4)),
        MouseButton.Button5 => raw.XButton2JustPressed || (!rawRegistered && ms.IsButtonPressed(MouseButton.Button5)),
        _ => ms.IsButtonPressed(btn)
    };
}
