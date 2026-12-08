namespace XboxControllerStudio.Core;

public sealed class MapperEngine
{
    private const long ButtonWheelRepeatMs = 80;
    private const long DisambiguatedPulseMs = 40;

    private enum ButtonPhase
    {
        Idle = 0,
        PendingChordArm = 1,
        Active = 2,
        ComboSuppressed = 3
    }

    private sealed class ButtonState
    {
        public ButtonPhase Phase;
        public long ArmStartMs;
        public long PressStartMs;
        public bool ShortFired;
        public bool LongFired;
        public bool PendingTap;
        public long PendingTapAtMs;
        public bool LatchedOnConnect;
    }

    private sealed class TimedHoldPulse
    {
        public required string ActionCode;
        public long ExpiresAtMs;
    }

    private readonly IXInputProvider _xinput;
    private readonly ActionDispatcher _dispatcher;
    private readonly DiagnosticsTracker _diagnostics;
    private readonly ITimeProvider _time;
    private readonly WindowAutoSwitchService? _windowAutoSwitch;
    private readonly object _sync = new();

    private readonly Dictionary<string, ButtonState> _buttonStates = new(StringComparer.Ordinal);
    private readonly HashSet<string> _activeCombos = new(StringComparer.Ordinal);
    private readonly List<TimedHoldPulse> _activePulses = new();

    private Profile _profile;
    private StudioSettings _settings;
    private Func<IReadOnlyList<Profile>>? _profilesProvider;
    private Func<string, Profile?>? _switchProfileCallback;
    private Func<int, Profile?>? _cycleProfileCallback;

    private bool _paused;
    private bool _captureSuspend;
    private double _remX;
    private double _remY;
    private long _lastButtonWheelMs = long.MinValue;
    private long _lastStickVScrollMs = long.MinValue;
    private long _lastStickHScrollMs = long.MinValue;

    // Polling Hz measurement
    private long _hzWindowStartMs = long.MinValue;
    private int _hzWindowTicks;
    private double _pollingHz;

    public MapperEngine(
        IXInputProvider xinput,
        ActionDispatcher dispatcher,
        DiagnosticsTracker diagnostics,
        Profile profile,
        StudioSettings settings,
        ITimeProvider? time = null,
        WindowAutoSwitchService? windowAutoSwitch = null)
    {
        _xinput = xinput ?? throw new ArgumentNullException(nameof(xinput));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
        _profile = ProfileStore.ValidateAndNormalizeProfile(profile ?? throw new ArgumentNullException(nameof(profile)));
        _settings = ProfileStore.ValidateAndNormalizeSettings(settings ?? throw new ArgumentNullException(nameof(settings)));
        _time = time ?? SystemTimeProvider.Instance;
        _windowAutoSwitch = windowAutoSwitch;

        foreach (string id in ControlIds.All)
        {
            _buttonStates[id] = new ButtonState();
        }
    }

    public bool Connected { get; private set; }
    public XINPUT_GAMEPAD LastGamepad { get; private set; }
    public uint LastPacketNumber { get; private set; }
    public double PollingHz => _pollingHz;

    public bool Paused
    {
        get
        {
            lock (_sync)
            {
                return _paused;
            }
        }
        set
        {
            lock (_sync)
            {
                if (_paused != value)
                {
                    _paused = value;
                    if (_paused)
                    {
                        ReleaseAndResetStateLocked();
                    }
                }
            }

            PausedChanged?.Invoke(value);
        }
    }

    public bool CaptureSuspend
    {
        get
        {
            lock (_sync)
            {
                return _captureSuspend;
            }
        }
        set
        {
            lock (_sync)
            {
                if (_captureSuspend != value)
                {
                    _captureSuspend = value;
                    if (_captureSuspend)
                    {
                        ReleaseAndResetStateLocked();
                    }
                }
            }
        }
    }

    public event Action<bool>? PausedChanged;

