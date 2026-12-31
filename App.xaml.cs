using System.Windows;

namespace LegendsIdleLauncher;

public partial class App : Application
{
    private Mutex? _instance;
    private EventWaitHandle? _activate;
    private RegisteredWaitHandle? _listener;

    protected override void OnStartup(StartupEventArgs e)
    {
        const string key = @"Local\LegendsIdleLauncher.Desktop";
        _activate = new EventWaitHandle(false, EventResetMode.AutoReset, key + ".Show");
        _instance = new Mutex(false, key, out bool first);
        if (!first)
        {
            _activate.Set();
            Shutdown();
            return;
        }

        // Only the primary instance should create a window during startup.
        StartupUri = new Uri("src/Shell/MainWindow.xaml", UriKind.Relative);
        _listener = ThreadPool.RegisterWaitForSingleObject(_activate, (_, _) =>
            Dispatcher.InvokeAsync(() => (MainWindow as LegendsIdleLauncher.MainWindow)?.RestoreLauncher()),
            null, Timeout.Infinite, false);
        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _listener?.Unregister(null);
        _activate?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
