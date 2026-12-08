using System.Text.Json;
using XboxControllerStudio.Core;
using Xunit;

namespace XboxControllerStudio.Acceptance.Tests;

public sealed class InputToDispatchPipelineAcceptanceTests
{
    [Fact]
    public void TelemetryFrame_EmitsActiveControlsAnalogTriggersAndNormalizedSticks()
    {
        using var harness = new AcceptanceHarness();
        harness.XInput.Connect();
        harness.SendCommand("uiReady", new { });
        harness.ClearEvents();

        // First tick establishes connection; second tick processes live controls
        harness.Time.AdvanceMs(20);
        harness.XInput.SetGamepad(
            wButtons: (ushort)(ControlIds.ButtonMasks[ControlIds.A] | ControlIds.ButtonMasks[ControlIds.DpadUp]),
            lt: 185,
            rt: 240,
            lx: 5000,   // inside default leftDeadzone (9500) -> 0 norm
            ly: 0,
            rx: 25000,  // outside default rightDeadzone (7000) -> >0 norm
            ry: -18000);
        harness.Controller.TickHardware();

        var frame = Assert.Single(harness.GetEvents("telemetryFrame"));
        Assert.True(frame.GetProperty("connected").GetBoolean());
        Assert.False(frame.GetProperty("paused").GetBoolean());

        var activeControls = frame.GetProperty("activeControls")
            .EnumerateArray()
            .Select(e => e.GetString())
            .ToArray();
        Assert.Contains(ControlIds.A, activeControls);
        Assert.Contains(ControlIds.DpadUp, activeControls);
        Assert.Contains(ControlIds.LT, activeControls);
        Assert.Contains(ControlIds.RT, activeControls);

        var triggers = frame.GetProperty("triggers");
        Assert.Equal(185, triggers.GetProperty("lt").GetInt32());
        Assert.Equal(240, triggers.GetProperty("rt").GetInt32());

        var sticks = frame.GetProperty("sticks");
        Assert.Equal(0.0, sticks.GetProperty("lxNorm").GetDouble(), precision: 5);
        Assert.Equal(0.0, sticks.GetProperty("lyNorm").GetDouble(), precision: 5);
        Assert.True(sticks.GetProperty("rxNorm").GetDouble() > 0.3);
        Assert.True(sticks.GetProperty("ryNorm").GetDouble() < -0.2);
    }

    [Fact]
    public void HoldToDragFastPath_DispatchesImmediateMouseDownMoveAndRelease()
    {
        using var harness = new AcceptanceHarness();
        // Ensure no enabled combos reference A so fast-path applies
        var profile = harness.Store.GetActiveProfile();
        profile.Combos.Clear();
        harness.SendCommand("applyChanges", new { profile, settings = harness.Store.GetSettings() });

        harness.XInput.Connect();
        harness.Controller.TickHardware(); // connect edge
        harness.InputDispatcher.Clear();

        // Press A (left_click) + deflect Right Stick (mouse) on the very first tick
        harness.Time.AdvanceMs(10);
        harness.XInput.SetGamepad(wButtons: ControlIds.ButtonMasks[ControlIds.A], rx: 24000, ry: 0);
        harness.Controller.TickHardware();

        Assert.True(harness.ActionDispatcher.LeftMouseHeld);
        Assert.Contains(harness.InputDispatcher.Events, e =>
            e.type == NativeConstants.INPUT_MOUSE &&
            (e.u.mi.dwFlags & NativeConstants.MOUSEEVENTF_LEFTDOWN) != 0 &&
            e.u.mi.dwExtraInfo == NativeConstants.XBoxExtraInfo);
        Assert.Contains(harness.InputDispatcher.Events, e =>
            e.type == NativeConstants.INPUT_MOUSE &&
            (e.u.mi.dwFlags & NativeConstants.MOUSEEVENTF_MOVE) != 0 &&
            e.u.mi.dx > 0 &&
            e.u.mi.dwExtraInfo == NativeConstants.XBoxExtraInfo);

        // Release A -> immediate LEFTUP
        harness.InputDispatcher.Clear();
        harness.Time.AdvanceMs(10);
        harness.XInput.SetGamepad(wButtons: 0);
        harness.Controller.TickHardware();

        Assert.False(harness.ActionDispatcher.LeftMouseHeld);
        Assert.Contains(harness.InputDispatcher.Events, e =>
            e.type == NativeConstants.INPUT_MOUSE &&
            (e.u.mi.dwFlags & NativeConstants.MOUSEEVENTF_LEFTUP) != 0 &&
            e.u.mi.dwExtraInfo == NativeConstants.XBoxExtraInfo);
    }