    public void ConfigureProfileHooks(
        Func<IReadOnlyList<Profile>> profilesProvider,
        Func<string, Profile?> switchProfileCallback,
        Func<int, Profile?> cycleProfileCallback)
    {
        lock (_sync)
        {
            _profilesProvider = profilesProvider;
            _switchProfileCallback = switchProfileCallback;
            _cycleProfileCallback = cycleProfileCallback;
        }
    }

    public void UpdateConfiguration(Profile profile, StudioSettings settings, bool releaseHeld = false)
    {
        lock (_sync)
        {
            _profile = ProfileStore.ValidateAndNormalizeProfile(profile);
            _settings = ProfileStore.ValidateAndNormalizeSettings(settings);
            if (releaseHeld)
            {
                ReleaseAndResetStateLocked();
            }
        }
    }

    public void ReleaseAll()
    {
        lock (_sync)
        {
            ReleaseAndResetStateLocked();
        }
    }

    public static void NormalizeStick(
        short sx,
        short sy,
        int deadzone,
        double curve,
        bool invertY,
        out double nx,
        out double ny)
    {
        double y = invertY ? -(double)sy : sy;
        double x = sx;
        double mag = Math.Sqrt(x * x + y * y);
        if (mag <= deadzone)
        {
            nx = 0;
            ny = 0;
            return;
        }

        double denom = Math.Max(1.0, 32767.0 - deadzone);
        double norm = Math.Min(1.0, (mag - deadzone) / denom);
        double curved = Math.Pow(norm, Math.Clamp(curve, 1.0, 3.0));
        nx = (x / mag) * curved;
        ny = (y / mag) * curved;
    }

