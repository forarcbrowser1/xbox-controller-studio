using System.Text.Json;
using XboxControllerStudio.Core;
using Xunit;

namespace XboxControllerStudio.App.Tests;

public sealed class IpcBridgeAndControllerTests : IDisposable
{
    private readonly string _tempDir;
    private readonly FakeXInputProvider _xinput;
    private readonly FakeInputDispatcher _inputDispatcher;
    private readonly FakeWindowProvider _windowProvider;
    private readonly FakeKeyCaptureHook _keyHook;
    private readonly FakeTimeProvider _time;
    private readonly InMemoryStartupManager _startupManager;
    private readonly FakeFileDialogService _fileDialogs;
    private readonly FakeWindowControlService _windowControls;
    private readonly DiagnosticsTracker _diagnostics;
    private readonly ProfileStore _store;
    private readonly ActionDispatcher _actionDispatcher;
    private readonly MapperEngine _engine;
    private readonly KeyCaptureService _keyCapture;
    private readonly AppController _controller;
    private readonly IpcBridge _bridge;
    private readonly List<JsonDocument> _emittedEvents = new();

    public IpcBridgeAndControllerTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "XboxControllerStudio.App.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);

        _xinput = new FakeXInputProvider();
        _inputDispatcher = new FakeInputDispatcher();
        _windowProvider = new FakeWindowProvider();
        _keyHook = new FakeKeyCaptureHook();
        _time = new FakeTimeProvider();
        _startupManager = new InMemoryStartupManager();
        _fileDialogs = new FakeFileDialogService();
        _windowControls = new FakeWindowControlService();

        _diagnostics = new DiagnosticsTracker(time: _time);
        _store = new ProfileStore(_tempDir, _diagnostics, _time);
        _store.LoadOrInitialize();

        var settings = _store.GetSettings();
        var profile = _store.GetActiveProfile();

        _actionDispatcher = new ActionDispatcher(_inputDispatcher, _diagnostics);
        var autoSwitch = new WindowAutoSwitchService(_windowProvider, _time);
        _engine = new MapperEngine(_xinput, _actionDispatcher, _diagnostics, profile, settings, _time, autoSwitch);
        _keyCapture = new KeyCaptureService(_keyHook, suspend => _engine.CaptureSuspend = suspend, _time);

        _controller = new AppController(
            _store,
            _engine,
            _actionDispatcher,
            _diagnostics,
            _keyCapture,
            _startupManager,
            _xinput,
            _fileDialogs,
            _windowControls,
            _time);

