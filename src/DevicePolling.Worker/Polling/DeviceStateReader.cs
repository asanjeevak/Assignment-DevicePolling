using DevicePolling.Worker.Connectors;
using DevicePolling.Worker.Domain;

namespace DevicePolling.Worker.Polling;

/// <summary>Reads a connector snapshot or only the capabilities it implements.</summary>
public sealed class DeviceStateReader(TimeProvider timeProvider)
{
    public async Task<DeviceState> ReadAsync(
        IDeviceConnector connector, Guid deviceId, CancellationToken cancellationToken)
    {
        // Taken before the calls: a slow poll that started earlier must not look newer.
        var observedAt = timeProvider.GetUtcNow();

        if (connector is IDevicePropertiesReporter propertiesReporter)
        {
            var properties = await propertiesReporter.GetDevicePropertiesAsync(deviceId, cancellationToken);
            return new DeviceState(
                deviceId, connector.Manufacturer, properties.BatteryPercent,
                properties.PowerWatts, properties.IsOnline, observedAt);
        }

        if (connector is ISnapshotReporter snapshotReporter)
        {
            var snapshot = await snapshotReporter.GetSnapshotAsync(deviceId, cancellationToken);
            return new DeviceState(
                deviceId, connector.Manufacturer, snapshot.BatteryPercent,
                snapshot.PowerWatts, snapshot.IsOnline, observedAt);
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
