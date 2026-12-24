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
            // Çıkıştan hemen sonra yeniden açılırsa eski kopya kapanış işlerini (Explorer'dan bandı kaldırma) bitirene
            // kadar bekle; beklemeden çıkmak, yeni kopyanın sessizce hiç açılmamasına yol açıyordu.
            using (var mutex = new Mutex(false, @"Local\TaskbarMeter.SingleInstance"))
            {
                bool owned;
                try { owned = mutex.WaitOne(8000); }
                catch (AbandonedMutexException) { owned = true; }   // önceki kopya aniden sonlandırıldı
                if (!owned) return;   // gerçekten çalışıyor

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += (s, e) => Log.Write("Arayüz hatası: " + e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("Beklenmeyen hata: " + e.ExceptionObject);

                Log.Write("Uygulama başladı; exe=" + Application.ExecutablePath + "; çalışma klasörü=" + Environment.CurrentDirectory);
                Application.Run(new HostContext());
                Log.Write("Uygulama kapandı");
                try { mutex.ReleaseMutex(); } catch { }
            }
            Environment.Exit(0);   // arkada kalan bir iş parçacığı süreci açık tutmasın
        }
    }
}
