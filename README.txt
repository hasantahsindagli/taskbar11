TaskbarMeter - gorev cubuguna gomulen ses / indirme / yukleme gostergesi (Windows 10 ve Windows 11)
Ayri bir exe: Explorer'a DLL yuklenmez. Sistem tepsisinde simgesi vardir.

ESKI DLL SURUMUNU KALDIRMA (bir kez)
  1. Gorev cubugunda sag tik -> Arac cubuklari -> Taskbar Meter isaretini kaldirin
  2. Eski surumun uninstall.bat dosyasini yonetici olarak calistirin

KURULUM
  1. GitHub Actions ciktisindan TaskbarMeter.exe dosyasini indirin
  2. Istediginiz klasore koyup calistirin (yonetici izni gerekmez)
  3. Tepsi simgesine sag tik -> "Windows ile baslat" isaretleyin (isterseniz)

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

DEGISIKLIK (v8)
  - Win11'de ortali simgelerle cok uygulama acilinca bant artik daralmaz, saga kaymaz ve gizlenmez (genislik sabit).
  - Tercih edilen tarafta (Sagda/Solda) yer kalmazsa bant, simgeler ortaliysa otomatik olarak diger tarafa gecer;
    bosluk acilinca (40 px payla) geri doner. Iki tarafta da yer yoksa bant gorunur kalir, bu durumda
    uygulama dugmelerinin ustune binebilir (log'da "cakisma=True").
  - Genel > Duzen > "Yer kalmayinca bandi diger tarafa tasima": isaretlenirse otomatik gecis kapanir.
