using XboxControllerStudio.Core;
using Xunit;

namespace XboxControllerStudio.Core.Tests;

public sealed class MapperEngineTests
{
    private static (MapperEngine Engine, FakeXInputProvider XInput, FakeInputDispatcher Dispatcher, ActionDispatcher ActionDispatcher, FakeTimeProvider Time, DiagnosticsTracker Diagnostics) CreateEngine(
        Action<Profile, StudioSettings>? configure = null)
    {
        var time = new FakeTimeProvider();
        var xinput = new FakeXInputProvider();
        var dispatcher = new FakeInputDispatcher();
        var diag = new DiagnosticsTracker(time: time);
        var actionDisp = new ActionDispatcher(dispatcher, diag);
        var profile = ProfileStore.CreateDefaultMapsEarthProfile();
        var settings = new StudioSettings();
        configure?.Invoke(profile, settings);

        var engine = new MapperEngine(xinput, actionDisp, diag, profile, settings, time);
        return (engine, xinput, dispatcher, actionDisp, time, diag);
    }

    [Fact]
    public void Disconnect_ReleasesAllHeldMouseAndKeyboardInputsAndLogsDiagnostic()
    {
        var (engine, xinput, dispatcher, actionDisp, time, diag) = CreateEngine();

        // Connect on tick 0
        xinput.SetButtons(0);
        engine.Tick();

        // Hold LB (ctrl_left_drag) -> holds VK_CONTROL + LEFTDOWN
        time.AdvanceMs(50);
        xinput.SetButtons(ControlIds.ButtonMasks[ControlIds.LB]);
        engine.Tick();

        // Wait past chordArmingMs (45ms) so LB activates single-button ctrl_left_drag
        time.AdvanceMs(50);
        engine.Tick();

        Assert.True(actionDisp.LeftMouseHeld);
        Assert.Contains(ActionCatalog.VkControl, actionDisp.HeldKeys);

        // Controller disconnects abruptly
        dispatcher.Clear();
        xinput.SetConnected(false);
        time.AdvanceMs(10);
        var telemetry = engine.Tick();

        Assert.False(telemetry.Connected);
        Assert.False(actionDisp.LeftMouseHeld);
        Assert.Empty(actionDisp.HeldKeys);
        Assert.Contains(dispatcher.Events, e => e.type == NativeConstants.INPUT_MOUSE && e.u.mi.dwFlags == NativeConstants.MOUSEEVENTF_LEFTUP);
        Assert.Contains(dispatcher.Events, e => e.type == NativeConstants.INPUT_KEYBOARD && e.u.ki.wVk == ActionCatalog.VkControl && (e.u.ki.dwFlags & NativeConstants.KEYEVENTF_KEYUP) != 0);

        var snap = diag.Snapshot();
        Assert.Equal(1, snap.DisconnectCount);
        Assert.Contains(snap.Events, e => e.Category == "Disconnected");
    }

    [Fact]
    public void Reconnect_WithButtonAlreadyHeld_LatchesUntilReleasedNoFalseEdge()
    {
        var (engine, xinput, dispatcher, actionDisp, time, _) = CreateEngine((p, _) =>
        {
            p.Combos.Clear();
            p.Bindings[ControlIds.X].ShortPress = "shortcut:ALT+TAB";
            p.Bindings[ControlIds.A].ShortPress = "left_click";
        });

        // Plug in with both X (edge one-shot) and A (hold) physically held already
        xinput.SetButtons((ushort)(ControlIds.ButtonMasks[ControlIds.X] | ControlIds.ButtonMasks[ControlIds.A]));
        var t0 = engine.Tick();
        Assert.True(t0.Connected);
        Assert.Empty(dispatcher.Events);
        Assert.False(actionDisp.LeftMouseHeld);

        // Still held on subsequent ticks -> still latched, no false edge/hold
        time.AdvanceMs(20);
        engine.Tick();
        Assert.Empty(dispatcher.Events);

        // Release both, then press X -> now fires once!
        time.AdvanceMs(20);
        xinput.SetButtons(0);
        engine.Tick();

        time.AdvanceMs(20);
        xinput.SetButtons(ControlIds.ButtonMasks[ControlIds.X]);
        engine.Tick();

        Assert.NotEmpty(dispatcher.Events);
        Assert.Contains(dispatcher.Events, e => e.type == NativeConstants.INPUT_KEYBOARD && e.u.ki.wVk == (ushort)'\t');
    }

