using System;
using System.Threading;
using System.Windows;

namespace TaskbarMeterBand
{
    public partial class App : Application
    {
        private Mutex _mutex;
        private Win11HostContext _context;

        protected override async void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            bool created;
            _mutex = new Mutex(true, @"Local\TaskbarMeter.Win11.SingleInstance", out created);
            if (!created)
            {
                Shutdown();
                return;
            }

            System.Windows.Forms.Application.EnableVisualStyles();
            System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);
            DispatcherUnhandledException += (s, args) =>
            {
                Log.Write("WPF Dispatcher hatası: " + args.Exception);
                args.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += (s, args) =>
                Log.Write("Beklenmeyen hata: " + args.ExceptionObject);

            Log.Write("Windows 11 host başlatıldı; exe=" + Environment.ProcessPath);
            _context = new Win11HostContext(this);
            await _context.StartAsync();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try { _context?.Dispose(); } catch { }
            try { _mutex?.ReleaseMutex(); } catch { }
            _mutex?.Dispose();
            base.OnExit(e);
        }
    }
}
