using System.Collections.Concurrent;
using OpenQCY_Desktop.Protocol;
using Windows.Devices.Enumeration;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Storage.Streams;

namespace OpenQCY_Desktop.Bluetooth;

public sealed class WindowsBluetoothTransport : IBluetoothTransport
{
    private const string BatteryLifeProperty = "System.Devices.BatteryLife";
    private const string IsConnectedProperty = "System.Devices.Aep.IsConnected";
    private static readonly TimeSpan ScanGracePeriod = TimeSpan.FromMilliseconds(400);

    public async Task<BluetoothBatteryInfo?> FindWindowsBatteryAsync(
        CancellationToken cancellationToken = default)
    {
        var selector = BluetoothDevice.GetDeviceSelectorFromPairingState(true);
        var properties = new[] { BatteryLifeProperty, IsConnectedProperty };
        var pairedDevices = await DeviceInformation.FindAllAsync(selector, properties);
        cancellationToken.ThrowIfCancellationRequested();

        return pairedDevices
            .Where(device => LooksLikeSupportedModel(device.Name))
            .Select(device => new
            {
                device.Name,
                Battery = ReadByteProperty(device, BatteryLifeProperty),
                IsConnected = ReadBooleanProperty(device, IsConnectedProperty),
            })
            .Where(device => device.Battery is <= 100)
            .OrderByDescending(device => device.IsConnected)
            .Select(device => new BluetoothBatteryInfo(
                device.Name,
                device.Battery!.Value,
                device.IsConnected))
            .FirstOrDefault();
    }

    public async Task<IReadOnlyList<BluetoothDeviceInfo>> FindPairedQcyDevicesAsync(
        CancellationToken cancellationToken = default)
    {
        var devices = new List<BluetoothDeviceInfo>();
        devices.AddRange(await FindPairedN30DevicesAsync(cancellationToken));

        var knownServices = new List<DeviceInformation>();
        foreach (var serviceUuid in new[] { QcyUuids.MainService, QcyUuids.JieliService })
        {
            var serviceSelector = GattDeviceService.GetDeviceSelectorFromUuid(serviceUuid);
            knownServices.AddRange(await DeviceInformation.FindAllAsync(serviceSelector));
        }

        foreach (var knownService in knownServices)
        {
            cancellationToken.ThrowIfCancellationRequested();
            GattDeviceService? service = null;
            try
            {
                service = await GattDeviceService.FromIdAsync(knownService.Id);
                cancellationToken.ThrowIfCancellationRequested();
                if (service is null)
                {
                    continue;
                }

                var device = await CreateKnownDeviceAsync(
                    service.Session.DeviceId.Id,
                    knownService.Name,
                    cancellationToken);
                if (device is not null)
                {
                    devices.Add(device);
                }
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
            }
            finally
            {
                service?.Dispose();
            }
        }

        var pairedSelector = BluetoothLEDevice.GetDeviceSelectorFromPairingState(true);
        var pairedDevices = await DeviceInformation.FindAllAsync(pairedSelector);
        foreach (var pairedDevice in pairedDevices.Where(device => LooksLikeSupportedModel(device.Name)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var device = await CreateKnownDeviceAsync(
                    pairedDevice.Id,
                    pairedDevice.Name,
                    cancellationToken);
                if (device is not null)
                {
                    devices.Add(device);
                }
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // A cached Windows entry may be stale. Other candidates can still be valid.
            }
        }

        return devices
            .DistinctBy(device => device.BluetoothAddress)
            .ToArray();
    }

    public async Task<IReadOnlyList<BluetoothDeviceInfo>> ScanForQcyDevicesAsync(
        TimeSpan duration,
        CancellationToken cancellationToken = default)
    {
        if (duration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(duration));
        }

        var devices = new ConcurrentDictionary<ulong, BluetoothDeviceInfo>();
        var supportedDeviceFound = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var scanError = BluetoothError.Success;
        var watcher = new BluetoothLEAdvertisementWatcher
        {
            ScanningMode = BluetoothLEScanningMode.Active,
            AllowExtendedAdvertisements = true,
        };

