using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenQCY_Desktop.Bluetooth;
using OpenQCY_Desktop.Device;
using OpenQCY_Desktop.Protocol;
using OpenQCY_Desktop.Services;

namespace OpenQCY_Desktop.ViewModels;

public partial class MainPageViewModel : ObservableObject
{
    private static readonly IReadOnlyDictionary<string, byte> TouchActionIds =
        new Dictionary<string, byte>(StringComparer.Ordinal)
        {
            ["No action"] = 0,
            ["Play / pause"] = 1,
            ["Previous track"] = 2,
            ["Next track"] = 3,
            ["Voice assistant"] = 4,
            ["Volume up"] = 5,
            ["Volume down"] = 6,
            ["Game mode"] = 7,
            ["Noise control"] = 8,
        };

    private readonly ProfileStore _profileStore = new();
    private readonly WindowsStartupService _windowsStartupService = new();
    private readonly IBluetoothTransport _bluetoothTransport = new WindowsBluetoothTransport();
    private IBluetoothDeviceConnection? _connection;
    private QcyDeviceClient? _deviceClient;
    private CancellationTokenSource? _promptVolumeDebounce;
    private CancellationTokenSource? _customEqualizerDebounce;
    private List<SavedEqualizerCurve> _savedEqualizerCurves = [];
    private CancellationTokenSource? _noiseControlCancellation;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _batteryRefreshTimer;
    private QcyNoiseControlState? _pendingNoiseControl;
    private long _noiseControlRequestVersion;
    private QcyDeviceModel _model = QcyDeviceModel.N70;
    private CancellationTokenSource? _balanceDebounce;
    private CancellationTokenSource? _noiseLevelDebounce;
    private ushort? _knownVendorId;
    private ulong? _knownBluetoothAddress;
    private ulong? _knownControlAddress;
    private ulong? _knownOtherAddress;
    private bool _isAggregateBatteryReading;
    private DateTimeOffset _lastBatteryRefresh = DateTimeOffset.MinValue;
    private bool _hasStarted;
    private bool _isLoading;
    private bool _isSynchronizingDevice;
    private bool _isUpdatingStartupSetting;

    public MainPageViewModel()
    {
        foreach (var gesture in N65Gestures)
        {
            gesture.Changed += N65Gesture_Changed;
        }

        LoadCustomEqualizerBands(QcyN65Equalizer.FactoryTuning.Bands);
        LoadProfile();
        LoadStartupSetting();
    }

    public IReadOnlyList<string> NoiseModes { get; } = ["Noise cancellation", "Transparency", "Normal"];
    public IReadOnlyList<string> NoiseCancellationModes { get; } = [.. QcyDeviceModel.N70.CancellationModes.Keys];
    public IReadOnlyList<string> TouchActions { get; } = [.. TouchActionIds.Keys];
    public IReadOnlyList<string> DisconnectTimeouts { get; } = ["Never", "5 minutes", "15 minutes", "30 minutes", "1 hour", "90 minutes", "2 hours"];

    [ObservableProperty]
    public partial IReadOnlyList<string> EqualizerPresets { get; set; } =
        [.. QcyDeviceModel.N70.EqualizerPresets.Keys, "Custom"];

    [ObservableProperty]
    public partial string ModelName { get; set; } = UiText.T("QCY earbuds");

    [ObservableProperty]
    public partial bool NoiseLevelSupported { get; set; }

    [ObservableProperty]
    public partial double NoiseLevelMinimum { get; set; }

    [ObservableProperty]
    public partial double NoiseLevelMaximum { get; set; } = 6;

    [ObservableProperty]
    public partial double NoiseLevel { get; set; }

    [ObservableProperty]
    public partial bool BalanceSupported { get; set; }

    [ObservableProperty]
    public partial double Balance { get; set; } = 50;

    public string BalanceDisplay => Balance switch
    {
        < 50 => UiText.F("L {0:F0}", 50 - Balance),
        > 50 => UiText.F("R {0:F0}", Balance - 50),
        _ => UiText.T("Center"),
    };

    [ObservableProperty]
    public partial bool FindEarbudsSupported { get; set; }

    [ObservableProperty]
    public partial string LeftSingleTap { get; set; } = "No action";

    [ObservableProperty]
    public partial string RightSingleTap { get; set; } = "No action";

    [ObservableProperty]
    public partial string LeftTripleTap { get; set; } = "No action";

    [ObservableProperty]
    public partial string RightTripleTap { get; set; } = "No action";

    [ObservableProperty]
    public partial bool SingleTapSupported { get; set; }

    [ObservableProperty]
    public partial bool TripleTapSupported { get; set; }

    [ObservableProperty]
    public partial bool LongPressSupported { get; set; } = true;

    [ObservableProperty]
    public partial bool WindReductionSupported { get; set; } = true;

    [ObservableProperty]
    public partial string SelectedNoiseMode { get; set; } = "Noise cancellation";

    [ObservableProperty]
    public partial string SelectedNoiseCancellationMode { get; set; } = "Adaptive";

    public bool IsNoiseCancellationSelected => SelectedNoiseMode == "Noise cancellation";

    [ObservableProperty]
    public partial string SelectedEqualizerPreset { get; set; } = "Default";

    [ObservableProperty]
    public partial bool WearDetection { get; set; }

    [ObservableProperty]
    public partial bool LdacEnabled { get; set; } = true;

    [ObservableProperty]
    public partial bool MultipointEnabled { get; set; } = true;

    [ObservableProperty]
    public partial bool GameModeEnabled { get; set; }

    [ObservableProperty]
    public partial bool DynamicEqualizerEnabled { get; set; }

    [ObservableProperty]
    public partial bool WindReductionEnabled { get; set; } = true;

    [ObservableProperty]
    public partial bool SleepModeEnabled { get; set; }

    [ObservableProperty]
    public partial bool AutoApplyEnabled { get; set; }

    [ObservableProperty]
    public partial bool RunAtStartupEnabled { get; set; }

    [ObservableProperty]
    public partial string StartupStatus { get; set; } = UiText.T("Opens in the background, in the notification area only.");

    [ObservableProperty]
    public partial double PromptVolume { get; set; } = 64;

    public string PromptVolumeDisplay => $"{PromptVolume:F0}%";

    [ObservableProperty]
    public partial double EqBand1 { get; set; }

    [ObservableProperty]
    public partial double EqBand2 { get; set; }

    [ObservableProperty]
    public partial double EqBand3 { get; set; }

    [ObservableProperty]
    public partial double EqBand4 { get; set; }

    [ObservableProperty]
    public partial double EqBand5 { get; set; }

    [ObservableProperty]
    public partial double EqBand6 { get; set; }

    [ObservableProperty]
    public partial double EqBand7 { get; set; }

    [ObservableProperty]
    public partial double EqBand8 { get; set; }

    [ObservableProperty]
    public partial double EqBand9 { get; set; }

    [ObservableProperty]
    public partial double EqBand10 { get; set; }

    public ObservableCollection<EqualizerBandViewModel> CustomEqualizerBands { get; } = [];

    public ObservableCollection<string> SavedEqualizerCurves { get; } = [];

    public IReadOnlyList<string> FilterTypes => EqualizerBandViewModel.FilterTypes;

    // Factory functions come from the first capture, before any gesture was changed.
    public IReadOnlyList<GestureViewModel> N65Gestures { get; } =
    [
        new("Single tap", true, 0x01, 0x06),
        new("Single tap", false, 0x02, 0x05),
        new("Double tap", true, 0x03, 0x01),
        new("Double tap", false, 0x04, 0x03),
        new("Triple tap", true, 0x05, 0x02),
        new("Triple tap", false, 0x06, 0x0B),
        new("Press and hold", true, 0x09, 0x04),
        new("Press and hold", false, 0x0A, 0x04),
    ];

    [ObservableProperty]
    public partial bool IsLeftEarbudSelected { get; set; } = true;

    public bool IsRightEarbudSelected => !IsLeftEarbudSelected;

    public IReadOnlyList<GestureViewModel> SelectedEarbudGestures =>
        N65Gestures.Where(gesture => gesture.IsLeft == IsLeftEarbudSelected).ToArray();

    [ObservableProperty]
    public partial double CustomEqualizerBandCount { get; set; }

    [ObservableProperty]
    public partial string? SelectedSavedEqualizerCurve { get; set; }

    [ObservableProperty]
    public partial string EqualizerCurveName { get; set; } = "";

    [ObservableProperty]
    public partial string LeftDoubleTap { get; set; } = "Play / pause";

    [ObservableProperty]
    public partial string RightDoubleTap { get; set; } = "Next track";

    [ObservableProperty]
    public partial string LeftLongPress { get; set; } = "Noise control";

    [ObservableProperty]
    public partial string RightLongPress { get; set; } = "Voice assistant";

    [ObservableProperty]
    public partial string DisconnectTimeout { get; set; } = "Never";

    [ObservableProperty]
    public partial string SaveStatus { get; set; } = UiText.T("Local preferences loaded");

    [ObservableProperty]
    public partial string DiscoveryStatus { get; set; } = UiText.T("Ready to find the QCY control channel");

