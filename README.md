# TaskbarMeter

**Audio level, download speed and upload speed — integrated directly into the Windows taskbar.**

TaskbarMeter is an open-source (MIT) Windows utility for keeping essential system activity visible without covering your workspace.

[**Download TaskbarMeter v1.0.0**](https://github.com/hasantahsindagli/taskbar11/releases/latest) · [Project website](https://hasantahsindagli.github.io/taskbar11/) · [Source code](https://github.com/hasantahsindagli/taskbar11)

## Features

- Audio level and mute-state indicator.
- Live network download and upload speed indicators.
- Customizable colors, fonts, dimensions, alignment, bar direction and animation.
- Per-meter mouse actions, including click, double-click, middle, right, X1 and X2.
- Presets, settings import/export and live preview.
- Turkish and English interface. The default follows the Windows display language (Turkish, otherwise English); change it in **Settings**.
- Windows 10 standalone mode (simpler, less tested).
- Windows 11 taskbar integration using the companion `TaskbarMeterHook.dll` (x64, primary monitor).

## Screenshots

| Taskbar meters | Windows 11 integration |
|---|---|
| ![TaskbarMeter in the taskbar](Caps/2026-12-24%2002_13_17.png) | ![TaskbarMeter Windows 11 integration](Caps/2026-12-24%2002_13_31.png) |

| Settings | Customization |
|---|---|
| ![TaskbarMeter settings](Caps/2026-12-24%2002_13_36.png) | ![TaskbarMeter settings view](Caps/2026-12-24%2002_13_43.png) |

![TaskbarMeter additional screenshot](Caps/2026-12-24%2002_13_49.png)

## Download and install

1. Open [Releases](https://github.com/hasantahsindagli/taskbar11/releases/latest) and download **TaskbarMeter-Windows-x64.zip**.
2. Extract the ZIP file to a folder of your choice.
3. Keep `TaskbarMeter.exe` and `TaskbarMeterHook.dll` together in the same folder.
4. Run `TaskbarMeter.exe`. Administrator permission is not required.

**Windows 10:** the EXE can run on its own.  
**Windows 11:** keep the EXE and DLL together. The hook currently supports x64 and the primary monitor's taskbar.

To change the interface language, open **Settings** and select Turkish or English.

## What you should know before running it

- **Windows 11 mode loads a DLL into Explorer.** `TaskbarMeterHook.dll` is loaded into `explorer.exe` (through the Windows XAML diagnostics interface) so the meters can live inside the taskbar instead of floating over it. This is the technique that makes the integration possible, and the full source is in the [`hook`](hook) folder.
- **The binaries are not code-signed.** Windows SmartScreen or antivirus software may warn about the EXE or DLL because of the point above. Build it yourself from source if you prefer.
- **It uses an undocumented Windows interface.** If the expected taskbar structure is not found, the hook does not modify the taskbar, but a Windows update can still stop the integration until the app is updated.
- **No administrator rights are needed**, and nothing is installed system-wide. To remove it, use **Uninstall...** from the tray menu (Turkish: **Kaldır...**).
- Audio level is read for the selected output device only; network speed is read from the adapters' byte counters. Nothing is sent anywhere.

## License

Released under the [MIT License](LICENSE).

## Documentation

The detailed Turkish usage notes and version history are available in [README.txt](README.txt).

## Türkçe

TaskbarMeter; ses seviyesi, indirme ve yükleme hızlarını doğrudan Windows görev çubuğunda gösteren açık kaynaklı bir Windows aracıdır. Arayüz Türkçe ve İngilizce dillerini destekler; varsayılan dil Windows görüntüleme diline göre belirlenir (Türkçe, aksi halde İngilizce).

[**TaskbarMeter v1.0.0 indir**](https://github.com/hasantahsindagli/taskbar11/releases/latest) · [Proje web sitesi](https://hasantahsindagli.github.io/taskbar11/)

Ayrıntılı Türkçe kurulum, kullanım ve sürüm notları için [README.txt](README.txt) dosyasına bakın.
