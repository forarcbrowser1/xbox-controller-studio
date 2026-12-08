using System.Text.Json.Serialization;

namespace XboxControllerStudio.Core;

public static class ControlIds
{
    public const string A = "A";
    public const string B = "B";
    public const string X = "X";
    public const string Y = "Y";
    public const string LB = "LB";
    public const string RB = "RB";
    public const string LT = "LT";
    public const string RT = "RT";
    public const string LS = "LS";
    public const string RS = "RS";
    public const string DpadUp = "DPAD_UP";
    public const string DpadDown = "DPAD_DOWN";
    public const string DpadLeft = "DPAD_LEFT";
    public const string DpadRight = "DPAD_RIGHT";
    public const string Back = "BACK";
    public const string Start = "START";

    public const string LeftStick = "leftStick";
    public const string RightStick = "rightStick";

    public static readonly IReadOnlyList<string> All = new[]
    {
        A, B, X, Y,
        LB, RB, LT, RT,
        LS, RS,
        DpadUp, DpadDown, DpadLeft, DpadRight,
        Back, Start
    };

    public static readonly HashSet<string> ValidSet = new(All, StringComparer.Ordinal);

    public static readonly IReadOnlyDictionary<string, ushort> ButtonMasks = new Dictionary<string, ushort>(StringComparer.Ordinal)
    {
        { DpadUp, 0x0001 },
        { DpadDown, 0x0002 },
        { DpadLeft, 0x0004 },
        { DpadRight, 0x0008 },
        { Start, 0x0010 },
        { Back, 0x0020 },
        { LS, 0x0040 },
        { RS, 0x0080 },
        { LB, 0x0100 },
        { RB, 0x0200 },
        { A, 0x1000 },
        { B, 0x2000 },
        { X, 0x4000 },
        { Y, 0x8000 }
    };

    public static readonly IReadOnlyDictionary<string, string> Guides = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        { A, "Primary click. Hold A + move Right Stick to drag the map or look 360 in Street View." },
        { B, "Exit Street View or close active side panels (Escape by default)." },
        { X, "Context menu / Right-click anywhere on the map or desktop." },
        { Y, "Toggle browser fullscreen (F11) for immersive Street View." },
        { LB, "Hold LB + move Right Stick to 3D Rotate & Tilt in Google Maps (Ctrl+Drag)." },
        { RB, "Ergonomic Left-Click. Hold RB with your index finger while looking around with Right Stick." },
        { LT, "Analog trigger — pulls Zoom Out (Mouse Wheel Down) while held." },
        { RT, "Analog trigger — pulls Zoom In (Mouse Wheel Up) while held." },
        { LS, "Left Thumbstick click. Stick direction pans the map or walks/turns in Street View." },
        { RS, "Right Thumbstick click. Hold RS + move stick to 3D Orbit & Tilt in Google Earth (Middle-Drag)." },
        { DpadUp, "Step forward in Street View or pan map up." },
        { DpadDown, "Step backward in Street View or pan map down." },
        { DpadLeft, "Turn left in Street View or pan map left." },
        { DpadRight, "Turn right in Street View or pan map right." },
        { Start, "Pause or resume controller input anytime (handy before launching PC games)." },
        { Back, "View / Back button. Assign any shortcut you want." }
    };
}

public static class CursorSpeedConverter
{
    public const double MinSpeed = 4.0;
    public const double MaxSpeed = 49.0;
    public const double DefaultSpeed = 22.0;
    public const int DefaultSlider = 40;

    public static double SliderToSpeed(int sliderValue)
    {
        int clamped = Math.Clamp(sliderValue, 1, 100);
        return MinSpeed + (clamped / 100.0) * (MaxSpeed - MinSpeed);
    }

    public static int SpeedToSlider(double cursorSpeed)
    {
        double clamped = Math.Clamp(cursorSpeed, MinSpeed, MaxSpeed);
        int raw = (int)Math.Round(((clamped - MinSpeed) / (MaxSpeed - MinSpeed)) * 100.0);
        return Math.Clamp(raw, 1, 100);
    }
}

public sealed class ButtonBinding
{
    [JsonPropertyName("shortPress")]
    public string ShortPress { get; set; } = "none";

    [JsonPropertyName("longPress")]
    public string LongPress { get; set; } = "none";

    [JsonPropertyName("doublePress")]
    public string DoublePress { get; set; } = "none";

