using System.Globalization;
using System.Text.Json.Serialization;

namespace XboxControllerStudio.Core;

public enum ActionActivationKind
{
    None = 0,
    HoldCapable = 1,
    EdgeOneShot = 2
}

public sealed record ActionDefinition(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("activation")] string Activation);

public sealed record StickModeDefinition(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("label")] string Label);

public sealed record ParsedShortcut(
    ushort[] Modifiers,
    ushort PrimaryKey,
    string CanonicalCode);

public static class ActionCatalog
{
    public const ushort VkShift = 0x10;
    public const ushort VkControl = 0x11;
    public const ushort VkMenu = 0x12; // Alt
    public const ushort VkEscape = 0x1B;
    public const ushort VkLWin = 0x5B;
    public const ushort VkRWin = 0x5C;

    public static readonly HashSet<ushort> ExtendedVks = new()
    {
        0x21, // VK_PRIOR (Page Up)
        0x22, // VK_NEXT (Page Down)
        0x23, // VK_END
        0x24, // VK_HOME
        0x25, // VK_LEFT
        0x26, // VK_UP
        0x27, // VK_RIGHT
        0x28, // VK_DOWN
        0x2C, // VK_SNAPSHOT (Print Screen)
        0x2D, // VK_INSERT
        0x2E, // VK_DELETE
        0x5B, // VK_LWIN
        0x5C, // VK_RWIN
        0x5D, // VK_APPS
        0x6F, // VK_DIVIDE
        0xA3, // VK_RCONTROL
        0xA5, // VK_RMENU
        0xA6, // VK_BROWSER_BACK
        0xA7, // VK_BROWSER_FORWARD
        0xAD, // VK_VOLUME_MUTE
        0xAE, // VK_VOLUME_DOWN
        0xAF, // VK_VOLUME_UP
        0xB0, // VK_MEDIA_NEXT_TRACK
        0xB1, // VK_MEDIA_PREV_TRACK
        0xB2, // VK_MEDIA_STOP
        0xB3  // VK_MEDIA_PLAY_PAUSE
    };

    private static readonly Dictionary<string, ushort> VkMap = BuildVkMap();
    private static readonly Dictionary<ushort, string> ReverseVkMap = BuildReverseVkMap();
    private static readonly HashSet<string> HoldMouseActions = new(StringComparer.Ordinal)
    {
        "left_click",
        "right_click",
        "middle_click",
        "ctrl_left_drag",
        "shift_left_drag",
        "wheel_up",
        "wheel_down",
        "wheel_left",
        "wheel_right"
    };

    private static readonly HashSet<string> OneShotActions = new(StringComparer.Ordinal)
    {
        "left_double_click",
        "toggle_pause",
        "profile_next",
        "profile_prev"
    };

    public static readonly IReadOnlyList<StickModeDefinition> StickModes = new StickModeDefinition[]
    {
        new("mouse", "Mouse Cursor"),
        new("arrows", "Arrow Keys (Pan Map / Street View)"),
        new("wasd", "WASD Keys"),
        new("scroll", "Scroll Wheel (Zoom In / Out)"),
        new("none", "Disabled")
    };

    public static readonly HashSet<string> ValidStickModes = new(
        StickModes.Select(m => m.Code),
        StringComparer.Ordinal);