    [Fact]
    public void PauseViaTogglePause_ReleasesAllButContinuesPollingForUi()
    {
        var (engine, xinput, _, actionDisp, time, _) = CreateEngine((p, _) => p.Combos.Clear());

        xinput.SetButtons(0);
        engine.Tick();

        // Hold A (left_click)
        time.AdvanceMs(10);
        xinput.SetButtons(ControlIds.ButtonMasks[ControlIds.A]);
        engine.Tick();
        Assert.True(actionDisp.LeftMouseHeld);

        // Press START (toggle_pause) while A still held
        time.AdvanceMs(10);
        xinput.SetButtons((ushort)(ControlIds.ButtonMasks[ControlIds.A] | ControlIds.ButtonMasks[ControlIds.Start]));
        var pausedTelemetry = engine.Tick();

        Assert.True(pausedTelemetry.Paused);
        Assert.True(pausedTelemetry.Connected);
        Assert.Contains(ControlIds.A, pausedTelemetry.ActiveControls);
        Assert.False(actionDisp.LeftMouseHeld);

        // Release START, press START again -> resumes
        time.AdvanceMs(10);
        xinput.SetButtons(0);
        engine.Tick();

        time.AdvanceMs(10);
        xinput.SetButtons(ControlIds.ButtonMasks[ControlIds.Start]);
        var resumedTelemetry = engine.Tick();
        Assert.False(resumedTelemetry.Paused);
    }

    [Fact]
    public void FastPath_DistinguishesHoldCapableVsEdgeOneShot()
    {
        var (engine, xinput, dispatcher, actionDisp, time, _) = CreateEngine((p, _) =>
        {
            p.Combos.Clear();
            p.Bindings[ControlIds.A].ShortPress = "left_click";         // Hold-capable
            p.Bindings[ControlIds.X].ShortPress = "left_double_click";  // Edge-triggered one-shot
            p.Bindings[ControlIds.B].ShortPress = "shortcut:ALT+TAB";   // Edge-triggered one-shot
        });

        xinput.SetButtons(0);
        engine.Tick();

        // Hold A, X, B together across 10 ticks (100ms)
        for (int i = 0; i < 10; i++)
        {
            time.AdvanceMs(10);
            xinput.SetButtons((ushort)(
                ControlIds.ButtonMasks[ControlIds.A] |
                ControlIds.ButtonMasks[ControlIds.X] |
                ControlIds.ButtonMasks[ControlIds.B]));
            engine.Tick();
        }

        // A stays held
        Assert.True(actionDisp.LeftMouseHeld);

        // X (left_double_click) fired ONCE (2 clicks = 4 events) - check mouse down count:
        // 1 from A (left_click) + 2 from X (left_double_click) = 3 total LEFTDOWN events
        int leftDowns = dispatcher.Events.Count(e => e.type == NativeConstants.INPUT_MOUSE && e.u.mi.dwFlags == NativeConstants.MOUSEEVENTF_LEFTDOWN);
        Assert.Equal(3, leftDowns);

        // B (shortcut:ALT+TAB) fired ONCE (1 Alt down, 1 Tab down, 1 Tab up, 1 Alt up)
        int tabDowns = dispatcher.Events.Count(e => e.type == NativeConstants.INPUT_KEYBOARD && e.u.ki.wVk == (ushort)'\t' && (e.u.ki.dwFlags & NativeConstants.KEYEVENTF_KEYUP) == 0);
        Assert.Equal(1, tabDowns);

        // Release A -> left mouse released
        time.AdvanceMs(10);
        xinput.SetButtons(0);
        engine.Tick();
        Assert.False(actionDisp.LeftMouseHeld);
    }

    [Fact]
    public void WheelActions_ThrottleAt80MsWhileHeld()
    {
        var (engine, xinput, dispatcher, _, time, _) = CreateEngine((p, _) => p.Combos.Clear());

        xinput.SetButtons(0);
        engine.Tick();

        // Pull RT (wheel_up) for 180ms in 10ms steps -> should emit at t=10, 90, 170 => 3 wheel events
        for (int i = 0; i < 18; i++)
        {
            time.AdvanceMs(10);
            xinput.SetButtons(0, rt: 200);
            engine.Tick();
        }

        int wheelCount = dispatcher.Events.Count(e => e.type == NativeConstants.INPUT_MOUSE && e.u.mi.dwFlags == NativeConstants.MOUSEEVENTF_WHEEL);
        Assert.Equal(3, wheelCount);
    }

