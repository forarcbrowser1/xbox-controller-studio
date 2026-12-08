using XboxControllerStudio.Core;
using Xunit;

namespace XboxControllerStudio.Core.Tests;

public sealed class StickAndActionTests
{
    [Fact]
    public void NormalizeStick_RespectsRadialDeadzone()
    {
        // Vector (5000, 5000) -> mag = 7071 <= 8000 deadzone -> (0, 0)
        MapperEngine.NormalizeStick(5000, 5000, 8000, 1.7, invertY: false, out double nx, out double ny);
        Assert.Equal(0.0, nx);
        Assert.Equal(0.0, ny);
    }

    [Fact]
    public void NormalizeStick_AppliesAccelerationCurveAndInvertYWithoutOverflow()
    {
        MapperEngine.NormalizeStick(0, short.MaxValue, 7000, 1.0, invertY: false, out double nxLin, out double nyLin);
        MapperEngine.NormalizeStick(0, short.MaxValue, 7000, 2.0, invertY: false, out double nxPow, out double nyPow);
        Assert.Equal(0.0, nxLin, 5);
        Assert.Equal(1.0, nyLin, 5);
        Assert.Equal(1.0, nyPow, 5);

        // Mid-deflection should be smaller under higher acceleration curve.
        MapperEngine.NormalizeStick(20000, 0, 7000, 1.0, invertY: false, out double midLin, out _);
        MapperEngine.NormalizeStick(20000, 0, 7000, 2.0, invertY: false, out double midPow, out _);
        Assert.True(midPow < midLin);

        // short.MinValue (-32768) with invertY = true should not overflow.
        MapperEngine.NormalizeStick(0, short.MinValue, 7000, 1.7, invertY: true, out _, out double nyMinInv);
        Assert.Equal(1.0, nyMinInv, 5);
    }

    [Fact]
    public void CursorSpeedConverter_ExactDefaultRoundTripAndClamping()
    {
        Assert.Equal(22.0, CursorSpeedConverter.SliderToSpeed(40), 5);
        Assert.Equal(40, CursorSpeedConverter.SpeedToSlider(22.0));
        Assert.Equal(49.0, CursorSpeedConverter.SliderToSpeed(100), 5);
        Assert.Equal(100, CursorSpeedConverter.SpeedToSlider(49.0));
        Assert.Equal(1, CursorSpeedConverter.SpeedToSlider(4.0));
        Assert.Equal(1, CursorSpeedConverter.SpeedToSlider(-10));
        Assert.Equal(100, CursorSpeedConverter.SpeedToSlider(999));
    }

    [Fact]
    public void MouseMove_AccumulatesSubPixelRemaindersAndStampsXboxExtraInfo()
    {
        var time = new FakeTimeProvider();
        var xinput = new FakeXInputProvider();
        var dispatcher = new FakeInputDispatcher();
        var diag = new DiagnosticsTracker(time: time);
        var actionDisp = new ActionDispatcher(dispatcher, diag);
        var profile = ProfileStore.CreateDefaultMapsEarthProfile();
        profile.CursorSpeed = 4.0;
        profile.RightDeadzone = 7000;
        profile.RightStickCurve = 1.7;
        profile.RightStickMode = "mouse";
        var settings = new StudioSettings();
        var engine = new MapperEngine(xinput, actionDisp, diag, profile, settings, time);

        // Initial connect tick.
        xinput.SetButtons(0);
        engine.Tick();

        // Small deflection just above deadzone -> fractional movement < 1px per tick, accumulates across ticks.
        xinput.SetButtons(0, rx: 12000, ry: 0);
        for (int i = 0; i < 10; i++)
        {
            time.AdvanceMs(10);
            engine.Tick();
        }

        Assert.NotEmpty(dispatcher.Events);
        Assert.All(dispatcher.Events, ev =>
        {
            Assert.Equal(NativeConstants.INPUT_MOUSE, ev.type);
            Assert.Equal(NativeConstants.MOUSEEVENTF_MOVE, ev.u.mi.dwFlags);
            Assert.Equal(NativeConstants.XBoxExtraInfo, ev.u.mi.dwExtraInfo);
            Assert.True(ev.u.mi.dx > 0);
        });
    }

