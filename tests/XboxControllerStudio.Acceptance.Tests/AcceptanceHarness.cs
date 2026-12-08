using System.Text.Json;
using XboxControllerStudio.App;
using XboxControllerStudio.Core;

namespace XboxControllerStudio.Acceptance.Tests;

internal sealed class AcceptanceHarness : IDisposable
{
    public string DataDirectory { get; }
    public FakeTimeProvider Time { get; }
    public FakeXInputProvider XInput { get; }
    public FakeInputDispatcher InputDispatcher { get; }
    public FakeWindowProvider WindowProvider { get; }
    public FakeKeyCaptureHook KeyHook { get; }
    public InMemoryStartupManager StartupManager { get; }
    public FakeFileDialogService FileDialogs { get; }
    public FakeWindowControlService WindowControls { get; }
    public DiagnosticsTracker Diagnostics { get; }
    public ProfileStore Store { get; private set; } = null!;
    public ActionDispatcher ActionDispatcher { get; private set; } = null!;
    public MapperEngine Engine { get; private set; } = null!;
    public KeyCaptureService KeyCapture { get; private set; } = null!;
    public AppController Controller { get; private set; } = null!;
    public IpcBridge Bridge { get; private set; } = null!;
    public List<JsonDocument> EmittedEvents { get; } = new();

