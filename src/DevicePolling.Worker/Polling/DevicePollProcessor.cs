using DevicePolling.Worker.Connectors;
using DevicePolling.Worker.Domain;
using DevicePolling.Worker.Persistence;

namespace DevicePolling.Worker.Polling;

public sealed record PollingOptions
{
    public TimeSpan PollTimeout { get; init; } = TimeSpan.FromSeconds(10);
}

/// <summary>Handles one message: resolve, read, save.</summary>
public sealed class DevicePollProcessor(
    ConnectorFactory factory,
    DeviceStateReader reader,
    IDeviceStateRepository repository,
    PollingOptions options,
    TimeProvider timeProvider)
{
    public async Task<DeviceState> ProcessAsync(
        DevicePollMessage message, CancellationToken cancellationToken)
    {
        if (message.DeviceId == Guid.Empty)
        {
            throw new ArgumentException("Device ID must not be empty.", nameof(message));
        }

        var connector = factory.GetConnector(message.Manufacturer);

        // A hung vendor API must not block the queue forever.
        using var timeout = new CancellationTokenSource(options.PollTimeout, timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, timeout.Token);

        DeviceState state;
        try
        {
            // WaitAsync enforces the limit even if a connector ignores the token.
            state = await reader.ReadAsync(connector, message.DeviceId, linked.Token)
                .WaitAsync(linked.Token);
        }
        catch (OperationCanceledException)
            when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"Poll exceeded {options.PollTimeout}.");
        }

        await repository.UpsertAsync(state, cancellationToken);
        return state;
    }
}
