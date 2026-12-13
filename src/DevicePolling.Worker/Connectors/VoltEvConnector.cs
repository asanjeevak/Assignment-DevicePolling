using DevicePolling.Worker.Domain;

namespace DevicePolling.Worker.Connectors;

/// <summary>Stub vendor: battery, online status and switching.</summary>
public sealed class VoltEvConnector(VendorSimulationOptions options, TimeProvider timeProvider)
    : IDeviceConnector, IBatteryReporter, IOnlineStatusReporter, ISwitchable
{
    public Manufacturer Manufacturer => Manufacturer.VoltEV;

    public async Task<int> GetBatteryPercentAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        await SimulateLatencyAsync(cancellationToken);
        return Random.Shared.Next(0, 101);
    }

    public async Task<bool> IsOnlineAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        await SimulateLatencyAsync(cancellationToken);
        return Random.Shared.Next(10) != 0; // offline about 1 in 10
    }

    public Task SetSwitchAsync(Guid deviceId, bool on, CancellationToken cancellationToken) =>
        SimulateLatencyAsync(cancellationToken);

    private Task SimulateLatencyAsync(CancellationToken cancellationToken) =>
        Task.Delay(options.Latency, timeProvider, cancellationToken);
}
