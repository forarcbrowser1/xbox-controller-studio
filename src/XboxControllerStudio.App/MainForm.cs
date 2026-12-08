using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using XboxControllerStudio.Core;

namespace XboxControllerStudio.App;

public sealed class MainForm : Form, IFileDialogService, IWindowControlService
{
    private const string VirtualHostName = "app.xboxcontrollerstudio.local";
    private const int ResizeBorderThickness = 8;

    private readonly AppController? _controller;
    private readonly IpcBridge? _ipcBridge;
    private readonly TrayManager? _tray;
    private readonly WebView2? _webView;
    private readonly EventWaitHandle? _wakeEvent;
    private readonly RegisteredWaitHandle? _wakeRegistration;
    private readonly CancellationTokenSource _loopCts = new();
    private readonly Thread? _hardwareThread;

    private readonly bool _initializeWebViewOnLoad;
    private bool _startBackground;
    private bool _allowExit;
    private bool _webViewReady;
    private bool _webViewInitialized;
    private bool _webViewInitializing;

    public MainForm(bool startBackground, EventWaitHandle? wakeEvent)
        : this(startBackground, wakeEvent, dataDirectory: null, startupManager: null, startHardwareLoop: true, initializeWebViewOnLoad: true)
    {
    }

    internal MainForm(
        bool startBackground,
        EventWaitHandle? wakeEvent,
        string? dataDirectory,
        IStartupManager? startupManager,
        bool startHardwareLoop = true,
        bool initializeWebViewOnLoad = true)
    {
        _startBackground = startBackground;
        _wakeEvent = wakeEvent;
        _initializeWebViewOnLoad = initializeWebViewOnLoad;

        Text = "Xbox Controller Studio";
        Icon = AppIconFactory.CreateAppIcon();
        BackColor = Color.FromArgb(6, 8, 10);
        ForeColor = Color.FromArgb(248, 250, 252);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;

        var diagnostics = new DiagnosticsTracker();
        var store = new ProfileStore(dataDirectory: dataDirectory, diagnostics: diagnostics);
        store.LoadOrInitialize();

        var settings = store.GetSettings();
        var activeProfile = store.GetActiveProfile();

        // Respect saved startMinimizedToTray preference if not already passed --background
        if (!_startBackground && settings.StartMinimizedToTray)
        {
            _startBackground = true;
        }

        var xinput = new XInputProvider();
        var dispatcher = new ActionDispatcher(new SendInputDispatcher(), diagnostics);
        var windowProvider = new Win32WindowProvider();
        var autoSwitch = new WindowAutoSwitchService(windowProvider);
        var engine = new MapperEngine(xinput, dispatcher, diagnostics, activeProfile, settings, windowAutoSwitch: autoSwitch);
        var keyCapture = new KeyCaptureService(new Win32KeyCaptureHook(), suspend => engine.CaptureSuspend = suspend);
        var resolvedStartup = startupManager ?? new RegistryStartupManager();

        _controller = new AppController(
            store,
            engine,
            dispatcher,
            diagnostics,
            keyCapture,
            resolvedStartup,
            xinput,
            this,
            this);

        _ipcBridge = new IpcBridge(_controller, PostWebMessageToUi);

        _tray = new TrayManager(
            onOpenStudio: RestoreFromTray,
            onTogglePause: () => _controller?.TogglePausedFromHost(),
            onSwitchProfile: id => _controller?.SwitchProfileFromHost(id),
            onExit: ExitApplication);

        _controller.AttachTrayObserver((paused, profiles, activeId) =>
        {
            RunOnUiThread(() => _tray?.UpdateState(paused, profiles, activeId));
        });

        _webView = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = Color.FromArgb(6, 8, 10)
        };
        Controls.Add(_webView);

        // Set MinimumSize and Size after _controller/_tray/_webView exist so Form.OnResize never sees null fields.
        MinimumSize = new Size(1060, 680);
        Size = new Size(1380, 860);

