using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace TaskbarMeterBand
{
    /// <summary>
    /// Windows Core Audio için bağımlılıksız (NAudio'suz) COM arayüzü.
    /// Araç çubuğu explorer.exe içinde çalıştığından ek DLL kullanmamak için kasıtlı.
    /// </summary>
    public static class AudioMonitor
    {
        const int eRender = 0;
        const int eMultimedia = 1;
        const int DEVICE_STATE_ACTIVE = 1;
        const int CLSCTX_ALL = 23;

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class MMDeviceEnumeratorCom { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IMMDeviceCollection ppDevices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
            [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr pClient);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr pClient);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out int pcDevices);
            [PreserveSig] int Item(int nDevice, out IMMDevice ppDevice);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams,
                [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
            [PreserveSig] int OpenPropertyStore(int stgmAccess, out IPropertyStore ppProperties);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
            [PreserveSig] int GetState(out int pdwState);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PROPERTYKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PROPVARIANT
        {
            public ushort vt;
            public ushort r1, r2, r3;
            public IntPtr p;
            public IntPtr p2;
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out int cProps);
            [PreserveSig] int GetAt(int iProp, out PROPERTYKEY pkey);
            [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
            [PreserveSig] int SetValue(ref PROPERTYKEY key, ref PROPVARIANT pv);
            [PreserveSig] int Commit();
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr pNotify);
            [PreserveSig] int UnregisterControlChangeNotify(IntPtr pNotify);
            [PreserveSig] int GetChannelCount(out int pnChannelCount);
            [PreserveSig] int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
            [PreserveSig] int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
            [PreserveSig] int GetMasterVolumeLevel(out float pfLevelDB);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float pfLevel);
            [PreserveSig] int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
            [PreserveSig] int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
        }

        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioMeterInformation
        {
            [PreserveSig] int GetPeakValue(out float pfPeak);
            [PreserveSig] int GetMeteringChannelCount(out int pnChannelCount);
            [PreserveSig] int GetChannelsPeakValues(uint u32ChannelCount, [In, Out] float[] afPeakValues);
            [PreserveSig] int QueryHardwareSupport(out uint pdwHardwareSupportMask);
        }

        [DllImport("ole32.dll")]
        static extern int PropVariantClear(ref PROPVARIANT pvar);

        static void Release(object o)
        {
            try { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); }
            catch { }
        }

        static string FriendlyName(IMMDevice dev)
        {
            IPropertyStore store = null;
            try
            {
                if (dev.OpenPropertyStore(0, out store) != 0 || store == null) return null;
                var key = new PROPERTYKEY
                {
                    fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), // PKEY_Device_FriendlyName
                    pid = 14
                };
                PROPVARIANT pv;
                if (store.GetValue(ref key, out pv) != 0) return null;
                try { return pv.vt == 31 ? Marshal.PtrToStringUni(pv.p) : null; } // VT_LPWSTR
                finally { PropVariantClear(ref pv); }
            }
            catch { return null; }
            finally { Release(store); }
        }

        public const string DefaultName = "Varsayılan";

        static readonly Stopwatch Clock = Stopwatch.StartNew();
        static Dictionary<string, string> _idByName = new Dictionary<string, string>();
        static long _cacheStamp = -100000;

        /// <summary>Etkin ses çıkış cihazları (ad, id).</summary>
        static List<KeyValuePair<string, string>> Enumerate()
        {
            var list = new List<KeyValuePair<string, string>>();
            IMMDeviceEnumerator en = null;
            IMMDeviceCollection col = null;
            try
            {
                en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                if (en.EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, out col) != 0 || col == null) return list;

                int count;
                col.GetCount(out count);
                for (int i = 0; i < count; i++)
                {
                    IMMDevice dev;
                    if (col.Item(i, out dev) != 0 || dev == null) continue;
                    try
                    {
                        string id;
                        dev.GetId(out id);
                        list.Add(new KeyValuePair<string, string>(FriendlyName(dev) ?? id, id));
                    }
                    finally { Release(dev); }
                }
            }
            catch (Exception ex) { Log.Write("Ses cihazları listelenemedi: " + ex.Message); }
            finally { Release(col); Release(en); }
            return list;
        }

        /// <summary>Ayar penceresindeki liste: "Varsayılan" + cihaz adları.</summary>
        public static List<string> ListDeviceNames()
        {
            var names = new List<string> { DefaultName };
            foreach (var kv in Enumerate())
                if (!names.Contains(kv.Key)) names.Add(kv.Key);
            return names;
        }

        static string ResolveId(string name)
        {
            long now = Clock.ElapsedMilliseconds;
            string id;
            if (now - _cacheStamp < 10000 && _idByName.TryGetValue(name, out id)) return id;

            var map = new Dictionary<string, string>();
            foreach (var kv in Enumerate())
                if (!map.ContainsKey(kv.Key)) map[kv.Key] = kv.Value;
            _idByName = map;
            _cacheStamp = now;
            return map.TryGetValue(name, out id) ? id : null;
        }

        // Ses arayüzü bir kez çözülür ve saklanır; böylece saniyede ~30 kez okumak ucuzdur.
        static IMMDeviceEnumerator _en;
        static IMMDevice _dev;
        static IAudioEndpointVolume _vol;
        static IAudioMeterInformation _meter;
        static string _curName;
        static long _resolvedAt = -100000;

        static void ReleaseCached()
        {
            Release(_meter); Release(_vol); Release(_dev); Release(_en);
            _meter = null; _vol = null; _dev = null; _en = null;
        }

        static void Resolve(string deviceName)
        {
            ReleaseCached();
            _curName = deviceName;
            _resolvedAt = Clock.ElapsedMilliseconds;
            try
            {
                _en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();

                string id = null;
                if (!string.IsNullOrEmpty(deviceName) && deviceName != DefaultName)
                    id = ResolveId(deviceName);

                bool named = !string.IsNullOrEmpty(deviceName) && deviceName != DefaultName;
                if (named && id == null) { ReleaseCached(); return; }   // seçili cihaz yok: varsayılanın sesini gösterme

                if (id == null)
                {
                    if (_en.GetDefaultAudioEndpoint(eRender, eMultimedia, out _dev) != 0 || _dev == null) { ReleaseCached(); return; }
                }
                else if (_en.GetDevice(id, out _dev) != 0 || _dev == null) { ReleaseCached(); return; }

                var iid = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
                object o;
                if (_dev.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out o) != 0 || o == null) { ReleaseCached(); return; }
                _vol = (IAudioEndpointVolume)o;

                // Çıkışta ses var mı? (tepe seviye ölçer) — başarısız olursa yalnızca bu özellik çalışmaz
                try
                {
                    var iidM = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
                    object om;
                    if (_dev.Activate(ref iidM, CLSCTX_ALL, IntPtr.Zero, out om) == 0 && om != null)
                        _meter = (IAudioMeterInformation)om;
                }
                catch (Exception ex) { Log.Write("Ses ölçer açılamadı: " + ex.Message); }
            }
            catch (Exception ex)
            {
                Log.Write("Ses cihazı açılamadı: " + ex.Message);
                ReleaseCached();
            }
        }

        /// <summary>Seçili cihazın sessiz (mute) durumunu tersine çevirir. Ölçüm iş parçacığından çağrılmalı.</summary>
        public static void ToggleMute(string deviceName)
        {
            try
            {
                if (_vol == null || deviceName != _curName) Resolve(deviceName);
                if (_vol == null) return;
                bool mute;
                if (_vol.GetMute(out mute) != 0) { ReleaseCached(); return; }
                Guid ctx = Guid.Empty;
                if (_vol.SetMute(!mute, ref ctx) != 0) ReleaseCached();
            }
            catch (Exception ex)
            {
                Log.Write("Sessize alma başarısız: " + ex.Message);
                ReleaseCached();
            }
        }

        /// <summary>Sessizi doğrudan açar/kapatır. Ölçüm iş parçacığından çağrılmalı.</summary>
        public static void SetMute(string deviceName, bool mute)
        {
            try
            {
                if (_vol == null || deviceName != _curName) Resolve(deviceName);
                if (_vol == null) return;
                Guid ctx = Guid.Empty;
                if (_vol.SetMute(mute, ref ctx) != 0) ReleaseCached();
            }
            catch (Exception ex)
            {
                Log.Write("Sessiz ayarlanamadı: " + ex.Message);
                ReleaseCached();
            }
        }

        /// <summary>Etkin ses çıkış cihazları arasında dir (+1 sonraki, -1 önceki) kadar ilerler; yeni adı döndürür. Ölçüm iş parçacığından çağrılmalı.</summary>
        public static string CycleDevice(string current, int dir)
        {
            var names = ListDeviceNames();
            if (names.Count < 2) return current;
            int i = names.IndexOf(current);
            if (i < 0) i = 0;
            i = ((i + dir) % names.Count + names.Count) % names.Count;
            return names[i];
        }

        /// <summary>
        /// Ana ses seviyesini yüzde puanı kadar değiştirir (+ artırır, - azaltır; 0-100 arasında kalır).
        /// Artırırken sessizdeyse sessizi kapatır (Windows'un kendi davranışı gibi). Ölçüm iş parçacığından çağrılmalı.
        /// </summary>
        public static void ChangeVolume(string deviceName, double deltaPercent)
        {
            try
            {
                if (_vol == null || deviceName != _curName) Resolve(deviceName);
                if (_vol == null) return;
                float level;
                if (_vol.GetMasterVolumeLevelScalar(out level) != 0) { ReleaseCached(); return; }
                double target = Math.Round(level * 100.0) + deltaPercent;
                target = Math.Max(0, Math.Min(100, target));
                Guid ctx = Guid.Empty;
                if (deltaPercent > 0)
                {
                    bool mute;
                    if (_vol.GetMute(out mute) == 0 && mute) _vol.SetMute(false, ref ctx);
                }
                if (_vol.SetMasterVolumeLevelScalar((float)(target / 100.0), ref ctx) != 0) ReleaseCached();
            }
            catch (Exception ex)
            {
                Log.Write("Ses seviyesi değiştirilemedi: " + ex.Message);
                ReleaseCached();
            }
        }

        /// <summary>Cihazın çıkışındaki anlık tepe seviye (0..1). ReadVolume'dan sonra çağrılır; ölçer yoksa 0.</summary>
        public static float ReadPeak()
        {
            try
            {
                var mt = _meter;
                if (mt == null) return 0f;
                float p;
                if (mt.GetPeakValue(out p) != 0) return 0f;
                return Math.Max(0f, Math.Min(1f, p));
            }
            catch { return 0f; }
        }

        public const double VolMissing = -1;   // cihaz yok / okunamadı
        public const double VolMuted = -2;     // sessizde

        /// <summary>Ses seviyesi 0-100; cihaz yoksa VolMissing (-1), sessizdeyse VolMuted (-2).</summary>
        public static double ReadVolume(string deviceName)
        {
            try
            {
                long now = Clock.ElapsedMilliseconds;
                bool changed = deviceName != _curName;
                bool needResolve = _vol == null
                    ? (changed || now - _resolvedAt > 1000)   // başarısızsa saniyede bir tekrar dene
                    : (changed || now - _resolvedAt > 3000);  // varsayılan cihaz değişmiş olabilir
                if (needResolve) Resolve(deviceName);
                if (_vol == null) return VolMissing;

                bool mute;
                if (_vol.GetMute(out mute) != 0) { ReleaseCached(); return VolMissing; }
                if (mute) return VolMuted;

                float level;
                if (_vol.GetMasterVolumeLevelScalar(out level) != 0) { ReleaseCached(); return VolMissing; }
                return Math.Max(0, Math.Min(100, level * 100.0));
            }
            catch (Exception ex)
            {
                Log.Write("Ses okunamadı: " + ex.Message);
                ReleaseCached();
                return VolMissing;
            }
        }
    }

    public class NetMonitor
    {
        public const string AutoName = "Otomatik";

        public double DownBytesPerSec { get; private set; }
        public double UpBytesPerSec { get; private set; }

        static bool IsUsable(NetworkInterface ni) =>
            ni.OperationalStatus == OperationalStatus.Up &&
            ni.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
            ni.NetworkInterfaceType != NetworkInterfaceType.Tunnel;

        /// <summary>İnternet çıkış kapısı (default gateway) olan bağdaştırıcı mı?</summary>
        static bool HasGateway(NetworkInterface ni)
        {
            try
            {
                foreach (var gw in ni.GetIPProperties().GatewayAddresses)
                {
                    var a = gw.Address;
                    if (a != null && !a.Equals(IPAddress.Any) && !a.Equals(IPAddress.IPv6Any)) return true;
                }
            }
            catch { }
            return false;
        }

        public static List<string> ListAdapterNames()
        {
            var list = new List<string> { AutoName };
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                    if (ni.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                        ni.NetworkInterfaceType != NetworkInterfaceType.Tunnel &&
                        !list.Contains(ni.Name))
                        list.Add(ni.Name);
            }
            catch { }
            return list;
        }

        SmbCounters _smb;

        // Her bağdaştırıcı ayrı izlenir: biri eklenip çıkınca (VPN) toplam sıçramaz.
        struct Prev { public long Rx, Tx; }
        readonly Dictionary<string, Prev> _prev = new Dictionary<string, Prev>();
        long _lastStamp;
        string _lastAdapter;

        /// <summary>Uykudan dönüş vb. durumlarda ilk ölçümü atlatır.</summary>
        public void Reset()
        {
            _prev.Clear();
            _lastStamp = 0;
            DownBytesPerSec = 0; UpBytesPerSec = 0;
        }

        /// <param name="excludeSmb">true: SMB (ağ paylaşımı) dosya trafiği hızdan düşülür.</param>
        public void Sample(string adapterName, bool excludeSmb = false)
        {
            long now = Stopwatch.GetTimestamp();
            double dt = _lastStamp == 0 ? 0 : (now - _lastStamp) / (double)Stopwatch.Frequency;
            if (adapterName != _lastAdapter) { _prev.Clear(); dt = 0; }
            if (dt > 30) { _prev.Clear(); dt = 0; }   // uyku/donma sonrası: bu ölçüm geçersiz

            long dRx = 0, dTx = 0;
            var seen = new HashSet<string>();
            try
            {
                bool auto = string.IsNullOrEmpty(adapterName) || adapterName == AutoName;

                var picked = new List<NetworkInterface>();
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (!IsUsable(ni)) continue;
                    if (!auto && ni.Name != adapterName) continue;
                    picked.Add(ni);
                }

                // Otomatik: sanal/yan adaptörleri (WSL, Hyper-V, VPN...) saymamak için
                // yalnızca internet çıkış kapısı olanları topla
                if (auto)
                {
                    var withGw = picked.Where(HasGateway).ToList();
                    if (withGw.Count > 0) picked = withGw;

                    // VPN + fiziksel kart birlikte kapıya sahipse trafik iki kez sayılır:
                    // sanal (Ppp/Tunnel benzeri) olanlar varken yalnızca onları say.
                    var virt = picked.Where(n => n.NetworkInterfaceType == NetworkInterfaceType.Ppp ||
                                                                                                  IsVpnLike(n)).ToList();
                    if (virt.Count > 0 && virt.Count < picked.Count) picked = virt;
                }

                foreach (var ni in picked)
                {
                    try
                    {
                        var st = ni.GetIPStatistics();
                        long rx = st.BytesReceived, tx = st.BytesSent;
                        string key = ni.Id;
                        seen.Add(key);
                        Prev p;
                        if (dt > 0 && _prev.TryGetValue(key, out p))
                        {
                            // 32 bit sayaç taşması veya sıfırlanma: negatif farkı at
                            if (rx >= p.Rx) dRx += rx - p.Rx;
                            if (tx >= p.Tx) dTx += tx - p.Tx;
                        }
                        _prev[key] = new Prev { Rx = rx, Tx = tx };
                    }
                    catch { }
                }
            }
            catch { }

            // listeden düşen bağdaştırıcıları unut (geri gelirse ilk ölçümü atlanır)
            if (_prev.Count != seen.Count)
                foreach (var k in _prev.Keys.Where(k => !seen.Contains(k)).ToList()) _prev.Remove(k);

            double smbRx = 0, smbTx = 0;
            if (excludeSmb)
            {
                if (_smb == null) _smb = new SmbCounters();
                _smb.Read(out smbRx, out smbTx);
            }
            else if (_smb != null) { _smb.Dispose(); _smb = null; }   // yeniden açılırsa taban sıfırdan başlasın

            if (dt > 0)
            {
                DownBytesPerSec = Math.Max(0, dRx / dt - smbRx);
                UpBytesPerSec = Math.Max(0, dTx / dt - smbTx);
            }
            _lastStamp = now; _lastAdapter = adapterName;
        }

        static bool IsVpnLike(NetworkInterface ni)
        {
            string d = (ni.Description ?? "") + " " + (ni.Name ?? "");
            return d.IndexOf("VPN", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   d.IndexOf("TAP-", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   d.IndexOf("WireGuard", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   d.IndexOf("TUN", StringComparison.Ordinal) >= 0 ||
                   d.IndexOf("Wintun", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public void DisposeResources() { if (_smb != null) { _smb.Dispose(); _smb = null; } }

        /// <summary>Hepsi ondalık (1000 tabanlı): 100 Mbit/s = 12,5 MByte/s.</summary>
        public static double Convert(double bytesPerSec, SpeedUnit u)
        {
            switch (u)
            {
                case SpeedUnit.Mbit:  return bytesPerSec * 8 / 1000000.0;
                case SpeedUnit.Kbit:  return bytesPerSec * 8 / 1000.0;
                case SpeedUnit.MByte: return bytesPerSec / 1000000.0;
                default:              return bytesPerSec / 1000.0;
            }
        }

        public static string UnitText(SpeedUnit u) => SpeedUnitConverter.Names[(int)u];
    }
}
