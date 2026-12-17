using DevicePolling.Worker.Connectors;
using DevicePolling.Worker.Domain;
using DevicePolling.Worker.Persistence;
using DevicePolling.Worker.Polling;
using Microsoft.Extensions.Hosting;

namespace DevicePolling.Tests;

/// <summary>Battery-only connector whose behaviour each test controls.</summary>
public sealed class FakeConnector(Func<CancellationToken, Task<int>> read)
    : IDeviceConnector, IBatteryReporter
{
    public Manufacturer Manufacturer => Manufacturer.VoltEV;

    public Task<int> GetBatteryPercentAsync(Guid deviceId, CancellationToken cancellationToken) =>
        read(cancellationToken);
}

/// <summary>A connector with no readable capability at all.</summary>
public sealed class BareConnector : IDeviceConnector
{
    public Manufacturer Manufacturer => Manufacturer.VoltEV;
}

/// <summary>Offers both a snapshot and a single capability, and counts each.</summary>
public sealed class SnapshotSpyConnector : IDeviceConnector, ISnapshotReporter, IBatteryReporter
{
    public int SnapshotCalls { get; private set; }
    public int BatteryCalls { get; private set; }
    public Manufacturer Manufacturer => Manufacturer.VoltEV;

    public Task<DeviceSnapshot> GetSnapshotAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        SnapshotCalls++;
        return Task.FromResult(new DeviceSnapshot(42, null, true));
    }

    public Task<int> GetBatteryPercentAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        BatteryCalls++;
        return Task.FromResult(0);
    }
}

public sealed class IndividualCapabilitiesSpyConnector
    : IDeviceConnector, IBatteryReporter, IPowerReporter, IOnlineStatusReporter
{
    public List<string> Calls { get; } = [];
    public Manufacturer Manufacturer => Manufacturer.VoltEV;

    public Task<int> GetBatteryPercentAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        Calls.Add("battery");
        return Task.FromResult(72);
    }

    public Task<double> GetPowerWattsAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        Calls.Add("power");
        return Task.FromResult(125.5);
    }

    public Task<bool> IsOnlineAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        Calls.Add("online");
        return Task.FromResult(false);
    }
}

public sealed class SwitchSpyConnector : IDeviceConnector, ISwitchable
{
    public int SwitchCalls { get; private set; }
    public Manufacturer Manufacturer => Manufacturer.VoltEV;

    public Task SetSwitchAsync(Guid deviceId, bool on, CancellationToken cancellationToken)
    {
        SwitchCalls++;
        return Task.CompletedTask;
    }
}

public sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Now;
}

public sealed class FakeLifetime : IHostApplicationLifetime
{
    public bool StopRequested { get; private set; }
    public CancellationToken ApplicationStarted => CancellationToken.None;
    public CancellationToken ApplicationStopping => CancellationToken.None;
    public CancellationToken ApplicationStopped => CancellationToken.None;
    public void StopApplication() => StopRequested = true;
}

public static class Build
{
    public static DevicePollProcessor Processor(
        IDeviceStateRepository repository, IDeviceConnector connector,
        TimeSpan? timeout = null, TimeProvider? clock = null) =>
        new(new ConnectorFactory([connector]),
            new DeviceStateReader(clock ?? TimeProvider.System),
            repository,
            new PollingOptions { PollTimeout = timeout ?? TimeSpan.FromSeconds(5) },
            TimeProvider.System);
}
