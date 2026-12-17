using System.Threading.Channels;
using DevicePolling.Worker.Domain;
using DevicePolling.Worker.Messaging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DevicePolling.Tests;

public class ProducerTests
{
    [Fact]
    public async Task Finite_producer_publishes_fixed_messages_in_order_and_completes_channel()
    {
        var channel = Channel.CreateUnbounded<DevicePollMessage>();
        using var signal = new StopSignal();
        var producer = new SeedProducer(
            channel.Writer,
            new ProducerOptions(),
            signal, TimeProvider.System, NullLogger<SeedProducer>.Instance);

        await producer.StartAsync(CancellationToken.None);
        await producer.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));

        var actual = new List<DevicePollMessage>();
        while (channel.Reader.TryRead(out var message))
        {
            actual.Add(message);
        }

        Assert.Equal(SeedProducer.Messages, actual);
        await channel.Reader.Completion.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Continuous_producer_runs_until_stopped_then_closes_the_channel()
    {
        var channel = Channel.CreateUnbounded<DevicePollMessage>();
        using var signal = new StopSignal();
        var producer = new SeedProducer(
            channel.Writer,
            new ProducerOptions { Continuous = true, Interval = TimeSpan.FromMilliseconds(1) },
            signal, TimeProvider.System, NullLogger<SeedProducer>.Instance);
        await producer.StartAsync(CancellationToken.None);

        for (var i = 0; i < 10; i++) // more than one full cycle of scenarios
        {
            await channel.Reader.ReadAsync();
        }
        signal.Stop();
        await producer.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));

        while (channel.Reader.TryRead(out _)) { }
        await channel.Reader.Completion.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Continuous_producer_stops_when_blocked_by_a_full_channel()
    {
        var channel = Channel.CreateBounded<DevicePollMessage>(1);
        var queued = new DevicePollMessage(Guid.NewGuid(), Manufacturer.VoltEV);
        Assert.True(channel.Writer.TryWrite(queued));
        using var signal = new StopSignal();
        var producer = new SeedProducer(
            channel.Writer,
            new ProducerOptions { Continuous = true, Interval = TimeSpan.Zero },
            signal, TimeProvider.System, NullLogger<SeedProducer>.Instance);

        await producer.StartAsync(CancellationToken.None);
        Assert.False(producer.ExecuteTask!.IsCompleted);
        signal.Stop();
        await producer.ExecuteTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(queued, await channel.Reader.ReadAsync());
        await channel.Reader.Completion.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Theory]
    [InlineData("\n", true)] // Enter
    [InlineData("", false)]  // no console input
    public async Task Listener_stops_the_producer_only_on_enter(string typed, bool stops)
    {
        using var signal = new StopSignal();
        var listener = new ConsoleStopListener(
            new StringReader(typed), signal, NullLogger<ConsoleStopListener>.Instance);

        await listener.StartAsync(CancellationToken.None);
        await listener.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(stops, signal.Token.IsCancellationRequested);
    }
}