        _bridge = new IpcBridge(_controller, json => _emittedEvents.Add(JsonDocument.Parse(json)));
    }

    public void Dispose()
    {
        foreach (var doc in _emittedEvents)
        {
            doc.Dispose();
        }
        _emittedEvents.Clear();
        _controller.Dispose();
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private void SendCommand(string type, object payload)
    {
        string json = JsonSerializer.Serialize(new { type, payload }, IpcBridge.JsonOptions);
        _bridge.HandleIncomingMessage(json);
    }

    private List<JsonElement> GetEvents(string type) =>
        _emittedEvents
            .Where(d => d.RootElement.GetProperty("type").GetString() == type)
            .Select(d => d.RootElement.GetProperty("payload"))
            .ToList();

    [Fact]
    public void UiReady_EmitsInitStateProfilesDiagnosticsAndTelemetry()
    {
        _xinput.Connect(0);
        SendCommand("uiReady", new { });

        var init = Assert.Single(GetEvents("initState"));
        Assert.Equal("2.0.0", init.GetProperty("appVersion").GetString());
        Assert.Equal("default-maps-earth", init.GetProperty("activeProfileId").GetString());
        Assert.Equal("default-maps-earth", init.GetProperty("defaultProfileId").GetString());
        Assert.False(init.GetProperty("startupEnabled").GetBoolean());
        Assert.False(init.GetProperty("paused").GetBoolean());
        Assert.True(init.GetProperty("actionCatalog").GetArrayLength() > 10);
        Assert.True(init.GetProperty("stickModes").GetArrayLength() == 5);
        Assert.Equal("left_click", init.GetProperty("profiles")[0].GetProperty("bindings").GetProperty("A").GetProperty("shortPress").GetString());
        Assert.True(init.GetProperty("controllerStatus").GetProperty("connected").GetBoolean());

        Assert.Single(GetEvents("profilesUpdated"));
        Assert.Single(GetEvents("diagnosticsUpdate"));
        Assert.Single(GetEvents("telemetryFrame"));
    }

    [Fact]
    public void UiReady_HandlesDoubleEncodedWebView2StringMessages()
    {
        string inner = JsonSerializer.Serialize(new { type = "uiReady", payload = new { } }, IpcBridge.JsonOptions);
        string doubleEncoded = JsonSerializer.Serialize(inner, IpcBridge.JsonOptions);

        _bridge.HandleIncomingMessage(doubleEncoded);

        Assert.Single(GetEvents("initState"));
    }

    [Fact]
    public void ApplyChangesAndPreviewDraft_RespectAutoApplyLiveAndPersistCleanly()
    {
        _xinput.Connect(0);
        SendCommand("uiReady", new { });
        _emittedEvents.Clear();

        var profile = _store.GetActiveProfile();
        var settings = _store.GetSettings();
        profile.Bindings[ControlIds.RB].ShortPress = "right_click";
        settings.AutoApplyLive = false;

        // previewDraft when AutoApplyLive == false must NOT update engine
        SendCommand("previewDraft", new { profile, settings });
        _xinput.SetGamepad(0, wButtons: ControlIds.ButtonMasks[ControlIds.RB]);
        _controller.TickHardware();
        Assert.False(_actionDispatcher.RightMouseHeld);

        // previewDraft when AutoApplyLive == true updates engine live without persisting to disk
        settings.AutoApplyLive = true;
        SendCommand("previewDraft", new { profile, settings });
        _controller.TickHardware();
        Assert.True(_actionDispatcher.RightMouseHeld);
        Assert.Equal("left_click", _store.GetActiveProfile().Bindings[ControlIds.RB].ShortPress);

        // applyChanges persists to disk and emits configApplied + toast
        _emittedEvents.Clear();
        SendCommand("applyChanges", new { profile, settings });

        var applied = Assert.Single(GetEvents("configApplied"));
        Assert.True(applied.GetProperty("success").GetBoolean());
        Assert.Equal("right_click", _store.GetActiveProfile().Bindings[ControlIds.RB].ShortPress);
        Assert.Single(GetEvents("profilesUpdated"));
        Assert.Contains(GetEvents("toast"), t => t.GetProperty("level").GetString() == "success");
    }

    [Fact]
    public void ResetDefaults_RestoresSingleControlOrEntireProfile()
    {
        var profile = _store.GetActiveProfile();
        profile.Bindings[ControlIds.A].ShortPress = "right_click";
        profile.Bindings[ControlIds.B].ShortPress = "key:VK_SPACE";
        _store.SaveAll(_store.GetSettings(), profile);

        SendCommand("uiReady", new { });
        _emittedEvents.Clear();

        // Single control reset
        SendCommand("resetDefaults", new { scope = "control", controlId = ControlIds.A });
        var afterSingle = _store.GetActiveProfile();
        Assert.Equal("left_click", afterSingle.Bindings[ControlIds.A].ShortPress);
        Assert.Equal("key:VK_SPACE", afterSingle.Bindings[ControlIds.B].ShortPress);
        Assert.Single(GetEvents("configApplied"));

        // Full reset
        _emittedEvents.Clear();
        SendCommand("resetDefaults", new { scope = "all" });
        var afterAll = _store.GetActiveProfile();
        Assert.Equal("key:VK_ESCAPE", afterAll.Bindings[ControlIds.B].ShortPress);
        Assert.Single(GetEvents("configApplied"));
    }

    [Fact]
    public void ProfileActionsAndImportExport_RoundTripCorrectly()
    {
        SendCommand("uiReady", new { });
        _emittedEvents.Clear();

        // Create
        SendCommand("profileAction", new { action = "create", name = "Flight Sim", copyFromId = "default-maps-earth" });
        var created = _store.GetProfiles().Single(p => p.Name == "Flight Sim");
        Assert.Equal(created.Id, _store.GetSettings().ActiveProfileId);

        // Rename
        SendCommand("profileAction", new { action = "rename", profileId = created.Id, name = "Flight Sim Pro" });
        Assert.Equal("Flight Sim Pro", _store.FindProfile(created.Id)!.Name);

        // Duplicate
        SendCommand("profileAction", new { action = "duplicate", profileId = created.Id, name = "Flight Sim Backup" });
        var dup = _store.GetProfiles().Single(p => p.Name == "Flight Sim Backup");

        // Set Default & Switch
        SendCommand("profileAction", new { action = "setDefault", profileId = dup.Id });
        Assert.Equal(dup.Id, _store.GetSettings().DefaultProfileId);
        SendCommand("profileAction", new { action = "switch", profileId = "default-maps-earth" });
        Assert.Equal("default-maps-earth", _store.GetSettings().ActiveProfileId);

        // Export to file then Import back
        string exportPath = Path.Combine(_tempDir, "exported.json");
        SendCommand("profileExport", new { profileId = dup.Id, targetPath = exportPath });
        Assert.True(File.Exists(exportPath));

        string exportedJson = File.ReadAllText(exportPath);
        SendCommand("profileImport", new { jsonContent = exportedJson });
        Assert.Contains(_store.GetProfiles(), p => p.Name == "Flight Sim Backup" && p.Id != dup.Id);

        // Delete
        SendCommand("profileAction", new { action = "delete", profileId = created.Id });
        Assert.Null(_store.FindProfile(created.Id));
    }

    [Fact]
    public void StartAndCancelCaptureKey_EmitsCapturedKeyEvents()
    {
        SendCommand("uiReady", new { });
        _emittedEvents.Clear();

        SendCommand("startCaptureKey", new { controlId = ControlIds.X, slot = "shortPress" });
        Assert.True(_keyCapture.IsCapturing);

        // Simulate Ctrl + Shift + K physical press
        _keyHook.SimulateKey(NativeConstants.WM_KEYDOWN, 0x11, 0, IntPtr.Zero);
        _keyHook.SimulateKey(NativeConstants.WM_KEYDOWN, 0x10, 0, IntPtr.Zero);
        _keyHook.SimulateKey(NativeConstants.WM_KEYDOWN, (uint)'K', 0, IntPtr.Zero);

        var captured = Assert.Single(GetEvents("capturedKey"));
        Assert.False(captured.GetProperty("cancelled").GetBoolean());
        Assert.Equal(ControlIds.X, captured.GetProperty("controlId").GetString());
        Assert.Equal("shortcut:CTRL+SHIFT+K", captured.GetProperty("actionCode").GetString());
        Assert.False(_keyCapture.IsCapturing);

        // Now start & cancel
        _emittedEvents.Clear();
        SendCommand("startCaptureKey", new { controlId = ControlIds.Y, slot = "longPress" });
        SendCommand("cancelCaptureKey", new { });
        var cancelled = Assert.Single(GetEvents("capturedKey"));
        Assert.True(cancelled.GetProperty("cancelled").GetBoolean());
        Assert.Equal(ControlIds.Y, cancelled.GetProperty("controlId").GetString());
    }

    [Fact]
    public void SetPausedAndStartupAndDiagnosticsAndWindowControls_WorkViaAbstractions()
    {
        _xinput.Connect(0);
        SendCommand("uiReady", new { });

        // Hold A -> past chordArmingMs (45ms) -> Left Mouse Down
        _xinput.SetGamepad(0, wButtons: ControlIds.ButtonMasks[ControlIds.A]);
        _controller.TickHardware();
        _time.AdvanceMs(50);
        _controller.TickHardware();
        Assert.True(_actionDispatcher.LeftMouseHeld);

        // Pause releases held OS inputs immediately
        _emittedEvents.Clear();
        SendCommand("setPaused", new { paused = true });
        Assert.True(_engine.Paused);
        Assert.False(_actionDispatcher.LeftMouseHeld);
        var frame = Assert.Single(GetEvents("telemetryFrame"));
        Assert.True(frame.GetProperty("paused").GetBoolean());
        Assert.Equal(0, frame.GetProperty("heldOsInputs").GetArrayLength());

        // Startup toggle via fake IStartupManager
        SendCommand("setStartupWithWindows", new { enabled = true });
        Assert.True(_startupManager.IsEnabled());
        SendCommand("setStartupWithWindows", new { enabled = false });
        Assert.False(_startupManager.IsEnabled());

        // Diagnostics: rumble pulses then stops after 300ms
        SendCommand("diagnosticsAction", new { action = "testRumble" });
        Assert.Equal(AppController.RumblePulseSpeed, _xinput.LastVibration.wLeftMotorSpeed);
        _time.AdvanceMs(AppController.RumblePulseMs + 10);
        _controller.TickHardware();
        Assert.Equal((ushort)0, _xinput.LastVibration.wLeftMotorSpeed);

        // Diagnostics: setSlot
        SendCommand("diagnosticsAction", new { action = "setSlot", slot = 2 });
        Assert.Equal(2, _store.GetSettings().ControllerSlot);

        // Diagnostics: clearLog
        SendCommand("diagnosticsAction", new { action = "clearLog" });
        Assert.Empty(_diagnostics.Snapshot().Events);

        // Window controls
        SendCommand("windowControl", new { action = "minimize" });
        SendCommand("windowControl", new { action = "maximize" });
        SendCommand("windowControl", new { action = "startDrag" });
        SendCommand("windowControl", new { action = "close" });
        Assert.Equal(new[] { "minimize", "maximize", "startDrag", "close" }, _windowControls.Calls);
    }

    [Fact]
    public void HardwareLoopRunsContinuouslyWhenMinimizedToTray_WhileTelemetryPushesOnlyWhenVisible()
    {
        _xinput.Connect(0);
        SendCommand("uiReady", new { });

        // Minimize to tray (UI hidden)
        _controller.SetUiVisible(false);
        _emittedEvents.Clear();

        _xinput.SetGamepad(0, wButtons: ControlIds.ButtonMasks[ControlIds.A]);
        _controller.TickHardware();
        _time.AdvanceMs(50);
        _controller.TickHardware();

        // Hardware mapping MUST still work when hidden in tray!
        Assert.True(_actionDispatcher.LeftMouseHeld);
        // Zero 60Hz telemetry or diagnostics IPC pushes while hidden!
        Assert.Empty(GetEvents("telemetryFrame"));
        Assert.Empty(GetEvents("diagnosticsUpdate"));

        // Restore UI visibility -> diagnostics & telemetry resume with heldOsInputs array
        _controller.SetUiVisible(true);
        Assert.Single(GetEvents("diagnosticsUpdate"));
        _time.AdvanceMs(20);
        _controller.TickHardware();

        var frame = Assert.Single(GetEvents("telemetryFrame"));
        Assert.Equal("Mouse Left", frame.GetProperty("heldOsInputs")[0].GetString());
    }

    [Fact]
    public void DeleteLastProfileAndImportViaFileDialog_BehaveSafely()
    {
        SendCommand("uiReady", new { });

        // Delete all but one profile
        var ids = _store.GetProfiles().Select(p => p.Id).ToList();
        for (int i = 1; i < ids.Count; i++)
        {
            SendCommand("profileAction", new { action = "delete", profileId = ids[i] });
        }

        _emittedEvents.Clear();
        SendCommand("profileAction", new { action = "delete", profileId = ids[0] });
        Assert.Single(_store.GetProfiles());
        Assert.Contains(GetEvents("toast"), t => t.GetProperty("level").GetString() == "warning");

        // Import via IFileDialogService when jsonContent is omitted
        _emittedEvents.Clear();
        string exportedJson = _store.ExportProfileToJson(ids[0]);
        _fileDialogs.NextOpenJson = exportedJson;
        SendCommand("profileImport", new { });
        Assert.Equal(2, _store.GetProfiles().Count);
        Assert.Contains(GetEvents("toast"), t => t.GetProperty("level").GetString() == "success");
    }

    [Fact]
    public void UiReady_EmitsRecoveryWarningToastWhenCorruptConfigWasQuarantined()
    {
        string corruptDir = Path.Combine(_tempDir, "corrupt-case");
        Directory.CreateDirectory(corruptDir);
        File.WriteAllText(Path.Combine(corruptDir, "studio.json"), "{ not valid json");

        var diag = new DiagnosticsTracker(time: _time);
        var store = new ProfileStore(corruptDir, diag, _time);
        store.LoadOrInitialize();

        var dispatcher = new ActionDispatcher(_inputDispatcher, diag);
        var engine = new MapperEngine(_xinput, dispatcher, diag, store.GetActiveProfile(), store.GetSettings(), _time);
        using var capture = new KeyCaptureService(_keyHook, s => engine.CaptureSuspend = s, _time);
        using var controller = new AppController(
            store, engine, dispatcher, diag, capture, _startupManager, _xinput, _fileDialogs, _windowControls, _time);

        var events = new List<JsonDocument>();
        var bridge = new IpcBridge(controller, json => events.Add(JsonDocument.Parse(json)));

        bridge.HandleIncomingMessage(JsonSerializer.Serialize(new { type = "uiReady", payload = new { } }, IpcBridge.JsonOptions));

        Assert.Contains(events, d =>
            d.RootElement.GetProperty("type").GetString() == "toast" &&
            d.RootElement.GetProperty("payload").GetProperty("level").GetString() == "warning");

        foreach (var d in events) d.Dispose();
    }

    // --- Test Fakes ---

    private sealed class FakeXInputProvider : IXInputProvider
    {
        private readonly bool[] _connected = new bool[4];
        private readonly XINPUT_STATE[] _states = new XINPUT_STATE[4];
        public XINPUT_VIBRATION LastVibration { get; private set; }

        public void Connect(int slot) => _connected[slot] = true;

        public void SetGamepad(int slot, ushort wButtons = 0, byte lt = 0, byte rt = 0)
        {
            _connected[slot] = true;
            _states[slot].dwPacketNumber++;
            _states[slot].Gamepad = new XINPUT_GAMEPAD
            {
                wButtons = wButtons,
                bLeftTrigger = lt,
                bRightTrigger = rt
            };
        }

        public uint GetState(uint userIndex, out XINPUT_STATE state)
        {
            if (userIndex < 4 && _connected[userIndex])
            {
                state = _states[userIndex];
                return NativeConstants.ERROR_SUCCESS;
            }

            state = default;
            return NativeConstants.ERROR_DEVICE_NOT_CONNECTED;
        }

        public uint SetState(uint userIndex, ref XINPUT_VIBRATION vibration)
        {
            LastVibration = vibration;
            return NativeConstants.ERROR_SUCCESS;
        }
    }

    private sealed class FakeInputDispatcher : IInputDispatcher
    {
        public List<INPUT> SentInputs { get; } = new();

        public uint SendInputs(INPUT[] inputs)
        {
            SentInputs.AddRange(inputs);
            return (uint)inputs.Length;
        }

        public ushort MapVirtualKey(ushort vk) => vk;
    }

    private sealed class FakeWindowProvider : IWindowProvider
    {
        public ForegroundWindowInfo GetForegroundWindowInfo() => new("Test Window", "testapp", 9999);
        public int GetCurrentProcessId() => 1234;
    }

    private sealed class FakeKeyCaptureHook : IKeyCaptureHook
    {
        private LowLevelKeyboardProc? _callback;

        public bool Install(LowLevelKeyboardProc callback)
        {
            _callback = callback;
            return true;
        }

        public void Uninstall() => _callback = null;

        public void SimulateKey(int msg, uint vk, uint flags, IntPtr extraInfo)
        {
            if (_callback == null) return;
            var kbd = new KBDLLHOOKSTRUCT { vkCode = vk, flags = flags, dwExtraInfo = extraInfo };
            IntPtr ptr = System.Runtime.InteropServices.Marshal.AllocHGlobal(
                System.Runtime.InteropServices.Marshal.SizeOf<KBDLLHOOKSTRUCT>());
            try
            {
                System.Runtime.InteropServices.Marshal.StructureToPtr(kbd, ptr, false);
                _callback(0, new IntPtr(msg), ptr);
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.FreeHGlobal(ptr);
            }
        }

        public void Dispose() => Uninstall();
    }

    private sealed class FakeTimeProvider : ITimeProvider
    {
        private long _ms = 1000;
        public DateTime UtcNow { get; private set; } = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);
        public long GetTimestampMs() => _ms;

        public void AdvanceMs(long ms)
        {
            _ms += ms;
            UtcNow = UtcNow.AddMilliseconds(ms);
        }
    }

    private sealed class FakeFileDialogService : IFileDialogService
    {
        public string? NextOpenJson { get; set; }
        public string? OpenProfileJson() => NextOpenJson;

        public bool SaveProfileJson(string suggestedFileName, string jsonContent, out string? savedPath)
        {
            savedPath = suggestedFileName;
            return true;
        }
    }

    private sealed class FakeWindowControlService : IWindowControlService
    {
        public bool IsMaximized { get; private set; }
        public List<string> Calls { get; } = new();

        public void Minimize() => Calls.Add("minimize");
        public void ToggleMaximize()
        {
            IsMaximized = !IsMaximized;
            Calls.Add("maximize");
        }
        public void CloseWindow() => Calls.Add("close");
        public void StartDrag() => Calls.Add("startDrag");
    }
}
