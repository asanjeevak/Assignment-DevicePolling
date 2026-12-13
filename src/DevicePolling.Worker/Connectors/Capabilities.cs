using DevicePolling.Worker.Domain;

namespace DevicePolling.Worker.Connectors;

public interface IDeviceConnector
{
    Manufacturer Manufacturer { get; }
}

public interface IDevicePropertiesReporter
{
    Task<DeviceProperties> GetDevicePropertiesAsync(Guid deviceId, CancellationToken cancellationToken);
}

public interface IBatteryReporter
{
    Task<int> GetBatteryPercentAsync(Guid deviceId, CancellationToken cancellationToken);
}

public interface IPowerReporter
{
    Task<double> GetPowerWattsAsync(Guid deviceId, CancellationToken cancellationToken);
}

public interface IOnlineStatusReporter
{
    Task<bool> IsOnlineAsync(Guid deviceId, CancellationToken cancellationToken);
}

public interface ISwitchable
{
    Task SetSwitchAsync(Guid deviceId, bool on, CancellationToken cancellationToken);
}

/// <summary>A vendor response holding several values. Null means "not reported".</summary>
public sealed record DeviceSnapshot(int? BatteryPercent, double? PowerWatts, bool? IsOnline);

/// <summary>Optional: for vendors that return everything in one call.</summary>
public interface ISnapshotReporter
{
    Task<DeviceSnapshot> GetSnapshotAsync(Guid deviceId, CancellationToken cancellationToken);
}
