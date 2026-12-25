using System.Buffers.Binary;
using OpenQCY_Desktop.Bluetooth;
using OpenQCY_Desktop.Protocol;

namespace OpenQCY_Desktop.Device;

public sealed class QcyDeviceClient : IAsyncDisposable
{
    private static readonly TimeSpan ResponseTimeout = TimeSpan.FromSeconds(2.5);
    private static readonly TimeSpan PushTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan NoiseTransition = TimeSpan.FromSeconds(3);

    // Opcodes that mean something else, or nothing, on the N65. The N65 pushes some of them with other meanings (0x10).
    private static readonly HashSet<byte> StandardOnlyOpcodes = [0x06, 0x09, 0x10, 0x14, 0x1D, 0x24, 0x2A, 0x2C];

    private readonly IBluetoothDeviceConnection _connection;
    private readonly SemaphoreSlim _commandLock = new(1, 1);
    private readonly object _stateLock = new();
    private readonly Dictionary<byte, TaskCompletionSource<byte[]>> _pendingResponses = [];
    private readonly Dictionary<byte, TaskCompletionSource<byte>> _pendingAcknowledgements = [];
    // Framing and dialect are separate: other Jieli models keep the standard commands.
    private readonly bool _isJieli;
    private readonly bool _isN65;
    private readonly bool _isN30;
    private readonly JieliRcspParser _n30Parser = new();
    private readonly Guid _commandUuid;
    private readonly Guid _notificationUuid;
    private byte _sequence;
    private DateTimeOffset _lastNoiseChange = DateTimeOffset.MinValue;
    private bool _disposed;

    private QcyDeviceClient(IBluetoothDeviceConnection connection, QcyDeviceModel model)
    {
        _connection = connection;
        Model = model;
        _isJieli = connection.ServiceUuid == QcyUuids.JieliService || connection.ServiceUuid == QcyUuids.SppService;
        _isN65 = model == QcyDeviceModel.N65;
        _isN30 = _isJieli && model == QcyDeviceModel.N30;
        _commandUuid = _isJieli ? QcyUuids.JieliCommand : QcyUuids.Command;
        _notificationUuid = _isJieli ? QcyUuids.JieliNotification : QcyUuids.Notification;
        State = new QcyDeviceState
        {
            IsConnected = connection.IsConnected,
            DeviceName = model.Name,
            ProtocolVariant = _isJieli ? QcyProtocolVariant.Jieli : QcyProtocolVariant.Standard,
        };

        _connection.ValueChanged += Connection_ValueChanged;
        _connection.Disconnected += Connection_Disconnected;
    }

    public QcyDeviceModel Model { get; }

    public QcyDeviceState State { get; private set; }

    public event EventHandler<QcyDeviceState>? StateChanged;
    public event EventHandler<string>? ProtocolTrace;

    public static async Task<QcyDeviceClient> CreateAsync(
        IBluetoothDeviceConnection connection,
        QcyDeviceModel model,
        Action<string>? trace = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(model);
        var client = new QcyDeviceClient(connection, model);
        if (trace is not null)
        {
            client.ProtocolTrace += (_, line) => trace(line);
        }

        try
        {
            await client.InitializeAsync(cancellationToken);
            return client;
        }
        catch
        {
            await client.DisposeAsync();
            throw;
        }
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (_isN65)
        {
            foreach (var opcode in new byte[]
            {
                0x30, 0x2F, 0x17, 0x22, 0x23, 0x4A, 0x27, 0x16, 0x2B,
            })
            {
                await QueryAsync(opcode, cancellationToken);
            }

            return;
        }

        await ReadDirectCharacteristicsAsync(cancellationToken);
        if (_isN30)
        {
            await SendN30NativeAsync(sequence => JieliRcspPacket.PackTargetInfo(sequence, 0x20), cancellationToken);
        }

        await QueryAsync(0x2C, cancellationToken);
        if (State.WearDetectionProtocol == QcyWearDetectionProtocol.Unknown)
        {
            await QueryAsync(0x06, cancellationToken);
        }

        foreach (var opcode in new byte[]
        {
            0x17, 0x09, 0x10, 0x23, 0x24, 0x2A, 0x1D, 0x14,
        })
        {
            await QueryAsync(opcode, cancellationToken);
        }

        if (Model.SupportsBalance)
        {
            await QueryAsync(QcyCommands.BalanceOpcode, cancellationToken);
        }

        if (State.Battery.Left is null)
        {
            await QueryAsync(0x2F, cancellationToken);
        }

        if (State.FirmwareVersion is null)
        {
            await QueryAsync(0x30, cancellationToken);
        }

        if (!_connection.Characteristics.Any(info => info.Uuid == QcyUuids.Equalizer))
        {
            await QueryAsync(0x22, cancellationToken);
        }

        if (State.KeyFunctions.Count == 0)
        {
            await QueryAsync(0x2B, cancellationToken);
        }
    }

