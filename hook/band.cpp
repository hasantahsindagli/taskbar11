// Bant: SystemTray.SystemTrayFrame'in yanina ayrilmis bir Grid kolonu + icinde Image (WriteableBitmap).
// Kareler exe'den paylasilan bellekle gelir; fare olaylari ayni bellekten exe'ye gider.

#include "common.h"
#include <algorithm>
#include <memory>
#include <functional>
#include <cstring>

namespace {

struct Mod {
    InstanceHandle anchor{};
    wux::FrameworkElement tray{nullptr};
    wuxc::Grid parent{nullptr};
    wuxc::Image image{nullptr};
    wuxmi::WriteableBitmap bitmap{nullptr};
    wux::DispatcherTimer timer{nullptr};
    wuxc::StackPanel panel{nullptr};   // bant tepsi paneline eklendiyse
    bool inPanel = false;
    winrt::event_token tWheel{}, tDouble{}, tRight{}, tTap{}, tPressed{};
    uint32_t column = 0;
    bool insertedColumn = false;
    long side = 0;
    uint32_t bw = 0, bh = 0;
    long lastSeq = -1;
    long lastBeat = 0;
    ULONGLONG lastBeatTick = 0;
    bool shown = false;
    bool sourceSet = false;      // Image.Source atandi mi (bitmap yeniden olusunca false)
    double appliedW = 0, appliedH = 0;
};

Mod g_mod;
bool g_has = false;
wux::FrameworkElement g_tray{nullptr};
InstanceHandle g_trayHandle = 0;
wuc::CoreDispatcher g_dispatcher{nullptr};
std::atomic_bool g_active{true};

HANDLE g_map = nullptr;
tbm::Header* g_hdr = nullptr;
uint8_t* g_pixels = nullptr;
bool g_dumped = false;
bool g_tickErrLogged = false;

constexpr wchar_t kImageName[] = L"TaskbarMeterBandImage";

// ---------------------------------------------------------------- paylasilan bellek
bool OpenShared() {
    if (g_hdr && g_hdr->magic == tbm::kMagic && g_hdr->protocol == tbm::kProtocol) return true;
    if (!g_map) {
        g_map = OpenFileMappingW(FILE_MAP_ALL_ACCESS, FALSE, tbm::kMapName);
        if (!g_map) return false;
    }
    if (!g_hdr) {
        void* p = MapViewOfFile(g_map, FILE_MAP_ALL_ACCESS, 0, 0, tbm::kMapSize);
        if (!p) { CloseHandle(g_map); g_map = nullptr; return false; }
        g_hdr = reinterpret_cast<tbm::Header*>(p);
        g_pixels = reinterpret_cast<uint8_t*>(p) + tbm::kHeaderSize;
    }
    return g_hdr->magic == tbm::kMagic && g_hdr->protocol == tbm::kProtocol;
}

// DLL dosya adi: TaskbarMeterHook.<8 hane hex>.dll -> kimlik. Hex yoksa 0.
uint32_t MyId() {
    static bool done = false;
    static uint32_t id = 0;
    if (!done) {
        done = true;
        wchar_t buf[MAX_PATH]{};
        if (GetModuleFileNameW(g_hookModule, buf, MAX_PATH)) {
            const wchar_t* name = wcsrchr(buf, L'\\');
            name = name ? name + 1 : buf;
            const wchar_t* dot = wcschr(name, L'.');
            if (dot) {
                wchar_t* end = nullptr;
                unsigned long v = wcstoul(dot + 1, &end, 16);
                if (end && end - (dot + 1) == 8 && *end == L'.') id = (uint32_t)v;
            }
        }
    }
    return id;
}

// Exe hangi kancayi etkin sayiyorsa o: baska surumler bant eklemez, takili bandi sokup cekilir.
bool IsMine() { return g_hdr && g_hdr->activeId == MyId(); }

void SetState(long s, long err = 0) {
    if (g_hdr && IsMine()) { g_hdr->hookError = err; g_hdr->hookState = s; }
}

// Son basılan fare tuşu (PointerUpdateKind: 1 sol, 3 sağ, 5 orta, 7 X1, 9 X2)
static int g_lastPress = 0;

void PushEvent(int32_t type, double xDip, double yDip, int32_t delta) {
    if (!g_hdr || g_mod.appliedW <= 0 || g_mod.appliedH <= 0) return;
    double sx = g_mod.bw / g_mod.appliedW, sy = g_mod.bh / g_mod.appliedH;
    long w = g_hdr->evWrite;
    tbm::Event& e = g_hdr->events[(uint32_t)w % tbm::kEventSlots];
    e.type = type; e.x = (int32_t)(xDip * sx); e.y = (int32_t)(yDip * sy); e.delta = delta;
    MemoryBarrier();
    InterlockedIncrement(&g_hdr->evWrite);
}

uint8_t* BufferPtr(wuxmi::WriteableBitmap const& bmp) {
    auto access = bmp.PixelBuffer().as<::Windows::Storage::Streams::IBufferByteAccess>();
    uint8_t* p = nullptr;
    winrt::check_hresult(access->Buffer(&p));
    return p;
}

// ---------------------------------------------------------------- agac dokumu (tani)
void DumpNode(wux::DependencyObject const& o, int depth, int maxDepth, int& budget) {
    if (budget <= 0) return;
    --budget;
    std::wstring indent((size_t)depth * 2, L' ');
    auto fe = o.try_as<wux::FrameworkElement>();
    std::wstring name = fe ? std::wstring(fe.Name().c_str()) : L"";
    int col = fe ? wuxc::Grid::GetColumn(fe) : 0;
    HookLog(L"AGAC %s%s '%s' %.0fx%.0f kolon=%d", indent.c_str(), winrt::get_class_name(o).c_str(),
            name.c_str(), fe ? fe.ActualWidth() : 0.0, fe ? fe.ActualHeight() : 0.0, col);
    if (auto g = o.try_as<wuxc::Grid>()) {
        uint32_t i = 0;
        for (auto const& cd : g.ColumnDefinitions()) {
            auto len = cd.Width();
            HookLog(L"AGAC %s  #kolon%u tip=%d deger=%.1f gercek=%.1f", indent.c_str(), i++, (int)len.GridUnitType,
                    len.Value, cd.ActualWidth());
        }
    }
    if (depth < maxDepth) {
        int n = wuxm::VisualTreeHelper::GetChildrenCount(o);
        for (int i = 0; i < n && budget > 0; ++i) DumpNode(wuxm::VisualTreeHelper::GetChild(o, i), depth + 1, maxDepth, budget);
    }
}

void DumpTreeOnce(wux::FrameworkElement const& tray) {
    if (g_dumped) return;
    g_dumped = true;
    try {
        wux::DependencyObject top = tray;
        for (int i = 0; i < 3; ++i) {
            auto p = wuxm::VisualTreeHelper::GetParent(top);
            if (!p) break;
            top = p;
        }
        int budget = 300;
        HookLog(L"AGAC dokumu basliyor (kok: %s)", winrt::get_class_name(top).c_str());
        DumpNode(top, 0, 7, budget);
    } catch (...) { HookLog(L"AGAC dokumu hata"); }
}

// ---------------------------------------------------------------- ekle / kaldir
void RemoveBand() {
    if (!g_has) return;
    Mod m = g_mod;
    g_has = false;
    g_mod = Mod{};
    try {
        if (m.timer) m.timer.Stop();
        if (m.image) {
            m.image.PointerWheelChanged(m.tWheel);
            m.image.DoubleTapped(m.tDouble);
            m.image.RightTapped(m.tRight);
            m.image.Tapped(m.tTap);
            m.image.PointerPressed(m.tPressed);
        }
        if (m.inPanel && m.panel && m.image) {
            auto pc = m.panel.Children();
            uint32_t pi = 0;
            if (pc.IndexOf(m.image, pi)) pc.RemoveAt(pi);
        } else if (m.parent && m.image) {
            auto children = m.parent.Children();
            uint32_t idx = 0;
            if (children.IndexOf(m.image, idx)) children.RemoveAt(idx);
        }
        if (m.parent && m.insertedColumn) {
            for (auto const& child : m.parent.Children()) {
                auto fe = child.try_as<wux::FrameworkElement>();
                if (!fe) continue;
                int c = wuxc::Grid::GetColumn(fe);
                if (c > (int)m.column) wuxc::Grid::SetColumn(fe, c - 1);
            }
            auto cols = m.parent.ColumnDefinitions();
            if (m.column < cols.Size()) cols.RemoveAt(m.column);
        }
        HookLog(L"Bant kaldirildi");
    } catch (winrt::hresult_error const& ex) {
        HookLog(L"Kaldirma hata: 0x%08X %s", (unsigned)ex.code().value, ex.message().c_str());
    } catch (...) { HookLog(L"Kaldirma bilinmeyen hata"); }
    SetState(1);
}

void Tick();

bool InsertBand(InstanceHandle handle, wux::FrameworkElement const& tray) {
    if (g_has) { if (g_mod.anchor == handle) return true; RemoveBand(); }
    if (!g_active) return false;
    if (!OpenShared()) { HookLog(L"Paylasilan bellek yok (exe calismiyor?) - bant eklenmedi"); return false; }
    if (!IsMine()) { HookLog(L"Bu kanca etkin surum degil (kimlik %08X, etkin %08X) - bant eklenmedi", MyId(), (unsigned)g_hdr->activeId); return false; }

    auto parent = tray.Parent().try_as<wuxc::Grid>();
    if (!parent) { HookLog(L"SystemTrayFrame'in ebeveyni Grid degil - bant eklenmedi"); SetState(3, 1); return false; }

    DumpTreeOnce(tray);

    auto children = parent.Children();
    uint32_t trayIdx = 0;
    if (!children.IndexOf(tray.as<wux::UIElement>(), trayIdx)) {
        HookLog(L"SystemTrayFrame ebeveyninde bulunamadi"); SetState(3, 2); return false;
    }
    // Onceki (artik gecersiz) bir bant kalmissa sil
    for (uint32_t i = 0; i < children.Size(); ++i) {
        auto fe = children.GetAt(i).try_as<wux::FrameworkElement>();
        if (fe && fe.Name() == kImageName) { children.RemoveAt(i); if (i < trayIdx) --trayIdx; break; }
    }

    long side = g_hdr->side == 1 ? 1 : 0;
    double dipW = std::clamp(g_hdr->dipWidth, 8.0, 1500.0);
    double dipH = std::clamp(g_hdr->dipHeight, 8.0, 200.0);

    // Gorev cubugu yerlesimi bu Grid'de kolon kullanmiyor; bandi tepsinin ic paneline (yatay StackPanel) koyarak
    // tepsinin olculen genisligine kat: gorev cubugu simge alanini ona gore daraltir.
    wuxc::StackPanel panel{nullptr};
    if (side == 0 && wuxm::VisualTreeHelper::GetChildrenCount(tray) > 0)
        panel = wuxm::VisualTreeHelper::GetChild(tray, 0).try_as<wuxc::StackPanel>();
    bool inPanel = panel && panel.Orientation() == wuxc::Orientation::Horizontal;
    HookLog(L"Tepsi paneli bulundu=%d yatay=%d", panel ? 1 : 0, inPanel ? 1 : 0);

    int trayColumn = std::max(0, wuxc::Grid::GetColumn(tray));
    auto cols = parent.ColumnDefinitions();
    uint32_t cc = cols.Size();
    uint32_t target = 0;
    bool insertedColumn = false;
    if (inPanel) {
        // kolon islemi yok
    } else if (cc > 0) {
        target = side == 1 ? 0u : std::min<uint32_t>((uint32_t)trayColumn, cc);
        wuxc::ColumnDefinition col;
        col.Width(wux::GridLengthHelper::Auto());
        cols.InsertAt(target, col);
        insertedColumn = true;
        for (auto const& child : children) {
            auto fe = child.try_as<wux::FrameworkElement>();
            if (!fe) continue;
            int c = wuxc::Grid::GetColumn(fe);
            if (c >= (int)target) wuxc::Grid::SetColumn(fe, c + 1);
        }
    } else {
        HookLog(L"UYARI: ebeveyn Grid'de kolon yok -> yer AYRILAMIYOR, bant yalnizca bindirilecek");
    }

    wuxc::Image img;
    img.Name(kImageName);
    img.Stretch(wuxm::Stretch::Fill);
    img.Width(dipW);
    img.Height(dipH);
    img.IsHitTestVisible(true);
    img.VerticalAlignment(wux::VerticalAlignment::Center);
    if (inPanel) {
        img.Margin(wux::ThicknessHelper::FromLengths(0, 0, 0, 0));
    } else if (insertedColumn) {
        img.HorizontalAlignment(wux::HorizontalAlignment::Center);
    } else if (side == 1) {
        img.HorizontalAlignment(wux::HorizontalAlignment::Left);
    } else {
        img.HorizontalAlignment(wux::HorizontalAlignment::Right);
        img.Margin(wux::ThicknessHelper::FromLengths(0, 0, tray.ActualWidth() + 8.0, 0));
    }
    img.Visibility(wux::Visibility::Collapsed);
    wuxc::Grid::SetColumn(img, (int)target);
    wuxc::Grid::SetRow(img, wuxc::Grid::GetRow(tray));
    wuxc::Canvas::SetZIndex(img, 10000);

    Mod m;
    m.anchor = handle; m.tray = tray; m.parent = parent; m.image = img;
    m.panel = panel; m.inPanel = inPanel;
    m.column = target; m.insertedColumn = insertedColumn; m.side = side;
    m.appliedW = dipW; m.appliedH = dipH;
    m.lastBeat = g_hdr->exeBeat; m.lastBeatTick = GetTickCount64();

    m.tWheel = img.PointerWheelChanged([](auto const&, wuxi::PointerRoutedEventArgs const& a) {
        try {
            auto pt = a.GetCurrentPoint(g_mod.image);
            auto pos = pt.Position();
            PushEvent(tbm::EvWheel, pos.X, pos.Y, pt.Properties().MouseWheelDelta());
            a.Handled(true);
        } catch (...) {}
    });
    m.tDouble = img.DoubleTapped([](auto const&, wuxi::DoubleTappedRoutedEventArgs const& a) {
        try {
            if (g_lastPress == 3 || g_lastPress == 5 || g_lastPress == 7 || g_lastPress == 9) return;   // yalnız sol tuş (X1/X2/orta/sağ çift tık sayılmaz)
            auto pos = a.GetPosition(g_mod.image);
            PushEvent(tbm::EvDoubleClick, pos.X, pos.Y, 0);
            a.Handled(true);
        } catch (...) {}
    });
    m.tTap = img.Tapped([](auto const&, wuxi::TappedRoutedEventArgs const& a) {
        try {
            if (g_lastPress == 3 || g_lastPress == 5 || g_lastPress == 7 || g_lastPress == 9) return;   // sol dışındaki tuşlar
            auto pos = a.GetPosition(g_mod.image);
            PushEvent(tbm::EvLeftClick, pos.X, pos.Y, 0);
            a.Handled(true);
        } catch (...) {}
    });
    // orta tus, X1, X2: basma anindaki guncelleme turune bakilir (PointerUpdateKind: 5 orta, 7 X1, 9 X2 basildi)
    m.tPressed = img.PointerPressed([](auto const&, wuxi::PointerRoutedEventArgs const& a) {
        try {
            auto pt = a.GetCurrentPoint(g_mod.image);
            auto pos = pt.Position();
            int kind = (int)pt.Properties().PointerUpdateKind();
            g_lastPress = kind;
            int32_t t = kind == 5 ? tbm::EvMiddleClick : kind == 7 ? tbm::EvX1 : kind == 9 ? tbm::EvX2 : 0;
            if (t) { PushEvent(t, pos.X, pos.Y, 0); a.Handled(true); }
        } catch (...) {}
    });
    m.tRight = img.RightTapped([](auto const&, wuxi::RightTappedRoutedEventArgs const& a) {
        try {
            if (g_lastPress == 5 || g_lastPress == 7 || g_lastPress == 9) return;
            auto pos = a.GetPosition(g_mod.image);
            PushEvent(tbm::EvRightClick, pos.X, pos.Y, 0);
            a.Handled(true);
        } catch (...) {}
    });

    if (inPanel) panel.Children().InsertAt(0, img);
    else children.InsertAt(trayIdx, img);

    wux::DispatcherTimer timer;
    timer.Interval(std::chrono::milliseconds(33));
    timer.Tick([](auto const&, auto const&) {
        try { Tick(); }
        catch (...) { if (!g_tickErrLogged) { g_tickErrLogged = true; HookLog(L"Tick hata"); } }
    });
    m.timer = timer;
    g_mod = m;
    g_has = true;
    timer.Start();
    SetState(2);
    HookLog(L"Bant eklendi: kolon=%u yan=%ld kolonEklendi=%d boyut=%.0fx%.0f DIP", target, side, insertedColumn ? 1 : 0, dipW, dipH);
    return true;
}

void Tick() {
    if (!g_has) return;
    Mod& m = g_mod;
    if (!OpenShared()) { m.image.Visibility(wux::Visibility::Collapsed); m.shown = false; return; }
    if (!IsMine()) {    // exe baska (yeni) bir kanca surumunu etkin yapti: bu eski kanca bandini sokup cekilir
        HookLog(L"Yeni kanca surumu etkin (kimlik %08X) - bu kanca bandi kaldiriyor", (unsigned)g_hdr->activeId);
        RemoveBand();
        return;
    }
    InterlockedIncrement(&g_hdr->hookBeat);

    // Explorer tepsi panelini yeniden uretip bandi agactan dusurduyse: ayni tepsi elemanina yeniden tak
    if (!m.image.Parent()) {
        auto handle = m.anchor; auto tray = m.tray;
        HookLog(L"Bant agactan dusmus, yeniden takiliyor");
        RemoveBand();
        InsertBand(handle, tray);
        return;
    }

    // Yan degistiyse bastan tak
    if (g_hdr->side != m.side && (g_hdr->side == 0 || g_hdr->side == 1)) {
        auto handle = m.anchor; auto tray = m.tray;
        RemoveBand();
        InsertBand(handle, tray);
        return;
    }

    // exe canli mi?
    ULONGLONG now = GetTickCount64();
    long beat = g_hdr->exeBeat;
    if (beat != m.lastBeat) { m.lastBeat = beat; m.lastBeatTick = now; }
    bool stale = now - m.lastBeatTick > 3000;

    // Boyut (DIP)
    double dipW = std::clamp(g_hdr->dipWidth, 8.0, 1500.0);
    double dipH = std::clamp(g_hdr->dipHeight, 8.0, 200.0);
    if (dipW != m.appliedW || dipH != m.appliedH) {
        m.image.Width(dipW); m.image.Height(dipH);
        m.appliedW = dipW; m.appliedH = dipH;
    }

    // Kare
    long s1 = g_hdr->frameSeq;
    uint32_t w = g_hdr->width, h = g_hdr->height;
    if ((s1 & 1) == 0 && s1 != m.lastSeq && w > 0 && h > 0 && w <= tbm::kMaxW && h <= tbm::kMaxH) {
        bool recreated = false;
        if (!m.bitmap || m.bw != w || m.bh != h) {
            m.bitmap = wuxmi::WriteableBitmap((int)w, (int)h);
            m.bw = w; m.bh = h;
            m.sourceSet = false;
            recreated = true;
        }
        std::memcpy(BufferPtr(m.bitmap), g_pixels, (size_t)w * h * 4);
        MemoryBarrier();
        if (g_hdr->frameSeq == s1) {          // kopyalarken exe yazmadiysa gecerli
            if (!m.sourceSet) { m.image.Source(m.bitmap); m.sourceSet = true; }
            m.bitmap.Invalidate();
            m.lastSeq = s1;
        }
    }

    bool want = g_hdr->visible != 0 && !stale && m.lastSeq >= 0;
    if (want != m.shown) {
        m.shown = want;
        m.image.Visibility(want ? wux::Visibility::Visible : wux::Visibility::Collapsed);
    }
}

bool RunOnUiAndWait(DWORD timeoutMs, std::function<void()> fn) {
    wuc::CoreDispatcher d = g_dispatcher;
    if (!d) return true;
    std::shared_ptr<void> ev(CreateEventW(nullptr, TRUE, FALSE, nullptr), [](void* h) { if (h) CloseHandle(h); });
    if (!ev) return false;
    try {
        d.RunAsync(wuc::CoreDispatcherPriority::Normal, wuc::DispatchedHandler([ev, fn]() {
            try { fn(); } catch (...) {}
            SetEvent(ev.get());
        }));
    } catch (...) { return false; }
    return WaitForSingleObject(ev.get(), timeoutMs) == WAIT_OBJECT_0;
}

} // namespace