        if (_wakeEvent != null)
        {
            _wakeRegistration = ThreadPool.RegisterWaitForSingleObject(
                _wakeEvent,
                (_, _) => RunOnUiThread(RestoreFromTray),
                state: null,
                millisecondsTimeOutInterval: Timeout.Infinite,
                executeOnlyOnce: false);
        }

        if (_startBackground)
        {
            WindowState = FormWindowState.Minimized;
            ShowInTaskbar = false;
            Opacity = 0;
            _webView.Visible = false;
            _controller.SetUiVisible(false);
        }

        if (startHardwareLoop)
        {
            // Dedicated 100Hz (10ms) hardware polling loop runs continuously even when minimized to tray.
            _hardwareThread = new Thread(RunHardwareLoop)
            {
                Name = "XboxControllerStudio.HardwareLoop",
                IsBackground = true
            };
            _hardwareThread.Start();
        }
    }

    public bool IsMaximized => WindowState == FormWindowState.Maximized;
    internal bool IsUiTelemetryVisible => _controller?.UiVisible ?? false;
    internal bool IsWebViewControlVisible => _webView?.Visible ?? false;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        NativeWindowMethods.ApplyDarkWindowAttributes(Handle);
    }

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);

        if (_startBackground)
        {
            // Keep WebView2 uninitialized in --background tray mode so zero renderer RAM is used until opened.
            if (_webView != null)
            {
                _webView.Visible = false;
            }
            Hide();
            Opacity = 1;
            return;
        }

        if (!_initializeWebViewOnLoad)
        {
            return;
        }

        await InitializeWebViewAsync();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        _controller?.OnHostDeactivated();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (IsDisposed || Disposing || _controller == null)
        {
            return;
        }

        SyncUiVisibilityWithWindowState();
        _controller.NotifyWindowStateChanged(IsMaximized);
    }

    private void SyncUiVisibilityWithWindowState()
    {
        if (IsDisposed || Disposing || _controller == null)
        {
            return;
        }

        if (WindowState == FormWindowState.Minimized)
        {
            _controller.SetUiVisible(false);
            if (_webView != null && !_webView.IsDisposed)
            {
                _webView.Visible = false;
            }
            if (!_loopCts.IsCancellationRequested)
            {
                _ = SuspendWebViewWhenHiddenAsync();
            }
            return;
        }

        if (Visible)
        {
            if (_webView != null && !_webView.IsDisposed)
            {
                _webView.Visible = true;
            }
            RestoreWebViewFromSuspension();
            _controller.SetUiVisible(true);
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _controller?.OnHostDeactivated();
        CleanupResources();
        base.OnFormClosing(e);
    }

    private void HideToTray()
    {
        _controller?.OnHostDeactivated();
        _controller?.SetUiVisible(false);
        if (_webView != null)
        {
            _webView.Visible = false;
        }
        Hide();
        ShowInTaskbar = false;
        _ = SuspendWebViewWhenHiddenAsync();
    }

    private async Task SuspendWebViewWhenHiddenAsync()
    {
        try
        {
            await Task.Delay(250, _loopCts.Token);
            if (IsDisposed ||
                Disposing ||
                (Visible && WindowState != FormWindowState.Minimized) ||
                !_webViewReady ||
                _webView?.CoreWebView2 == null)
            {
                return;
            }

            _webView.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            await _webView.CoreWebView2.TrySuspendAsync();
        }
        catch
        {
            // Ignore suspension failures when WebView2 is navigating, waking, or disposing.
        }
    }

    private void RestoreWebViewFromSuspension()
    {
        if (!_webViewReady || _webView == null || _webView.IsDisposed || _webView.CoreWebView2 == null)
        {
            return;
        }

        try
        {
            if (_webView.CoreWebView2.MemoryUsageTargetLevel != CoreWebView2MemoryUsageTargetLevel.Normal)
            {
                _webView.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
            }
        }
        catch
        {
            // Ignore restoration failures when WebView2 is navigating or disposing.
        }
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case NativeWindowMethods.WM_GETMINMAXINFO:
                HandleGetMinMaxInfo(m.LParam);
                m.Result = IntPtr.Zero;
                return;

            case NativeWindowMethods.WM_NCHITTEST:
                base.WndProc(ref m);
                if (WindowState == FormWindowState.Normal && m.Result == (IntPtr)NativeWindowMethods.HTCLIENT)
                {
                    int hit = HitTestResizeBorder(PointToClient(Cursor.Position));
                    if (hit != NativeWindowMethods.HTCLIENT)
                    {
                        m.Result = (IntPtr)hit;
                    }
                }
                return;
        }

        base.WndProc(ref m);
    }

    private void HandleGetMinMaxInfo(IntPtr lParam)
    {
        var mmi = Marshal.PtrToStructure<NativeWindowMethods.MINMAXINFO>(lParam);
        IntPtr monitor = NativeWindowMethods.MonitorFromWindow(Handle, NativeWindowMethods.MONITOR_DEFAULTTONEAREST);
        if (monitor != IntPtr.Zero)
        {
            var info = new NativeWindowMethods.MONITORINFO
            {
                cbSize = Marshal.SizeOf<NativeWindowMethods.MONITORINFO>()
            };

            if (NativeWindowMethods.GetMonitorInfo(monitor, ref info))
            {
                var work = info.rcWork;
                var mon = info.rcMonitor;
                mmi.ptMaxPosition.x = Math.Abs(work.left - mon.left);
                mmi.ptMaxPosition.y = Math.Abs(work.top - mon.top);
                mmi.ptMaxSize.x = Math.Abs(work.right - work.left);
                mmi.ptMaxSize.y = Math.Abs(work.bottom - work.top);
            }
        }

        mmi.ptMinTrackSize.x = MinimumSize.Width;
        mmi.ptMinTrackSize.y = MinimumSize.Height;
        Marshal.StructureToPtr(mmi, lParam, fDeleteOld: true);
    }

    private int HitTestResizeBorder(Point clientPoint)
    {
        bool left = clientPoint.X <= ResizeBorderThickness;
        bool right = clientPoint.X >= ClientSize.Width - ResizeBorderThickness;
        bool top = clientPoint.Y <= ResizeBorderThickness;
        bool bottom = clientPoint.Y >= ClientSize.Height - ResizeBorderThickness;

        if (top && left) return NativeWindowMethods.HTTOPLEFT;
        if (top && right) return NativeWindowMethods.HTTOPRIGHT;
        if (bottom && left) return NativeWindowMethods.HTBOTTOMLEFT;
        if (bottom && right) return NativeWindowMethods.HTBOTTOMRIGHT;
        if (left) return NativeWindowMethods.HTLEFT;
        if (right) return NativeWindowMethods.HTRIGHT;
        if (top) return NativeWindowMethods.HTTOP;
        if (bottom) return NativeWindowMethods.HTBOTTOM;

        return NativeWindowMethods.HTCLIENT;
    }

    private async Task InitializeWebViewAsync()
    {
        if (_webViewInitialized || _webViewInitializing || IsDisposed || _webView == null)
        {
            return;
        }

        _webViewInitializing = true;
        try
        {
            // Pin WebView2 UserDataFolder outside the MSI install directory (%LocalAppData%).
            string userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "XboxControllerStudio",
                "WebView2");
            Directory.CreateDirectory(userDataFolder);

            var environment = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null,
                userDataFolder: userDataFolder,
                options: new CoreWebView2EnvironmentOptions());

            await _webView.EnsureCoreWebView2Async(environment);

            var core = _webView.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
