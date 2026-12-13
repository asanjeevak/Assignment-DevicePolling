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

        // One record per device. An older reading never overwrites a newer one.
        _states.AddOrUpdate(
            state.DeviceId,
            state,
            (_, current) => state.LastPolledAtUtc >= current.LastPolledAtUtc
                ? state with
                {
                    BatteryPercent = state.BatteryPercent ?? current.BatteryPercent,
                    PowerWatts = state.PowerWatts ?? current.PowerWatts,
                    IsOnline = state.IsOnline ?? current.IsOnline
                }
                : current);

        return Task.CompletedTask;
    }

    public Task<DeviceState?> GetAsync(Guid deviceId, CancellationToken cancellationToken) =>
        Task.FromResult(_states.GetValueOrDefault(deviceId));

    public Task<IReadOnlyCollection<DeviceState>> GetAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyCollection<DeviceState>>(_states.Values.ToArray());
}
