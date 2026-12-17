using System.Collections.Concurrent;
using DevicePolling.Worker.Domain;

namespace DevicePolling.Worker.Persistence;

public interface IDeviceStateRepository
{
    Task UpsertAsync(DeviceState state, CancellationToken cancellationToken);
    Task<DeviceState?> GetAsync(Guid deviceId, CancellationToken cancellationToken);
    Task<IReadOnlyCollection<DeviceState>> GetAllAsync(CancellationToken cancellationToken);
}

public sealed class InMemoryDeviceStateRepository : IDeviceStateRepository
{
    private readonly ConcurrentDictionary<Guid, DeviceState> _states = new();

    public Task UpsertAsync(DeviceState state, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // One record per device. The delegate must stay side-effect free: it can run twice.
        _states.AddOrUpdate(state.DeviceId, state, (_, current) => Merge(current, state));

        return Task.CompletedTask;
    }

    public Task<DeviceState?> GetAsync(Guid deviceId, CancellationToken cancellationToken) =>
        Task.FromResult(_states.GetValueOrDefault(deviceId));

    public Task<IReadOnlyCollection<DeviceState>> GetAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyCollection<DeviceState>>(_states.Values.ToArray());

    // Same rule a database upsert should follow: ignore older readings, keep known values.
    private static DeviceState Merge(DeviceState current, DeviceState incoming) =>
        incoming.LastPolledAtUtc < current.LastPolledAtUtc
            ? current
            : incoming with
            {
                BatteryPercent = incoming.BatteryPercent ?? current.BatteryPercent,
                PowerWatts = incoming.PowerWatts ?? current.PowerWatts,
                IsOnline = incoming.IsOnline ?? current.IsOnline
            };
}