    public ButtonBinding Clone() => new()
    {
        ShortPress = ShortPress,
        LongPress = LongPress,
        DoublePress = DoublePress
    };
}

public sealed class ComboBinding
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("buttons")]
    public string[] Buttons { get; set; } = Array.Empty<string>();

    [JsonPropertyName("action")]
    public string Action { get; set; } = "none";

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    public ComboBinding Clone() => new()
    {
        Id = Id,
        Name = Name,
        Buttons = Buttons.ToArray(),
        Action = Action,
        Enabled = Enabled
    };
}

public sealed class AutoSwitchRule
{
    [JsonPropertyName("processName")]
    public string ProcessName { get; set; } = string.Empty;

    [JsonPropertyName("titleContains")]
    public string TitleContains { get; set; } = string.Empty;

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    public AutoSwitchRule Clone() => new()
    {
        ProcessName = ProcessName,
        TitleContains = TitleContains,
        Enabled = Enabled
    };
}

public sealed class Profile
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("isBuiltIn")]
    public bool IsBuiltIn { get; set; }

    [JsonPropertyName("autoSwitchRules")]
    public List<AutoSwitchRule> AutoSwitchRules { get; set; } = new();

    [JsonPropertyName("cursorSpeed")]
    public double CursorSpeed { get; set; } = CursorSpeedConverter.DefaultSpeed;

    [JsonPropertyName("leftDeadzone")]
    public int LeftDeadzone { get; set; } = 9500;

    [JsonPropertyName("rightDeadzone")]
    public int RightDeadzone { get; set; } = 7000;

    [JsonPropertyName("leftStickMode")]
    public string LeftStickMode { get; set; } = "arrows";

    [JsonPropertyName("rightStickMode")]
    public string RightStickMode { get; set; } = "mouse";

    [JsonPropertyName("leftStickCurve")]
    public double LeftStickCurve { get; set; } = 1.7;

    [JsonPropertyName("rightStickCurve")]
    public double RightStickCurve { get; set; } = 1.7;

    [JsonPropertyName("invertLeftY")]
    public bool InvertLeftY { get; set; }

    [JsonPropertyName("invertRightY")]
    public bool InvertRightY { get; set; }

    [JsonPropertyName("bindings")]
    public Dictionary<string, ButtonBinding> Bindings { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("combos")]
    public List<ComboBinding> Combos { get; set; } = new();

    public Profile Clone()
    {
        var copy = new Profile
        {
            Id = Id,
            Name = Name,
            Description = Description,
            IsBuiltIn = IsBuiltIn,
            AutoSwitchRules = AutoSwitchRules.Select(r => r.Clone()).ToList(),
            CursorSpeed = CursorSpeed,
            LeftDeadzone = LeftDeadzone,
            RightDeadzone = RightDeadzone,
            LeftStickMode = LeftStickMode,
            RightStickMode = RightStickMode,
            LeftStickCurve = LeftStickCurve,
            RightStickCurve = RightStickCurve,
            InvertLeftY = InvertLeftY,
            InvertRightY = InvertRightY,
            Bindings = new Dictionary<string, ButtonBinding>(StringComparer.Ordinal),
            Combos = Combos.Select(c => c.Clone()).ToList()
        };

        foreach (var kv in Bindings)
        {
            copy.Bindings[kv.Key] = kv.Value.Clone();
        }

        return copy;
    }
}

public sealed class AccessibilitySettings
{
    [JsonPropertyName("reducedMotion")]
    public bool ReducedMotion { get; set; }

    [JsonPropertyName("highContrastFocus")]
    public bool HighContrastFocus { get; set; }

    [JsonPropertyName("largeText")]
    public bool LargeText { get; set; }

    public AccessibilitySettings Clone() => new()
    {
        ReducedMotion = ReducedMotion,
        HighContrastFocus = HighContrastFocus,
        LargeText = LargeText
    };
}

public sealed class StudioSettings
{
    public const int CurrentSchemaVersion = 2;

    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    [JsonPropertyName("activeProfileId")]
    public string ActiveProfileId { get; set; } = "default-maps-earth";

    [JsonPropertyName("defaultProfileId")]
    public string DefaultProfileId { get; set; } = "default-maps-earth";

    [JsonPropertyName("autoApplyLive")]
    public bool AutoApplyLive { get; set; }

    [JsonPropertyName("autoSelectPressedInput")]
    public bool AutoSelectPressedInput { get; set; } = true;

    [JsonPropertyName("autoSwitchByWindow")]
    public bool AutoSwitchByWindow { get; set; }

