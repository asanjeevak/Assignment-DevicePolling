namespace DevicePolling.Worker.Messaging;

/// <summary>Enter stops the producer. Ctrl+C is handled by the host and cancels everything.</summary>
public sealed class ConsoleStopListener(
    TextReader input,
    StopSignal stopSignal,
    ILogger<ConsoleStopListener> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Press Enter to stop producing, or Ctrl+C to cancel at once.");

        // ReadLine blocks and can't be cancelled, so run it aside and stop waiting on shutdown.
        var line = await Task.Run(input.ReadLine, stoppingToken).WaitAsync(stoppingToken);

        if (line is not null) // null means there is no console input at all
        {
            stopSignal.Stop();
        }
    }
}