    public TelemetrySnapshot Tick()
    {
        long nowMs = _time.GetTimestampMs();
        UpdatePollingHz(nowMs);

        Profile activeProfile;
        StudioSettings settings;
        lock (_sync)
        {
            activeProfile = _profile;
            settings = _settings;
        }

        uint slot = (uint)Math.Clamp(settings.ControllerSlot, 0, 3);
        _diagnostics.IncrementXInputCalls();
        uint rc = _xinput.GetState(slot, out XINPUT_STATE state);

        if (rc != NativeConstants.ERROR_SUCCESS)
        {
            lock (_sync)
            {
                if (Connected)
                {
                    ReleaseAndResetStateLocked();
                    _diagnostics.IncrementDisconnectCount();
                    _diagnostics.Record("Disconnected", $"Controller slot {slot} disconnected (code {rc}).");
                }

                Connected = false;
                LastGamepad = default;
                LastPacketNumber = 0;
            }

            return new TelemetrySnapshot(
                Connected: false,
                Slot: (int)slot,
                Paused: _paused,
                PacketNumber: 0,
                PollingHz: _pollingHz,
                ActiveControls: Array.Empty<string>(),
                ActiveCombos: Array.Empty<string>(),
                Triggers: new TriggerReadout(0, 0),
                Sticks: new StickReadout(0, 0, 0, 0, 0, 0, 0, 0),
                ActiveWindow: _windowAutoSwitch?.LastWindow ?? new ForegroundWindowInfo(string.Empty, string.Empty, 0),
                AutoSwitchedProfileId: null,
                HeldOsInputs: _dispatcher.HeldOsInputsCount);
        }

        var gp = state.Gamepad;
        var rawActive = ExtractActiveControls(gp, settings.TriggerThreshold);

        string? autoSwitchedProfileId = null;
        ForegroundWindowInfo activeWindow = _windowAutoSwitch?.LastWindow ?? new ForegroundWindowInfo(string.Empty, string.Empty, 0);

        if (_windowAutoSwitch != null && _profilesProvider != null)
        {
            activeWindow = _windowAutoSwitch.Poll(settings, _profilesProvider(), out string? matchedId);
            if (!string.IsNullOrEmpty(matchedId) && _switchProfileCallback != null)
            {
                var switched = _switchProfileCallback(matchedId);
                if (switched != null)
                {
                    autoSwitchedProfileId = switched.Id;
                    lock (_sync)
                    {
                        _profile = ProfileStore.ValidateAndNormalizeProfile(switched);
                        _settings.ActiveProfileId = switched.Id;
                        activeProfile = _profile;
                        ReleaseAndResetStateLocked();
                        foreach (string id in rawActive)
                        {
                            _buttonStates[id].LatchedOnConnect = true;
                        }
                    }

                    _diagnostics.Record("AutoSwitch", $"Auto-switched profile to '{switched.Name}' for '{activeWindow.Title}'.");
                }
            }
        }

        bool justConnected = false;
        lock (_sync)
        {
            if (!Connected)
            {
                Connected = true;
                justConnected = true;
                ResetStateMachinesLocked();
                // Latch any controls already held at plug-in time so reconnect does not emit false edges/holds.
                foreach (string id in rawActive)
                {
                    _buttonStates[id].LatchedOnConnect = true;
                }

                _diagnostics.Record("Connected", $"Controller connected on slot {slot}.");
            }

            LastGamepad = gp;
            LastPacketNumber = state.dwPacketNumber;
        }

        NormalizeStick(gp.sThumbLX, gp.sThumbLY, activeProfile.LeftDeadzone, activeProfile.LeftStickCurve, activeProfile.InvertLeftY, out double lxNorm, out double lyNorm);
        NormalizeStick(gp.sThumbRX, gp.sThumbRY, activeProfile.RightDeadzone, activeProfile.RightStickCurve, activeProfile.InvertRightY, out double rxNorm, out double ryNorm);

        IReadOnlyList<string> activeCombosSnapshot = Array.Empty<string>();
        bool togglePauseRequested = false;
        int profileCycleDelta = 0;

        lock (_sync)
        {
            // Clear connect-latch once control is physically released.
            foreach (string id in ControlIds.All)
            {
                if (_buttonStates[id].LatchedOnConnect && !rawActive.Contains(id))
                {
                    _buttonStates[id].LatchedOnConnect = false;
                }
            }

            if (_captureSuspend)
            {
                // Suspend OS dispatch during key capture while preserving telemetry.
                activeCombosSnapshot = Array.Empty<string>();
            }
            else if (!justConnected)
            {
                var unlatchedActive = new HashSet<string>(StringComparer.Ordinal);
                foreach (string id in rawActive)
                {
                    if (!_buttonStates[id].LatchedOnConnect)
                    {
                        unlatchedActive.Add(id);
                    }
                }

                var desiredKeys = new HashSet<ushort>();
                bool wantLeft = false, wantRight = false, wantMiddle = false;
                bool wantWheelUp = false, wantWheelDown = false, wantWheelLeft = false, wantWheelRight = false;

                var holdActions = new List<string>();
                var oneShotActions = new List<string>();

                EvaluateCombosAndButtonsLocked(
                    nowMs,
                    activeProfile,
                    settings,
                    unlatchedActive,
                    holdActions,
                    oneShotActions);

                activeCombosSnapshot = _activeCombos.ToArray();

                // Studio / system actions run on edge even when paused (so START unpauses).
                foreach (string oneShot in oneShotActions)
                {
                    if (string.Equals(oneShot, "toggle_pause", StringComparison.Ordinal))
                    {
                        togglePauseRequested = true;
                    }
                    else if (string.Equals(oneShot, "profile_next", StringComparison.Ordinal))
                    {
                        profileCycleDelta += 1;
                    }
                    else if (string.Equals(oneShot, "profile_prev", StringComparison.Ordinal))
                    {
                        profileCycleDelta -= 1;
                    }
                }

                if (togglePauseRequested)
                {
                    _paused = !_paused;
                    if (_paused)
                    {
                        ReleaseAndResetStateLocked();
                    }
                }

                if (!_paused)
                {
                    // Dispatch non-studio one-shots.
                    foreach (string oneShot in oneShotActions)
                    {
                        if (oneShot is not ("toggle_pause" or "profile_next" or "profile_prev"))
                        {
                            _dispatcher.TriggerOneShot(oneShot);
                        }
                    }

                    // Process sticks.
                    bool stickWheelUp = false, stickWheelDown = false, stickWheelLeft = false, stickWheelRight = false;
                    ProcessStickLocked(
                        activeProfile.LeftStickMode,
                        gp.sThumbLX,
                        gp.sThumbLY,
                        activeProfile.LeftDeadzone,
                        activeProfile.LeftStickCurve,
                        activeProfile.InvertLeftY,
                        activeProfile.CursorSpeed,
                        desiredKeys,
                        nowMs,
                        ref stickWheelUp,
                        ref stickWheelDown,
                        ref stickWheelLeft,
                        ref stickWheelRight);

                    ProcessStickLocked(
                        activeProfile.RightStickMode,
                        gp.sThumbRX,
                        gp.sThumbRY,
                        activeProfile.RightDeadzone,
                        activeProfile.RightStickCurve,
                        activeProfile.InvertRightY,
                        activeProfile.CursorSpeed,
                        desiredKeys,
                        nowMs,
                        ref stickWheelUp,
                        ref stickWheelDown,
                        ref stickWheelLeft,
                        ref stickWheelRight);

                    // Collect active hold actions (including timed 40ms pulses).
                    for (int i = _activePulses.Count - 1; i >= 0; i--)
                    {
                        if (nowMs < _activePulses[i].ExpiresAtMs)
                        {
                            holdActions.Add(_activePulses[i].ActionCode);
                        }
                        else
                        {
                            _activePulses.RemoveAt(i);
                        }
                    }

                    foreach (string action in holdActions)
                    {
                        ApplyHoldAction(
                            action,
                            desiredKeys,
                            ref wantLeft,
                            ref wantRight,
                            ref wantMiddle,
                            ref wantWheelUp,
                            ref wantWheelDown,
                            ref wantWheelLeft,
                            ref wantWheelRight);
                    }

                    _dispatcher.SyncHeldState(wantLeft, wantRight, wantMiddle, desiredKeys);

                    // Button wheel actions are throttled at 80ms.
                    if ((wantWheelUp || wantWheelDown || wantWheelLeft || wantWheelRight) &&
                        (_lastButtonWheelMs == long.MinValue || nowMs - _lastButtonWheelMs >= ButtonWheelRepeatMs))
                    {
                        if (wantWheelUp) _dispatcher.SendWheel(vertical: true, 120);
                        else if (wantWheelDown) _dispatcher.SendWheel(vertical: true, -120);

                        if (wantWheelRight) _dispatcher.SendWheel(vertical: false, 120);
                        else if (wantWheelLeft) _dispatcher.SendWheel(vertical: false, -120);

                        _lastButtonWheelMs = nowMs;
                    }

                    // Stick scroll mode uses deflection-scaled interval (140ms slow -> 40ms fast).
                    if (stickWheelUp || stickWheelDown)
                    {
                        double yMag = Math.Max(
                            activeProfile.LeftStickMode == "scroll" ? Math.Abs(lyNorm) : 0.0,
                            activeProfile.RightStickMode == "scroll" ? Math.Abs(ryNorm) : 0.0);
                        long interval = 140L - (long)Math.Round(Math.Clamp(yMag, 0.0, 1.0) * 100.0);
                        if (_lastStickVScrollMs == long.MinValue || nowMs - _lastStickVScrollMs >= interval)
                        {
                            _dispatcher.SendWheel(vertical: true, stickWheelUp ? 120 : -120);
                            _lastStickVScrollMs = nowMs;
                        }
                    }

                    if (stickWheelLeft || stickWheelRight)
                    {
                        double xMag = Math.Max(
                            activeProfile.LeftStickMode == "scroll" ? Math.Abs(lxNorm) : 0.0,
                            activeProfile.RightStickMode == "scroll" ? Math.Abs(rxNorm) : 0.0);
                        long interval = 140L - (long)Math.Round(Math.Clamp(xMag, 0.0, 1.0) * 100.0);
                        if (_lastStickHScrollMs == long.MinValue || nowMs - _lastStickHScrollMs >= interval)
                        {
                            _dispatcher.SendWheel(vertical: false, stickWheelRight ? 120 : -120);
                            _lastStickHScrollMs = nowMs;
                        }
                    }
                }
            }
        }

        if (togglePauseRequested)
        {
            PausedChanged?.Invoke(_paused);
        }

        if (profileCycleDelta != 0 && _cycleProfileCallback != null)
        {
            var cycled = _cycleProfileCallback(profileCycleDelta);
            if (cycled != null)
            {
                autoSwitchedProfileId = cycled.Id;
                lock (_sync)
                {
                    _profile = ProfileStore.ValidateAndNormalizeProfile(cycled);
                    _settings.ActiveProfileId = cycled.Id;
                    ReleaseAndResetStateLocked();
                    foreach (string id in rawActive)
                    {
                        _buttonStates[id].LatchedOnConnect = true;
                    }
                }

                _diagnostics.Record("ProfileSwitched", $"Switched to profile '{cycled.Name}'.");
            }
        }

        return new TelemetrySnapshot(
            Connected: true,
            Slot: (int)slot,
            Paused: _paused,
            PacketNumber: state.dwPacketNumber,
            PollingHz: _pollingHz,
            ActiveControls: rawActive.OrderBy(x => x, StringComparer.Ordinal).ToArray(),
            ActiveCombos: activeCombosSnapshot,
            Triggers: new TriggerReadout(gp.bLeftTrigger, gp.bRightTrigger),
            Sticks: new StickReadout(gp.sThumbLX, gp.sThumbLY, gp.sThumbRX, gp.sThumbRY, lxNorm, lyNorm, rxNorm, ryNorm),
            ActiveWindow: activeWindow,
            AutoSwitchedProfileId: autoSwitchedProfileId,
            HeldOsInputs: _dispatcher.HeldOsInputsCount);
    }

