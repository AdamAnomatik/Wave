# Wave

[![Latest release](https://img.shields.io/github/v/release/AdamAnomatik/Wave?label=Latest%20release)](https://github.com/AdamAnomatik/Wave/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/AdamAnomatik/Wave/total?label=Downloads)](https://github.com/AdamAnomatik/Wave/releases)
[![Windows x64](https://img.shields.io/badge/Windows-x64-0078D4)](https://github.com/AdamAnomatik/Wave/releases/tag/v1.3.0)

**English** · [Русский](README.ru.md)

Wave is a precision desktop audio & Bluetooth widget for Windows in a **Hi-Fi Rotary Deck** design. Switch between headphones, speakers, and monitors in one click, dial in volume smoothly, monitor Bluetooth battery levels, and toggle your Bluetooth adapter straight from your desktop.

[**Download Wave.exe · v1.3.0**](https://github.com/AdamAnomatik/Wave/releases/download/v1.3.0/Wave.exe)

For Windows 11 x64 or Windows 10 x64 (build 19041 or later). Save the EXE wherever you want to keep it and double-click to run. The .NET runtime is included. [SHA-256 checksum](https://github.com/AdamAnomatik/Wave/releases/download/v1.3.0/Wave.exe.sha256)

![Wave 1.3.0 desktop widget in English](Assets/wave-en.png)

## Everyday controls

- **Precision Rotary Deck (`OUT`).** Turn the calibrated rotary dial by dragging, scrolling the mouse wheel, or clicking `−10` / `+10`. Tap the center of the dial to mute. Click any channel row to switch Windows default playback across Console, Multimedia, and Communications roles. Volume and device changes from Windows or keyboard media keys sync instantaneously via Core Audio events.
- **Bluetooth Deck (`BT`).** Toggle Bluetooth power on/off right in the widget, see live battery percentages for connected headsets and mice, click a paired accessory to reconnect, or click **Add a device** to scan and pair nearby gear.
- **Compact Mini Bar.** Fold Wave into a sleek 274px bar showing the active output, quick mute button, and volume level meter. Scroll the mouse wheel over the compact bar to adjust volume without expanding.
- **Dark & Light Themes, Autostart.** Open **••• → Appearance** to switch between Dark and Light themes, choose an accent color or custom hex, set transparency (0%–85%), toggle **Launch with Windows**, and switch between Русский, English, or Windows default. Preferences are saved in `%LOCALAPPDATA%\Wave\settings.json`.

## Build & Test

On Windows with the .NET 10 SDK:

```powershell
dotnet test tests/Wave.Tests/Wave.Tests.csproj -c Release
dotnet publish Wave.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist/win-x64
```

[Wave on the EmDiSoftware website](https://adamanomatik.github.io/wave/)

## File widget

[DesktopCopy](DesktopCopy/README.md) is a separate Windows widget for copying or moving all or selected desktop files. It supports background transfers, per-file results and retrying failed items. The interface is in Russian. [Download DesktopCopy 1.1.0](https://github.com/AdamAnomatik/Wave/releases/download/desktopcopy-v1.1.0/DesktopCopy.exe)
