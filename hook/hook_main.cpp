// TaskbarMeterHook.dll - Explorer icine enjekte edilir, gorev cubugu XAML agacina bir Image ekler.
// Cekirdek yontem (TAP + IVisualTreeServiceCallback2 + SystemTray.SystemTrayFrame yanina yer ayirma)
// pfcdev/TaskbarWidgets (MIT) kaynagindan dogrulanmis akisla ayni mantiktadir.
// KURAL: Her sey fail-closed. Bir sey beklenenden farkliysa gorev cubuguna DOKUNMA.

#include "common.h"

HMODULE g_hookModule = nullptr;

// ---------------------------------------------------------------- log
static SRWLOCK g_logLock = SRWLOCK_INIT;
static std::wstring g_logPath;

static void InitLogPath() {
    if (!g_logPath.empty() || !g_hookModule) return;
    wchar_t buf[MAX_PATH]{};
    DWORD n = GetModuleFileNameW(g_hookModule, buf, MAX_PATH);
    if (!n || n >= MAX_PATH) return;
    std::wstring p(buf);
    size_t slash = p.find_last_of(L'\\');
    if (slash == std::wstring::npos) return;
    std::wstring base = p.substr(0, slash);
    std::wstring dir;
    // exe, DLL'i <exe klasoru>\Setting\hook altina kopyalar: gunluk <exe klasoru>\Setting\hook-log.txt olsun
    if (base.size() > 13 && _wcsicmp(base.c_str() + base.size() - 13, L"\\Setting\\hook") == 0) dir = base.substr(0, base.size() - 5);
    // yeni konum: %LOCALAPPDATA%\\TaskbarMeter\\hook -> gunluk %LOCALAPPDATA%\\TaskbarMeter\\hook-log.txt
    else if (base.size() > 18 && _wcsicmp(base.c_str() + base.size() - 18, L"\\TaskbarMeter\\hook") == 0) dir = base.substr(0, base.size() - 5);
    else dir = base + L"\\Setting";
    CreateDirectoryW(dir.c_str(), nullptr);
    g_logPath = dir + L"\\hook-log.txt";
    // 512 KB'yi gecmisse sifirla
    WIN32_FILE_ATTRIBUTE_DATA fa{};
    if (GetFileAttributesExW(g_logPath.c_str(), GetFileExInfoStandard, &fa) && fa.nFileSizeLow > 512 * 1024)
        DeleteFileW(g_logPath.c_str());
}

