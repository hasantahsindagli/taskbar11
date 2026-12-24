using System;
using System.Collections.Generic;
using System.Linq;
using System.ComponentModel;

namespace TaskbarMeterBand
{
    internal static class UiText
    {
        static readonly Dictionary<string, string> En = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            {"Dil","Language"},{"Boş iz rengi","Track color"},{"Fare tekerleği ses kademesi (her tık, 1-100)","Mouse-wheel volume step (per notch, 1-100)"},{"Genel","General"},{"Ses","Audio"},{"İndirme","Download"},{"Yükleme","Upload"},
            {"Veri","Data"},{"Alan","Area"},{"Ağ","Network"},{"Yazı","Text"},{"Düzen","Layout"},{"Görünüm","Appearance"},{"Kaynaklar","Sources"},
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
            {"Ayarları dışa aktar","Export settings"},{"Ayarları içe aktar","Import settings"},{"Ayar dosyası (*.xml)|*.xml","Settings file (*.xml)|*.xml"},{"Resimler (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Tüm dosyalar (*.*)|*.*","Images (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|All files (*.*)|*.*"},{"Bar resmi seç","Select bar image"},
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
            {"Kaldır...","Uninstall..."},{"Çıkış","Exit"},{"Kaldır","Uninstall"},
            {"Sıra numarası (küçük sayı daha solda: 1 = en solda, 3 = en sağda)","Order (lower number appears farther left: 1 = leftmost, 3 = rightmost)"},
            
            {"1. renk yüzdesi (bu seviyeye kadar sabit)","Color 1 percentage (held constant up to this level)"},
            {"2. renk yüzdesi (bu seviyede tam 2. renk)","Color 2 percentage (reaches color 2 at this level)"},
            {"3. renk yüzdesi (bu seviyede tam 3. renk)","Color 3 percentage (reaches color 3 at this level)"},
            {"Bar resmi (PNG/JPG/BMP; boş = bar rengi)","Bar image (PNG/JPG/BMP; empty = bar color)"},
            
