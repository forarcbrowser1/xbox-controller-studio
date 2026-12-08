using System.Text.Json;
using System.Text.Json.Serialization;
using XboxControllerStudio.Core;

namespace XboxControllerStudio.App;

public interface IFileDialogService
{
    string? OpenProfileJson();
    bool SaveProfileJson(string suggestedFileName, string jsonContent, out string? savedPath);
}

public interface IWindowControlService
{
    bool IsMaximized { get; }
    void Minimize();
    void ToggleMaximize();
    void CloseWindow();
    void StartDrag();
}

public sealed class IpcIncomingEnvelope
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("requestId")]
    public string? RequestId { get; set; }

    [JsonPropertyName("payload")]
    public JsonElement Payload { get; set; }
}

public sealed class IpcOutgoingEnvelope<T>
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("payload")]
    public required T Payload { get; set; }
}

// --- Incoming Command Payloads (§5.1) ---

public sealed class ApplyChangesPayload
{
    [JsonPropertyName("profile")]
    public Profile? Profile { get; set; }

    [JsonPropertyName("settings")]
    public StudioSettings? Settings { get; set; }
}

public sealed class ResetDefaultsPayload
{
    [JsonPropertyName("scope")]
    public string Scope { get; set; } = "all";

    [JsonPropertyName("controlId")]
    public string? ControlId { get; set; }
}

public sealed class SetPausedPayload
{
    [JsonPropertyName("paused")]
    public bool Paused { get; set; }
}

public sealed class SetStartupPayload
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; }
}

public sealed class StartCaptureKeyPayload
{
    [JsonPropertyName("controlId")]
    public string ControlId { get; set; } = string.Empty;

    [JsonPropertyName("slot")]
    public string Slot { get; set; } = "shortPress";

    [JsonPropertyName("comboId")]
    public string? ComboId { get; set; }
}

public sealed class ProfileActionPayload
{
    [JsonPropertyName("action")]
    public string Action { get; set; } = string.Empty;

    [JsonPropertyName("profileId")]
    public string? ProfileId { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("copyFromId")]
    public string? CopyFromId { get; set; }
}

public sealed class ProfileImportPayload
{
    [JsonPropertyName("jsonContent")]
    public string? JsonContent { get; set; }
}

public sealed class ProfileExportPayload
{
    [JsonPropertyName("profileId")]
    public string ProfileId { get; set; } = string.Empty;

    [JsonPropertyName("targetPath")]
    public string? TargetPath { get; set; }
}

public sealed class DiagnosticsActionPayload
{
    [JsonPropertyName("action")]
    public string Action { get; set; } = string.Empty;

    [JsonPropertyName("slot")]
    public int? Slot { get; set; }
}

public sealed class WindowControlPayload
{
    [JsonPropertyName("action")]
    public string Action { get; set; } = string.Empty;
}

// --- Outgoing Event Payloads (§5.2) ---

public sealed class ActionOptionDto
{
    [JsonPropertyName("code")]
    public string Code { get; set; } = string.Empty;

    [JsonPropertyName("label")]
    public string Label { get; set; } = string.Empty;

    [JsonPropertyName("category")]
    public string Category { get; set; } = string.Empty;

    [JsonPropertyName("holdCapable")]
    public bool HoldCapable { get; set; }
}

public sealed class ControllerStatusDto
{
    [JsonPropertyName("connected")]
    public bool Connected { get; set; }

    [JsonPropertyName("slot")]
    public int Slot { get; set; }

    [JsonPropertyName("deviceName")]
    public string DeviceName { get; set; } = string.Empty;

    [JsonPropertyName("pollingHz")]
    public double PollingHz { get; set; }
}

public sealed class InitStatePayload
{
    [JsonPropertyName("appVersion")]
    public string AppVersion { get; set; } = "2.0.0";

    [JsonPropertyName("settings")]
    public required StudioSettings Settings { get; set; }

    [JsonPropertyName("profiles")]
    public required IReadOnlyList<Profile> Profiles { get; set; }

