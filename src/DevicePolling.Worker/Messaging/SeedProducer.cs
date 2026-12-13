using System.Threading.Channels;
using DevicePolling.Worker.Domain;
using Microsoft.Extensions.Logging;

namespace DevicePolling.Worker.Messaging;

/// <summary>Stands in for a real queue by publishing sample messages.</summary>
public sealed class SeedProducer(
    ChannelWriter<DevicePollMessage> writer,
    TimeProvider timeProvider,
    ILogger<SeedProducer> logger,
    bool repeatMessages,
    TimeSpan messageInterval) : BackgroundService
{
    private static readonly DevicePollMessage SolarA =
        new(Guid.Parse("11111111-1111-1111-1111-111111111111"), Manufacturer.AcmeSolar);
    private static readonly DevicePollMessage SolarB =
        new(Guid.Parse("22222222-2222-2222-2222-222222222222"), Manufacturer.AcmeSolar);
    private static readonly DevicePollMessage Car =
        new(Guid.Parse("33333333-3333-3333-3333-333333333333"), Manufacturer.VoltEV);
    private static readonly DevicePollMessage InvalidManufacturer =
        new(SolarB.DeviceId, (Manufacturer)99);

    public static IReadOnlyList<DevicePollMessage> Messages { get; } =
        [SolarA, Car, SolarA, InvalidManufacturer, SolarB, Car, SolarA, SolarB];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            do
            {
                foreach (var message in Messages)
                {
                    await writer.WriteAsync(message, stoppingToken);
                    logger.LogDebug("Queued poll for {Manufacturer} device {DeviceId}",
                        message.Manufacturer, message.DeviceId);

                    if (repeatMessages)
                    {
                        await Task.Delay(messageInterval, timeProvider, stoppingToken);
                    }
                }
            }
            while (repeatMessages && !stoppingToken.IsCancellationRequested);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            writer.TryComplete();
        }
    }
}