    [Fact]
    public void ShortLongAndDoublePress_DisambiguateCorrectly()
    {
        using var harness = new AcceptanceHarness();
        var profile = harness.Store.GetActiveProfile();
        profile.Combos.Clear();
        profile.Bindings[ControlIds.X] = new ButtonBinding
        {
            ShortPress = "shortcut:CTRL+C",
            LongPress = "shortcut:CTRL+V",
            DoublePress = "left_double_click"
        };
        var settings = harness.Store.GetSettings();
        settings.LongPressMs = 400;
        settings.DoublePressMs = 250;
        harness.SendCommand("applyChanges", new { profile, settings });

        harness.XInput.Connect();
        harness.Controller.TickHardware();

        // 1. Short Press (tap, release, wait past DoublePressMs)
        harness.InputDispatcher.Clear();
        harness.Time.AdvanceMs(10);
        harness.XInput.SetGamepad(wButtons: ControlIds.ButtonMasks[ControlIds.X]);
        harness.Controller.TickHardware();
        harness.Time.AdvanceMs(50);
        harness.XInput.SetGamepad(wButtons: 0);
        harness.Controller.TickHardware();
        Assert.Empty(harness.InputDispatcher.Events); // waiting for double-press window

        harness.Time.AdvanceMs(260);
        harness.Controller.TickHardware();
        // Expect Ctrl+C (4 keyboard events: CTRL down, C down, C up, CTRL up)
        Assert.Equal(4, harness.InputDispatcher.Events.Count);
        Assert.Equal((ushort)'C', harness.InputDispatcher.Events[1].u.ki.wVk);

        // 2. Double Press (two taps within DoublePressMs)
        harness.InputDispatcher.Clear();
        harness.Time.AdvanceMs(500);
        harness.XInput.SetGamepad(wButtons: ControlIds.ButtonMasks[ControlIds.X]);
        harness.Controller.TickHardware();
        harness.Time.AdvanceMs(40);
        harness.XInput.SetGamepad(wButtons: 0);
        harness.Controller.TickHardware();
        harness.Time.AdvanceMs(80);
        harness.XInput.SetGamepad(wButtons: ControlIds.ButtonMasks[ControlIds.X]);
        harness.Controller.TickHardware();
        harness.Time.AdvanceMs(40);
        harness.XInput.SetGamepad(wButtons: 0);
        harness.Controller.TickHardware();

        // Expect left_double_click (LEFTDOWN, LEFTUP, LEFTDOWN, LEFTUP)
        Assert.Equal(4, harness.InputDispatcher.Events.Count);
        Assert.All(harness.InputDispatcher.Events, e => Assert.Equal(NativeConstants.INPUT_MOUSE, e.type));

        // 3. Long Press (hold >= LongPressMs)
        harness.InputDispatcher.Clear();
        harness.Time.AdvanceMs(500);
        harness.XInput.SetGamepad(wButtons: ControlIds.ButtonMasks[ControlIds.X]);
        harness.Controller.TickHardware();
        harness.Time.AdvanceMs(410);
        harness.Controller.TickHardware();

        Assert.Equal(4, harness.InputDispatcher.Events.Count);
        Assert.Equal((ushort)'V', harness.InputDispatcher.Events[1].u.ki.wVk);
    }

