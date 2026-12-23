using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace TaskbarMeterBand
{
    internal static class UiText
    {
        static readonly Dictionary<string, string> En = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            {"Genel","General"},{"Ses","Audio"},{"İndirme","Download"},{"Yükleme","Upload"},
            {"Veri","Data"},{"Alan","Layout"},{"Yazı","Text"},{"Düzen","Arrangement"},{"Görünüm","Appearance"},{"Kaynaklar","Sources"},
            {"İnternet hızı","Internet speed"},{"Fare eylemleri","Mouse actions"},{"Sessiz durumu","Muted state"},{"Ses algılama","Audio activity"},
            {"Göster","Show"},{"Gösterilecek veri","Displayed metric"},{"Genişlik (piksel)","Width (pixels)"},
            {"Font","Font"},{"Yazı boyutu","Text size"},{"Kalın","Bold"},{"Yazı rengi","Text color"},
            {"Border ekle","Show border"},{"Parlama (glow) efekti","Glow effect"},{"Border kalınlığı","Border thickness"},
            {"Barı göster","Show bar"},{"Bar rengi","Bar color"},{"Rainbow'u etkinleştir","Enable rainbow"},
            {"Ses algılamayı etkinleştir","Enable audio activity detection"},{"Ses glow rengi","Audio glow color"},
            {"Duyarlılık (0-100)","Sensitivity (0-100)"},{"Ses glow boyutu","Audio glow radius"},{"Ses glow gücü (0-100)","Audio glow strength"},
            {"Bar stili (yalnızca internet hızı göstergeleri)","Bar style (network meters only)"},
            {"Grafik yüksekliği (geçmiş grafikleri, halka çapı, yarım daire yarıçapı)","Graph height (history graphs, ring diameter, semicircle radius)"},
            {"Geçmiş süresi (saniye; geçmiş grafikleri)","History duration (seconds; history graphs)"},
            {"İbre göster (yarım daire)","Show needle (semicircle)"},{"Boş iz saydam (barın boş kısmı çizilmez)","Transparent track (do not draw the empty part)"},
            {"Hız birimi","Speed unit"},{"Birimi göster","Show unit"},{"Ondalık basamak sayısı (0-3)","Decimal places (0-3)"},
            {"Limit (bar bu değerde tam dolar)","Limit (bar reaches 100% at this value)"},{"Limitin üstünü yazıda da gösterme","Do not display values above the limit"},
            {"Sol tuş (tek tık)","Left button (single click)"},{"Sol tuş (çift tık)","Left button (double click)"},
            {"Orta tuş (tekerlek basma)","Middle button (wheel click)"},{"Sağ tuş","Right button"},
            {"Yan tuş 1 (X1, genellikle geri)","Side button 1 (X1, usually Back)"},{"Yan tuş 2 (X2, genellikle ileri)","Side button 2 (X2, usually Forward)"},
            {"Ses kaynağı (cihaz)","Audio source (device)"},{"Ağ bağdaştırıcısı","Network adapter"},
            {"Ölçüm aralığı (ms)","Sampling interval (ms)"},{"Yumuşak geçiş animasyonu","Smooth transition animation"},
            {"Tek tık bekleme süresi (ms)","Single-click delay (ms)"},{"Göstergeler arası boşluk (piksel)","Spacing between meters (pixels)"},
            {"Bandın görev çubuğundaki konumu (yalnızca Windows 11)","Taskbar position (Windows 11 only)"},
            {"Arka plan rengi","Background color"},{"Arka planı şeffaf yap (gerçek şeffaflık; ClearType kapanır, yazı gri tonlamalı yumuşatılır)","Transparent background (ClearType is disabled and text uses grayscale antialiasing)"},
            {"ClearType yazı","ClearType text"},{"Rainbow glow boyutu","Rainbow glow radius"},{"Rainbow glow gücü (0-100)","Rainbow glow strength"},
            {"1. renk (ses düşük)","Color 1 (low volume)"},{"2. renk (ses orta)","Color 2 (medium volume)"},{"3. renk (ses yüksek)","Color 3 (high volume)"},
            {"Rainbow glow gücü (0-100)","Rainbow glow strength"},{"Rainbow glow boyutu","Rainbow glow radius"},
            {"Border / parlama rengi","Border / glow color"},{"Parlama yarıçapı (piksel)","Glow radius (pixels)"},{"Parlama gücü (0-100)","Glow strength (0-100)"},
            {"Yazı X konumu (gösterge içi)","Text X position (inside meter)"},{"Yazı hizası (gösterge genişliğine göre)","Text alignment (relative to meter width)"},
            {"Yazı Y konumu (ortaya göre, - yukarı)","Text Y position (relative to center; negative = up)"},
            {"Bar dolum / akış yönü (yalnızca internet hızı göstergeleri)","Bar fill / flow direction (network meters only)"},
            {"Bar uzunluğu","Bar length"},{"Bar genişliği (kalınlık)","Bar width (thickness)"},{"Bar köşe yuvarlaklığı (0 = köşeli, 100 = tam yuvarlak)","Bar corner radius (0 = square, 100 = fully rounded)"},
            {"Bar X konumu (gösterge içi)","Bar X position (inside meter)"},{"Bar Y konumu (ortaya göre, - yukarı)","Bar Y position (relative to center; negative = up)"},
            {"Sessizdeyken çerçeve / parlama rengi","Muted border / glow color"},{"Sessiz sembolü (karakter)","Mute symbol (character)"},
            {"Sembol fontu","Symbol font"},{"Sembol boyutu (yazı boyutunun yüzdesi)","Symbol size (% of text size)"},
            {"Sembol / resim X konumu","Symbol / image X position"},{"Sembol / resim Y konumu","Symbol / image Y position"},
            {"Sessiz resmi (PNG/JPG/BMP; boş = karakter)","Mute image (PNG/JPG/BMP; empty = character)"},
            {"Resim genişliği (piksel)","Image width (pixels)"},{"Resim yüksekliği (piksel)","Image height (pixels)"},
            {"Önizleme için bant görünür olmalı","The meter must be visible to show a preview"},
            {"Ön ayarlar ▾","Presets ▾"},{"Dışa aktar...","Export..."},{"İçe aktar...","Import..."},{"Varsayılana dön","Restore defaults"},
            {"(kayıtlı ön ayar yok)","(no saved presets)"},{"Sil","Delete"},{"Geçerli görünümü ön ayar olarak kaydet...","Save current appearance as preset..."},
            {"Ön ayar adı:","Preset name:"},{"Ön ayar kaydet","Save preset"},{"Tamam","OK"},{"İptal","Cancel"},
            {"Ayarları dışa aktar","Export settings"},{"Ayarları içe aktar","Import settings"},{"Ayar dosyası (*.xml)|*.xml","Settings file (*.xml)|*.xml"},
            {"Taskbar Meter – Ayarlar","Taskbar Meter – Settings"},{"Ayarlar","Settings"},{"Ön ayar sil","Delete preset"},
            {"Varsayılan (tuşa göre)","Default (depends on button)"},{"Hiçbir şey yapma","Do nothing"},{"Oynat / duraklat","Play / pause"},
            {"Oynat","Play"},{"Duraklat","Pause"},{"Sonraki parça","Next track"},{"Önceki parça","Previous track"},
            {"Sessize al / aç (değiştir)","Toggle mute"},{"Sessize al (mute açık)","Mute on"},{"Sesi aç (mute kapalı)","Mute off"},
            {"Windows ses penceresi (Kayıttan yürütme)","Windows Sound panel (Playback)"},{"Sonraki ağ bağdaştırıcısı","Next network adapter"},
            {"Önceki ağ bağdaştırıcısı","Previous network adapter"},{"Windows Ağ ve Paylaşım Merkezi","Windows Network and Sharing Center"},
            {"Tıkla (sol tık gönder)","Click (send left click)"},{"Çift tıkla","Double-click"},{"Orta tık gönder","Send middle click"},
            {"Sağ tık gönder","Send right click"},{"Bu programın ayarları","Open this app's settings"},{"Sonraki ses cihazı","Next audio device"},
            {"Önceki ses cihazı","Previous audio device"},{"Bandı gizle","Hide meter"},{"Bant menüsünü aç","Open meter menu"},
            {"Sağda (bildirim alanının solunda)","Right (left of notification area)"},{"Solda","Left"},
            {"Sağdan sola (mevcut)","Right to left (current)"},{"Soldan sağa","Left to right"},
            {"Düz bar (mevcut)","Solid bar (current)"},{"Çizgi geçmişi","Line history"},{"Alan geçmişi","Area history"},
            {"Sütun geçmişi","Column history"},{"Halka","Ring"},{"Yarım daire","Semicircle"},
            {"Sola","Left"},{"Ortala","Center"},{"Sağa","Right"},{"Varsayılan","Default"},{"Otomatik","Automatic"},
            {"Bandı göster","Show meter"},{"Ayarlar...","Settings..."},{"Windows ile başlat","Start with Windows"},
            {"Kaldır...","Uninstall..."},{"Çıkış","Exit"},{"Kaldır","Uninstall"}
        };

        public static PropertyDescriptor Localize(PropertyDescriptor property, AppSettings settings)
        {
            string category = property.Category ?? "";
            int tabs = category.TakeWhile(c => c == '\\t').Count();
            string categoryName = category.Substring(tabs);
            string translatedCategory = new string('\\t', tabs) + T(categoryName, settings);
            return TypeDescriptor.CreateProperty(property.ComponentType, property,
                new DisplayNameAttribute(T(property.DisplayName, settings)),
                new CategoryAttribute(translatedCategory),
                new DescriptionAttribute(T(property.Description, settings)));
        }

        public static bool IsEnglish(AppSettings settings) => settings != null && settings.UiLanguage == "en";
        public static string T(string value, AppSettings settings)
        {
            if (string.IsNullOrEmpty(value) || !IsEnglish(settings)) return value;
            string translated;
            return En.TryGetValue(value, out translated) ? translated : value;
        }
    }
}
