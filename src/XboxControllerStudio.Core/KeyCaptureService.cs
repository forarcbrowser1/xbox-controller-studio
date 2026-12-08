using System.Diagnostics;
using System.Runtime.InteropServices;

namespace XboxControllerStudio.Core;

public delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

public interface IKeyCaptureHook : IDisposable
{
    bool Install(LowLevelKeyboardProc callback);
    void Uninstall();
}

public sealed class Win32KeyCaptureHook : IKeyCaptureHook
{
    private IntPtr _hookId = IntPtr.Zero;
    private LowLevelKeyboardProc? _pinnedCallback;

    public bool Install(LowLevelKeyboardProc callback)
    {
        Uninstall();
        _pinnedCallback = callback;

        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule;
        IntPtr hMod = curModule != null ? NativeMethods.GetModuleHandleW(curModule.ModuleName) : IntPtr.Zero;
        _hookId = NativeMethods.SetWindowsHookExW(NativeConstants.WH_KEYBOARD_LL, _pinnedCallback, hMod, 0);
        if (_hookId == IntPtr.Zero)
        {
            _pinnedCallback = null;
            return false;
        }

        return true;
    }

    public void Uninstall()
    {
        if (_hookId != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }

        _pinnedCallback = null;
    }

    public IntPtr CallNext(int nCode, IntPtr wParam, IntPtr lParam)
    {
        return NativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        Uninstall();
    }
}

public sealed class KeyCaptureService : IDisposable
{
    public const int DefaultTimeoutMs = 15_000;

    private readonly IKeyCaptureHook _hook;
    private readonly Action<bool> _setCaptureSuspend;
    private readonly ITimeProvider _time;
    private readonly object _sync = new();

    private bool _capturing;
    private string _controlId = string.Empty;
    private string _slot = "shortPress";
    private string? _comboId;
    private long _startedAtMs;
    private bool _ctrlHeld;
    private bool _shiftHeld;
    private bool _altHeld;
    private bool _winHeld;

    public KeyCaptureService(
        IKeyCaptureHook hook,
        Action<bool> setCaptureSuspend,
        ITimeProvider? time = null)
    {
        _hook = hook ?? throw new ArgumentNullException(nameof(hook));
        _setCaptureSuspend = setCaptureSuspend ?? throw new ArgumentNullException(nameof(setCaptureSuspend));
        _time = time ?? SystemTimeProvider.Instance;
    }

    public bool IsCapturing
    {
        get
        {
            lock (_sync)
            {
                return _capturing;
            }
        }
    }

    public event Action<KeyCaptureResult>? CaptureCompleted;

    public bool StartCapture(string controlId, string slot = "shortPress", string? comboId = null)
    {
        lock (_sync)
        {
            if (_capturing)
            {
                _hook.Uninstall();
            }

            _controlId = controlId;
            _slot = slot;
            _comboId = comboId;
            _startedAtMs = _time.GetTimestampMs();
            _ctrlHeld = false;
            _shiftHeld = false;
            _altHeld = false;
            _winHeld = false;
            _capturing = true;
        }

        _setCaptureSuspend(true);
        if (!_hook.Install(HookCallback))
        {
            Cancel();
            return false;
        }

        return true;
    }

    public void CheckTimeout()
    {
        bool timedOut = false;
        lock (_sync)
        {
            if (_capturing && _time.GetTimestampMs() - _startedAtMs >= DefaultTimeoutMs)
            {
                timedOut = true;
            }
        }

        if (timedOut)
        {
            Cancel();
        }
    }

    public void OnHostDeactivated() => Cancel();

    public void Cancel()
    {
        KeyCaptureResult? cancelledResult = null;
        lock (_sync)
        {
            if (!_capturing)
            {
                return;
            }

            _capturing = false;
            _ctrlHeld = _shiftHeld = _altHeld = _winHeld = false;
            cancelledResult = new KeyCaptureResult(_controlId, _slot, _comboId, null, null, Cancelled: true);
        }

        _hook.Uninstall();
        _setCaptureSuspend(false);
        CaptureCompleted?.Invoke(cancelledResult);
    }

