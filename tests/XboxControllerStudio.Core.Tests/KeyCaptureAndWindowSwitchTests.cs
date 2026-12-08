using XboxControllerStudio.Core;
using Xunit;

namespace XboxControllerStudio.Core.Tests;

public sealed class KeyCaptureAndWindowSwitchTests
{
    [Fact]
    public void KeyCapture_IgnoresSimulatedInputs_SwallowsPhysical_AndCapturesChord()
    {
        var time = new FakeTimeProvider();
        var hook = new FakeKeyCaptureHook();
        bool captureSuspended = false;
        var service = new KeyCaptureService(hook, s => captureSuspended = s, time);

        KeyCaptureResult? result = null;
        service.CaptureCompleted += r => result = r;

        Assert.True(service.StartCapture(ControlIds.Y, "shortPress"));
        Assert.True(service.IsCapturing);
        Assert.True(captureSuspended);
        Assert.True(hook.IsInstalled);

        // Simulated SendInput event with LLKHF_INJECTED or XBOX tag -> passed through (IntPtr.Zero), ignored
        IntPtr sim1 = service.ProcessHookEvent(0, NativeConstants.WM_KEYDOWN, (uint)'A', NativeConstants.LLKHF_INJECTED, IntPtr.Zero);
        IntPtr sim2 = service.ProcessHookEvent(0, NativeConstants.WM_KEYDOWN, (uint)'B', 0, NativeConstants.XBoxExtraInfo);
        Assert.Equal(IntPtr.Zero, sim1);
        Assert.Equal(IntPtr.Zero, sim2);
        Assert.True(service.IsCapturing);
        Assert.Null(result);

        // Physical Ctrl + Shift + T -> swallowed ((IntPtr)1) and completes shortcut:CTRL+SHIFT+T
        IntPtr ctrlRes = service.ProcessHookEvent(0, NativeConstants.WM_KEYDOWN, 0xA2, 0, IntPtr.Zero);
        IntPtr shiftRes = service.ProcessHookEvent(0, NativeConstants.WM_KEYDOWN, 0xA0, 0, IntPtr.Zero);
        IntPtr tRes = service.ProcessHookEvent(0, NativeConstants.WM_KEYDOWN, (uint)'T', 0, IntPtr.Zero);

        Assert.Equal(new IntPtr(1), ctrlRes);
        Assert.Equal(new IntPtr(1), shiftRes);
        Assert.Equal(new IntPtr(1), tRes);

        Assert.False(service.IsCapturing);
        Assert.False(captureSuspended);
        Assert.False(hook.IsInstalled);
        Assert.NotNull(result);
        Assert.False(result!.Cancelled);
        Assert.Equal("shortcut:CTRL+SHIFT+T", result.ActionCode);
    }

    [Fact]
    public void KeyCapture_CancelsOnStandaloneEscapeFocusLossAndTimeout()
    {
        var time = new FakeTimeProvider();
        var hook = new FakeKeyCaptureHook();
        bool captureSuspended = false;
        var service = new KeyCaptureService(hook, s => captureSuspended = s, time);

        KeyCaptureResult? result = null;
        service.CaptureCompleted += r => result = r;

        // 1. Standalone Escape cancels
        service.StartCapture(ControlIds.B);
        IntPtr escRes = service.ProcessHookEvent(0, NativeConstants.WM_KEYDOWN, ActionCatalog.VkEscape, 0, IntPtr.Zero);
        Assert.Equal(new IntPtr(1), escRes);
        Assert.False(service.IsCapturing);
        Assert.False(captureSuspended);
        Assert.True(result?.Cancelled);

        // 2. Host deactivation cancels
        result = null;
        service.StartCapture(ControlIds.B);
        service.OnHostDeactivated();
        Assert.False(service.IsCapturing);
        Assert.True(result?.Cancelled);

        // 3. 15s timeout cancels
        result = null;
        service.StartCapture(ControlIds.B);
        time.AdvanceMs(KeyCaptureService.DefaultTimeoutMs);
        service.CheckTimeout();
        Assert.False(service.IsCapturing);
        Assert.True(result?.Cancelled);
    }

    [Fact]
    public void WindowAutoSwitch_PollsThrottledIgnoresOwnPidAndReleasesAllOnSwitch()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "xcs-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var time = new FakeTimeProvider();
            var winProvider = new FakeWindowProvider { CurrentPid = 1000 };
            var xinput = new FakeXInputProvider();
            var dispatcher = new FakeInputDispatcher();
            var diag = new DiagnosticsTracker(time: time);
            var actionDisp = new ActionDispatcher(dispatcher, diag);
            var store = new ProfileStore(tempDir, diag, time);
            store.LoadOrInitialize();

            // Add auto-switch rule on windows-desktop for chrome / YouTube
            var winProfile = store.FindProfile("windows-desktop")!;
            winProfile.AutoSwitchRules.Add(new AutoSwitchRule
            {
                ProcessName = "chrome.exe",
                TitleContains = "GitHub",
                Enabled = true
            });
            var settings = store.GetSettings();
            settings.AutoSwitchByWindow = true;
            settings.ActiveProfileId = ProfileStore.DefaultProfileId;
            store.SaveAll(settings, winProfile);

            var autoSwitch = new WindowAutoSwitchService(winProvider, time);
            var engine = new MapperEngine(
                xinput,
                actionDisp,
                diag,
                store.GetActiveProfile(),
                store.GetSettings(),
                time,
                autoSwitch);
            engine.ConfigureProfileHooks(
                () => store.GetProfiles(),
                id => store.SwitchProfile(id),
                delta => store.CycleProfile(delta));

            // Connect and hold A (left_click); advance past chordArmingMs (45ms) because A participates in combo-1 (LB+A)
            xinput.SetButtons(0);
            engine.Tick();
            time.AdvanceMs(10);
            xinput.SetButtons(ControlIds.ButtonMasks[ControlIds.A]);
            engine.Tick();
            time.AdvanceMs(50);
            engine.Tick();
            Assert.True(actionDisp.LeftMouseHeld);

            // Foreground is XboxControllerStudio itself with "GitHub" in title -> ignored!
            winProvider.Foreground = new ForegroundWindowInfo("GitHub - Xbox Controller Studio", "chrome", 1000);
            time.AdvanceMs(300);
            var selfTel = engine.Tick();
            Assert.Null(selfTel.AutoSwitchedProfileId);
            Assert.True(actionDisp.LeftMouseHeld);

            // Foreground switches to external chrome.exe with GitHub -> throttled until 250ms passes, then switches + ReleaseAll()
            winProvider.Foreground = new ForegroundWindowInfo("forarcbrowser1/xbox-controller-studio - GitHub", "chrome", 2222);
            time.AdvanceMs(100); // < 250ms -> throttled
            var throttledTel = engine.Tick();
            Assert.Null(throttledTel.AutoSwitchedProfileId);

            time.AdvanceMs(200); // total 300ms >= 250ms -> switches!
            var switchedTel = engine.Tick();
            Assert.Equal("windows-desktop", switchedTel.AutoSwitchedProfileId);
            Assert.False(actionDisp.LeftMouseHeld);
            Assert.Equal("windows-desktop", store.GetSettings().ActiveProfileId);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void InMemoryStartupManager_TogglesWithoutTouchingRegistry()
    {
        IStartupManager startup = new InMemoryStartupManager();
        Assert.False(startup.IsEnabled());
        startup.SetEnabled(true);
        Assert.True(startup.IsEnabled());
        startup.SetEnabled(false);
        Assert.False(startup.IsEnabled());
    }
}
