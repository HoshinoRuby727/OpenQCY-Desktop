namespace OpenQCY_Desktop.Protocol;

/// <summary>
/// Facts that differ between supported models and cannot be discovered from the device itself.
/// Everything the earbuds do report (for example which gestures exist) stays capability-driven.
/// </summary>
public sealed record QcyDeviceModel(
    string Name,
    string ShortName,
    IReadOnlyDictionary<string, byte> EqualizerPresets,
    ushort NeverPowerOffMinutes,
    bool SupportsPresetCommand,
    bool SupportsNoiseLevels,
    bool SupportsBalance,
    bool SupportsFindEarbuds)
{
    private static readonly IReadOnlyDictionary<string, QcyNoiseCancellationMode> StandardCancellationModes =
        new Dictionary<string, QcyNoiseCancellationMode>(StringComparer.Ordinal)
        {
            ["Adaptive"] = QcyNoiseCancellationMode.Adaptive,
            ["Indoor"] = QcyNoiseCancellationMode.Indoor,
            ["Commuting"] = QcyNoiseCancellationMode.Commuting,
            ["Noisy environment"] = QcyNoiseCancellationMode.Noisy,
            ["Anti-wind"] = QcyNoiseCancellationMode.AntiWind,
        };

    /// <summary>What each cancellation scene is called on this model.</summary>
    public IReadOnlyDictionary<string, QcyNoiseCancellationMode> CancellationModes { get; init; } =
        StandardCancellationModes;

    public static readonly QcyDeviceModel N70 = new(
        "QCY MeloBuds N70",
        "N70",
        new Dictionary<string, byte>(StringComparer.Ordinal)
        {
            ["Spatial audio"] = 0,
            ["Default"] = 1,
            ["Soft stage"] = 2,
            ["Pop"] = 3,
            ["Bass boost"] = 4,
            ["Rock"] = 5,
            ["Soft"] = 6,
            ["Classical"] = 7,
        },
        NeverPowerOffMinutes: ushort.MaxValue,
        SupportsPresetCommand: false,
        SupportsNoiseLevels: false,
        SupportsBalance: false,
        SupportsFindEarbuds: false);

    public static readonly QcyDeviceModel MeloBudsPro = new(
        "QCY MeloBuds Pro",
        "MeloBuds Pro",
        new Dictionary<string, byte>(StringComparer.Ordinal)
        {
            ["Spatial audio"] = 0,
            ["Default"] = 1,
            ["Pop"] = 2,
            ["Bass boost"] = 3,
            ["Rock"] = 4,
            ["Soft"] = 5,
            ["Classical"] = 6,
        },
        NeverPowerOffMinutes: 50000,
        SupportsPresetCommand: true,
        SupportsNoiseLevels: true,
        SupportsBalance: true,
        SupportsFindEarbuds: true);

    /// <summary>
    /// The N65 frames its commands as Jieli RCSP packets on service A002 and gives several of them
    /// a different layout, so the client and the interface treat it as its own dialect.
    /// </summary>
    public static readonly QcyDeviceModel N65 = new(
        "QCY MeloBuds N65",
        "N65",
        QcyN65Equalizer.Presets.ToDictionary(preset => preset.Name, preset => preset.Id, StringComparer.Ordinal),
        NeverPowerOffMinutes: ushort.MaxValue,
        SupportsPresetCommand: true,
        SupportsNoiseLevels: false,
        SupportsBalance: true,
        SupportsFindEarbuds: false);

    /// <summary>
    /// The N30 also uses Jieli framing, but over classic RFCOMM or BLE and with the N70 commands inside.
    /// No way to select its presets is known, so only the custom curve is offered.
    /// </summary>
    public static readonly QcyDeviceModel N30 = N70 with
    {
        Name = "QCY MeloBuds N30",
        ShortName = "N30",
        EqualizerPresets = MeloBudsPro.EqualizerPresets,
        CancellationModes = new Dictionary<string, QcyNoiseCancellationMode>(StandardCancellationModes)
        {
            // The official catalog numbers these two scenes the other way around on the N30.
            ["Indoor"] = QcyNoiseCancellationMode.Noisy,
            ["Noisy environment"] = QcyNoiseCancellationMode.Indoor,
        },
    };

    /// <summary>The N60 shares the N70's service and commands; one preset has a different name.</summary>
    public static readonly QcyDeviceModel N60 = N70 with
    {
        Name = "QCY MeloBuds N60",
        ShortName = "N60",
        EqualizerPresets = N70.EqualizerPresets.ToDictionary(
            pair => pair.Key == "Soft stage" ? "Superior quality" : pair.Key,
            pair => pair.Value,
            StringComparer.Ordinal),
    };

    public static IReadOnlyList<QcyDeviceModel> All { get; } = [N70, MeloBudsPro, N65, N60, N30];

    /// <summary>
    /// Vendor ID for a device that is known only by name, or null when the name is not conclusive.
    /// The MeloBuds Pro is left out on purpose; see <see cref="FromVendorId"/>.
    /// </summary>
    public static ushort? VendorIdFromName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || !(Has("QCY") || Has("MeloBuds")))
        {
            return null;
        }

        return Has("N70") ? QcyUuids.N70BlackVendorId
            : Has("N60") ? QcyUuids.N60VendorId
            : Has("N65") ? QcyUuids.N65VendorId
            : Has("N30") || Has("HT16") ? QcyUuids.N30VendorId
            : null;

        bool Has(string part) => name.Contains(part, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Resolves by vendor ID only. QCY sells a second, incompatible "MeloBuds Pro" (vendor 36978,
    /// six-band EQ and different opcodes), so the product name is not a safe identifier.
    /// </summary>
    public static QcyDeviceModel? FromVendorId(ushort vendorId) => vendorId switch
    {
        QcyUuids.N70BlackVendorId or QcyUuids.N70AlternateVendorId => N70,
        QcyUuids.N60VendorId or QcyUuids.N60AlternateVendorId => N60,
        QcyUuids.MeloBudsProVendorId => MeloBudsPro,
        QcyUuids.N65VendorId => N65,
        QcyUuids.N30VendorId or QcyUuids.N30AlternateVendorId => N30,
        _ => null,
    };
}