    private void EvaluateCombosAndButtonsLocked(
        long nowMs,
        Profile profile,
        StudioSettings settings,
        HashSet<string> active,
        List<string> holdActions,
        List<string> oneShotActions)
    {
        var enabledCombos = profile.Combos
            .Where(c => c.Enabled && c.Buttons.Length >= 2 && ActionCatalog.Classify(c.Action) != ActionActivationKind.None)
            .OrderByDescending(c => c.Buttons.Length)
            .ToList();

        var comboParticipants = new HashSet<string>(StringComparer.Ordinal);
        foreach (var combo in enabledCombos)
        {
            foreach (string b in combo.Buttons)
            {
                comboParticipants.Add(b);
            }
        }

        // 1. Continue combos that were already active and still have all constituent buttons pressed.
        var stillActiveCombos = new HashSet<string>(StringComparer.Ordinal);
        var consumedByActiveCombo = new HashSet<string>(StringComparer.Ordinal);

        foreach (var combo in enabledCombos)
        {
            if (!_activeCombos.Contains(combo.Id))
            {
                continue;
            }

            if (combo.Buttons.All(active.Contains))
            {
                stillActiveCombos.Add(combo.Id);
                foreach (string b in combo.Buttons)
                {
                    consumedByActiveCombo.Add(b);
                }

                if (ActionCatalog.Classify(combo.Action) == ActionActivationKind.HoldCapable)
                {
                    holdActions.Add(combo.Action);
                }
            }
        }

        // 2. Activate any new combo whose buttons are all pressed and not suppressed/already active in single mode.
        foreach (var combo in enabledCombos)
        {
            if (stillActiveCombos.Contains(combo.Id))
            {
                continue;
            }

            bool allPressed = combo.Buttons.All(b =>
                active.Contains(b) &&
                !consumedByActiveCombo.Contains(b) &&
                _buttonStates[b].Phase != ButtonPhase.ComboSuppressed &&
                _buttonStates[b].Phase != ButtonPhase.Active);

            if (!allPressed)
            {
                continue;
            }

            stillActiveCombos.Add(combo.Id);
            foreach (string b in combo.Buttons)
            {
                consumedByActiveCombo.Add(b);
                var st = _buttonStates[b];
                st.Phase = ButtonPhase.ComboSuppressed;
                st.PendingTap = false;
                st.ShortFired = false;
                st.LongFired = false;
            }

            var kind = ActionCatalog.Classify(combo.Action);
            if (kind == ActionActivationKind.HoldCapable)
            {
                holdActions.Add(combo.Action);
            }
            else if (kind == ActionActivationKind.EdgeOneShot)
            {
                oneShotActions.Add(combo.Action);
            }
        }

        _activeCombos.Clear();
        foreach (string id in stillActiveCombos)
        {
            _activeCombos.Add(id);
        }

        // 3. Evaluate per-button state machines.
        int chordArmingMs = Math.Clamp(settings.ChordArmingMs, 0, 150);

        foreach (string controlId in ControlIds.All)
        {
            var st = _buttonStates[controlId];
            bool isPressed = active.Contains(controlId);
            profile.Bindings.TryGetValue(controlId, out ButtonBinding? binding);
            binding ??= new ButtonBinding();

            if (st.Phase == ButtonPhase.ComboSuppressed)
            {
                if (!isPressed)
                {
                    st.Phase = ButtonPhase.Idle;
                    st.ShortFired = false;
                    st.LongFired = false;
                    st.PendingTap = false;
                }

                continue;
            }

            // Expire pending double-press timeout while idle.
            if (st.Phase == ButtonPhase.Idle && !isPressed && st.PendingTap &&
                nowMs - st.PendingTapAtMs > settings.DoublePressMs)
            {
                st.PendingTap = false;
                DispatchDisambiguatedAction(binding.ShortPress, nowMs, holdActions, oneShotActions);
            }

            if (st.Phase == ButtonPhase.Idle && isPressed)
            {
                if (comboParticipants.Contains(controlId) && chordArmingMs > 0)
                {
                    st.Phase = ButtonPhase.PendingChordArm;
                    st.ArmStartMs = nowMs;
                    st.PressStartMs = nowMs;
                    st.ShortFired = false;
                    st.LongFired = false;
                    continue;
                }

                st.Phase = ButtonPhase.Active;
                st.PressStartMs = nowMs;
                st.ShortFired = false;
                st.LongFired = false;
            }

            if (st.Phase == ButtonPhase.PendingChordArm)
            {
                if (!isPressed)
                {
                    // Quick tap released before chordArmingMs expired: promote & process tap release cleanly.
                    st.Phase = ButtonPhase.Idle;
                    ProcessSingleRelease(binding, st, nowMs, settings, holdActions, oneShotActions);
                    continue;
                }

                if (nowMs - st.ArmStartMs >= chordArmingMs)
                {
                    st.Phase = ButtonPhase.Active;
                    st.PressStartMs = st.ArmStartMs;
                }
                else
                {
                    continue;
                }
            }

            if (st.Phase == ButtonPhase.Active)
            {
                bool hasLong = ActionCatalog.Classify(binding.LongPress) != ActionActivationKind.None;
                bool hasDouble = ActionCatalog.Classify(binding.DoublePress) != ActionActivationKind.None;
                bool fastPath = !hasLong && !hasDouble;

                if (isPressed)
                {
                    if (fastPath)
                    {
                        var kind = ActionCatalog.Classify(binding.ShortPress);
                        if (kind == ActionActivationKind.HoldCapable)
                        {
                            holdActions.Add(binding.ShortPress);
                        }
                        else if (kind == ActionActivationKind.EdgeOneShot && !st.ShortFired)
                        {
                            st.ShortFired = true;
                            oneShotActions.Add(binding.ShortPress);
                        }
                    }
                    else
                    {
                        if (!st.LongFired && hasLong && nowMs - st.PressStartMs >= settings.LongPressMs)
                        {
                            st.LongFired = true;
                            st.PendingTap = false;
                            var longKind = ActionCatalog.Classify(binding.LongPress);
                            if (longKind == ActionActivationKind.HoldCapable)
                            {
                                holdActions.Add(binding.LongPress);
                            }
                            else if (longKind == ActionActivationKind.EdgeOneShot)
                            {
                                oneShotActions.Add(binding.LongPress);
                            }
                        }
                        else if (st.LongFired && ActionCatalog.Classify(binding.LongPress) == ActionActivationKind.HoldCapable)
                        {
                            holdActions.Add(binding.LongPress);
                        }
                    }
                }
                else
                {
                    st.Phase = ButtonPhase.Idle;
                    if (!fastPath && !st.LongFired)
                    {
                        ProcessSingleRelease(binding, st, nowMs, settings, holdActions, oneShotActions);
                    }

                    st.ShortFired = false;
                    st.LongFired = false;
                }
            }
        }
    }

