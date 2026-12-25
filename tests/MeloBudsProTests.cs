using OpenQCY_Desktop.Protocol;

namespace OpenQCY.Desktop.Tests;

[TestClass]
public sealed class MeloBudsProTests
{
    [TestMethod]
    public void AdvertisementResolvesModelBatteryAndControlAddress()
    {
        // Captured from a MeloBuds Pro; the device-specific address bytes are replaced.
        var data = Convert.FromHexString("4D4A94006E64640013712211443366550122114433887700");

        var advertisement = QcyAdvertisement.Parse(data);

        Assert.IsNotNull(advertisement);
        Assert.AreEqual(QcyUuids.MeloBudsProVendorId, advertisement.VendorId);
        Assert.AreSame(QcyDeviceModel.MeloBudsPro, QcyDeviceModel.FromVendorId(advertisement.VendorId));
        Assert.AreEqual((byte)100, advertisement.LeftBattery);
        Assert.AreEqual((byte)100, advertisement.RightBattery);
        Assert.AreEqual((byte)0, advertisement.CaseBattery);
    }

    [TestMethod]
    public void IncompatibleProductWithTheSameNameIsRejected()
    {
        Assert.IsFalse(QcyUuids.IsSupported(36978));
        Assert.IsFalse(QcyUuids.IsSupported(0));
    }

    [TestMethod]
    public void PresetOrderDiffersFromN70()
    {
        Assert.AreEqual((byte)2, QcyDeviceModel.MeloBudsPro.EqualizerPresets["Pop"]);
        Assert.AreEqual((byte)3, QcyDeviceModel.N70.EqualizerPresets["Pop"]);
        Assert.IsFalse(QcyDeviceModel.MeloBudsPro.EqualizerPresets.ContainsKey("Soft stage"));
    }

    [TestMethod]
    public void MergedModelsUseTheirOwnLabels()
    {
        Assert.AreEqual((byte)2, QcyDeviceModel.N60.EqualizerPresets["Superior quality"]);
        Assert.IsFalse(QcyDeviceModel.N60.EqualizerPresets.ContainsKey("Soft stage"));
        Assert.AreEqual((byte)2, QcyDeviceModel.N30.EqualizerPresets["Pop"]);
        Assert.AreEqual(QcyNoiseCancellationMode.Indoor, QcyDeviceModel.N30.CancellationModes["Noisy environment"]);
        foreach (var model in QcyDeviceModel.All)
        {
            Assert.HasCount(5, model.CancellationModes.Values.Distinct().ToArray(), model.Name);
        }
    }

    [TestMethod]
    public void NewCommandsUseDocumentedFraming()
    {
        CollectionAssert.AreEqual(Convert.FromHexString("FF052203030000"), QcyCommands.SelectEqualizerPreset(3));
        CollectionAssert.AreEqual(Convert.FromHexString("FF03160132"), QcyCommands.SetBalance(50));
        CollectionAssert.AreEqual(Convert.FromHexString("FF03160164"), QcyCommands.SetBalance(200));
        CollectionAssert.AreEqual(Convert.FromHexString("FF03050101"), QcyCommands.SetFindEarbuds(true));
        CollectionAssert.AreEqual(Convert.FromHexString("FF03050100"), QcyCommands.SetFindEarbuds(false));
        CollectionAssert.AreEqual(
            Convert.FromHexString("FF06140450C30000"),
            QcyCommands.SetAutoPowerOff(QcyDeviceModel.MeloBudsPro.NeverPowerOffMinutes));
    }

    [TestMethod]
    public void NoiseLevelsStayInsideTheRangeOfEachScene()
    {
        var transparency = QcyNoiseControlState.Create(QcyNoiseMode.Transparency);
        var indoor = QcyNoiseControlState.Create(QcyNoiseMode.NoiseCancellation, QcyNoiseCancellationMode.Indoor);
        var adaptive = QcyNoiseControlState.Create(QcyNoiseMode.NoiseCancellation);

        CollectionAssert.AreEqual(new byte[] { 3, 1, 6 }, transparency.WithLevel(9).ToParameters());
        CollectionAssert.AreEqual(new byte[] { 3, 1, 1 }, transparency.WithLevel(0).ToParameters());
        CollectionAssert.AreEqual(new byte[] { 1, 1, 0 }, indoor.WithLevel(0).ToParameters());
        Assert.AreEqual(adaptive, adaptive.WithLevel(2));
    }
}