void HookLog(const wchar_t* fmt, ...) {
    wchar_t msg[1024];
    va_list ap;
    va_start(ap, fmt);
    _vsnwprintf_s(msg, _countof(msg), _TRUNCATE, fmt, ap);
    va_end(ap);

    SYSTEMTIME st; GetLocalTime(&st);
    wchar_t line[1200];
    _snwprintf_s(line, _countof(line), _TRUNCATE, L"%02d:%02d:%02d.%03d [hook %lu] %s\r\n",
                 st.wHour, st.wMinute, st.wSecond, st.wMilliseconds, GetCurrentThreadId(), msg);
    OutputDebugStringW(line);

    AcquireSRWLockExclusive(&g_logLock);
    InitLogPath();
    if (!g_logPath.empty()) {
        HANDLE f = CreateFileW(g_logPath.c_str(), FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE,
                               nullptr, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (f != INVALID_HANDLE_VALUE) {
            int len = WideCharToMultiByte(CP_UTF8, 0, line, -1, nullptr, 0, nullptr, nullptr);
            if (len > 1) {
                std::string utf8(len - 1, '\0');
                WideCharToMultiByte(CP_UTF8, 0, line, -1, utf8.data(), len, nullptr, nullptr);
                DWORD w = 0;
                WriteFile(f, utf8.data(), (DWORD)utf8.size(), &w, nullptr);
            }
            CloseHandle(f);
        }
    }
    ReleaseSRWLockExclusive(&g_logLock);
}

// ---------------------------------------------------------------- TAP
static std::atomic_bool g_tapInitialized = false;
static std::atomic_bool g_stopping = false;
static bool g_inInject = false;

// {7B1E5A62-3C4D-4F0A-9B8E-2D6A41C7F3A5}
static constexpr CLSID CLSID_TaskbarMeterTap = {
    0x7b1e5a62, 0x3c4d, 0x4f0a, {0x9b, 0x8e, 0x2d, 0x6a, 0x41, 0xc7, 0xf3, 0xa5}};

class VisualTreeWatcher
    : public winrt::implements<VisualTreeWatcher, IVisualTreeServiceCallback2, winrt::non_agile> {
public:
    explicit VisualTreeWatcher(winrt::com_ptr<IUnknown> site)
        : m_xamlDiagnostics(site.as<IXamlDiagnostics>()) {
        HookLog(L"VisualTreeWatcher olusturuluyor");
        // AdviseVisualTreeChange, SetSite icinden dogrudan cagrilirsa kilitlenebilir -> ayri thread
        AddRef();   // thread Release edebilir: AddRef thread baslamadan once olmali
        HANDLE thread = CreateThread(nullptr, 0,
            [](LPVOID parameter) -> DWORD {
                auto watcher = reinterpret_cast<VisualTreeWatcher*>(parameter);
                HRESULT hr = watcher->m_xamlDiagnostics.as<IVisualTreeService3>()->AdviseVisualTreeChange(watcher);
                watcher->Release();
                if (FAILED(hr)) HookLog(L"AdviseVisualTreeChange hata: 0x%08X", hr);
                else HookLog(L"AdviseVisualTreeChange tamam");
                return 0;
            }, this, 0, nullptr);
        if (thread) CloseHandle(thread);
        else Release();
    }

    void UnadviseVisualTreeChange() {
        HRESULT hr = m_xamlDiagnostics.as<IVisualTreeService3>()->UnadviseVisualTreeChange(this);
        if (FAILED(hr)) HookLog(L"UnadviseVisualTreeChange hata: 0x%08X", hr);
    }

private:
    wf::IInspectable FromHandle(InstanceHandle handle) {
        wf::IInspectable object;
        winrt::check_hresult(m_xamlDiagnostics->GetIInspectableFromHandle(
            handle, reinterpret_cast<::IInspectable**>(winrt::put_abi(object))));
        return object;
    }

    HRESULT STDMETHODCALLTYPE OnVisualTreeChange(ParentChildRelation, VisualElement element,
                                                 VisualMutationType mutationType) noexcept override {
        try {
            if (g_stopping) return S_OK;
            if (mutationType == Add) {
                // Yalnizca ilgilendigimiz tur icin nesneye eris (diger her sey dokunulmaz)
                if (element.Type && wcscmp(element.Type, L"SystemTray.SystemTrayFrame") == 0) {
                    auto fe = FromHandle(element.Handle).try_as<wux::FrameworkElement>();
                    if (fe) band::OnElementAdded(element.Handle, fe, element.Type);
                }
            } else if (mutationType == Remove) {
                band::OnElementRemoved(element.Handle);
            }
        } catch (winrt::hresult_error const& ex) {
            HookLog(L"OnVisualTreeChange hata: 0x%08X %s", (unsigned)ex.code().value, ex.message().c_str());
        } catch (...) {
            HookLog(L"OnVisualTreeChange bilinmeyen hata");
        }
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE OnElementStateChanged(InstanceHandle, VisualElementState, LPCWSTR) noexcept override {
        return S_OK;
    }

    winrt::com_ptr<IXamlDiagnostics> m_xamlDiagnostics;
};

static winrt::com_ptr<VisualTreeWatcher> g_watcher;

class TaskbarMeterTap
    : public winrt::implements<TaskbarMeterTap, IObjectWithSite, winrt::non_agile> {
public:
    HRESULT STDMETHODCALLTYPE SetSite(IUnknown* site) noexcept override {
        try {
            HookLog(L"TAP SetSite site=%p", site);
            if (g_watcher) { g_watcher->UnadviseVisualTreeChange(); g_watcher = nullptr; }
            m_site.copy_from(site);
            // Modul referansini bilerek birakmiyoruz (FreeLibrary yok): kararlilik > bosaltabilmek.
            if (m_site) g_watcher = winrt::make_self<VisualTreeWatcher>(m_site);
            return S_OK;
        } catch (...) {
            return winrt::to_hresult();
        }
    }
    HRESULT STDMETHODCALLTYPE GetSite(REFIID riid, void** site) noexcept override {
        if (!site) return E_POINTER;
        *site = nullptr;
        if (!m_site) return E_FAIL;
        return m_site.as(riid, site);
    }
private:
    winrt::com_ptr<IUnknown> m_site;
};

template <typename T>
class SimpleFactory : public winrt::implements<SimpleFactory<T>, IClassFactory> {
public:
    HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* outer, REFIID riid, void** object) noexcept override {
        if (outer) return CLASS_E_NOAGGREGATION;
        return winrt::make<T>().as(riid, object);
    }
    HRESULT STDMETHODCALLTYPE LockServer(BOOL) noexcept override { return S_OK; }
};

extern "C" __declspec(dllexport) HRESULT __stdcall DllGetClassObject(REFCLSID clsid, REFIID riid, void** object) {
    if (!IsEqualCLSID(clsid, CLSID_TaskbarMeterTap)) return CLASS_E_CLASSNOTAVAILABLE;
    return winrt::make<SimpleFactory<TaskbarMeterTap>>().as(riid, object);
}

extern "C" __declspec(dllexport) HRESULT __stdcall DllCanUnloadNow() {
    return S_FALSE; // asla bosaltma
}

extern "C" __declspec(dllexport) DWORD __stdcall TaskbarMeterHookVersion() { return 1; }

// ---------------------------------------------------------------- enjeksiyon
using PFN_Init = decltype(&InitializeXamlDiagnosticsEx);

static HRESULT InjectTap() noexcept {
    wchar_t location[MAX_PATH]{};
    DWORD n = GetModuleFileNameW(g_hookModule, location, MAX_PATH);
    if (!n || n >= MAX_PATH) return HRESULT_FROM_WIN32(GetLastError());

    HMODULE xaml = LoadLibraryExW(L"Windows.UI.Xaml.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!xaml) return HRESULT_FROM_WIN32(GetLastError());
    auto init = reinterpret_cast<PFN_Init>(GetProcAddress(xaml, "InitializeXamlDiagnosticsEx"));
    if (!init) return HRESULT_FROM_WIN32(GetLastError());

    g_inInject = true;
    HRESULT hr = E_FAIL;
    for (int i = 0; i < 10000; ++i) {
        wchar_t conn[64]{};
        wsprintfW(conn, L"VisualDiagConnection%d", i + 1);
        hr = init(conn, GetCurrentProcessId(), L"", location, CLSID_TaskbarMeterTap, nullptr);
        if (hr != HRESULT_FROM_WIN32(ERROR_NOT_FOUND)) break;
    }
    g_inInject = false;
    return hr;
}

// ---------------------------------------------------------------- kontrol thread'i
static DWORD WINAPI ControlThread(LPVOID) {
    HANDLE shutdownEv = CreateEventW(nullptr, TRUE, FALSE, tbm::kShutdownName);
    HANDLE loadEv     = CreateEventW(nullptr, FALSE, FALSE, tbm::kLoadName);
    if (!shutdownEv || !loadEv) {
        HookLog(L"Olay nesneleri olusturulamadi: %lu", GetLastError());
        return 0;
    }

    // Gorev cubugu XAML penceresi hazir olana kadar bekle (en fazla 2 dk)
    for (int i = 0; i < 240 && band::PrimaryTaskbarUiThread() == 0; ++i) Sleep(500);
    if (band::PrimaryTaskbarUiThread() == 0) {
        HookLog(L"Gorev cubugu XAML penceresi bulunamadi, hook devre disi");
        return 0;
    }
    Sleep(1500);

    for (int attempt = 0; attempt < 3 && !g_tapInitialized; ++attempt) {
        HookLog(L"InitializeXamlDiagnosticsEx deneme %d", attempt + 1);
        HRESULT hr = InjectTap();
        if (SUCCEEDED(hr)) { g_tapInitialized = true; HookLog(L"TAP baglandi"); }
        else { HookLog(L"InitializeXamlDiagnosticsEx hata: 0x%08X", (unsigned)hr); Sleep(3000); }
    }

    HANDLE evs[2] = { shutdownEv, loadEv };
    for (;;) {
        DWORD r = WaitForMultipleObjects(2, evs, FALSE, INFINITE);
        if (r == WAIT_OBJECT_0) {
            ResetEvent(shutdownEv);
            HookLog(L"Kapatma istegi: bant kaldiriliyor");
            band::SetActive(false);
            band::DetachSync(4000);
        } else if (r == WAIT_OBJECT_0 + 1) {
            HookLog(L"Yukleme istegi");
            band::SetActive(true);
            if (!g_tapInitialized) {   // ilk baglanma basarisiz olduysa yeniden dene
                HRESULT hr = InjectTap();
                if (SUCCEEDED(hr)) { g_tapInitialized = true; HookLog(L"TAP (yeniden denemede) baglandi"); }
                else HookLog(L"TAP yeniden deneme hata: 0x%08X", (unsigned)hr);
            }
            band::AttachStoredSync(4000);
        } else {
            break;
        }
    }
    return 0;
}

BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, LPVOID) {
    if (reason == DLL_PROCESS_ATTACH) {
        g_hookModule = reinterpret_cast<HMODULE>(instance);
        DisableThreadLibraryCalls(instance);
        // Yalnizca birincil gorev cubugunu tasiyan explorer.exe icinde calis
        HANDLE t = CreateThread(nullptr, 0, ControlThread, nullptr, 0, nullptr);
        if (t) CloseHandle(t);
    }
    return TRUE;
}