    [ObservableProperty]
    public partial string DeviceName { get; set; } = UiText.T("QCY earbuds");

    [ObservableProperty]
    public partial string ConnectionStatus { get; set; } = UiText.T("Control disconnected");

    [ObservableProperty]
    public partial string FirmwareVersion { get; set; } = "—";

    [ObservableProperty]
    public partial string LeftBatteryDisplay { get; set; } = "—";

    [ObservableProperty]
    public partial string RightBatteryDisplay { get; set; } = "—";

    [ObservableProperty]
    public partial string CaseBatteryDisplay { get; set; } = "—";

    [ObservableProperty]
    public partial string BatteryStatus { get; set; } = UiText.T("Looking for a recent battery reading");

    [ObservableProperty]
    public partial double LeftBattery { get; set; }

    [ObservableProperty]
    public partial double RightBattery { get; set; }

    [ObservableProperty]
    public partial double CaseBattery { get; set; }

    [ObservableProperty]
    public partial bool IsDeviceConnected { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool WearDetectionSupported { get; set; }

    [ObservableProperty]
    public partial bool EqualizerSupported { get; set; }

    [ObservableProperty]
    public partial bool EqualizerPresetsSupported { get; set; }

    [ObservableProperty]
    public partial string EqualizerCapabilityStatus { get; set; } = UiText.T("Availability checked on connection");

    [ObservableProperty]
    public partial bool KeyFunctionsSupported { get; set; }

    [ObservableProperty]
    public partial bool IsN65Model { get; set; }

    public bool IsStandardModel => !IsN65Model;

    public bool ShowCancellationModes => IsNoiseCancellationSelected && !IsN65Model;

    public async Task StartAsync()
    {
        if (_hasStarted)
        {
            return;
        }

        _hasStarted = true;
        _batteryRefreshTimer = App.DispatcherQueue.CreateTimer();
        _batteryRefreshTimer.Interval = TimeSpan.FromSeconds(30);
        _batteryRefreshTimer.IsRepeating = true;
        _batteryRefreshTimer.Tick += BatteryRefreshTimer_Tick;
        _batteryRefreshTimer.Start();
        await DiscoverDevicesAsync();
    }

    [RelayCommand]
    private async Task DiscoverDevicesAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        var desiredProfile = CreateProfile();
        BluetoothBatteryInfo? windowsBattery = null;
        try
        {
            await DisconnectCoreAsync(updateStatus: false);
            windowsBattery = await _bluetoothTransport.FindWindowsBatteryAsync();
            if (windowsBattery is not null)
            {
                DeviceName = windowsBattery.DeviceName;
                LeftBattery = windowsBattery.Percentage;
                RightBattery = windowsBattery.Percentage;
                CaseBattery = 0;
                _isAggregateBatteryReading = true;
                UpdateBatteryDisplays();
                BatteryStatus = windowsBattery.IsConnected
                    ? UiText.T("Overall estimate provided by Windows; connecting to read each side")
                    : UiText.T("Last overall estimate stored by Windows");
            }

            DiscoveryStatus = UiText.T("Looking for earbuds already known to Windows…");
            ConnectionStatus = UiText.T("Looking for the saved control channel");

            var knownDevices = (await _bluetoothTransport.FindPairedQcyDevicesAsync())
                .Where(device => QcyUuids.IsSupported(device.VendorId))
                .ToList();
            var rememberedDevice = CreateRememberedDevice(desiredProfile);
            if (rememberedDevice is not null)
            {
                knownDevices.Insert(0, rememberedDevice);
            }

            var target = await ConnectFirstAvailableAsync(knownDevices);
            if (target is null)
            {
                DiscoveryStatus = UiText.T("The earbuds were not cached; scanning for BLE advertisements…");
                ConnectionStatus = UiText.T("Looking for the control channel advertisement");
                var advertisedDevices = await _bluetoothTransport.ScanForQcyDevicesAsync(TimeSpan.FromSeconds(12));
                var supportedDevices = advertisedDevices
                    .Where(device => QcyUuids.IsSupported(device.VendorId))
                    .ToArray();
                target = await ConnectFirstAvailableAsync(supportedDevices);
                if (target is null)
                {
                    throw new InvalidOperationException(
                        UiText.T("The earbuds were not found in the Windows cache and did not advertise their control channel. Put them in the case, reopen it, and try again."));
                }
            }

            // A profile only describes the model it was saved for. On the first connection to
            // another model, adopt the earbuds' own settings instead of overwriting them.
            var profileMatchesDevice = RememberedVendorId(desiredProfile) is { } rememberedVendor &&
                QcyDeviceModel.FromVendorId(rememberedVendor) == _model;
            var applyProfile = desiredProfile.AutoApplyEnabled && profileMatchesDevice;
            RememberDevice(target);
            if (target.LeftBattery > 0 || target.RightBattery > 0 || target.CaseBattery > 0)
            {
                _isAggregateBatteryReading = false;
                LeftBattery = target.LeftBattery;
                RightBattery = target.RightBattery;
                CaseBattery = target.CaseBattery;
                UpdateBatteryDisplays();
                BatteryStatus = UiText.T("Battery detected from the earbuds' advertisement");
            }

            ApplyDeviceState(_deviceClient!.State);

            string? profileError = null;
            if (applyProfile)
            {
                SaveStatus = UiText.T("Reapplying the saved profile to the earbuds…");
                try
                {
                    await ApplyProfileToDeviceAsync(desiredProfile, includeLinkRestarting: false);
                }
                catch (Exception exception) when (_deviceClient.State.IsConnected)
                {
                    // One rejected setting must not tear down a working connection.
                    profileError = FriendlyError(exception);
                }
            }

            ApplyDeviceState(_deviceClient.State);
            DiscoveryStatus = UiText.T("QCY control channel connected and validated");
            BatteryStatus = UiText.T("Updates automatically while the control channel is connected");
            if (profileError is null)
            {
                Save();
            }

            SaveStatus = profileError is not null
                ? UiText.F("Connected, but part of the profile was not applied: {0}", profileError)
                : applyProfile
                ? UiText.T("Profile confirmed by the earbuds")
                : UiText.T("Current earbud state loaded");
        }
        catch (Exception exception)
        {
            await DisconnectCoreAsync(updateStatus: false);
            ConnectionStatus = UiText.T("Control disconnected");
            DiscoveryStatus = FriendlyError(exception);
            SaveStatus = UiText.T("Your preferences remain saved on this PC");
            BatteryStatus = windowsBattery is not null
                ? UiText.T("Overall Windows estimate; open the case to read each earbud and the case")
                : HasBatteryReading
                ? UiText.T("Showing the last reading received from the earbuds")
                : UiText.T("No reading — open the case or remove an earbud to advertise the battery");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task DisconnectDeviceAsync()
    {
        await DisconnectCoreAsync(updateStatus: true);
    }

    [RelayCommand]
    private async Task ApplyProfileAsync()
    {
        Save();
        if (_deviceClient is null || !_deviceClient.State.IsConnected)
        {
            SaveStatus = UiText.T("Profile saved — connect the earbuds to apply it");
            return;
        }

        await RunDeviceActionAsync(
            client => ApplyProfileToDeviceAsync(CreateProfile()),
            UiText.T("Profile applied and confirmed by the earbuds"));
    }

    [RelayCommand]
    private async Task ApplyEqualizerAsync()
    {
        if (_deviceClient is null || !_deviceClient.State.IsConnected)
        {
            SaveStatus = UiText.T("Equalizer saved — connect the earbuds to apply it");
            return;
        }

        if (SelectedEqualizerPreset == "Custom" && IsN65Model)
        {
            await RunDeviceActionAsync(
                client => client.SetN65EqualizerAsync(GetCustomEqualizerBands()),
                UiText.T("Custom equalizer confirmed by the earbuds"));
            return;
        }

        if (SelectedEqualizerPreset == "Custom")
        {
            if (!EqualizerSupported)
            {
                SaveStatus = UiText.T("This firmware does not expose a compatible equalizer channel");
                return;
            }

            await RunDeviceActionAsync(
                client => client.SetCustomEqualizerAsync(GetEqualizerBands()),
                UiText.T("Custom equalizer confirmed by the earbuds"));
            return;
        }

        if (!EqualizerPresetsSupported)
        {
            SaveStatus = UiText.T("This firmware supports the custom curve but does not expose presets");
            return;
        }

        await RunDeviceActionAsync(
            client => client.SetEqualizerPresetAsync(_model.EqualizerPresets[SelectedEqualizerPreset]),
            UiText.T("Preset confirmed by the earbuds"));
    }

    [RelayCommand]
    private void SaveProfile()
    {
        Save();
        SaveStatus = UiText.T("Preferences saved on this PC");
    }

    [RelayCommand]
    private void SaveEqualizerCurve()
    {
        var name = EqualizerCurveName.Trim();
        if (name.Length == 0)
        {
            SaveStatus = UiText.T("Type a name to save the curve");
            return;
        }

        _savedEqualizerCurves.RemoveAll(curve => curve.Name == name);
        _savedEqualizerCurves.Add(new SavedEqualizerCurve { Name = name, Bands = ToSavedBands(GetCustomEqualizerBands()) });
        _savedEqualizerCurves.Sort((left, right) => string.Compare(left.Name, right.Name, StringComparison.CurrentCulture));
        RefreshSavedEqualizerCurves(name);
        Save();
        SaveStatus = UiText.F("Curve “{0}” saved on this PC", name);
    }

    [RelayCommand]
    private void DeleteEqualizerCurve()
    {
        var name = SelectedSavedEqualizerCurve;
        if (name is null || _savedEqualizerCurves.RemoveAll(curve => curve.Name == name) == 0)
        {
            return;
        }

        RefreshSavedEqualizerCurves(null);
        Save();
        SaveStatus = UiText.F("Curve “{0}” deleted", name);
    }

    [RelayCommand]
    private void EditSelectedPreset()
    {
        var preset = _model.EqualizerPresets.TryGetValue(SelectedEqualizerPreset, out var id)
            ? QcyN65Equalizer.GetPreset(id)
            : null;
        if (preset is null)
        {
            return;
        }

        LoadCustomEqualizerBands(preset.Bands);
        QueueCustomEqualizerChange();
    }

    [RelayCommand]
    private void SelectLeftEarbud() => IsLeftEarbudSelected = true;

    [RelayCommand]
    private void SelectRightEarbud() => IsLeftEarbudSelected = false;

    [RelayCommand]
    private void RestoreFactoryGestures()
    {
        _isSynchronizingDevice = true;
        try
        {
            foreach (var gesture in N65Gestures)
            {
                gesture.Action = GestureViewModel.FromFunction(gesture.FactoryFunction);
            }
        }
        finally
        {
            _isSynchronizingDevice = false;
        }

        PersistAndRun(
            async client =>
            {
                foreach (var gesture in N65Gestures)
                {
                    await client.SetN65KeyFunctionAsync(gesture.Gesture, gesture.FactoryFunction);
                }
            },
            UiText.T("Factory gestures restored on the earbuds"));
    }

    [RelayCommand]
    private void ResetEqualizer()
    {
        if (IsN65Model)
        {
            LoadCustomEqualizerBands(QcyN65Equalizer.FactoryTuning.Bands);
            QueueCustomEqualizerChange();
            SaveStatus = UiText.T("Custom curve reset to the factory tuning");
            return;
        }

        _isSynchronizingDevice = true;
        try
        {
            EqBand1 = 0;
            EqBand2 = 0;
            EqBand3 = 0;
            EqBand4 = 0;
            EqBand5 = 0;
            EqBand6 = 0;
            EqBand7 = 0;
            EqBand8 = 0;
            EqBand9 = 0;
            EqBand10 = 0;
            SelectedEqualizerPreset = "Custom";
        }
        finally
        {
            _isSynchronizingDevice = false;
        }

        Save();
        SaveStatus = UiText.T("Equalizer reset — click Apply");
    }

    public void Shutdown()
    {
        _batteryRefreshTimer?.Stop();
        _ = DisconnectCoreAsync(updateStatus: false);
    }

    partial void OnSelectedNoiseModeChanged(string value)
    {
        OnPropertyChanged(nameof(IsNoiseCancellationSelected));
        OnPropertyChanged(nameof(ShowCancellationModes));
        if (!_isLoading && !_isSynchronizingDevice)
        {
            ResetNoiseLevel();
        }

        if (value is null || !NoiseModes.Contains(value, StringComparer.Ordinal) ||
            _isLoading || _isSynchronizingDevice)
        {
            return;
        }

        Save();
        QueueNoiseControlChange();
    }

    partial void OnSelectedNoiseCancellationModeChanged(string value)
    {
        if (value is null || !_model.CancellationModes.ContainsKey(value) ||
            _isLoading || _isSynchronizingDevice)
        {
            return;
        }

        ResetNoiseLevel();
        Save();
        if (IsNoiseCancellationSelected)
        {
            QueueNoiseControlChange();
        }
    }

    partial void OnSelectedEqualizerPresetChanged(string value)
    {
        if (value is null)
        {
            return;
        }

        Save();
        if (value != "Custom" && EqualizerPresetsSupported &&
            _model.EqualizerPresets.TryGetValue(value, out var preset))
        {
            RunWhenConnected(client => client.SetEqualizerPresetAsync(preset), UiText.T("Equalizer confirmed by the earbuds"));
        }
        else if (value == "Custom" && IsN65Model)
        {
            RunWhenConnected(
                client => client.SetN65EqualizerAsync(GetCustomEqualizerBands()),
                UiText.T("Custom equalizer confirmed by the earbuds"));
        }
    }

    partial void OnCustomEqualizerBandCountChanged(double value)
    {
        if (double.IsNaN(value) || _isLoading || _isSynchronizingDevice)
        {
            return;
        }

        var count = (int)Math.Clamp(Math.Round(value), 1, QcyN65Equalizer.MaximumBands);
        if (count == CustomEqualizerBands.Count)
        {
            return;
        }

        var bands = GetCustomEqualizerBands().Take(count).ToList();
        while (bands.Count < count)
        {
            bands.Add(QcyN65Equalizer.NewBand(bands));
        }

        LoadCustomEqualizerBands(bands);
        QueueCustomEqualizerChange();
    }

    partial void OnSelectedSavedEqualizerCurveChanged(string? value)
    {
        var curve = _savedEqualizerCurves.FirstOrDefault(item => item.Name == value);
        if (curve is null || _isLoading)
        {
            return;
        }

        EqualizerCurveName = curve.Name;
        LoadCustomEqualizerBands(FromSavedBands(curve.Bands));
        QueueCustomEqualizerChange();
    }

    partial void OnWearDetectionChanged(bool value) => PersistAndRun(
        client => client.SetWearDetectionAsync(value),
        value ? UiText.T("Wear detection enabled on the earbuds") : UiText.T("Wear detection disabled on the earbuds"));

    partial void OnLdacEnabledChanged(bool value) => PersistAndRun(
        client => client.SetLdacAsync(value),
        IsN65Model
            ? UiText.T("LDAC sent; the earbuds restart and OpenQCY reconnects in a few seconds")
            : UiText.T("LDAC sent to the earbuds; the earbuds may restart the connection"));

    partial void OnMultipointEnabledChanged(bool value) => PersistAndRun(
        client => client.SetMultipointAsync(value),
        UiText.T("Multipoint sent to the earbuds; the earbuds may restart the connection"));

    partial void OnGameModeEnabledChanged(bool value) => PersistAndRun(
        client => client.SetGameModeAsync(value),
        IsN65Model
            ? UiText.T("Game mode sent; the earbuds restart and OpenQCY reconnects in a few seconds")
            : UiText.T("Game mode confirmed by the earbuds"));

    partial void OnWindReductionEnabledChanged(bool value) => PersistAndRun(
        client => client.SetWindDetectionAsync(value),
        UiText.T("Wind detection confirmed by the earbuds"));

    partial void OnSleepModeEnabledChanged(bool value) => PersistAndRun(
        client => client.SetSleepModeAsync(value),
        UiText.T("Sleep mode confirmed by the earbuds"));

    partial void OnDynamicEqualizerEnabledChanged(bool value)
    {
        if (value && IsN65Model && SelectedEqualizerPreset == "Custom" && CanSendToDevice)
        {
            SaveStatus = UiText.T("Dynamic EQ only works with a preset, not with the custom curve");
            App.DispatcherQueue.TryEnqueue(() =>
            {
                _isSynchronizingDevice = true;
                try
                {
                    DynamicEqualizerEnabled = false;
                }
                finally
                {
                    _isSynchronizingDevice = false;
                }
            });
            return;
        }

        PersistAndRun(
            client => client.SetDynamicEqualizerAsync(value),
            value ? UiText.T("Dynamic EQ enabled on the earbuds") : UiText.T("Dynamic EQ disabled on the earbuds"));
    }

    partial void OnIsLeftEarbudSelectedChanged(bool value)
    {
        OnPropertyChanged(nameof(IsRightEarbudSelected));
        OnPropertyChanged(nameof(SelectedEarbudGestures));
    }

    partial void OnIsN65ModelChanged(bool value)
    {
        OnPropertyChanged(nameof(IsStandardModel));
        OnPropertyChanged(nameof(ShowCancellationModes));
    }

    partial void OnAutoApplyEnabledChanged(bool value) => Save();

    partial void OnRunAtStartupEnabledChanged(bool value)
    {
        if (_isUpdatingStartupSetting)
        {
            return;
        }

        try
        {
            _windowsStartupService.SetEnabled(value);
            StartupStatus = value
                ? UiText.T("Will start in the background, in the notification area only.")
                : UiText.T("Will not start automatically with Windows.");
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or InvalidOperationException)
        {
            _isUpdatingStartupSetting = true;
            try
            {
                RunAtStartupEnabled = !value;
            }
            finally
            {
                _isUpdatingStartupSetting = false;
            }

            StartupStatus = UiText.T("Could not change the startup setting.");
        }
    }

    partial void OnPromptVolumeChanged(double value)
    {
        OnPropertyChanged(nameof(PromptVolumeDisplay));
        Save();
        if (!CanSendToDevice)
        {
            return;
        }

        _promptVolumeDebounce?.Cancel();
        _promptVolumeDebounce?.Dispose();
        _promptVolumeDebounce = new CancellationTokenSource();
        _ = SendPromptVolumeAfterDelayAsync(value, _promptVolumeDebounce.Token);
    }

    partial void OnBalanceChanged(double value)
    {
        OnPropertyChanged(nameof(BalanceDisplay));
        Save();
        if (CanSendToDevice && BalanceSupported)
        {
            RunDebounced(ref _balanceDebounce, () => RunDeviceActionAsync(
                client => client.SetBalanceAsync((byte)Math.Round(value)),
                UiText.T("Channel balance confirmed by the earbuds")));
        }
    }

    partial void OnNoiseLevelChanged(double value)
    {
        Save();
        if (CanSendToDevice && NoiseLevelSupported)
        {
            RunDebounced(ref _noiseLevelDebounce, () =>
            {
                QueueNoiseControlChange();
                return Task.CompletedTask;
            });
        }
    }

    private static void RunDebounced(ref CancellationTokenSource? source, Func<Task> action)
    {
        source?.Cancel();
        source?.Dispose();
        source = new CancellationTokenSource();
        _ = RunAfterDelayAsync(action, source.Token);
    }

    private static async Task RunAfterDelayAsync(Func<Task> action, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(350, cancellationToken);
            await action();
        }
        catch (OperationCanceledException)
        {
        }
    }

    [RelayCommand]
    private Task StartFindEarbudsAsync() => RunDeviceActionAsync(
        client => client.SetFindEarbudsAsync(true),
        UiText.T("Locator started — press Stop when you find the earbuds"));

    [RelayCommand]
    private Task StopFindEarbudsAsync() => RunDeviceActionAsync(
        client => client.SetFindEarbudsAsync(false),
        UiText.T("Locator stopped"));

    partial void OnLeftSingleTapChanged(string value) => PersistTouchFunctions();
    partial void OnRightSingleTapChanged(string value) => PersistTouchFunctions();
    partial void OnLeftTripleTapChanged(string value) => PersistTouchFunctions();
    partial void OnRightTripleTapChanged(string value) => PersistTouchFunctions();

    partial void OnEqBand1Changed(double value) => PersistEqualizerBand();
    partial void OnEqBand2Changed(double value) => PersistEqualizerBand();
    partial void OnEqBand3Changed(double value) => PersistEqualizerBand();
    partial void OnEqBand4Changed(double value) => PersistEqualizerBand();
    partial void OnEqBand5Changed(double value) => PersistEqualizerBand();
    partial void OnEqBand6Changed(double value) => PersistEqualizerBand();
    partial void OnEqBand7Changed(double value) => PersistEqualizerBand();
    partial void OnEqBand8Changed(double value) => PersistEqualizerBand();
    partial void OnEqBand9Changed(double value) => PersistEqualizerBand();
    partial void OnEqBand10Changed(double value) => PersistEqualizerBand();

    partial void OnLeftDoubleTapChanged(string value) => PersistTouchFunctions();
    partial void OnRightDoubleTapChanged(string value) => PersistTouchFunctions();
    partial void OnLeftLongPressChanged(string value) => PersistTouchFunctions();
    partial void OnRightLongPressChanged(string value) => PersistTouchFunctions();

    partial void OnDisconnectTimeoutChanged(string value) => PersistAndRun(
        client => client.SetAutoPowerOffAsync(ToAutoPowerOffMinutes(value)),
        UiText.T("Automatic power off confirmed by the earbuds"));

    private async Task ApplyProfileToDeviceAsync(DeviceProfile profile, bool includeLinkRestarting = true)
    {
        var client = _deviceClient ?? throw new InvalidOperationException(UiText.T("The earbuds are not connected."));
        var state = client.State;
        var failures = new List<string>();

        // Models differ in what they accept: one refused setting must not block the others,
        // but it has to be reported.
        async Task Attempt(Func<Task> action)
        {
            try
            {
                await action();
            }
            catch (Exception exception) when (client.State.IsConnected && exception is not OperationCanceledException)
            {
                failures.Add(FriendlyError(exception));
            }
        }

        if (state.WearDetectionEnabled.HasValue && state.WearDetectionEnabled != profile.WearDetection)
        {
            await Attempt(() => client.SetWearDetectionAsync(profile.WearDetection));
        }

        var noiseControl = ToNoiseControl(
            profile.SelectedNoiseMode,
            profile.SelectedNoiseCancellationMode,
            profile.NoiseLevel);
        if (state.NoiseControl is not null && state.NoiseControl != noiseControl)
        {
            await Attempt(() => client.SetNoiseControlAsync(noiseControl));
        }

        if (IsN65Model)
        {
            await ApplyN65ProfileAsync(client, profile, includeLinkRestarting, Attempt);
            ThrowIfAny(failures);
            return;
        }

        if (state.GameModeEnabled.HasValue && state.GameModeEnabled != profile.GameModeEnabled)
        {
            await Attempt(() => client.SetGameModeAsync(profile.GameModeEnabled));
        }

        if (state.SleepModeEnabled.HasValue && state.SleepModeEnabled != profile.SleepModeEnabled)
        {
            await Attempt(() => client.SetSleepModeAsync(profile.SleepModeEnabled));
        }

        if (state.WindDetectionEnabled.HasValue && state.WindDetectionEnabled != profile.WindReductionEnabled)
        {
            await Attempt(() => client.SetWindDetectionAsync(profile.WindReductionEnabled));
        }

        if (state.PromptVolume.HasValue)
        {
            var currentPercentage = state.PromptVolume.Value * 100d / state.PromptVolumeMaximum;
            if (Math.Abs(currentPercentage - profile.PromptVolume) >= 1)
            {
                await Attempt(() => client.SetPromptVolumeAsync(profile.PromptVolume));
            }
        }

        var autoPowerOff = ToAutoPowerOffMinutes(profile.DisconnectTimeout);
        if (state.AutoPowerOffMinutes.HasValue &&
            FromAutoPowerOffMinutes(state.AutoPowerOffMinutes.Value) != profile.DisconnectTimeout)
        {
            await Attempt(() => client.SetAutoPowerOffAsync(autoPowerOff));
        }

        var balance = (byte)Math.Round(profile.Balance);
        if (state.Balance.HasValue && state.Balance != balance)
        {
            await Attempt(() => client.SetBalanceAsync(balance));
        }

        if (profile.SelectedEqualizerPreset == "Custom" && EqualizerSupported)
        {
            await Attempt(() => client.SetCustomEqualizerAsync(profile.EqBands));
        }
        else if (EqualizerPresetsSupported &&
            _model.EqualizerPresets.TryGetValue(profile.SelectedEqualizerPreset, out var preset) &&
            state.EqualizerPreset != preset)
        {
            await Attempt(() => client.SetEqualizerPresetAsync(preset));
        }

        if (KeyFunctionsSupported && state.KeyFunctions.Count > 0)
        {
            var mappings = BuildKeyFunctionMap(profile, state.KeyFunctions);
            if (mappings.Any(pair => state.KeyFunctions[pair.Key] != pair.Value))
            {
                await Attempt(() => client.SetKeyFunctionsAsync(mappings));
            }
        }

        // These two settings can restart the Bluetooth link, so they are deliberately last, and they are
        // never sent on reconnection: a setting the earbuds do not keep would restart them in a loop.
        if (includeLinkRestarting && state.LdacEnabled.HasValue && state.LdacEnabled != profile.LdacEnabled)
        {
            await Attempt(() => client.SetLdacAsync(profile.LdacEnabled));
        }

        if (includeLinkRestarting && client.State.IsConnected && state.MultipointEnabled.HasValue &&
            state.MultipointEnabled != profile.MultipointEnabled)
        {
            await Attempt(() => client.SetMultipointAsync(profile.MultipointEnabled));
        }

        ThrowIfAny(failures);
    }

    private static void ThrowIfAny(List<string> failures)
    {
        if (failures.Count > 0)
        {
            throw new InvalidOperationException(string.Join(" ", failures));
        }
    }

    private async Task ApplyN65ProfileAsync(
        QcyDeviceClient client,
        DeviceProfile profile,
        bool includeLinkRestarting,
        Func<Func<Task>, Task> attempt)
    {
        var state = client.State;
        if (profile.SelectedEqualizerPreset == "Custom")
        {
            var desired = FromSavedBands(profile.N65CustomBands);
            if (desired.Count > 0 &&
                (state.EqualizerPreset != QcyN65Equalizer.CustomPreset || !HasSameBands(state.Equalizer, desired)))
            {
                await attempt(() => client.SetN65EqualizerAsync(desired));
            }
        }
        else if (_model.EqualizerPresets.TryGetValue(profile.SelectedEqualizerPreset, out var preset) &&
            state.EqualizerPreset != preset)
        {
            await attempt(() => client.SetEqualizerPresetAsync(preset));
        }

        // A preset change turns dynamic EQ off on the earbuds, so it is applied afterwards.
        state = client.State;
        if (profile.SelectedEqualizerPreset != "Custom" && state.DynamicEqualizerEnabled.HasValue &&
            state.DynamicEqualizerEnabled != profile.DynamicEqualizerEnabled)
        {
            await attempt(() => client.SetDynamicEqualizerAsync(profile.DynamicEqualizerEnabled));
        }

        var balance = (byte)Math.Clamp(Math.Round(profile.Balance), 0, 100);
        if (state.Balance.HasValue && state.Balance != balance)
        {
            await attempt(() => client.SetBalanceAsync(balance));
        }

        foreach (var gesture in N65Gestures)
        {
            if (profile.N65Gestures.TryGetValue(gesture.Name, out var action) &&
                GestureViewModel.ToFunction(action) is { } function &&
                state.KeyFunctions.TryGetValue(gesture.Gesture, out var current) &&
                current != function)
            {
                await attempt(() => client.SetN65KeyFunctionAsync(gesture.Gesture, function));
            }
        }

        // LDAC and game mode restart the N65 link, so they are sent only on request, one per connection.
        if (!includeLinkRestarting)
        {
            return;
        }

        var changesGameMode = state.GameModeEnabled.HasValue && state.GameModeEnabled != profile.GameModeEnabled;
        if (state.LdacEnabled.HasValue && state.LdacEnabled != profile.LdacEnabled)
        {
            await attempt(() => client.SetLdacAsync(profile.LdacEnabled));
            if (changesGameMode)
            {
                throw new InvalidOperationException(
                    UiText.T("LDAC was sent and restarts the earbuds. Change game mode after they reconnect."));
            }
        }
        else if (changesGameMode)
        {
            await attempt(() => client.SetGameModeAsync(profile.GameModeEnabled));
        }
    }

    private void DeviceClient_StateChanged(object? sender, QcyDeviceState state)
    {
        if (App.DispatcherQueue.HasThreadAccess)
        {
            HandleDeviceState(state);
        }
        else
        {
            App.DispatcherQueue.TryEnqueue(() => HandleDeviceState(state));
        }
    }

    private void HandleDeviceState(QcyDeviceState state)
    {
        var wasConnected = IsDeviceConnected;
        ApplyDeviceState(state);
        if (wasConnected && !state.IsConnected && IsN65Model)
        {
            // LDAC and game mode restart the N65 link. Reconnect without waiting for the battery timer.
            DiscoveryStatus = UiText.T("The earbuds restarted the connection; reconnecting…");
            _ = ReconnectAfterDelayAsync();
        }
    }

    private async Task ReconnectAfterDelayAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(6));
        if (_deviceClient?.State.IsConnected != true)
        {
            await DiscoverDevicesAsync();
        }
    }

    private void ApplyDeviceState(QcyDeviceState state)
    {
        _isSynchronizingDevice = true;
        try
        {
            IsDeviceConnected = state.IsConnected;
            ConnectionStatus = state.IsConnected ? UiText.T("QCY control connected") : UiText.T("Control disconnected");
            DeviceName = state.DeviceName;
            FirmwareVersion = state.FirmwareVersion ?? "—";
            if (state.Battery.Left.HasValue || state.Battery.Right.HasValue || state.Battery.Case.HasValue)
            {
                _isAggregateBatteryReading = false;
            }

            LeftBattery = state.Battery.Left ?? LeftBattery;
            RightBattery = state.Battery.Right ?? RightBattery;
            CaseBattery = state.Battery.Case ?? CaseBattery;
            UpdateBatteryDisplays();
            if (state.Battery.Left.HasValue || state.Battery.Right.HasValue || state.Battery.Case.HasValue)
            {
                BatteryStatus = UiText.T("Updates automatically while the control channel is connected");
            }

            WearDetectionSupported = state.WearDetectionProtocol != QcyWearDetectionProtocol.Unknown;

            if (state.WearDetectionEnabled.HasValue)
            {
                WearDetection = state.WearDetectionEnabled.Value;
            }

            if (state.NoiseControl is not null &&
                (_pendingNoiseControl is null || state.NoiseControl == _pendingNoiseControl))
            {
                if (state.NoiseControl.CancellationMode.HasValue)
                {
                    SelectedNoiseCancellationMode = FromNoiseCancellationMode(
                        state.NoiseControl.CancellationMode.Value);
                }

                SelectedNoiseMode = FromNoiseMode(state.NoiseControl.Mode);
                UpdateNoiseLevel(state.NoiseControl);
            }

            GameModeEnabled = state.GameModeEnabled ?? GameModeEnabled;
            DynamicEqualizerEnabled = state.DynamicEqualizerEnabled ?? DynamicEqualizerEnabled;
            SleepModeEnabled = state.SleepModeEnabled ?? SleepModeEnabled;
            LdacEnabled = state.LdacEnabled ?? LdacEnabled;
            MultipointEnabled = state.MultipointEnabled ?? MultipointEnabled;
            WindReductionEnabled = state.WindDetectionEnabled ?? WindReductionEnabled;

            if (state.PromptVolume.HasValue && state.PromptVolumeMaximum > 0)
            {
                PromptVolume = state.PromptVolume.Value * 100d / state.PromptVolumeMaximum;
            }

            if (state.AutoPowerOffMinutes.HasValue)
            {
                DisconnectTimeout =
                    FromAutoPowerOffMinutes(state.AutoPowerOffMinutes.Value) ?? DisconnectTimeout;
            }

            Balance = state.Balance ?? Balance;

            if (IsN65Model)
            {
                ApplyN65Equalizer(state);
                foreach (var gesture in N65Gestures)
                {
                    if (state.KeyFunctions.TryGetValue(gesture.Gesture, out var function))
                    {
                        gesture.Action = GestureViewModel.FromFunction(function);
                    }
                }
            }
            else if (state.EqualizerPreset.HasValue)
            {
                SelectedEqualizerPreset = _model.EqualizerPresets
                    .FirstOrDefault(pair => pair.Value == state.EqualizerPreset.Value).Key ?? "Custom";
            }

            if (IsStandardModel && state.EqualizerGains.Count == 10)
            {
                EqBand1 = state.EqualizerGains[0];
                EqBand2 = state.EqualizerGains[1];
                EqBand3 = state.EqualizerGains[2];
                EqBand4 = state.EqualizerGains[3];
                EqBand5 = state.EqualizerGains[4];
                EqBand6 = state.EqualizerGains[5];
                EqBand7 = state.EqualizerGains[6];
                EqBand8 = state.EqualizerGains[7];
                EqBand9 = state.EqualizerGains[8];
                EqBand10 = state.EqualizerGains[9];
            }

            if (state.KeyFunctions.Count > 0)
            {
                SingleTapSupported = state.KeyFunctions.ContainsKey(0x01);
                TripleTapSupported = state.KeyFunctions.ContainsKey(0x05);
                LongPressSupported = state.KeyFunctions.ContainsKey(0x09);
                LeftSingleTap = FromTouchAction(state.KeyFunctions.GetValueOrDefault((byte)0x01));
                RightSingleTap = FromTouchAction(state.KeyFunctions.GetValueOrDefault((byte)0x02));
                LeftTripleTap = FromTouchAction(state.KeyFunctions.GetValueOrDefault((byte)0x05));
                RightTripleTap = FromTouchAction(state.KeyFunctions.GetValueOrDefault((byte)0x06));
                LeftDoubleTap = FromTouchAction(state.KeyFunctions.GetValueOrDefault((byte)0x03));
                RightDoubleTap = FromTouchAction(state.KeyFunctions.GetValueOrDefault((byte)0x04));
                LeftLongPress = FromTouchAction(state.KeyFunctions.GetValueOrDefault((byte)0x09));
                RightLongPress = FromTouchAction(state.KeyFunctions.GetValueOrDefault((byte)0x0A));
            }
        }
        finally
        {
            _isSynchronizingDevice = false;
        }

        // Responses can arrive after the initial refresh timeout. Re-evaluate the
        // capabilities on every state update so a late equalizer response is not
        // left disabled for the remainder of the connection.
        UpdateCapabilities(state);
    }

    private void ApplyN65Equalizer(QcyDeviceState state)
    {
        if (!state.EqualizerPreset.HasValue)
        {
            return;
        }

        if (state.EqualizerPreset == QcyN65Equalizer.CustomPreset)
        {
            SelectedEqualizerPreset = "Custom";

            // Reloading the editor while the user drags a slider would replace the controls,
            // so only reload when the earbuds report a different curve.
            if (state.Equalizer is not null && !HasSameBands(state.Equalizer, GetCustomEqualizerBands()))
            {
                LoadCustomEqualizerBands(state.Equalizer.Bands);
            }

            return;
        }

        SelectedEqualizerPreset = _model.EqualizerPresets
            .FirstOrDefault(pair => pair.Value == state.EqualizerPreset.Value).Key ?? SelectedEqualizerPreset;
    }

    private void UpdateCapabilities(QcyDeviceState state)
    {
        var characteristics = _connection?.Characteristics ?? [];
        var isJieli = state.ProtocolVariant == QcyProtocolVariant.Jieli;
        var commandUuid = isJieli ? QcyUuids.JieliCommand : QcyUuids.Command;
        var notificationUuid = isJieli ? QcyUuids.JieliNotification : QcyUuids.Notification;
        var commandChannelSupported = state.IsConnected &&
            characteristics.Any(info => info.Uuid == commandUuid && info.CanWrite) &&
            characteristics.Any(info => info.Uuid == notificationUuid && info.CanNotify);
        BalanceSupported = state.IsConnected && state.Balance.HasValue;
        FindEarbudsSupported = state.IsConnected && _model.SupportsFindEarbuds;
        if (IsN65Model)
        {
            EqualizerSupported = commandChannelSupported;
            EqualizerPresetsSupported = commandChannelSupported;
            EqualizerCapabilityStatus = !state.IsConnected
                ? UiText.T("Availability checked on connection")
                : UiText.T("Presets from the official app · Custom adjusts the factory tuning (0 dB = default sound)");
            KeyFunctionsSupported = commandChannelSupported && state.KeyFunctions.Count > 0;
            WearDetectionSupported = false;
            return;
        }

        EqualizerPresetsSupported = state.IsConnected &&
            (characteristics.Any(info => info.Uuid == QcyUuids.Equalizer && info.CanWrite) ||
                (_model.SupportsPresetCommand && state.EqualizerPreset.HasValue));
        WindReductionSupported = !state.IsConnected || state.WindDetectionEnabled.HasValue;
        var customEqualizerConfirmed = state.IsConnected && state.EqualizerGains.Count == 10;

        // The custom ten-band EQ is sent through the validated command/notification
        // channel, not through the optional legacy preset characteristic (000B).
        // The write path still requires a device response before reporting success.
        EqualizerSupported = commandChannelSupported;
        EqualizerCapabilityStatus = !state.IsConnected
            ? UiText.T("Availability checked on connection")
            : EqualizerPresetsSupported
            ? UiText.T("Presets and custom curve available")
            : customEqualizerConfirmed
                ? UiText.T("Custom curve available · presets not exposed by the firmware")
                : commandChannelSupported
                    ? UiText.T("Custom curve available through the control channel · presets not exposed by the firmware")
                    : UiText.T("Equalizer control channel not found");
        KeyFunctionsSupported = state.IsConnected &&
            characteristics.Any(info => info.Uuid == QcyUuids.KeyFunctions && info.CanWrite);
        WearDetectionSupported = state.IsConnected &&
            state.WearDetectionProtocol != QcyWearDetectionProtocol.Unknown;
    }

    private void N65Gesture_Changed(object? sender, EventArgs eventArgs)
    {
        if (sender is not GestureViewModel { Function: { } function } gesture ||
            _isLoading || _isSynchronizingDevice)
        {
            return;
        }

        PersistAndRun(
            client => client.SetN65KeyFunctionAsync(gesture.Gesture, function),
            UiText.F("{0} confirmed by the earbuds", gesture.DisplayName));
    }

    private void PersistTouchFunctions()
    {
        Save();
        RunWhenConnected(
            client => client.SetKeyFunctionsAsync(BuildKeyFunctionMap(CreateProfile(), client.State.KeyFunctions)),
            UiText.T("Gestures confirmed by the earbuds"));
    }

    private void LoadCustomEqualizerBands(IEnumerable<QcyEqualizerBand> bands)
    {
        var wasSynchronizing = _isSynchronizingDevice;
        _isSynchronizingDevice = true;
        try
        {
            foreach (var band in CustomEqualizerBands)
            {
                band.Changed -= CustomEqualizerBand_Changed;
            }

            CustomEqualizerBands.Clear();
            foreach (var band in bands.Take(QcyN65Equalizer.MaximumBands))
            {
                var item = new EqualizerBandViewModel(CustomEqualizerBands.Count + 1, band);
                item.Changed += CustomEqualizerBand_Changed;
                CustomEqualizerBands.Add(item);
            }

            CustomEqualizerBandCount = CustomEqualizerBands.Count;
        }
        finally
        {
            _isSynchronizingDevice = wasSynchronizing;
        }
    }

    private void CustomEqualizerBand_Changed(object? sender, EventArgs eventArgs)
    {
        if (!_isSynchronizingDevice)
        {
            QueueCustomEqualizerChange();
        }
    }

    private void QueueCustomEqualizerChange()
    {
        if (_isLoading)
        {
            return;
        }

        // The official app sends every change right away; the debounce only merges slider drags.
        if (SelectedEqualizerPreset != "Custom")
        {
            _isSynchronizingDevice = true;
            try
            {
                SelectedEqualizerPreset = "Custom";
            }
            finally
            {
                _isSynchronizingDevice = false;
            }
        }

        Save();
        if (!CanSendToDevice || !IsN65Model)
        {
            return;
        }

        _customEqualizerDebounce?.Cancel();
        _customEqualizerDebounce?.Dispose();
        _customEqualizerDebounce = new CancellationTokenSource();
        _ = SendCustomEqualizerAfterDelayAsync(_customEqualizerDebounce.Token);
    }

    private IReadOnlyList<QcyEqualizerBand> GetCustomEqualizerBands() =>
        CustomEqualizerBands.Select(band => band.ToBand()).ToArray();

    private void RefreshSavedEqualizerCurves(string? selected)
    {
        var wasLoading = _isLoading;
        _isLoading = true;
        try
        {
            SavedEqualizerCurves.Clear();
            foreach (var curve in _savedEqualizerCurves)
            {
                SavedEqualizerCurves.Add(curve.Name);
            }

            SelectedSavedEqualizerCurve = selected;
        }
        finally
        {
            _isLoading = wasLoading;
        }
    }

    private static bool HasSameBands(QcyEqualizerState? state, IReadOnlyList<QcyEqualizerBand> bands) =>
        state is not null && state.Bands.SequenceEqual(bands.Select(QcyN65Equalizer.Clamp));

    private static List<SavedEqualizerBand> ToSavedBands(IEnumerable<QcyEqualizerBand> bands) =>
        bands.Select(band => new SavedEqualizerBand
        {
            Frequency = band.Frequency,
            Gain = band.Gain,
            Q = band.Q,
            Type = band.Type,
        }).ToList();

    private static List<QcyEqualizerBand> FromSavedBands(IEnumerable<SavedEqualizerBand> bands) =>
        bands.Select(band => QcyN65Equalizer.Clamp(new QcyEqualizerBand(band.Frequency, band.Gain, band.Q, band.Type)))
            .Take(QcyN65Equalizer.MaximumBands)
            .ToList();

    private void PersistEqualizerBand()
    {
        if (!_isSynchronizingDevice && SelectedEqualizerPreset != "Custom")
        {
            SelectedEqualizerPreset = "Custom";
        }

        Save();
    }

    private void PersistAndRun(Func<QcyDeviceClient, Task> action, string successMessage)
    {
        Save();
        RunWhenConnected(action, successMessage);
    }

    private void QueueNoiseControlChange()
    {
        if (!TryGetSelectedNoiseControl(out var requested) || !CanSendToDevice)
        {
            return;
        }

        var version = Interlocked.Increment(ref _noiseControlRequestVersion);
        _pendingNoiseControl = requested;
        _noiseControlCancellation?.Cancel();
        _noiseControlCancellation?.Dispose();
        _noiseControlCancellation = new CancellationTokenSource();
        _ = ApplyNoiseControlAsync(requested, version, _noiseControlCancellation.Token);
    }

    private async Task ApplyNoiseControlAsync(
        QcyNoiseControlState requested,
        long version,
        CancellationToken cancellationToken)
    {
        var client = _deviceClient;
        if (client is null || !client.State.IsConnected)
        {
            return;
        }

        try
        {
            SaveStatus = UiText.F("Applying {0}…", NoiseControlDisplayName(requested));
            await client.SetNoiseControlAsync(requested, cancellationToken);
            if (version != Volatile.Read(ref _noiseControlRequestVersion))
            {
                return;
            }

            if (client.State.NoiseControl != requested)
            {
                throw new InvalidOperationException(UiText.T("The final reading does not match the latest selection."));
            }

            _pendingNoiseControl = null;
            ApplyDeviceState(client.State);
            SaveStatus = UiText.F("{0} confirmed by the earbuds", NoiseControlDisplayName(requested));
        }
        catch (OperationCanceledException) when (version != Volatile.Read(ref _noiseControlRequestVersion))
        {
        }
        catch (Exception exception)
        {
            if (version != Volatile.Read(ref _noiseControlRequestVersion))
            {
                return;
            }

            _pendingNoiseControl = null;
            ApplyDeviceState(client.State);
            SaveStatus = UiText.F("Not confirmed by the earbuds: {0}", FriendlyError(exception));
        }
    }

    private async void BatteryRefreshTimer_Tick(
        Microsoft.UI.Dispatching.DispatcherQueueTimer sender,
        object args)
    {
        if (IsBusy)
        {
            return;
        }

        var client = _deviceClient;
        if (client?.State.IsConnected == true)
        {
            if (DateTimeOffset.UtcNow - _lastBatteryRefresh < TimeSpan.FromMinutes(1))
            {
                return;
            }

            try
            {
                await client.RefreshBatteryAsync();
                _lastBatteryRefresh = DateTimeOffset.UtcNow;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                BatteryStatus = UiText.T("Automatic reading failed; trying again shortly");
            }

            return;
        }

        await DiscoverDevicesAsync();
    }

    private void RunWhenConnected(Func<QcyDeviceClient, Task> action, string successMessage)
    {
        if (CanSendToDevice)
        {
            _ = RunDeviceActionAsync(action, successMessage);
        }
    }

    private bool CanSendToDevice =>
        !_isLoading && !_isSynchronizingDevice && _deviceClient?.State.IsConnected == true;

    private async Task RunDeviceActionAsync(Func<QcyDeviceClient, Task> action, string successMessage)
    {
        var client = _deviceClient;
        if (client is null || !client.State.IsConnected)
        {
            return;
        }

        try
        {
            SaveStatus = UiText.T("Sending to the earbuds…");
            await action(client);
            SaveStatus = successMessage;
        }
        catch (Exception exception)
        {
            SaveStatus = UiText.F("Not confirmed by the earbuds: {0}", FriendlyError(exception));
        }
    }

    private async Task SendCustomEqualizerAfterDelayAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(300, cancellationToken);
            await RunDeviceActionAsync(
                client => client.SetN65EqualizerAsync(GetCustomEqualizerBands(), cancellationToken),
                UiText.T("Custom equalizer confirmed by the earbuds"));
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task SendPromptVolumeAfterDelayAsync(double value, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(350, cancellationToken);
            await RunDeviceActionAsync(
                client => client.SetPromptVolumeAsync(value, cancellationToken),
                UiText.T("Prompt volume confirmed by the earbuds"));
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task<BluetoothDeviceInfo?> ConnectFirstAvailableAsync(
        IEnumerable<BluetoothDeviceInfo> candidates)
    {
        foreach (var candidate in candidates.DistinctBy(device =>
                     (device.BluetoothAddress, device.ControlAddress, device.OtherAddress)))
        {
            if (QcyDeviceModel.FromVendorId(candidate.VendorId) is not { } model)
            {
                continue;
            }

            try
            {
                ConnectionStatus = UiText.T("Connecting to the QCY control service");
                _connection = await _bluetoothTransport.ConnectAsync(candidate);
                ConnectionStatus = UiText.T("Reading settings and battery");
                _deviceClient = await QcyDeviceClient.CreateAsync(_connection, model);
                UseModel(model);
                _deviceClient.StateChanged += DeviceClient_StateChanged;
                return candidate;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                DiagnosticLog.Write("connection", exception.ToString());
                await DisconnectCoreAsync(updateStatus: false);
            }
        }

        return null;
    }

    private void UseModel(QcyDeviceModel model)
    {
        _model = model;
        ModelName = model.ShortName;
        IsN65Model = model == QcyDeviceModel.N65;
        var wasSynchronizing = _isSynchronizingDevice;
        _isSynchronizingDevice = true;
        try
        {
            // Replacing the list clears the ComboBox selection, so restore a valid one.
            var selected = SelectedEqualizerPreset;
            EqualizerPresets = [.. model.EqualizerPresets.Keys, "Custom"];
            SelectedEqualizerPreset = selected is not null && EqualizerPresets.Contains(selected)
                ? selected
                : "Default";
        }
        finally
        {
            _isSynchronizingDevice = wasSynchronizing;
        }
    }

    private static ushort? RememberedVendorId(DeviceProfile profile) =>
        // Profiles written before other models were supported can only belong to an N70.
        profile.KnownVendorId ??
        (profile.KnownBluetoothAddress ?? profile.KnownControlAddress ?? profile.KnownOtherAddress) switch
        {
            null => null,
            _ => QcyUuids.N70BlackVendorId,
        };

    private void UpdateNoiseLevel(QcyNoiseControlState state)
    {
        var wasSynchronizing = _isSynchronizingDevice;
        _isSynchronizingDevice = true;
        try
        {
            NoiseLevelSupported = _model.SupportsNoiseLevels && state.MaximumLevel > 0;
            if (NoiseLevelSupported)
            {
                NoiseLevelMinimum = state.MinimumLevel;
                NoiseLevelMaximum = state.MaximumLevel;
                NoiseLevel = state.NoiseValue;
            }
        }
        finally
        {
            _isSynchronizingDevice = wasSynchronizing;
        }
    }

    private void ResetNoiseLevel()
    {
        if (SelectedNoiseMode is not null && SelectedNoiseCancellationMode is not null)
        {
            UpdateNoiseLevel(QcyNoiseControlState.Create(
                ToNoiseMode(SelectedNoiseMode),
                _model.CancellationModes.GetValueOrDefault(
                    SelectedNoiseCancellationMode,
                    QcyNoiseCancellationMode.Adaptive)));
        }
    }

    private BluetoothDeviceInfo? CreateRememberedDevice(DeviceProfile profile)
    {
        var primaryAddress = profile.KnownBluetoothAddress ??
            profile.KnownControlAddress ??
            profile.KnownOtherAddress;
        return primaryAddress is null
            ? null
            : new BluetoothDeviceInfo(
                QcyAdvertisement.FormatAddress(primaryAddress.Value),
                DeviceName,
                primaryAddress.Value,
                profile.KnownControlAddress,
                profile.KnownOtherAddress,
                RememberedVendorId(profile)!.Value,
                short.MinValue,
                0,
                0,
                0,
                false,
                false,
                false,
                DateTimeOffset.UtcNow);
    }

    private void RememberDevice(BluetoothDeviceInfo device)
    {
        if (_knownVendorId is { } previous &&
            QcyDeviceModel.FromVendorId(previous) != QcyDeviceModel.FromVendorId(device.VendorId))
        {
            // Do not try the previous model's addresses while expecting this one.
            _knownControlAddress = null;
            _knownOtherAddress = null;
        }

        _knownVendorId = device.VendorId;
        if (device.BluetoothAddress != 0)
        {
            _knownBluetoothAddress = device.BluetoothAddress;
        }

        _knownControlAddress = device.ControlAddress ?? _knownControlAddress;
        _knownOtherAddress = device.OtherAddress ?? _knownOtherAddress;
    }

    private async Task DisconnectCoreAsync(bool updateStatus)
    {
        _promptVolumeDebounce?.Cancel();
        _balanceDebounce?.Cancel();
        _noiseLevelDebounce?.Cancel();
        _customEqualizerDebounce?.Cancel();
        _noiseControlCancellation?.Cancel();
        _pendingNoiseControl = null;
        if (_deviceClient is not null)
        {
            _deviceClient.StateChanged -= DeviceClient_StateChanged;
            await _deviceClient.DisposeAsync();
        }
        else if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        _deviceClient = null;
        _connection = null;
        IsDeviceConnected = false;
        WearDetectionSupported = false;
        EqualizerSupported = false;
        EqualizerPresetsSupported = false;
        EqualizerCapabilityStatus = UiText.T("Availability checked on connection");
        KeyFunctionsSupported = false;
        BalanceSupported = false;
        FindEarbudsSupported = false;
        if (updateStatus)
        {
            ConnectionStatus = UiText.T("Control disconnected");
            DiscoveryStatus = UiText.T("Control connection closed");
        }
    }

    private void LoadProfile()
    {
        var profile = _profileStore.Load();
        if (profile is null)
        {
            Save();
            return;
        }

        _isLoading = true;
        try
        {
            _knownBluetoothAddress = profile.KnownBluetoothAddress;
            _knownControlAddress = profile.KnownControlAddress;
            _knownOtherAddress = profile.KnownOtherAddress;
            _knownVendorId = RememberedVendorId(profile);
            if (_knownVendorId is { } vendorId && QcyDeviceModel.FromVendorId(vendorId) is { } model)
            {
                UseModel(model);
            }

            NoiseLevel = profile.NoiseLevel;
            Balance = profile.Balance;
            LeftSingleTap = profile.LeftSingleTap;
            RightSingleTap = profile.RightSingleTap;
            LeftTripleTap = profile.LeftTripleTap;
            RightTripleTap = profile.RightTripleTap;
            SelectedNoiseMode = profile.SelectedNoiseMode;
            SelectedNoiseCancellationMode = profile.SelectedNoiseCancellationMode;
            SelectedEqualizerPreset = profile.SelectedEqualizerPreset;
            WearDetection = profile.WearDetection;
            LdacEnabled = profile.LdacEnabled;
            MultipointEnabled = profile.MultipointEnabled;
            GameModeEnabled = profile.GameModeEnabled;
            WindReductionEnabled = profile.WindReductionEnabled;
            SleepModeEnabled = profile.SleepModeEnabled;
            AutoApplyEnabled = profile.AutoApplyEnabled;
            PromptVolume = profile.PromptVolume;
            DynamicEqualizerEnabled = profile.DynamicEqualizerEnabled;
            _savedEqualizerCurves = profile.N65EqualizerCurves;
            RefreshSavedEqualizerCurves(null);
            var customBands = FromSavedBands(profile.N65CustomBands);
            LoadCustomEqualizerBands(customBands.Count > 0 ? customBands : QcyN65Equalizer.FactoryTuning.Bands);
            foreach (var gesture in N65Gestures)
            {
                gesture.Action = profile.N65Gestures.GetValueOrDefault(gesture.Name);
            }
            EqBand1 = profile.EqBands.ElementAtOrDefault(0);
            EqBand2 = profile.EqBands.ElementAtOrDefault(1);
            EqBand3 = profile.EqBands.ElementAtOrDefault(2);
            EqBand4 = profile.EqBands.ElementAtOrDefault(3);
            EqBand5 = profile.EqBands.ElementAtOrDefault(4);
            EqBand6 = profile.EqBands.ElementAtOrDefault(5);
            EqBand7 = profile.EqBands.ElementAtOrDefault(6);
            EqBand8 = profile.EqBands.ElementAtOrDefault(7);
            EqBand9 = profile.EqBands.ElementAtOrDefault(8);
            EqBand10 = profile.EqBands.ElementAtOrDefault(9);
            LeftDoubleTap = profile.LeftDoubleTap;
            RightDoubleTap = profile.RightDoubleTap;
            LeftLongPress = profile.LeftLongPress;
            RightLongPress = profile.RightLongPress;
            DisconnectTimeout = profile.DisconnectTimeout;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void LoadStartupSetting()
    {
        _isUpdatingStartupSetting = true;
        try
        {
            RunAtStartupEnabled = _windowsStartupService.IsEnabled;
            StartupStatus = RunAtStartupEnabled
                ? UiText.T("Will start in the background, in the notification area only.")
                : UiText.T("Opens in the background, in the notification area only.");
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or InvalidOperationException)
        {
            RunAtStartupEnabled = false;
            StartupStatus = UiText.T("Could not read the startup setting.");
        }
        finally
        {
            _isUpdatingStartupSetting = false;
        }
    }

    private void Save()
    {
        if (_isLoading || _isSynchronizingDevice)
        {
            return;
        }

        _profileStore.Save(CreateProfile());
    }

    private DeviceProfile CreateProfile() => new()
    {
        KnownBluetoothAddress = _knownBluetoothAddress,
        KnownControlAddress = _knownControlAddress,
        KnownOtherAddress = _knownOtherAddress,
        KnownVendorId = _knownVendorId,
        NoiseLevel = NoiseLevel,
        Balance = Balance,
        LeftSingleTap = LeftSingleTap,
        RightSingleTap = RightSingleTap,
        LeftTripleTap = LeftTripleTap,
        RightTripleTap = RightTripleTap,
        SelectedNoiseMode = SelectedNoiseMode,
        SelectedNoiseCancellationMode = SelectedNoiseCancellationMode,
        SelectedEqualizerPreset = SelectedEqualizerPreset,
        WearDetection = WearDetection,
        LdacEnabled = LdacEnabled,
        MultipointEnabled = MultipointEnabled,
        GameModeEnabled = GameModeEnabled,
        WindReductionEnabled = WindReductionEnabled,
        SleepModeEnabled = SleepModeEnabled,
        AutoApplyEnabled = AutoApplyEnabled,
        PromptVolume = PromptVolume,
        DynamicEqualizerEnabled = DynamicEqualizerEnabled,
        N65CustomBands = ToSavedBands(GetCustomEqualizerBands()),
        N65EqualizerCurves = _savedEqualizerCurves,
        N65Gestures = N65Gestures
            .Where(gesture => gesture.Action is not null)
            .ToDictionary(gesture => gesture.Name, gesture => gesture.Action!),
        EqBands = GetEqualizerBands(),
        LeftDoubleTap = LeftDoubleTap,
        RightDoubleTap = RightDoubleTap,
        LeftLongPress = LeftLongPress,
        RightLongPress = RightLongPress,
        DisconnectTimeout = DisconnectTimeout,
    };

    private double[] GetEqualizerBands() =>
        [EqBand1, EqBand2, EqBand3, EqBand4, EqBand5, EqBand6, EqBand7, EqBand8, EqBand9, EqBand10];

    private void UpdateBatteryDisplays()
    {
        if (_isAggregateBatteryReading)
        {
            LeftBatteryDisplay = $"{LeftBattery:F0}%*";
            RightBatteryDisplay = $"{RightBattery:F0}%*";
            CaseBatteryDisplay = "—";
            return;
        }

        LeftBatteryDisplay = IsDeviceConnected || LeftBattery > 0 ? $"{LeftBattery:F0}%" : "—";
        RightBatteryDisplay = IsDeviceConnected || RightBattery > 0 ? $"{RightBattery:F0}%" : "—";
        CaseBatteryDisplay = IsDeviceConnected || CaseBattery > 0 ? $"{CaseBattery:F0}%" : "—";
    }

    private bool HasBatteryReading => LeftBattery > 0 || RightBattery > 0 || CaseBattery > 0;

    private static Dictionary<byte, byte> BuildKeyFunctionMap(
        DeviceProfile profile,
        IReadOnlyDictionary<byte, byte> current)
    {
        var mappings = new Dictionary<byte, byte>(current);
        foreach (var (key, action) in new (byte, string)[]
        {
            (0x01, profile.LeftSingleTap),
            (0x02, profile.RightSingleTap),
            (0x03, profile.LeftDoubleTap),
            (0x04, profile.RightDoubleTap),
            (0x05, profile.LeftTripleTap),
            (0x06, profile.RightTripleTap),
            (0x09, profile.LeftLongPress),
            (0x0A, profile.RightLongPress),
        })
        {
            // Only touch gestures the earbuds reported, and keep functions this app cannot name:
            // they are displayed as "No action" but must survive edits to other gestures.
            if (current.TryGetValue(key, out var existing) &&
                action is not null && action != FromTouchAction(existing))
            {
                mappings[key] = TouchActionIds[action];
            }
        }

        return mappings;
    }

    private static QcyNoiseMode ToNoiseMode(string value) => value switch
    {
        "Transparency" => QcyNoiseMode.Transparency,
        "Normal" => QcyNoiseMode.Normal,
        _ => QcyNoiseMode.NoiseCancellation,
    };

    private QcyNoiseControlState ToNoiseControl(string mode, string cancellationMode, double level)
    {
        var state = QcyNoiseControlState.Create(
            ToNoiseMode(mode),
            IsN65Model // It has a single cancellation mode, reported as adaptive.
                ? QcyNoiseCancellationMode.Adaptive
                : _model.CancellationModes.GetValueOrDefault(
                    cancellationMode,
                    QcyNoiseCancellationMode.Adaptive));
        return _model.SupportsNoiseLevels ? state.WithLevel((byte)Math.Round(level)) : state;
    }

    private bool TryGetSelectedNoiseControl(out QcyNoiseControlState state)
    {
        if (SelectedNoiseMode is null || !NoiseModes.Contains(SelectedNoiseMode, StringComparer.Ordinal) ||
            SelectedNoiseCancellationMode is null ||
            !_model.CancellationModes.ContainsKey(SelectedNoiseCancellationMode))
        {
            state = null!;
            return false;
        }

        state = ToNoiseControl(SelectedNoiseMode, SelectedNoiseCancellationMode, NoiseLevel);
        return true;
    }

    private string FromNoiseCancellationMode(QcyNoiseCancellationMode value) =>
        _model.CancellationModes.First(pair => pair.Value == value).Key;

    private string NoiseControlDisplayName(QcyNoiseControlState state) => UiText.T(
        state.Mode == QcyNoiseMode.NoiseCancellation && state.CancellationMode.HasValue
            ? FromNoiseCancellationMode(state.CancellationMode.Value)
            : FromNoiseMode(state.Mode));

    private static string FromNoiseMode(QcyNoiseMode value) => value switch
    {
        QcyNoiseMode.Transparency => "Transparency",
        QcyNoiseMode.Normal => "Normal",
        _ => "Noise cancellation",
    };

    private ushort ToAutoPowerOffMinutes(string value) => value switch
    {
        "5 minutes" => 5,
        "15 minutes" => 15,
        "30 minutes" => 30,
        "1 hour" => 60,
        "90 minutes" => 90,
        "2 hours" => 120,
        _ => _model.NeverPowerOffMinutes,
    };

    private static string? FromAutoPowerOffMinutes(ushort value) => value switch
    {
        5 => "5 minutes",
        15 => "15 minutes",
        30 => "30 minutes",
        60 => "1 hour",
        90 => "90 minutes",
        120 => "2 hours",
        0 or >= 50000 => "Never",
        _ => null,
    };

    private static string FromTouchAction(byte id) =>
        TouchActionIds.FirstOrDefault(pair => pair.Value == id).Key ?? "No action";

    private static string FriendlyError(Exception exception) => exception switch
    {
        UnauthorizedAccessException => UiText.T("Windows blocked Bluetooth access for the app."),
        OperationCanceledException => UiText.T("Bluetooth operation canceled."),
        _ => exception.Message,
    };
}
