using System.Threading.Channels;
using DevicePolling.Worker;
using DevicePolling.Worker.Connectors;
using DevicePolling.Worker.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace DevicePolling.Tests;

public class ServiceRegistrationTests
{
    [Fact]
    public async Task Registered_channel_backpressures_after_100_messages()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDevicePolling(
            producer: new DevicePolling.Worker.Messaging.ProducerOptions());
        using var provider = services.BuildServiceProvider();
        var writer = provider.GetRequiredService<ChannelWriter<DevicePollMessage>>();
        var reader = provider.GetRequiredService<ChannelReader<DevicePollMessage>>();
        var messages = Enumerable.Range(0, 101)
            .Select(_ => new DevicePollMessage(Guid.NewGuid(), Manufacturer.VoltEV))
            .ToArray();

        for (var i = 0; i < 100; i++)
        {
            Assert.True(writer.TryWrite(messages[i]));
        }

        Assert.False(writer.TryWrite(messages[100]));
        var blockedWrite = writer.WriteAsync(messages[100]).AsTask();
        Assert.False(blockedWrite.IsCompleted);

        Assert.Equal(messages[0], await reader.ReadAsync());
        await blockedWrite.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(messages[1], await reader.ReadAsync());
    }
}