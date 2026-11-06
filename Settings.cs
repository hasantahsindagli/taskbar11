using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Design;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Windows.Forms;
using System.Xml;

namespace TaskbarMeterBand
{
    public enum MeterKind { Ses, Indirme, Yukleme }

    // Sıra önemli: SpeedUnitConverter.Names ile aynı olmalı
    public enum SpeedUnit { Mbit, Kbit, MByte, KByte }

    // Sıra önemli: TextAlignConverter.Names ile aynı olmalı
    public enum TextAlignment { Sola, Ortala, Saga }

    // Sıra önemli: BandSideConverter.Names ile aynı olmalı (0 = eski davranış)
    public enum BandSide { Sag, Sol }

    // Sıra önemli: BarFillConverter.Names ile aynı olmalı (0 = eski davranış: bar sağ uca yaslı, sola doğru dolar)
    public enum BarFillDir { SagdanSola, SoldanSaga }

    internal static class ColorUtil
    {
        public static Color Parse(string hex, Color fallback)
        {
            try { return ColorTranslator.FromHtml(hex); }
            catch { return fallback; }
        }

        public static string ToHex(Color c) => string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
    }

    /// <summary>
    /// Ayar penceresinde kategori sırasını korumak için başa sekme karakteri konur
    /// (PropertyGrid kategorileri alfabetik sıralar; sekme karakteri görünmez ama sıralamayı belirler).
    /// </summary>
    internal static class Cat
    {
        public const string Veri = "\t\t\t\t\tVeri";
        public const string Alan = "\t\t\t\tAlan";
        public const string Yazi = "\t\t\tYazı";
        public const string Border = "\t\tBorder";
        public const string Bar = "\tBar";
        public const string Net = "İnternet hızı";
        public const string Rainbow = "Rainbow";
        public const string Peak = "Ses algılama";

        public const string Kaynaklar = "\t\tKaynaklar";
        public const string Duzen = "\tDüzen";
        public const string Gorunum = "Görünüm";
    }

    // ---- Ayar penceresi yardımcıları ----