    public static readonly IReadOnlyList<ActionDefinition> Actions = new ActionDefinition[]
    {
        new("none", "Disabled (None)", "General", "none"),

        // Mouse
        new("left_click", "Left Mouse Click / Hold to Drag", "Mouse", "hold"),
        new("left_double_click", "Double Left Click", "Mouse", "oneshot"),
        new("right_click", "Right Mouse Click", "Mouse", "hold"),
        new("middle_click", "Middle Click (Earth 3D Orbit & Tilt)", "Mouse", "hold"),
        new("ctrl_left_drag", "Ctrl + Left Drag (Maps 3D Rotate & Tilt)", "Mouse", "hold"),
        new("shift_left_drag", "Shift + Left Drag", "Mouse", "hold"),
        new("wheel_up", "Scroll Up (Zoom In)", "Mouse", "hold"),
        new("wheel_down", "Scroll Down (Zoom Out)", "Mouse", "hold"),
        new("wheel_left", "Horizontal Scroll Left", "Mouse", "hold"),
        new("wheel_right", "Horizontal Scroll Right", "Mouse", "hold"),

        // Studio / System
        new("toggle_pause", "Pause / Resume Controller", "Studio", "oneshot"),
        new("profile_next", "Cycle to Next Profile", "Studio", "oneshot"),
        new("profile_prev", "Cycle to Previous Profile", "Studio", "oneshot"),

        // Keys (prototype + extended Windows table)
        new("key:VK_UP", "Key: Up Arrow (Forward / Pan Up)", "Keys", "hold"),
        new("key:VK_DOWN", "Key: Down Arrow (Back / Pan Down)", "Keys", "hold"),
        new("key:VK_LEFT", "Key: Left Arrow (Turn / Pan Left)", "Keys", "hold"),
        new("key:VK_RIGHT", "Key: Right Arrow (Turn / Pan Right)", "Keys", "hold"),
        new("key:VK_ESCAPE", "Key: Escape (Exit Street View)", "Keys", "hold"),
        new("key:VK_F11", "Key: F11 (Toggle Fullscreen)", "Keys", "hold"),
        new("key:VK_SPACE", "Key: Space", "Keys", "hold"),
        new("key:VK_RETURN", "Key: Enter", "Keys", "hold"),
        new("key:VK_TAB", "Key: Tab", "Keys", "hold"),
        new("key:VK_BACK", "Key: Backspace", "Keys", "hold"),
        new("key:VK_LWIN", "Key: Windows Key", "Keys", "hold"),
        new("key:VK_N", "Key: N (Reset North in Earth)", "Keys", "hold"),
        new("key:VK_R", "Key: R (Reset View in Earth)", "Keys", "hold"),
        new("key:VK_W", "Key: W", "Keys", "hold"),
        new("key:VK_A", "Key: A", "Keys", "hold"),
        new("key:VK_S", "Key: S", "Keys", "hold"),
        new("key:VK_D", "Key: D", "Keys", "hold"),
        new("key:VK_HOME", "Key: Home", "Keys", "hold"),
        new("key:VK_END", "Key: End", "Keys", "hold"),
        new("key:VK_PRIOR", "Key: Page Up", "Keys", "hold"),
        new("key:VK_NEXT", "Key: Page Down", "Keys", "hold"),
        new("key:VK_DELETE", "Key: Delete", "Keys", "hold"),
        new("key:VK_INSERT", "Key: Insert", "Keys", "hold"),
        new("key:VK_SNAPSHOT", "Key: Print Screen", "Keys", "hold"),

        // Media & Browser Keys
        new("key:VK_BROWSER_BACK", "Browser Back Key", "Media", "hold"),
        new("key:VK_BROWSER_FORWARD", "Browser Forward Key", "Media", "hold"),
        new("key:VK_MEDIA_PLAY_PAUSE", "Media Play / Pause", "Media", "hold"),
        new("key:VK_MEDIA_NEXT_TRACK", "Media Next Track", "Media", "hold"),
        new("key:VK_MEDIA_PREV_TRACK", "Media Previous Track", "Media", "hold"),
        new("key:VK_MEDIA_STOP", "Media Stop", "Media", "hold"),
        new("key:VK_VOLUME_MUTE", "Volume Mute", "Media", "hold"),
        new("key:VK_VOLUME_UP", "Volume Up", "Media", "hold"),
        new("key:VK_VOLUME_DOWN", "Volume Down", "Media", "hold"),

        // Shortcuts / Windows Navigation
        new("shortcut:ALT+TAB", "Switch Window (Alt + Tab)", "Shortcuts", "oneshot"),
        new("shortcut:WIN+TAB", "Task View (Win + Tab)", "Shortcuts", "oneshot"),
        new("shortcut:ALT+LEFT", "Browser / Explorer Back (Alt + Left)", "Shortcuts", "oneshot"),
        new("shortcut:ALT+RIGHT", "Browser / Explorer Forward (Alt + Right)", "Shortcuts", "oneshot"),
        new("shortcut:CTRL+C", "Copy (Ctrl + C)", "Shortcuts", "oneshot"),
        new("shortcut:CTRL+V", "Paste (Ctrl + V)", "Shortcuts", "oneshot"),
        new("shortcut:CTRL+Z", "Undo (Ctrl + Z)", "Shortcuts", "oneshot"),
        new("shortcut:CTRL+W", "Close Tab (Ctrl + W)", "Shortcuts", "oneshot"),
        new("shortcut:CTRL+T", "New Tab (Ctrl + T)", "Shortcuts", "oneshot"),
        new("shortcut:CTRL+SHIFT+T", "Reopen Closed Tab (Ctrl + Shift + T)", "Shortcuts", "oneshot"),
        new("shortcut:CTRL+TAB", "Next Tab (Ctrl + Tab)", "Shortcuts", "oneshot"),
        new("shortcut:CTRL+SHIFT+TAB", "Previous Tab (Ctrl + Shift + Tab)", "Shortcuts", "oneshot"),
        new("shortcut:WIN+LEFT", "Snap Window Left (Win + Left)", "Shortcuts", "oneshot"),
        new("shortcut:WIN+RIGHT", "Snap Window Right (Win + Right)", "Shortcuts", "oneshot"),
        new("shortcut:WIN+UP", "Maximize Window (Win + Up)", "Shortcuts", "oneshot"),
        new("shortcut:WIN+DOWN", "Minimize Window (Win + Down)", "Shortcuts", "oneshot"),
        new("shortcut:WIN+D", "Show Desktop (Win + D)", "Shortcuts", "oneshot"),
        new("shortcut:ALT+F4", "Close Active Window (Alt + F4)", "Shortcuts", "oneshot")
    };

