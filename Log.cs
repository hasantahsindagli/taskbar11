using System;
using System.IO;

namespace TaskbarMeterBand
{
    /// <summary>Ayar ve log dosyalarının klasörü: uygulamanın bulunduğu dizindeki "Setting" klasörü.</summary>
    public static class AppPaths
    {
        public static string Dir { get; } = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Setting");
    }

    /// <summary>Explorer içinde sessizce yutulan hataları <exe klasörü>\Setting\log.txt dosyasına yazar.</summary>
    internal static class Log
    {
        static string _last;

        public static void Write(object o)
        {
            try
            {
                string msg = o?.ToString() ?? "";
                if (msg == _last) return;   // aynı hatayı tekrar tekrar yazma
                _last = msg;

                string dir = AppPaths.Dir;
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "log.txt"),
                    DateTime.Now.ToString("s") + "  " + msg + Environment.NewLine);
            }
            catch { }
        }
    }
}
