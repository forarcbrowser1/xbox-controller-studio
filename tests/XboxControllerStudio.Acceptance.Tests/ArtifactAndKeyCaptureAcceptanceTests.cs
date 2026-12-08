using XboxControllerStudio.Core;
using Xunit;

namespace XboxControllerStudio.Acceptance.Tests;

public sealed class ArtifactAndKeyCaptureAcceptanceTests
{
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "XboxControllerStudio.sln")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate XboxControllerStudio.sln from test base directory.");
    }

    [Fact]
    public void BuiltUiAndPublishArtifacts_ExistAndContainValidWebBundle()
    {
        string repoRoot = FindRepoRoot();

        string uiDistIndex = Path.Combine(repoRoot, "src", "ui", "dist", "index.html");
        Assert.True(File.Exists(uiDistIndex), $"Expected built Vite UI bundle at '{uiDistIndex}'.");
        string uiHtml = File.ReadAllText(uiDistIndex);
        Assert.Contains("<div id=\"root\">", uiHtml, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("assets/", uiHtml, StringComparison.OrdinalIgnoreCase);

        string publishExe = Path.Combine(repoRoot, "dist", "publish", "XboxControllerStudio.exe");
        string publishWwwrootIndex = Path.Combine(repoRoot, "dist", "publish", "wwwroot", "index.html");
        Assert.True(File.Exists(publishExe), $"Expected published executable at '{publishExe}'.");
        Assert.True(File.Exists(publishWwwrootIndex), $"Expected bundled wwwroot UI at '{publishWwwrootIndex}'.");

        string publishAssetsDir = Path.Combine(repoRoot, "dist", "publish", "wwwroot", "assets");
        Assert.True(Directory.Exists(publishAssetsDir), $"Expected wwwroot/assets directory at '{publishAssetsDir}'.");
        Assert.NotEmpty(Directory.GetFiles(publishAssetsDir, "*.js"));
    }

    [Fact]
    public void KeyCaptureService_ConsumesPhysicalKeysAndCancelsOnEscape()
    {
        using var harness = new AcceptanceHarness();
        harness.SendCommand("uiReady", new { });
        harness.ClearEvents();

        // 1. Capture physical shortcut Ctrl + Alt + R: hook MUST return (IntPtr)1 (swallowed)
        harness.SendCommand("startCaptureKey", new { controlId = ControlIds.Back, slot = "shortPress" });
        Assert.True(harness.KeyCapture.IsCapturing);
        Assert.True(harness.Engine.CaptureSuspend);
        Assert.True(harness.KeyHook.IsInstalled);

        Assert.Equal(new IntPtr(1), harness.KeyHook.SimulateKey(0, NativeConstants.WM_KEYDOWN, 0x11, 0, IntPtr.Zero)); // Ctrl
        Assert.Equal(new IntPtr(1), harness.KeyHook.SimulateKey(0, NativeConstants.WM_SYSKEYDOWN, 0x12, 0, IntPtr.Zero)); // Alt
        Assert.Equal(new IntPtr(1), harness.KeyHook.SimulateKey(0, NativeConstants.WM_KEYDOWN, (uint)'R', 0, IntPtr.Zero)); // R

        Assert.False(harness.KeyCapture.IsCapturing);
        Assert.False(harness.Engine.CaptureSuspend);
        Assert.False(harness.KeyHook.IsInstalled);

        var captured = Assert.Single(harness.GetEvents("capturedKey"));
        Assert.False(captured.GetProperty("cancelled").GetBoolean());
        Assert.Equal("shortcut:CTRL+ALT+R", captured.GetProperty("actionCode").GetString());
        Assert.Equal(ControlIds.Back, captured.GetProperty("controlId").GetString());

        // 2. Capture and cancel with Esc: hook consumes Esc ((IntPtr)1), cancels, unhooks, restores CaptureSuspend
        harness.ClearEvents();
        harness.SendCommand("startCaptureKey", new { controlId = ControlIds.Y, slot = "longPress" });
        Assert.True(harness.KeyCapture.IsCapturing);
        Assert.True(harness.Engine.CaptureSuspend);

        IntPtr escResult = harness.KeyHook.SimulateKey(0, NativeConstants.WM_KEYDOWN, ActionCatalog.VkEscape, 0, IntPtr.Zero);
        Assert.Equal(new IntPtr(1), escResult);
        Assert.False(harness.KeyCapture.IsCapturing);
        Assert.False(harness.Engine.CaptureSuspend);
        Assert.False(harness.KeyHook.IsInstalled);

        var cancelled = Assert.Single(harness.GetEvents("capturedKey"));
        Assert.True(cancelled.GetProperty("cancelled").GetBoolean());
        Assert.Equal(ControlIds.Y, cancelled.GetProperty("controlId").GetString());
    }
}
