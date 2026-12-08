using System.Globalization;
using System.Text.Json;
using XboxControllerStudio.Core;

namespace XboxControllerStudio.App;

public sealed class AppController : IDisposable
{
    public const int TelemetryIntervalMs = 16;   // ~60Hz UI telemetry when visible
    public const int DiagnosticsIntervalMs = 1000;
    public const int RumblePulseMs = 300;
    public const ushort RumblePulseSpeed = 32000;

    private readonly ProfileStore _profileStore;
    private readonly MapperEngine _engine;
    private readonly ActionDispatcher _dispatcher;
    private readonly DiagnosticsTracker _diagnostics;
    private readonly KeyCaptureService _keyCapture;
    private readonly IStartupManager _startupManager;
    private readonly IXInputProvider _xinput;
    private readonly ITimeProvider _time;
    private readonly IFileDialogService _fileDialogs;
    private readonly IWindowControlService _windowControls;
    private readonly object _sync = new();

    private Action<string, object>? _emitEvent;
    private Action<bool, IReadOnlyList<Profile>, string>? _trayStateChanged;

    private bool _uiReady;
    private bool _uiVisible = true;
    private long _lastTelemetryPushMs = long.MinValue;
    private long _lastDiagnosticsPushMs = long.MinValue;
    private int _lastDiagnosticsEventCount = -1;
    private bool _lastConnectedState;
    private bool _lastPausedState;

    private bool _rumbleActive;
    private uint _rumbleSlot;
    private long _rumbleStopAtMs;
    private bool _disposed;

    public AppController(
        ProfileStore profileStore,
        MapperEngine engine,
        ActionDispatcher dispatcher,
        DiagnosticsTracker diagnostics,
        KeyCaptureService keyCapture,
        IStartupManager startupManager,
        IXInputProvider xinput,
        IFileDialogService fileDialogs,
        IWindowControlService windowControls,
        ITimeProvider? time = null)
    {
        _profileStore = profileStore ?? throw new ArgumentNullException(nameof(profileStore));
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
        _keyCapture = keyCapture ?? throw new ArgumentNullException(nameof(keyCapture));
        _startupManager = startupManager ?? throw new ArgumentNullException(nameof(startupManager));
        _xinput = xinput ?? throw new ArgumentNullException(nameof(xinput));
        _fileDialogs = fileDialogs ?? throw new ArgumentNullException(nameof(fileDialogs));
        _windowControls = windowControls ?? throw new ArgumentNullException(nameof(windowControls));
        _time = time ?? SystemTimeProvider.Instance;

        _lastPausedState = _engine.Paused;

        _engine.ConfigureProfileHooks(
            profilesProvider: () => _profileStore.GetProfiles(),
            switchProfileCallback: id =>
            {
                var switched = _profileStore.SwitchProfile(id);
                NotifyTrayState();
                return switched;
            },
            cycleProfileCallback: delta =>
            {
                var cycled = _profileStore.CycleProfile(delta);
                NotifyTrayState();
                return cycled;
            });

        _engine.PausedChanged += OnEnginePausedChanged;
        _keyCapture.CaptureCompleted += OnKeyCaptureCompleted;
    }

    public string AppVersion => "2.0.0";
    public bool UiReady { get { lock (_sync) return _uiReady; } }
    public bool UiVisible { get { lock (_sync) return _uiVisible; } }
    public MapperEngine Engine => _engine;
    public ProfileStore Store => _profileStore;

    public void AttachEmitter(Action<string, object> emitEvent)
    {
        _emitEvent = emitEvent ?? throw new ArgumentNullException(nameof(emitEvent));
    }

    public void AttachTrayObserver(Action<bool, IReadOnlyList<Profile>, string> onTrayStateChanged)
    {
        _trayStateChanged = onTrayStateChanged;
        NotifyTrayState();
    }

    public void SetUiVisible(bool visible)
    {
        bool shouldEmitImmediate = false;
        lock (_sync)
        {
            if (_uiVisible == visible)
            {
                return;
            }

            _uiVisible = visible;
            if (visible && _uiReady)
            {
                _lastTelemetryPushMs = long.MinValue;
                _lastDiagnosticsPushMs = long.MinValue;
                shouldEmitImmediate = true;
            }
        }

        if (shouldEmitImmediate)
        {
            EmitProfilesUpdated();
            Emit("diagnosticsUpdate", BuildDiagnosticsDto());
        }
    }