    private static Dictionary<string, ushort> BuildVkMap()
    {
        var map = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase)
        {
            { "VK_BACK", 0x08 }, { "BACKSPACE", 0x08 },
            { "VK_TAB", 0x09 }, { "TAB", 0x09 },
            { "VK_RETURN", 0x0D }, { "ENTER", 0x0D }, { "RETURN", 0x0D },
            { "VK_SHIFT", 0x10 }, { "SHIFT", 0x10 },
            { "VK_CONTROL", 0x11 }, { "CTRL", 0x11 }, { "CONTROL", 0x11 },
            { "VK_MENU", 0x12 }, { "ALT", 0x12 },
            { "VK_PAUSE", 0x13 },
            { "VK_CAPITAL", 0x14 }, { "CAPSLOCK", 0x14 },
            { "VK_ESCAPE", 0x1B }, { "ESC", 0x1B }, { "ESCAPE", 0x1B },
            { "VK_SPACE", 0x20 }, { "SPACE", 0x20 },
            { "VK_PRIOR", 0x21 }, { "PAGEUP", 0x21 }, { "PGUP", 0x21 },
            { "VK_NEXT", 0x22 }, { "PAGEDOWN", 0x22 }, { "PGDN", 0x22 },
            { "VK_END", 0x23 }, { "END", 0x23 },
            { "VK_HOME", 0x24 }, { "HOME", 0x24 },
            { "VK_LEFT", 0x25 }, { "LEFT", 0x25 },
            { "VK_UP", 0x26 }, { "UP", 0x26 },
            { "VK_RIGHT", 0x27 }, { "RIGHT", 0x27 },
            { "VK_DOWN", 0x28 }, { "DOWN", 0x28 },
            { "VK_SNAPSHOT", 0x2C }, { "PRINTSCREEN", 0x2C },
            { "VK_INSERT", 0x2D }, { "INSERT", 0x2D },
            { "VK_DELETE", 0x2E }, { "DELETE", 0x2E }, { "DEL", 0x2E },
            { "VK_LWIN", 0x5B }, { "WIN", 0x5B }, { "LWIN", 0x5B },
            { "VK_RWIN", 0x5C }, { "RWIN", 0x5C },
            { "VK_APPS", 0x5D }, { "APPS", 0x5D },
            { "VK_MULTIPLY", 0x6A },
            { "VK_ADD", 0x6B },
            { "VK_SUBTRACT", 0x6D },
            { "VK_DECIMAL", 0x6E },
            { "VK_DIVIDE", 0x6F },
            { "VK_LSHIFT", 0xA0 },
            { "VK_RSHIFT", 0xA1 },
            { "VK_LCONTROL", 0xA2 },
            { "VK_RCONTROL", 0xA3 },
            { "VK_LMENU", 0xA4 },
            { "VK_RMENU", 0xA5 },
            { "VK_BROWSER_BACK", 0xA6 },
            { "VK_BROWSER_FORWARD", 0xA7 },
            { "VK_VOLUME_MUTE", 0xAD },
            { "VK_VOLUME_DOWN", 0xAE },
            { "VK_VOLUME_UP", 0xAF },
            { "VK_MEDIA_NEXT_TRACK", 0xB0 },
            { "VK_MEDIA_PREV_TRACK", 0xB1 },
            { "VK_MEDIA_STOP", 0xB2 },
            { "VK_MEDIA_PLAY_PAUSE", 0xB3 },
            { "VK_OEM_1", 0xBA },
            { "VK_OEM_PLUS", 0xBB },
            { "VK_OEM_COMMA", 0xBC },
            { "VK_OEM_MINUS", 0xBD },
            { "VK_OEM_PERIOD", 0xBE },
            { "VK_OEM_2", 0xBF },
            { "VK_OEM_3", 0xC0 },
            { "VK_OEM_4", 0xDB },
            { "VK_OEM_5", 0xDC },
            { "VK_OEM_6", 0xDD },
            { "VK_OEM_7", 0xDE }
        };

