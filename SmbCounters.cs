using System;
using System.Runtime.InteropServices;

namespace TaskbarMeterBand
{
    /// <summary>
    /// Windows'un SMB performans sayaçları (PDH, İngilizce yollarla: Türkçe Windows'ta da çalışır).
    /// Ağdaki paylaşımlara okuma/yazma (SMB istemci) ve bu bilgisayarın paylaşımlarına gelen istekler (SMB sunucu)
    /// bayt/sn olarak toplanır. Ağ kartı sayacından çıkarılarak yerel ağ dosya trafiği hızdan düşülür.
    /// Yönetici izni gerekmez.
    /// </summary>
    internal sealed class SmbCounters : IDisposable
    {
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhOpenQuery(string dataSource, IntPtr userData, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr userData, out IntPtr counter);
        [DllImport("pdh.dll")]
        static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")]
        static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint bufferSize, ref uint itemCount, IntPtr buffer);
        [DllImport("pdh.dll")]
        static extern uint PdhCloseQuery(IntPtr query);

        const uint PDH_FMT_DOUBLE = 0x00000200;
        const uint PDH_MORE_DATA = 0x800007D2;
        // x64: PDH_FMT_COUNTERVALUE_ITEM_W = { LPWSTR szName (8); DWORD CStatus (4) + 4 boşluk; double (8) } = 24 bayt
        const int ItemSize = 24;

        IntPtr _query;
        IntPtr _clientRead, _clientWrite, _serverRead, _serverWrite;
        bool _loggedFail;

        public bool Available { get { return _query != IntPtr.Zero; } }

        public SmbCounters()
        {
            try
            {
                if (IntPtr.Size != 8) { Log.Write("SMB sayaçları yalnızca x64'te desteklenir"); return; }
                if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0) { _query = IntPtr.Zero; Log.Write("SMB sayaçları: PDH sorgusu açılamadı"); return; }
                _clientRead = Add(@"\SMB Client Shares(*)\Read Bytes/sec");
                _clientWrite = Add(@"\SMB Client Shares(*)\Write Bytes/sec");
                _serverRead = Add(@"\SMB Server Shares(*)\Read Bytes/sec");
                _serverWrite = Add(@"\SMB Server Shares(*)\Write Bytes/sec");
                if (_clientRead == IntPtr.Zero && _clientWrite == IntPtr.Zero && _serverRead == IntPtr.Zero && _serverWrite == IntPtr.Zero)
                {
                    Log.Write("SMB sayaçları bulunamadı; yerel ağ filtresi çalışmayacak");
                    Dispose();
                    return;
                }
                PdhCollectQueryData(_query);   // ilk toplama: oranlar bir sonrakinden itibaren hesaplanır
                Log.Write("SMB sayaçları hazır");
            }
            catch (Exception ex) { Log.Write("SMB sayaçları kurulamadı: " + ex.Message); Dispose(); }
        }

        IntPtr Add(string path)
        {
            IntPtr c;
            uint r = PdhAddEnglishCounterW(_query, path, IntPtr.Zero, out c);
            if (r != 0) { Log.Write("SMB sayacı eklenemedi (" + path + "): 0x" + r.ToString("X8")); return IntPtr.Zero; }
            return c;
        }

        /// <summary>
        /// Son iki toplama arasındaki SMB hızı (bayt/sn). rx: ağdan gelen (istemci okuma + sunucu yazma),
        /// tx: ağa giden (istemci yazma + sunucu okuma). Veri yoksa false.
        /// </summary>
        public bool Read(out double rx, out double tx)
        {
            rx = tx = 0;
            if (_query == IntPtr.Zero) return false;
            try
            {
                if (PdhCollectQueryData(_query) != 0) return false;
                rx = Sum(_clientRead) + Sum(_serverWrite);
                tx = Sum(_clientWrite) + Sum(_serverRead);
                return true;
            }
            catch (Exception ex)
            {
                if (!_loggedFail) { _loggedFail = true; Log.Write("SMB sayaçları okunamadı: " + ex.Message); }
                return false;
            }
        }

        static double Sum(IntPtr counter)
        {
            if (counter == IntPtr.Zero) return 0;
            uint size = 0, count = 0;
            uint r = PdhGetFormattedCounterArrayW(counter, PDH_FMT_DOUBLE, ref size, ref count, IntPtr.Zero);
            if (r != PDH_MORE_DATA || size == 0 || count == 0) return 0;   // paylaşım yok / henüz oran yok
            IntPtr buf = Marshal.AllocHGlobal((int)size);
            try
            {
                r = PdhGetFormattedCounterArrayW(counter, PDH_FMT_DOUBLE, ref size, ref count, buf);
                if (r != 0) return 0;
                double sum = 0;
                for (int i = 0; i < count; i++)
                {
                    IntPtr item = IntPtr.Add(buf, i * ItemSize);
                    int status = Marshal.ReadInt32(item, 8);
                    if (status != 0 && status != 1) continue;             // geçerli / yeni veri değilse atla
                    double v = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, 16));
                    if (!double.IsNaN(v) && !double.IsInfinity(v) && v > 0) sum += v;
                }
                return sum;
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        public void Dispose()
        {
            if (_query != IntPtr.Zero) { try { PdhCloseQuery(_query); } catch { } _query = IntPtr.Zero; }
        }
    }
}
