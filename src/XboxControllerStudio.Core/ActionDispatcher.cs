namespace XboxControllerStudio.Core;

public sealed class ActionDispatcher
{
    private readonly IInputDispatcher _dispatcher;
    private readonly DiagnosticsTracker _diagnostics;
    private readonly HashSet<ushort> _heldKeys = new();
    private bool _leftHeld;
    private bool _rightHeld;
    private bool _middleHeld;

    public ActionDispatcher(IInputDispatcher dispatcher, DiagnosticsTracker diagnostics)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
    }

    public int HeldOsInputsCount =>
        _heldKeys.Count + (_leftHeld ? 1 : 0) + (_rightHeld ? 1 : 0) + (_middleHeld ? 1 : 0);

    public IReadOnlyCollection<ushort> HeldKeys => _heldKeys;
    public bool LeftMouseHeld => _leftHeld;
    public bool RightMouseHeld => _rightHeld;
    public bool MiddleMouseHeld => _middleHeld;

    public void SyncHeldState(bool wantLeft, bool wantRight, bool wantMiddle, IReadOnlySet<ushort> desiredKeys)
    {
        var batch = new List<INPUT>();

        if (wantLeft != _leftHeld)
        {
            batch.Add(CreateMouseInput(wantLeft ? NativeConstants.MOUSEEVENTF_LEFTDOWN : NativeConstants.MOUSEEVENTF_LEFTUP));
            _leftHeld = wantLeft;
        }

        if (wantRight != _rightHeld)
        {
            batch.Add(CreateMouseInput(wantRight ? NativeConstants.MOUSEEVENTF_RIGHTDOWN : NativeConstants.MOUSEEVENTF_RIGHTUP));
            _rightHeld = wantRight;
        }

        if (wantMiddle != _middleHeld)
        {
            batch.Add(CreateMouseInput(wantMiddle ? NativeConstants.MOUSEEVENTF_MIDDLEDOWN : NativeConstants.MOUSEEVENTF_MIDDLEUP));
            _middleHeld = wantMiddle;
        }

        foreach (ushort vk in desiredKeys)
        {
            if (!_heldKeys.Contains(vk))
            {
                batch.Add(CreateKeyInput(vk, pressed: true));
            }
        }

        foreach (ushort vk in _heldKeys)
        {
            if (!desiredKeys.Contains(vk))
            {
                batch.Add(CreateKeyInput(vk, pressed: false));
            }
        }

        _heldKeys.Clear();
        foreach (ushort vk in desiredKeys)
        {
            _heldKeys.Add(vk);
        }

        if (batch.Count > 0)
        {
            DispatchBatch(batch.ToArray());
        }
    }

    public void ReleaseAll()
    {
        var batch = new List<INPUT>();

        foreach (ushort vk in _heldKeys)
        {
            batch.Add(CreateKeyInput(vk, pressed: false));
        }

        _heldKeys.Clear();

        if (_leftHeld)
        {
            batch.Add(CreateMouseInput(NativeConstants.MOUSEEVENTF_LEFTUP));
            _leftHeld = false;
        }

        if (_rightHeld)
        {
            batch.Add(CreateMouseInput(NativeConstants.MOUSEEVENTF_RIGHTUP));
            _rightHeld = false;
        }

        if (_middleHeld)
        {
            batch.Add(CreateMouseInput(NativeConstants.MOUSEEVENTF_MIDDLEUP));
            _middleHeld = false;
        }

        if (batch.Count > 0)
        {
            DispatchBatch(batch.ToArray());
        }
    }

    public void SendMouseMove(int dx, int dy)
    {
        if (dx == 0 && dy == 0)
        {
            return;
        }

        DispatchBatch(new[] { CreateMouseInput(NativeConstants.MOUSEEVENTF_MOVE, dx, dy) });
    }

    public void SendWheel(bool vertical, int delta)
    {
        if (delta == 0)
        {
            return;
        }

        uint flag = vertical ? NativeConstants.MOUSEEVENTF_WHEEL : NativeConstants.MOUSEEVENTF_HWHEEL;
        DispatchBatch(new[] { CreateMouseInput(flag, 0, 0, delta) });
    }

    public void TriggerOneShot(string actionCode)
    {
        if (string.Equals(actionCode, "left_double_click", StringComparison.Ordinal))
        {
            DispatchBatch(new[]
            {
                CreateMouseInput(NativeConstants.MOUSEEVENTF_LEFTDOWN),
                CreateMouseInput(NativeConstants.MOUSEEVENTF_LEFTUP),
                CreateMouseInput(NativeConstants.MOUSEEVENTF_LEFTDOWN),
                CreateMouseInput(NativeConstants.MOUSEEVENTF_LEFTUP)
            });
            return;
        }

        if (actionCode.StartsWith("shortcut:", StringComparison.Ordinal) &&
            ActionCatalog.TryParseShortcut(actionCode, out var parsed))
        {
            var inputs = new List<INPUT>(parsed.Modifiers.Length * 2 + 2);

            // 1. Modifiers down in canonical order (CTRL -> SHIFT -> ALT -> WIN)
            foreach (ushort mod in parsed.Modifiers)
            {
                inputs.Add(CreateKeyInput(mod, pressed: true));
            }

            // 2. Primary key down
            inputs.Add(CreateKeyInput(parsed.PrimaryKey, pressed: true));

            // 3. Primary key up
            inputs.Add(CreateKeyInput(parsed.PrimaryKey, pressed: false));

            // 4. Modifiers up in reverse order (WIN -> ALT -> SHIFT -> CTRL)
            for (int i = parsed.Modifiers.Length - 1; i >= 0; i--)
            {
                inputs.Add(CreateKeyInput(parsed.Modifiers[i], pressed: false));
            }

            DispatchBatch(inputs.ToArray());
        }
    }

    public INPUT CreateMouseInput(uint flags, int dx = 0, int dy = 0, int wheelDelta = 0)
    {
        return new INPUT
        {
            type = NativeConstants.INPUT_MOUSE,
            u = new INPUT_UNION
            {
                mi = new MOUSEINPUT
                {
                    dx = dx,
                    dy = dy,
                    mouseData = unchecked((uint)wheelDelta),
                    dwFlags = flags,
                    time = 0,
                    dwExtraInfo = NativeConstants.XBoxExtraInfo
                }
            }
        };
    }

    public INPUT CreateKeyInput(ushort vk, bool pressed)
    {
        uint flags = pressed ? 0u : NativeConstants.KEYEVENTF_KEYUP;
        if (ActionCatalog.IsExtendedVk(vk))
        {
            flags |= NativeConstants.KEYEVENTF_EXTENDEDKEY;
        }

        ushort scan = _dispatcher.MapVirtualKey(vk);
        return new INPUT
        {
            type = NativeConstants.INPUT_KEYBOARD,
            u = new INPUT_UNION
            {
                ki = new KEYBDINPUT
                {
                    wVk = vk,
                    wScan = scan,
                    dwFlags = flags,
                    time = 0,
                    dwExtraInfo = NativeConstants.XBoxExtraInfo
                }
            }
        };
    }

    private void DispatchBatch(INPUT[] inputs)
    {
        _dispatcher.SendInputs(inputs);
        _diagnostics.IncrementSendInputCalls(inputs.Length);
    }
}