            {"Yerel ağ (SMB) dosya trafiğini hızdan düş","Exclude local network (SMB) file traffic from speed"},
            {"Referans yükseklik (piksel) - dikey konumlar bunun ortasına göre","Reference height (pixels) - vertical positions are relative to its center"},
            {"Bant genişliği (piksel, yalnızca Windows 11; 0 = otomatik, sayı = gerçek piksel)","Meter width (pixels, Windows 11 only; 0 = automatic, number = actual pixels)"},
            {"Bant yüksekliği (piksel, yalnızca Windows 11; 0 = otomatik, sayı = gerçek piksel)","Meter height (pixels, Windows 11 only; 0 = automatic, number = actual pixels)"},
            {"Ses kapalıyken yazının çerçevesi ve parlaması bu renkte çizilir (border/glow ayarı kapalı olsa bile).","When muted, the text border and glow use this color, even if border/glow is disabled."},
            {"Ses kapalıyken rakamların yerine gösterilen yazı. Boşsa ⊘.","Text shown instead of the numbers when muted. Empty uses ⊘."},
            {"Pozitif sağa, negatif sola kaydırır.","Positive values move right; negative values move left."},
            {"Varsayılan konum rakamların dikey ortasıdır. Pozitif aşağı, negatif yukarı kaydırır.","The default position is vertically centered on the digits. Positive values move down; negative values move up."},
            {"Seçilirse sessizdeyken karakter yerine bu resim gösterilir (aşağıdaki genişlik x yükseklikte). Çerçeve/parlama resme uygulanmaz.","When selected, this image replaces the mute character. Border/glow effects are not applied to the image."},
            {"Açıkken ayrı bir glow (parlama) katmanı, rengi ses seviyesine göre 1. renkten 2. renge, oradan 3. renge yumuşak geçer.","When enabled, a separate glow smoothly transitions from color 1 to color 2 and then color 3 according to the volume level."},
            {"Ses bu yüzdeye kadar yalnızca 1. renktir.","Color 1 is used up to this percentage."},
            {"Bu yüzdeden sonra renk 3. renkte sabit kalır.","After this percentage, color 3 remains constant."},
            {"Windows ses çıkışında (müzik, uyarı, tarayıcı vb.) ses varsa yazının arkasında, şiddetle birlikte parlayan bir glow görünür. Ses yokken görünmez. Yazı rengi değişmez.","When Windows audio output is active, a glow appears behind the text and changes with audio intensity. It disappears when there is no audio; text color is unchanged."},
            {"Yüksek değer, çok kısık sesleri de algılar.","Higher values detect quieter sounds."},
            {"En yüksek şiddetteki parlaklık.","Glow intensity at the highest audio level."},
            {"Düz bar: dolum yönü. Geçmiş grafikleri: yeni değerin girdiği taraf (sağdan sola = yeni değer sağda). Halka / yarım daire: soldan sağa = saat yönü.","Solid bar: fill direction. History graphs: side where new values enter (right to left = new values on the right). Ring / semicircle: left to right = clockwise."},
            {"Çift tık da atanmışsa tek tık, \"Tek tık bekleme süresi\" kadar gecikmeyle çalışır.","If a double-click action is also assigned, the single-click action is delayed by the configured single-click delay."},
            {"Varsayılan: Ses göstergesinde sessize al/aç, diğerlerinde bu programın ayarları.","Default: toggle mute on the audio meter; open this app's settings on other meters."},
            {"Varsayılan: bant menüsünü (ayarlar, gizle, çıkış...) açar.","Default: opens the meter menu (settings, hide, exit, etc.)."},
            {"Bant üzerinde fare tekerleğini yukarı kaydırınca Windows sesi bu kadar artar, aşağı kaydırınca bu kadar azalır (yüzde puanı).","How much Windows volume changes (percentage points) when scrolling the mouse wheel over the meter."},
            {"Seçilen resim bar alanına (uzunluk x yükseklik) ölçeklenir ve barın dolu kısmı bu resimden kırpılarak gösterilir. Büyük resimler küçültülür. Dosya okunamazsa bar rengi kullanılır.","The selected image is scaled to the bar area (length x height), then cropped to show only the filled portion. Large images are reduced. If the file cannot be read, the bar color is used."},
            {"Açıkken ağdaki paylaşım klasörlerine kopyalanan/taşınan dosyaların (SMB) trafiği indirme/yükleme hızına katılmaz. Kapalıyken ağ kartının tüm trafiği sayılır. Yalnızca SMB düşülür; FTP gibi diğer yerel ağ trafiği hâlâ sayılır.","When enabled, SMB file copies to/from network shares are excluded from download/upload speeds. Other network traffic, such as FTP, is still counted."},
            {"Açıkken sayılar ve barlar yeni değere sıçramadan akıcı biçimde yaklaşır.","When enabled, numbers and bars smoothly approach new values instead of jumping."},
            {"Bir göstergede hem tek tık hem çift tık eylemi varsa, çift tık olup olmadığını anlamak için tek tık bu kadar bekletilir. 150-1000.","If both single-click and double-click actions are assigned, the single click waits this long to determine whether a double-click follows. 150-1000."},
            {"ön ayarı silinsin mi?","delete this preset?"},{"zaten var. Üzerine yazılsın mı?","already exists. Overwrite it?"},
            {"Kaydedilemedi: ","Could not save: "},{"Okunamadı: ","Could not read: "},{"Dışa aktarılamadı: ","Could not export: "},
            {"Bu dosya geçerli bir ayar dosyası değil ya da başka bir sürümden.","This file is not a valid settings file or belongs to another version."},
            {"Görünüm ayarları varsayılana döndürülsün mü? (Ses cihazı, ağ bağdaştırıcısı ve ölçüm aralığı korunur.)","Restore appearance settings to defaults? (Audio device, network adapter and sampling interval will be preserved.)"},
            
            {"Taskbar Meter kaldırılsın mı?\n\n","Do you want to uninstall Taskbar Meter?\n\n"},
            {"Evet: bant kaldırılır, \"Windows ile başlat\" kapatılır ve Setting klasörü (ayarlar, günlükler) ile kanca kopyaları (%LOCALAPPDATA%\\TaskbarMeter) silinir. ","Yes: the meter is removed, Start with Windows is disabled, and the Setting folder (settings, logs) and the hook copies (%LOCALAPPDATA%\\TaskbarMeter) are deleted. "},
            {"Kanca DLL'inin Explorer'dan tamamen çıkması için Windows Gezgini birkaç saniyeliğine yeniden başlatılır.\n\n","Windows Explorer will restart briefly so the hook DLL can be fully unloaded.\n\n"},
            {"Hayır: bant kaldırılır ve başlatma kaydı silinir, ayarlar korunur.\n\n","No: the meter is removed and the startup entry is deleted, but settings are kept.\n\n"},
            {"Exe dosyasının kendisini siz silersiniz.","You must delete the EXE file yourself."}
        };

        public static PropertyDescriptor Localize(PropertyDescriptor property, AppSettings settings)
        {
            string category = property.Category ?? "";
            int tabs = category.TakeWhile(c => c == '\t').Count();
            string categoryName = category.Substring(tabs);
            string translatedCategory = new string('\t', tabs) + T(categoryName, settings);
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
