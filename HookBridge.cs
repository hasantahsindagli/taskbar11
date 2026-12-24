using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace TaskbarMeterBand
{
    /// <summary>
    /// Windows 11: Explorer içindeki kanca DLL'i (TaskbarMeterHook.dll) ile konuşur.
    /// - Paylaşımlı bellek: exe kareleri (ARGB bitmap) yazar, kanca XAML Image'a basar; fare olayları geri gelir.
    /// - Enjeksiyon: DLL explorer.exe'ye LoadLibraryW ile yüklenir (Explorer yeniden başlarsa yeniden yüklenir).
    /// Bellek düzeni hook/shared.h ile BİREBİR aynı olmalı.
    /// </summary>
    internal sealed class HookBridge : IDisposable
    {
        public const string DllName = "TaskbarMeterHook.dll";

        // ---- shared.h ile aynı ofsetler ----
        const uint Magic = 0x314D4254;
        const int Protocol = 1;
        const int HeaderSize = 4096;
        public const int MaxW = 2048, MaxH = 256;
        const int MapSize = HeaderSize + MaxW * MaxH * 4;
        const int EventSlots = 64;
        const int OffMagic = 0, OffProtocol = 4, OffSeq = 8, OffBeat = 12, OffW = 16, OffH = 20,
                  OffVisible = 24, OffSide = 28, OffDipW = 32, OffDipH = 40, OffState = 48, OffError = 52,
                  OffHookBeat = 56, OffEvWrite = 60, OffEvRead = 64, OffActiveId = 68, OffEvents = 128;

        const string MapName = @"Local\TaskbarMeterBand_Frame_v1";
        const string ShutdownName = @"Local\TaskbarMeterBand_Shutdown_v1";
        const string LoadName = @"Local\TaskbarMeterBand_Load_v1";

        IntPtr _map, _view, _shutdownEv, _loadEv;
        int _seq, _beat;
        readonly System.Windows.Forms.Timer _pump = new System.Windows.Forms.Timer { Interval = 40 };
        bool _disposed;
        string _lastInjectNote;

        /// <summary>Tekerlek: delta (+120 yukarı / -120 aşağı).</summary>
        public event Action<int> Wheel;
        /// <summary>Çift tık: bitmap pikseli x.</summary>
        public event Action<int> DoubleClick;
        public event Action<int> RightClick;
        /// <summary>Diğer fare tuşları: type 4 sol tek tık, 5 orta, 6 X1, 7 X2; x = bitmap pikseli.</summary>
        public event Action<int, int> Button;

        public bool Ok { get { return _view != IntPtr.Zero; } }
        /// <summary>0 yok, 1 TAP bağlı/bant yok, 2 bant takılı, 3 hata.</summary>
        public int HookState { get { return Ok ? Marshal.ReadInt32(_view, OffState) : 0; } }
        public int HookError { get { return Ok ? Marshal.ReadInt32(_view, OffError) : 0; } }

        public HookBridge()
        {
            try
            {
                _map = K.CreateFileMappingW(new IntPtr(-1), IntPtr.Zero, 0x04 /*PAGE_READWRITE*/, 0, (uint)MapSize, MapName);
                if (_map == IntPtr.Zero) { Log.Write("Hook: paylaşılan bellek oluşturulamadı, hata=" + Marshal.GetLastWin32Error()); return; }
                _view = K.MapViewOfFile(_map, 0xF001F /*FILE_MAP_ALL_ACCESS*/, 0, 0, (UIntPtr)MapSize);
                if (_view == IntPtr.Zero) { Log.Write("Hook: MapViewOfFile hata=" + Marshal.GetLastWin32Error()); return; }

                _shutdownEv = K.CreateEventW(IntPtr.Zero, true, false, ShutdownName);
                if (_shutdownEv != IntPtr.Zero) K.ResetEvent(_shutdownEv);   // önceki çalışmadan kalmış kapatma isteği olmasın
                _loadEv = K.CreateEventW(IntPtr.Zero, false, false, LoadName);

                // Bellek önceki çalışmadan (Explorer'daki kancanın tuttuğu) kalmış olabilir: eski olayları atla
                _seq = Marshal.ReadInt32(_view, OffSeq) & ~1;
                _beat = Marshal.ReadInt32(_view, OffBeat);
                Marshal.WriteInt32(_view, OffMagic, unchecked((int)Magic));
                Marshal.WriteInt32(_view, OffProtocol, Protocol);
                Marshal.WriteInt32(_view, OffSeq, _seq);
                Marshal.WriteInt32(_view, OffVisible, 0);
                Marshal.WriteInt32(_view, OffEvRead, Marshal.ReadInt32(_view, OffEvWrite));

                _pump.Tick += (s, e) => Pump();
                _pump.Start();
                Log.Write("Hook: paylaşılan bellek hazır");
            }
            catch (Exception ex) { Log.Write("Hook köprüsü kurulamadı: " + ex); }
        }

        // ---------- bant düzeni ----------

        public void SetLayout(double dipW, double dipH, bool right, bool visible)
        {
            if (!Ok) return;
            Marshal.WriteInt64(_view, OffDipW, BitConverter.DoubleToInt64Bits(dipW));
            Marshal.WriteInt64(_view, OffDipH, BitConverter.DoubleToInt64Bits(dipH));
            Marshal.WriteInt32(_view, OffSide, right ? 0 : 1);
            Thread.MemoryBarrier();
            Marshal.WriteInt32(_view, OffVisible, visible ? 1 : 0);
        }

        public void SetVisible(bool visible)
        {
            if (Ok) Marshal.WriteInt32(_view, OffVisible, visible ? 1 : 0);
        }

        /// <summary>Kareyi yazar. fill: piksel arabelleğinin başına (w*h*4 bayt, önceden çarpılmış BGRA) yazan işlev.</summary>
        public bool PublishFrame(int w, int h, Func<IntPtr, bool> fill)
        {
            if (!Ok || w <= 0 || h <= 0 || w > MaxW || h > MaxH) return false;
            Marshal.WriteInt32(_view, OffSeq, _seq + 1);        // tek sayı: yazılıyor
            Thread.MemoryBarrier();
            Marshal.WriteInt32(_view, OffW, w);
            Marshal.WriteInt32(_view, OffH, h);
            bool ok = false;
            try { ok = fill(IntPtr.Add(_view, HeaderSize)); }
            finally
            {
                Thread.MemoryBarrier();
                _seq += 2;
                Marshal.WriteInt32(_view, OffSeq, _seq);        // çift sayı: bitti
            }
            return ok;
        }

        // ---------- olaylar ----------

        void Pump()
        {
            if (!Ok || _disposed) return;
            try
            {
                Marshal.WriteInt32(_view, OffBeat, ++_beat);
                int w = Marshal.ReadInt32(_view, OffEvWrite);
                int r = Marshal.ReadInt32(_view, OffEvRead);
                if (w - r > EventSlots) r = w - EventSlots;
                int guard = 0;
                while (r != w && guard++ < EventSlots)
                {
                    int off = OffEvents + (r & (EventSlots - 1)) * 16;
                    int type = Marshal.ReadInt32(_view, off);
                    int x = Marshal.ReadInt32(_view, off + 4);
                    int delta = Marshal.ReadInt32(_view, off + 12);
                    r++;
                    Marshal.WriteInt32(_view, OffEvRead, r);
                    if (type == 1) { var h = Wheel; if (h != null) h(delta); }
                    else if (type == 2) { var h = DoubleClick; if (h != null) h(x); }
                    else if (type == 3) { var h = RightClick; if (h != null) h(x); }
                    else if (type >= 4 && type <= 7) { var h = Button; if (h != null) h(type, x); }
                }
            }
            catch (Exception ex) { Log.Write("Hook olay döngüsü hatası: " + ex.Message); }
        }

        // ---------- enjeksiyon ----------

        static int ExplorerPid()
        {
            IntPtr tray = K.FindWindowW("Shell_TrayWnd", null);
            if (tray == IntPtr.Zero) return 0;
            uint pid; K.GetWindowThreadProcessId(tray, out pid);
            return (int)pid;
        }

        static bool IsLoaded(int pid, string moduleName)
        {
            try
            {
                using (var p = Process.GetProcessById(pid))
                    foreach (ProcessModule m in p.Modules)
                        if (string.Equals(m.ModuleName, moduleName, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch { }
            return false;
        }

        // ---- Sürümlü DLL: exe yanındaki DLL, içeriğinin özetiyle adlandırılıp Setting\hook altına kopyalanır.
        // Böylece yeni sürüm farklı adla yüklenir (eski DLL Explorer'da kilitli kalsa da); eski kanca kendini söker.
        public static string DataDir
        {
            get
            {
                string b = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return string.IsNullOrEmpty(b) ? Path.Combine(AppPaths.Dir, "hook-data") : Path.Combine(b, "TaskbarMeter");
            }
        }
        static string HookDir { get { return Path.Combine(DataDir, "hook"); } }

        /// <summary>Eski sürümlerin exe yanındaki Setting\hook kopyalarını (Explorer'da yüklü değillerse) siler.</summary>
        static void CleanLegacyCopies()
        {
            try
            {
                string old = Path.Combine(AppPaths.Dir, "hook");
                if (!Directory.Exists(old)) return;
                foreach (var f in Directory.GetFiles(old, "TaskbarMeterHook.*.dll"))
                    try { File.Delete(f); } catch { }
                try { Directory.Delete(old); } catch { }
            }
            catch { }
        }

        string _prepSrc, _prepPath;
        uint _prepId;
        DateTime _prepStamp;
        int _okPid;
        int _okTick;

        bool Prepare(string src, out string path)
        {
            path = null;
            var fi = new FileInfo(src);
            if (_prepPath != null && _prepSrc == src && fi.LastWriteTimeUtc == _prepStamp && File.Exists(_prepPath)) { path = _prepPath; return true; }

            byte[] data = File.ReadAllBytes(src);
            uint id;
            using (var sha = SHA256.Create()) id = BitConverter.ToUInt32(sha.ComputeHash(data), 0);
            string target = src;
            try
            {
                // Kopyalar exe klasöründe değil %LOCALAPPDATA%\TaskbarMeter\hook altında durur: Explorer yüklü DLL'i kilitler,
                // böylece uygulama klasörü (exe, Setting) kilitsiz kalır ve silinip yenisiyle değiştirilebilir.
                string dir = HookDir;
                Directory.CreateDirectory(dir);
                CleanLegacyCopies();
                string name = "TaskbarMeterHook." + id.ToString("x8") + ".dll";
                target = Path.Combine(dir, name);
                if (!File.Exists(target)) File.WriteAllBytes(target, data);
                // Eski kopyaları temizle (Explorer'da yüklü olanlar silinemez; sorun değil)
                foreach (var f in Directory.GetFiles(dir, "TaskbarMeterHook.*.dll"))
                    if (!string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase))
                        try { File.Delete(f); } catch { }
            }
            catch (Exception ex)
            {
                Note("Hook DLL kopyası hazırlanamadı, exe yanındaki dosya kullanılacak: " + ex.Message);
                target = src; id = 0;
            }
            _prepSrc = src; _prepPath = target; _prepId = id; _prepStamp = fi.LastWriteTimeUtc;
            path = target;
            return true;
        }

        /// <summary>DLL Explorer'da yüklü değilse yükler. Yüklüyse (veya yüklendiyse) true.</summary>
        public bool EnsureInjected(string dllPath)
        {
            try
            {
                if (!File.Exists(dllPath)) { Note("Hook DLL yok: " + dllPath); return false; }
                int pid = ExplorerPid();
                if (pid == 0) { Note("Hook: Shell_TrayWnd bulunamadı"); return false; }

                string path;
                if (!Prepare(dllPath, out path)) return false;
                if (Ok) Marshal.WriteInt32(_view, OffActiveId, unchecked((int)_prepId));   // bu kimlikten başkası bant eklemez

                // Yüklü mü? Pahalı bir taramadır: yüklü bulunduysa 30 sn boyunca tekrar bakma
                if (pid == _okPid && unchecked(Environment.TickCount - _okTick) < 30000) return true;
                if (IsLoaded(pid, Path.GetFileName(path))) { _okPid = pid; _okTick = Environment.TickCount; return true; }
                _okPid = 0;

                string err = Inject(pid, path);
                Note(err == null ? "Hook DLL explorer.exe (" + pid + ") içine yüklendi" : "Hook enjeksiyonu başarısız: " + err);
                return err == null;
            }
            catch (Exception ex) { Note("Hook enjeksiyon hatası: " + ex.Message); return false; }
        }

        void Note(string s)
        {
            if (s == _lastInjectNote) return;
            _lastInjectNote = s;
            Log.Write(s);
        }

        /// <summary>Kanca yüklü ve çalışıyorsa bandı (yeniden) takmasını ister.</summary>
        public void RequestAttach() { if (_loadEv != IntPtr.Zero) K.SetEvent(_loadEv); }

        /// <summary>Kancadan bandı ve ayrılan alanı kaldırmasını ister; kalkana kadar (en çok ~2.5 sn) bekler.</summary>
        public void Shutdown()
        {
            try
            {
                if (!Ok) return;
                Marshal.WriteInt32(_view, OffVisible, 0);
                if (_shutdownEv == IntPtr.Zero || Marshal.ReadInt32(_view, OffState) != 2) return;
                // Kanca gerçekten canlı mı? (Explorer yeniden başladıysa durum bayat kalmış olabilir)
                int b1 = Marshal.ReadInt32(_view, OffHookBeat);
                Thread.Sleep(120);
                if (Marshal.ReadInt32(_view, OffHookBeat) == b1) { Log.Write("Hook: canlı değil, kapatma beklenmedi"); return; }
                K.SetEvent(_shutdownEv);
                for (int i = 0; i < 50 && Marshal.ReadInt32(_view, OffState) == 2; i++) Thread.Sleep(50);
                Log.Write("Hook: bant kaldırma sonrası durum=" + Marshal.ReadInt32(_view, OffState));
            }
            catch (Exception ex) { Log.Write("Hook kapatma hatası: " + ex.Message); }
        }

        static string Inject(int pid, string dllPath)
        {
            IntPtr proc = K.OpenProcess(0x0002 | 0x0400 | 0x0008 | 0x0020 | 0x0010, false, pid); // CREATE_THREAD|QUERY|VM_OPERATION|VM_WRITE|VM_READ
            if (proc == IntPtr.Zero) return "OpenProcess hata=" + Marshal.GetLastWin32Error();
            IntPtr mem = IntPtr.Zero, th = IntPtr.Zero;
            try
            {
                byte[] bytes = Encoding.Unicode.GetBytes(dllPath + "\0");
                mem = K.VirtualAllocEx(proc, IntPtr.Zero, (UIntPtr)bytes.Length, 0x3000, 0x04);
                if (mem == IntPtr.Zero) return "VirtualAllocEx hata=" + Marshal.GetLastWin32Error();
                UIntPtr written;
                if (!K.WriteProcessMemory(proc, mem, bytes, (UIntPtr)bytes.Length, out written)) return "WriteProcessMemory hata=" + Marshal.GetLastWin32Error();
                IntPtr ll = K.GetProcAddress(K.GetModuleHandleW("kernel32.dll"), "LoadLibraryW");
                if (ll == IntPtr.Zero) return "LoadLibraryW adresi bulunamadı";
                uint tid;
                th = K.CreateRemoteThread(proc, IntPtr.Zero, UIntPtr.Zero, ll, mem, 0, out tid);
                if (th == IntPtr.Zero) return "CreateRemoteThread hata=" + Marshal.GetLastWin32Error();
                if (K.WaitForSingleObject(th, 8000) != 0)
                {
                    mem = IntPtr.Zero;   // iş parçacığı yolu hâlâ okuyor olabilir: belleği bırakma (küçük sızıntı, Explorer çökmesinden iyi)
                    return "LoadLibraryW zaman aşımı";
                }
                uint code; K.GetExitCodeThread(th, out code);
                return code == 0 ? "LoadLibraryW 0 döndürdü (DLL yüklenemedi; x64 derleme ve bağımlılıklar kontrol edilmeli)" : null;
            }
            finally
            {
                if (th != IntPtr.Zero) K.CloseHandle(th);
                if (mem != IntPtr.Zero) K.VirtualFreeEx(proc, mem, UIntPtr.Zero, 0x8000);
                K.CloseHandle(proc);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _pump.Stop(); _pump.Dispose(); } catch { }
            // Tutamaçlar (bellek, olaylar) exe kapanınca işletim sistemince kapatılır. Kanca bellek nesnesini
            // kendi tutamacıyla canlı tutar; yeniden başlayan exe aynı belleğe bağlanır.
            if (_view != IntPtr.Zero) { K.UnmapViewOfFile(_view); _view = IntPtr.Zero; }
        }

        static class K
        {
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            public static extern IntPtr CreateFileMappingW(IntPtr file, IntPtr attrs, uint protect, uint hi, uint lo, string name);
            [DllImport("kernel32.dll", SetLastError = true)]
            public static extern IntPtr MapViewOfFile(IntPtr map, uint access, uint hi, uint lo, UIntPtr bytes);
            [DllImport("kernel32.dll")] public static extern bool UnmapViewOfFile(IntPtr p);
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            public static extern IntPtr CreateEventW(IntPtr attrs, bool manual, bool initial, string name);
            [DllImport("kernel32.dll")] public static extern bool SetEvent(IntPtr ev);
            [DllImport("kernel32.dll")] public static extern bool ResetEvent(IntPtr ev);
            [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
            [DllImport("kernel32.dll", SetLastError = true)]
            public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
            [DllImport("kernel32.dll", SetLastError = true)]
            public static extern IntPtr VirtualAllocEx(IntPtr proc, IntPtr addr, UIntPtr size, uint type, uint protect);
            [DllImport("kernel32.dll", SetLastError = true)]
            public static extern bool VirtualFreeEx(IntPtr proc, IntPtr addr, UIntPtr size, uint type);
            [DllImport("kernel32.dll", SetLastError = true)]
            public static extern bool WriteProcessMemory(IntPtr proc, IntPtr addr, byte[] buf, UIntPtr size, out UIntPtr written);
            [DllImport("kernel32.dll", SetLastError = true)]
            public static extern IntPtr CreateRemoteThread(IntPtr proc, IntPtr attrs, UIntPtr stack, IntPtr start, IntPtr param, uint flags, out uint tid);
            [DllImport("kernel32.dll")] public static extern uint WaitForSingleObject(IntPtr h, uint ms);
            [DllImport("kernel32.dll")] public static extern bool GetExitCodeThread(IntPtr h, out uint code);
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandleW(string name);
            [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] public static extern IntPtr GetProcAddress(IntPtr mod, string name);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowW(string cls, string title);
            [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        }
    }
}
