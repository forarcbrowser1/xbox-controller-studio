using System.Drawing;
using System.Windows.Forms;
using XboxControllerStudio.Core;
using Xunit;

namespace XboxControllerStudio.App.Tests;

public sealed class MainFormSmokeTests
{
    [Fact]
    public void MainForm_ConstructorAndResizeAndDispose_DoNotThrowNullReferenceInNormalOrBackgroundMode()
    {
        RunOnStaThread(() =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "XboxControllerStudio.MainForm.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                // Normal launch construction (sets MinimumSize & Size, firing OnResize)
                using (var form = new MainForm(
                    startBackground: false,
                    wakeEvent: null,
                    dataDirectory: tempDir,
                    startupManager: new InMemoryStartupManager(),
                    startHardwareLoop: false))
                {
                    Assert.Equal(new Size(1060, 680), form.MinimumSize);
                    Assert.Equal(new Size(1380, 860), form.Size);

                    form.Size = new Size(1200, 760);
                    Assert.Equal(new Size(1200, 760), form.Size);
                }

                // Background tray launch construction
                using (var bgForm = new MainForm(
                    startBackground: true,
                    wakeEvent: null,
                    dataDirectory: tempDir,
                    startupManager: new InMemoryStartupManager(),
                    startHardwareLoop: false))
                {
                    Assert.Equal(FormWindowState.Minimized, bgForm.WindowState);
                    Assert.False(bgForm.ShowInTaskbar);
                    Assert.False(bgForm.IsUiTelemetryVisible);
                    Assert.False(bgForm.IsWebViewControlVisible);
                }
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        });
    }

    [Fact]
    public void MainForm_TaskbarMinimizeAndRestore_TogglesUiAndWebViewVisibilitySafely()
    {
        RunOnStaThread(() =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "XboxControllerStudio.MainForm.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                using var form = new MainForm(
                    startBackground: false,
                    wakeEvent: null,
                    dataDirectory: tempDir,
                    startupManager: new InMemoryStartupManager(),
                    startHardwareLoop: false,
                    initializeWebViewOnLoad: false);

                // Keep test window invisible visually while exercising real Visible == true taskbar state transitions.
                form.Opacity = 0;
                form.ShowInTaskbar = false;
                form.Show();

                Assert.True(form.Visible);
                Assert.Equal(FormWindowState.Normal, form.WindowState);
                Assert.True(form.IsUiTelemetryVisible);
                Assert.True(form.IsWebViewControlVisible);

                // Minimize to taskbar -> stops telemetry and hides WebView2 control.
                form.WindowState = FormWindowState.Minimized;
                Application.DoEvents();

                Assert.Equal(FormWindowState.Minimized, form.WindowState);
                Assert.True(form.Visible);
                Assert.False(form.IsUiTelemetryVisible);
                Assert.False(form.IsWebViewControlVisible);

                // Allow scheduled SuspendWebViewWhenHiddenAsync delay (250ms) to complete safely when _webViewReady is false.
                Thread.Sleep(320);
                Application.DoEvents();
                Assert.False(form.IsUiTelemetryVisible);
                Assert.False(form.IsWebViewControlVisible);

                // Restore from taskbar -> restores WebView2 control visibility and telemetry.
                form.WindowState = FormWindowState.Normal;
                Application.DoEvents();

                Assert.Equal(FormWindowState.Normal, form.WindowState);
                Assert.True(form.Visible);
                Assert.True(form.IsUiTelemetryVisible);
                Assert.True(form.IsWebViewControlVisible);

                // Also verify Maximized -> Minimized -> Normal cycle.
                form.WindowState = FormWindowState.Maximized;
                Application.DoEvents();
                Assert.True(form.IsUiTelemetryVisible);
                Assert.True(form.IsWebViewControlVisible);

                form.WindowState = FormWindowState.Minimized;
                Application.DoEvents();
                Assert.False(form.IsUiTelemetryVisible);
                Assert.False(form.IsWebViewControlVisible);

                form.WindowState = FormWindowState.Normal;
                Application.DoEvents();
                Assert.True(form.IsUiTelemetryVisible);
                Assert.True(form.IsWebViewControlVisible);

                form.Close();
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        });
    }

    private static void RunOnStaThread(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                captured = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (captured != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(captured).Throw();
        }
    }
}
