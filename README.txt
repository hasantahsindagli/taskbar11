TaskbarMeter - gorev cubuguna gomulen ses / indirme / yukleme gostergesi (Windows 10 ve Windows 11)
Win10: ayri bir exe, Explorer'a DLL yuklenmez. Win11 (v11): exe + TaskbarMeterHook.dll (Explorer'a yuklenir, asagiya bakin).
Sistem tepsisinde simgesi vardir.
Arayuz Turkce ve English dillerini destekler; dil Ayarlar penceresinden degistirilebilir (varsayilan: Windows dili Turkce ise Turkce, degilse English).

KURULUM
  1. GitHub Releases sayfasindan (veya Actions > build > Artifacts bolumunden) TaskbarMeter-Windows-x64.zip paketini indirin
  2. ZIP dosyasini istediginiz klasore cikarin (TaskbarMeter.exe ve TaskbarMeterHook.dll ayni klasorde kalmali)
  3. TaskbarMeter.exe dosyasini calistirin (yonetici izni gerekmez)
  4. Tepsi simgesine sag tik -> "Windows ile baslat" isaretleyin (istege bagli)
  Not: Windows 10 icin EXE tek basina yeterlidir; Windows 11 XAML kancasi icin DLL de ayni klasorde bulunmalidir.

TEPSI MENUSU
  Bandi goster : bandi gorev cubugunda gosterir / gizler
  Ayarlar...   : ayar penceresi (cift tik da acar)
  Windows ile baslat
  Cikis        : bandi kaldirir, gorev dugmeleri alani eski haline doner

NOTLAR
  - Ayarlar eski surumle aynidir: <exe klasoru>\Setting\settings.xml
  - Log: <exe klasoru>\Setting\log.txt
  - "Arka plan rengini seffaf yap": arka plan rengi renk anahtari olur, rengi gorev cubugunuza uydurun
  - Windows 10 yatay gorev cubugu icindir. Baslat menusu acikken gomme gecici olarak basarisiz olabilir; kendiliginden tekrar denenir.

WINDOWS 11 (v6)
  - Ayni exe Win10'da eski yolla, Win11'de (yapi no 22000+) yeni yolla calisir; ayarlar ve tepsi menusu ayni.
  - Win11'de gosterge Shell_TrayWnd'ye gomulur (Deskband11Lib ile ayni yontem), konumu UI Automation ile
    olculen "uygulama dugmeleri sag ucu" ile "bildirim alani sol ucu" arasindaki bosluga, bildirim alaninin soluna konur.
  - Bosluk 20 px'ten azsa gosterge gizlenir, bosluk acilinca kendiliginden geri gelir.
  - Yalnizca ana monitordeki gorev cubugu desteklenir.
  - Sorun olursa Setting\log.txt icindeki "Win11 olcum" ve "Win11 yerlesim" satirlarini gonderin.

