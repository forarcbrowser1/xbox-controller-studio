using XboxControllerStudio.Core;

namespace XboxControllerStudio.Core.Tests;

internal sealed class FakeTimeProvider : ITimeProvider
{
    private long _ms;
    private DateTime _utcNow = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);

    public long GetTimestampMs() => _ms;
    public DateTime UtcNow => _utcNow;

    public void AdvanceMs(long deltaMs)
    {
        _ms += deltaMs;
        _utcNow = _utcNow.AddMilliseconds(deltaMs);
    }
}

internal sealed class FakeXInputProvider : IXInputProvider
{
    public uint ReturnCode { get; set; } = NativeConstants.ERROR_SUCCESS;
    public XINPUT_STATE State { get; set; }

    public void SetConnected(bool connected)
    {
        ReturnCode = connected ? NativeConstants.ERROR_SUCCESS : NativeConstants.ERROR_DEVICE_NOT_CONNECTED;
    }

    public void SetButtons(ushort buttons, byte lt = 0, byte rt = 0, short lx = 0, short ly = 0, short rx = 0, short ry = 0)
    {
        State = new XINPUT_STATE
        {
            dwPacketNumber = State.dwPacketNumber + 1,
            Gamepad = new XINPUT_GAMEPAD
            {
                wButtons = buttons,
                bLeftTrigger = lt,
                bRightTrigger = rt,
                sThumbLX = lx,
                sThumbLY = ly,
                sThumbRX = rx,
                sThumbRY = ry
            }
        };
    }

    public uint GetState(uint userIndex, out XINPUT_STATE state)
    {
        if (ReturnCode != NativeConstants.ERROR_SUCCESS)
        {
            state = default;
            return ReturnCode;
        }

        state = State;
        return NativeConstants.ERROR_SUCCESS;
    }

    public uint SetState(uint userIndex, ref XINPUT_VIBRATION vibration) => ReturnCode;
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

    public void Dispose() => Uninstall();
}
