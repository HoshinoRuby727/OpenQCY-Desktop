# Architecture

OpenQCY Desktop separates UI, device behavior, transport, and protocol encoding so no view ever writes raw Bluetooth bytes.

## Projects and layers

1. **Presentation** — the WinUI 3 window, tray flyout, and `MainPageViewModel`. Controls request typed operations and render live device state.
2. **Device** — `QcyDeviceClient` owns the connected session, serializes commands, waits for notifications, parses state, and confirms writes through an acknowledgement or a follow-up query.
3. **Bluetooth** — `WindowsBluetoothTransport` performs active manufacturer-data scanning; `WindowsBluetoothDeviceConnection` owns the control service (`A001`, or `A002` on Jieli-based models), its characteristics, subscriptions, reads, and writes. `RfcommBluetoothDeviceConnection` offers the same interface over classic RFCOMM and is used only for the N30.
4. **Protocol** — the platform-neutral `OpenQCY.Protocol` project implements advertisement parsing, `0xFF` framing, Jieli RCSP framing, typed commands, and parsers. It has no WinUI or Windows Bluetooth dependency.
5. **Persistence** — `ProfileStore` keeps a versioned JSON profile under the current user's local application data and migrates older profile shapes.

The diagnostic console uses the same Bluetooth, device, and protocol projects as the desktop app. It is read-only by default. Two explicit options write to the earbuds: `--disable-wear-detection`, and `--n65-write-test`, which restores what it changes.

## Connection flow

1. Scan active BLE advertisements for QCY company ID `0x521C`.
2. Parse the advertised vendor ID, battery values, and control address without persisting addresses.
3. Resolve the vendor ID to a `QcyDeviceModel`: `23872` and `23877` for the N70, `23874` and `23879` for the N60, `32894` for the N65, `32881` and `32883` for the N30, `19786` for the MeloBuds Pro. An advertisement without the QCY payload is matched by name, except for the MeloBuds Pro, whose name is shared with an incompatible product.
4. Open the QCY control address and service `0000A001-0000-1000-8000-00805F9B34FB`, or `0000A002-…` on the N65 and N30. The N30 can also use RFCOMM.
5. On `A001`, subscribe to `00001002`, then read direct characteristics and query supported command state through `00001001`.
6. If the saved profile belongs to the same model, and automatic reapply is on, compare the live state with it and write only mismatches. Reapply is off by default and never sends settings that restart the link, such as LDAC and multipoint. On the first connection to another model, adopt the earbuds' settings instead.
7. When the user applies the profile explicitly, settings that may restart the link are sent last.

## Capability model

Capabilities are inferred from characteristics and successful typed responses, not just from the product name. For example, firmware 3.0.13 exposes direct key mappings at `0000000D` and the parametric EQ response `0x22`, but not the legacy preset characteristic `0000000B`. The UI consequently enables gestures and the custom curve while leaving direct preset switching disabled.

Two things are kept separate in `QcyDeviceClient`: the framing (plain or Jieli) and the command dialect. The N30 sends N70 commands inside Jieli frames, while the N65 also gives several commands a different layout. See [the N65 research](n65-protocol-research.md).

## Localization

`UiText` maps English strings, which are the keys, to their translations. The language follows the Windows display language: Portuguese for `pt-*`, English otherwise. Profiles store the English keys, so changing language never invalidates them. Messages raised by the device and Bluetooth layers are diagnostics and remain in English. A test fails when an interface string has no Portuguese entry.

## Safety boundary

- Unknown vendor IDs are discoverable for diagnostics but are never selected as a target automatically.
- Commands are serialized through a lock and must receive a notification or query confirmation.
- Missing characteristics and unconfirmed writes produce an error instead of a success state.
- Errors are written to `diagnostics.log` beside the profile, at most 1 MB. It can contain Bluetooth addresses and never leaves the PC by itself.
- No address, Bluetooth capture, account data, or device telemetry is uploaded.
- Account and firmware operations are intentionally absent.

## Supported runtime

- Windows 11 build 22000 or newer
- x64 validated; ARM64 project support remains unverified on hardware
- self-contained, unpackaged WinUI 3 release