    private void ProcessSingleRelease(
        ButtonBinding binding,
        ButtonState st,
        long nowMs,
        StudioSettings settings,
        List<string> holdActions,
        List<string> oneShotActions)
    {
        bool hasDouble = ActionCatalog.Classify(binding.DoublePress) != ActionActivationKind.None;
        if (!hasDouble)
        {
            DispatchDisambiguatedAction(binding.ShortPress, nowMs, holdActions, oneShotActions);
            return;
        }

        if (st.PendingTap && nowMs - st.PendingTapAtMs <= settings.DoublePressMs)
        {
            st.PendingTap = false;
            DispatchDisambiguatedAction(binding.DoublePress, nowMs, holdActions, oneShotActions);
        }
        else
        {
            st.PendingTap = true;
            st.PendingTapAtMs = nowMs;
        }
    }

    private void DispatchDisambiguatedAction(
        string actionCode,
        long nowMs,
        List<string> holdActions,
        List<string> oneShotActions)
    {
        var kind = ActionCatalog.Classify(actionCode);
        if (kind == ActionActivationKind.HoldCapable)
        {
            holdActions.Add(actionCode);
            _activePulses.Add(new TimedHoldPulse
            {
                ActionCode = actionCode,
                ExpiresAtMs = nowMs + DisambiguatedPulseMs
            });
        }
        else if (kind == ActionActivationKind.EdgeOneShot)
        {
            oneShotActions.Add(actionCode);
        }
    }

