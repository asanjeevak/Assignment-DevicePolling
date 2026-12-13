using System.Threading.Channels;
using DevicePolling.Worker.Connectors;
using DevicePolling.Worker.Domain;
using DevicePolling.Worker.Messaging;
using DevicePolling.Worker.Persistence;
using DevicePolling.Worker.Polling;

namespace DevicePolling.Worker;

public static class ServiceRegistration
{
    public static IServiceCollection AddDevicePolling(
        this IServiceCollection services,
        VendorSimulationOptions? simulation = null,
        PollingOptions? polling = null,
        bool repeatMessages = false,
        TimeSpan? messageInterval = null)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(simulation ?? new VendorSimulationOptions());
        services.AddSingleton(polling ?? new PollingOptions());

        // Adding a manufacturer is one new line here.
        services.AddSingleton<IDeviceConnector, AcmeSolarConnector>();
        services.AddSingleton<IDeviceConnector, VoltEvConnector>();
        services.AddSingleton<ConnectorFactory>();

        var channel = Channel.CreateBounded<DevicePollMessage>(
            new BoundedChannelOptions(capacity: 100) { SingleReader = true, SingleWriter = true });
        services.AddSingleton(channel.Reader);
        services.AddSingleton(channel.Writer);

        services.AddSingleton<IDeviceStateRepository, InMemoryDeviceStateRepository>();
        services.AddSingleton<DeviceStateReader>();
        services.AddSingleton<DevicePollProcessor>();

        services.AddHostedService<SeedProducer>(serviceProvider => new SeedProducer(
            channel.Writer,
            serviceProvider.GetRequiredService<TimeProvider>(),
            serviceProvider.GetRequiredService<ILogger<SeedProducer>>(),
            repeatMessages,
            messageInterval ?? TimeSpan.FromMilliseconds(500)));
        services.AddHostedService<PollingWorker>();
        if (repeatMessages)
        {
            services.AddHostedService<ConsoleStopService>();
        }
        return services;
    }
}
