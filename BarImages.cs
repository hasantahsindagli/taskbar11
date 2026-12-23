using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace TaskbarMeterBand
{
    /// <summary>
    /// Bar resmi önbelleği: dosya bir kez okunur (dosya kilitlenmez), istenen piksel boyutuna bir kez ölçeklenir.
    /// Yalnızca arayüz iş parçacığından çağrılır. Okunamayan dosya için bir kez log yazılır, bar rengine dönülür.
    /// </summary>
    internal static class BarImages
    {
        static readonly Dictionary<string, Bitmap> _src = new Dictionary<string, Bitmap>();
        static readonly Dictionary<string, Bitmap> _scaled = new Dictionary<string, Bitmap>();
        static readonly HashSet<string> _logged = new HashSet<string>();

        static void Clear(Dictionary<string, Bitmap> d)
        {
            foreach (var b in d.Values) { try { if (b != null) b.Dispose(); } catch { } }
            d.Clear();
        }

        static void LogOnce(string key, string msg)
        {
            if (_logged.Add(key)) Log.Write(msg);
        }

        /// <summary>path'teki resmi w x h pikselde döndürür (PArgb); yol boş/okunamıyorsa null.</summary>
        public static Bitmap Get(string path, int w, int h)
        {
            if (string.IsNullOrWhiteSpace(path) || w < 1 || h < 1 || w > 4096 || h > 1024) return null;
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists) { LogOnce("yok|" + path, "Bar resmi bulunamadı: " + path); return null; }
                string src = path + "|" + fi.LastWriteTimeUtc.Ticks;
                string key = src + "|" + w + "x" + h;

                Bitmap b;
                if (_scaled.TryGetValue(key, out b)) return b;
                if (_scaled.Count > 12) Clear(_scaled);

                Bitmap s;
                if (!_src.TryGetValue(src, out s))
                {
                    if (_src.Count > 3) Clear(_src);
                    s = Load(path, fi);
                    _src[src] = s;
                }
                if (s == null) { _scaled[key] = null; return null; }

                b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(b))
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);   // kenarlarda şeffaf çizgi oluşmasın
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.Clear(Color.Transparent);
                    g.DrawImage(s, new Rectangle(0, 0, w, h), 0, 0, s.Width, s.Height, GraphicsUnit.Pixel, ia);
                }
                _scaled[key] = b;
                return b;
            }
            catch (Exception ex)
            {
                LogOnce("hata|" + path, "Bar resmi hazırlanamadı: " + ex.Message);
                return null;
            }
        }

        static Bitmap Load(string path, FileInfo fi)
        {
            try
            {
                if (fi.Length > 30L * 1024 * 1024) { LogOnce("buyuk|" + path, "Bar resmi çok büyük (30 MB üstü): " + path); return null; }
                byte[] data = File.ReadAllBytes(path);
                using (var ms = new MemoryStream(data))
                using (var img = Image.FromStream(ms))
                    return new Bitmap(img);   // kopya: akış/dosya bağlantısı kalmaz
            }
            catch (Exception ex)
            {
                LogOnce("oku|" + path, "Bar resmi okunamadı (" + path + "): " + ex.Message);
                return null;
            }
        }
    }
}