    private void ProcessStickLocked(
        string mode,
        short sx,
        short sy,
        int deadzone,
        double curve,
        bool invertY,
        double cursorSpeed,
        HashSet<ushort> desiredKeys,
        long nowMs,
        ref bool wheelUp,
        ref bool wheelDown,
        ref bool wheelLeft,
        ref bool wheelRight)
    {
        double effectiveY = invertY ? -(double)sy : sy;

        switch (mode)
        {
            case "mouse":
            {
                NormalizeStick(sx, sy, deadzone, curve, invertY, out double nx, out double ny);
                if (nx != 0 || ny != 0)
                {
                    _remX += nx * cursorSpeed;
                    _remY -= ny * cursorSpeed;
                    int dx = (int)_remX;
                    int dy = (int)_remY;
                    _remX -= dx;
                    _remY -= dy;
                    if (dx != 0 || dy != 0)
                    {
                        _dispatcher.SendMouseMove(dx, dy);
                    }
                }
                break;
            }
            case "arrows":
            {
                if (effectiveY > deadzone) desiredKeys.Add(0x26);       // VK_UP
                else if (effectiveY < -deadzone) desiredKeys.Add(0x28); // VK_DOWN
                if (sx < -deadzone) desiredKeys.Add(0x25);              // VK_LEFT
                else if (sx > deadzone) desiredKeys.Add(0x27);          // VK_RIGHT
                break;
            }
            case "wasd":
            {
                if (effectiveY > deadzone) desiredKeys.Add(0x57);       // W
                else if (effectiveY < -deadzone) desiredKeys.Add(0x53); // S
                if (sx < -deadzone) desiredKeys.Add(0x41);              // A
                else if (sx > deadzone) desiredKeys.Add(0x44);          // D
                break;
            }
            case "scroll":
            {
                if (effectiveY > deadzone) wheelUp = true;
                else if (effectiveY < -deadzone) wheelDown = true;

                if (sx < -deadzone) wheelLeft = true;
                else if (sx > deadzone) wheelRight = true;
                break;
            }
        }

        _ = nowMs;
    }

