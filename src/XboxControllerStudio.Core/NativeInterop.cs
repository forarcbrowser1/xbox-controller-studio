using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace XboxControllerStudio.Core;

public static class NativeConstants
{
    public const int INPUT_MOUSE = 0;
    public const int INPUT_KEYBOARD = 1;

    public const uint MOUSEEVENTF_MOVE = 0x0001;
    public const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    public const uint MOUSEEVENTF_LEFTUP = 0x0004;
    public const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    public const uint MOUSEEVENTF_RIGHTUP = 0x0010;
    public const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
    public const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
    public const uint MOUSEEVENTF_WHEEL = 0x0800;
    public const uint MOUSEEVENTF_HWHEEL = 0x1000;

    public const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
    public const uint KEYEVENTF_KEYUP = 0x0002;

    public const uint ERROR_SUCCESS = 0;
    public const uint ERROR_DEVICE_NOT_CONNECTED = 1167;

    /// <summary>
    /// 'XBOX' ASCII signature (0x58424F58) stamped onto every simulated SendInput event.
    /// </summary>
    public static readonly IntPtr XBoxExtraInfo = new(0x58424F58);

    public const int WH_KEYBOARD_LL = 13;
    public const int WM_KEYDOWN = 0x0100;
    public const int WM_KEYUP = 0x0101;
    public const int WM_SYSKEYDOWN = 0x0104;
    public const int WM_SYSKEYUP = 0x0105;
    public const uint LLKHF_INJECTED = 0x10;
}

[StructLayout(LayoutKind.Sequential)]
public struct XINPUT_GAMEPAD
{
    public ushort wButtons;
    public byte bLeftTrigger;
    public byte bRightTrigger;
    public short sThumbLX;
    public short sThumbLY;
    public short sThumbRX;
    public short sThumbRY;
}

[StructLayout(LayoutKind.Sequential)]
public struct XINPUT_STATE
{
    public uint dwPacketNumber;
    public XINPUT_GAMEPAD Gamepad;
}

[StructLayout(LayoutKind.Sequential)]
public struct XINPUT_VIBRATION
{
    public ushort wLeftMotorSpeed;
    public ushort wRightMotorSpeed;
}

[StructLayout(LayoutKind.Sequential)]
public struct MOUSEINPUT
{
    public int dx;
    public int dy;
    public uint mouseData;
    public uint dwFlags;
    public uint time;
    public IntPtr dwExtraInfo;
}

[StructLayout(LayoutKind.Sequential)]
public struct KEYBDINPUT
{
    public ushort wVk;
    public ushort wScan;
    public uint dwFlags;
    public uint time;
    public IntPtr dwExtraInfo;
}

[StructLayout(LayoutKind.Sequential)]
public struct HARDWAREINPUT
{
    public uint uMsg;
    public ushort wParamL;
    public ushort wParamH;
}

[StructLayout(LayoutKind.Explicit)]
public struct INPUT_UNION
{
    [FieldOffset(0)] public MOUSEINPUT mi;
    [FieldOffset(0)] public KEYBDINPUT ki;
    [FieldOffset(0)] public HARDWAREINPUT hi;
}

[StructLayout(LayoutKind.Sequential)]
public struct INPUT
{
    public int type;
    public INPUT_UNION u;
}

[StructLayout(LayoutKind.Sequential)]
public struct KBDLLHOOKSTRUCT
{
    public uint vkCode;
    public uint scanCode;
    public uint flags;
    public uint time;
    public IntPtr dwExtraInfo;
}

public interface IXInputProvider
{
    uint GetState(uint userIndex, out XINPUT_STATE state);
    uint SetState(uint userIndex, ref XINPUT_VIBRATION vibration);
}

public interface IInputDispatcher
{
    uint SendInputs(INPUT[] inputs);
    ushort MapVirtualKey(ushort vk);
}

public interface IWindowProvider
{
    ForegroundWindowInfo GetForegroundWindowInfo();
    int GetCurrentProcessId();
}

public interface IStartupManager
{
    bool IsEnabled();
    void SetEnabled(bool enabled);
}

public sealed class InMemoryStartupManager : IStartupManager
{
    private bool _enabled;

    public InMemoryStartupManager(bool initialEnabled = false)
    {
        _enabled = initialEnabled;
    }

    public bool IsEnabled() => _enabled;

    public void SetEnabled(bool enabled) => _enabled = enabled;
}

public interface ITimeProvider
{
    long GetTimestampMs();
    DateTime UtcNow { get; }
}

public sealed class SystemTimeProvider : ITimeProvider
{
    public static readonly SystemTimeProvider Instance = new();
    private readonly long _startTick = Stopwatch.GetTimestamp();

