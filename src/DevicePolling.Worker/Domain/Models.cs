namespace DevicePolling.Worker.Domain;

public enum Manufacturer
{
    AcmeSolar = 1, // starts at 1 so default(Manufacturer) is never a valid vendor
    VoltEV = 2
}

public sealed record DevicePollMessage(Guid DeviceId, Manufacturer Manufacturer);

public sealed record DeviceProperties(int? BatteryPercent, double? PowerWatts, bool? IsOnline);

/// <summary>Current state of a device. A null value means "not supported / unknown".</summary>
public sealed record DeviceState(
    Guid DeviceId,
    Manufacturer Manufacturer,
    int? BatteryPercent,
    double? PowerWatts,
    bool? IsOnline,
    DateTimeOffset LastPolledAtUtc);