    private static void ApplyHoldAction(
        string action,
        HashSet<ushort> desiredKeys,
        ref bool wantLeft,
        ref bool wantRight,
        ref bool wantMiddle,
        ref bool wantWheelUp,
        ref bool wantWheelDown,
        ref bool wantWheelLeft,
        ref bool wantWheelRight)
    {
        switch (action)
        {
            case "left_click":
                wantLeft = true;
                break;
            case "right_click":
                wantRight = true;
                break;
            case "middle_click":
                wantMiddle = true;
                break;
            case "ctrl_left_drag":
                wantLeft = true;
                desiredKeys.Add(ActionCatalog.VkControl);
                break;
            case "shift_left_drag":
                wantLeft = true;
                desiredKeys.Add(ActionCatalog.VkShift);
                break;
            case "wheel_up":
                wantWheelUp = true;
                break;
            case "wheel_down":
                wantWheelDown = true;
                break;
            case "wheel_left":
                wantWheelLeft = true;
                break;
            case "wheel_right":
                wantWheelRight = true;
                break;
            default:
                if (action.StartsWith("key:", StringComparison.Ordinal) &&
                    ActionCatalog.TryResolveVk(action[4..], out ushort vk))
                {
                    desiredKeys.Add(vk);
                }
                break;
        }
    }