    public async Task SetWearDetectionAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        byte opcode;
        byte[] packet;
        var state = State;

        if (state.WearDetectionProtocol == QcyWearDetectionProtocol.WearingDetection &&
            state.WearingDetection is not null)
        {
            opcode = QcyCommands.WearingDetectionOpcode;
            packet = QcyCommands.SetWearingDetection(enabled, state.WearingDetection);
        }
        else if (state.WearDetectionProtocol == QcyWearDetectionProtocol.Legacy)
        {
            opcode = QcyCommands.InEarDetectionOpcode;
            packet = QcyCommands.SetInEarDetection(enabled);
        }
        else
        {
            throw new NotSupportedException(
                $"The {Model.ShortName} did not confirm a compatible wear-detection command on this connection.");
        }

        await WriteAndConfirmAsync(opcode, packet, cancellationToken);
    }

    public async Task SetNoiseControlAsync(
        QcyNoiseControlState expected,
        CancellationToken cancellationToken = default)
    {
        if (_isN65)
        {
            await WriteN65NoiseControlAsync(expected, cancellationToken);
            return;
        }

        var response = await SendAndAwaitAsync(
            0x17,
            QcyCommands.SetNoiseControl(expected),
            cancellationToken,
            acceptAcknowledgement: true);
        var confirmed = response is null ? null : QcyNoiseControlState.Parse(response);
        if (confirmed != expected)
        {
            response = await QueryAsync(0x17, cancellationToken);
            confirmed = response is null ? null : QcyNoiseControlState.Parse(response);
        }

        if (confirmed != expected)
        {
            throw new InvalidOperationException(
                $"The {Model.ShortName} reported {FormatNoiseState(confirmed)}, but the app requested {FormatNoiseState(expected)}.");
        }
    }

    public Task SetGameModeAsync(bool enabled, CancellationToken cancellationToken = default) =>
        _isN65
            ? WriteBeforeRestartAsync(
                0x4A,
                QcyCommands.SetN65GameMode(enabled),
                state => state with { GameModeEnabled = enabled },
                cancellationToken)
            : WriteAndConfirmAsync(0x09, QcyCommands.SetGameMode(enabled), cancellationToken);

    public Task SetDynamicEqualizerAsync(bool enabled, CancellationToken cancellationToken = default) =>
        WriteAndConfirmAsync(0x27, QcyCommands.SetDynamicEqualizer(enabled), cancellationToken);

    public async Task SetN65KeyFunctionAsync(
        byte gesture,
        byte function,
        CancellationToken cancellationToken = default)
    {
        await WriteAndConfirmAsync(0x2B, QcyCommands.SetN65KeyFunction(gesture, function), cancellationToken);
        if (State.KeyFunctions.GetValueOrDefault(gesture) != function)
        {
            throw new InvalidOperationException(
                $"The {Model.ShortName} kept gesture 0x{gesture:X2} on function 0x{State.KeyFunctions.GetValueOrDefault(gesture):X2}.");
        }
    }

    public Task SetSleepModeAsync(bool enabled, CancellationToken cancellationToken = default) =>
        WriteAndConfirmAsync(0x10, QcyCommands.SetSleepMode(enabled), cancellationToken);

    public Task SetLdacAsync(bool enabled, CancellationToken cancellationToken = default) =>
        _isN65
            ? WriteBeforeRestartAsync(
                0x23,
                QcyCommands.SetN65Ldac(enabled),
                state => state with { LdacEnabled = enabled },
                cancellationToken)
            : WriteAndConfirmAsync(0x23, QcyCommands.SetLdac(enabled), cancellationToken);

    public Task SetMultipointAsync(bool enabled, CancellationToken cancellationToken = default) =>
        WriteAndConfirmAsync(0x24, QcyCommands.SetMultipoint(enabled), cancellationToken);

    public Task SetWindDetectionAsync(bool enabled, CancellationToken cancellationToken = default) =>
        WriteAndConfirmAsync(0x2A, QcyCommands.SetWindDetection(enabled), cancellationToken);

    public Task SetPromptVolumeAsync(double percentage, CancellationToken cancellationToken = default)
    {
        var maximum = State.PromptVolumeMaximum;
        var value = (byte)Math.Clamp((int)Math.Round(percentage / 100 * maximum), 0, maximum);
        return WriteAndConfirmAsync(0x1D, QcyCommands.SetPromptVolume(value), cancellationToken);
    }

    public Task SetAutoPowerOffAsync(ushort minutes, CancellationToken cancellationToken = default) =>
        WriteAndConfirmAsync(0x14, QcyCommands.SetAutoPowerOff(minutes), cancellationToken);

    public async Task SetEqualizerPresetAsync(byte presetIndex, CancellationToken cancellationToken = default)
    {
        if (_isN65)
        {
            await WriteAndConfirmAsync(0x22, QcyN65Equalizer.SetPreset(presetIndex), cancellationToken);
            return;
        }

        if (_connection.Characteristics.Any(info => info.Uuid == QcyUuids.Equalizer && info.CanWrite))
        {
            await _connection.WriteAsync(
                QcyUuids.Equalizer,
                QcyCommands.SetEqualizerPreset(presetIndex),
                cancellationToken);
        }
        else if (Model.SupportsPresetCommand)
        {
            await SendAndAwaitAsync(0x22, QcyCommands.SelectEqualizerPreset(presetIndex), cancellationToken);
        }
        else
        {
            throw new NotSupportedException($"The {Model.ShortName} does not expose equalizer presets.");
        }

        // Read back rather than trusting the write: the reply also carries the preset's curve.
        var response = await QueryAsync(0x22, cancellationToken);
        if (Model.SupportsPresetCommand && (response is not { Length: > 0 } || response[0] != presetIndex))
        {
            throw new InvalidOperationException(
                $"The {Model.ShortName} did not switch to equalizer preset {presetIndex}.");
        }
    }

    public async Task SetBalanceAsync(byte value, CancellationToken cancellationToken = default)
    {
        await SendAndAwaitAsync(QcyCommands.BalanceOpcode, QcyCommands.SetBalance(value), cancellationToken, acceptAcknowledgement: true);
        var response = await QueryAsync(QcyCommands.BalanceOpcode, cancellationToken);
        if (response is not { Length: > 0 } || response[0] != value)
        {
            throw new InvalidOperationException($"The {Model.ShortName} did not confirm the channel balance.");
        }
    }

    /// <summary>Starts or stops the locator. The protocol defines no readable state for it.</summary>
    public Task SetFindEarbudsAsync(bool active, CancellationToken cancellationToken = default) =>
        Model.SupportsFindEarbuds
            ? _connection.WriteAsync(QcyUuids.Command, QcyCommands.SetFindEarbuds(active), cancellationToken)
            : throw new NotSupportedException($"The {Model.ShortName} does not support locating the earbuds.");

    public async Task SetCustomEqualizerAsync(
        IReadOnlyList<double> gains,
        CancellationToken cancellationToken = default)
    {
        if (!Model.SupportsPresetCommand)
        {
            await WriteAndConfirmAsync(0x22, QcyCommands.BuildCustomEqualizer(gains), cancellationToken);
            return;
        }

        // These models have no known dedicated custom slot: the curve belongs to the selected preset.
        var slot = State.EqualizerPreset ?? throw new InvalidOperationException(
            $"The {Model.ShortName} has not reported its current equalizer.");
        await SendAndAwaitAsync(0x22, QcyCommands.BuildCustomEqualizer(gains, slot), cancellationToken);
        var response = await QueryAsync(0x22, cancellationToken);
        var confirmed = response is null ? null : QcyEqualizerState.ParseV2(response);
        if (confirmed is null || confirmed.Bands.Count != gains.Count ||
            confirmed.Bands.Where((band, index) => Math.Abs(band.Gain - gains[index]) > 0.01).Any())
        {
            throw new InvalidOperationException($"The {Model.ShortName} did not confirm the equalizer curve.");
        }
    }

    public Task SetN65EqualizerAsync(
        IReadOnlyList<QcyEqualizerBand> bands,
        CancellationToken cancellationToken = default) =>
        WriteAndConfirmAsync(0x22, QcyN65Equalizer.BuildCustom(bands), cancellationToken);

    public async Task SetKeyFunctionsAsync(
        IReadOnlyDictionary<byte, byte> mappings,
        CancellationToken cancellationToken = default)
    {
        await _connection.WriteAsync(QcyUuids.KeyFunctions, QcyCommands.SetKeyFunctions(mappings), cancellationToken);
        await ReadKeyFunctionsAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _connection.ValueChanged -= Connection_ValueChanged;
        _connection.Disconnected -= Connection_Disconnected;
        lock (_stateLock)
        {
            foreach (var pending in _pendingResponses.Values)
            {
                pending.TrySetCanceled();
            }

            foreach (var pending in _pendingAcknowledgements.Values)
            {
                pending.TrySetCanceled();
            }

            _pendingResponses.Clear();
            _pendingAcknowledgements.Clear();
        }

        _commandLock.Dispose();
        await _connection.DisposeAsync();
    }

    private async Task InitializeAsync(CancellationToken cancellationToken)
    {
        RequireCharacteristic(_commandUuid, canWrite: true);
        RequireCharacteristic(_notificationUuid, canNotify: true);
        await _connection.SubscribeAsync(_notificationUuid, cancellationToken);
        if (_connection.Characteristics.Any(info => info.Uuid == QcyUuids.Battery && info.CanNotify))
        {
            await _connection.SubscribeAsync(QcyUuids.Battery, cancellationToken);
        }

        await RefreshAsync(cancellationToken);
    }

    private async Task ReadDirectCharacteristicsAsync(CancellationToken cancellationToken)
    {
        await RefreshBatteryAsync(cancellationToken);

        var version = await TryReadAsync(QcyUuids.FirmwareVersion, cancellationToken);
        if (version is { Length: >= 3 })
        {
            UpdateState(state => state with { FirmwareVersion = FormatVersion(version) });
        }

        await ReadKeyFunctionsAsync(cancellationToken);

        var equalizer = await TryReadAsync(QcyUuids.Equalizer, cancellationToken);
        if (equalizer is { Length: > 0 })
        {
            UpdateState(state => state with { EqualizerPreset = equalizer[0] });
        }
    }

    public async Task RefreshBatteryAsync(CancellationToken cancellationToken = default)
    {
        if (_isN30)
        {
            await SendN30NativeAsync(sequence => JieliRcspPacket.PackAdvGet(sequence, 1), cancellationToken);
            await QueryAsync(0x2F, cancellationToken);
            return;
        }

        var battery = await TryReadAsync(QcyUuids.Battery, cancellationToken);
        if (battery is { Length: >= 2 })
        {
            UpdateState(state => state with { Battery = ParseBattery(battery) });
            return;
        }

        await QueryAsync(0x2F, cancellationToken);
    }

    /// <summary>
    /// Native Jieli requests answer with attributes instead of a QCY opcode, so nothing waits for them;
    /// the reply updates the state when it arrives.
    /// </summary>
    private async Task SendN30NativeAsync(Func<byte, byte[]> pack, CancellationToken cancellationToken)
    {
        byte[] frame;
        lock (_stateLock)
        {
            frame = pack(_sequence++);
        }

        try
        {
            Trace($"tx {Convert.ToHexString(frame)}");
            await _connection.WriteAsync(_commandUuid, frame, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Trace($"native request failed: {exception.Message}");
        }
    }

    private async Task ReadKeyFunctionsAsync(CancellationToken cancellationToken)
    {
        var keyFunctions = await TryReadAsync(QcyUuids.KeyFunctions, cancellationToken);
        if (keyFunctions is not null)
        {
            UpdateState(state => state with
            {
                KeyFunctions = QcyCommands.ParseKeyFunctions(keyFunctions),
            });
        }
    }

    private async Task<byte[]?> TryReadAsync(Guid characteristic, CancellationToken cancellationToken)
    {
        if (!_connection.Characteristics.Any(info => info.Uuid == characteristic && info.CanRead))
        {
            return null;
        }

        try
        {
            return await _connection.ReadAsync(characteristic, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Trace($"read {ShortUuid(characteristic)} failed: {exception.Message}");
            return null;
        }
    }

    private async Task<byte[]?> QueryAsync(byte opcode, CancellationToken cancellationToken)
    {
        var response = await SendAndAwaitAsync(opcode, QcyCommands.Request(opcode), cancellationToken);
        if (response is null)
        {
            Trace($"query 0x{opcode:X2}: no response");
        }

        return response;
    }

    private async Task WriteAndConfirmAsync(byte opcode, byte[] packet, CancellationToken cancellationToken)
    {
        if (_isJieli)
        {
            // Jieli models acknowledge a write without echoing the value, so read it back.
            if (await SendAndAwaitAsync(opcode, packet, cancellationToken, acceptAcknowledgement: true) is null ||
                await QueryAsync(opcode, cancellationToken) is null)
            {
                throw new InvalidOperationException(
                    $"The {Model.ShortName} did not confirm command 0x{opcode:X2}; the change was not considered applied.");
            }

            return;
        }

        var response = await SendAndAwaitAsync(opcode, packet, cancellationToken);
        if (response is null)
        {
            response = await QueryAsync(opcode, cancellationToken);
        }

        if (response is null)
        {
            throw new InvalidOperationException(
                $"The {Model.ShortName} did not confirm command 0x{opcode:X2}; the change was not considered applied.");
        }
    }

    // LDAC and game mode restart the N65 link right after the acknowledgement, so it is the only
    // confirmation available.
    private async Task WriteBeforeRestartAsync(
        byte opcode,
        byte[] packet,
        Func<QcyDeviceState, QcyDeviceState> update,
        CancellationToken cancellationToken)
    {
        if (await SendAndAwaitAsync(opcode, packet, cancellationToken, acceptAcknowledgement: true) is null)
        {
            throw new InvalidOperationException(
                $"The {Model.ShortName} did not acknowledge command 0x{opcode:X2}; the change was not considered applied.");
        }

        UpdateState(update);
    }

    private async Task WriteN65NoiseControlAsync(QcyNoiseControlState expected, CancellationToken cancellationToken)
    {
        // The N65 acknowledges an ANC change at once but ignores it while the previous transition is still
        // running, and the new mode is only pushed about a second later.
        var packet = QcyCommands.SetNoiseControl(expected);
        for (var attempt = 0; attempt < 2 && State.NoiseControl != expected; attempt++)
        {
            var wait = _lastNoiseChange + NoiseTransition - DateTimeOffset.UtcNow;
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, cancellationToken);
            }

            if (await SendAndAwaitAsync(0x17, packet, cancellationToken, acceptAcknowledgement: true) is null)
            {
                throw new InvalidOperationException($"The {Model.ShortName} did not acknowledge the noise control change.");
            }

            _lastNoiseChange = DateTimeOffset.UtcNow;
            var deadline = _lastNoiseChange + ResponseTimeout;
            while (State.NoiseControl != expected && DateTimeOffset.UtcNow < deadline)
            {
                await Task.Delay(150, cancellationToken);
            }
        }

        if (State.NoiseControl != expected)
        {
            await QueryAsync(0x17, cancellationToken);
        }

        var confirmed = State.NoiseControl;
        if (confirmed != expected)
        {
            throw new InvalidOperationException(
                $"The {Model.ShortName} reported {FormatNoiseState(confirmed)}, but the app requested {FormatNoiseState(expected)}.");
        }
    }

    private async Task<byte[]?> SendAndAwaitAsync(
        byte expectedOpcode,
        byte[] packet,
        CancellationToken cancellationToken,
        bool acceptAcknowledgement = false)
    {
        await _commandLock.WaitAsync(cancellationToken);
        TaskCompletionSource<byte[]> completion;
        TaskCompletionSource<byte>? acknowledgement = null;
        byte sequence = 0;
        try
        {
            completion = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_stateLock)
            {
                _pendingResponses[expectedOpcode] = completion;
                if (_isJieli)
                {
                    sequence = _sequence++;
                    acknowledgement = new TaskCompletionSource<byte>(TaskCreationOptions.RunContinuationsAsynchronously);
                    _pendingAcknowledgements[sequence] = acknowledgement;
                }
            }

            var data = _isJieli ? QcyJieliFrame.Wrap(sequence, packet) : packet;
            Trace($"tx {Convert.ToHexString(data)}");
            await _connection.WriteAsync(_commandUuid, data, cancellationToken);

            try
            {
                if (acknowledgement is null)
                {
                    return await completion.Task.WaitAsync(ResponseTimeout, cancellationToken);
                }

                var first = await Task.WhenAny(completion.Task, acknowledgement.Task)
                    .WaitAsync(ResponseTimeout, cancellationToken);
                if (first == completion.Task)
                {
                    return await completion.Task;
                }

                var status = await acknowledgement.Task;
                if (status != 0)
                {
                    // An unsupported read is simply a capability the earbuds lack; a refused write is an error.
                    if (!acceptAcknowledgement)
                    {
                        Trace($"query 0x{expectedOpcode:X2}: rejected with status 0x{status:X2}");
                        return null;
                    }

                    throw new InvalidOperationException(
                        $"The {Model.ShortName} rejected command 0x{expectedOpcode:X2} (status 0x{status:X2}).");
                }

                if (acceptAcknowledgement)
                {
                    return completion.Task.IsCompletedSuccessfully ? completion.Task.Result : [];
                }

                return await completion.Task.WaitAsync(PushTimeout, cancellationToken);
            }
            catch (TimeoutException)
            {
                return null;
            }
        }
        finally
        {
            lock (_stateLock)
            {
                _pendingResponses.Remove(expectedOpcode);
                if (acknowledgement is not null)
                {
                    _pendingAcknowledgements.Remove(sequence);
                }
            }

            _commandLock.Release();
        }
    }

    private void Connection_ValueChanged(object? sender, GattValueChangedEventArgs eventArgs)
    {
        if (eventArgs.CharacteristicUuid == QcyUuids.Battery)
        {
            if (eventArgs.Value.Length >= 2)
            {
                UpdateState(state => state with { Battery = ParseBattery(eventArgs.Value) });
            }

            return;
        }

        if (eventArgs.CharacteristicUuid != _notificationUuid)
        {
            return;
        }

        Trace($"rx {Convert.ToHexString(eventArgs.Value)}");
        if (!_isJieli)
        {
            foreach (var command in QcyPacket.Parse(eventArgs.Value))
            {
                DispatchCommand(command);
            }

            return;
        }

        if (_isN30)
        {
            HandleN30Frames(eventArgs.Value);
            return;
        }

        foreach (var message in QcyJieliFrame.Parse(eventArgs.Value))
        {
            foreach (var command in message.Commands)
            {
                DispatchCommand(command);
            }

            if (message.IsResponse)
            {
                Acknowledge(message.Sequence, message.Status ?? 0);
            }
        }
    }

    // RFCOMM is a byte stream, so frames may arrive split or joined and need a stateful parser.
    private void HandleN30Frames(byte[] value)
    {
        foreach (var frame in _n30Parser.Feed(value))
        {
            if (frame.IsCommand && frame.WantsAnswer)
            {
                _ = AnswerAsync(frame);
            }

            foreach (var command in JieliRcspPacket.ExtractCommands(frame))
            {
                DispatchCommand(command);
            }

            if (!frame.IsCommand)
            {
                Acknowledge(frame.Sn, frame.Status);
            }
        }
    }

    private async Task AnswerAsync(JieliRcspFrame frame)
    {
        try
        {
            var answer = JieliRcspPacket.PackAnswer(frame.Opcode, frame.Sn);
            Trace($"tx answer {Convert.ToHexString(answer)}");
            await _connection.WriteAsync(_commandUuid, answer);
        }
        catch (Exception exception)
        {
            Trace($"answer failed: {exception.Message}");
        }
    }

    private void Acknowledge(byte sequence, byte status)
    {
        TaskCompletionSource<byte>? acknowledgement;
        lock (_stateLock)
        {
            _pendingAcknowledgements.TryGetValue(sequence, out acknowledgement);
        }

        acknowledgement?.TrySetResult(status);
    }

    private void DispatchCommand(QcyCommand command)
    {
        if (_isN65 && StandardOnlyOpcodes.Contains(command.Opcode))
        {
            return;
        }

        ApplyCommand(command);
        TaskCompletionSource<byte[]>? completion;
        lock (_stateLock)
        {
            _pendingResponses.TryGetValue(command.Opcode, out completion);
        }

        completion?.TrySetResult(command.Parameters);
    }

    private void Connection_Disconnected(object? sender, EventArgs eventArgs)
    {
        UpdateState(state => state with { IsConnected = false });
        lock (_stateLock)
        {
            foreach (var pending in _pendingResponses.Values)
            {
                pending.TrySetException(new InvalidOperationException($"The {Model.ShortName} disconnected during the command."));
            }

            foreach (var pending in _pendingAcknowledgements.Values)
            {
                pending.TrySetException(new InvalidOperationException($"The {Model.ShortName} disconnected during the command."));
            }
        }
    }

    private void ApplyCommand(QcyCommand command)
    {
        var parameters = command.Parameters;
        switch (command.Opcode)
        {
            case 0x06 when parameters.Length >= 1:
                UpdateState(state => state.WearDetectionProtocol == QcyWearDetectionProtocol.WearingDetection
                    ? state
                    : state with
                    {
                        WearDetectionEnabled = parameters[0] == 0x01,
                        WearDetectionProtocol = QcyWearDetectionProtocol.Legacy,
                    });
                break;
            case 0x2C:
                var wearing = QcyWearingDetection.Parse(parameters);
                if (wearing is not null)
                {
                    UpdateState(state => state with
                    {
                        WearDetectionEnabled = wearing.Enabled,
                        WearDetectionProtocol = QcyWearDetectionProtocol.WearingDetection,
                        WearingDetection = wearing,
                    });
                }
                break;
            case 0x17 when parameters.Length >= 3:
                var noiseControl = QcyNoiseControlState.Parse(parameters);
                if (noiseControl is not null)
                {
                    UpdateState(state => state with { NoiseControl = noiseControl });
                }
                break;
            case 0x09 when parameters.Length >= 1:
                UpdateState(state => state with { GameModeEnabled = parameters[0] == 0x01 });
                break;
            case 0x4A when _isN65 && parameters.Length >= 1:
                UpdateState(state => state with { GameModeEnabled = parameters[0] == 0x01 });
                break;
            case 0x27 when parameters.Length >= 1:
                UpdateState(state => state with { DynamicEqualizerEnabled = parameters[0] == 0x01 });
                break;
            case 0x10 when parameters.Length >= 1:
                UpdateState(state => state with { SleepModeEnabled = parameters[0] == 0x01 });
                break;
            case 0x23 when parameters.Length >= 1:
                UpdateState(state => state with { LdacEnabled = parameters[0] == 0x01 });
                break;
            case 0x24 when parameters.Length >= 1:
                UpdateState(state => state with { MultipointEnabled = parameters[0] == 0x01 });
                break;
            case 0x2A when parameters.Length >= 1:
                UpdateState(state => state with { WindDetectionEnabled = parameters[0] == 0x01 });
                break;
            case 0x1D when parameters.Length >= 1:
                UpdateState(state => state with
                {
                    PromptVolume = parameters[0],
                    PromptVolumeMaximum = parameters.Length >= 2 && parameters[1] > 0
                        ? parameters[1]
                        : state.PromptVolumeMaximum,
                });
                break;
            case 0x14 when parameters.Length >= 2:
                UpdateState(state => state with
                {
                    AutoPowerOffMinutes = BinaryPrimitives.ReadUInt16LittleEndian(parameters),
                });
                break;
            case QcyCommands.BalanceOpcode when parameters.Length >= 1:
                UpdateState(state => state with { Balance = Math.Min(parameters[0], (byte)100) });
                break;
            case 0x2F when parameters.Length >= 2:
                UpdateState(state => state with { Battery = ParseBattery(parameters) });
                break;
            case 0x30 when parameters.Length >= 3:
                UpdateState(state => state with { FirmwareVersion = FormatVersion(parameters) });
                break;
            case 0x22:
                var equalizer = QcyEqualizerState.ParseV2(parameters);
                if (equalizer is not null)
                {
                    UpdateState(state => state with
                    {
                        EqualizerPreset = equalizer.PresetIndex,
                        EqualizerGains = equalizer.Bands.Select(band => band.Gain).ToArray(),
                        Equalizer = equalizer,
                    });
                }
                break;
            case 0x2B when parameters.Length >= 2:
                UpdateState(state => state with { KeyFunctions = QcyCommands.ParseKeyFunctions(parameters) });
                break;
        }
    }

    private void RequireCharacteristic(Guid uuid, bool canWrite = false, bool canNotify = false)
    {
        var characteristic = _connection.Characteristics.FirstOrDefault(info => info.Uuid == uuid);
        if (characteristic is null || (canWrite && !characteristic.CanWrite) || (canNotify && !characteristic.CanNotify))
        {
            throw new NotSupportedException($"Required QCY channel {uuid:D} is unavailable.");
        }
    }

    private void UpdateState(Func<QcyDeviceState, QcyDeviceState> update)
    {
        QcyDeviceState state;
        lock (_stateLock)
        {
            State = update(State);
            state = State;
        }

        StateChanged?.Invoke(this, state);
    }

    private void Trace(string message) => ProtocolTrace?.Invoke(this, message);

    private static QcyBatteryState ParseBattery(ReadOnlySpan<byte> parameters)
    {
        static byte Level(byte value) => (byte)Math.Min(value & 0x7F, 100);
        var left = parameters.Length > 0 ? Level(parameters[0]) : (byte?)null;
        var right = parameters.Length > 1 ? Level(parameters[1]) : (byte?)null;
        var deviceCase = parameters.Length > 2 && (parameters[2] & 0x7F) > 0
            ? Level(parameters[2])
            : (byte?)null;
        return new QcyBatteryState(
            left,
            right,
            deviceCase,
            parameters.Length > 0 && (parameters[0] & 0x80) != 0,
            parameters.Length > 1 && (parameters[1] & 0x80) != 0,
            parameters.Length > 2 && (parameters[2] & 0x80) != 0);
    }

    private static string FormatNoiseState(QcyNoiseControlState? state) =>
        state is null
            ? "an unknown state"
            : Convert.ToHexString(state.ToParameters());

    private static string FormatVersion(ReadOnlySpan<byte> value) =>
        value.Length >= 6
            ? $"L {value[0]}.{value[1]}.{value[2]} · R {value[3]}.{value[4]}.{value[5]}"
            : value.Length >= 4
                ? $"{value[0]}.{value[1]}.{value[2]}.{value[3]}"
                : $"{value[0]}.{value[1]}.{value[2]}";

    private static string ShortUuid(Guid uuid) => uuid.ToString("D")[4..8];
}
