using System.Threading.Channels;
using DevicePolling.Worker.Domain;
using DevicePolling.Worker.Messaging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DevicePolling.Tests;

public class ProducerTests
{
    [Fact]
    public async Task Finite_producer_publishes_all_messages_in_order_and_closes_the_channel()
    {
        var channel = Channel.CreateUnbounded<DevicePollMessage>();
        var producer = new SeedProducer(
            channel.Writer,
            TimeProvider.System,
            NullLogger<SeedProducer>.Instance,
            repeatMessages: false,
            messageInterval: TimeSpan.Zero);

        await producer.StartAsync(CancellationToken.None);
        await producer.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));

        var received = new List<DevicePollMessage>();
        while (channel.Reader.TryRead(out var message))
            received.Add(message);

        Assert.Equal(SeedProducer.Messages, received);
        await channel.Reader.Completion.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Repeating_producer_publishes_subsequent_batches_until_stopped()
    {
        var channel = Channel.CreateBounded<DevicePollMessage>(
            new BoundedChannelOptions(1) { SingleReader = true, SingleWriter = true });
        var producer = new SeedProducer(
            channel.Writer,
            TimeProvider.System,
            NullLogger<SeedProducer>.Instance,
            repeatMessages: true,
            messageInterval: TimeSpan.Zero);
        var received = new List<DevicePollMessage>();

        await producer.StartAsync(CancellationToken.None);
        for (var i = 0; i < SeedProducer.Messages.Count * 2; i++)
        {
            received.Add(await channel.Reader.ReadAsync()
                .AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
        }
        await producer.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

        while (channel.Reader.TryRead(out var message))
            received.Add(message);
        await channel.Reader.Completion.WaitAsync(TimeSpan.FromSeconds(5));

        var expectedBatches = SeedProducer.Messages.Concat(SeedProducer.Messages).ToArray();
        Assert.Equal(expectedBatches, received.Take(expectedBatches.Length));
        Assert.Equal(
            SeedProducer.Messages.Take(received.Count - expectedBatches.Length),
            received.Skip(expectedBatches.Length));
    }
}