    [Fact]
    public void DisambiguatedPress_SupportsShortLongAndDoublePress()
    {
        var (engine, xinput, dispatcher, actionDisp, time, _) = CreateEngine((p, s) =>
        {
            p.Combos.Clear();
            s.LongPressMs = 450;
            s.DoublePressMs = 280;
            p.Bindings[ControlIds.A] = new ButtonBinding
            {
                ShortPress = "left_click",         // Hold-capable -> 40ms pulse on single tap
                LongPress = "right_click",         // Hold-capable on long hold
                DoublePress = "left_double_click"  // One-shot on double tap
            };
        });

        xinput.SetButtons(0);
        engine.Tick();

        // 1) Long press: hold A for 460ms -> right_click engages, shortPress does NOT fire on release
        time.AdvanceMs(10);
        xinput.SetButtons(ControlIds.ButtonMasks[ControlIds.A]);
        engine.Tick();
        Assert.False(actionDisp.LeftMouseHeld);
        Assert.False(actionDisp.RightMouseHeld);

        time.AdvanceMs(450);
        engine.Tick();
        Assert.True(actionDisp.RightMouseHeld);

        time.AdvanceMs(20);
        xinput.SetButtons(0);
        engine.Tick();
        Assert.False(actionDisp.RightMouseHeld);
        Assert.DoesNotContain(dispatcher.Events, e => e.u.mi.dwFlags == NativeConstants.MOUSEEVENTF_LEFTDOWN);

        // 2) Double press: two quick taps within 280ms -> fires left_double_click
        dispatcher.Clear();
        time.AdvanceMs(500);
        xinput.SetButtons(ControlIds.ButtonMasks[ControlIds.A]);
        engine.Tick();
        time.AdvanceMs(40);
        xinput.SetButtons(0);
        engine.Tick();

        time.AdvanceMs(80);
        xinput.SetButtons(ControlIds.ButtonMasks[ControlIds.A]);
        engine.Tick();
        time.AdvanceMs(40);
        xinput.SetButtons(0);
        engine.Tick();

        Assert.Equal(2, dispatcher.Events.Count(e => e.u.mi.dwFlags == NativeConstants.MOUSEEVENTF_LEFTDOWN));
        Assert.Equal(2, dispatcher.Events.Count(e => e.u.mi.dwFlags == NativeConstants.MOUSEEVENTF_LEFTUP));

        // 3) Single tap: tap once, wait past DoublePressMs (280ms) -> 40ms left_click pulse fires and releases after 40ms
        dispatcher.Clear();
        time.AdvanceMs(500);
        xinput.SetButtons(ControlIds.ButtonMasks[ControlIds.A]);
        engine.Tick();
        time.AdvanceMs(40);
        xinput.SetButtons(0);
        engine.Tick();
        Assert.Empty(dispatcher.Events);

        time.AdvanceMs(300);
        engine.Tick();
        Assert.True(actionDisp.LeftMouseHeld);

        time.AdvanceMs(50);
        engine.Tick();
        Assert.False(actionDisp.LeftMouseHeld);
    }

    [Fact]
    public void ComboBinding_ChordArmingSuppressesStraySingleClickAndPromotesWhenSoloHeld()
    {
        var (engine, xinput, dispatcher, actionDisp, time, _) = CreateEngine((p, s) =>
        {
            s.ChordArmingMs = 45;
            // Default already has LB+A -> shortcut:ALT+TAB, LB -> ctrl_left_drag, A -> left_click
        });

        xinput.SetButtons(0);
        engine.Tick();

        // Scenario 1: Press LB on tick 0, then A on tick 2 (20ms later, < 45ms chordArmingMs)
        time.AdvanceMs(10);
        xinput.SetButtons(ControlIds.ButtonMasks[ControlIds.LB]);
        engine.Tick();
        Assert.Empty(dispatcher.Events); // Pre-activation suppression!

        time.AdvanceMs(20);
        xinput.SetButtons((ushort)(ControlIds.ButtonMasks[ControlIds.LB] | ControlIds.ButtonMasks[ControlIds.A]));
        var comboTel = engine.Tick();

        Assert.Contains("combo-1", comboTel.ActiveCombos);
        Assert.False(actionDisp.LeftMouseHeld);
        Assert.DoesNotContain(dispatcher.Events, e => e.type == NativeConstants.INPUT_MOUSE);
        Assert.Contains(dispatcher.Events, e => e.type == NativeConstants.INPUT_KEYBOARD && e.u.ki.wVk == (ushort)'\t');

        // Releasing A while still holding LB must NOT fire LB's ctrl_left_drag until LB is also released
        dispatcher.Clear();
        time.AdvanceMs(60);
        xinput.SetButtons(ControlIds.ButtonMasks[ControlIds.LB]);
        engine.Tick();
        Assert.False(actionDisp.LeftMouseHeld);
        Assert.Empty(dispatcher.Events);

        // Release LB, then press LB alone past 45ms -> promotes to ctrl_left_drag
        time.AdvanceMs(20);
        xinput.SetButtons(0);
        engine.Tick();

        time.AdvanceMs(20);
        xinput.SetButtons(ControlIds.ButtonMasks[ControlIds.LB]);
        engine.Tick();
        Assert.Empty(dispatcher.Events);

        time.AdvanceMs(50);
        engine.Tick();
        Assert.True(actionDisp.LeftMouseHeld);
        Assert.Contains(ActionCatalog.VkControl, actionDisp.HeldKeys);
    }

