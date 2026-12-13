namespace DevicePolling.Worker.Messaging;

public sealed class ConsoleStopService(
    IHostApplicationLifetime lifetime,
    ILogger<ConsoleStopService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Polling continuously. Press Enter to stop.");

        try
        {
            var input = await Console.In.ReadLineAsync(stoppingToken);
            logger.LogInformation(input is null
                ? "Console input closed; stopping polling."
                : "Enter pressed; stopping polling.");
            lifetime.StopApplication();
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}