#if DEBUG
            core.Settings.AreDevToolsEnabled = true;
#else
            core.Settings.AreDevToolsEnabled = false;
#endif

            core.WebMessageReceived += OnWebMessageReceived;
            _webViewReady = true;
            _webViewInitialized = true;

            string wwwrootPath = Path.Combine(AppContext.BaseDirectory, "wwwroot");
            string indexPath = Path.Combine(wwwrootPath, "index.html");
            if (Directory.Exists(wwwrootPath) && File.Exists(indexPath))
            {
                core.SetVirtualHostNameToFolderMapping(
                    VirtualHostName,
                    wwwrootPath,
                    CoreWebView2HostResourceAccessKind.Allow);
                core.Navigate($"https://{VirtualHostName}/index.html");
            }
            else
            {
                core.NavigateToString(BuildMissingUiFallbackHtml(wwwrootPath));
            }

            if (!Visible || WindowState == FormWindowState.Minimized)
            {
                _controller?.SetUiVisible(false);
                if (_webView != null && !_webView.IsDisposed)
                {
                    _webView.Visible = false;
                }
                _ = SuspendWebViewWhenHiddenAsync();
            }
        }
        catch (Exception ex)
        {
            ShowWebViewRuntimeErrorDialog(ex);
        }
        finally
        {
            _webViewInitializing = false;
        }
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string? raw = null;
        try
        {
            raw = e.TryGetWebMessageAsString();
        }
        catch
        {
            raw = e.WebMessageAsJson;
        }

        if (string.IsNullOrWhiteSpace(raw))
        {
            raw = e.WebMessageAsJson;
        }

        if (!string.IsNullOrWhiteSpace(raw))
        {
            _ipcBridge?.HandleIncomingMessage(raw);
        }
    }

    private void PostWebMessageToUi(string json)
    {
        RunOnUiThread(() =>
        {
            if (_webViewReady && !IsDisposed && _webView?.CoreWebView2 != null)
            {
                _webView.CoreWebView2.PostWebMessageAsJson(json);
            }
        });
    }

    private void RunHardwareLoop()
    {
        NativeWindowMethods.timeBeginPeriod(1);
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(10));
            while (!_loopCts.IsCancellationRequested)
            {
                _controller?.TickHardware();
                if (!timer.WaitForNextTickAsync(_loopCts.Token).AsTask().GetAwaiter().GetResult())
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
        finally
        {
            NativeWindowMethods.timeEndPeriod(1);
        }
    }

    private void RestoreFromTray()
    {
        if (IsDisposed)
        {
            return;
        }

        if (_webView != null)
        {
            _webView.Visible = true;
        }
        Show();
        ShowInTaskbar = true;
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }

        Opacity = 1;
        Activate();
        BringToFront();

        if (_initializeWebViewOnLoad && !_webViewInitialized && !_webViewInitializing)
        {
            _ = InitializeWebViewAsync();
        }
        else
        {
            RestoreWebViewFromSuspension();
        }

        _controller?.SetUiVisible(true);
    }

    private void ExitApplication()
    {
        _allowExit = true;
        Close();
    }

    private void RunOnUiThread(Action action)
    {
        if (_allowExit && IsDisposed)
        {
            return;
        }

        try
        {
            if (!IsHandleCreated || IsDisposed)
            {
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke(action);
            }
            else
            {
                action();
            }
        }
        catch (ObjectDisposedException)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CleanupResources();
        }

        base.Dispose(disposing);
    }

    private void CleanupResources()
    {
        if (_loopCts.IsCancellationRequested)
        {
            return;
        }

        _loopCts.Cancel();
        try
        {
            if (_hardwareThread != null && _hardwareThread.IsAlive)
            {
                _hardwareThread.Join(millisecondsTimeout: 500);
            }
        }
        catch
        {
        }

        _wakeRegistration?.Unregister(null);
        _controller?.Dispose();
        _tray?.Dispose();
        _loopCts.Dispose();
    }

    private void ShowWebViewRuntimeErrorDialog(Exception ex)
    {
        string message =
            "Xbox Controller Studio requires the Microsoft Edge WebView2 Runtime to display its interface.\n\n" +
            $"Details: {ex.Message}\n\n" +
            "Click Yes to open the official Microsoft Edge WebView2 download page, or No to keep running controller mapping in the system tray.";

        DialogResult choice = MessageBox.Show(
            this,
            message,
            "WebView2 Runtime Unavailable — Xbox Controller Studio",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Error);

        if (choice == DialogResult.Yes)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "https://developer.microsoft.com/en-us/microsoft-edge/webview2/",
                    UseShellExecute = true
                });
            }
            catch
            {
            }
        }
    }

    private static string BuildMissingUiFallbackHtml(string wwwrootPath)
    {
        string escaped = System.Net.WebUtility.HtmlEncode(wwwrootPath);
        const string template = """
        <!doctype html>
        <html lang="en">
        <head>
          <meta charset="utf-8" />
          <title>Xbox Controller Studio</title>
          <style>
            body {
              margin: 0; height: 100vh; display: grid; place-items: center;
              background: #06080a; color: #f8fafc; font-family: "Segoe UI", system-ui, sans-serif;
            }
            .card {
              max-width: 560px; padding: 28px 32px; background: #0d1014;
              border: 1px solid #1e242b; border-radius: 12px;
            }
            h1 { margin: 0 0 10px; font-size: 20px; color: #22c55e; }
            p { margin: 8px 0; color: #9ca3af; line-height: 1.5; font-size: 14px; }
            code { color: #e2e8f0; background: #13171d; padding: 2px 6px; border-radius: 4px; }
            .actions { margin-top: 18px; display: flex; gap: 10px; }
            button {
              background: #13171d; color: #f8fafc; border: 1px solid #232a33;
              padding: 8px 14px; border-radius: 6px; cursor: pointer; font-weight: 600;
            }
            button:hover { border-color: #22c55e; }
          </style>
        </head>
        <body>
          <div class="card">
            <h1>Xbox Controller Studio — UI Bundle Pending</h1>
            <p>The native hardware mapping engine is active, but the compiled UI assets were not found in <code>__WWWROOT_PATH__</code>.</p>
            <p>Build the frontend with <code>npm --prefix src/ui run build</code> and rebuild the app to bundle <code>wwwroot/</code>.</p>
            <div class="actions">
              <button onclick="window.chrome?.webview?.postMessage(JSON.stringify({type:'windowControl',payload:{action:'minimize'}}))">Minimize</button>
              <button onclick="window.chrome?.webview?.postMessage(JSON.stringify({type:'windowControl',payload:{action:'close'}}))">Hide to Tray</button>
            </div>
          </div>
        </body>
        </html>
        """;
        return template.Replace("__WWWROOT_PATH__", escaped, StringComparison.Ordinal);
    }

    // --- IFileDialogService ---

    string? IFileDialogService.OpenProfileJson()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Import Xbox Controller Profile",
            Filter = "JSON Profile (*.json)|*.json|All Files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        return dialog.ShowDialog(this) == DialogResult.OK
            ? File.ReadAllText(dialog.FileName)
            : null;
    }

    bool IFileDialogService.SaveProfileJson(string suggestedFileName, string jsonContent, out string? savedPath)
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Export Xbox Controller Profile",
            Filter = "JSON Profile (*.json)|*.json|All Files (*.*)|*.*",
            FileName = suggestedFileName,
            DefaultExt = "json",
            AddExtension = true
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            File.WriteAllText(dialog.FileName, jsonContent);
            savedPath = dialog.FileName;
            return true;
        }

        savedPath = null;
        return false;
    }

    // --- IWindowControlService ---

    void IWindowControlService.Minimize()
    {
        RunOnUiThread(() => WindowState = FormWindowState.Minimized);
    }

    void IWindowControlService.ToggleMaximize()
    {
        RunOnUiThread(() =>
        {
            WindowState = WindowState == FormWindowState.Maximized
                ? FormWindowState.Normal
                : FormWindowState.Maximized;
        });
    }

    void IWindowControlService.CloseWindow()
    {
        RunOnUiThread(HideToTray);
    }

    void IWindowControlService.StartDrag()
    {
        RunOnUiThread(() =>
        {
            if (WindowState == FormWindowState.Maximized)
            {
                return;
            }

            NativeWindowMethods.ReleaseCapture();
            NativeWindowMethods.SendMessage(
                Handle,
                NativeWindowMethods.WM_NCLBUTTONDOWN,
                new IntPtr(NativeWindowMethods.HTCAPTION),
                IntPtr.Zero);
        });
    }
}
