using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace TaskbarMeterBand
{
    /// <summary>Fare eylemlerinin sistem tarafı: medya tuşları, Windows pencereleri, sentetik fare tıkı.</summary>
    internal static class MouseActions
    {
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);

        const byte VK_MEDIA_NEXT_TRACK = 0xB0, VK_MEDIA_PREV_TRACK = 0xB1, VK_MEDIA_PLAY_PAUSE = 0xB3;
        const uint KEYEVENTF_KEYUP = 2;
        const uint LEFTDOWN = 0x2, LEFTUP = 0x4, RIGHTDOWN = 0x8, RIGHTUP = 0x10, MIDDLEDOWN = 0x20, MIDDLEUP = 0x40;

        public static void MediaKey(MouseAction a)
        {
            // Windows'ta ayrı "oynat" ve "duraklat" tuşu yok; ikisi de oynat/duraklat tuşunu gönderir.
            byte vk = a == MouseAction.Next ? VK_MEDIA_NEXT_TRACK : a == MouseAction.Prev ? VK_MEDIA_PREV_TRACK : VK_MEDIA_PLAY_PAUSE;
            keybd_event(vk, 0, 0, UIntPtr.Zero);
            keybd_event(vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        public static void SoundDialog()
        {
            Start("rundll32.exe", "shell32.dll,Control_RunDLL mmsys.cpl,,0");   // Kayıttan yürütme sekmesi
        }

        public static void NetworkCenter()
        {
            Start("control.exe", "/name Microsoft.NetworkAndSharingCenter");
        }

        static void Start(string file, string args)
        {
            try { Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true }); }
            catch (Exception ex) { Log.Write("Başlatılamadı (" + file + "): " + ex.Message); }
        }

        /// <summary>İmlecin bulunduğu yere sentetik tık gönderir (arka planda, kısa gecikmeyle).</summary>
        public static void Click(MouseAction a)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    Thread.Sleep(80);
                    uint down = LEFTDOWN, up = LEFTUP;
                    if (a == MouseAction.MiddleClick) { down = MIDDLEDOWN; up = MIDDLEUP; }
                    else if (a == MouseAction.RightClick) { down = RIGHTDOWN; up = RIGHTUP; }
                    int n = a == MouseAction.DoubleClick ? 2 : 1;
                    for (int i = 0; i < n; i++)
                    {
                        mouse_event(down, 0, 0, 0, UIntPtr.Zero);
                        mouse_event(up, 0, 0, 0, UIntPtr.Zero);
                        if (i + 1 < n) Thread.Sleep(40);
                    }
                }
                catch (Exception ex) { Log.Write("Sentetik tık gönderilemedi: " + ex.Message); }
            });
        }
    }
}