    public void OnHostDeactivated()
    {
        _keyCapture.OnHostDeactivated();
    }

    public void NotifyWindowStateChanged(bool isMaximized)
    {
        if (UiReady)
        {
            Emit("windowStateChanged", new WindowStateChangedPayload { IsMaximized = isMaximized });
        }
    }

    public void TogglePausedFromHost()
    {
        bool next;
        lock (_sync)
        {
            next = !_engine.Paused;
            _engine.Paused = next;
        }

        NotifyTrayState();
        if (UiReady)
        {
            Emit("toast", new ToastPayload
            {
                Level = "info",
                Title = next ? "Mapping Paused" : "Mapping Active",
                Message = next
                    ? "OS input injection paused. Live 3D diagnostics remain active."
                    : "Controller OS mapping resumed."
            });
        }
    }

    public void SwitchProfileFromHost(string profileId)
    {
        Profile switched;
        StudioSettings settings;
        lock (_sync)
        {
            switched = _profileStore.SwitchProfile(profileId);
            settings = _profileStore.GetSettings();
            _engine.UpdateConfiguration(switched, settings, releaseHeld: true);
        }

        NotifyTrayState();
        if (UiReady)
        {
            EmitProfilesUpdated();
            Emit("toast", new ToastPayload
            {
                Level = "info",
                Title = "Profile Switched",
                Message = $"Switched active profile to \"{switched.Name}\"."
            });
        }
    }

    public TelemetrySnapshot TickHardware()
    {
        long nowMs = _time.GetTimestampMs();
        TelemetrySnapshot snap;
        string[]? heldInputs = null;
        bool stopRumble = false;
        uint rumbleSlot = 0;
        bool uiReady;
        bool connectionChanged;
        bool pauseChanged;
        bool shouldEmitTelemetry = false;
        bool shouldEmitDiagnostics = false;

        lock (_sync)
        {
            if (_disposed)
            {
                return new TelemetrySnapshot(
                    false, 0, _engine.Paused, 0, 0,
                    Array.Empty<string>(), Array.Empty<string>(),
                    new TriggerReadout(0, 0),
                    new StickReadout(0, 0, 0, 0, 0, 0, 0, 0),
                    new ForegroundWindowInfo(string.Empty, string.Empty, 0),
                    null, 0);
            }

            if (_rumbleActive && nowMs >= _rumbleStopAtMs)
            {
                _rumbleActive = false;
                stopRumble = true;
                rumbleSlot = _rumbleSlot;
            }

            snap = _engine.Tick();

            uiReady = _uiReady;
            connectionChanged = snap.Connected != _lastConnectedState;
            pauseChanged = snap.Paused != _lastPausedState;
            _lastConnectedState = snap.Connected;
            _lastPausedState = snap.Paused;

            if (uiReady && _uiVisible)
            {
                if (connectionChanged || pauseChanged || snap.AutoSwitchedProfileId != null ||
                    _lastTelemetryPushMs == long.MinValue || nowMs - _lastTelemetryPushMs >= TelemetryIntervalMs)
                {
                    _lastTelemetryPushMs = nowMs;
                    shouldEmitTelemetry = true;
                    heldInputs = BuildHeldOsInputsLocked();
                }

                var diagSnap = _diagnostics.Snapshot();
                if (connectionChanged ||
                    diagSnap.Events.Count != _lastDiagnosticsEventCount ||
                    _lastDiagnosticsPushMs == long.MinValue ||
                    nowMs - _lastDiagnosticsPushMs >= DiagnosticsIntervalMs)
                {
                    _lastDiagnosticsPushMs = nowMs;
                    _lastDiagnosticsEventCount = diagSnap.Events.Count;
                    shouldEmitDiagnostics = true;
                }
            }
        }

        if (stopRumble)
        {
            var zero = new XINPUT_VIBRATION { wLeftMotorSpeed = 0, wRightMotorSpeed = 0 };
            _xinput.SetState(rumbleSlot, ref zero);
        }

        _keyCapture.CheckTimeout();

        if (snap.AutoSwitchedProfileId != null)
        {
            NotifyTrayState();
            if (uiReady && UiVisible)
            {
                EmitProfilesUpdated();
            }
        }

        if (shouldEmitTelemetry && heldInputs != null)
        {
            Emit("telemetryFrame", BuildTelemetryFrameDto(snap, heldInputs));
        }

        if (shouldEmitDiagnostics)
        {
            Emit("diagnosticsUpdate", BuildDiagnosticsDto());
        }

        return snap;
    }