    [Fact]
    public void ComboBindingAndChordArmingMs_SuppressSingleActionsWithinGraceWindow()
    {
        using var harness = new AcceptanceHarness();
        var profile = harness.Store.GetActiveProfile();
        profile.Combos = new List<ComboBinding>
        {
            new()
            {
                Id = "combo-task",
                Name = "Task Switch",
                Buttons = new[] { ControlIds.LB, ControlIds.A },
                Action = "shortcut:ALT+TAB",
                Enabled = true
            }
        };
        var settings = harness.Store.GetSettings();
        settings.ChordArmingMs = 45;
        harness.SendCommand("applyChanges", new { profile, settings });

        harness.XInput.Connect();
        harness.SendCommand("uiReady", new { });
        harness.Controller.TickHardware();
        harness.InputDispatcher.Clear();
        harness.ClearEvents();

        // Press LB at t=0 -> must enter PendingChordArm without firing ctrl_left_drag yet
        harness.Time.AdvanceMs(20);
        harness.XInput.SetGamepad(wButtons: ControlIds.ButtonMasks[ControlIds.LB]);
        harness.Controller.TickHardware();
        Assert.Empty(harness.InputDispatcher.Events);
        Assert.False(harness.ActionDispatcher.LeftMouseHeld);

        // Press A at +20ms (< 45ms chordArmingMs) -> fires combo ALT+TAB and suppresses LB/A single actions
        harness.Time.AdvanceMs(20);
        harness.XInput.SetGamepad(wButtons: (ushort)(ControlIds.ButtonMasks[ControlIds.LB] | ControlIds.ButtonMasks[ControlIds.A]));
        var snap = harness.Controller.TickHardware();

        Assert.Contains("combo-task", snap.ActiveCombos);
        Assert.False(harness.ActionDispatcher.LeftMouseHeld);
        Assert.Empty(harness.ActionDispatcher.HeldKeys);

        // Verify ALT down, TAB down, TAB up, ALT up with XBoxExtraInfo
        Assert.Equal(4, harness.InputDispatcher.Events.Count);
        Assert.Equal(ActionCatalog.VkMenu, harness.InputDispatcher.Events[0].u.ki.wVk);
        Assert.Equal((ushort)0x09, harness.InputDispatcher.Events[1].u.ki.wVk); // VK_TAB
        Assert.All(harness.InputDispatcher.Events, e => Assert.Equal(NativeConstants.XBoxExtraInfo, e.u.ki.dwExtraInfo));

        // Release both -> wait -> press LB alone past 45ms -> single action ctrl_left_drag activates
        harness.Time.AdvanceMs(20);
        harness.XInput.SetGamepad(wButtons: 0);
        harness.Controller.TickHardware();

        harness.InputDispatcher.Clear();
        harness.Time.AdvanceMs(20);
        harness.XInput.SetGamepad(wButtons: ControlIds.ButtonMasks[ControlIds.LB]);
        harness.Controller.TickHardware();
        Assert.Empty(harness.InputDispatcher.Events);

        harness.Time.AdvanceMs(50);
        harness.Controller.TickHardware();
        Assert.True(harness.ActionDispatcher.LeftMouseHeld);
        Assert.Contains((ushort)0x11, harness.ActionDispatcher.HeldKeys); // VK_CONTROL
    }