    public class FontNameConverter : StringConverter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext context) => true;
        public override bool GetStandardValuesExclusive(ITypeDescriptorContext context) => false;
        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext context) =>
            new StandardValuesCollection(FontFamily.Families.Select(f => f.Name).ToList());
    }

    public class AudioDeviceConverter : StringConverter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext context) => true;
        public override bool GetStandardValuesExclusive(ITypeDescriptorContext context) => true;
        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext context) =>
            new StandardValuesCollection(AudioMonitor.ListDeviceNames());
    }

    public class AdapterConverter : StringConverter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext context) => true;
        public override bool GetStandardValuesExclusive(ITypeDescriptorContext context) => true;
        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext context) =>
            new StandardValuesCollection(NetMonitor.ListAdapterNames());
    }

    /// <summary>Enum değerlerini ayar penceresinde okunaklı adlarla gösterir.</summary>
    public abstract class NamedEnumConverter : EnumConverter
    {
        readonly string[] _names;

        protected NamedEnumConverter(Type enumType, string[] names) : base(enumType) { _names = names; }

        public override object ConvertTo(ITypeDescriptorContext context, CultureInfo culture, object value, Type destinationType)
        {
            if (destinationType == typeof(string) && value != null && value.GetType() == EnumType)
                return _names[Convert.ToInt32(value)];
            return base.ConvertTo(context, culture, value, destinationType);
        }

        public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value)
        {
            var s = value as string;
            if (s != null)
            {
                int i = Array.IndexOf(_names, s);
                if (i >= 0) return Enum.ToObject(EnumType, i);
            }
            return base.ConvertFrom(context, culture, value);
        }
    }

    /// <summary>Hız birimleri: Mbit/s, Kbit/s, MByte/s, KByte/s.</summary>
    public class SpeedUnitConverter : NamedEnumConverter
    {
        public static readonly string[] Names = { "Mbit/s", "Kbit/s", "MByte/s", "KByte/s" };
        public SpeedUnitConverter() : base(typeof(SpeedUnit), Names) { }
    }

    public class BandSideConverter : NamedEnumConverter
    {
        public static readonly string[] Names = { "Sağda (bildirim alanının solunda)", "Solda" };
        public BandSideConverter() : base(typeof(BandSide), Names) { }
    }

    public class BarFillConverter : NamedEnumConverter
    {
        public static readonly string[] Names = { "Sağdan sola (mevcut)", "Soldan sağa" };
        public BarFillConverter() : base(typeof(BarFillDir), Names) { }
    }

    public class TextAlignConverter : NamedEnumConverter
    {
        public static readonly string[] Names = { "Sola", "Ortala", "Sağa" };
        public TextAlignConverter() : base(typeof(TextAlignment), Names) { }
    }

    /// <summary>Renk seçimi: tam renk yelpazesi + özel renkler (Windows renk penceresi).</summary>
    public class FullColorEditor : UITypeEditor
    {
        static int[] _custom;

        public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext context) => UITypeEditorEditStyle.Modal;

        public override bool GetPaintValueSupported(ITypeDescriptorContext context) => true;

        public override void PaintValue(PaintValueEventArgs e)
        {
            if (!(e.Value is Color)) return;
            using (var b = new SolidBrush((Color)e.Value))
                e.Graphics.FillRectangle(b, e.Bounds);
            e.Graphics.DrawRectangle(Pens.Gray, e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1);
        }

        public override object EditValue(ITypeDescriptorContext context, IServiceProvider provider, object value)
        {
            using (var dlg = new ColorDialog { FullOpen = true, AnyColor = true })
            {
                if (value is Color) dlg.Color = (Color)value;
                if (_custom != null) dlg.CustomColors = _custom;
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    _custom = dlg.CustomColors;
                    return dlg.Color;
                }
            }
            return value;
        }
    }

    /// <summary>
    /// Tek bir göstergenin (yazı + bar) ayarları.
    /// ICustomTypeDescriptor: ayar penceresinde alakasız seçenekler gizlenir
    /// (örn. Ses seçiliyken internet hızı ayarları görünmez).
    /// </summary>
    public class SlotSettings : ICustomTypeDescriptor
    {
        // ---- Veri ----
        [Category(Cat.Veri), DisplayName("Göster")]
        public bool Enabled { get; set; } = true;

        [Category(Cat.Veri), DisplayName("Gösterilecek veri")]
        public MeterKind Kind { get; set; } = MeterKind.Ses;

        // ---- Alan ----
        [Category(Cat.Alan), DisplayName("Genişlik (piksel)")]
        public double CellWidth { get; set; } = 110;

        [Category(Cat.Alan), DisplayName("Sıra numarası (küçük sayı daha solda: 1 = en solda, 3 = en sağda)")]
        public int SortOrder { get; set; } = 0;   // 0 = henüz atanmadı; AppSettings.Load/Defaults atar

        // ---- Yazı ----
        [Category(Cat.Yazi), DisplayName("Font"), TypeConverter(typeof(FontNameConverter))]
        public string FontName { get; set; } = "Segoe UI";

        [Category(Cat.Yazi), DisplayName("Yazı boyutu")]
        public double FontSize { get; set; } = 16;

        [Category(Cat.Yazi), DisplayName("Kalın")]
        public bool Bold { get; set; } = true;

        [Browsable(false)] public string TextColorHex { get; set; } = "#FFFFFF";
        [Category(Cat.Yazi), DisplayName("Yazı rengi"), IgnoreDataMember, Editor(typeof(FullColorEditor), typeof(UITypeEditor))]
        public Color TextColor
        {
            get { return ColorUtil.Parse(TextColorHex, Color.White); }
            set { TextColorHex = ColorUtil.ToHex(value); }
        }

        [Category(Cat.Yazi), DisplayName("Yazı X konumu (gösterge içi)")]
        public double TextX { get; set; } = 0;

        [Category(Cat.Yazi), DisplayName("Yazı hizası (gösterge genişliğine göre)"), TypeConverter(typeof(TextAlignConverter))]
        public TextAlignment TextAlign { get; set; } = TextAlignment.Sola;

        [Category(Cat.Yazi), DisplayName("Yazı Y konumu (ortaya göre, - yukarı)")]
        public double TextY { get; set; } = -16;

        // ---- Border ----
        [Category(Cat.Border), DisplayName("Border ekle")]
        public bool BorderEnabled { get; set; } = false;

        [Category(Cat.Border), DisplayName("Parlama (glow) efekti")]
        public bool GlowEnabled { get; set; } = false;

        [Browsable(false)] public string BorderColorHex { get; set; } = "#000000";
        [Category(Cat.Border), DisplayName("Border / parlama rengi"), IgnoreDataMember, Editor(typeof(FullColorEditor), typeof(UITypeEditor))]
        public Color BorderColor
        {
            get { return ColorUtil.Parse(BorderColorHex, Color.Black); }
            set { BorderColorHex = ColorUtil.ToHex(value); }
        }

        [Category(Cat.Border), DisplayName("Border kalınlığı")]
        public double BorderThickness { get; set; } = 1.5;

        [Category(Cat.Border), DisplayName("Parlama yarıçapı (piksel)")]
        public double GlowRadius { get; set; } = 5;

        [Category(Cat.Border), DisplayName("Parlama gücü (0-100)")]
        public double GlowStrength { get; set; } = 80;

        // ---- Bar (sağdan sola dolar) ----
        [Category(Cat.Bar), DisplayName("Barı göster")]
        public bool ShowBar { get; set; } = true;

        [Browsable(false)] public string BarColorHex { get; set; } = "#22C55E";
        [Category(Cat.Bar), DisplayName("Bar rengi"), IgnoreDataMember, Editor(typeof(FullColorEditor), typeof(UITypeEditor))]
        public Color BarColor
        {
            get { return ColorUtil.Parse(BarColorHex, Color.LimeGreen); }
            set { BarColorHex = ColorUtil.ToHex(value); }
        }

        // ---- Rainbow (yalnızca Ses göstergesi): glow rengi ses seviyesine göre 3 renk arasında akar ----
        [Category(Cat.Rainbow), DisplayName("Rainbow'u etkinleştir"),
         Description("Açıkken ayrı bir glow (parlama) katmanı, rengi ses seviyesine göre 1. renkten 2. renge, oradan 3. renge yumuşak geçer.")]
        public bool RainbowEnabled { get; set; }

        [Category(Cat.Rainbow), DisplayName("Rainbow glow boyutu")]
        public double RainbowGlowRadius { get; set; } = 4;

        [Category(Cat.Rainbow), DisplayName("Rainbow glow gücü (0-100)")]
        public double RainbowGlowStrength { get; set; } = 80;

        [Category(Cat.Rainbow), DisplayName("1. renk yüzdesi (bu seviyeye kadar sabit)"), Description("Ses bu yüzdeye kadar yalnızca 1. renktir.")]
        public double Rainbow1Pct { get; set; } = 40;

        [Category(Cat.Rainbow), DisplayName("2. renk yüzdesi (bu seviyede tam 2. renk)")]
        public double Rainbow2Pct { get; set; } = 70;

        [Category(Cat.Rainbow), DisplayName("3. renk yüzdesi (bu seviyede tam 3. renk)"), Description("Bu yüzdeden sonra renk 3. renkte sabit kalır.")]
        public double Rainbow3Pct { get; set; } = 100;

        // ---- Ses algılama (yalnızca Ses göstergesi): çıkışta ses varsa yazı rengi şiddete göre değişir ----
        [Category(Cat.Peak), DisplayName("Ses algılamayı etkinleştir"),
         Description("Windows ses çıkışında (müzik, uyarı, tarayıcı vb.) ses varsa yazının arkasında, şiddetle birlikte parlayan bir glow görünür. Ses yokken görünmez. Yazı rengi değişmez.")]
        public bool PeakEnabled { get; set; }

        [Browsable(false)] public string PeakColorHex { get; set; }
        [Category(Cat.Peak), DisplayName("Ses glow rengi"), IgnoreDataMember, Editor(typeof(FullColorEditor), typeof(UITypeEditor))]
        public Color PeakColor
        {
            get { return RbParse(PeakColorHex, Color.FromArgb(0, 229, 255)); }
            set { PeakColorHex = ColorUtil.ToHex(value); }
        }

        [Category(Cat.Peak), DisplayName("Duyarlılık (0-100)"), Description("Yüksek değer, çok kısık sesleri de algılar.")]
        public double PeakSensitivity { get; set; } = 50;

        [Category(Cat.Peak), DisplayName("Ses glow boyutu")]
        public double PeakGlowRadius { get; set; } = 6;

        [Category(Cat.Peak), DisplayName("Ses glow gücü (0-100)"), Description("En yüksek şiddetteki parlaklık.")]
        public double PeakGlowStrength { get; set; } = 80;

        /// <summary>Tepe seviyesini (0..1, doğrusal) görsel orana (0..1) çevirir: dB ölçeği, duyarlılığa göre taban.</summary>
        public double PeakLevel(double peak)
        {
            if (peak <= 0.00001) return 0;
            double floorDb = -40 - Math.Max(0, Math.Min(100, PeakSensitivity)) * 0.4;   // 50 → -60 dB
            double db = 20 * Math.Log10(peak);
            return Math.Max(0, Math.Min(1, (db - floorDb) / -floorDb));
        }

        [Browsable(false)] public string Rainbow1Hex { get; set; }
        [Browsable(false)] public string Rainbow2Hex { get; set; }
        [Browsable(false)] public string Rainbow3Hex { get; set; }

        static Color RbParse(string hex, Color def) =>
            string.IsNullOrEmpty(hex) ? def : ColorUtil.Parse(hex, def);

        [Category(Cat.Rainbow), DisplayName("1. renk (ses düşük)"), IgnoreDataMember, Editor(typeof(FullColorEditor), typeof(UITypeEditor))]
        public Color Rainbow1
        {
            get { return RbParse(Rainbow1Hex, Color.FromArgb(72, 0, 255)); }
            set { Rainbow1Hex = ColorUtil.ToHex(value); }
        }

        [Category(Cat.Rainbow), DisplayName("2. renk (ses orta)"), IgnoreDataMember, Editor(typeof(FullColorEditor), typeof(UITypeEditor))]
        public Color Rainbow2
        {
            get { return RbParse(Rainbow2Hex, Color.FromArgb(255, 182, 0)); }
            set { Rainbow2Hex = ColorUtil.ToHex(value); }
        }

        [Category(Cat.Rainbow), DisplayName("3. renk (ses yüksek)"), IgnoreDataMember, Editor(typeof(FullColorEditor), typeof(UITypeEditor))]
        public Color Rainbow3
        {
            get { return RbParse(Rainbow3Hex, Color.FromArgb(255, 0, 0)); }
            set { Rainbow3Hex = ColorUtil.ToHex(value); }
        }

        /// <summary>ratio 0..1: 0 → 1. renk, 0.5 → 2. renk, 1 → 3. renk; arası doğrusal geçiş (yalnızca seçilen renkler arasında).</summary>
        public Color RainbowAt(double ratio)
        {
            double t = Math.Max(0, Math.Min(1, ratio)) * 100.0;
            double p1 = Math.Max(0, Math.Min(100, Rainbow1Pct));
            double p2 = Math.Max(p1, Math.Min(100, Rainbow2Pct));
            double p3 = Math.Max(p2, Math.Min(100, Rainbow3Pct));
            Color a, b;
            double u;
            if (t <= p1) { a = b = Rainbow1; u = 0; }
            else if (t <= p2) { a = Rainbow1; b = Rainbow2; u = (t - p1) / (p2 - p1); }
            else if (t <= p3) { a = Rainbow2; b = Rainbow3; u = (t - p2) / (p3 - p2); }
            else { a = b = Rainbow3; u = 0; }
            return Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * u),
                (int)Math.Round(a.G + (b.G - a.G) * u),
                (int)Math.Round(a.B + (b.B - a.B) * u));
        }

        [Category(Cat.Bar), DisplayName("Bar dolum yönü (yalnızca internet hızı göstergeleri)"), TypeConverter(typeof(BarFillConverter))]
        public BarFillDir BarFill { get; set; } = BarFillDir.SagdanSola;

        [Category(Cat.Bar), DisplayName("Bar uzunluğu")]
        public double BarLength { get; set; } = 100;

        [Category(Cat.Bar), DisplayName("Bar genişliği (kalınlık)")]
        public double BarThickness { get; set; } = 6;

        [Category(Cat.Bar), DisplayName("Bar köşe yuvarlaklığı (0 = köşeli, 100 = tam yuvarlak)")]
        public double BarRadius { get; set; } = 100;

        [Category(Cat.Bar), DisplayName("Bar X konumu (gösterge içi)")]
        public double BarX { get; set; } = 0;

        [Category(Cat.Bar), DisplayName("Bar Y konumu (ortaya göre, - yukarı)")]
        public double BarY { get; set; } = 5;

        // ---- İnternet hızı ----
        [Category(Cat.Net), DisplayName("Hız birimi"), TypeConverter(typeof(SpeedUnitConverter))]
        public SpeedUnit Unit { get; set; } = SpeedUnit.MByte;

        [Category(Cat.Net), DisplayName("Birimi göster")]
        public bool ShowUnit { get; set; } = true;

        [Category(Cat.Net), DisplayName("Ondalık basamak sayısı (0-3)")]
        public int Decimals { get; set; } = 1;

        [Category(Cat.Net), DisplayName("Limit (bar bu değerde tam dolar)")]
        public double Limit { get; set; } = 100;

        [Category(Cat.Net), DisplayName("Limitin üstünü yazıda da gösterme")]
        public bool ClampText { get; set; } = true;

        public override string ToString() => Kind.ToString();

        // Eski ayar dosyalarında olmayan yeni üyeler için varsayılanlar
        [OnDeserializing]
        void OnDeserializing(StreamingContext context)
        {
            BarRadius = 100;
            TextAlign = TextAlignment.Sola;
            RainbowGlowRadius = 4; RainbowGlowStrength = 80;
            Rainbow1Pct = 40; Rainbow2Pct = 70; Rainbow3Pct = 100;
            PeakSensitivity = 50; PeakGlowRadius = 6; PeakGlowStrength = 80;
        }

        // ---- Duruma göre gizlenen ayarlar ----

        static readonly string[] NetProps = { nameof(Unit), nameof(ShowUnit), nameof(Decimals), nameof(Limit), nameof(ClampText) };
        static readonly string[] BarProps = { nameof(BarColor), nameof(BarLength), nameof(BarThickness), nameof(BarRadius), nameof(BarX), nameof(BarY), nameof(BarFill) };
        static readonly string[] RainbowProps = { nameof(Rainbow1), nameof(Rainbow2), nameof(Rainbow3), nameof(RainbowGlowRadius), nameof(RainbowGlowStrength), nameof(Rainbow1Pct), nameof(Rainbow2Pct), nameof(Rainbow3Pct) };
        static readonly string[] PeakProps = { nameof(PeakColor), nameof(PeakSensitivity), nameof(PeakGlowRadius), nameof(PeakGlowStrength) };
        static readonly string[] GlowProps = { nameof(GlowRadius), nameof(GlowStrength) };

        bool IsHidden(string name)
        {
            if (Kind == MeterKind.Ses && NetProps.Contains(name)) return true;
            if (!ShowBar && BarProps.Contains(name)) return true;
            if (Kind == MeterKind.Ses && name == nameof(BarFill)) return true;
            if (Kind != MeterKind.Ses && (name == nameof(RainbowEnabled) || RainbowProps.Contains(name))) return true;
            if (!RainbowEnabled && RainbowProps.Contains(name)) return true;
            if (Kind != MeterKind.Ses && (name == nameof(PeakEnabled) || PeakProps.Contains(name))) return true;
            if (!PeakEnabled && PeakProps.Contains(name)) return true;
            if (name == nameof(BorderThickness) && !BorderEnabled) return true;
            if (name == nameof(BorderColor) && !BorderEnabled && !GlowEnabled) return true;
            if (name == nameof(BorderColor) && !BorderEnabled && Kind == MeterKind.Ses && RainbowEnabled) return true;
            if (!GlowEnabled && GlowProps.Contains(name)) return true;
            return false;
        }

        PropertyDescriptorCollection ICustomTypeDescriptor.GetProperties(Attribute[] attributes)
        {
            var all = TypeDescriptor.GetProperties(this, attributes, true);
            var keep = all.Cast<PropertyDescriptor>().Where(p => !IsHidden(p.Name)).ToArray();
            return new PropertyDescriptorCollection(keep);
        }

        PropertyDescriptorCollection ICustomTypeDescriptor.GetProperties() =>
            ((ICustomTypeDescriptor)this).GetProperties(null);

        AttributeCollection ICustomTypeDescriptor.GetAttributes() => TypeDescriptor.GetAttributes(this, true);
        string ICustomTypeDescriptor.GetClassName() => TypeDescriptor.GetClassName(this, true);
        string ICustomTypeDescriptor.GetComponentName() => TypeDescriptor.GetComponentName(this, true);
        TypeConverter ICustomTypeDescriptor.GetConverter() => TypeDescriptor.GetConverter(this, true);
        EventDescriptor ICustomTypeDescriptor.GetDefaultEvent() => TypeDescriptor.GetDefaultEvent(this, true);
        PropertyDescriptor ICustomTypeDescriptor.GetDefaultProperty() => TypeDescriptor.GetDefaultProperty(this, true);
        object ICustomTypeDescriptor.GetEditor(Type editorBaseType) => TypeDescriptor.GetEditor(this, editorBaseType, true);
        EventDescriptorCollection ICustomTypeDescriptor.GetEvents(Attribute[] attributes) => TypeDescriptor.GetEvents(this, attributes, true);
        EventDescriptorCollection ICustomTypeDescriptor.GetEvents() => TypeDescriptor.GetEvents(this, true);
        object ICustomTypeDescriptor.GetPropertyOwner(PropertyDescriptor pd) => this;
    }

    public class AppSettings
    {
        const int CurrentVersion = 3;

        [Browsable(false)]
        public int Version { get; set; } = 0;

        // Eski ayar dosyalarında olmayan yeni üyeler için varsayılanlar
        [OnDeserializing]
        void OnDeserializing(StreamingContext context)
        {
            VolumeStep = 2;
        }

        [Category(Cat.Kaynaklar), DisplayName("Ses kaynağı (cihaz)"), TypeConverter(typeof(AudioDeviceConverter))]
        public string AudioDevice { get; set; } = "Varsayılan";

        [Category(Cat.Kaynaklar), DisplayName("Fare tekerleği ses kademesi (her tık, 1-100)"),
         Description("Bant üzerinde fare tekerleğini yukarı kaydırınca Windows sesi bu kadar artar, aşağı kaydırınca bu kadar azalır (yüzde puanı).")]
        public int VolumeStep { get; set; } = 2;

        [Category(Cat.Kaynaklar), DisplayName("Ağ bağdaştırıcısı"), TypeConverter(typeof(AdapterConverter))]
        public string Adapter { get; set; } = "Otomatik";

        [Category(Cat.Kaynaklar), DisplayName("Ölçüm aralığı (ms)")]
        public int RefreshMs { get; set; } = 1000;

        [Category(Cat.Duzen), DisplayName("Göstergeler arası boşluk (piksel)")]
        public double Spacing { get; set; } = 14;

        [Category(Cat.Duzen), DisplayName("Referans yükseklik (piksel) - dikey konumlar bunun ortasına göre")]
        public double RefHeight { get; set; } = 40;

        [Category(Cat.Duzen), DisplayName("Bandın görev çubuğundaki konumu (yalnızca Windows 11)"), TypeConverter(typeof(BandSideConverter))]
        public BandSide BandPosition { get; set; } = BandSide.Sag;

        [Category(Cat.Duzen), DisplayName("Bant genişliği (piksel, yalnızca Windows 11; 0 = otomatik, sayı = gerçek piksel)")]
        public double BandWidth { get; set; } = 0;

        [Category(Cat.Duzen), DisplayName("Bant yüksekliği (piksel, yalnızca Windows 11; 0 = otomatik, sayı = gerçek piksel)")]
        public double BandHeight { get; set; } = 0;

        [Category(Cat.Gorunum), DisplayName("Arka planı şeffaf yap (gerçek şeffaflık; ClearType kapanır, yazı gri tonlamalı yumuşatılır)")]
        public bool TransparentBackground { get; set; } = false;

        [Browsable(false)]
        public bool BandHidden { get; set; } = false;

        [Category(Cat.Gorunum), DisplayName("ClearType yazı")]
        public bool ClearType { get; set; } = false;

        [Browsable(false)] public string BackgroundColorHex { get; set; } = "#101010";
        [Category(Cat.Gorunum), DisplayName("Arka plan rengi"), IgnoreDataMember, Editor(typeof(FullColorEditor), typeof(UITypeEditor))]
        public Color BackgroundColor
        {
            get { return ColorUtil.Parse(BackgroundColorHex, Color.FromArgb(16, 16, 16)); }
            set { BackgroundColorHex = ColorUtil.ToHex(value); }
        }

        [Browsable(false)]
        public SlotSettings[] Slots { get; set; } = Defaults();

        static SlotSettings[] Defaults() => new[]
        {
            new SlotSettings { Kind = MeterKind.Ses,     BarColorHex = "#22C55E", Decimals = 0, SortOrder = 1 },
            new SlotSettings { Kind = MeterKind.Indirme, BarColorHex = "#2196F3", SortOrder = 2 },
            new SlotSettings { Kind = MeterKind.Yukleme, BarColorHex = "#C026D3", SortOrder = 3 },
        };

        /// <summary>Seçili (etkin) göstergelerin tek ortak alanda kapladığı toplam genişlik.</summary>
        public double ContentWidth()
        {
            double w = 0;
            int n = 0;
            foreach (var s in Slots)
            {
                if (!s.Enabled) continue;
                w += s.CellWidth;
                n++;
            }
            if (n > 1) w += Spacing * (n - 1);
            return Math.Max(w, 40);
        }

        /// <summary>Etkin göstergeler soldan sağa çizim sırasıyla: sıra numarası küçük olan solda. Eşitse sekme sırası.</summary>
        public List<SlotSettings> OrderedSlots()
        {
            return Slots.Select((s, i) => new { s, i }).Where(x => x.s.Enabled)
                .OrderBy(x => x.s.SortOrder).ThenBy(x => x.i).Select(x => x.s).ToList();
        }

        // Explorer içindeki tek ortak ayar nesnesi
        public static AppSettings Current { get; } = Load();

        static string FilePath => Path.Combine(AppPaths.Dir, "settings.xml");

        static AppSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    using (var r = XmlReader.Create(FilePath))
                    {
                        var s = (AppSettings)new DataContractSerializer(typeof(AppSettings)).ReadObject(r);
                        if (s != null && s.Version == CurrentVersion && s.Slots != null && s.Slots.Length == 3)
                        {
                            // Eski ayar dosyalarında sıra numarası yok (0): eski görünümü korumak için Ses=1, İndirme=2, Yükleme=3
                            for (int i = 0; i < s.Slots.Length; i++)
                                if (s.Slots[i].SortOrder == 0) s.Slots[i].SortOrder = i + 1;
                            return s;
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Write("Ayar okunamadı: " + ex.Message); }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                Version = CurrentVersion;
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                using (var w = XmlWriter.Create(FilePath, new XmlWriterSettings { Indent = true }))
                    new DataContractSerializer(typeof(AppSettings)).WriteObject(w, this);
            }
            catch (Exception ex) { Log.Write("Ayar kaydedilemedi: " + ex.Message); }
        }
    }
}
