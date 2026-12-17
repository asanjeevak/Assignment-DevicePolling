using System.Threading.Channels;
using DevicePolling.Worker.Domain;

namespace DevicePolling.Worker.Messaging;

public sealed record ProducerOptions
{
    /// <summary>False: send the fixed set once. True: repeat the demo scenarios until stopped.</summary>
    public bool Continuous { get; init; }

    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(1);
}

/// <summary>Asks the producer to stop, without cancelling work already queued.</summary>
public sealed class StopSignal : IDisposable
{
    private readonly CancellationTokenSource _source = new();

    public CancellationToken Token => _source.Token;
    public void Stop() => _source.Cancel();
    public void Dispose() => _source.Dispose();
}

/// <summary>Stands in for a real queue.</summary>
public sealed class SeedProducer(
    ChannelWriter<DevicePollMessage> writer,
    ProducerOptions options,
    StopSignal stopSignal,
    TimeProvider timeProvider,
    ILogger<SeedProducer> logger) : BackgroundService
{
    private static readonly DevicePollMessage SolarA =
        new(Guid.Parse("11111111-1111-1111-1111-111111111111"), Manufacturer.AcmeSolar);
    private static readonly DevicePollMessage SolarB =
        new(Guid.Parse("22222222-2222-2222-2222-222222222222"), Manufacturer.AcmeSolar);
    private static readonly DevicePollMessage Car =
        new(Guid.Parse("33333333-3333-3333-3333-333333333333"), Manufacturer.VoltEV);

    public static IReadOnlyList<DevicePollMessage> Messages { get; } =
        [SolarA, Car, SolarA, SolarB, Car, SolarA, SolarB];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            stoppingToken, stopSignal.Token);
        try
        {
            if (options.Continuous)
            {
                await ProduceUntilStoppedAsync(linked.Token);
            }
            else
            {
                foreach (var message in Messages)
                {
                    await writer.WriteAsync(message, linked.Token);
                }
            }
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            logger.LogInformation("Producer stopped.");
        }
        finally
        {
            writer.TryComplete(); // the worker drains what is left, then exits
        }
    }

    private async Task ProduceUntilStoppedAsync(CancellationToken cancellationToken)
    {
        for (var i = 0; ; i++)
        {
            var (scenario, message) = DemoScenarios.All[i % DemoScenarios.All.Count];
            logger.LogInformation("[QUEUED]    #{Number} {Scenario}", i + 1, scenario);
            await writer.WriteAsync(message, cancellationToken);
            await Task.Delay(options.Interval, timeProvider, cancellationToken);
        }
    }
}
