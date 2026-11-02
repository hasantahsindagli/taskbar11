using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using Microsoft.Win32;

namespace TaskbarMeterBand
{
    /// <summary>İşletim sistemi sürümü. Win11 = yapı numarası 22000 ve üstü.</summary>
    internal static class OsInfo
    {
        static bool? _w11;

        public static bool IsWindows11
        {
            get
            {
                if (_w11.HasValue) return _w11.Value;
                bool r = false;
                try
                {
                    using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                    {
                        int build;
                        if (k != null && int.TryParse(Convert.ToString(k.GetValue("CurrentBuildNumber")), out build))
                            r = build >= 22000;
                    }
                }
                catch { }
                _w11 = r;
                return r;
            }
        }
    }

    internal static class Native11
    {
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint GW_CHILD = 5;

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hwnd, int cmd);
    }

    /// <summary>Win11 görev çubuğu ölçümünün sonucu (ekran piksel koordinatları).</summary>
    internal sealed class TrayScan
    {
        public bool Ok;            // UI Automation ile en az bir görev düğmesi bulundu
        public int ButtonsRight;   // Başlat + sabitlenmiş/açık uygulama düğmelerinin sağ ucu
        public int TrayLeft;       // bildirim alanının sol ucu (0 = bilinmiyor)
        public bool Centered;      // görev çubuğu simgeleri ortalı mı (false = sola dayalı)
        public int StartLeft;      // Başlat düğmesinin sol ucu (0 = bulunamadı)
        public int WidgetsRight;   // Başlat'ın solundaki Widgets düğmesinin sağ ucu (0 = yok)
        public string Note;        // log için özet
    }

    /// <summary>
    /// Win11 görev çubuğu XAML ile çizildiği için düğme genişlikleri pencere hiyerarşisinden okunamaz.
    /// Deskband11Lib'in yaptığı gibi UI Automation ile Başlat/uygulama düğmelerinin ve bildirim alanının
    /// konumu ölçülür. Ölçüm arayüz iş parçacığını bekletmemek için arka planda yapılır, sonuç önbellekte tutulur.
    /// </summary>
    internal sealed class Win11Scanner
    {
        sealed class Run { public volatile bool Stop; }
        sealed class Item { public string Aid, Cls; public int L, T, R, B; }

        readonly int _pid = Process.GetCurrentProcess().Id;
        volatile TrayScan _last;
        Run _run;

        public TrayScan Last { get { return _last; } }

        public void Start()
        {
            if (_run != null) return;
            var run = new Run();
            _run = run;
            var t = new Thread(() => Loop(run)) { IsBackground = true, Name = "TaskbarMeterUia" };
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        }

        public void Stop()
        {
            var r = _run;
            _run = null;
            if (r != null) r.Stop = true;
        }

        void Loop(Run run)
        {
            string lastNote = null;
            while (!run.Stop)
            {
                TrayScan res;
                try { res = Scan(); }
                catch (Exception ex)
                {
                    res = new TrayScan { Note = "UI Automation hatası: " + ex.GetType().Name + ": " + ex.Message };
                }
                if (res != null)
                {
                    _last = res;
                    if (res.Note != lastNote) { lastNote = res.Note; Log.Write("Win11 ölçüm: " + res.Note); }
                }
                for (int i = 0; i < 5 && !run.Stop; i++) Thread.Sleep(100);
            }
        }

        static bool IsTrayId(string aid)
        {
            return aid == "SystemTrayIcon" || aid == "NotifyItemIcon" || aid == "ClockButton" ||
                   aid == "NotificationCenterButton" || aid == "ControlCenterButton";
        }

        static bool IsButtonId(string aid)
        {
            return aid == "StartButton" || aid == "WidgetsButton" || aid == "SearchButton" ||
                   aid == "SearchBox" || aid == "TaskViewButton" || aid == "CopilotButton";
        }

        TrayScan Scan()
        {
            IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
            if (tray == IntPtr.Zero) return null;
            Native.RECT tr;
            if (!Native.GetWindowRect(tray, out tr)) return null;
            int trayW = tr.Right - tr.Left;

            // Bildirim alanının kendi penceresi (ana görev çubuğunda var)
            int hwndLeft = 0;
            IntPtr tn = Native.FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
            if (tn != IntPtr.Zero && Native.IsWindowVisible(tn))
            {
                Native.RECT nr;
                if (Native.GetWindowRect(tn, out nr) && nr.Right - nr.Left > 4 && nr.Left > tr.Left + trayW / 2)
                    hwndLeft = nr.Left;
            }

            // UI Automation: görev çubuğunun tüm alt öğeleri, tek istekte önbelleğe alınarak
            var items = new List<Item>();
            var root = AutomationElement.FromHandle(tray);
            var cr = new CacheRequest { TreeScope = TreeScope.Element };
            cr.Add(AutomationElement.BoundingRectangleProperty);
            cr.Add(AutomationElement.AutomationIdProperty);
            cr.Add(AutomationElement.ClassNameProperty);
            cr.Add(AutomationElement.ProcessIdProperty);
            cr.Add(AutomationElement.IsOffscreenProperty);
            AutomationElementCollection col;
            using (cr.Activate())
                col = root.FindAll(TreeScope.Descendants, Condition.TrueCondition);

            foreach (AutomationElement e in col)
            {
                try
                {
                    var ci = e.Cached;
                    if (ci.ProcessId == _pid) continue;      // bizim kendi bandımız
                    if (ci.IsOffscreen) continue;
                    var r = ci.BoundingRectangle;
                    if (r.IsEmpty || r.Width < 4 || r.Height < 4) continue;
                    items.Add(new Item
                    {
                        Aid = ci.AutomationId ?? "",
                        Cls = ci.ClassName ?? "",
                        L = (int)Math.Round(r.Left),
                        T = (int)Math.Round(r.Top),
                        R = (int)Math.Round(r.Right),
                        B = (int)Math.Round(r.Bottom)
                    });
                }
                catch { }   // öğe ölçüm sırasında kayboldu
            }

            // Bildirim alanının sol ucu: pencere ve UIA'dan gelen değerlerin küçüğü
            int uiaTrayLeft = 0;
            foreach (var it in items)
                if (IsTrayId(it.Aid) && (uiaTrayLeft == 0 || it.L < uiaTrayLeft)) uiaTrayLeft = it.L;
            int trayLeft = (hwndLeft > 0 && uiaTrayLeft > 0) ? Math.Min(hwndLeft, uiaTrayLeft) : Math.Max(hwndLeft, uiaTrayLeft);

            int startLeft = 0, widgetsRight = 0;
            foreach (var it in items)
            {
                if (it.Aid == "StartButton") startLeft = it.L;
                else if (it.Aid == "WidgetsButton") widgetsRight = it.R;
            }
            if (startLeft > 0 && widgetsRight > startLeft) widgetsRight = 0;   // Widgets Başlat'ın solunda değilse yok say
            bool centered;
            object al = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAl", null);
            if (al is int) centered = (int)al != 0;
            else centered = startLeft > 0 && startLeft > tr.Left + trayW / 4;

            // Düğme grubunun sağ ucu: kapsayıcılar (çok geniş öğeler) ve bildirim alanı hariç
            int buttonsRight = 0, used = 0;
            int limit = trayLeft > 0 ? trayLeft : tr.Left + (int)(trayW * 0.75);
            var sb = new StringBuilder();
            foreach (var it in items)
            {
                if (IsTrayId(it.Aid)) continue;
                int w = it.R - it.L, h = it.B - it.T;
                if (w > trayW * 0.6) continue;
                if (!IsButtonId(it.Aid) && w > h * 2.5) continue;
                if (it.R > limit + 2) continue;
                used++;
                if (it.R > buttonsRight) buttonsRight = it.R;
                if (used <= 10) sb.Append(' ').Append(it.Aid.Length > 0 ? it.Aid : it.Cls).Append('[').Append(it.L).Append("..").Append(it.R).Append(']');
            }

            return new TrayScan
            {
                Ok = used > 0,
                ButtonsRight = buttonsRight,
                TrayLeft = trayLeft,
                Centered = centered,
                StartLeft = startLeft,
                WidgetsRight = widgetsRight,
                Note = string.Format("öğe={0} düğme={1} düğmeSağ={2} bildirimSol={3} (pencere={4}, uia={5}) görevÇubuğu=({6}..{7}) ortalı={8} başlatSol={9} widgetSağ={10}{11}",
                    items.Count, used, buttonsRight, trayLeft, hwndLeft, uiaTrayLeft, tr.Left, tr.Right, centered, startLeft, widgetsRight, sb)
            };
        }
    }
}
