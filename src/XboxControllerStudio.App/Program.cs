using System.Windows.Forms;

namespace XboxControllerStudio.App;

internal static class Program
{
    public const string SingleInstanceMutexName = @"Global\XboxControllerStudio_SingleInstance";
    public const string WakeEventName = @"Global\XboxControllerStudio_Wake";

    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        using var wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName);

        if (!createdNew)
        {
            try
            {
                wakeEvent.Set();
            }
            catch
            {
            }

            return;
        }

        bool startBackground = args.Any(a => string.Equals(a, "--background", StringComparison.OrdinalIgnoreCase));

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        using var mainForm = new MainForm(startBackground, wakeEvent);
        Application.Run(mainForm);
    }
}
