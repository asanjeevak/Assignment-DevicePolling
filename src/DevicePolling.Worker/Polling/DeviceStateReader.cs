using DevicePolling.Worker.Connectors;
using DevicePolling.Worker.Domain;

namespace DevicePolling.Worker.Polling;

/// <summary>Reads only the capabilities a connector implements.</summary>
public sealed class DeviceStateReader(TimeProvider timeProvider)
{
    public async Task<DeviceState> ReadAsync(
        IDeviceConnector connector, Guid deviceId, CancellationToken cancellationToken)
    {
        // Taken before the calls: a slow poll that started earlier must not look newer.
        var observedAt = timeProvider.GetUtcNow();

        // Prefer one round trip when the vendor offers it.
        if (connector is ISnapshotReporter s)
        {
            var snapshot = await s.GetSnapshotAsync(deviceId, cancellationToken);
            return new DeviceState(deviceId, connector.Manufacturer,
                snapshot.BatteryPercent, snapshot.PowerWatts, snapshot.IsOnline, observedAt);
        }

        // Calls are sequential on purpose: kinder to vendor rate limits and easier to reason about.
        int? battery = connector is IBatteryReporter b
            ? await b.GetBatteryPercentAsync(deviceId, cancellationToken)
            : null;
        double? power = connector is IPowerReporter p
            ? await p.GetPowerWattsAsync(deviceId, cancellationToken)
            : null;
        bool? online = connector is IOnlineStatusReporter o
            ? await o.IsOnlineAsync(deviceId, cancellationToken)
            : null;

        return new DeviceState(
            deviceId, connector.Manufacturer, battery, power, online, observedAt);
    }
}