        void OnReceived(BluetoothLEAdvertisementWatcher _, BluetoothLEAdvertisementReceivedEventArgs eventArgs)
        {
            // Out of the case the earbuds may advertise only their name, without the payload that carries
            // battery and the control address. Keep them as candidates for a direct connection, but never
            // replace a complete entry, and keep scanning in case the payload follows.
            var localName = eventArgs.Advertisement.LocalName;
            if (QcyDeviceModel.VendorIdFromName(localName) is { } vendorId &&
                eventArgs.Advertisement.ManufacturerData.All(data => data.CompanyId != QcyUuids.CompanyId))
            {
                devices.TryAdd(eventArgs.BluetoothAddress, new BluetoothDeviceInfo(
                    QcyAdvertisement.FormatAddress(eventArgs.BluetoothAddress),
                    localName,
                    eventArgs.BluetoothAddress,
                    null,
                    null,
                    vendorId,
                    eventArgs.RawSignalStrengthInDBm,
                    0,
                    0,
                    0,
                    false,
                    false,
                    false,
                    eventArgs.Timestamp));
            }

            foreach (var manufacturerData in eventArgs.Advertisement.ManufacturerData)
            {
                if (manufacturerData.CompanyId != QcyUuids.CompanyId)
                {
                    continue;
                }

                var advertisement = QcyAdvertisement.Parse(ReadBuffer(manufacturerData.Data));
                if (advertisement is null)
                {
                    continue;
                }

                var name = eventArgs.Advertisement.LocalName;
                if (string.IsNullOrWhiteSpace(name))
                {
                    name = QcyUuids.ModelName(advertisement.VendorId);
                }

                var info = new BluetoothDeviceInfo(
                    QcyAdvertisement.FormatAddress(eventArgs.BluetoothAddress),
                    name,
                    eventArgs.BluetoothAddress,
                    advertisement.ControlAddress,
                    advertisement.OtherAddress,
                    advertisement.VendorId,
                    eventArgs.RawSignalStrengthInDBm,
                    advertisement.LeftBattery,
                    advertisement.RightBattery,
                    advertisement.CaseBattery,
                    advertisement.LeftCharging,
                    advertisement.RightCharging,
                    advertisement.CaseCharging,
                    eventArgs.Timestamp);

                devices.AddOrUpdate(eventArgs.BluetoothAddress, info, (_, previous) =>
                    info with
                    {
                        Name = string.IsNullOrWhiteSpace(info.Name) ? previous.Name : info.Name,
                        ControlAddress = info.ControlAddress ?? previous.ControlAddress,
                        OtherAddress = info.OtherAddress ?? previous.OtherAddress,
                    });

                if (QcyUuids.IsSupported(info.VendorId))
                {
                    supportedDeviceFound.TrySetResult();
                }
            }
        }

        void OnStopped(BluetoothLEAdvertisementWatcher _, BluetoothLEAdvertisementWatcherStoppedEventArgs eventArgs)
        {
            scanError = eventArgs.Error;
            if (eventArgs.Error != BluetoothError.Success)
            {
                supportedDeviceFound.TrySetResult();
            }
        }

        watcher.Received += OnReceived;
        watcher.Stopped += OnStopped;
        try
        {
            watcher.Start();
            // The advertising window can be short, so connect soon after a supported device appears.
            // The grace period lets a second earbud or device report before the list is ranked.
            await Task.WhenAny(Task.Delay(duration, cancellationToken), supportedDeviceFound.Task);
            cancellationToken.ThrowIfCancellationRequested();
            if (scanError == BluetoothError.Success && supportedDeviceFound.Task.IsCompleted)
            {
                await Task.Delay(ScanGracePeriod, cancellationToken);
            }
        }
        finally
        {
            watcher.Stop();
            watcher.Received -= OnReceived;
            watcher.Stopped -= OnStopped;
        }