    public long GetTimestampMs()
    {
        long elapsedTicks = Stopwatch.GetTimestamp() - _startTick;
        return (elapsedTicks * 1000L) / Stopwatch.Frequency;
    }

    public DateTime UtcNow => DateTime.UtcNow;
}

internal static class NativeMethods
{
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    public static extern uint XInputGetState_1_4(uint dwUserIndex, out XINPUT_STATE pState);

    [DllImport("xinput1_3.dll", EntryPoint = "XInputGetState")]
    public static extern uint XInputGetState_1_3(uint dwUserIndex, out XINPUT_STATE pState);

    [DllImport("xinput1_4.dll", EntryPoint = "XInputSetState")]
    public static extern uint XInputSetState_1_4(uint dwUserIndex, ref XINPUT_VIBRATION pVibration);

    [DllImport("xinput1_3.dll", EntryPoint = "XInputSetState")]
    public static extern uint XInputSetState_1_3(uint dwUserIndex, ref XINPUT_VIBRATION pVibration);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    public static extern uint MapVirtualKeyW(uint uCode, uint uMapType);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern int GetWindowTextW(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern int GetWindowTextLengthW(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetWindowsHookExW(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr GetModuleHandleW(string? lpModuleName);
}

public sealed class XInputProvider : IXInputProvider
{
    private bool _preferLegacy;

    public uint GetState(uint userIndex, out XINPUT_STATE state)
    {
        if (!_preferLegacy)
        {
            try
            {
                return NativeMethods.XInputGetState_1_4(userIndex, out state);
            }
            catch (DllNotFoundException)
            {
                _preferLegacy = true;
            }
            catch (EntryPointNotFoundException)
            {
                _preferLegacy = true;
            }
        }

        try
        {
            return NativeMethods.XInputGetState_1_3(userIndex, out state);
        }
        catch
        {
            state = default;
            return NativeConstants.ERROR_DEVICE_NOT_CONNECTED;
        }
    }

    public uint SetState(uint userIndex, ref XINPUT_VIBRATION vibration)
    {
        if (!_preferLegacy)
        {
            try
            {
                return NativeMethods.XInputSetState_1_4(userIndex, ref vibration);
            }
            catch (DllNotFoundException)
            {
                _preferLegacy = true;
            }
            catch (EntryPointNotFoundException)
            {
                _preferLegacy = true;
            }
        }

        try
        {
            return NativeMethods.XInputSetState_1_3(userIndex, ref vibration);
        }
        catch
        {
            return NativeConstants.ERROR_DEVICE_NOT_CONNECTED;
        }
    }
}

public sealed class SendInputDispatcher : IInputDispatcher
{
    public uint SendInputs(INPUT[] inputs)
    {
        if (inputs.Length == 0)
        {
            return 0;
        }

        // Ensure every outgoing mouse/keyboard event carries the 'XBOX' signature.
        for (int i = 0; i < inputs.Length; i++)
        {
            if (inputs[i].type == NativeConstants.INPUT_MOUSE)
            {
                inputs[i].u.mi.dwExtraInfo = NativeConstants.XBoxExtraInfo;
            }
            else if (inputs[i].type == NativeConstants.INPUT_KEYBOARD)
            {
                inputs[i].u.ki.dwExtraInfo = NativeConstants.XBoxExtraInfo;
            }
        }

        return NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    public ushort MapVirtualKey(ushort vk)
    {
        return (ushort)NativeMethods.MapVirtualKeyW(vk, 0);
    }
}

public sealed class Win32WindowProvider : IWindowProvider
{
    private readonly int _currentPid = Environment.ProcessId;

    public int GetCurrentProcessId() => _currentPid;

    public ForegroundWindowInfo GetForegroundWindowInfo()
    {
        try
        {
            IntPtr hwnd = NativeMethods.GetForegroundWindow();
            if (hwnd == IntPtr.Zero)
            {
                return new ForegroundWindowInfo(string.Empty, string.Empty, 0);
            }

            int len = NativeMethods.GetWindowTextLengthW(hwnd);
            string title = string.Empty;
            if (len > 0)
            {
                var sb = new StringBuilder(len + 1);
                if (NativeMethods.GetWindowTextW(hwnd, sb, sb.Capacity) > 0)
                {
                    title = sb.ToString();
                }
            }

            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            string processName = string.Empty;
            if (pid != 0)
            {
                try
                {
                    using var proc = Process.GetProcessById((int)pid);
                    processName = proc.ProcessName;
                }
                catch
                {
                    processName = string.Empty;
                }
            }

            return new ForegroundWindowInfo(title, processName, (int)pid);
        }
        catch
        {
            return new ForegroundWindowInfo(string.Empty, string.Empty, 0);
        }
    }
}