YENI AYARLAR (v7)
  - Gosterge sekmesi > Alan > "Sira numarasi": kucuk sayi daha solda (1 = en solda, 3 = en sagda). Bandin sagda/solda olmasindan bagimsizdir.
  - Genel > Duzen > "Bandin gorev cubugundaki konumu" (yalniz Win11): Sagda (varsayilan) veya Solda.
    Solda: simgeler ortaliysa sol uc ile Baslat arasi (Widgets varsa onun sagi); sola dayaliysa uygulama dugmelerinin hemen sagi.
  - Genel > Duzen > "Bant genisligi" (yalniz Win11): 0 = otomatik (gostergelerin genislik + bosluk toplami); sayi yazarsaniz gercek piksel olarak kullanilir (bos alana sigdigi kadar).
  - Genel > Duzen > "Bant yuksekligi" (yalniz Win11): 0 = otomatik (gorev cubugu yuksekligi, bulunan DPI'ya gore); sayi yazarsaniz gercek piksel olarak kullanilir.
  - Hiz gostergesi > Bar > "Bar dolum yonu": Sagdan sola (mevcut, bar sag uca yasli) veya Soldan saga.

YENI (v10)
  - Bant uzerinde fare tekerlegi: yukari = Windows sesi artar, asagi = azalir (sessizdeyken artirmak sesi acar).
  - Genel > Kaynaklar > "Fare tekerlegi ses kademesi": her tik kac puan degissin (varsayilan 2, 1-100).

WINDOWS 11 - XAML KANCASI (v11)
  - Dosyalar: TaskbarMeter.exe + TaskbarMeterHook.dll (AYNI klasorde). DLL yoksa eski gomme yolu (SetParent) kullanilir.
  - Bant, gorev cubugunun XAML agacinda SystemTrayFrame'in yanina AYRILMIS bir sutun olarak eklenir:
    gorev dugmeleri/widget/rozet bandin altina girmez, bant kaymaz, konumu yalniz Ayarlar'dan degisir.
  - exe cizimi yapar (ayni GDI+ kodu), kareleri paylasilan bellekle kancaya yollar; fare tekerlegi, cift tik ve
    sag tik olaylari kancadan exe'ye geri gelir.
  - Kanca DLL'i Explorer icinde calisir. Her sey "fail-closed": agac beklenenden farkliysa gorev cubuguna dokunmaz.
  - Cikis: bandi ve ayrilan alani temiz kaldirir. Explorer yeniden baslarsa exe DLL'i tekrar yukler.
  - Guncelleme: exe ve DLL'i degistirip exe'yi yeniden baslatin. Exe, DLL'i icerigine gore adlandirip %LOCALAPPDATA%\TaskbarMeter\hook\ altina kopyalar (Explorer bu kopyayi kilitler; uygulama klasoru kilitsiz kalir);
    yeni surum farkli adla yuklenir, eski kanca kendini sokup ceker. Explorer'i yeniden baslatmak gerekmez.
    (Eski surumden ilk gecis: bir kez Windows Gezgini'ni yeniden baslatin, yoksa iki bant gorunur.)
  - Kaldirma: tepsi menusu > Kaldir... (bandi soker, baslatma kaydini siler, istenirse Setting klasorunu de siler).
  - Kanca gunlugu: %LOCALAPPDATA%\TaskbarMeter\hook-log.txt  (ilk takilista gorev cubugu agacinin dokumu "AGAC" satirlari da yazilir)
  - Sorun olursa Setting\log.txt ve %LOCALAPPDATA%\TaskbarMeter\hook-log.txt dosyalarini gonderin.
  - Yalnizca x64 ve ana monitordeki gorev cubugu.


YENI (v12)
  - Yumusak gecis animasyonu (Genel > Duzen > "Yumusak gecis animasyonu").
  - Gosterge basina "Cift tik eylemi" (Veri bolumu): varsayilan / ayarlar / sessize al / hicbir sey.
  - Ayar penceresi: ustte buyuk canli onizleme; sekmeler Genel / Ses / Indirme / Yukleme;
    "On ayarlar" (Setting\Presets), "Disa aktar", "Ice aktar", "Varsayilana don".
    On ayar/ice aktarma gorunumu degistirir; ses cihazi, ag baglastiricisi, olcum araligi, SMB ve ses kademesi korunur.
  - Ayarlar degistirildikce kisa gecikmeyle kaydedilir; okunamayan/eski surum ayar dosyasi silinmez,
    Setting\settings.eski-<tarih>.xml olarak yedeklenir. Son kayit oncesi surum settings.xml.bak'ta tutulur.
  - Ag: baglastiricilar tek tek izlenir (VPN baglanip kopunca hiz sicramaz), uykudan donuste ilk olcum atlanir,
    Otomatik modda VPN + fiziksel kart birlikteyse yalniz VPN sayilir (cift sayim olmaz).
  - Ses: secili cihaz yoksa varsayilanin sesi gosterilmez ("--"); sessizdeyken "M" gosterilir.

YENI (v13)
  - Fare eylemleri: Ses / Indirme / Yukleme sekmelerinde "Fare eylemleri" bolumu. Her gosterge icin ayri atanir:
    sol tek tik, sol cift tik, orta tus, sag tus, yan tus 1 (X1), yan tus 2 (X2). Fare tekerlegi yalniz ses seviyesi icindir.
    Eylemler: oynat/duraklat, oynat, duraklat, sonraki/onceki parca, sessize al/ac, mute acik, mute kapali,
    Windows ses penceresi (Kayittan yurutme), sonraki/onceki ag baglastiricisi, Ag ve Paylasim Merkezi,
    tikla / cift tikla / orta tik / sag tik gonder, bu programin ayarlari, sonraki/onceki ses cihazi, bandi gizle, bant menusu.
  - Windows'ta "oynat" ve "duraklat" icin ayri medya tusu yok; ikisi de oynat/duraklat tusunu gonderir.
  - Sol tek tik ile cift tik birlikte atanirsa tek tik "Tek tik bekleme suresi" (Genel > Duzen) kadar gecikir.
  - X1/X2 disindaki fazladan fare tuslari Windows'a ayri tus olarak gelmez; fare surucusunden X1/X2'ye atayin.
  - Ag/ses cihazi degisince bantta 2 saniye adi gorunur.
  - Sessizdeyken yazi "⊘" olur, cerceve ve parlama kirmiziya doner (renk: Ses > Sessiz durumu).
  - DLL degisti (orta/X1/X2 olaylari): yeni DLL otomatik yuklenir, yeni exe + DLL'yi birlikte koyun.

YENI (v15)
  - Sessiz sembolu: karakter, font, boyut (%), X/Y konumu ve istege bagli PNG/JPG/BMP resim (genislik x yukseklik) Ses > "Sessiz durumu" altinda.
    Varsayilan konum rakamlarin dikey ortasidir; X/Y ile ince ayar yapilir.
  - Bant menusu artik tiklanan monitorun icinde acilir (alttaki monitore tasmaz).
  - Ayar penceresi son boyut/konumunu hatirlar; onizleme bandi ortalar.

YENI (v16)
  - Cikis yapip hemen yeniden acinca yeni kopya artik eski kopyanin kapanmasini (en cok 8 sn) bekler; eskiden sessizce hic acilmayabiliyordu.
    Cikis adimlari Setting\log.txt'ye "Cikis basladi / tamamlandi" olarak yazilir.
  - Kanca DLL kopyalari exe klasoru yerine %LOCALAPPDATA%\TaskbarMeter\hook altina yazilir. Windows Gezgini yuklu DLL'i kilitler;
    bu yuzden uygulama klasoru (exe, Setting) artik silinebilir/degistirilebilir. Kopyalar yalnizca Gezgini yeniden baslatinca
    (veya "Kaldir..." ile) silinebilir. Eski surumlerin Setting\hook kopyalari acilista temizlenir.
