using System;
using System.Threading;
using System.Windows.Forms;

namespace TaskbarMeterBand
{
    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            bool created;
            using (var mutex = new Mutex(true, @"Local\TaskbarMeter.SingleInstance", out created))
            {
                if (!created) return;   // zaten çalışıyor

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += (s, e) => Log.Write("Arayüz hatası: " + e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("Beklenmeyen hata: " + e.ExceptionObject);

                Log.Write("Uygulama başladı; exe=" + Application.ExecutablePath + "; çalışma klasörü=" + Environment.CurrentDirectory);
                Application.Run(new HostContext());
                Log.Write("Uygulama kapandı");
            }
        }
    }
}