    [JsonPropertyName("activeProfileId")]
    public string ActiveProfileId { get; set; } = string.Empty;

    [JsonPropertyName("defaultProfileId")]
    public string DefaultProfileId { get; set; } = string.Empty;

    [JsonPropertyName("startupEnabled")]
    public bool StartupEnabled { get; set; }

    [JsonPropertyName("paused")]
    public bool Paused { get; set; }

    [JsonPropertyName("actionCatalog")]
    public required IReadOnlyList<ActionOptionDto> ActionCatalog { get; set; }

    [JsonPropertyName("stickModes")]
    public required IReadOnlyList<StickModeDefinition> StickModes { get; set; }

    [JsonPropertyName("controlGuides")]
    public required IReadOnlyDictionary<string, string> ControlGuides { get; set; }

    [JsonPropertyName("controllerStatus")]
    public required ControllerStatusDto ControllerStatus { get; set; }
}

public sealed class ActiveWindowDto
{
    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("processName")]
    public string ProcessName { get; set; } = string.Empty;
}

public sealed class TelemetryFrameDto
{
    [JsonPropertyName("connected")]
    public bool Connected { get; set; }

    [JsonPropertyName("slot")]
    public int Slot { get; set; }

    [JsonPropertyName("paused")]
    public bool Paused { get; set; }

    [JsonPropertyName("packetNumber")]
    public uint PacketNumber { get; set; }

    [JsonPropertyName("pollingHz")]
    public double PollingHz { get; set; }

    [JsonPropertyName("activeControls")]
    public IReadOnlyList<string> ActiveControls { get; set; } = Array.Empty<string>();

    [JsonPropertyName("activeCombos")]
    public IReadOnlyList<string> ActiveCombos { get; set; } = Array.Empty<string>();

    [JsonPropertyName("triggers")]
    public required TriggerReadout Triggers { get; set; }

    [JsonPropertyName("sticks")]
    public required StickReadout Sticks { get; set; }

    [JsonPropertyName("activeWindow")]
    public required ActiveWindowDto ActiveWindow { get; set; }

    [JsonPropertyName("autoSwitchedProfileId")]
    public string? AutoSwitchedProfileId { get; set; }

    [JsonPropertyName("heldOsInputs")]
    public IReadOnlyList<string> HeldOsInputs { get; set; } = Array.Empty<string>();
}

public sealed class DiagnosticEventDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("timestampUtc")]
    public string TimestampUtc { get; set; } = string.Empty;

    [JsonPropertyName("kind")]
    public string Kind { get; set; } = string.Empty;

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;
}

public sealed class DiagnosticsSnapshotDto
{
    [JsonPropertyName("events")]
    public IReadOnlyList<DiagnosticEventDto> Events { get; set; } = Array.Empty<DiagnosticEventDto>();

    [JsonPropertyName("xinputCalls")]
    public long XInputCalls { get; set; }

    [JsonPropertyName("sendInputCalls")]
    public long SendInputCalls { get; set; }

    [JsonPropertyName("disconnectCount")]
    public long DisconnectCount { get; set; }

    [JsonPropertyName("lastError")]
    public string? LastError { get; set; }
}

public sealed class ConfigAppliedPayload
{
    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("profileId")]
    public string ProfileId { get; set; } = string.Empty;

    [JsonPropertyName("savedAtUtc")]
    public string SavedAtUtc { get; set; } = string.Empty;

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;
}

public sealed class ProfilesUpdatedPayload
{
    [JsonPropertyName("profiles")]
    public required IReadOnlyList<Profile> Profiles { get; set; }

    [JsonPropertyName("activeProfileId")]
    public string ActiveProfileId { get; set; } = string.Empty;

    [JsonPropertyName("defaultProfileId")]
    public string DefaultProfileId { get; set; } = string.Empty;
}

public sealed class ToastPayload
{
    [JsonPropertyName("level")]
    public string Level { get; set; } = "info";

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;
}

public sealed class WindowStateChangedPayload
{
    [JsonPropertyName("isMaximized")]
    public bool IsMaximized { get; set; }
}
