using System.Windows.Forms;

namespace nin9;

internal static class Program
{
    // a second copy sets this and quits, the running tray opens settings
    public const string WakeName = @"Local\NIN9ShowSettings";

    [STAThread]
    private static void Main()
    {
        using var only = new Mutex(true, @"Local\NIN9SingleInstance", out bool first);
        if (!first)
        {
            try
            {
                using var wake = EventWaitHandle.OpenExisting(WakeName);
                wake.Set();
            }
            catch
            {
                // still starting up. nothing to poke
            }
            return;
        }

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Log.Error("ui thread", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log.Error("unhandled", e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString()));
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error("task", e.Exception);
            e.SetObserved();
        };

        Log.Write($"starting {TrayApp.GetVersion()} on {Environment.OSVersion}");

        ApplicationConfiguration.Initialize();
        using var app = new TrayApp();
        Application.Run(app);

        Log.Write("exit");
    }
}
