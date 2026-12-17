using DevicePolling.Worker.Domain;

namespace DevicePolling.Worker.Connectors;

/// <summary>Stub vendor: power draw and online status. Fails intermittently.</summary>
public sealed class AcmeSolarConnector(VendorSimulationOptions options, TimeProvider timeProvider)
    : IDeviceConnector, IPowerReporter, IOnlineStatusReporter, ISnapshotReporter
{
    private int _calls; // registered as a singleton, so updated atomically

    public Manufacturer Manufacturer => Manufacturer.AcmeSolar;

    public async Task<double> GetPowerWattsAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        await CallVendorAsync(cancellationToken);
        return Math.Round(Random.Shared.NextDouble() * 5000, 1);
    }

    public async Task<bool> IsOnlineAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        await CallVendorAsync(cancellationToken);
        return Random.Shared.Next(10) != 0; // offline about 1 in 10
    }

    private async Task CallVendorAsync(CancellationToken cancellationToken)
    {

        var call = Interlocked.Increment(ref _calls);
        if (options.AcmeTimeoutEveryNthCall > 0 && call % options.AcmeTimeoutEveryNthCall == 0)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, timeProvider, cancellationToken);
        }
        
        await Task.Delay(options.Latency, timeProvider, cancellationToken);
        
        if (options.AcmeFailEveryNthCall > 0 && call % options.AcmeFailEveryNthCall == 0)
        {
            throw new HttpRequestException("AcmeSolar API returned 503 (simulated).");
        }
    }

    public async Task<DeviceSnapshot> GetSnapshotAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        await CallVendorAsync(cancellationToken);
        return new DeviceSnapshot(
            BatteryPercent: null,
            PowerWatts: Math.Round(Random.Shared.NextDouble() * 5000, 1),
            IsOnline: Random.Shared.Next(10) != 0); // offline about 1 in 10
    }
}