// ---------------------------------------------------------------- disariya acik
namespace band {

void SetActive(bool on) { g_active = on; }

DWORD PrimaryTaskbarUiThread() {
    struct Ctx { DWORD pid; HWND found; } ctx{ GetCurrentProcessId(), nullptr };
    EnumWindows([](HWND w, LPARAM lp) -> BOOL {
        auto& c = *reinterpret_cast<Ctx*>(lp);
        DWORD pid = 0;
        wchar_t cls[64]{};
        GetWindowThreadProcessId(w, &pid);
        if (pid == c.pid && GetClassNameW(w, cls, 64) && _wcsicmp(cls, L"Shell_TrayWnd") == 0) { c.found = w; return FALSE; }
        return TRUE;
    }, reinterpret_cast<LPARAM>(&ctx));
    if (!ctx.found) return 0;
    HWND bridge = FindWindowExW(ctx.found, nullptr, L"Windows.UI.Composition.DesktopWindowContentBridge", nullptr);
    if (!bridge) return 0;
    return GetWindowThreadProcessId(bridge, nullptr);
}

void OnElementAdded(InstanceHandle handle, wux::FrameworkElement const& element, PCWSTR) {
    DWORD ui = PrimaryTaskbarUiThread();
    if (ui == 0 || ui != GetCurrentThreadId()) {
        HookLog(L"SystemTrayFrame baska thread'de (cb=%lu birincil=%lu) - yok sayildi", GetCurrentThreadId(), ui);
        return;
    }
    g_tray = element;
    g_trayHandle = handle;
    g_dispatcher = element.Dispatcher();
    if (!g_active) return;
    try {
        // Agac degisirken dogrudan eleman eklemek Explorer'i kararsizlastirabilir -> dusuk oncelikle kuyruga al
        g_dispatcher.RunAsync(wuc::CoreDispatcherPriority::Low, wuc::DispatchedHandler([handle, element]() {
            try { if (g_active && handle == g_trayHandle) InsertBand(handle, element); }
            catch (winrt::hresult_error const& ex) { HookLog(L"Ekleme hata: 0x%08X %s", (unsigned)ex.code().value, ex.message().c_str()); SetState(3, 9); }
            catch (...) { HookLog(L"Ekleme bilinmeyen hata"); SetState(3, 9); }
        }));
    } catch (...) { HookLog(L"RunAsync basarisiz"); }
}

void OnElementRemoved(InstanceHandle handle) {
    if (handle != g_trayHandle || handle == 0) return;
    if (g_has && g_mod.anchor == handle) RemoveBand();
    g_tray = nullptr;
    g_trayHandle = 0;
}

bool DetachSync(DWORD timeoutMs) {
    return RunOnUiAndWait(timeoutMs, []() { RemoveBand(); });
}

bool AttachStoredSync(DWORD timeoutMs) {
    return RunOnUiAndWait(timeoutMs, []() {
        if (g_tray && g_active) InsertBand(g_trayHandle, g_tray);
    });
}

} // namespace band
