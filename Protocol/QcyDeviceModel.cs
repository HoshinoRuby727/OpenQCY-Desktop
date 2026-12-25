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
    /// Resolves by vendor ID only. QCY sells a second, incompatible "MeloBuds Pro" (vendor 36978,
    /// six-band EQ and different opcodes), so the product name is not a safe identifier.
    /// </summary>
    public static QcyDeviceModel? FromVendorId(ushort vendorId) => vendorId switch
    {
        QcyUuids.N70BlackVendorId or QcyUuids.N70AlternateVendorId => N70,
        QcyUuids.MeloBudsProVendorId => MeloBudsPro,
        _ => null,
    };
}
