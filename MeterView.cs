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
        double _sVol = -1, _sDown, _sUp;     // ölçüm iş parçacığı yazar
        double _sPeak, _pk;                  // çıkıştaki ses şiddeti (yumuşatılmış, 0..1 görsel oran); _pk çizim kopyası
        long _lastPeakDirty;
        double _vol = -1, _dl, _ul;          // çizimde kullanılan anlık kopya (yalnız arayüz iş parçacığı)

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

        float GetScale()
        {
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

            MouseDoubleClick += (_, e) =>
            {
                // Ses göstergesine çift tık: sessize al / aç. Diğer göstergelerde ayarlar açılır.
                Log.Write("Bant çift tık x=" + e.X + " gösterge=" + SlotAt(e.X));
                if (SlotAt(e.X) == MeterKind.Ses) { _muteRequest = true; return; }
                var h = SettingsRequested; if (h != null) h();
            };
        }

        protected override void Dispose(bool disposing)
        {
            _stop = true;
            if (disposing) _timer.Dispose();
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
                    if (now - lastNet >= Math.Max(200, _s.RefreshMs))
                    {
                        _net.Sample(_s.Adapter);
                        lastNet = now;
                        _sampleDirty = true;
                    }
                    lock (_lock)
                    {
                        if (Math.Abs(v - _sVol) > 0.01) _sampleDirty = true;
                        if (Math.Abs(pk - _sPeak) > 0.004) _sampleDirty = true;
                        _sPeak = pk;
                        _sVol = v;
                        _sDown = _net.DownBytesPerSec;
                        _sUp = _net.UpBytesPerSec;
                    }
                }
                catch (Exception ex) { Log.Write("Ölçüm hatası: " + ex.Message); }
                Thread.Sleep(33);
            }
        }

        // ---------- pencere olayları ----------

        void LogPosition()
        {
            try
            {
                if (!IsHandleCreated) return;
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
                if (!IsHandleCreated) return;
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

        void Tick()
        {
            try
            {
                bool dirty = false;
                ApplyBackColor();
                ApplyTransparency();

                if (_sampleDirty) { _sampleDirty = false; dirty = true; }

                double w = _s.ContentWidth();
                if (Math.Abs(w - _lastWidth) > 0.5) { _lastWidth = w; WidthChanged?.Invoke(w); dirty = true; }

                if (ClientSize != _lastSize)
                {
                    _lastSize = ClientSize;
                    Log.Write("Bant boyutu: " + ClientSize.Width + "x" + ClientSize.Height + " px, dpi=" + _lastDpi);
                    dirty = true;
                }

                uint dpi = 0;
                try { dpi = GetDpiForWindow(Handle); } catch { }
                if (dpi != 0 && dpi != _lastDpi)
                {
                    _lastDpi = dpi;
                    _cachedScale = 0f;
                    Log.Write("DPI değişti: " + dpi);
                    WidthChanged?.Invoke(w);
                    dirty = true;
                }

                if (++_ticks % 8 == 0) { dirty = true; LogPosition(); }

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
                        string text = value.ToString("F" + dec, CultureInfo.InvariantCulture);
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
            lock (_lock) { _vol = _sVol; _dl = _sDown; _ul = _sUp; _pk = _sPeak; }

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
            if (slot.ShowBar && ratio > 0 && bl > 0 && bt > 0)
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
            string text = value.ToString("F" + decimals, CultureInfo.InvariantCulture);
            float em = (float)slot.FontSize * k;
            var style = slot.Bold ? FontStyle.Bold : FontStyle.Regular;

            var fam = GetFamily(slot.FontName, ref style);
            var mainFont = GetFont(fam, em, style);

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

            DrawText(g, fam, mainFont, text, tx, baseline, slot, k, ct);
            if (unit != null)
            {
                float dy = Ascent(fam, style, em) - Ascent(fam, style, em2);
                DrawText(g, fam, unitFont, unit, tx + mainW + 3 * k, baseline + dy, slot, k, ct);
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
            if (!slot.GlowEnabled && !slot.BorderEnabled && !rb && !pkOn)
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
                // 1) sabit glow (ayarlardaki renk)
                if (slot.GlowEnabled && slot.GlowRadius > 0)
                    DrawGlow(g, path, slot, k, slot.BorderColor, slot.GlowRadius, slot.GlowStrength);
                // 2) Rainbow glow: kendi boyutu var, border'ın dış kenarından başlar, sabit glow'un üstüne biner
                if (rb && slot.RainbowGlowRadius > 0)
                    DrawGlow(g, path, slot, k, slot.RainbowAt(_rbRatio), slot.RainbowGlowRadius, slot.RainbowGlowStrength);
                if (slot.BorderEnabled && slot.BorderThickness > 0)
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
