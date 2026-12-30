# Wave

[![Latest release](https://img.shields.io/github/v/release/AdamAnomatik/Wave?label=Latest%20release)](https://github.com/AdamAnomatik/Wave/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/AdamAnomatik/Wave/total?label=Downloads)](https://github.com/AdamAnomatik/Wave/releases)
[![Windows x64](https://img.shields.io/badge/Windows-x64-0078D4)](https://github.com/AdamAnomatik/Wave/releases/tag/v1.2.0)

**English** · [Русский](README.ru.md)

Wave is a small desktop widget for switching between headphones, speakers and monitors. It puts the Windows volume control and your Bluetooth accessories in one panel.

[**Download Wave.exe · v1.2.0**](https://github.com/AdamAnomatik/Wave/releases/download/v1.2.0/Wave.exe)

For Windows 11 x64 or Windows 10 x64 (build 19041 or later). Save the EXE wherever you want to keep it and double-click to run. The .NET runtime is included. [SHA-256 checksum](https://github.com/AdamAnomatik/Wave/releases/download/v1.2.0/Wave.exe.sha256)

![Wave desktop widget in English](Assets/wave-en.png)

## Everyday controls

- **Sound.** Click an output to make it the default for Windows sounds and media. Use the slider for volume or click the speaker icon to mute. Apps with their own output setting keep using that device.
- **Bluetooth.** Click a paired headset or speaker to reconnect. For a new accessory, put it in pairing mode and click **Add a device**. Windows may ask you to confirm. If an accessory needs its own Windows controls, Wave offers a shortcut to Bluetooth settings.
- **Keep it handy.** Drag the title to move the widget. Click the minus button to fold it into a strip showing the current output. Click the strip to expand it. The **•••** menu lets you keep Wave on top or hide it in the tray. Click the tray icon to bring it back.

## Appearance and language

In **••• → Appearance**, pick a preset or a custom color and set transparency from 0% (opaque) to 85%. In the same panel, use **Language** to follow Windows or choose English or Русский. Wave saves your preferences in `%LOCALAPPDATA%\Wave\settings.json`.

## Build

On Windows with the .NET 10 SDK, run the following command from the project directory. It creates `dist/win-x64/Wave.exe`.

```powershell
dotnet publish Wave.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist/win-x64
```

[Wave on the EmDiSoftware website](https://adamanomatik.github.io/wave/)

## File widget

[DesktopCopy](DesktopCopy/README.md) is a separate Windows widget for copying or moving all or selected desktop files. It supports background transfers, per-file results and retrying failed items. The interface is in Russian. [Download DesktopCopy 1.1.0](https://github.com/AdamAnomatik/Wave/releases/download/desktopcopy-v1.1.0/DesktopCopy.exe)