        for (char c = 'A'; c <= 'Z'; c++)
        {
            map[$"VK_{c}"] = (ushort)c;
            map[c.ToString()] = (ushort)c;
        }

        for (char c = '0'; c <= '9'; c++)
        {
            map[$"VK_{c}"] = (ushort)c;
            map[c.ToString()] = (ushort)c;
        }

        for (int f = 1; f <= 24; f++)
        {
            ushort vk = (ushort)(0x6F + f);
            map[$"VK_F{f}"] = vk;
            map[$"F{f}"] = vk;
        }

        for (int n = 0; n <= 9; n++)
        {
            map[$"VK_NUMPAD{n}"] = (ushort)(0x60 + n);
        }

        return map;
    }

    private static Dictionary<ushort, string> BuildReverseVkMap()
    {
        var reverse = new Dictionary<ushort, string>();
        foreach (var kv in VkMap)
        {
            if (kv.Key.StartsWith("VK_", StringComparison.OrdinalIgnoreCase) && !reverse.ContainsKey(kv.Value))
            {
                reverse[kv.Value] = kv.Key.ToUpperInvariant();
            }
        }

        return reverse;
    }

    public static bool IsExtendedVk(ushort vk) => ExtendedVks.Contains(vk);

    public static bool IsModifierVk(ushort vk) => vk is
        0x10 or 0xA0 or 0xA1 or // Shift
        0x11 or 0xA2 or 0xA3 or // Ctrl
        0x12 or 0xA4 or 0xA5 or // Alt
        0x5B or 0x5C;           // Win

    public static ActionActivationKind Classify(string? actionCode)
    {
        if (string.IsNullOrWhiteSpace(actionCode) ||
            string.Equals(actionCode, "none", StringComparison.Ordinal))
        {
            return ActionActivationKind.None;
        }

        if (HoldMouseActions.Contains(actionCode))
        {
            return ActionActivationKind.HoldCapable;
        }

        if (OneShotActions.Contains(actionCode))
        {
            return ActionActivationKind.EdgeOneShot;
        }

        if (actionCode.StartsWith("key:", StringComparison.Ordinal))
        {
            return TryResolveVk(actionCode[4..], out _)
                ? ActionActivationKind.HoldCapable
                : ActionActivationKind.None;
        }

        if (actionCode.StartsWith("shortcut:", StringComparison.Ordinal))
        {
            return TryParseShortcut(actionCode, out _)
                ? ActionActivationKind.EdgeOneShot
                : ActionActivationKind.None;
        }

        return ActionActivationKind.None;
    }

    public static bool IsValidActionCode(string? actionCode)
    {
        if (string.Equals(actionCode, "none", StringComparison.Ordinal))
        {
            return true;
        }

        return Classify(actionCode) != ActionActivationKind.None;
    }

    public static bool TryResolveVk(string token, out ushort vk)
    {
        vk = 0;
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        string trimmed = token.Trim();
        if (VkMap.TryGetValue(trimmed, out vk))
        {
            return vk is >= 1 and <= 254;
        }

        if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            ushort.TryParse(trimmed[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort hexVk) &&
            hexVk is >= 1 and <= 254)
        {
            vk = hexVk;
            return true;
        }

        if (ushort.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort decVk) &&
            decVk is >= 1 and <= 254)
        {
            vk = decVk;
            return true;
        }

        return false;
    }

    public static string GetVkName(ushort vk)
    {
        if (ReverseVkMap.TryGetValue(vk, out string? name))
        {
            return name;
        }

        return vk.ToString(CultureInfo.InvariantCulture);
    }

    public static bool TryParseShortcut(string actionCode, out ParsedShortcut parsed)
    {
        parsed = default!;
        if (string.IsNullOrWhiteSpace(actionCode) ||
            !actionCode.StartsWith("shortcut:", StringComparison.Ordinal))
        {
            return false;
        }

        string body = actionCode["shortcut:".Length..].Trim();
        if (string.IsNullOrEmpty(body))
        {
            return false;
        }

        string[] parts = body.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length < 2)
        {
            return false;
        }

        bool hasCtrl = false;
        bool hasShift = false;
        bool hasAlt = false;
        bool hasWin = false;

        for (int i = 0; i < parts.Length - 1; i++)
        {
            string mod = parts[i].ToUpperInvariant();
            switch (mod)
            {
                case "CTRL":
                case "CONTROL":
                case "VK_CONTROL":
                case "VK_LCONTROL":
                case "VK_RCONTROL":
                    hasCtrl = true;
                    break;
                case "SHIFT":
                case "VK_SHIFT":
                case "VK_LSHIFT":
                case "VK_RSHIFT":
                    hasShift = true;
                    break;
                case "ALT":
                case "MENU":
                case "VK_MENU":
                case "VK_LMENU":
                case "VK_RMENU":
                    hasAlt = true;
                    break;
                case "WIN":
                case "LWIN":
                case "VK_LWIN":
                case "VK_RWIN":
                    hasWin = true;
                    break;
                default:
                    return false;
            }
        }

        if (!hasCtrl && !hasShift && !hasAlt && !hasWin)
        {
            return false;
        }

        if (!TryResolveVk(parts[^1], out ushort primaryVk) || IsModifierVk(primaryVk))
        {
            return false;
        }

        // Canonical modifier order: CTRL -> SHIFT -> ALT -> WIN
        var mods = new List<ushort>(4);
        var modNames = new List<string>(4);
        if (hasCtrl) { mods.Add(VkControl); modNames.Add("CTRL"); }
        if (hasShift) { mods.Add(VkShift); modNames.Add("SHIFT"); }
        if (hasAlt) { mods.Add(VkMenu); modNames.Add("ALT"); }
        if (hasWin) { mods.Add(VkLWin); modNames.Add("WIN"); }

        string keyName = GetVkName(primaryVk);
        string shortKeyName = keyName.StartsWith("VK_", StringComparison.Ordinal) ? keyName[3..] : keyName;
        string canonical = $"shortcut:{string.Join('+', modNames)}+{shortKeyName}";
        parsed = new ParsedShortcut(mods.ToArray(), primaryVk, canonical);
        return true;
    }

    public static string FormatKeyActionCode(ushort vk) => $"key:{GetVkName(vk)}";

    public static string FormatShortcutActionCode(bool ctrl, bool shift, bool alt, bool win, ushort primaryVk)
    {
        var mods = new List<string>(4);
        if (ctrl) mods.Add("CTRL");
        if (shift) mods.Add("SHIFT");
        if (alt) mods.Add("ALT");
        if (win) mods.Add("WIN");

        string vkName = GetVkName(primaryVk);
        string shortName = vkName.StartsWith("VK_", StringComparison.Ordinal) ? vkName[3..] : vkName;
        if (mods.Count == 0)
        {
            return $"key:{vkName}";
        }

        return $"shortcut:{string.Join('+', mods)}+{shortName}";
    }

    public static string GetLabel(string actionCode)
    {
        foreach (var item in Actions)
        {
            if (string.Equals(item.Code, actionCode, StringComparison.Ordinal))
            {
                return item.Label;
            }
        }

        if (actionCode.StartsWith("key:", StringComparison.Ordinal))
        {
            return $"Key: {actionCode[4..]}";
        }

        if (actionCode.StartsWith("shortcut:", StringComparison.Ordinal))
        {
            return $"Shortcut: {actionCode["shortcut:".Length..]}";
        }

        return actionCode;
    }
}
