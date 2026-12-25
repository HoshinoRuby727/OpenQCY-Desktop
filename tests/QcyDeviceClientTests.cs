using OpenQCY_Desktop.Bluetooth;
using OpenQCY_Desktop.Device;
using OpenQCY_Desktop.Protocol;

namespace OpenQCY.Desktop.Tests;

/// <summary>Runs the real client against simulated earbuds, one per protocol family.</summary>
[TestClass]
public sealed class QcyDeviceClientTests
{
    [TestMethod]
    public async Task MeloBudsProReadsAndConfirmsThroughTheStandardChannel()
    {
        var earbuds = new FakeEarbuds(QcyUuids.MainService, jieli: false);
        await using var client = await QcyDeviceClient.CreateAsync(earbuds, QcyDeviceModel.MeloBudsPro);

        Assert.AreEqual((byte)50, client.State.Balance);
        await client.SetBalanceAsync(40);
        await client.SetNoiseControlAsync(QcyNoiseControlState.Create(QcyNoiseMode.Transparency));
        await client.SetEqualizerPresetAsync(3);

        Assert.AreEqual((byte)40, client.State.Balance);
        Assert.AreEqual(QcyNoiseMode.Transparency, client.State.NoiseMode);
        Assert.AreEqual((byte)3, client.State.EqualizerPreset);
    }

    [TestMethod]
    public async Task N65UsesItsOwnCommands()
    {
        var earbuds = new FakeEarbuds(QcyUuids.JieliService, jieli: true);
        await using var client = await QcyDeviceClient.CreateAsync(earbuds, QcyDeviceModel.N65);

        await client.SetNoiseControlAsync(QcyNoiseControlState.Create(QcyNoiseMode.Transparency));
        await client.SetBalanceAsync(40);
        await client.SetGameModeAsync(true);
        await client.SetN65KeyFunctionAsync(0x01, 0x05);

        Assert.AreEqual(QcyProtocolVariant.Jieli, client.State.ProtocolVariant);
        Assert.AreEqual(QcyNoiseMode.Transparency, client.State.NoiseMode);
        Assert.AreEqual((byte)40, client.State.Balance);
        Assert.IsTrue(client.State.GameModeEnabled);
        Assert.AreEqual((byte)0x05, client.State.KeyFunctions[0x01]);
        Assert.IsTrue(earbuds.Written.Contains(0x4A));
        Assert.IsFalse(earbuds.Written.Contains(0x09));
    }

    [TestMethod]
    public async Task N30UsesStandardCommandsOverAByteStream()
    {
        // One byte per notification is the worst case for a serial port.
        var earbuds = new FakeEarbuds(QcyUuids.SppService, jieli: true) { ChunkSize = 1 };
        await using var client = await QcyDeviceClient.CreateAsync(earbuds, QcyDeviceModel.N30);

        await client.SetNoiseControlAsync(QcyNoiseControlState.Create(QcyNoiseMode.Normal));
        await client.SetGameModeAsync(true);

        Assert.AreEqual((byte)20, client.State.Battery.Left);
        Assert.AreEqual("2.0.0.3", client.State.FirmwareVersion);
        Assert.AreEqual(QcyNoiseMode.Normal, client.State.NoiseMode);
        Assert.IsTrue(client.State.GameModeEnabled);
        Assert.IsTrue(earbuds.Written.Contains(0x09));
        Assert.IsFalse(earbuds.Written.Contains(0x4A));
    }

