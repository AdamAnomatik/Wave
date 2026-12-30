# Wave

[![Последний релиз](https://img.shields.io/github/v/release/AdamAnomatik/Wave?label=Release)](https://github.com/AdamAnomatik/Wave/releases/latest)
[![Скачивания](https://img.shields.io/github/downloads/AdamAnomatik/Wave/total?label=Downloads)](https://github.com/AdamAnomatik/Wave/releases)
[![Windows x64](https://img.shields.io/badge/Windows-x64-0078D4)](https://github.com/AdamAnomatik/Wave/releases/tag/v1.2.0)

[English](README.md) · **Русский**

Wave — небольшой виджет для рабочего стола Windows. С него можно переключить звук с наушников на колонки или монитор, отрегулировать громкость и подключить Bluetooth-аксессуар.

[**Скачать Wave.exe · v1.2.0**](https://github.com/AdamAnomatik/Wave/releases/download/v1.2.0/Wave.exe)

Для Windows 11 x64 и Windows 10 x64 со сборки 19041. Сохраните EXE в удобной папке и запустите двойным щелчком. Среда .NET уже включена. [Контрольная сумма SHA-256](https://github.com/AdamAnomatik/Wave/releases/download/v1.2.0/Wave.exe.sha256)

![Виджет Wave с русским интерфейсом](Assets/wave-ru.png)

## Как пользоваться

- **Звук.** Нажмите на нужный выход, чтобы направить на него системные звуки и мультимедиа. Ползунок меняет громкость, кнопка с динамиком выключает и включает звук. Приложения, в которых выход выбран отдельно, сохраняют свой выбор.
- **Bluetooth.** Нажмите на ранее сопряжённые наушники или колонку, чтобы подключить их снова. Для нового аксессуара включите на нём режим сопряжения и нажмите **Новое устройство**. При необходимости Windows попросит подтвердить подключение. Если аксессуару требуется управление через параметры Bluetooth, Wave предложит их открыть.
- **На рабочем столе.** Перетащите виджет за заголовок. Нажмите минус, чтобы свернуть его в полоску с названием выхода, или щёлкните по полоске, чтобы развернуть. В меню **•••** можно закрепить Wave поверх окон или скрыть в трей. Щелчок по значку в трее вернёт виджет.

## Оформление и язык

В **••• → Оформление** выберите готовый или произвольный цвет и установите прозрачность от 0% (полностью непрозрачный виджет) до 85%. Там же в поле **Язык** выберите **Как в Windows**, **Русский** или **English**. Wave сохраняет настройки в `%LOCALAPPDATA%\Wave\settings.json`.

## Сборка

На Windows с .NET 10 SDK выполните команду в каталоге проекта. Готовый файл появится в `dist/win-x64/Wave.exe`.

```powershell
dotnet publish Wave.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist/win-x64
```

[Wave на сайте EmDiSoftware](https://adamanomatik.github.io/wave/)

## Виджет для файлов

[Копия](DesktopCopy/README.md) копирует или переносит все либо выбранные файлы с рабочего стола в указанную папку. Поддерживает автоматическую обработку в трее и повтор операций с ошибками. [Скачать DesktopCopy 1.1.0](https://github.com/AdamAnomatik/Wave/releases/download/desktopcopy-v1.1.0/DesktopCopy.exe)
