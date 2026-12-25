# OpenQCY Desktop

Control QCY earbuds from Windows: noise cancellation, equalizer, touch gestures, battery levels and more. No phone, account or cloud service needed.

[Leia em português](README.pt-BR.md) · [License: MIT](LICENSE)

![OpenQCY Desktop with a MeloBuds N70](docs/screenshots/main.png)

## About this fork

This is a fork of [GiorgioRafael/OpenQCY-Desktop](https://github.com/GiorgioRafael/OpenQCY-Desktop). It was created because the original repository had been inactive for months: its last commit was on September 5, 2026, and pull requests opened since then had not been merged.

The original project and its N70 research are the work of GiorgioRafael. This fork adds:

- support for the QCY MeloBuds Pro
- an interface in English and Portuguese that follows the Windows language
- a first connection that keeps the settings already on your earbuds instead of replacing them

## Supported earbuds

| Model | Vendor ID | Status |
| --- | --- | --- |
| QCY MeloBuds N70 | `23872`, `23877` | Validated on hardware by the original project, firmware 3.0.13 |
| QCY MeloBuds Pro | `19786` | **Experimental.** Discovery and connection work on real hardware. Changing settings has not been verified yet |

QCY sells a second product called "MeloBuds Pro" with vendor ID `36978`. It uses different commands and is **not** supported. The app checks the vendor ID, so it will not connect to it by mistake.

## Features

| | N70 | MeloBuds Pro |
| --- | :---: | :---: |
| Battery for each earbud and the case | ✓ | ✓ |
| Noise cancellation scenes and transparency | ✓ | ✓ |
| Adjustable noise control strength | | ✓ |
| Ten-band equalizer | ✓ | ✓ |
| Equalizer presets | Depends on firmware | ✓ |
| Channel balance | | ✓ |
| Touch gestures | ✓ | ✓ |
| LDAC, multipoint, game mode, sleep mode | ✓ | ✓ |
| Automatic power off | ✓ | ✓ |
| Find my earbuds | | ✓ |

Wear detection, wind reduction and prompt volume work when the earbuds report support for them. The gestures shown are the ones your earbuds report.

The app also lives in the notification area, can start with Windows, and can reapply your profile when the earbuds reconnect.

## Install

This fork has not published a release yet, so build it from source. You need Windows 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/HoshinoRuby727/OpenQCY-Desktop.git
cd OpenQCY-Desktop
dotnet run -c Debug -p:Platform=x64 -p:RuntimeIdentifier=win-x64
```

To build the installer, also install Inno Setup 6.7 or later and run:

```powershell
pwsh ./scripts/build-installer.ps1 -Version 0.2.0
```

Builds are unsigned, so Windows SmartScreen may show a warning.

## Connecting

1. Pair the earbuds with Windows as usual.
2. Close the QCY app on your phone. It can hold the control connection.
3. Open OpenQCY Desktop.

If the earbuds are not found, put them in the case, close it for a few seconds, then open it near the PC. The control channel uses Bluetooth Low Energy, and the earbuds may only announce it for a short time. The app retries every 30 seconds.

## Language

The interface uses Portuguese when the Windows display language is Portuguese, and English for every other language. To override it, set the `OPENQCY_LANGUAGE` environment variable to `en` or `pt-BR` before starting the app. Technical Bluetooth errors are always in English.

## Development

```powershell
dotnet test tests/OpenQCY.Desktop.Tests.csproj -c Release
dotnet run --project Diagnostics/OpenQCY.Probe
```

The probe prints what your earbuds report and changes nothing unless you pass `--disable-wear-detection`. Its output is useful in bug reports, but remove any Bluetooth addresses first.

- [Architecture](docs/architecture.md)
- [Protocol research](docs/protocol-research.md)
- [Contributing](CONTRIBUTING.md)
- [Releasing](docs/releasing.md)

To add a language, add a table to [Services/UiText.cs](Services/UiText.cs) and return it from `ForCulture`.

## Privacy and safety

Everything stays on your PC. There is no telemetry, and firmware updates are out of scope. The app only sends commands backed by public documentation or hardware captures, and reads settings back where the protocol allows it.

## Credits

- [GiorgioRafael](https://github.com/GiorgioRafael), author of the original project
- [HttpKiwi/OpenQCY](https://github.com/HttpKiwi/OpenQCY) and [hui1601/Quicky](https://github.com/hui1601/Quicky), for public protocol information

This is an independent community project. It is not affiliated with or endorsed by QCY or Dongguan Hele Electronics Co., Ltd. QCY and MeloBuds are trademarks of their respective owners.