    public void HandleCommand(string type, JsonElement payload, JsonSerializerOptions jsonOptions)
    {
        switch (type)
        {
            case "uiReady":
                HandleUiReady();
                break;

            case "applyChanges":
                HandleApplyChanges(Deserialize<ApplyChangesPayload>(payload, jsonOptions));
                break;

            case "previewDraft":
                HandlePreviewDraft(Deserialize<ApplyChangesPayload>(payload, jsonOptions));
                break;

            case "resetDefaults":
                HandleResetDefaults(Deserialize<ResetDefaultsPayload>(payload, jsonOptions));
                break;

            case "setPaused":
                HandleSetPaused(Deserialize<SetPausedPayload>(payload, jsonOptions));
                break;

            case "setStartupWithWindows":
                HandleSetStartup(Deserialize<SetStartupPayload>(payload, jsonOptions));
                break;

            case "startCaptureKey":
                HandleStartCaptureKey(Deserialize<StartCaptureKeyPayload>(payload, jsonOptions));
                break;

            case "cancelCaptureKey":
                _keyCapture.Cancel();
                break;

            case "profileAction":
                HandleProfileAction(Deserialize<ProfileActionPayload>(payload, jsonOptions));
                break;

            case "profileImport":
                HandleProfileImport(Deserialize<ProfileImportPayload>(payload, jsonOptions));
                break;

            case "profileExport":
                HandleProfileExport(Deserialize<ProfileExportPayload>(payload, jsonOptions));
                break;

            case "diagnosticsAction":
                HandleDiagnosticsAction(Deserialize<DiagnosticsActionPayload>(payload, jsonOptions));
                break;

            case "windowControl":
                HandleWindowControl(Deserialize<WindowControlPayload>(payload, jsonOptions));
                break;

            default:
                _diagnostics.Record("Warning", $"Unknown IPC command '{type}'.");
                break;
        }
    }

    private void HandleUiReady()
    {
        StudioSettings settings;
        IReadOnlyList<Profile> profiles;
        bool startupEnabled;
        bool paused;
        bool connected;
        double pollingHz;
        TelemetrySnapshot? immediateSnap = null;
        string[] heldInputs = Array.Empty<string>();
        IReadOnlyList<string> warnings;

        lock (_sync)
        {
            _uiReady = true;
            _lastTelemetryPushMs = _time.GetTimestampMs();
            _lastDiagnosticsPushMs = _time.GetTimestampMs();

            settings = _profileStore.GetSettings();
            profiles = _profileStore.GetProfiles();
            paused = _engine.Paused;
            connected = _engine.Connected;
            pollingHz = _engine.PollingHz;
            warnings = _profileStore.ConsumeRecoveryWarnings();

            if (_uiVisible)
            {
                immediateSnap = _engine.Tick();
                heldInputs = BuildHeldOsInputsLocked();
            }
        }

        try
        {
            startupEnabled = _startupManager.IsEnabled();
        }
        catch
        {
            startupEnabled = false;
        }

        var init = new InitStatePayload
        {
            AppVersion = AppVersion,
            Settings = settings,
            Profiles = profiles,
            ActiveProfileId = settings.ActiveProfileId,
            DefaultProfileId = settings.DefaultProfileId,
            StartupEnabled = startupEnabled,
            Paused = paused,
            ActionCatalog = BuildActionCatalogDtos(),
            StickModes = ActionCatalog.StickModes,
            ControlGuides = ControlIds.Guides,
            ControllerStatus = new ControllerStatusDto
            {
                Connected = immediateSnap?.Connected ?? connected,
                Slot = settings.ControllerSlot,
                DeviceName = (immediateSnap?.Connected ?? connected)
                    ? "Xbox Controller (XInput)"
                    : "No Controller Detected",
                PollingHz = Math.Round(immediateSnap?.PollingHz ?? pollingHz, 1)
            }
        };

        Emit("initState", init);
        EmitProfilesUpdated();
        Emit("diagnosticsUpdate", BuildDiagnosticsDto());
        Emit("windowStateChanged", new WindowStateChangedPayload { IsMaximized = _windowControls.IsMaximized });

        if (immediateSnap != null)
        {
            Emit("telemetryFrame", BuildTelemetryFrameDto(immediateSnap, heldInputs));
        }

        foreach (string warning in warnings)
        {
            Emit("toast", new ToastPayload
            {
                Level = "warning",
                Title = "Configuration Recovered",
                Message = warning
            });
        }
    }

