using System;
using System.Diagnostics;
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
        DispatcherUnhandledException += (_, args) =>
        {
            Trace.WriteLine($"Wave unhandled UI error: {args.Exception}");
            args.Handled = true;
        };

        _wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Wave.Widget.Show");
        _instance = new Mutex(true, @"Local\Wave.Widget.Single", out bool first);
        if (!first)
        {
            _wake.Set();
            Shutdown();
            return;
        }

        var widget = new Widget();
        MainWindow = widget;
        _listener = ThreadPool.RegisterWaitForSingleObject(_wake, (_, _) =>
        {
            if (widget.IsClosing) return;
            Dispatcher.BeginInvoke(() =>
            {
                if (!widget.IsClosing)
                    widget.Reveal();
            });
        }, null, Timeout.Infinite, false);
        widget.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _listener?.Unregister(null);
        _wake?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
