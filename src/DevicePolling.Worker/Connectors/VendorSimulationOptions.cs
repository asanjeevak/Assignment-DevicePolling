namespace DevicePolling.Worker.Connectors;

/// <summary>Controls the stub vendors so demos look real and tests stay deterministic.</summary>
public sealed record VendorSimulationOptions
{
    public TimeSpan Latency { get; init; } = TimeSpan.FromMilliseconds(100);

    /// <summary>AcmeSolar throws on every Nth API call. 0 disables failures.</summary>
    public int AcmeFailEveryNthCall { get; init; } = 5;

    /// <summary>VoltEV never answers for these devices, so our poll timeout fires.</summary>
    public IReadOnlySet<Guid> HangingDevices { get; init; } = new HashSet<Guid>();

    /// <summary>VoltEV's client gives up on these devices with its own cancellation.</summary>
    public IReadOnlySet<Guid> VendorCancelDevices { get; init; } = new HashSet<Guid>();
    
    /// <summary>AcmeSolar hangs on every Nth API call until the poll timeout. 0 disables hangs.</summary>
    public int AcmeTimeoutEveryNthCall { get; init; }
}