    private void HandleApplyChanges(ApplyChangesPayload? cmd)
    {
        if (cmd == null)
        {
            return;
        }

        Profile activeProfile;
        StudioSettings settings;
        lock (_sync)
        {
            activeProfile = cmd.Profile ?? _profileStore.GetActiveProfile();
            settings = cmd.Settings ?? _profileStore.GetSettings();

            if (!ProfileStore.IsValidProfile(activeProfile, out string? error))
            {
                Emit("configApplied", new ConfigAppliedPayload
                {
                    Success = false,
                    ProfileId = activeProfile.Id,
                    SavedAtUtc = _time.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                    Message = $"Validation failed: {error}"
                });
                Emit("toast", new ToastPayload
                {
                    Level = "error",
                    Title = "Invalid Configuration",
                    Message = error ?? "Profile failed validation."
                });
                return;
            }

            _profileStore.SaveAll(settings, activeProfile);
            var savedProfile = _profileStore.GetActiveProfile();
            var savedSettings = _profileStore.GetSettings();
            _engine.UpdateConfiguration(savedProfile, savedSettings);
            activeProfile = savedProfile;
        }

        _diagnostics.Record("ConfigApplied", $"Saved profile \"{activeProfile.Name}\" and updated live mapping.");
        NotifyTrayState();

        Emit("configApplied", new ConfigAppliedPayload
        {
            Success = true,
            ProfileId = activeProfile.Id,
            SavedAtUtc = _time.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            Message = "Applied & saved"
        });
        EmitProfilesUpdated();
        Emit("diagnosticsUpdate", BuildDiagnosticsDto());
        Emit("toast", new ToastPayload
        {
            Level = "success",
            Title = "Changes Applied",
            Message = $"Saved \"{activeProfile.Name}\" and updated live mapping."
        });
    }

    private void HandlePreviewDraft(ApplyChangesPayload? cmd)
    {
        if (cmd == null)
        {
            return;
        }

        lock (_sync)
        {
            var settings = cmd.Settings ?? _profileStore.GetSettings();
            if (!settings.AutoApplyLive)
            {
                return;
            }

            var profile = cmd.Profile ?? _profileStore.GetActiveProfile();
            if (ProfileStore.IsValidProfile(profile, out _))
            {
                _engine.UpdateConfiguration(profile, settings);
            }
        }
    }

