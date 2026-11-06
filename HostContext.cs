using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TaskbarMeterBand
{
    /// <summary>
    /// Uygulamanın ana nesnesi: sistem tepsisi simgesi + menüsü, ve göstergeyi (MeterControl)
    /// görev çubuğuna (ReBarWindow32) gömüp yerleştiren zamanlayıcı.
    /// </summary>
    internal sealed class HostContext : ApplicationContext
    {
        readonly AppSettings _s = AppSettings.Current;
        readonly NotifyIcon _tray;
        readonly ContextMenuStrip _menu = new ContextMenuStrip();
        readonly ToolStripMenuItem _miShow;
        readonly ToolStripMenuItem _miAuto;
        readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 500 };
        readonly MessageSink _sink;

        MeterControl _meter;
        SettingsForm _form;
        IntPtr _rebar, _min;
        string _lastStatus;
        string _lastLayout;
        string _lastGeo;
        int _minRight0 = -1;     // Explorer'ın verdiği özgün düğme penceresi sağ ucu
        int _ourLeft = -1;       // bandın sol ucu (düğme penceresi buraya kadar daraltılır)
        bool _topLost;
        int _topLostCount;
        IntPtr _tray11;                                  // Win11: meter'ın bağlı olduğu Shell_TrayWnd
        readonly Win11Scanner _scanner = new Win11Scanner();   // Win11: UI Automation ölçümü (arka plan)
        bool _hidden11;
        bool _altSide11;                                 // Win11: yer kalmadığı için bant tercih edilenin karşı tarafında

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "TaskbarMeter";

        public HostContext()
        {
            Log.Write("Sürüm: v8 (Win10 + Win11; bant artık daralmaz/gizlenmez, yer kalmazsa diğer tarafa geçer); işletim sistemi=" + (OsInfo.IsWindows11 ? "Windows 11" : "Windows 10") + "; v5 özellikleri (ses sessize alma + tepsi çift tık + icon1/icon2) korunuyor; klasör=" + AppDomain.CurrentDomain.BaseDirectory);
            _miShow = new ToolStripMenuItem("Bandı göster");
            _miShow.Click += (s, e) => SetHidden(!_s.BandHidden);

            var miSettings = new ToolStripMenuItem("Ayarlar...");
            miSettings.Click += (s, e) => OpenSettings();

            _miAuto = new ToolStripMenuItem("Windows ile başlat");
            _miAuto.Click += (s, e) => SetAutostart(!IsAutostart());

            var miExit = new ToolStripMenuItem("Çıkış");
            miExit.Click += (s, e) => ExitApp();

            _menu.Items.AddRange(new ToolStripItem[]
            {
                _miShow, miSettings, new ToolStripSeparator(), _miAuto, new ToolStripSeparator(), miExit
            });
            _menu.Opening += (s, e) =>
            {
                _miShow.Checked = !_s.BandHidden;
                _miAuto.Checked = IsAutostart();
            };

            _tray = new NotifyIcon
            {
                Icon = LoadTrayIcon(_s.BandHidden),
                Text = "Taskbar Meter",
                ContextMenuStrip = _menu,
                Visible = true
            };
            _tray.DoubleClick += (s, e) => { Log.Write("Tepsi çift tık: göster/gizle"); SetHidden(!_s.BandHidden); };

            // Explorer yeniden başlarsa (TaskbarCreated) bant yeniden kurulur
            _sink = new MessageSink();
            _sink.TaskbarCreated += () => { Log.Write("TaskbarCreated alındı"); DropMeter(false); };

            _timer.Tick += (s, e) => Tick();
            _timer.Start();
        }

        // ---------- gömme / yerleşim ----------

        void Status(string msg)
        {
            if (msg == _lastStatus) return;
            _lastStatus = msg;
            Log.Write(msg);
        }

        void Tick()
        {
            try
            {
                // Windows 11: görev çubuğu XAML olduğu için ayrı yol (UI Automation). Win10 yolu aşağıda aynen durur.
                if (OsInfo.IsWindows11) { TickWin11(); return; }

                if (_s.BandHidden)
                {
                    if (_meter != null) DropMeter(true);
                    return;
                }

                IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
                IntPtr rebar = tray == IntPtr.Zero ? IntPtr.Zero : Native.FindWindowEx(tray, IntPtr.Zero, "ReBarWindow32", null);
                IntPtr min = rebar == IntPtr.Zero ? IntPtr.Zero : Native.FindWindowEx(rebar, IntPtr.Zero, "MSTaskSwWClass", null);

                if (min == IntPtr.Zero)
                {
                    if (_meter != null) DropMeter(false);
                    Status(tray == IntPtr.Zero ? "Görev çubuğu bulunamadı, bekleniyor" : "ReBarWindow32/MSTaskSwWClass bulunamadı, bekleniyor");
                    return;
                }

                if (_meter == null || _meter.IsDisposed || !_meter.IsHandleCreated || rebar != _rebar)
                {
                    DropMeter(false);
                    _rebar = rebar;
                    _min = min;
                    _minRight0 = -1; _ourLeft = -1; _lastGeo = null;
                    _meter = CreateMeter();
                }
                _min = min;

                CheckTopmost(tray);
                Layout();
            }
            catch (Exception ex) { Log.Write("Tick hatası: " + ex); }
        }

        // ---------- Windows 11 ----------

        void TickWin11()
        {
            if (_s.BandHidden)
            {
                _scanner.Stop();
                if (_meter != null) DropMeter(true);
                return;
            }
            _scanner.Start();

            IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
            if (tray == IntPtr.Zero)
            {
                if (_meter != null) DropMeter(false);
                Status("Görev çubuğu bulunamadı, bekleniyor");
                return;
            }

            // Explorer yeniden başlayınca Shell_TrayWnd değişir; bant yeni görev çubuğuna yeniden kurulur
            if (_meter == null || _meter.IsDisposed || !_meter.IsHandleCreated || tray != _tray11)
            {
                DropMeter(false);
                _tray11 = tray;
                _lastGeo = null;
                _hidden11 = false;
                _meter = CreateMeter();
            }

            CheckTopmost(tray);
            Layout11(tray);
        }

        /// <summary>
        /// Win11: göstergeyi doğrudan Shell_TrayWnd'nin çocuğu yapar (Deskband11Lib ile aynı yöntem) ve
        /// bildirim alanının hemen soluna koyar. Bant daraltılmaz/gizlenmez; yer kalmazsa (ortalı simgelerde) karşı tarafa geçer, o da yoksa görünür kalır.
        /// Win10'daki gibi görev düğmeleri penceresi daraltılmaz; Win11'de ona dokunmaya gerek yok, boşluğa yerleşilir.
        /// </summary>
        void Layout11(IntPtr tray)
        {
            if (_meter == null || _meter.IsDisposed || !_meter.IsHandleCreated) return;

            Native.RECT rc;
            if (!Native.GetClientRect(tray, out rc)) return;
            int rw = rc.Right, rh = rc.Bottom;
            if (rw <= 0 || rh <= 0) return;

            IntPtr h = _meter.Handle;
            bool newlyEmbedded = false;
            if (Native.GetParent(h) != tray)
            {
                if (Native.SetParent(h, tray) == IntPtr.Zero)
                {
                    Status("SetParent başarısız (hata " + Marshal.GetLastWin32Error() + "), tekrar denenecek");
                    return;
                }
                _meter.ResetScale();
                newlyEmbedded = true;
                _lastGeo = null;
                Log.Write("Bant Win11 görev çubuğuna gömüldü");
            }

            var scan = _scanner.Last;
            if (scan == null) { Status("Win11: görev çubuğu ölçümü bekleniyor"); return; }

            float scale = _meter.CurrentScale();
            if (scale <= 0f) scale = 1f;

            // Bant yüksekliği: 0 = otomatik (görev çubuğunun yüksekliği); sayı girilmişse doğrudan gerçek piksel olarak kullanılır.
            int bh = _s.BandHeight > 0 ? (int)Math.Round(_s.BandHeight) : rh;
            bh = Math.Max(8, Math.Min(rh, bh));
            int y = (rh - bh) / 2;

            // Ekran koordinatını görev çubuğu istemci koordinatına çevir
            Func<int, int> cx = sx =>
            {
                Native.RECT p = new Native.RECT { Left = sx, Top = 0, Right = sx, Bottom = 0 };
                Native.MapWindowPoints(IntPtr.Zero, tray, ref p, 2);
                return p.Left;
            };

            // Bildirim alanının sol ucu (sağ yerleşim için sağ sınır; sola dayalı görev çubuğunda sol yerleşim için de)
            int trayEdge = scan.TrayLeft > 0 ? cx(scan.TrayLeft) : rw - (int)(300 * scale);

            int gap = Math.Max(2, rh / 16);

            // 0 = otomatik (göstergelerin toplam genişliği, DPI'ya göre); sayı girilmişse doğrudan gerçek piksel olarak kullanılır.
            // Bant artık açık uygulama sayısına göre DARALTILMAZ ve GİZLENMEZ: genişliği sabittir (yalnızca görev çubuğunun kendisine sığar).
            int desired = _s.BandWidth > 0 ? (int)Math.Ceiling(_s.BandWidth) : _meter.DesiredWidth();
            int w = Math.Max(20, Math.Min(desired, rw - 2 * gap));

            // Sağ bölge: uygulama düğmelerinin sağ ucu ile bildirim alanı arası
            int rightL = Math.Max(0, scan.Ok ? cx(scan.ButtonsRight) : rw / 2 + (int)(200 * scale));
            int rightR = trayEdge;
            int rightAvail = rightR - rightL - 2 * gap;

            // Sol bölge: ortalı simgelerde sol uç (veya Widgets'ın sağı) ile Başlat arası; sola dayalıysa sağ bölge ile aynı boşluk
            int leftL, leftR;
            bool hasOtherSide = scan.Centered && scan.StartLeft > 0;
            if (hasOtherSide)
            {
                leftL = scan.WidgetsRight > 0 ? cx(scan.WidgetsRight) : 0;
                leftR = cx(scan.StartLeft);
            }
            else if (!scan.Centered && scan.Ok)
            {
                leftL = cx(scan.ButtonsRight);
                leftR = trayEdge;
            }
            else
            {
                leftL = 0;
                leftR = rw / 2 - (int)(200 * scale);
            }
            leftL = Math.Max(0, leftL);
            int leftAvail = leftR - leftL - 2 * gap;

            bool prefLeft = _s.BandPosition == BandSide.Sol;
            int prefAvail = prefLeft ? leftAvail : rightAvail;
            int otherAvail = prefLeft ? rightAvail : leftAvail;

            // Tercih edilen tarafta yer kalmadıysa ve simgeler ortalıysa bant diğer tarafa geçer (boşluk açılınca geri döner).
            // Geri dönüşte 40 px pay aranır ki sınırda ileri geri zıplamasın. İki tarafta da yer yoksa bant yine görünür kalır
            // (tercih edilen tarafta, düğmelerin üstünde); gizlenmez.
            bool useLeft = prefLeft;
            bool fitsPref = prefAvail >= w + (_altSide11 ? 40 : 0);
            if (fitsPref || _s.BandNoAutoSwitch || !hasOtherSide)
            {
                _altSide11 = false;
            }
            else if (otherAvail >= w)
            {
                _altSide11 = true;
                useLeft = !prefLeft;
            }
            else
            {
                _altSide11 = false;
            }
            if (_altSide11) useLeft = !prefLeft;

            int regionL = useLeft ? leftL : rightL;
            int regionR = useLeft ? leftR : rightR;
            int avail = useLeft ? leftAvail : rightAvail;
            bool overlap = avail < w;

            string state = string.Format("Win11 yerleşim: konum={0}{1} görevÇubuğu={2}x{3} bölge=({4}..{5}) boşluk={6} genişlik={7} çakışma={8} yükseklik={9} ölçek={10} ölçümTamam={11}",
                useLeft ? "sol" : "sağ", _altSide11 ? "(otomatik)" : "", rw, rh, regionL, regionR, avail, w, overlap, bh, scale, scan.Ok);

            int x = useLeft ? regionL + gap : regionR - gap - w;
            x = Math.Max(0, Math.Min(x, rw - w));

            _hidden11 = false;

            // Başka bir çocuk pencere (XAML köprüsü vb.) bandın üstüne çıktıysa tekrar en üste al
            if (Native11.GetWindow(tray, Native11.GW_CHILD) != h)
                Native.SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0,
                    Native11.SWP_NOMOVE | Native11.SWP_NOSIZE | Native.SWP_NOACTIVATE);

            string geo = x + "," + y + "," + w + "," + bh;
            if (newlyEmbedded || !Native.IsWindowVisible(h) || geo != _lastGeo)
            {
                _lastGeo = geo;
                Native.SetWindowPos(h, IntPtr.Zero, x, y, w, bh, Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            }

            state += string.Format(" bant=({0},{1},{2},{3})", x, y, w, bh);
            if (state != _lastLayout)
            {
                _lastLayout = state;
                Log.Write(state);
            }
        }

        MeterControl CreateMeter()
        {
            var m = new MeterControl(_s);
            m.ContextMenuStrip = _menu;
            m.SettingsRequested += OpenSettings;
            m.WidthChanged += w => Layout();
            IntPtr h = m.Handle;   // pencereyi şimdi oluştur
            Log.Write("Bant oluşturuldu");
            return m;
        }

        /// <summary>
        /// Göstergeyi rebar'ın sağ ucuna koyar, görev düğmeleri penceresini (MSTaskSwWClass) onun soluna kadar daraltır.
        /// Explorer düğme penceresini yeniden genişletirse bir sonraki zamanlayıcı turunda tekrar daraltılır.
        /// </summary>
        void Layout()
        {
            if (_meter == null || _meter.IsDisposed || !_meter.IsHandleCreated) return;
            if (!Native.IsWindow(_rebar) || !Native.IsWindow(_min)) return;

            Native.RECT rc;
            if (!Native.GetClientRect(_rebar, out rc)) return;
            int rw = rc.Right, rh = rc.Bottom;
            if (rw <= 0 || rh <= 0) return;
            if (rw < rh)
            {
                Status("Dikey görev çubuğu desteklenmiyor");
                return;
            }

            IntPtr h = _meter.Handle;
            bool newlyEmbedded = false;
            if (Native.GetParent(h) != _rebar)
            {
                if (Native.SetParent(h, _rebar) == IntPtr.Zero)
                {
                    Status("SetParent başarısız (hata " + Marshal.GetLastWin32Error() + "), tekrar denenecek");
                    return;
                }
                _meter.ResetScale();
                newlyEmbedded = true;
                _lastGeo = null;
                Log.Write("Bant görev çubuğuna gömüldü");
            }

            Native.RECT mr;
            if (!Native.GetWindowRect(_min, out mr)) return;
            Native.MapWindowPoints(IntPtr.Zero, _rebar, ref mr, 2);

            // Düğme penceresinin Explorer'ın verdiği özgün sağ ucu. Sağında başka deskband'ler olabilir;
            // bandı rebar'ın sağ ucuna değil, düğme penceresinin sağ ucuna koyarız ki onların üstüne binmesin.
            // Kendi hareketimizden etkilenmemesi için sağ ucu, rebar'daki bizim dışımızdaki
            // kardeş pencerelerin (başka deskband'ler) sol kenarından hesaplarız.
            int limit = rw;
            IntPtr sib = IntPtr.Zero;
            while ((sib = Native.FindWindowEx(_rebar, sib, null, null)) != IntPtr.Zero)
            {
                if (sib == h || sib == _min || !Native.IsWindowVisible(sib)) continue;
                Native.RECT sr;
                if (!Native.GetWindowRect(sib, out sr)) continue;
                Native.MapWindowPoints(IntPtr.Zero, _rebar, ref sr, 2);
                if (sr.Right - sr.Left < 2) continue;
                if (sr.Left >= mr.Left + 40 && sr.Left < limit) limit = sr.Left;
            }
            _minRight0 = limit;

            int avail = _minRight0 - mr.Left;
            int w = _meter.DesiredWidth();
            w = Math.Max(20, Math.Min(w, Math.Max(20, avail * 6 / 10)));
            int x = _minRight0 - w;

            if (Math.Abs(mr.Right - x) > 1)
                Native.MoveWindow(_min, mr.Left, mr.Top, Math.Max(0, x - mr.Left), mr.Bottom - mr.Top, true);
            _ourLeft = x;

            string geo = x + "," + w + "," + rh;
            if (newlyEmbedded || geo != _lastGeo)
            {
                _lastGeo = geo;
                Native.SetWindowPos(h, IntPtr.Zero, x, 0, w, rh, Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            }

            string state = string.Format("yerleşim: rebar={0}x{1} bant=({2},0,{3},{4}) düğmeler=({5}..{6}) özgünSağ={7}",
                rw, rh, x, w, rh, mr.Left, x, _minRight0);
            if (state != _lastLayout)
            {
                _lastLayout = state;
                Log.Write(state);
            }
        }

        /// <summary>
        /// Görev çubuğu "en üstte" (WS_EX_TOPMOST) stilini kaybederse pencereler üstüne çıkar.
        /// Sebebi bulmak için yalnızca log'a yazar (tam ekran uygulama varken kaybı normaldir).
        /// </summary>
        void CheckTopmost(IntPtr tray)
        {
            try
            {
                bool top = (Native.GetWindowLong(tray, -20) & 0x00000008) != 0;
                if (top) { _topLost = false; return; }
                if (_topLost) return;
                _topLost = true;
                _topLostCount++;

                IntPtr fg = Native.GetForegroundWindow();
                var cls = new System.Text.StringBuilder(128);
                if (fg != IntPtr.Zero) Native.GetClassName(fg, cls, cls.Capacity);
                bool full = false;
                Native.RECT fr;
                if (fg != IntPtr.Zero && Native.GetWindowRect(fg, out fr))
                {
                    var b = Screen.FromHandle(fg).Bounds;
                    full = fr.Left <= b.Left && fr.Top <= b.Top && fr.Right >= b.Right && fr.Bottom >= b.Bottom;
                }
                Log.Write(string.Format("UYARI: görev çubuğu 'en üstte' stilini kaybetti (#{0}) öndekiPencere='{1}' tamEkran={2}",
                    _topLostCount, cls, full));
            }
            catch (Exception ex) { Log.Write("Topmost kontrolü hatası: " + ex.Message); }
        }

        /// <summary>Düğme penceresini rebar'ın tamamına geri genişletir.</summary>
        void RestoreMin()
        {
            try
            {
                if (!Native.IsWindow(_rebar) || !Native.IsWindow(_min)) return;
                Native.RECT rc;
                if (!Native.GetClientRect(_rebar, out rc)) return;
                Native.RECT mr;
                if (!Native.GetWindowRect(_min, out mr)) return;
                Native.MapWindowPoints(IntPtr.Zero, _rebar, ref mr, 2);
                int right = _minRight0 > 0 ? _minRight0 : rc.Right;
                Native.MoveWindow(_min, mr.Left, mr.Top, Math.Max(0, right - mr.Left), mr.Bottom - mr.Top, true);
            }
            catch (Exception ex) { Log.Write("Düğmeler geri alınamadı: " + ex.Message); }
        }

        void DropMeter(bool restore)
        {
            if (restore) RestoreMin();
            if (_meter != null)
            {
                try { _meter.Dispose(); } catch { }
                _meter = null;
            }
            _ourLeft = -1; _lastGeo = null;
        }

        // ---------- menü işlemleri ----------

        void SetHidden(bool hidden)
        {
            _s.BandHidden = hidden;
            _s.Save();
            try { _tray.Icon = LoadTrayIcon(hidden); } catch (Exception ex) { Log.Write("Simge değişmedi: " + ex.Message); }
            if (hidden) DropMeter(true);
            else Tick();
        }

        void OpenSettings()
        {
            try
            {
                if (_form != null && !_form.IsDisposed) { _form.Activate(); return; }
                _form = new SettingsForm(_s, () => { if (_meter != null) _meter.Invalidate(); });
                _form.Show();
            }
            catch (Exception ex) { Log.Write("Ayarlar açılamadı: " + ex); }
        }

        static bool IsAutostart()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue(RunName) != null;
            }
            catch { return false; }
        }

        static void SetAutostart(bool on)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue(RunName, false);
                }
                // Görev Yöneticisi > Başlangıç'tan "Devre dışı" yapılmışsa Windows Run girdisini yok sayar; bu işareti temizle.
                using (var ak = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", true))
                {
                    if (ak != null && ak.GetValue(RunName) != null) ak.DeleteValue(RunName, false);
                }
                Log.Write("Windows ile başlat " + (on ? "açıldı: " + Application.ExecutablePath : "kapatıldı"));
            }
            catch (Exception ex) { Log.Write("Otomatik başlatma ayarı değişmedi: " + ex.Message); }
        }

        void ExitApp()
        {
            try
            {
                _timer.Stop();
                _scanner.Stop();
                DropMeter(true);
                if (_form != null && !_form.IsDisposed) _form.Close();
                _tray.Visible = false;
                _tray.Dispose();
                _sink.DestroyHandle();
            }
            catch (Exception ex) { Log.Write("Çıkış hatası: " + ex.Message); }
            ExitThread();
        }

        /// <summary>Exe ile aynı klasördeki icon1.ico (bant açık) / icon2.ico (bant gizli); yoksa üretilen simge.</summary>
        static Icon LoadTrayIcon(bool hidden)
        {
            try
            {
                string p = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, hidden ? "icon2.ico" : "icon1.ico");
                if (System.IO.File.Exists(p)) return new Icon(p, SystemInformation.SmallIconSize);
            }
            catch (Exception ex) { Log.Write("Simge okunamadı: " + ex.Message); }
            return MakeIcon();
        }

        static Icon MakeIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    using (var bg = new SolidBrush(Color.FromArgb(24, 24, 24))) g.FillEllipse(bg, 0, 0, 31, 31);
                    using (var b1 = new SolidBrush(ColorTranslator.FromHtml("#22C55E"))) g.FillRectangle(b1, 7, 14, 5, 11);
                    using (var b2 = new SolidBrush(ColorTranslator.FromHtml("#2196F3"))) g.FillRectangle(b2, 14, 7, 5, 18);
                    using (var b3 = new SolidBrush(ColorTranslator.FromHtml("#C026D3"))) g.FillRectangle(b3, 21, 11, 5, 14);
                }
                IntPtr hIcon = bmp.GetHicon();
                try { return (Icon)Icon.FromHandle(hIcon).Clone(); }
                finally { Native.DestroyIcon(hIcon); }
            }
        }

        /// <summary>
        /// Görünmez üst düzey pencere: "TaskbarCreated" yayınını yalnızca üst düzey pencereler alır
        /// (gömülü bant bir alt pencere olduğu için alamaz).
        /// </summary>
        sealed class MessageSink : NativeWindow
        {
            readonly uint _msg = Native.RegisterWindowMessage("TaskbarCreated");
            public event Action TaskbarCreated;

            public MessageSink() { CreateHandle(new CreateParams()); }

            protected override void WndProc(ref Message m)
            {
                if (_msg != 0 && (uint)m.Msg == _msg)
                {
                    try { TaskbarCreated?.Invoke(); } catch { }
                }
                base.WndProc(ref m);
            }
        }
    }

    internal static class Native
    {
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string cls, string name);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string name);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetParent(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetParent(IntPtr child, IntPtr newParent);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);

        [DllImport("user32.dll")]
        public static extern bool GetClientRect(IntPtr hwnd, out RECT r);

        [DllImport("user32.dll")]
        public static extern int MapWindowPoints(IntPtr from, IntPtr to, ref RECT pts, uint count);

        [DllImport("user32.dll")]
        public static extern bool MoveWindow(IntPtr hwnd, int x, int y, int w, int h, bool repaint);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern uint RegisterWindowMessage(string name);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hwnd);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        public static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder text, int max);
    }
}
