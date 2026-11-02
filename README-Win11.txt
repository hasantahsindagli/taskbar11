TASKBARMETER - WINDOWS 11 HOST (EXPERIMENTAL)
=============================================

Bu klasör, gönderdiğiniz TaskbarMeter kaynak kodunun Windows 11 için hazırlanan
ayrı bir test sürümüdür. Orijinal Windows 10 projesinin dosyaları değiştirilmez.

NE YAPILDI?
-----------
- Deskband11Lib.Wpf 1.4.2 ile Windows 11'in orijinal görev çubuğuna yerleşen WPF host eklendi.
- Mevcut ses/ağ ölçüm kodu, ayarlar modeli ve GDI+ çizim algoritması korundu.
- WPF'nin transparan görev çubuğu penceresinde WindowsFormsHost kullanmamak için
  GDI+ çizimi bir Pbgra32 bitmap'e alınıp WPF WriteableBitmap üzerinden gösteriliyor.
- Böylece eski MeterControl bir WinForms child HWND olarak görev çubuğuna gömülmüyor;
  yalnızca çizim motoru ve ölçüm iş parçacığı kullanılıyor.
- Tray menüsü, gizle/göster, ayarlar ve çift tıklama davranışları taşındı.
- Explorer / DPI / monitör değişimi bildirimlerinde host yeniden kurulmaya çalışılıyor.

GEREKSİNİMLER
-------------
- Windows 11 build 26100 veya üzeri.
- .NET 10 SDK.
- Visual Studio 2026 veya .NET 10 Windows Desktop build araçları.
- İnternet bağlantısı (ilk NuGet restore için).

DERLEME
-------
PowerShell'i bu klasörde açın:

  dotnet restore .\TaskbarMeter.Win11.csproj
  dotnet build .\TaskbarMeter.Win11.csproj -c Release

Çıktı:
  .\bin\Release\net10.0-windows10.0.26100.0\TaskbarMeter.Win11.exe

Not: İlk deneme için framework-dependent çalıştırın. Gerekirse .NET 10 Desktop Runtime
kurulmalıdır. Yaygınlaştırma / tek dosya publish ayarları henüz yapılmadı.

ÖNEMLİ SINIRLAR
---------------
- Bu kaynak paketi Linux çalışma ortamında üretildi; Windows üzerinde derlenip çalıştırılamadı.
- Dolayısıyla görev çubuğuna yerleşme, alfa/şeffaf arka plan, çift tıklama, ses mute,
  Explorer yeniden başlatma, DPI ve çoklu monitör davranışları gerçek Windows 11'de test edilmelidir.
- Deskband11Lib resmi Windows DeskBand COM API'si değildir. Taskbar HWND'ına child window
  olarak yerleşir ve UI Automation ile boş alanı ölçer; Windows güncellemeleri uyumluluğu
  etkileyebilir.
- İlk sürümde uygulama ana monitörün görev çubuğunu hedefler (PreferredMonitorIdentity=0).
- Ayarlar dosyası eski sürümle aynı Setting\settings.xml yolunu kullanır.
- Windows 10 sürümünün orijinal projesi ayrı kalır.

TEKNİK NOT
----------
Deskband11Lib.Wpf 1.4.2, .NET 10 / Windows 10.0.26100 hedefliyor.
WPF host penceresi kütüphanenin örneğindeki gibi WindowStyle=None,
AllowsTransparency=True ve Background=Transparent olarak tanımlandı.
Bu nedenle WindowsFormsHost köprüsü yerine GDI+ -> Pbgra32 -> WriteableBitmap
çizim aktarımı kullanıldı. Mevcut çizim fonksiyonları MeterControl.RenderFrame()
üzerinden çağrılıyor.

Kaynak:
https://github.com/airtaxi/Deskband11Lib
https://www.nuget.org/packages/Deskband11Lib.Wpf/1.4.2
