# Wave

[![Последний релиз](https://img.shields.io/github/v/release/AdamAnomatik/Wave?label=Release)](https://github.com/AdamAnomatik/Wave/releases/latest)
[![Скачивания](https://img.shields.io/github/downloads/AdamAnomatik/Wave/total?label=Downloads)](https://github.com/AdamAnomatik/Wave/releases)
[![Windows x64](https://img.shields.io/badge/Windows-x64-0078D4)](https://github.com/AdamAnomatik/Wave/releases/tag/v1.3.0)

[English](README.md) · **Русский**

Wave — компактный Hi-Fi виджет для рабочего стола Windows в дизайне **«Акустический диск»**. Переключайте звук между наушниками, колонками и монитором в один клик, точно регулируйте громкость поворотным энкодером, следите за зарядом Bluetooth-устройств и управляйте адаптером Bluetooth прямо с рабочего стола.

[**Скачать Wave.exe · v1.3.0**](https://github.com/AdamAnomatik/Wave/releases/download/v1.3.0/Wave.exe)

Для Windows 11 x64 и Windows 10 x64 со сборки 19041. Сохраните EXE в удобной папке и запустите двойным щелчком. Среда .NET уже включена. [Контрольная сумма SHA-256](https://github.com/AdamAnomatik/Wave/releases/download/v1.3.0/Wave.exe.sha256)

![Виджет Wave 1.3.0 с русским интерфейсом](Assets/wave-ru.png)

## Как пользоваться

- **Акустический диск (`OUT`).** Крутите поворотный регулятор мышкой, колёсиком прокрутки или кнопками `−10` / `+10`. Нажмите в центр диска, чтобы выключить или включить звук (Mute). Клик по устройству мгновенно переключает выход Windows для системы, мультимедиа и связи (Discord, Telegram, звонки). Громкость и смена устройств синхронизируются с Windows в реальном времени.
- **Bluetooth (`BT`).** Включайте и выключайте Bluetooth тумблером прямо в виджете, просматривайте заряд батареи наушников и мыши, подключайте сохранённые аксессуары в один клик или ищите новые по кнопке **Найти новое устройство**.
- **Компактная полоска.** Нажмите `−`, чтобы свернуть виджет в узкую полоску с кнопкой Mute, названием устройства и шкалой громкости. Колёсико мыши над полоской сразу регулирует громкость без разворачивания.
- **Тёмная и светлая тема, автозапуск.** В **••• → Оформление** переключайте тёмную и светлую тему, выбирайте акцентный цвет, прозрачность (0%–85%), включайте **Запускать с Windows** и выбирайте язык. Настройки хранятся в `%LOCALAPPDATA%\Wave\settings.json`.

## Сборка и тесты

На Windows с .NET 10 SDK:

```powershell
dotnet test tests/Wave.Tests/Wave.Tests.csproj -c Release
dotnet publish Wave.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist/win-x64
```

[Wave на сайте EmDiSoftware](https://adamanomatik.github.io/wave/)

## Виджет для файлов

[Копия](DesktopCopy/README.md) копирует или переносит все либо выбранные файлы с рабочего стола в указанную папку. Поддерживает автоматическую обработку в трее и повтор операций с ошибками. [Скачать DesktopCopy 1.1.0](https://github.com/AdamAnomatik/Wave/releases/download/desktopcopy-v1.1.0/DesktopCopy.exe)