        if (scanError != BluetoothError.Success && devices.IsEmpty)
        {
            throw new InvalidOperationException($"Windows could not scan for Bluetooth devices: {scanError}.");
        }

        return devices.Values
            .OrderByDescending(device => QcyUuids.IsSupported(device.VendorId))
            .ThenByDescending(device => device.SignalStrength)
            .ToArray();
    }

    public async Task<IBluetoothDeviceConnection> ConnectAsync(
        BluetoothDeviceInfo device,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(device);

        var candidates = new ulong?[]
            {
                device.ControlAddress,
                device.BluetoothAddress,
                device.OtherAddress,
            }
            .Where(address => address.HasValue)
            .Select(address => address!.Value)
            .Distinct()
            .ToArray();

        var diagnostics = new List<string>();
        if (QcyUuids.IsN30(device.VendorId))
        {
            // Only the N30 is known to speak this protocol on its serial port, so no other model is probed.
            foreach (var address in candidates)
            {
                if (await TryConnectRfcommAsync(address, diagnostics, cancellationToken) is { } connection)
                {
                    return connection;
                }
            }
        }

        foreach (var address in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            BluetoothLEDevice? bluetoothDevice = null;
            try
            {
                bluetoothDevice = await BluetoothLEDevice.FromBluetoothAddressAsync(address);
                cancellationToken.ThrowIfCancellationRequested();
                if (bluetoothDevice is null)
                {
                    diagnostics.Add($"{QcyAdvertisement.FormatAddress(address)}: BLE device unavailable");
                    continue;
                }

                var services = await bluetoothDevice.GetGattServicesForUuidAsync(
                    QcyUuids.MainService,
                    BluetoothCacheMode.Uncached);
                cancellationToken.ThrowIfCancellationRequested();

                if (services.Status == GattCommunicationStatus.Success && services.Services.Count == 0)
                {
                    // Jieli-based models (N65, N30) expose the QCY protocol on service A002 instead.
                    services = await bluetoothDevice.GetGattServicesForUuidAsync(
                        QcyUuids.JieliService,
                        BluetoothCacheMode.Uncached);
                    cancellationToken.ThrowIfCancellationRequested();
                }

                if (services.Status != GattCommunicationStatus.Success || services.Services.Count == 0)
                {
                    diagnostics.Add($"{QcyAdvertisement.FormatAddress(address)}: A001/A002 service not found ({services.Status})");
                    bluetoothDevice.Dispose();
                    bluetoothDevice = null;
                    continue;
                }

                var service = services.Services[0];
                for (var index = 1; index < services.Services.Count; index++)
                {
                    services.Services[index].Dispose();
                }

                return await WindowsBluetoothDeviceConnection.CreateAsync(
                    bluetoothDevice,
                    service,
                    cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                bluetoothDevice?.Dispose();
                diagnostics.Add($"{QcyAdvertisement.FormatAddress(address)}: {exception.Message}");
            }
        }

        throw new InvalidOperationException(
            diagnostics.Count == 0
                ? "No QCY control address was advertised."
                : string.Join(Environment.NewLine, diagnostics));
    }

    private static async Task<IReadOnlyList<BluetoothDeviceInfo>> FindPairedN30DevicesAsync(
        CancellationToken cancellationToken)
    {
        var devices = new List<BluetoothDeviceInfo>();
        var paired = await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(true));
        foreach (var candidate in paired)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (QcyDeviceModel.VendorIdFromName(candidate.Name) is not { } vendorId || !QcyUuids.IsN30(vendorId))
            {
                continue;
            }

            try
            {
                using var device = await BluetoothDevice.FromIdAsync(candidate.Id);
                if (device is not null)
                {
                    devices.Add(new BluetoothDeviceInfo(
                        candidate.Id,
                        candidate.Name,
                        device.BluetoothAddress,
                        null,
                        null,
                        vendorId,
                        short.MinValue,
                        0,
                        0,
                        0,
                        false,
                        false,
                        false,
                        DateTimeOffset.UtcNow));
                }
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // A stale Windows entry must not hide the other candidates.
            }
        }

        return devices;
    }

    private static async Task<IBluetoothDeviceConnection?> TryConnectRfcommAsync(
        ulong address,
        List<string> diagnostics,
        CancellationToken cancellationToken)
    {
        var label = $"{QcyAdvertisement.FormatAddress(address)} (RFCOMM)";
        BluetoothDevice? device = null;
        try
        {
            device = await BluetoothDevice.FromBluetoothAddressAsync(address);
            cancellationToken.ThrowIfCancellationRequested();
            if (device is null)
            {
                return null;
            }

            if (device.ConnectionStatus != BluetoothConnectionStatus.Connected)
            {
                diagnostics.Add($"{label}: the earbuds are not connected to Windows");
                device.Dispose();
                return null;
            }

            var services = (await device.GetRfcommServicesAsync(BluetoothCacheMode.Cached)).Services;
            var serialPort = services.FirstOrDefault(service => service.ServiceId.Uuid == QcyUuids.SppService);
            foreach (var other in services.Where(service => service != serialPort))
            {
                other.Dispose();
            }

            if (serialPort is null)
            {
                diagnostics.Add($"{label}: no serial port service");
                device.Dispose();
                return null;
            }

            return await RfcommBluetoothDeviceConnection.CreateAsync(device, serialPort, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            device?.Dispose();
            diagnostics.Add($"{label}: {exception.Message}");
            return null;
        }
    }

    internal static byte[] ReadBuffer(IBuffer buffer)
    {
        using var reader = DataReader.FromBuffer(buffer);
        var value = new byte[reader.UnconsumedBufferLength];
        reader.ReadBytes(value);
        return value;
    }

    private static bool LooksLikeSupportedModel(string? name) =>
        QcyDeviceModel.VendorIdFromName(name) is not null || LooksLikeMeloBudsPro(name);

    // Exact match: "MeloBuds Pro Plus" and "MeloBuds Pro+" are different products.
    private static bool LooksLikeMeloBudsPro(string? name) =>
        string.Equals(name?.Trim(), QcyDeviceModel.MeloBudsPro.Name, StringComparison.OrdinalIgnoreCase);

    private static async Task<BluetoothDeviceInfo?> CreateKnownDeviceAsync(
        string deviceId,
        string? fallbackName,
        CancellationToken cancellationToken)
    {
        using var bluetoothDevice = await BluetoothLEDevice.FromIdAsync(deviceId);
        cancellationToken.ThrowIfCancellationRequested();
        if (bluetoothDevice is null)
        {
            return null;
        }

        var name = string.IsNullOrWhiteSpace(bluetoothDevice.Name)
            ? fallbackName ?? "QCY device"
            : bluetoothDevice.Name;
        return new BluetoothDeviceInfo(
            deviceId,
            name,
            bluetoothDevice.BluetoothAddress,
            null,
            null,
            QcyDeviceModel.VendorIdFromName(name) ?? 0,
            short.MinValue,
            0,
            0,
            0,
            false,
            false,
            false,
            DateTimeOffset.UtcNow);
    }

    private static byte? ReadByteProperty(DeviceInformation device, string propertyName)
    {
        if (!device.Properties.TryGetValue(propertyName, out var value) || value is null)
        {
            return null;
        }

        return value switch
        {
            byte byteValue => byteValue,
            ushort ushortValue when ushortValue <= byte.MaxValue => (byte)ushortValue,
            uint uintValue when uintValue <= byte.MaxValue => (byte)uintValue,
            int intValue when intValue is >= byte.MinValue and <= byte.MaxValue => (byte)intValue,
            _ => null,
        };
    }

    private static bool ReadBooleanProperty(DeviceInformation device, string propertyName) =>
        device.Properties.TryGetValue(propertyName, out var value) && value is true;
}