    [Fact]
    public void DisconnectAndPause_ReleaseAllHeldOsInputsAndIsolateExtraInfo()
    {
        using var harness = new AcceptanceHarness();
        harness.XInput.Connect();
        harness.SendCommand("uiReady", new { });
        harness.Controller.TickHardware();

        // Hold LB (ctrl_left_drag) past chordArmingMs so both Ctrl key & Left Mouse are held
        harness.Time.AdvanceMs(20);
        harness.XInput.SetGamepad(wButtons: ControlIds.ButtonMasks[ControlIds.LB]);
        harness.Controller.TickHardware();
        harness.Time.AdvanceMs(50);
        harness.Controller.TickHardware();

        Assert.Equal(2, harness.ActionDispatcher.HeldOsInputsCount);
        Assert.True(harness.ActionDispatcher.LeftMouseHeld);
        Assert.Contains((ushort)0x11, harness.ActionDispatcher.HeldKeys);

        // 1. Disconnect controller -> ReleaseAll() immediately fires KEYUP + LEFTUP
        harness.InputDispatcher.Clear();
        harness.ClearEvents();
        harness.Time.AdvanceMs(20);
        harness.XInput.Disconnect();
        var discSnap = harness.Controller.TickHardware();

        Assert.False(discSnap.Connected);
        Assert.Equal(0, discSnap.HeldOsInputs);
        Assert.False(harness.ActionDispatcher.LeftMouseHeld);
        Assert.Empty(harness.ActionDispatcher.HeldKeys);
        Assert.Contains(harness.InputDispatcher.Events, e =>
            e.type == NativeConstants.INPUT_KEYBOARD &&
            e.u.ki.wVk == 0x11 &&
            (e.u.ki.dwFlags & NativeConstants.KEYEVENTF_KEYUP) != 0 &&
            e.u.ki.dwExtraInfo == NativeConstants.XBoxExtraInfo);
        Assert.Contains(harness.InputDispatcher.Events, e =>
            e.type == NativeConstants.INPUT_MOUSE &&
            (e.u.mi.dwFlags & NativeConstants.MOUSEEVENTF_LEFTUP) != 0 &&
            e.u.mi.dwExtraInfo == NativeConstants.XBoxExtraInfo);

        // Reconnect and hold RB (left_click)
        harness.XInput.Connect();
        harness.Controller.TickHardware();
        harness.Time.AdvanceMs(20);
        harness.XInput.SetGamepad(wButtons: ControlIds.ButtonMasks[ControlIds.RB]);
        harness.Controller.TickHardware();
        Assert.True(harness.ActionDispatcher.LeftMouseHeld);

        // 2. Pause -> ReleaseAll() immediately releases RB's held Left Mouse while telemetry still tracks RB
        harness.InputDispatcher.Clear();
        harness.ClearEvents();
        harness.SendCommand("setPaused", new { paused = true });

        Assert.True(harness.Engine.Paused);
        Assert.False(harness.ActionDispatcher.LeftMouseHeld);
        Assert.Equal(0, harness.ActionDispatcher.HeldOsInputsCount);
        Assert.Contains(harness.InputDispatcher.Events, e =>
            e.type == NativeConstants.INPUT_MOUSE &&
            (e.u.mi.dwFlags & NativeConstants.MOUSEEVENTF_LEFTUP) != 0 &&
            e.u.mi.dwExtraInfo == NativeConstants.XBoxExtraInfo);

        var pauseFrame = Assert.Single(harness.GetEvents("telemetryFrame"));
        Assert.True(pauseFrame.GetProperty("paused").GetBoolean());
        Assert.Contains(ControlIds.RB, pauseFrame.GetProperty("activeControls").EnumerateArray().Select(x => x.GetString()));
    }

    [Fact]
    public void SendInputDispatcher_ZeroInputIsSafeAndExtraInfoIsolationBlocksSimulatedEventsInKeyCapture()
    {
        // Calling SendInputDispatcher with empty array must be a safe no-op (no OS SendInput spam).
        var realDispatcher = new SendInputDispatcher();
        Assert.Equal(0u, realDispatcher.SendInputs(Array.Empty<INPUT>()));
        Assert.True(realDispatcher.MapVirtualKey((ushort)'A') > 0);

        // Verify simulated dwExtraInfo (0x58424F58) and LLKHF_INJECTED are ignored by KeyCaptureService
        using var harness = new AcceptanceHarness();
        harness.SendCommand("startCaptureKey", new { controlId = ControlIds.Y, slot = "shortPress" });
        Assert.True(harness.KeyCapture.IsCapturing);

        // Simulated event with 'XBOX' dwExtraInfo passes through (IntPtr.Zero) and does NOT stop capture
        IntPtr simResult1 = harness.KeyHook.SimulateKey(
            0,
            NativeConstants.WM_KEYDOWN,
            (uint)'Z',
            flags: 0,
            extraInfo: NativeConstants.XBoxExtraInfo);
        Assert.Equal(IntPtr.Zero, simResult1);
        Assert.True(harness.KeyCapture.IsCapturing);

        // Injected event (LLKHF_INJECTED = 0x10) passes through (IntPtr.Zero) and does NOT stop capture
        IntPtr simResult2 = harness.KeyHook.SimulateKey(
            0,
            NativeConstants.WM_KEYDOWN,
            (uint)'Z',
            flags: NativeConstants.LLKHF_INJECTED,
            extraInfo: IntPtr.Zero);
        Assert.Equal(IntPtr.Zero, simResult2);
        Assert.True(harness.KeyCapture.IsCapturing);
    }
}