    [JsonPropertyName("controllerSlot")]
    public int ControllerSlot { get; set; }

    [JsonPropertyName("triggerThreshold")]
    public int TriggerThreshold { get; set; } = 40;

    [JsonPropertyName("longPressMs")]
    public int LongPressMs { get; set; } = 450;

    [JsonPropertyName("doublePressMs")]
    public int DoublePressMs { get; set; } = 280;

    [JsonPropertyName("chordArmingMs")]
    public int ChordArmingMs { get; set; } = 45;

    [JsonPropertyName("startMinimizedToTray")]
    public bool StartMinimizedToTray { get; set; }

    [JsonPropertyName("accessibility")]
    public AccessibilitySettings Accessibility { get; set; } = new();

    public StudioSettings Clone() => new()
    {
        SchemaVersion = SchemaVersion,
        ActiveProfileId = ActiveProfileId,
        DefaultProfileId = DefaultProfileId,
        AutoApplyLive = AutoApplyLive,
        AutoSelectPressedInput = AutoSelectPressedInput,
        AutoSwitchByWindow = AutoSwitchByWindow,
        ControllerSlot = ControllerSlot,
        TriggerThreshold = TriggerThreshold,
        LongPressMs = LongPressMs,
        DoublePressMs = DoublePressMs,
        ChordArmingMs = ChordArmingMs,
        StartMinimizedToTray = StartMinimizedToTray,
        Accessibility = Accessibility?.Clone() ?? new AccessibilitySettings()
    };
}

public sealed class ProfilesDocument
{
    public const int CurrentSchemaVersion = 2;

    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    [JsonPropertyName("profiles")]
    public List<Profile> Profiles { get; set; } = new();
}

public sealed class LegacyAppConfig
{
    [JsonPropertyName("cursor_speed")]
    public double CursorSpeed { get; set; } = 22.0;

    [JsonPropertyName("left_deadzone")]
    public int LeftDeadzone { get; set; } = 9500;

    [JsonPropertyName("right_deadzone")]
    public int RightDeadzone { get; set; } = 7000;

    [JsonPropertyName("left_stick_mode")]
    public string LeftStickMode { get; set; } = "arrows";

    [JsonPropertyName("right_stick_mode")]
    public string RightStickMode { get; set; } = "mouse";

    [JsonPropertyName("bindings")]
    public Dictionary<string, string>? Bindings { get; set; }
}

public sealed record DiagnosticEvent(
    DateTime TimestampUtc,
    string Category,
    string Message);

public sealed record DiagnosticsSnapshot(
    IReadOnlyList<DiagnosticEvent> Events,
    long XInputCalls,
    long SendInputCalls,
    long DisconnectCount,
    string? LastError,
    double PollingHz);

public sealed record TriggerReadout(
    [property: JsonPropertyName("lt")] byte Lt,
    [property: JsonPropertyName("rt")] byte Rt);

public sealed record StickReadout(
    [property: JsonPropertyName("lx")] short Lx,
    [property: JsonPropertyName("ly")] short Ly,
    [property: JsonPropertyName("rx")] short Rx,
    [property: JsonPropertyName("ry")] short Ry,
    [property: JsonPropertyName("lxNorm")] double LxNorm,
    [property: JsonPropertyName("lyNorm")] double LyNorm,
    [property: JsonPropertyName("rxNorm")] double RxNorm,
    [property: JsonPropertyName("ryNorm")] double RyNorm);

public sealed record ForegroundWindowInfo(
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("processName")] string ProcessName,
    [property: JsonPropertyName("processId")] int ProcessId);

public sealed record TelemetrySnapshot(
    bool Connected,
    int Slot,
    bool Paused,
    uint PacketNumber,
    double PollingHz,
    IReadOnlyList<string> ActiveControls,
    IReadOnlyList<string> ActiveCombos,
    TriggerReadout Triggers,
    StickReadout Sticks,
    ForegroundWindowInfo ActiveWindow,
    string? AutoSwitchedProfileId,
    int HeldOsInputs);

public sealed record KeyCaptureResult(
    [property: JsonPropertyName("controlId")] string ControlId,
    [property: JsonPropertyName("slot")] string Slot,
    [property: JsonPropertyName("comboId")] string? ComboId,
    [property: JsonPropertyName("actionCode")] string? ActionCode,
    [property: JsonPropertyName("label")] string? Label,
    [property: JsonPropertyName("cancelled")] bool Cancelled);