    [TestMethod]
    public async Task UnsupportedReadsDoNotPreventTheConnection()
    {
        var earbuds = new FakeEarbuds(QcyUuids.JieliService, jieli: true);
        earbuds.Refused.UnionWith([0x2C, 0x06, 0x24, 0x10]);
        await using var client = await QcyDeviceClient.CreateAsync(earbuds, QcyDeviceModel.N30);

        Assert.IsTrue(client.State.IsConnected);
        Assert.IsNull(client.State.MultipointEnabled);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => client.SetMultipointAsync(true));
    }

    private sealed class FakeEarbuds(Guid service, bool jieli) : IBluetoothDeviceConnection
    {
        private readonly Dictionary<byte, byte[]> _values = new()
        {
            [0x06] = [0x02],
            [0x09] = [0x02],
            [0x10] = [0x02],
            [0x14] = [0x3C, 0x00, 0x00, 0x00],
            [0x16] = [50],
            [0x17] = [0x01, 0x05, 0x00],
            [0x1D] = [50, 100],
            [0x22] = [0x01, 0x00, 0x00],
            [0x23] = [0x02],
            [0x24] = [0x02],
            [0x27] = [0x00],
            [0x2A] = [0x02],
            [0x2B] = [0x01, 0x06, 0x02, 0x05],
            [0x2C] = [0x02, 0x01, 0x01],
            [0x2F] = [20, 30, 0],
            [0x30] = [2, 0, 0, 3],
            [0x4A] = [0x00, 0x00],
        };

        private readonly Guid _notification = jieli ? QcyUuids.JieliNotification : QcyUuids.Notification;

        public HashSet<byte> Written { get; } = [];
        public HashSet<byte> Refused { get; } = [];
        public int ChunkSize { get; init; } = int.MaxValue;

        public string Name => "Simulated earbuds";
        public ulong BluetoothAddress => 1;
        public Guid ServiceUuid => service;
        public bool IsConnected => true;
        public IReadOnlyCollection<GattCharacteristicInfo> Characteristics { get; } =
        [
            new(jieli ? QcyUuids.JieliCommand : QcyUuids.Command, false, true, false),
            new(jieli ? QcyUuids.JieliNotification : QcyUuids.Notification, false, false, true),
        ];

        public event EventHandler? Disconnected { add { } remove { } }
        public event EventHandler<GattValueChangedEventArgs>? ValueChanged;

        public Task<byte[]> ReadAsync(Guid characteristicUuid, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task SubscribeAsync(Guid characteristicUuid, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task WriteAsync(
            Guid characteristicUuid,
            ReadOnlyMemory<byte> value,
            CancellationToken cancellationToken = default)
        {
            var data = value.ToArray();
            if (!jieli)
            {
                var command = QcyPacket.Parse(data).Single();
                var opcode = Apply(command);
                Send(QcyPacket.Pack(opcode, _values[opcode]));
                return Task.CompletedTask;
            }

            var frame = new JieliRcspParser().Feed(data).Single();
            if (frame.Opcode != JieliRcspPacket.Custom)
            {
                Send(JieliRcspPacket.PackAnswer(frame.Opcode, frame.Sn));
                return Task.CompletedTask;
            }

            var request = JieliRcspPacket.ExtractCommands(frame).Single();
            var target = request.Opcode == 0xFE ? request.Parameters[0] : request.Opcode;
            if (Refused.Contains(target))
            {
                Send(JieliRcspPacket.PackAnswer(frame.Opcode, frame.Sn, status: 1));
                return Task.CompletedTask;
            }

            Apply(request);
            byte[] payload = request.Opcode == 0xFE
                ? [target, (byte)_values[target].Length, .. _values[target]]
                : [];
            Send(new JieliRcspFrame(false, false, frame.Opcode, frame.Sn, 0, payload).ToBytes());

            if (request.Opcode == 0x17)
            {
                // The new noise mode is pushed separately, as the N65 does.
                Send(new JieliRcspFrame(true, false, frame.Opcode, 0, 0, [0x17, 3, .. _values[0x17]]).ToBytes());
            }

            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private byte Apply(QcyCommand command)
        {
            if (command.Opcode == 0xFE)
            {
                return command.Parameters[0];
            }

            Written.Add(command.Opcode);
            _values[command.Opcode] = command.Parameters;
            return command.Opcode;
        }

        private void Send(byte[] data)
        {
            foreach (var chunk in data.Chunk(Math.Min(ChunkSize, data.Length)))
            {
                ValueChanged?.Invoke(this, new GattValueChangedEventArgs(_notification, chunk));
            }
        }
    }
}
