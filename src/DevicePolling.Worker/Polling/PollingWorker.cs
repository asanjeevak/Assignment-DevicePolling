using System.Threading.Channels;
using DevicePolling.Worker.Domain;

namespace DevicePolling.Worker.Polling;

public sealed class PollingWorker(
    ChannelReader<DevicePollMessage> messages,
    DevicePollProcessor processor,
    IHostApplicationLifetime lifetime,
    ILogger<PollingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield(); // let host startup finish before consuming

        try
        {
            await foreach (var message in messages.ReadAllAsync(stoppingToken))
            {
                try
                {
                    var state = await processor.ProcessAsync(message, stoppingToken);
                    logger.LogInformation("Saved {State}", state);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    logger.LogInformation("Poll cancelled during shutdown for {Manufacturer} device {DeviceId}",
                        message.Manufacturer, message.DeviceId);
                    return;
                }
                catch (Exception ex) when (
                    ex is HttpRequestException or TimeoutException or OperationCanceledException)
                {
                    logger.LogWarning("Poll failed for {Manufacturer} device {DeviceId}: {Error}",
                        message.Manufacturer, message.DeviceId, ex.Message);
                }
                catch (Exception ex) // unexpected: keep the stack trace, keep consuming
                {
                    logger.LogError(ex, "Unexpected error for {Manufacturer} device {DeviceId}",
                        message.Manufacturer, message.DeviceId);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("Polling worker stopped.");
            return;
        }

        logger.LogInformation("All messages processed.");
        lifetime.StopApplication();
    }
}
