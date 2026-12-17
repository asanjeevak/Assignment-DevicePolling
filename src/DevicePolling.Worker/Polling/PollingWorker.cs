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

        int saved = 0, notSaved = 0;

        await foreach (var message in messages.ReadAllAsync(stoppingToken))
        {
            var device = $"{message.Manufacturer} {message.DeviceId.ToString()[..8]}";
            try
            {
                var state = await processor.ProcessAsync(message, stoppingToken);
                saved++;
                logger.LogInformation("[SAVED]     {Device} battery={Battery} watts={Watts} online={Online}",
                    device, state.BatteryPercent?.ToString() ?? "n/a", state.PowerWatts?.ToString() ?? "n/a",
                    state.IsOnline?.ToString() ?? "n/a");
                continue;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("[SHUTDOWN]  {Device} poll cancelled, nothing saved", device);
                throw;
            }
            catch (TimeoutException ex)
            {
                logger.LogWarning("[TIMEOUT]   {Device} {Reason}", device, ex.Message);
            }
            catch (OperationCanceledException ex)
            {
                logger.LogWarning("[CANCELLED] {Device} {Reason}", device, ex.Message);
            }
            catch (HttpRequestException ex)
            {
                logger.LogWarning("[FAILED]    {Device} {Reason}", device, ex.Message);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
            {
                logger.LogWarning("[REJECTED]  {Device} {Reason}", device, ex.Message);
            }
            catch (Exception ex) // unexpected: keep the stack trace, keep consuming
            {
                logger.LogError(ex, "[ERROR]     {Device}", device);
            }

            notSaved++;
        }

        logger.LogInformation("Done. saved={Saved} notSaved={NotSaved}", saved, notSaved);
        lifetime.StopApplication();
    }
}