    public AcceptanceHarness(string? existingDataDirectory = null, bool initialStartupEnabled = false)
    {
        DataDirectory = existingDataDirectory ?? Path.Combine(
            Path.GetTempPath(),
            "XboxControllerStudio.Acceptance.Tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(DataDirectory);

        Time = new FakeTimeProvider();
        XInput = new FakeXInputProvider();
        InputDispatcher = new FakeInputDispatcher();
        WindowProvider = new FakeWindowProvider();
        KeyHook = new FakeKeyCaptureHook();
        StartupManager = new InMemoryStartupManager(initialStartupEnabled);
        FileDialogs = new FakeFileDialogService();
        WindowControls = new FakeWindowControlService();
        Diagnostics = new DiagnosticsTracker(time: Time);

        InitializeSession();
    }

    public void RestartSession(bool preserveStartupFlag = true)
    {
        DisposeSessionObjects();
        bool startup = preserveStartupFlag && StartupManager.IsEnabled();
        StartupManager.SetEnabled(startup);
        InitializeSession();
    }

    private void InitializeSession()
    {
        Store = new ProfileStore(DataDirectory, Diagnostics, Time);
        Store.LoadOrInitialize();

        var settings = Store.GetSettings();
        var activeProfile = Store.GetActiveProfile();

        ActionDispatcher = new ActionDispatcher(InputDispatcher, Diagnostics);
        var autoSwitch = new WindowAutoSwitchService(WindowProvider, Time);
        Engine = new MapperEngine(XInput, ActionDispatcher, Diagnostics, activeProfile, settings, Time, autoSwitch);
        KeyCapture = new KeyCaptureService(KeyHook, suspend => Engine.CaptureSuspend = suspend, Time);

        Controller = new AppController(
            Store,
            Engine,
            ActionDispatcher,
            Diagnostics,
            KeyCapture,
            StartupManager,
            XInput,
            FileDialogs,
            WindowControls,
            Time);

        Bridge = new IpcBridge(Controller, json => EmittedEvents.Add(JsonDocument.Parse(json)));
    }

    public void SendCommand(string type, object payload)
    {
        string json = JsonSerializer.Serialize(new { type, payload }, IpcBridge.JsonOptions);
        Bridge.HandleIncomingMessage(json);
    }

    public List<JsonElement> GetEvents(string type) =>
        EmittedEvents
            .Where(d => d.RootElement.GetProperty("type").GetString() == type)
            .Select(d => d.RootElement.GetProperty("payload"))
            .ToList();

    public void ClearEvents()
    {
        foreach (var doc in EmittedEvents)
        {
            doc.Dispose();
        }
        EmittedEvents.Clear();
    }

    private void DisposeSessionObjects()
    {
        ClearEvents();
        Controller.Dispose();
        KeyCapture.Dispose();
    }

    public void Dispose()
    {
        DisposeSessionObjects();
        if (Directory.Exists(DataDirectory))
        {
            Directory.Delete(DataDirectory, recursive: true);
        }
    }

    internal sealed class FakeTimeProvider : ITimeProvider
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

    internal sealed class FakeXInputProvider : IXInputProvider
    {
        private readonly bool[] _connected = new bool[4];
        private readonly XINPUT_STATE[] _states = new XINPUT_STATE[4];

        public void Connect(int slot = 0) => _connected[slot] = true;

        public void Disconnect(int slot = 0)
        {
            _connected[slot] = false;
            _states[slot] = default;
        }

        public void SetGamepad(
            int slot = 0,
            ushort wButtons = 0,
            byte lt = 0,
            byte rt = 0,
            short lx = 0,
            short ly = 0,
            short rx = 0,
            short ry = 0)
        {
            _connected[slot] = true;
            _states[slot].dwPacketNumber++;
            _states[slot].Gamepad = new XINPUT_GAMEPAD
            {
                wButtons = wButtons,
                bLeftTrigger = lt,
                bRightTrigger = rt,
                sThumbLX = lx,
                sThumbLY = ly,
                sThumbRX = rx,
                sThumbRY = ry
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

        public uint SetState(uint userIndex, ref XINPUT_VIBRATION vibration) => NativeConstants.ERROR_SUCCESS;
    }

    internal sealed class FakeInputDispatcher : IInputDispatcher
    {
        public List<INPUT[]> Batches { get; } = new();
        public List<INPUT> Events { get; } = new();

        public void Clear()
        {
            Batches.Clear();
            Events.Clear();
        }

        public uint SendInputs(INPUT[] inputs)
        {
            Batches.Add(inputs);
            Events.AddRange(inputs);
            return (uint)inputs.Length;
        }

        public ushort MapVirtualKey(ushort vk) => (ushort)(0x100 + vk);
    }

    internal sealed class FakeWindowProvider : IWindowProvider
    {
        public int CurrentPid { get; set; } = 1000;
        public ForegroundWindowInfo Foreground { get; set; } = new("Desktop", "explorer", 2000);
        public int GetCurrentProcessId() => CurrentPid;
        public ForegroundWindowInfo GetForegroundWindowInfo() => Foreground;
    }

    internal sealed class FakeKeyCaptureHook : IKeyCaptureHook
    {
        public LowLevelKeyboardProc? ActiveCallback { get; private set; }
        public int InstallCount { get; private set; }
        public int UninstallCount { get; private set; }
        public bool IsInstalled => ActiveCallback != null;

        public bool Install(LowLevelKeyboardProc callback)
        {
            Uninstall();
            InstallCount++;
            ActiveCallback = callback;
            return true;
        }

        public void Uninstall()
        {
            if (ActiveCallback != null)
            {
                UninstallCount++;
                ActiveCallback = null;
            }
        }

        public IntPtr SimulateKey(int nCode, int msg, uint vk, uint flags, IntPtr extraInfo)
        {
            if (ActiveCallback == null)
            {
                return IntPtr.Zero;
            }

            var kbd = new KBDLLHOOKSTRUCT
            {
                vkCode = vk,
                scanCode = 0,
                flags = flags,
                time = 0,
                dwExtraInfo = extraInfo
            };

            IntPtr ptr = System.Runtime.InteropServices.Marshal.AllocHGlobal(
                System.Runtime.InteropServices.Marshal.SizeOf<KBDLLHOOKSTRUCT>());
            try
            {
                System.Runtime.InteropServices.Marshal.StructureToPtr(kbd, ptr, false);
                return ActiveCallback(nCode, new IntPtr(msg), ptr);
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.FreeHGlobal(ptr);
            }
        }

        public void Dispose() => Uninstall();
    }

    internal sealed class FakeFileDialogService : IFileDialogService
    {
        public string? NextOpenJson { get; set; }
        public string? OpenProfileJson() => NextOpenJson;

        public bool SaveProfileJson(string suggestedFileName, string jsonContent, out string? savedPath)
        {
            savedPath = suggestedFileName;
            return true;
        }
    }

    internal sealed class FakeWindowControlService : IWindowControlService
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