    [Fact]
    public void ComboBinding_HigherCardinalityWinsAndNonComboControlsHaveZeroDelay()
    {
        var (engine, xinput, dispatcher, actionDisp, time, _) = CreateEngine((p, s) =>
        {
            s.ChordArmingMs = 45;
            p.Combos.Add(new ComboBinding
            {
                Id = "combo-3",
                Name = "Three Button Chord",
                Buttons = new[] { ControlIds.LB, ControlIds.RB, ControlIds.A },
                Action = "shortcut:WIN+D",
                Enabled = true
            });
        });

        xinput.SetButtons(0);
        engine.Tick();

        // X is NOT in any combo -> 0ms delay on very first tick!
        time.AdvanceMs(10);
        xinput.SetButtons(ControlIds.ButtonMasks[ControlIds.X]);
        engine.Tick();
        Assert.True(actionDisp.RightMouseHeld);

        time.AdvanceMs(10);
        xinput.SetButtons(0);
        engine.Tick();
        dispatcher.Clear();

        // Press LB + RB + A simultaneously -> 3-button combo wins over LB+A
        time.AdvanceMs(10);
        xinput.SetButtons((ushort)(
            ControlIds.ButtonMasks[ControlIds.LB] |
            ControlIds.ButtonMasks[ControlIds.RB] |
            ControlIds.ButtonMasks[ControlIds.A]));
        var tel = engine.Tick();

        Assert.Contains("combo-3", tel.ActiveCombos);
        Assert.DoesNotContain("combo-1", tel.ActiveCombos);
        Assert.Contains(dispatcher.Events, e => e.type == NativeConstants.INPUT_KEYBOARD && e.u.ki.wVk == (ushort)'D');
    }

    [Fact]
    public void ProfileCycleActions_CycleProfilesOncePerPressAndReleaseHeldInputs()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "xcs-cycle-" + Guid.NewGuid().ToString("N"));
        try
        {
            var time = new FakeTimeProvider();
            var xinput = new FakeXInputProvider();
            var dispatcher = new FakeInputDispatcher();
            var diag = new DiagnosticsTracker(time: time);
            var actionDisp = new ActionDispatcher(dispatcher, diag);
            var store = new ProfileStore(tempDir, diag, time);
            store.LoadOrInitialize();

            var p1 = store.GetActiveProfile();
            p1.Combos.Clear();
            p1.Bindings[ControlIds.Back].ShortPress = "profile_next";
            store.SaveAll(store.GetSettings(), p1);

            var engine = new MapperEngine(xinput, actionDisp, diag, store.GetActiveProfile(), store.GetSettings(), time);
            engine.ConfigureProfileHooks(
                () => store.GetProfiles(),
                id => store.SwitchProfile(id),
                delta => store.CycleProfile(delta));

            xinput.SetButtons(0);
            engine.Tick();

            // Hold BACK + A across multiple ticks -> profile cycles ONCE, A's left_click released on switch
            time.AdvanceMs(10);
            xinput.SetButtons((ushort)(ControlIds.ButtonMasks[ControlIds.Back] | ControlIds.ButtonMasks[ControlIds.A]));
            var tel1 = engine.Tick();
            Assert.Equal("windows-desktop", tel1.AutoSwitchedProfileId);
            Assert.False(actionDisp.LeftMouseHeld);

            time.AdvanceMs(10);
            var tel2 = engine.Tick();
            Assert.Null(tel2.AutoSwitchedProfileId);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }
}
