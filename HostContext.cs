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

        // Win11 XAML kancası (TaskbarMeterHook.dll): bant Explorer'ın içinde, yeri ayrılmış bir XAML Image'dır
        HookBridge _bridge;
        string _layoutKey;
        int _fw, _fh;                // yayınlanan kare boyutu (piksel)
        int _hookTick;
        bool _attachRequested;
        static string HookPath { get { return System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, HookBridge.DllName); } }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "TaskbarMeter";

        public HostContext()
        {
            Log.Write("Sürüm: v11 (Win11 XAML kancası: Explorer içinde yeri ayrılmış bant; DLL yoksa eski gömme yolu); işletim sistemi=" + (OsInfo.IsWindows11 ? "Windows 11" : "Windows 10") + "; v5 özellikleri (ses sessize alma + tepsi çift tık + icon1/icon2) korunuyor; klasör=" + AppDomain.CurrentDomain.BaseDirectory);
            _miShow = new ToolStripMenuItem(UiText.T("Bandı göster", _s));
            _miShow.Click += (s, e) => SetHidden(!_s.BandHidden);

            var miSettings = new ToolStripMenuItem(UiText.T("Ayarlar...", _s));
            miSettings.Click += (s, e) => OpenSettings();

            _miAuto = new ToolStripMenuItem(UiText.T("Windows ile başlat", _s));
            _miAuto.Click += (s, e) => SetAutostart(!IsAutostart());

            var miUninstall = new ToolStripMenuItem(UiText.T("Kaldır...", _s));
            miUninstall.Click += (s, e) => Uninstall();

            var miExit = new ToolStripMenuItem(UiText.T("Çıkış", _s));
            miExit.Click += (s, e) => ExitApp();

            _menu.Items.AddRange(new ToolStripItem[]
            {
                _miShow, miSettings, new ToolStripSeparator(), _miAuto, miUninstall, new ToolStripSeparator(), miExit
            });
            _menu.Opening += (s, e) =>
            {
                _miShow.Text = UiText.T("Bandı göster", _s);
                _miAuto.Text = UiText.T("Windows ile başlat", _s);
                miSettings.Text = UiText.T("Ayarlar...", _s);
                miUninstall.Text = UiText.T("Kaldır...", _s);
                miExit.Text = UiText.T("Çıkış", _s);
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
                if (OsInfo.IsWindows11)
                {
                    if (_bridge != null || System.IO.File.Exists(HookPath)) TickHook(); else TickWin11();
                    return;
                }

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

        // ---------- Windows 11: XAML kancası ----------

        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);

        void TickHook()
        {
            if (_bridge == null)
            {
                _bridge = new HookBridge();
                _bridge.Wheel += d => { if (_meter != null) _meter.InjectWheel(d); };
                _bridge.DoubleClick += x => { if (_meter != null) _meter.InjectButton(MouseTrigger.SolCift, x); };
                _bridge.RightClick += x => { if (_meter != null) _meter.InjectButton(MouseTrigger.Sag, x); else ShowBandMenu(); };
                _bridge.Button += (t, x) =>
                {
                    if (_meter == null) return;
                    _meter.InjectButton(t == 4 ? MouseTrigger.SolTek : t == 5 ? MouseTrigger.Orta : t == 6 ? MouseTrigger.X1 : MouseTrigger.X2, x);
                };
                _attachRequested = false;
            }
            if (!_bridge.Ok) { Status("Hook köprüsü kurulamadı"); return; }

            if (_s.BandHidden)
            {
                _bridge.SetVisible(false);
                if (_meter != null) { try { _meter.Dispose(); } catch { } _meter = null; _layoutKey = null; }
                return;
            }

            IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
            if (tray == IntPtr.Zero)
            {
                _bridge.SetVisible(false);
                Status("Görev çubuğu bulunamadı, bekleniyor");
                return;
            }
            if (tray != _tray11) { _tray11 = tray; _attachRequested = false; _layoutKey = null; }

            // Kanca Explorer'da yüklü mü? (ilk turda ve sonra ~2 sn'de bir kontrol edilir)
            if (!_attachRequested || ++_hookTick % 4 == 0)
            {
                if (_bridge.EnsureInjected(HookPath) && !_attachRequested) { _bridge.RequestAttach(); _attachRequested = true; }
            }

            uint dpi = 0;
            try { dpi = GetDpiForWindow(tray); } catch { }
            float scale = dpi > 0 ? dpi / 96f : 1f;

            if (_meter == null || _meter.IsDisposed)
            {
                _meter = new MeterControl(_s);
                _meter.EnterFrameMode(scale);
                _meter.SettingsRequested += OpenSettings;
                _meter.MenuRequested += ShowBandMenu;
                _meter.HideRequested += () => SetHidden(true);
                _meter.FrameDirty += PublishFrame;
                _meter.WidthChanged += w => _layoutKey = null;     // genişlik değişti: bir sonraki turda yeniden düzenle
                IntPtr h = _meter.Handle;                          // SlotAt için pencere tutamacı
                _layoutKey = null;
                Log.Write("Bant (kare kipi) oluşturuldu, ölçek=" + scale);
            }
            else _meter.SetFrameScale(scale);

            Native.RECT rc;
            if (!Native.GetClientRect(tray, out rc)) return;
            int rh = rc.Bottom;
            if (rh <= 0) return;

            // Boyutlar gerçek piksel: 0 = otomatik (yükseklik: görev çubuğu, genişlik: göstergelerin toplamı)
            int bh = _s.BandHeight > 0 ? (int)Math.Round(_s.BandHeight) : rh;
            bh = Math.Max(8, Math.Min(Math.Min(rh, HookBridge.MaxH), bh));
            int desired = _s.BandWidth > 0 ? (int)Math.Ceiling(_s.BandWidth) : _meter.DesiredWidth();
            int w = Math.Max(20, Math.Min(HookBridge.MaxW, desired));
            bool left = _s.BandPosition == BandSide.Sol;

            string key = w + "x" + bh + "@" + scale + (left ? "L" : "R");
            if (key != _layoutKey)
            {
                _layoutKey = key;
                _fw = w; _fh = bh;
                _bridge.SetLayout(w / scale, bh / scale, !left, true);
                PublishFrame();
                Log.Write("Win11 kanca düzeni: " + w + "x" + bh + " px, ölçek=" + scale + ", konum=" + (left ? "sol" : "sağ") +
                          ", kanca durumu=" + _bridge.HookState + "/" + _bridge.HookError);
            }
            else
            {
                string st = "Kanca durumu: " + _bridge.HookState + " (hata " + _bridge.HookError + ")";
                Status(st);
            }
        }

        void PublishFrame()
        {
            try
            {
                if (_bridge == null || _meter == null || _fw <= 0 || _fh <= 0) return;
                int w = _fw, h = _fh;
                _bridge.PublishFrame(w, h, p => _meter.RenderFrame(w, h, p));
            }
            catch (Exception ex) { Log.Write("Kare yayınlanamadı: " + ex.Message); }
        }

        void ShowBandMenu()
        {
            try
            {
                SetForegroundWindow(_sink.Handle);   // menü dışına tıklayınca kapanabilsin
                // Görev çubuğu ekranın altındayken menü, altta başka monitör varsa ona taşmasın: imleç ekranın içinde,
                // alt yarıdaysa yukarı doğru açılır; menü her zaman imlecin bulunduğu monitörün içinde kalır.
                var pt = Cursor.Position;
                var scr = Screen.FromPoint(pt).Bounds;
                var size = _menu.GetPreferredSize(Size.Empty);
                int x = Math.Min(pt.X, scr.Right - size.Width);
                int y = pt.Y > scr.Top + scr.Height / 2 ? pt.Y - size.Height : pt.Y;
                x = Math.Max(scr.Left, x); y = Math.Max(scr.Top, Math.Min(y, scr.Bottom - size.Height));
                _menu.Show(new Point(x, y));
            }
            catch (Exception ex) { Log.Write("Bant menüsü açılamadı: " + ex.Message); }
        }

        // ---------- Windows 11 (eski gömme yolu: kanca DLL'i yoksa) ----------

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
        /// bildirim alanının hemen soluna koyar. Düğmelerin sağ ucu ile bildirim alanı arasındaki boşluğa sığmazsa daraltır.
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

            bool left = _s.BandPosition == BandSide.Sol;
            int regionL, regionR;
            if (!left)
            {
                // Eski davranış: düğmelerin sağ ucu ile bildirim alanı arası, bildirim alanına yaslı
                regionL = scan.Ok ? cx(scan.ButtonsRight) : rw / 2 + (int)(200 * scale);
                regionR = trayEdge;
            }
            else if (scan.Centered && scan.StartLeft > 0)
            {
                // Ortalı simgeler: sol uç ile Başlat arası boşluk (varsa Widgets düğmesinin sağından başlar)
                regionL = scan.WidgetsRight > 0 ? cx(scan.WidgetsRight) : 0;
                regionR = cx(scan.StartLeft);
            }
            else if (!scan.Centered && scan.Ok)
            {
                // Sola dayalı simgeler: boş alanın sol ucu, yani uygulama düğmelerinin hemen sağı
                regionL = cx(scan.ButtonsRight);
                regionR = trayEdge;
            }
            else
            {
                regionL = 0;
                regionR = rw / 2 - (int)(200 * scale);
            }
            regionL = Math.Max(0, regionL);

            int gap = Math.Max(2, rh / 16);
            int avail = left ? regionR - regionL - 2 * gap : regionR - gap - regionL;
            // 0 = otomatik (göstergelerin toplam genişliği, DPI'ya göre); sayı girilmişse doğrudan gerçek piksel olarak kullanılır
            int desired = _s.BandWidth > 0 ? (int)Math.Ceiling(_s.BandWidth) : _meter.DesiredWidth();
            int w = Math.Min(desired, avail);

            string state = string.Format("Win11 yerleşim: konum={0} görevÇubuğu={1}x{2} bölge=({3}..{4}) boşluk={5} istenen={6} kısıldı={7} yükseklik={8} ölçek={9} ölçümTamam={10}",
                left ? "sol" : "sağ", rw, rh, regionL, regionR, avail, desired, desired > avail, bh, scale, scan.Ok);

            if (w < 20)
            {
                // Sığacak boşluk yok: bandı gizle, boşluk açılınca kendiliğinden geri gelir
                if (!_hidden11)
                {
                    Native11.ShowWindow(h, 0);
                    _hidden11 = true;
                    _lastGeo = null;
                    Log.Write("Win11: bant için yeterli boşluk yok, gizlendi (" + state + ")");
                }
                return;
            }

            int x = left ? regionL + gap : regionR - gap - w;

            // Başka bir çocuk pencere (XAML köprüsü vb.) bandın üstüne çıktıysa tekrar en üste al
            if (Native11.GetWindow(tray, Native11.GW_CHILD) != h)
                Native.SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0,
                    Native11.SWP_NOMOVE | Native11.SWP_NOSIZE | Native.SWP_NOACTIVATE);

            string geo = x + "," + y + "," + w + "," + bh;
            if (newlyEmbedded || _hidden11 || geo != _lastGeo)
            {
                _lastGeo = geo;
                _hidden11 = false;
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
            m.MenuRequested += ShowBandMenu;
            m.HideRequested += () => SetHidden(true);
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
            if (_bridge != null)
            {
                // Kanca kipi: Explorer yeniden başladıysa (restore=false) her şey yeniden kurulacak
                if (restore) _bridge.SetVisible(false);
                _tray11 = IntPtr.Zero; _attachRequested = false; _layoutKey = null;
            }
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
                _form = new SettingsForm(_s,
                    () => { if (_meter != null) { _meter.Invalidate(); if (_bridge != null) PublishFrame(); } },
                    sc => _meter != null ? _meter.RenderPreview(sc) : null);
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

        /// <summary>Kaldır: bandı söker, "Windows ile başlat" kaydını siler; istenirse ayar klasörünü de siler.</summary>
        void Uninstall()
        {
            var r = MessageBox.Show(
                UiText.T("Taskbar Meter kaldırılsın mı?\n\n", _s) +
                UiText.T("Evet: bant kaldırılır, \"Windows ile başlat\" kapatılır ve Setting klasörü (ayarlar, günlükler) ile kanca kopyaları (%LOCALAPPDATA%\\TaskbarMeter) silinir. ", _s) +
                UiText.T("Kanca DLL'inin Explorer'dan tamamen çıkması için Windows Gezgini birkaç saniyeliğine yeniden başlatılır.\n\n", _s) +
                UiText.T("Hayır: bant kaldırılır ve başlatma kaydı silinir, ayarlar korunur.\n\n", _s) +
                UiText.T("Exe dosyasının kendisini siz silersiniz.", _s),
                UiText.T("Kaldır", _s), MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) return;

            SetAutostart(false);
            if (r == DialogResult.Yes)
            {
                try
                {
                    string cmd = "/c ping -n 3 127.0.0.1 >nul & taskkill /f /im explorer.exe >nul 2>&1 & ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" +
                                 AppPaths.Dir + "\" & rmdir /s /q \"" + HookBridge.DataDir + "\" & start \"\" explorer.exe";
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", cmd) { CreateNoWindow = true, UseShellExecute = false });
                }
                catch (Exception ex) { Log.Write("Temizlik komutu başlatılamadı: " + ex.Message); }
            }
            ExitApp();
        }

        void ExitApp()
        {
            try
            {
                Log.Write("Çıkış başladı");
                _timer.Stop();
                _scanner.Stop();
                if (_bridge != null) { _bridge.Shutdown(); }   // Explorer'daki bandı ve ayrılan alanı kaldır
                DropMeter(true);
                if (_bridge != null) { _bridge.Dispose(); _bridge = null; }
                if (_form != null && !_form.IsDisposed) _form.Close();
                _tray.Visible = false;
                _tray.Dispose();
                _sink.DestroyHandle();
            }
            catch (Exception ex) { Log.Write("Çıkış hatası: " + ex.Message); }
            Log.Write("Çıkış tamamlandı");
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
