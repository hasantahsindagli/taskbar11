// TaskbarMeter <-> Explorer hook paylasilan bellek duzeni.
// C# tarafi (HookBridge.cs) ayni ofsetleri kullanir. DEGISTIRIRSEN IKISINI DE GUNCELLE.
#pragma once
#include <stdint.h>
#include <stddef.h>

namespace tbm {

constexpr uint32_t kMagic      = 0x314D4254;   // 'TBM1'
constexpr uint32_t kProtocol   = 1;
constexpr uint32_t kHeaderSize = 4096;
constexpr uint32_t kMaxW       = 2048;
constexpr uint32_t kMaxH       = 256;
constexpr uint32_t kMapSize    = kHeaderSize + kMaxW * kMaxH * 4;
constexpr uint32_t kEventSlots = 64;

constexpr wchar_t kMapName[]      = L"Local\\TaskbarMeterBand_Frame_v1";
constexpr wchar_t kShutdownName[] = L"Local\\TaskbarMeterBand_Shutdown_v1";
constexpr wchar_t kLoadName[]     = L"Local\\TaskbarMeterBand_Load_v1";

enum EventType : int32_t { EvWheel = 1, EvDoubleClick = 2, EvRightClick = 3, EvLeftClick = 4, EvMiddleClick = 5, EvX1 = 6, EvX2 = 7 };

struct Event {            // 16 bayt
    int32_t type;
    int32_t x;            // bitmap pikseli (sol ust = 0,0)
    int32_t y;
    int32_t delta;        // tekerlek: +120 yukari, -120 asagi
};

#pragma pack(push, 4)
struct Header {
    uint32_t magic;               // 0
    uint32_t protocol;            // 4
    volatile long frameSeq;       // 8   exe: kare yazarken TEK, bitince CIFT yapar
    volatile long exeBeat;        // 12  exe: ~100 ms'de bir artirir (hook "exe olu mu" diye bakar)
    uint32_t width;               // 16  bitmap piksel
    uint32_t height;              // 20
    volatile long visible;        // 24  1 = goster
    volatile long side;           // 28  0 = bildirim alaninin soluna, 1 = gorev cubugunun en soluna
    double   dipWidth;            // 32  XAML'de ayrilacak genislik (DIP)
    double   dipHeight;           // 40
    volatile long hookState;      // 48  0 yok, 1 TAP bagli, 2 bant takili, 3 hata
    volatile long hookError;      // 52
    volatile long hookBeat;       // 56  hook: her tick artirir
    volatile long evWrite;        // 60  hook yazar
    volatile long evRead;         // 64  exe yazar
    uint32_t activeId;            // 68  etkin kanca DLL'inin kimligi (DLL dosya adindaki 8 hane hex); eski surumler kendini soker
    uint32_t reserved[14];        // 72..127
    Event    events[kEventSlots]; // 128
};
#pragma pack(pop)

static_assert(offsetof(Header, frameSeq) == 8,  "layout");
static_assert(offsetof(Header, width) == 16,    "layout");
static_assert(offsetof(Header, dipWidth) == 32, "layout");
static_assert(offsetof(Header, hookState) == 48,"layout");
static_assert(offsetof(Header, evWrite) == 60,  "layout");
static_assert(offsetof(Header, activeId) == 68, "layout");
static_assert(offsetof(Header, events) == 128,  "layout");
static_assert(sizeof(Header) <= kHeaderSize,    "layout");

} // namespace tbm
