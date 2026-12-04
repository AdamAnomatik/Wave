using System;
using System.Threading;
using System.Windows;

namespace Wave;

public partial class App : Application
{
    private Mutex? _instance;
    private EventWaitHandle? _wake;
    private RegisteredWaitHandle? _listener;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Wave.Widget.Show");
        _instance = new Mutex(true, @"Local\Wave.Widget.Single", out bool first);
        if (!first)
        {
            _wake.Set();
            Shutdown();
            return;
        }
        MainWindow = new Widget();
        _listener = ThreadPool.RegisterWaitForSingleObject(_wake, (_, _) =>
            Dispatcher.BeginInvoke(() => ((Widget)MainWindow).Reveal()), null, Timeout.Infinite, false);
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _listener?.Unregister(null);
        _wake?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