    private static HashSet<string> ExtractActiveControls(XINPUT_GAMEPAD gp, int triggerThreshold)
    {
        var active = new HashSet<string>(StringComparer.Ordinal);
        foreach (var kv in ControlIds.ButtonMasks)
        {
            if ((gp.wButtons & kv.Value) != 0)
            {
                active.Add(kv.Key);
            }
        }

        int threshold = Math.Clamp(triggerThreshold, 1, 254);
        if (gp.bLeftTrigger > threshold) active.Add(ControlIds.LT);
        if (gp.bRightTrigger > threshold) active.Add(ControlIds.RT);
        return active;
    }

    private void ReleaseAndResetStateLocked()
    {
        _dispatcher.ReleaseAll();
        ResetStateMachinesLocked();
    }

    private void ResetStateMachinesLocked()
    {
        _remX = 0;
        _remY = 0;
        _activeCombos.Clear();
        _activePulses.Clear();
        foreach (var st in _buttonStates.Values)
        {
            st.Phase = ButtonPhase.Idle;
            st.ArmStartMs = 0;
            st.PressStartMs = 0;
            st.ShortFired = false;
            st.LongFired = false;
            st.PendingTap = false;
            st.PendingTapAtMs = 0;
            st.LatchedOnConnect = false;
        }
    }

    private void UpdatePollingHz(long nowMs)
    {
        if (_hzWindowStartMs == long.MinValue)
        {
            _hzWindowStartMs = nowMs;
            _hzWindowTicks = 0;
            return;
        }

        _hzWindowTicks++;
        long elapsed = nowMs - _hzWindowStartMs;
        if (elapsed >= 500)
        {
            _pollingHz = Math.Round((_hzWindowTicks * 1000.0) / elapsed, 1);
            _diagnostics.SetPollingHz(_pollingHz);
            _hzWindowStartMs = nowMs;
            _hzWindowTicks = 0;
        }
    }
}
