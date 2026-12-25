# OpenQCY Desktop

Control QCY earbuds from Windows: noise cancellation, equalizer, touch gestures, battery levels and more. No phone, account or cloud service needed.

[Leia em português](README.pt-BR.md) · [License: MIT](LICENSE)

![The Overview page of OpenQCY Desktop, searching for earbuds](docs/screenshots/overview.png)

## About this fork

This is a fork of [GiorgioRafael/OpenQCY-Desktop](https://github.com/GiorgioRafael/OpenQCY-Desktop). It was created because the original repository had been inactive for months: its last commit was on September 5, 2026, and pull requests opened since then had not been merged.

The original project and its N70 research are the work of GiorgioRafael. This fork adds:

- support for the QCY MeloBuds Pro
- support for the MeloBuds N65, N30 and N60, merged from pull requests [#6](https://github.com/GiorgioRafael/OpenQCY-Desktop/pull/6), [#7](https://github.com/GiorgioRafael/OpenQCY-Desktop/pull/7) and [#9](https://github.com/GiorgioRafael/OpenQCY-Desktop/pull/9) to the original project
- an interface in English and Portuguese that follows the Windows language
- a first connection that keeps the settings already on your earbuds instead of replacing them

## Supported earbuds

| Model | Vendor ID | Status |
| --- | --- | --- |
| QCY MeloBuds N70 | `23872`, `23877` | Validated on hardware by the original project, firmware 3.0.13 |
| QCY MeloBuds N65 | `32894` | Validated on hardware by its contributor, firmware 2.0.13 |
| QCY MeloBuds N30 | `32881`, `32883` | Validated on hardware by its contributor, firmware 2.0.0.3 |
| QCY MeloBuds N60 | `23874`, `23879` | **Experimental.** Uses the N70 commands, based on a public catalog. Needs more hardware testing |
| QCY MeloBuds Pro | `19786` | **Experimental.** Discovery and connection work on real hardware. Changing settings has not been verified yet |

The N65, N30 and N60 code was adapted when it was merged into this fork, and the result has only been tested with simulated earbuds. If you own one of them, fixes and test results are welcome in a pull request.

QCY sells a second product called "MeloBuds Pro" with vendor ID `36978`. It uses different commands and is **not** supported. The app checks the vendor ID, so it will not connect to it by mistake.

## Features

| | N70, N60 | N65 | N30 | MeloBuds Pro |
| --- | :---: | :---: | :---: | :---: |
| Battery for each earbud and the case | ✓ | ✓ | ✓ | ✓ |
| Noise cancellation and transparency | ✓ | ✓ | ✓ | ✓ |
| Noise cancellation scenes | ✓ | | ✓ | ✓ |
| Adjustable noise control strength | | | | ✓ |
| Custom equalizer | Ten bands | Parametric, with saved curves | Ten bands | Ten bands |
| Equalizer presets | Depends on firmware | ✓ | | ✓ |
| Dynamic equalizer | | ✓ | | |
| Channel balance | | ✓ | | ✓ |
| Touch gestures | ✓ | ✓ | | ✓ |
| LDAC and game mode | ✓ | ✓ | ✓ | ✓ |
| Multipoint, sleep mode, automatic power off | ✓ | | ✓ | ✓ |
| Find my earbuds | | | | ✓ |

Except on the N65, wear detection, wind reduction and prompt volume work when the earbuds support them.

The app also lives in the notification area and can start with Windows.

It can also reapply your profile when the earbuds reconnect. This is off by default, and updating from an older version turns it off once. Automatic reapply never sends settings that restart the earbuds' connection, such as LDAC and multipoint, because doing so could trap some models in a restart loop.

## Install

Download [OpenQCY-Desktop-Setup.exe](https://github.com/HoshinoRuby727/OpenQCY-Desktop/releases/latest/download/OpenQCY-Desktop-Setup.exe) and run it. You need Windows 11 (x64). A portable ZIP and checksums are on the [releases page](https://github.com/HoshinoRuby727/OpenQCY-Desktop/releases/latest).

The files are unsigned, so Windows SmartScreen may show a warning.

### Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/HoshinoRuby727/OpenQCY-Desktop.git
cd OpenQCY-Desktop
dotnet run -c Debug -p:Platform=x64 -p:RuntimeIdentifier=win-x64
```

To build the installer, also install Inno Setup 6.7 or later and run:

```powershell
pwsh ./scripts/build-installer.ps1 -Version 0.3.0
```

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

The probe prints what your earbuds report. It only reads, except with these two options:

- `--disable-wear-detection` turns wear detection off.
- `--n65-write-test` changes N65 settings to test them, then restores them.

If your earbuds are not found, `--raw` lists the Bluetooth advertisements nearby. The app also records errors in `%LOCALAPPDATA%\OpenQCY Desktop\diagnostics.log`. Both are useful in bug reports, but remove Bluetooth addresses and device names first.

- [Architecture](docs/architecture.md)
- [Protocol research](docs/protocol-research.md) and [N65 protocol research](docs/n65-protocol-research.md)
- [Contributing](CONTRIBUTING.md)
- [Releasing](docs/releasing.md)

To add a language, add a table to [Services/UiText.cs](Services/UiText.cs) and return it from `ForCulture`.

## Privacy and safety

Everything stays on your PC. There is no telemetry, and firmware updates are out of scope. The app only sends commands backed by public documentation or hardware captures, and reads settings back where the protocol allows it.

## Credits

- [GiorgioRafael](https://github.com/GiorgioRafael), author of the original project
- [MatheusFerreiraS](https://github.com/MatheusFerreiraS), for N65 support
- [edgarscn](https://github.com/edgarscn), for N30 support
- [K1at3s](https://github.com/K1at3s), for N60 support
- [HttpKiwi/OpenQCY](https://github.com/HttpKiwi/OpenQCY) and [hui1601/Quicky](https://github.com/hui1601/Quicky), for public protocol information

This is an independent community project. It is not affiliated with or endorsed by QCY or Dongguan Hele Electronics Co., Ltd. QCY and MeloBuds are trademarks of their respective owners.
