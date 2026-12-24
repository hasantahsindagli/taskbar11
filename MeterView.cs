using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace TaskbarMeterBand
{
    /// <summary>
    /// Göstergenin kendisi: seçili göstergeleri tek ortak alanda GDI+ ile çizer.
    /// Ses ve ağ ölçümü ayrı bir arka plan iş parçacığında yapılır; böylece arayüz iş parçacığı
    /// (ve onunla aynı giriş kuyruğunu paylaşan görev çubuğu) hiçbir zaman ölçüm yüzünden beklemez.
    /// </summary>
    public class MeterControl : Control
    {
        static readonly Stopwatch Clock = Stopwatch.StartNew();
        readonly AppSettings _s;
        readonly NetMonitor _net = new NetMonitor();
        readonly System.Windows.Forms.Timer _timer;

        // Ölçüm iş parçacığı
        readonly object _lock = new object();
        Thread _sampler;
        volatile bool _stop;
        volatile bool _sampleDirty;
        double _sVol = -3, _sDown, _sUp;     // ölçüm iş parçacığı yazar
        double _sPeak, _pk;                  // çıkıştaki ses şiddeti (yumuşatılmış, 0..1 görsel oran); _pk çizim kopyası
        long _lastPeakDirty;
        double _vol = -3, _dl, _ul;          // çizimde kullanılan anlık kopya (yalnız arayüz iş parçacığı)

        double _lastWidth;
        int _ticks;
        Size _lastSize;
        uint _lastDpi;
        float _cachedScale = 0f;
        string _lastPos;

        // GDI+ kaynak cache'leri — DISPOSE EDİLMEZ
        static readonly Dictionary<string, FontFamily> _familyCache = new Dictionary<string, FontFamily>();
        static readonly Dictionary<string, Font> _fontCache = new Dictionary<string, Font>();

        [DllImport("user32.dll")]
        static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        static extern int SetWindowLong(IntPtr hwnd, int index, int value);

        [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct SZ { public int W, H; }
        [StructLayout(LayoutKind.Sequential)]
        struct BLEND { public byte Op, Flags, Alpha, Format; }

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, IntPtr pptDst, ref SZ size,
            IntPtr hdcSrc, ref PT pptSrc, uint crKey, ref BLEND blend, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);

        const int GWL_EXSTYLE = -20;
        const int WS_EX_LAYERED = 0x00080000;
        const int WM_DPICHANGED_AFTERPARENT = 0x02E3;
        bool _alpha;          // piksel başına alfa (gerçek şeffaflık) kipi açık mı
        bool _layerDirty;     // alfa kipinde yeniden çizim gerekli

        /// <summary>İçerik genişliği değişince (ayar değişikliği) tetiklenir.</summary>
        public event Action<double> WidthChanged;

        /// <summary>Çift tıklanınca ayarları açmak için.</summary>
        public event Action SettingsRequested;

        [StructLayout(LayoutKind.Sequential)]
        struct NativeRect { public int L, T, R, B; }

        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr hwnd, out NativeRect r);

        [DllImport("user32.dll")]
        static extern IntPtr GetParent(IntPtr hwnd);

        // ---- Win11 kanca kipi: bant görünmez, kareler bitmap olarak üretilip Explorer'daki kancaya gönderilir ----
        bool _frameMode;
        float _frameScale = 1f;

        /// <summary>Kare kipinde çizim gerektiğinde (veri/ayar değişti) tetiklenir.</summary>
        public event Action FrameDirty;

        /// <summary>Kare kipine geç: pencereye çizim yok, ölçek (DPI/96) dışarıdan verilir.</summary>
        public void EnterFrameMode(float scale)
        {
            _frameMode = true;
            _frameScale = scale > 0f ? scale : 1f;
        }

        /// <summary>Görev çubuğunun DPI ölçeği değişirse çağrılır.</summary>
        public void SetFrameScale(float scale)
        {
            if (scale > 0f && Math.Abs(scale - _frameScale) > 0.001f) { _frameScale = scale; _lastWidth = -1; }
        }

        /// <summary>Kancadan gelen tekerlek olayı (delta: +120 yukarı).</summary>
        public void InjectWheel(int delta) { Interlocked.Add(ref _wheelDelta, delta); }

        /// <summary>Kancadan gelen fare tuşu olayı (px: bitmap x pikseli).</summary>
        public void InjectButton(MouseTrigger t, int px) { HandleButton(t, px); }

        public event Action MenuRequested;
        public event Action HideRequested;

        MouseAction Effective(SlotSettings slot, MouseTrigger t, MeterKind kind)
        {
            MouseAction a = MouseAction.Yok;
            if (slot != null)
                switch (t)
                {
                    case MouseTrigger.SolTek: a = slot.ActLeft; break;
                    case MouseTrigger.SolCift: a = slot.ActDouble; break;
                    case MouseTrigger.Orta: a = slot.ActMiddle; break;
                    case MouseTrigger.Sag: a = slot.ActRight; break;
                    case MouseTrigger.X1: a = slot.ActX1; break;
                    case MouseTrigger.X2: a = slot.ActX2; break;
                }
            else if (t == MouseTrigger.SolCift || t == MouseTrigger.Sag) a = MouseAction.Varsayilan;
            if (a != MouseAction.Varsayilan) return a;
            switch (t)
            {
                case MouseTrigger.SolCift: return kind == MeterKind.Ses ? MouseAction.MuteToggle : MouseAction.Ayarlar;
                case MouseTrigger.Sag: return MouseAction.Menu;
                default: return MouseAction.Yok;
            }
        }

        long _ignoreUntil, _lastDouble, _pendingAt;
        bool _pending;
        MouseAction _pendingAct;
        MeterKind _pendingKind;
        readonly System.Collections.Concurrent.ConcurrentQueue<Action> _audioQ = new System.Collections.Concurrent.ConcurrentQueue<Action>();
        volatile string _toast;
        long _toastUntil;

        void HandleButton(MouseTrigger t, int x)
        {
            long now = Clock.ElapsedMilliseconds;
            if (now < _ignoreUntil) return;   // kendi gönderdiğimiz sentetik tıkları yok say
            var k = SlotAt(x);
            MeterKind kind = k ?? MeterKind.Indirme;
            var slot = k == null ? null : _s.Slots.FirstOrDefault(z => z.Kind == kind);
            var act = Effective(slot, t, kind);
            Log.Write("Bant fare: " + t + " x=" + x + " gösterge=" + k + " eylem=" + act);

            if (t == MouseTrigger.SolTek)
            {
                if (now - _lastDouble < 400) return;   // çift tıkın ikinci dokunuşu
                if (act == MouseAction.Yok) return;
                if (Effective(slot, MouseTrigger.SolCift, kind) != MouseAction.Yok)
                {
                    _pending = true; _pendingAct = act; _pendingKind = kind;
                    _pendingAt = now + Math.Max(150, Math.Min(1000, _s.ClickWaitMs));
                    return;
                }
            }
            else if (t == MouseTrigger.SolCift) { _lastDouble = now; _pending = false; }

            Perform(act, kind);
        }

        void Perform(MouseAction act, MeterKind kind)
        {
            try
            {
                switch (act)
                {
                    case MouseAction.Yok: case MouseAction.Varsayilan: return;
                    case MouseAction.PlayPause: case MouseAction.Play: case MouseAction.Pause:
                    case MouseAction.Next: case MouseAction.Prev:
                        MouseActions.MediaKey(act); return;
                    case MouseAction.MuteToggle: _muteRequest = true; return;
                    case MouseAction.MuteOn: { string d = _s.AudioDevice; _audioQ.Enqueue(() => AudioMonitor.SetMute(d, true)); return; }
                    case MouseAction.MuteOff: { string d = _s.AudioDevice; _audioQ.Enqueue(() => AudioMonitor.SetMute(d, false)); return; }
                    case MouseAction.SesPenceresi: MouseActions.SoundDialog(); return;
                    case MouseAction.AgMerkezi: MouseActions.NetworkCenter(); return;
                    case MouseAction.SonrakiBag: CycleAdapter(1); return;
                    case MouseAction.OncekiBag: CycleAdapter(-1); return;
                    case MouseAction.SonrakiSesCihazi: CycleAudio(1); return;
                    case MouseAction.OncekiSesCihazi: CycleAudio(-1); return;
                    case MouseAction.Click: case MouseAction.DoubleClick: case MouseAction.MiddleClick: case MouseAction.RightClick:
                        _ignoreUntil = Clock.ElapsedMilliseconds + 700;
                        MouseActions.Click(act); return;
                    case MouseAction.Ayarlar: { var h = SettingsRequested; if (h != null) h(); return; }
                    case MouseAction.Menu: { var h = MenuRequested; if (h != null) h(); return; }
                    case MouseAction.BandiGizle: { var h = HideRequested; if (h != null) h(); return; }
                }
            }
            catch (Exception ex) { Log.Write("Fare eylemi başarısız (" + act + "): " + ex.Message); }
        }

        void CycleAdapter(int dir)
        {
            var names = NetMonitor.ListAdapterNames();
            if (names.Count < 2) return;
            int i = names.IndexOf(_s.Adapter);
            if (i < 0) i = 0;
            i = ((i + dir) % names.Count + names.Count) % names.Count;
            _s.Adapter = names[i];
            _s.SaveSoon();
            ShowToast(UiText.T("Ağ", _s) + ": " + names[i]);
        }

        void CycleAudio(int dir)
        {
            string cur = _s.AudioDevice;
            _audioQ.Enqueue(() =>
            {
                string n = AudioMonitor.CycleDevice(cur, dir);
                if (n == cur) return;
                _s.AudioDevice = n;
                _s.SaveSoon();
                ShowToast(UiText.T("Ses", _s) + ": " + n);
            });
        }

        void ShowToast(string text)
        {
            _toastUntil = Clock.ElapsedMilliseconds + 2000;
            _toast = text;
            _sampleDirty = true;
        }

        /// <summary>
        /// Kare kipinde bir kareyi çizip dest'e (w*h*4 bayt, önceden çarpılmış BGRA) yazar.
        /// Saydam arka planda piksel başına alfa, değilse opak arka plan rengi (ClearType ayarına uyar).
        /// </summary>
        byte[] _frameBuf;

        public bool RenderFrame(int w, int h, IntPtr dest)
        {
            try
            {
                bool alpha = _s.TransparentBackground;
                int n = w * h * 4;
                using (var bmp = new Bitmap(w, h, alpha ? PixelFormat.Format32bppPArgb : PixelFormat.Format32bppRgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        if (alpha) { g.Clear(Color.Transparent); DrawAll(g, w, h, false); }
                        else { g.Clear(_s.BackgroundColor); DrawAll(g, w, h, _s.ClearType); }
                    }
                    var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, bmp.PixelFormat);
                    try
                    {
                        if (_frameBuf == null || _frameBuf.Length != n) _frameBuf = new byte[n];   // her karede büyük dizi ayırma
                        var buf = _frameBuf;
                        if (data.Stride == w * 4) Marshal.Copy(data.Scan0, buf, 0, n);
                        else for (int y = 0; y < h; y++) Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), buf, y * w * 4, w * 4);
                        if (!alpha) for (int i = 3; i < n; i += 4) buf[i] = 255;   // Format32bppRgb'de 4. bayt tanımsız
                        Marshal.Copy(buf, 0, dest, n);
                    }
                    finally { bmp.UnlockBits(data); }
                }
                return true;
            }
            catch (Exception ex) { Log.Write("Kare çizim hatası: " + ex.Message); return false; }
        }

        float _previewScale;

        /// <summary>Ayar penceresi için canlı önizleme: bandın şimdiki değerlerle çizilmiş bir kopyası (scale: büyütme).</summary>
        public Bitmap RenderPreview(float scale)
        {
            if (scale <= 0f) scale = 1f;
            int w = Math.Max(40, (int)Math.Ceiling(_s.ContentWidth() * scale));
            int h = Math.Max(24, (int)Math.Ceiling(Math.Max(_s.RefHeight, 24) * scale));
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            _previewScale = scale;
            try
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(_s.TransparentBackground ? Color.FromArgb(32, 32, 32) : _s.BackgroundColor);
                    DrawAll(g, w, h, !_s.TransparentBackground && _s.ClearType);
                }
            }
            catch (Exception ex) { Log.Write("Önizleme çizilemedi: " + ex.Message); }
            finally { _previewScale = 0f; }
            return bmp;
        }

        float GetScale()
        {
            if (_previewScale > 0f) return _previewScale;
            if (_frameMode) return _frameScale;
            if (_cachedScale > 0f) return _cachedScale;
            try
            {
                if (IsHandleCreated)
                {
                    uint dpi = GetDpiForWindow(Handle);
                    if (dpi > 0) { _cachedScale = dpi / 96f; return _cachedScale; }
                }
            }
            catch { }
            try
            {
                using (var g = Graphics.FromHwnd(IntPtr.Zero))
                    _cachedScale = g.DpiX / 96f;
            }
            catch { _cachedScale = 1f; }
            return _cachedScale;
        }

        /// <summary>Pencerenin geçerli DPI ölçeği (1.0 = 96 dpi).</summary>
        public float CurrentScale() { return GetScale(); }

        /// <summary>Gömme sonrası DPI yeniden okunsun.</summary>
        public void ResetScale()
        {
            _cachedScale = 0f;
            Invalidate();
        }

        /// <summary>Ayarlara göre gerekli pencere genişliği (piksel).</summary>
        public int DesiredWidth()
        {
            return (int)Math.Ceiling(_s.ContentWidth() * GetScale());
        }

        public MeterControl(AppSettings s)
        {
            _s = s;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            ApplyBackColor();

            _sampler = new Thread(SamplerLoop) { IsBackground = true, Name = "TaskbarMeterSampler" };
            _sampler.SetApartmentState(ApartmentState.MTA);
            _sampler.Start();

            _timer = new System.Windows.Forms.Timer { Interval = 33 };
            _timer.Tick += (_, __) => Tick();
            _timer.Start();

            MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left) HandleButton(MouseTrigger.SolCift, e.X); };
            MouseClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Left) HandleButton(MouseTrigger.SolTek, e.X);
                else if (e.Button == MouseButtons.Middle) HandleButton(MouseTrigger.Orta, e.X);
                else if (e.Button == MouseButtons.XButton1) HandleButton(MouseTrigger.X1, e.X);
                else if (e.Button == MouseButtons.XButton2) HandleButton(MouseTrigger.X2, e.X);
            };
            Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerMode;
        }

        volatile bool _netReset;
        void OnPowerMode(object sender, Microsoft.Win32.PowerModeChangedEventArgs e)
        {
            if (e.Mode == Microsoft.Win32.PowerModes.Resume) _netReset = true;   // uykudan dönüşte ilk ölçüm geçersiz
        }

        protected override void Dispose(bool disposing)
        {
            _stop = true;
            if (disposing)
            {
                try { Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerMode; } catch { }
                _timer.Dispose();
            }
            base.Dispose(disposing);
        }

        // ---------- ölçüm iş parçacığı ----------

        volatile bool _muteRequest;
        int _wheelDelta;          // arayüz iş parçacığı biriktirir, ölçüm iş parçacığı tüketir
        int _wheelRemainder;      // yalnız ölçüm iş parçacığı: tam tık olmayan (hassas tekerlek) artık

        /// <summary>Bant üzerinde tekerlek: yukarı = ses artar, aşağı = azalır (kademe: Genel > Fare tekerleği ses kademesi).</summary>
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Interlocked.Add(ref _wheelDelta, e.Delta);
            var he = e as HandledMouseEventArgs;
            if (he != null) he.Handled = true;
        }

        void SamplerLoop()
        {
            long lastNet = -100000;
            while (!_stop)
            {
                try
                {
                    if (_netReset) { _netReset = false; _net.Reset(); }
                    Action qa;
                    while (_audioQ.TryDequeue(out qa)) { try { qa(); } catch (Exception ex) { Log.Write("Ses eylemi hatası: " + ex.Message); } }
                    if (_muteRequest) { _muteRequest = false; AudioMonitor.ToggleMute(_s.AudioDevice); }
                    int wd = Interlocked.Exchange(ref _wheelDelta, 0);
                    if (wd != 0)
                    {
                        _wheelRemainder += wd;
                        int notches = _wheelRemainder / 120;
                        _wheelRemainder -= notches * 120;
                        if (notches != 0)
                        {
                            int step = Math.Max(1, Math.Min(100, _s.VolumeStep));
                            AudioMonitor.ChangeVolume(_s.AudioDevice, notches * step);
                        }
                    }
                    double v = AudioMonitor.ReadVolume(_s.AudioDevice);
                    double pk = 0;
                    var vs = _s.Slots.FirstOrDefault(x => x.Kind == MeterKind.Ses && x.Enabled && x.PeakEnabled);
                    if (vs != null)
                    {
                        double lv = vs.PeakLevel(AudioMonitor.ReadPeak());
                        // yumuşatma: yükselirken hedefe yarım adımla yaklaş, düşerken yavaşça sön
                        pk = lv > _sPeak ? _sPeak + (lv - _sPeak) * 0.5 : Math.Max(lv, _sPeak * 0.93);
                        if (pk < 0.01) pk = 0;
                    }
                    long now = Clock.ElapsedMilliseconds;
                    bool newNet = false;
                    if (now - lastNet >= Math.Max(200, _s.RefreshMs))
                    {
                        _net.Sample(_s.Adapter, _s.ExcludeSmb);
                        lastNet = now;
                        _sampleDirty = true;
                        newNet = true;
                    }
                    lock (_lock)
                    {
                        if (Math.Abs(v - _sVol) > 0.01) _sampleDirty = true;
                        if (Math.Abs(pk - _sPeak) > 0.004) _sampleDirty = true;
                        _sPeak = pk;
                        _sVol = v;
                        _sDown = _net.DownBytesPerSec;
                        _sUp = _net.UpBytesPerSec;
                        if (newNet) { PushHist(_histDl, _sDown); PushHist(_histUl, _sUp); }
                    }
                }
                catch (Exception ex) { Log.Write("Ölçüm hatası: " + ex.Message); }
                Thread.Sleep(33);
            }
            try { _net.DisposeResources(); } catch { }
        }

        // ---------- pencere olayları ----------

        void LogPosition()
        {
            try
            {
                if (_frameMode || !IsHandleCreated) return;
                NativeRect r, pr = default(NativeRect);
                if (!GetWindowRect(Handle, out r)) return;
                IntPtr p = GetParent(Handle);
                if (p != IntPtr.Zero) GetWindowRect(p, out pr);
                string pos = string.Format("ekran=({0},{1},{2},{3}) ebeveyn=({4},{5},{6},{7}) görünür={8}",
                    r.L, r.T, r.R, r.B, pr.L, pr.T, pr.R, pr.B, Visible);
                if (pos != _lastPos) { _lastPos = pos; Log.Write("Konum: " + pos); }
            }
            catch { }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { _cachedScale = 0f; _lastDpi = GetDpiForWindow(Handle); } catch { }
            ApplyTransparency();
            Log.Write("Pencere oluşturuldu, dpi=" + _lastDpi);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_DPICHANGED_AFTERPARENT)
            {
                _cachedScale = 0f;
                Invalidate();
            }
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            _layerDirty = true;
            Invalidate();
        }

        void ApplyBackColor()
        {
            var c = _s.BackgroundColor;
            if (BackColor != c) BackColor = c;
        }

        /// <summary>
        /// "Şeffaf" seçeneği: gerçek piksel başına alfa şeffaflığı (UpdateLayeredWindow).
        /// Yazı kenarları arkadaki görüntüyle doğru karışır; renk anahtarındaki gibi koyu çerçeve kalmaz.
        /// Bu kipte pencere WM_PAINT ile değil, RenderLayered ile güncellenir; ClearType kullanılamaz.
        /// </summary>
        void ApplyTransparency()
        {
            try
            {
                if (_frameMode || !IsHandleCreated) return;
                int ex = GetWindowLong(Handle, GWL_EXSTYLE);
                if (_s.TransparentBackground)
                {
                    if ((ex & WS_EX_LAYERED) == 0) SetWindowLong(Handle, GWL_EXSTYLE, ex | WS_EX_LAYERED);
                    if (!_alpha) { _alpha = true; _layerDirty = true; Log.Write("Şeffaf (alfa) kip açıldı"); }
                }
                else if (_alpha || (ex & WS_EX_LAYERED) != 0)
                {
                    _alpha = false;
                    SetWindowLong(Handle, GWL_EXSTYLE, ex & ~WS_EX_LAYERED);
                    Log.Write("Şeffaf (alfa) kip kapandı");
                    Invalidate();
                }
            }
            catch (Exception ex) { Log.Write("Şeffaflık ayarlanamadı: " + ex.Message); }
        }

        /// <summary>Alfa kipinde: şeffaf ARGB bitmap'e çizip UpdateLayeredWindow ile pencereye verir.</summary>
        void RenderLayered()
        {
            IntPtr screenDc = IntPtr.Zero, memDc = IntPtr.Zero, hBmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                _layerDirty = false;
                if (!IsHandleCreated) return;
                int w = Math.Max(1, ClientSize.Width), h = Math.Max(1, ClientSize.Height);
                using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Transparent);
                        DrawAll(g, w, h, false);
                    }
                    hBmp = bmp.GetHbitmap(Color.FromArgb(0));
                }
                screenDc = GetDC(IntPtr.Zero);
                memDc = CreateCompatibleDC(screenDc);
                old = SelectObject(memDc, hBmp);
                var size = new SZ { W = w, H = h };
                var src = new PT();
                var blend = new BLEND { Op = 0, Flags = 0, Alpha = 255, Format = 1 };   // AC_SRC_OVER, AC_SRC_ALPHA
                if (!UpdateLayeredWindow(Handle, screenDc, IntPtr.Zero, ref size, memDc, ref src, 0, ref blend, 2))
                    Log.Write("UpdateLayeredWindow başarısız, hata=" + Marshal.GetLastWin32Error());
            }
            catch (Exception ex) { Log.Write("Alfa çizim hatası: " + ex.Message); }
            finally
            {
                if (memDc != IntPtr.Zero && old != IntPtr.Zero) SelectObject(memDc, old);
                if (hBmp != IntPtr.Zero) DeleteObject(hBmp);
                if (memDc != IntPtr.Zero) DeleteDC(memDc);
                if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        long _animStamp;

        static double Ease(double cur, double target, double f)
        {
            if (Math.Abs(target - cur) < 0.02 + Math.Abs(target) * 0.002) return target;
            return cur + (target - cur) * f;
        }

        /// <summary>Gösterilen değerleri hedefe yumuşakça yaklaştırır. Değişiklik olduysa true.</summary>
        bool AnimateValues()
        {
            double tv, td, tu;
            lock (_lock) { tv = _sVol; td = _sDown; tu = _sUp; }
            long now = Clock.ElapsedMilliseconds;
            double dt = _animStamp == 0 ? 33 : Math.Min(250, now - _animStamp);
            _animStamp = now;

            if (!_s.SmoothAnimation) return false;   // kapalıyken DrawAll doğrudan kopyalar

            double f = 1 - Math.Exp(-dt / 140.0);
            double nv = (tv < 0 || _vol < 0) ? tv : Ease(_vol, tv, f);   // cihaz yok / sessiz geçişleri anında
            double nd = Ease(_dl, td, f), nu = Ease(_ul, tu, f);
            bool changed = nv != _vol || nd != _dl || nu != _ul;
            _vol = nv; _dl = nd; _ul = nu;
            return changed;
        }

        void Tick()
        {
            try
            {
                bool dirty = false;
                ApplyBackColor();
                ApplyTransparency();

                if (_sampleDirty) { _sampleDirty = false; dirty = true; }
                if (AnimateValues()) dirty = true;
                if (_pending && Clock.ElapsedMilliseconds >= _pendingAt) { _pending = false; Perform(_pendingAct, _pendingKind); }
                if (_toast != null && Clock.ElapsedMilliseconds > _toastUntil) { _toast = null; dirty = true; }

                double w = _s.ContentWidth();
                if (Math.Abs(w - _lastWidth) > 0.5) { _lastWidth = w; WidthChanged?.Invoke(w); dirty = true; }

                if (!_frameMode && ClientSize != _lastSize)
                {
                    _lastSize = ClientSize;
                    Log.Write("Bant boyutu: " + ClientSize.Width + "x" + ClientSize.Height + " px, dpi=" + _lastDpi);
                    dirty = true;
                }

                uint dpi = 0;
                if (!_frameMode) { try { dpi = GetDpiForWindow(Handle); } catch { } }
                if (dpi != 0 && dpi != _lastDpi)
                {
                    _lastDpi = dpi;
                    _cachedScale = 0f;
                    Log.Write("DPI değişti: " + dpi);
                    WidthChanged?.Invoke(w);
                    dirty = true;
                }

                if (++_ticks % 8 == 0) { dirty = true; LogPosition(); }

                if (_frameMode)
                {
                    if (dirty) { var fd = FrameDirty; if (fd != null) fd(); }
                    return;
                }

                if (_alpha)
                {
                    if (dirty || _layerDirty) RenderLayered();
                }
                else if (dirty) Invalidate();
            }
            catch (Exception ex) { Log.Write("Tick hatası: " + ex); }
        }

        // ---------- çizim ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            try
            {
                if (_alpha) return;   // alfa kipinde içerik RenderLayered ile verilir
                int w = Math.Max(1, ClientSize.Width), h = Math.Max(1, ClientSize.Height);
                bool ct = _s.ClearType;

                // Ekran dışı, OPAK bir bitmap'e çizilir (ClearType alfa kanallı yüzeyde çalışmaz),
                // sonra tek hamlede pencereye kopyalanır.
                using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.Clear(_s.BackgroundColor);
                        DrawAll(g, w, h, ct);
                    }
                    e.Graphics.DrawImage(bmp, new Rectangle(0, 0, w, h), 0, 0, w, h, GraphicsUnit.Pixel);
                }
            }
            catch (Exception ex) { Log.Write("Çizim hatası: " + ex); }
        }

        /// <summary>
        /// Tıklanan noktadaki göstergeyi bulur. Çubuk ve yazı hücrenin dışına taşabildiği için
        /// hücre + çubuk + yazı alanının birleşimine bakılır; hiçbirine denk gelmezse en yakın gösterge seçilir.
        /// </summary>
        /// <summary>Ses yazısı: cihaz yoksa "--", sessizse "M", aksi halde yüzde.</summary>
        static string VolText(SlotSettings slot, double raw, double value, int dec)
        {
            if (raw == AudioMonitor.VolMissing) return "--";
            if (raw == AudioMonitor.VolMuted) return string.IsNullOrEmpty(slot.MutedText) ? "\u2298" : slot.MutedText;
            return value.ToString("F" + dec, CultureInfo.InvariantCulture);
        }

        double _rbRatio;   // Rainbow için o anki ses oranı (0..1)

        MeterKind? SlotAt(int px)
        {
            float k = GetScale();
            double vol, dl, ul;
            lock (_lock) { vol = _sVol; dl = _sDown; ul = _sUp; }
            float x0 = 0;
            bool first = true;
            MeterKind? best = null;
            float bestDist = float.MaxValue;
            using (var g = Graphics.FromHwnd(Handle))
            {
                foreach (var slot in _s.OrderedSlots())
                {
                    if (!slot.Enabled) continue;
                    if (!first) x0 += (float)_s.Spacing * k;
                    first = false;
                    float cellW = (float)slot.CellWidth * k;
                    float left = x0, right = x0 + cellW;

                    float bl = (float)slot.BarLength * k;
                    if (slot.ShowBar && bl > 0)
                    {
                        float bx = x0 + (float)slot.BarX * k;
                        left = Math.Min(left, bx); right = Math.Max(right, bx + bl);
                    }
                    try
                    {
                        double value = slot.Kind == MeterKind.Ses ? Math.Max(0, vol)
                            : NetMonitor.Convert(slot.Kind == MeterKind.Indirme ? dl : ul, slot.Unit);
                        int dec = slot.Kind == MeterKind.Ses ? 0 : Math.Max(0, Math.Min(3, slot.Decimals));
                        string text = slot.Kind == MeterKind.Ses ? VolText(slot, vol, value, dec) : value.ToString("F" + dec, CultureInfo.InvariantCulture);
                        float em = (float)slot.FontSize * k;
                        var style = slot.Bold ? FontStyle.Bold : FontStyle.Regular;
                        var fam = GetFamily(slot.FontName, ref style);
                        float tw = MeasureW(g, GetFont(fam, em, style), text);
                        float tx = x0 + (float)slot.TextX * k;
                        if (slot.TextAlign == TextAlignment.Ortala) tx += (cellW - tw) / 2f;
                        else if (slot.TextAlign == TextAlignment.Saga) tx += cellW - tw;
                        left = Math.Min(left, tx); right = Math.Max(right, tx + tw);
                    }
                    catch { }

                    float d = px < left ? left - px : (px > right ? px - right : 0);
                    if (d < bestDist) { bestDist = d; best = slot.Kind; }
                    x0 += cellW;
                }
            }
            return best;
        }

        void DrawAll(Graphics g, int w, int h, bool ct)
        {
            lock (_lock) { _pk = _sPeak; }
            if (!_s.SmoothAnimation) { lock (_lock) { _vol = _sVol; _dl = _sDown; _ul = _sUp; } }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = ct ? TextRenderingHint.ClearTypeGridFit : TextRenderingHint.AntiAliasGridFit;
            float k = GetScale();

            float centerY = h / 2f;
            float x0 = 0;
            bool first = true;
            foreach (var slot in _s.OrderedSlots())
            {
                if (!slot.Enabled) continue;
                if (!first) x0 += (float)_s.Spacing * k;
                first = false;
                DrawSlot(g, slot, k, x0, centerY, ct);
                x0 += (float)slot.CellWidth * k;
            }

            string toast = _toast;
            if (toast != null && Clock.ElapsedMilliseconds <= _toastUntil) DrawToast(g, toast, w, h, k);
        }

        /// <summary>Geçici bildirim (ör. seçilen ağ bağdaştırıcısı): bandın üstüne kısa süre yazılır.</summary>
        void DrawToast(Graphics g, string text, int w, int h, float k)
        {
            try
            {
                var slot = _s.OrderedSlots().FirstOrDefault();
                var style = FontStyle.Bold;
                var fam = GetFamily(slot != null ? slot.FontName : "Segoe UI", ref style);
                float em = (float)(slot != null ? slot.FontSize : 12) * k;
                var font = GetFont(fam, em, style);
                var rect = new RectangleF(1, 1, w - 2, h - 2);
                using (var br = new SolidBrush(Color.FromArgb(235, 24, 24, 24))) g.FillRectangle(br, rect);
                using (var pen = new Pen(Color.FromArgb(200, 120, 120, 120), 1f)) g.DrawRectangle(pen, 1, 1, w - 3, h - 3);
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                using (var tb = new SolidBrush(Color.White))
                    g.DrawString(text, font, tb, new RectangleF(4 * k, 0, w - 8 * k, h), sf);
            }
            catch { }
        }

        void DrawSlot(Graphics g, SlotSettings slot, float k, float x0, float centerY, bool ct)
        {
            double value, ratio;
            string unit = null;
            int decimals;

            if (slot.Kind == MeterKind.Ses)
            {
                value = Math.Max(0, _vol); ratio = value / 100.0; decimals = 0;
            }
            else
            {
                double raw = slot.Kind == MeterKind.Indirme ? _dl : _ul;
                value = NetMonitor.Convert(raw, slot.Unit);
                double limit = Math.Max(slot.Limit, 0.0001);
                if (value >= limit) { ratio = 1; if (slot.ClampText) value = limit; }
                else ratio = value / limit;
                decimals = Math.Max(0, Math.Min(3, slot.Decimals));
                if (slot.ShowUnit) unit = NetMonitor.UnitText(slot.Unit);
            }
            ratio = Math.Max(0, Math.Min(1, ratio));
            _rbRatio = ratio;

            // ---- BAR ----
            float bl = (float)slot.BarLength * k;
            float bt = (float)slot.BarThickness * k;
            if (slot.Kind != MeterKind.Ses)
            {
                if (slot.ShowBar) DrawNetBar(g, slot, k, x0, centerY, ratio);
            }
            else if (slot.ShowBar && ratio > 0 && bl > 0 && bt > 0)
            {
                float w = Math.Max(bl * (float)ratio, 1f);
                // Ses göstergesi her zaman eski gibi sağ uca yaslı; hız göstergelerinde yön ayarı geçerli
                bool ltr = slot.Kind != MeterKind.Ses && slot.BarFill == BarFillDir.SoldanSaga;
                float x = ltr ? x0 + (float)slot.BarX * k : x0 + (float)slot.BarX * k + bl - w;
                float y = centerY + (float)slot.BarY;
                float radius = bt / 2f * (float)Math.Max(0, Math.Min(100, slot.BarRadius)) / 100f;
                using (var path = RoundRect(new RectangleF(x, y, w, bt), radius))
                using (var br = new SolidBrush(slot.BarColor)) g.FillPath(br, path);
            }

            // ---- YAZI ----
            string text = slot.Kind == MeterKind.Ses ? VolText(slot, _vol, value, decimals) : value.ToString("F" + decimals, CultureInfo.InvariantCulture);
            float em = (float)slot.FontSize * k;
            var style = slot.Bold ? FontStyle.Bold : FontStyle.Regular;

            bool muted = slot.Kind == MeterKind.Ses && _vol == AudioMonitor.VolMuted;

            // Sessizde kullanıcı resmi: karakter yerine resim çizilir
            if (muted && !string.IsNullOrWhiteSpace(slot.MutedImagePath))
            {
                int iw = (int)Math.Round(slot.MutedImageW * k), ih = (int)Math.Round(slot.MutedImageH * k);
                var img = BarImages.Get(slot.MutedImagePath, iw, ih);
                if (img != null)
                {
                    float ix = x0 + (float)slot.TextX * k;
                    float cw = (float)slot.CellWidth * k;
                    if (slot.TextAlign == TextAlignment.Ortala) ix += (cw - iw) / 2f;
                    else if (slot.TextAlign == TextAlignment.Saga) ix += cw - iw;
                    ix += (float)slot.MutedX * k;
                    float iy = centerY - ih / 2f + (float)slot.MutedY * k;
                    g.DrawImageUnscaled(img, (int)Math.Round(ix), (int)Math.Round(iy));
                    return;
                }
            }

            var slotStyle = style;
            var slotFam = GetFamily(slot.FontName, ref slotStyle);
            var fam = slotFam;
            float emMain = em;
            if (muted)
            {
                style = slotStyle;
                fam = GetFamily(string.IsNullOrWhiteSpace(slot.MutedFontName) ? "Segoe UI Symbol" : slot.MutedFontName, ref style);
                emMain = em * (float)Math.Max(10, Math.Min(400, slot.MutedSizePct)) / 100f;
            }
            else style = slotStyle;
            var mainFont = GetFont(fam, emMain, style);

            float mainW = MeasureW(g, mainFont, text);
            float em2 = em * 0.55f;

            float totalW = mainW;
            Font unitFont = null;
            if (unit != null)
            {
                unitFont = GetFont(fam, em2, style);
                totalW += 3 * k + MeasureW(g, unitFont, unit);
            }

            float tx = x0 + (float)slot.TextX * k;
            float cellW = (float)slot.CellWidth * k;
            if (slot.TextAlign == TextAlignment.Ortala) tx += (cellW - totalW) / 2f;
            else if (slot.TextAlign == TextAlignment.Saga) tx += cellW - totalW;

            float baseline = centerY + (float)slot.TextY;
            if (muted)
            {
                // Sembolün görünen dikey ortasını rakamların (ör. "0") dikey ortasına oturt, sonra kullanıcı kaydırması
                try
                {
                    using (var pr = new GraphicsPath())
                    using (var ps = new GraphicsPath())
                    {
                        pr.AddString("0", slotFam, (int)slotStyle, em, PointF.Empty, StringFormat.GenericTypographic);
                        ps.AddString(text, fam, (int)style, emMain, PointF.Empty, StringFormat.GenericTypographic);
                        if (pr.PointCount > 0 && ps.PointCount > 0)
                        {
                            var rb = pr.GetBounds(); var sb = ps.GetBounds();
                            baseline += (rb.Top + rb.Height / 2f) - (sb.Top + sb.Height / 2f);
                        }
                    }
                }
                catch { }
                baseline += (float)slot.MutedY * k;
                tx += (float)slot.MutedX * k;
            }

            DrawText(g, fam, mainFont, text, tx, baseline, slot, k, ct);
            if (unit != null)
            {
                float dy = Ascent(fam, style, em) - Ascent(fam, style, em2);
                DrawText(g, fam, unitFont, unit, tx + mainW + 3 * k, baseline + dy, slot, k, ct);
            }
        }

        // ---------- internet hızı bar stilleri ----------

        readonly List<double> _histDl = new List<double>(), _histUl = new List<double>();   // ham hız (bayt/sn), _lock altında
        const int HistMax = 1200;

        static void PushHist(List<double> l, double v)
        {
            l.Add(v);
            if (l.Count > HistMax) l.RemoveRange(0, l.Count - HistMax);
        }

        double[] HistSnapshot(MeterKind kind, int want)
        {
            lock (_lock)
            {
                var l = kind == MeterKind.Indirme ? _histDl : _histUl;
                int n = Math.Min(l.Count, Math.Max(2, want));
                var a = new double[n];
                if (n > 0) l.CopyTo(l.Count - n, a, 0, n);
                return a;
            }
        }

        static double HistRatio(SlotSettings slot, double raw)
        {
            double lim = Math.Max(slot.Limit, 0.0001);
            return Math.Max(0, Math.Min(1, NetMonitor.Convert(raw, slot.Unit) / lim));
        }

        /// <summary>Dolgu fırçası: bar resmi varsa alana ölçeklenmiş resim (kırpma), yoksa bar rengi.</summary>
        static Brush FillBrush(SlotSettings slot, RectangleF area, out bool image)
        {
            image = false;
            var bmp = BarImages.Get(slot.BarImagePath, (int)Math.Ceiling(area.Width), (int)Math.Ceiling(area.Height));
            if (bmp != null)
            {
                var tb = new TextureBrush(bmp, WrapMode.TileFlipXY);
                tb.TranslateTransform(area.X, area.Y);
                image = true;
                return tb;
            }
            return new SolidBrush(slot.BarColor);
        }

        void DrawNetBar(Graphics g, SlotSettings slot, float k, float x0, float centerY, double ratio)
        {
            float bt = Math.Max(0.5f, (float)slot.BarThickness * k);
            float bl = (float)slot.BarLength * k;
            if (bl <= 0) return;
            bool ltr = slot.BarFill == BarFillDir.SoldanSaga;
            float ax = x0 + (float)slot.BarX * k;
            float cy = centerY + (float)slot.BarY + bt / 2f;          // eski bar: üst kenar = centerY + BarY
            float hh = Math.Max(2f, (float)slot.BarHeight * k);
            int want = (int)Math.Max(2, Math.Min(HistMax, Math.Round(Math.Max(1, slot.HistorySeconds) * 1000.0 / Math.Max(200, _s.RefreshMs))));
            bool track = !slot.TrackTransparent;
            float rad = (float)Math.Max(0, Math.Min(100, slot.BarRadius)) / 100f;

            switch (slot.BarStyle)
            {
                case BarStyleKind.CizgiGecmisi:
                case BarStyleKind.AlanGecmisi:
                {
                    var a = new RectangleF(ax, cy - hh / 2f, bl, hh);
                    if (track) using (var tb = new SolidBrush(slot.TrackColor)) g.FillRectangle(tb, a);
                    var h = HistSnapshot(slot.Kind, want);
                    int n = h.Length;
                    if (n < 2) return;
                    var pts = new PointF[n];
                    for (int i = 0; i < n; i++)
                    {
                        float t = (i + (want - n)) / (float)(want - 1);
                        float x = ltr ? a.Right - t * a.Width : a.X + t * a.Width;
                        pts[i] = new PointF(x, a.Bottom - (float)HistRatio(slot, h[i]) * a.Height);
                    }
                    bool image;
                    using (var br = FillBrush(slot, a, out image))
                    {
                        float lw = Math.Max(1f, Math.Min(bt, a.Height / 3f));
                        if (slot.BarStyle == BarStyleKind.AlanGecmisi)
                        {
                            var poly = new PointF[n + 2];
                            Array.Copy(pts, poly, n);
                            poly[n] = new PointF(pts[n - 1].X, a.Bottom);
                            poly[n + 1] = new PointF(pts[0].X, a.Bottom);
                            if (image) g.FillPolygon(br, poly);
                            else
                            {
                                var c = slot.BarColor;
                                using (var fb = new SolidBrush(Color.FromArgb(150, c.R, c.G, c.B))) g.FillPolygon(fb, poly);
                                using (var pen = new Pen(c, Math.Max(1f, 1.5f * k)) { LineJoin = LineJoin.Round }) g.DrawLines(pen, pts);
                            }
                        }
                        else using (var pen = new Pen(br, lw) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                            g.DrawLines(pen, pts);
                    }
                    break;
                }

                case BarStyleKind.SutunGecmisi:
                {
                    var a = new RectangleF(ax, cy - hh / 2f, bl, hh);
                    if (track) using (var tb = new SolidBrush(slot.TrackColor)) g.FillRectangle(tb, a);
                    int cn = Math.Min(want, 48);
                    var h = HistSnapshot(slot.Kind, cn);
                    int m = h.Length;
                    if (m < 1) return;
                    float sw = a.Width / cn;
                    float gap = Math.Min(sw * 0.3f, 1.5f * k);
                    float cw = Math.Max(1f, sw - gap);
                    bool image;
                    using (var br = FillBrush(slot, a, out image))
                        for (int i = 0; i < m; i++)
                        {
                            double r = HistRatio(slot, h[i]);
                            if (r < 0.005) continue;
                            int pos = i + (cn - m);
                            float x = ltr ? a.Right - (pos + 1) * sw : a.X + pos * sw;
                            float ch = Math.Max(1f, (float)r * a.Height);
                            using (var path = RoundRect(new RectangleF(x, a.Bottom - ch, cw, ch), cw / 2f * rad))
                                g.FillPath(br, path);
                        }
                    break;
                }

                case BarStyleKind.Halka:
                {
                    float d = hh;
                    float pw = Math.Max(1f, Math.Min(bt, d / 2.2f));
                    var sq = new RectangleF(ax, cy - d / 2f, d, d);
                    var arc = RectangleF.Inflate(sq, -pw / 2f, -pw / 2f);
                    if (arc.Width < 1f || arc.Height < 1f) return;
                    // 270 derecelik açık halka: sol alttan (135°) başlar, alt ortası açıktır (hız göstergesi gibi)
                    const float gaugeSweep = 270f;
                    float startA = ltr ? 135f : 45f;
                    float dirSign = ltr ? 1f : -1f;
                    using (var tp = new Pen(slot.TrackColor, pw) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        if (track) g.DrawArc(tp, arc, startA, gaugeSweep * dirSign);
                    if (ratio <= 0) return;
                    float sweep = (float)Math.Max(1.0, gaugeSweep * ratio) * dirSign;
                    bool image;
                    using (var br = FillBrush(slot, sq, out image))
                    using (var pen = new Pen(br, pw) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawArc(pen, arc, startA, sweep);
                    break;
                }

                case BarStyleKind.YarimDaire:
                {
                    float d = hh * 2f;
                    float pw = Math.Max(1f, Math.Min(bt, hh / 1.2f));
                    var sq = new RectangleF(ax, cy - hh / 2f, d, d);
                    var arc = RectangleF.Inflate(sq, -pw / 2f, -pw / 2f);
                    if (arc.Width < 1f || arc.Height < 1f) return;
                    if (track) using (var tp = new Pen(slot.TrackColor, pw) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(tp, arc, 180f, 180f);
                    double rr = Math.Max(0, Math.Min(1, ratio));
                    if (rr > 0)
                    {
                        float sweep = (float)Math.Max(1.0, 180.0 * rr);
                        bool image;
                        var area = new RectangleF(sq.X, sq.Y, sq.Width, hh + pw / 2f + 1f);
                        using (var br = FillBrush(slot, area, out image))
                        using (var pen = new Pen(br, pw) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        {
                            if (ltr) g.DrawArc(pen, arc, 180f, sweep);
                            else g.DrawArc(pen, arc, 360f, -sweep);
                        }
                    }
                    if (slot.ShowNeedle)
                    {
                        // İbre: merkezden yayın iç kenarına; soldan sağa dolumda sol uç 0, sağ uç 1
                        double ang = Math.PI + Math.PI * (ltr ? rr : 1 - rr);
                        float cx = sq.X + d / 2f, cyN = sq.Y + d / 2f;
                        float len = Math.Max(2f, d / 2f - pw - 1f);
                        using (var np = new Pen(slot.TextColor, Math.Max(1f, 1.4f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                            g.DrawLine(np, cx, cyN, cx + (float)Math.Cos(ang) * len, cyN + (float)Math.Sin(ang) * len);
                    }
                    break;
                }

                default:   // Düz bar
                {
                    if (bt <= 0) return;
                    var area = new RectangleF(ax, cy - bt / 2f, bl, bt);
                    float radius = bt / 2f * rad;
                    if (track)
                        using (var tp = RoundRect(area, radius))
                        using (var tb = new SolidBrush(slot.TrackColor)) g.FillPath(tb, tp);
                    if (ratio <= 0) return;
                    float w = Math.Max(bl * (float)ratio, 1f);
                    float x = ltr ? ax : ax + bl - w;
                    bool image;
                    using (var br = FillBrush(slot, area, out image))
                    using (var path = RoundRect(new RectangleF(x, area.Y, w, bt), radius))
                        g.FillPath(br, path);
                    break;
                }
            }
        }

        static float MeasureW(Graphics g, Font font, string text)
        {
            return g.MeasureString(text, font, PointF.Empty, StringFormat.GenericTypographic).Width;
        }

        Color TextColorOf(SlotSettings slot)
        {
            return slot.TextColor;
        }

        void DrawText(Graphics g, FontFamily fam, Font font, string text, float x, float y, SlotSettings slot, float k, bool ct)
        {
            // Glow ve border yoksa: doğrudan DrawString (GDI+ path cache'ini kirletmez)
            bool rb = slot.Kind == MeterKind.Ses && slot.RainbowEnabled;
            bool pkOn = slot.Kind == MeterKind.Ses && slot.PeakEnabled && slot.PeakGlowRadius > 0 && _pk > 0.02;
            bool muted = slot.Kind == MeterKind.Ses && _vol == AudioMonitor.VolMuted;
            if (muted) { rb = false; pkOn = false; }
            if (!muted && !slot.GlowEnabled && !slot.BorderEnabled && !rb && !pkOn)
            {
                using (var br = new SolidBrush(TextColorOf(slot)))
                    g.DrawString(text, font, br, x, y, StringFormat.GenericTypographic);
                return;
            }

            // Glow/border varsa: path kullan
            using (var path = new GraphicsPath())
            {
                path.AddString(text, fam, (int)font.Style, font.Size, new PointF(x, y), StringFormat.GenericTypographic);
                if (path.PointCount == 0)
                {
                    using (var br = new SolidBrush(TextColorOf(slot)))
                        g.DrawString(text, font, br, x, y, StringFormat.GenericTypographic);
                    return;
                }
                // 0) ses algılama glow'u: en dışta, parlaklığı çıkıştaki ses şiddetine bağlı
                if (pkOn)
                    DrawGlow(g, path, slot, k, slot.PeakColor, slot.PeakGlowRadius, slot.PeakGlowStrength * _pk);
                // 0b) sessizde: kırmızı (ayarlanabilir) glow ve çerçeve, border/glow ayarı kapalı olsa bile
                if (muted)
                {
                    DrawGlow(g, path, slot, k, slot.MutedColor, Math.Max(slot.GlowEnabled ? slot.GlowRadius : 0, 5), Math.Max(slot.GlowEnabled ? slot.GlowStrength : 0, 85));
                    using (var pen = new Pen(slot.MutedColor, (float)Math.Max(slot.BorderEnabled ? slot.BorderThickness : 0, 1.0) * 2 * k) { LineJoin = LineJoin.Round })
                        g.DrawPath(pen, path);
                }
                // 1) sabit glow (ayarlardaki renk)
                else if (slot.GlowEnabled && slot.GlowRadius > 0)
                    DrawGlow(g, path, slot, k, slot.BorderColor, slot.GlowRadius, slot.GlowStrength);
                // 2) Rainbow glow: kendi boyutu var, border'ın dış kenarından başlar, sabit glow'un üstüne biner
                if (rb && slot.RainbowGlowRadius > 0)
                    DrawGlow(g, path, slot, k, slot.RainbowAt(_rbRatio), slot.RainbowGlowRadius, slot.RainbowGlowStrength);
                if (!muted && slot.BorderEnabled && slot.BorderThickness > 0)
                    using (var pen = new Pen(slot.BorderColor, (float)slot.BorderThickness * 2 * k) { LineJoin = LineJoin.Round })
                        g.DrawPath(pen, path);

                // ClearType açıksa dolgu yazı, glow/border'ın üstüne DrawString ile (ClearType) basılır;
                // glow ve border vektör olduğu için yumuşak (gri tonlamalı) kalır.
                using (var br = new SolidBrush(TextColorOf(slot)))
                {
                    if (ct) g.DrawString(text, font, br, x, y, StringFormat.GenericTypographic);
                    else g.FillPath(br, path);
                }
            }
        }

        static void DrawGlow(Graphics g, GraphicsPath path, SlotSettings slot, float k, Color glowColor, double glowRadius, double glowStrength)
        {
            float radius = (float)glowRadius * k;
            float gain = (float)(Math.Max(0, Math.Min(100, glowStrength)) / 100.0 * 3.0);
            if (radius < 0.5f || gain <= 0f) return;
            RectangleF b = path.GetBounds();
            if (b.Width <= 0 || b.Height <= 0) return;
            int r = Math.Max(1, (int)Math.Ceiling(radius / 3f));
            int pad = r * 3 + 2;
            int ox = (int)Math.Floor(b.X) - pad;
            int oy = (int)Math.Floor(b.Y) - pad;
            int w = (int)Math.Ceiling(b.Right) + pad - ox;
            int h = (int)Math.Ceiling(b.Bottom) + pad - oy;
            if (w <= 0 || h <= 0 || w > 1500 || h > 400) return;
            float borderW = slot.BorderEnabled ? (float)slot.BorderThickness * 2 * k : 0f;
            using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (var gg = Graphics.FromImage(bmp))
                {
                    gg.SmoothingMode = SmoothingMode.AntiAlias;
                    gg.TranslateTransform(-ox, -oy);
                    using (var br = new SolidBrush(Color.White)) gg.FillPath(br, path);
                    if (borderW > 0)
                        using (var pen = new Pen(Color.White, borderW) { LineJoin = LineJoin.Round })
                            gg.DrawPath(pen, path);
                }
                var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                try
                {
                    int stride = data.Stride;
                    var buf = new byte[Math.Abs(stride) * h];
                    Marshal.Copy(data.Scan0, buf, 0, buf.Length);
                    var a = new float[w * h];
                    var t = new float[w * h];
                    for (int y = 0; y < h; y++)
                        for (int x = 0; x < w; x++)
                            a[y * w + x] = buf[y * stride + x * 4 + 3];
                    for (int i = 0; i < 3; i++)
                    {
                        BlurPass(a, t, w, h, r, true);
                        BlurPass(t, a, w, h, r, false);
                    }
                    Color c = glowColor;
                    for (int y = 0; y < h; y++)
                        for (int x = 0; x < w; x++)
                        {
                            float v = a[y * w + x] * gain;
                            if (v > 255f) v = 255f;
                            int o = y * stride + x * 4;
                            buf[o] = c.B;
                            buf[o + 1] = c.G;
                            buf[o + 2] = c.R;
                            buf[o + 3] = (byte)v;
                        }
                    Marshal.Copy(buf, 0, data.Scan0, buf.Length);
                }
                finally { bmp.UnlockBits(data); }
                g.DrawImage(bmp, new Rectangle(ox, oy, w, h), 0, 0, w, h, GraphicsUnit.Pixel);
            }
        }

        static void BlurPass(float[] src, float[] dst, int w, int h, int r, bool horizontal)
        {
            int n = horizontal ? w : h;
            int lines = horizontal ? h : w;
            int stride = horizontal ? 1 : w;
            float inv = 1f / (2 * r + 1);
            for (int line = 0; line < lines; line++)
            {
                int baseIdx = horizontal ? line * w : line;
                float sum = 0f;
                for (int i = -r; i <= r; i++)
                    if (i >= 0 && i < n) sum += src[baseIdx + i * stride];
                for (int i = 0; i < n; i++)
                {
                    dst[baseIdx + i * stride] = sum * inv;
                    int add = i + r + 1, rem = i - r;
                    if (add < n) sum += src[baseIdx + add * stride];
                    if (rem >= 0) sum -= src[baseIdx + rem * stride];
                }
            }
        }

        static float Ascent(FontFamily fam, FontStyle style, float em) =>
            fam.GetCellAscent(style) / (float)fam.GetEmHeight(style) * em;

        // FontFamily CACHE — DISPOSE EDİLMEZ
        static FontFamily GetFamily(string name, ref FontStyle style)
        {
            FontFamily f;
            if (!_familyCache.TryGetValue(name, out f))
            {
                try { f = new FontFamily(name); }
                catch { f = new FontFamily("Segoe UI"); }
                _familyCache[name] = f;
            }
            if (!f.IsStyleAvailable(style))
                style = f.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Bold;
            return f;
        }

        // Font CACHE — DISPOSE EDİLMEZ
        static Font GetFont(FontFamily fam, float em, FontStyle style)
        {
            string key = fam.Name + "|" + em.ToString("F1", CultureInfo.InvariantCulture) + "|" + (int)style;
            Font f;
            if (!_fontCache.TryGetValue(key, out f))
            {
                f = new Font(fam, em, style, GraphicsUnit.Pixel);
                _fontCache[key] = f;
            }
            return f;
        }

        static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            if (d < 1f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
}
