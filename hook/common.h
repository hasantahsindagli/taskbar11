// Ortak include'lar, namespace kisaltmalari ve log.
#pragma once

// SDK'nin COM sunucu export bildirimlerini kendi export'larimizla cakistirmamak icin
#define DllGetClassObject TbmSdkDllGetClassObject
#define DllCanUnloadNow   TbmSdkDllCanUnloadNow
#include <windows.h>
#include <ocidl.h>
#include <xamlom.h>
#include <robuffer.h>
#undef DllGetClassObject
#undef DllCanUnloadNow
#ifdef GetCurrentTime
#undef GetCurrentTime
#endif

#include <atomic>
#include <chrono>
#include <string>
#include <cstdarg>
#include <cstdio>

#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.Storage.Streams.h>
#include <winrt/Windows.UI.h>
#include <winrt/Windows.UI.Core.h>
#include <winrt/Windows.UI.Input.h>
#include <winrt/Windows.UI.Xaml.h>
#include <winrt/Windows.UI.Xaml.Controls.h>
#include <winrt/Windows.UI.Xaml.Input.h>
#include <winrt/Windows.UI.Xaml.Media.h>
#include <winrt/Windows.UI.Xaml.Media.Imaging.h>

#include "shared.h"

namespace wf   = winrt::Windows::Foundation;
namespace wuc  = winrt::Windows::UI::Core;
namespace wux  = winrt::Windows::UI::Xaml;
namespace wuxc = winrt::Windows::UI::Xaml::Controls;
namespace wuxi = winrt::Windows::UI::Xaml::Input;
namespace wuxm = winrt::Windows::UI::Xaml::Media;
namespace wuxmi = winrt::Windows::UI::Xaml::Media::Imaging;

// <dll klasoru>\Setting\hook-log.txt
void HookLog(const wchar_t* fmt, ...);

// hook_main.cpp
extern HMODULE g_hookModule;

// band.cpp  (hepsi XAML UI thread'inde calisir, DetachSync/AttachStoredSync disindakiler)
namespace band {
    void OnElementAdded(InstanceHandle handle, wux::FrameworkElement const& element, PCWSTR typeName);
    void OnElementRemoved(InstanceHandle handle);
    bool DetachSync(DWORD timeoutMs);        // baska thread'den: bandi ve ayrilan alani kaldirir
    bool AttachStoredSync(DWORD timeoutMs);  // baska thread'den: daha once bulunan tepsi elemanina yeniden takar
    DWORD PrimaryTaskbarUiThread();          // birincil gorev cubugunun XAML thread'i (0 = bulunamadi)
    void SetActive(bool on);
}