    [Fact]
    public void ExtendedVks_ReceiveExtendedKeyFlagAndExtraInfo()
    {
        ushort[] expectedExtended =
        {
            0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28,
            0x2C, 0x2D, 0x2E, 0x5B, 0x5C, 0x5D, 0x6F, 0xA3,
            0xA5, 0xA6, 0xA7, 0xAD, 0xAE, 0xAF, 0xB0, 0xB1, 0xB2, 0xB3
        };

        var dispatcher = new FakeInputDispatcher();
        var diag = new DiagnosticsTracker();
        var actionDisp = new ActionDispatcher(dispatcher, diag);

        foreach (ushort vk in expectedExtended)
        {
            var inp = actionDisp.CreateKeyInput(vk, pressed: true);
            Assert.Equal(NativeConstants.XBoxExtraInfo, inp.u.ki.dwExtraInfo);
            Assert.NotEqual(0u, inp.u.ki.dwFlags & NativeConstants.KEYEVENTF_EXTENDEDKEY);
        }

        var nonExt = actionDisp.CreateKeyInput((ushort)'A', pressed: true);
        Assert.Equal(0u, nonExt.u.ki.dwFlags & NativeConstants.KEYEVENTF_EXTENDEDKEY);
        Assert.Equal(NativeConstants.XBoxExtraInfo, nonExt.u.ki.dwExtraInfo);
    }

    [Fact]
    public void Shortcut_DispatchesExactModifierOrderAndReverseReleaseInSingleBatch()
    {
        var dispatcher = new FakeInputDispatcher();
        var diag = new DiagnosticsTracker();
        var actionDisp = new ActionDispatcher(dispatcher, diag);

        // Input order intentionally scrambled (WIN+ALT+SHIFT+CTRL+T) to test canonical normalization.
        actionDisp.TriggerOneShot("shortcut:WIN+ALT+SHIFT+CTRL+T");

        Assert.Single(dispatcher.Batches);
        var batch = dispatcher.Batches[0];
        // 4 mods down + T down + T up + 4 mods up = 10 inputs
        Assert.Equal(10, batch.Length);

        ushort[] expectedVks =
        {
            ActionCatalog.VkControl, ActionCatalog.VkShift, ActionCatalog.VkMenu, ActionCatalog.VkLWin,
            (ushort)'T',
            (ushort)'T',
            ActionCatalog.VkLWin, ActionCatalog.VkMenu, ActionCatalog.VkShift, ActionCatalog.VkControl
        };
        bool[] expectedDown = { true, true, true, true, true, false, false, false, false, false };

        for (int i = 0; i < 10; i++)
        {
            Assert.Equal(NativeConstants.INPUT_KEYBOARD, batch[i].type);
            Assert.Equal(expectedVks[i], batch[i].u.ki.wVk);
            Assert.Equal(NativeConstants.XBoxExtraInfo, batch[i].u.ki.dwExtraInfo);
            bool isUp = (batch[i].u.ki.dwFlags & NativeConstants.KEYEVENTF_KEYUP) != 0;
            Assert.Equal(!expectedDown[i], isUp);
        }
    }

    [Fact]
    public void StickModes_ArrowsWasdAndScrollWorkCleanly()
    {
        var time = new FakeTimeProvider();
        var xinput = new FakeXInputProvider();
        var dispatcher = new FakeInputDispatcher();
        var diag = new DiagnosticsTracker(time: time);
        var actionDisp = new ActionDispatcher(dispatcher, diag);
        var profile = ProfileStore.CreateDefaultMapsEarthProfile();
        profile.LeftStickMode = "wasd";
        profile.RightStickMode = "scroll";
        var engine = new MapperEngine(xinput, actionDisp, diag, profile, new StudioSettings(), time);

        // Connect
        xinput.SetButtons(0);
        engine.Tick();

        // Push left stick up-right -> W + D; push right stick up -> wheel up.
        time.AdvanceMs(10);
        xinput.SetButtons(0, lx: 25000, ly: 25000, rx: 0, ry: 30000);
        engine.Tick();

        Assert.Contains((ushort)'W', actionDisp.HeldKeys);
        Assert.Contains((ushort)'D', actionDisp.HeldKeys);
        Assert.Contains(dispatcher.Events, e =>
            e.type == NativeConstants.INPUT_MOUSE &&
            e.u.mi.dwFlags == NativeConstants.MOUSEEVENTF_WHEEL &&
            unchecked((int)e.u.mi.mouseData) == 120);
    }
}
