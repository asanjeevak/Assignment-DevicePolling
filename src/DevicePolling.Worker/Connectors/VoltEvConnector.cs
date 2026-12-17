using DevicePolling.Worker.Domain;

namespace DevicePolling.Worker.Connectors;

/// <summary>Stub vendor: battery, online status and switching, with a single-call snapshot.</summary>
public sealed class VoltEvConnector(VendorSimulationOptions options, TimeProvider timeProvider)
    : IDeviceConnector, IBatteryReporter, IOnlineStatusReporter, ISwitchable, ISnapshotReporter
{
    public Manufacturer Manufacturer => Manufacturer.VoltEV;

    public async Task<int> GetBatteryPercentAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        await CallVendorAsync(deviceId, cancellationToken);
        return Random.Shared.Next(0, 101);
    }

    public async Task<bool> IsOnlineAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        await CallVendorAsync(deviceId, cancellationToken);
        return Random.Shared.Next(10) != 0; // offline about 1 in 10
    }

    public async Task<DeviceSnapshot> GetSnapshotAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        await CallVendorAsync(deviceId, cancellationToken); // one round trip for everything
        return new DeviceSnapshot(
            Random.Shared.Next(0, 101), PowerWatts: null, Random.Shared.Next(10) != 0);
    }

    public Task SetSwitchAsync(Guid deviceId, bool on, CancellationToken cancellationToken) =>
        SimulateLatencyAsync(cancellationToken);

    private async Task CallVendorAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        if (options.HangingDevices.Contains(deviceId))
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, timeProvider, cancellationToken);
        }

        await SimulateLatencyAsync(cancellationToken);

        if (options.VendorCancelDevices.Contains(deviceId))
        {
            throw new TaskCanceledException("VoltEV client gave up (simulated).");
        }
    }

    private Task SimulateLatencyAsync(CancellationToken cancellationToken) =>
        Task.Delay(options.Latency, timeProvider, cancellationToken);
}