    /// <summary>
    /// Processes a low-level keyboard event. Returns (IntPtr)1 when the keystroke is consumed/swallowed,
    /// or IntPtr.Zero when the event should pass through (e.g., simulated SendInput events).
    /// </summary>
    public IntPtr ProcessHookEvent(int nCode, int msg, uint vkCode, uint flags, IntPtr extraInfo)
    {
        if (nCode < 0)
        {
            return IntPtr.Zero;
        }

        // Ignore injected / simulated inputs (LLKHF_INJECTED = 0x10 or 'XBOX' dwExtraInfo).
        if ((flags & NativeConstants.LLKHF_INJECTED) != 0 || extraInfo == NativeConstants.XBoxExtraInfo)
        {
            return IntPtr.Zero;
        }

        KeyCaptureResult? completed = null;
        bool shouldUnhook = false;

        lock (_sync)
        {
            if (!_capturing)
            {
                return IntPtr.Zero;
            }

            if (_time.GetTimestampMs() - _startedAtMs >= DefaultTimeoutMs)
            {
                _capturing = false;
                _ctrlHeld = _shiftHeld = _altHeld = _winHeld = false;
                shouldUnhook = true;
                completed = new KeyCaptureResult(_controlId, _slot, _comboId, null, null, Cancelled: true);
            }
            else
            {
                bool isKeyDown = msg is NativeConstants.WM_KEYDOWN or NativeConstants.WM_SYSKEYDOWN;
                bool isKeyUp = msg is NativeConstants.WM_KEYUP or NativeConstants.WM_SYSKEYUP;

                ushort vk = (ushort)vkCode;
                if (IsCtrlVk(vk))
                {
                    if (isKeyDown) _ctrlHeld = true;
                    else if (isKeyUp) _ctrlHeld = false;
                    return new IntPtr(1);
                }

                if (IsShiftVk(vk))
                {
                    if (isKeyDown) _shiftHeld = true;
                    else if (isKeyUp) _shiftHeld = false;
                    return new IntPtr(1);
                }

                if (IsAltVk(vk))
                {
                    if (isKeyDown) _altHeld = true;
                    else if (isKeyUp) _altHeld = false;
                    return new IntPtr(1);
                }

                if (IsWinVk(vk))
                {
                    if (isKeyDown) _winHeld = true;
                    else if (isKeyUp) _winHeld = false;
                    return new IntPtr(1);
                }

                if (isKeyDown)
                {
                    bool anyModifier = _ctrlHeld || _shiftHeld || _altHeld || _winHeld;
                    if (vk == ActionCatalog.VkEscape && !anyModifier)
                    {
                        _capturing = false;
                        _ctrlHeld = _shiftHeld = _altHeld = _winHeld = false;
                        shouldUnhook = true;
                        completed = new KeyCaptureResult(_controlId, _slot, _comboId, null, null, Cancelled: true);
                    }
                    else if (vk is >= 1 and <= 254)
                    {
                        string actionCode = ActionCatalog.FormatShortcutActionCode(_ctrlHeld, _shiftHeld, _altHeld, _winHeld, vk);
                        string label = ActionCatalog.GetLabel(actionCode);
                        _capturing = false;
                        _ctrlHeld = _shiftHeld = _altHeld = _winHeld = false;
                        shouldUnhook = true;
                        completed = new KeyCaptureResult(_controlId, _slot, _comboId, actionCode, label, Cancelled: false);
                    }
                }
            }
        }

        if (shouldUnhook)
        {
            _hook.Uninstall();
            _setCaptureSuspend(false);
        }

        if (completed != null)
        {
            CaptureCompleted?.Invoke(completed);
        }

        // Swallow all non-injected keyboard events while capturing.
        return new IntPtr(1);
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0 || lParam == IntPtr.Zero)
        {
            return _hook is Win32KeyCaptureHook winHook
                ? winHook.CallNext(nCode, wParam, lParam)
                : IntPtr.Zero;
        }

        var info = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
        IntPtr result = ProcessHookEvent(nCode, wParam.ToInt32(), info.vkCode, info.flags, info.dwExtraInfo);
        if (result != IntPtr.Zero)
        {
            return result;
        }

        return _hook is Win32KeyCaptureHook wh
            ? wh.CallNext(nCode, wParam, lParam)
            : IntPtr.Zero;
    }

    private static bool IsCtrlVk(ushort vk) => vk is 0x11 or 0xA2 or 0xA3;
    private static bool IsShiftVk(ushort vk) => vk is 0x10 or 0xA0 or 0xA1;
    private static bool IsAltVk(ushort vk) => vk is 0x12 or 0xA4 or 0xA5;
    private static bool IsWinVk(ushort vk) => vk is 0x5B or 0x5C;

    public void Dispose()
    {
        Cancel();
        _hook.Dispose();
    }
}