    private void HandleResetDefaults(ResetDefaultsPayload? cmd)
    {
        string scope = cmd?.Scope ?? "all";
        Profile updated;

        lock (_sync)
        {
            if (string.Equals(scope, "control", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(cmd?.ControlId) &&
                ControlIds.ValidSet.Contains(cmd.ControlId))
            {
                updated = _profileStore.ResetActiveProfileControl(cmd.ControlId);
            }
            else
            {
                updated = _profileStore.ResetActiveProfileToDefaults();
            }

            var settings = _profileStore.GetSettings();
            _engine.UpdateConfiguration(updated, settings, releaseHeld: string.Equals(scope, "all", StringComparison.OrdinalIgnoreCase));
        }

        string msg = string.Equals(scope, "control", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(cmd?.ControlId)
            ? $"Control {cmd.ControlId} restored to default binding."
            : "All mappings restored to default layout.";

        _diagnostics.Record("ResetDefaults", msg);
        NotifyTrayState();

        EmitProfilesUpdated();
        Emit("configApplied", new ConfigAppliedPayload
        {
            Success = true,
            ProfileId = updated.Id,
            SavedAtUtc = _time.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            Message = msg
        });
        Emit("diagnosticsUpdate", BuildDiagnosticsDto());
        Emit("toast", new ToastPayload
        {
            Level = "info",
            Title = "Defaults Restored",
            Message = msg
        });
    }

    private void HandleSetPaused(SetPausedPayload? cmd)
    {
        if (cmd == null)
        {
            return;
        }

        TelemetrySnapshot snap;
        string[] heldInputs;
        lock (_sync)
        {
            _engine.Paused = cmd.Paused;
            snap = _engine.Tick();
            heldInputs = BuildHeldOsInputsLocked();
        }

        NotifyTrayState();
        Emit("telemetryFrame", BuildTelemetryFrameDto(snap, heldInputs));
        Emit("toast", new ToastPayload
        {
            Level = "info",
            Title = cmd.Paused ? "Mapping Paused" : "Mapping Active",
            Message = cmd.Paused
                ? "OS input injection paused. Live 3D diagnostics remain active."
                : "Controller OS mapping resumed."
        });
    }

    private void HandleSetStartup(SetStartupPayload? cmd)
    {
        if (cmd == null)
        {
            return;
        }

        try
        {
            _startupManager.SetEnabled(cmd.Enabled);
            Emit("toast", new ToastPayload
            {
                Level = "success",
                Title = "Startup Preference Updated",
                Message = cmd.Enabled
                    ? "Xbox Controller Studio will start with Windows."
                    : "Removed from Windows startup."
            });
        }
        catch (Exception ex)
        {
            _diagnostics.Record("Error", $"Failed to update startup preference: {ex.Message}");
            Emit("toast", new ToastPayload
            {
                Level = "error",
                Title = "Startup Update Failed",
                Message = ex.Message
            });
        }
    }

    private void HandleStartCaptureKey(StartCaptureKeyPayload? cmd)
    {
        if (cmd == null || string.IsNullOrWhiteSpace(cmd.ControlId))
        {
            return;
        }

        string slot = string.IsNullOrWhiteSpace(cmd.Slot) ? "shortPress" : cmd.Slot;
        if (!_keyCapture.StartCapture(cmd.ControlId, slot, cmd.ComboId))
        {
            Emit("capturedKey", new KeyCaptureResult(
                cmd.ControlId, slot, cmd.ComboId, string.Empty, string.Empty, Cancelled: true));
            Emit("toast", new ToastPayload
            {
                Level = "error",
                Title = "Key Capture Unavailable",
                Message = "Could not install low-level keyboard capture hook."
            });
        }
    }

    private void HandleProfileAction(ProfileActionPayload? cmd)
    {
        if (cmd == null || string.IsNullOrWhiteSpace(cmd.Action))
        {
            return;
        }

        try
        {
            string? toastTitle = null;
            string? toastMessage = null;
            string toastLevel = "success";

            lock (_sync)
            {
                switch (cmd.Action)
                {
                    case "create":
                    {
                        var created = _profileStore.CreateProfile(cmd.Name ?? "Custom Profile", cmd.CopyFromId);
                        _engine.UpdateConfiguration(created, _profileStore.GetSettings(), releaseHeld: true);
                        toastTitle = "Profile Created";
                        toastMessage = $"Switched to \"{created.Name}\".";
                        break;
                    }
                    case "duplicate":
                    {
                        if (string.IsNullOrWhiteSpace(cmd.ProfileId)) return;
                        var dup = _profileStore.DuplicateProfile(cmd.ProfileId, cmd.Name);
                        _engine.UpdateConfiguration(dup, _profileStore.GetSettings(), releaseHeld: true);
                        toastTitle = "Profile Duplicated";
                        toastMessage = $"Created \"{dup.Name}\".";
                        break;
                    }
                    case "rename":
                    {
                        if (string.IsNullOrWhiteSpace(cmd.ProfileId) || string.IsNullOrWhiteSpace(cmd.Name)) return;
                        var renamed = _profileStore.RenameProfile(cmd.ProfileId, cmd.Name);
                        if (string.Equals(renamed.Id, _profileStore.GetSettings().ActiveProfileId, StringComparison.Ordinal))
                        {
                            _engine.UpdateConfiguration(renamed, _profileStore.GetSettings());
                        }
                        break;
                    }
                    case "delete":
                    {
                        if (string.IsNullOrWhiteSpace(cmd.ProfileId)) return;
                        _profileStore.DeleteProfile(cmd.ProfileId);
                        _engine.UpdateConfiguration(_profileStore.GetActiveProfile(), _profileStore.GetSettings(), releaseHeld: true);
                        toastLevel = "info";
                        toastTitle = "Profile Deleted";
                        toastMessage = "Profile removed.";
                        break;
                    }
                    case "switch":
                    {
                        if (string.IsNullOrWhiteSpace(cmd.ProfileId)) return;
                        var switched = _profileStore.SwitchProfile(cmd.ProfileId);
                        _engine.UpdateConfiguration(switched, _profileStore.GetSettings(), releaseHeld: true);
                        break;
                    }
                    case "setDefault":
                    {
                        if (string.IsNullOrWhiteSpace(cmd.ProfileId)) return;
                        _profileStore.SetDefaultProfile(cmd.ProfileId);
                        toastTitle = "Default Profile Updated";
                        toastMessage = "This profile will load automatically on startup.";
                        break;
                    }
                    default:
                        return;
                }
            }

            NotifyTrayState();
            EmitProfilesUpdated();
            if (toastTitle != null && toastMessage != null)
            {
                Emit("toast", new ToastPayload
                {
                    Level = toastLevel,
                    Title = toastTitle,
                    Message = toastMessage
                });
            }
        }
        catch (Exception ex)
        {
            Emit("toast", new ToastPayload
            {
                Level = "warning",
                Title = "Profile Action Failed",
                Message = ex.Message
            });
        }
    }

    private void HandleProfileImport(ProfileImportPayload? cmd)
    {
        try
        {
            string? json = cmd?.JsonContent;
            if (string.IsNullOrWhiteSpace(json))
            {
                json = _fileDialogs.OpenProfileJson();
                if (string.IsNullOrWhiteSpace(json))
                {
                    return; // User cancelled dialog.
                }
            }

            Profile imported;
            lock (_sync)
            {
                imported = _profileStore.ImportProfileFromJson(json);
                _engine.UpdateConfiguration(imported, _profileStore.GetSettings(), releaseHeld: true);
            }

            _diagnostics.Record("ProfileImported", $"Imported profile \"{imported.Name}\".");
            NotifyTrayState();
            EmitProfilesUpdated();
            Emit("diagnosticsUpdate", BuildDiagnosticsDto());
            Emit("toast", new ToastPayload
            {
                Level = "success",
                Title = "Profile Imported",
                Message = $"Imported \"{imported.Name}\"."
            });
        }
        catch (Exception ex)
        {
            _diagnostics.Record("Error", $"Profile import failed: {ex.Message}");
            Emit("diagnosticsUpdate", BuildDiagnosticsDto());
            Emit("toast", new ToastPayload
            {
                Level = "error",
                Title = "Import Failed",
                Message = ex.Message
            });
        }
    }

    private void HandleProfileExport(ProfileExportPayload? cmd)
    {
        try
        {
            string profileId = !string.IsNullOrWhiteSpace(cmd?.ProfileId)
                ? cmd.ProfileId
                : _profileStore.GetSettings().ActiveProfileId;

            Profile? profile;
            string json;
            lock (_sync)
            {
                profile = _profileStore.FindProfile(profileId);
                if (profile == null)
                {
                    throw new InvalidOperationException($"Profile '{profileId}' not found.");
                }

                json = _profileStore.ExportProfileToJson(profileId);
            }

            if (!string.IsNullOrWhiteSpace(cmd?.TargetPath))
            {
                _profileStore.ExportProfileToFile(profileId, cmd.TargetPath);
            }
            else
            {
                bool saved = _fileDialogs.SaveProfileJson($"{profile.Id}.json", json, out _);
                if (!saved)
                {
                    return;
                }
            }

            Emit("toast", new ToastPayload
            {
                Level = "success",
                Title = "Profile Exported",
                Message = $"Exported \"{profile.Name}\"."
            });
        }
        catch (Exception ex)
        {
            Emit("toast", new ToastPayload
            {
                Level = "error",
                Title = "Export Failed",
                Message = ex.Message
            });
        }
    }

    private void HandleDiagnosticsAction(DiagnosticsActionPayload? cmd)
    {
        if (cmd == null)
        {
            return;
        }

        switch (cmd.Action)
        {
            case "clearLog":
                _diagnostics.ClearEvents();
                Emit("diagnosticsUpdate", BuildDiagnosticsDto());
                break;

            case "testRumble":
            {
                uint slot;
                lock (_sync)
                {
                    slot = (uint)Math.Clamp(_profileStore.GetSettings().ControllerSlot, 0, 3);
                    _rumbleSlot = slot;
                    _rumbleActive = true;
                    _rumbleStopAtMs = _time.GetTimestampMs() + RumblePulseMs;
                }

                var vib = new XINPUT_VIBRATION
                {
                    wLeftMotorSpeed = RumblePulseSpeed,
                    wRightMotorSpeed = RumblePulseSpeed
                };
                _xinput.SetState(slot, ref vib);
                _diagnostics.Record("RumbleTest", $"Pulsed vibration motors on Slot {slot} ({RumblePulseMs}ms).");
                Emit("diagnosticsUpdate", BuildDiagnosticsDto());
                Emit("toast", new ToastPayload
                {
                    Level = "info",
                    Title = "Vibration Test Sent",
                    Message = $"Pulsed controller motors on Slot {slot}."
                });
                break;
            }

            case "setSlot":
            {
                int slot = Math.Clamp(cmd.Slot ?? 0, 0, 3);
                TelemetrySnapshot snap;
                string[] heldInputs;
                lock (_sync)
                {
                    var settings = _profileStore.GetSettings();
                    settings.ControllerSlot = slot;
                    _profileStore.SaveSettings(settings);
                    _engine.UpdateConfiguration(_profileStore.GetActiveProfile(), settings, releaseHeld: true);
                    snap = _engine.Tick();
                    heldInputs = BuildHeldOsInputsLocked();
                }

                _diagnostics.Record("SlotChanged", $"Switched active controller slot to Slot {slot}.");
                Emit("telemetryFrame", BuildTelemetryFrameDto(snap, heldInputs));
                Emit("diagnosticsUpdate", BuildDiagnosticsDto());
                break;
            }
        }
    }

    private void HandleWindowControl(WindowControlPayload? cmd)
    {
        if (cmd == null)
        {
            return;
        }

        switch (cmd.Action)
        {
            case "minimize":
                _windowControls.Minimize();
                break;
            case "maximize":
                _windowControls.ToggleMaximize();
                break;
            case "close":
                _windowControls.CloseWindow();
                break;
            case "startDrag":
                _windowControls.StartDrag();
                break;
        }
    }

    private void OnEnginePausedChanged(bool paused)
    {
        NotifyTrayState();
    }

    private void OnKeyCaptureCompleted(KeyCaptureResult result)
    {
        var payload = new KeyCaptureResult(
            ControlId: result.ControlId,
            Slot: result.Slot,
            ComboId: result.ComboId,
            ActionCode: result.ActionCode ?? string.Empty,
            Label: result.Label ?? string.Empty,
            Cancelled: result.Cancelled);

        Emit("capturedKey", payload);
    }

    private void NotifyTrayState()
    {
        var handler = _trayStateChanged;
        if (handler == null)
        {
            return;
        }

        var profiles = _profileStore.GetProfiles();
        var activeId = _profileStore.GetSettings().ActiveProfileId;
        handler(_engine.Paused, profiles, activeId);
    }

    private void EmitProfilesUpdated()
    {
        var settings = _profileStore.GetSettings();
        var profiles = _profileStore.GetProfiles();
        Emit("profilesUpdated", new ProfilesUpdatedPayload
        {
            Profiles = profiles,
            ActiveProfileId = settings.ActiveProfileId,
            DefaultProfileId = settings.DefaultProfileId
        });
    }

    private string[] BuildHeldOsInputsLocked()
    {
        if (_dispatcher.HeldOsInputsCount == 0)
        {
            return Array.Empty<string>();
        }

        var list = new List<string>(_dispatcher.HeldOsInputsCount);
        if (_dispatcher.LeftMouseHeld) list.Add("Mouse Left");
        if (_dispatcher.RightMouseHeld) list.Add("Mouse Right");
        if (_dispatcher.MiddleMouseHeld) list.Add("Mouse Middle");
        foreach (ushort vk in _dispatcher.HeldKeys)
        {
            list.Add(ActionCatalog.GetVkName(vk));
        }

        return list.ToArray();
    }

    private static TelemetryFrameDto BuildTelemetryFrameDto(TelemetrySnapshot snap, string[] heldOsInputs)
    {
        return new TelemetryFrameDto
        {
            Connected = snap.Connected,
            Slot = snap.Slot,
            Paused = snap.Paused,
            PacketNumber = snap.PacketNumber,
            PollingHz = Math.Round(snap.PollingHz, 1),
            ActiveControls = snap.ActiveControls,
            ActiveCombos = snap.ActiveCombos,
            Triggers = snap.Triggers,
            Sticks = snap.Sticks,
            ActiveWindow = new ActiveWindowDto
            {
                Title = snap.ActiveWindow.Title,
                ProcessName = snap.ActiveWindow.ProcessName
            },
            AutoSwitchedProfileId = snap.AutoSwitchedProfileId,
            HeldOsInputs = heldOsInputs
        };
    }

    private DiagnosticsSnapshotDto BuildDiagnosticsDto()
    {
        var snap = _diagnostics.Snapshot();
        var events = new List<DiagnosticEventDto>(snap.Events.Count);
        for (int i = snap.Events.Count - 1; i >= 0; i--)
        {
            var e = snap.Events[i];
            events.Add(new DiagnosticEventDto
            {
                Id = $"{e.TimestampUtc.Ticks}-{i}",
                TimestampUtc = e.TimestampUtc.ToString("O", CultureInfo.InvariantCulture),
                Kind = e.Category,
                Message = e.Message
            });
        }

        return new DiagnosticsSnapshotDto
        {
            Events = events,
            XInputCalls = snap.XInputCalls,
            SendInputCalls = snap.SendInputCalls,
            DisconnectCount = snap.DisconnectCount,
            LastError = snap.LastError
        };
    }

    private static IReadOnlyList<ActionOptionDto> BuildActionCatalogDtos()
    {
        var list = new List<ActionOptionDto>(ActionCatalog.Actions.Count);
        foreach (var item in ActionCatalog.Actions)
        {
            string category = item.Category switch
            {
                "General" => "None",
                "Media" => "Keys",
                _ => item.Category
            };

            list.Add(new ActionOptionDto
            {
                Code = item.Code,
                Label = item.Label,
                Category = category,
                HoldCapable = string.Equals(item.Activation, "hold", StringComparison.Ordinal)
            });
        }

        return list;
    }

    private void Emit(string type, object payload)
    {
        _emitEvent?.Invoke(type, payload);
    }

    private static T? Deserialize<T>(JsonElement element, JsonSerializerOptions options)
    {
        if (element.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return default;
        }

        return element.Deserialize<T>(options);
    }

    public void Dispose()
    {
        uint stopSlot = 0;
        bool wasRumbling;
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            wasRumbling = _rumbleActive;
            stopSlot = _rumbleSlot;
            _rumbleActive = false;
        }

        if (wasRumbling)
        {
            var zero = new XINPUT_VIBRATION { wLeftMotorSpeed = 0, wRightMotorSpeed = 0 };
            _xinput.SetState(stopSlot, ref zero);
        }

        _engine.PausedChanged -= OnEnginePausedChanged;
        _keyCapture.CaptureCompleted -= OnKeyCaptureCompleted;
        _engine.ReleaseAll();
        _keyCapture.Dispose();
    }
}
