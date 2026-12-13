using System.Threading.Channels;
using DevicePolling.Worker;
using DevicePolling.Worker.Connectors;
using DevicePolling.Worker.Domain;
using DevicePolling.Worker.Messaging;
using DevicePolling.Worker.Persistence;
using DevicePolling.Worker.Polling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace DevicePolling.Tests;

public class WorkerTests
{
    private readonly InMemoryDeviceStateRepository _repository = new();
    private readonly Channel<DevicePollMessage> _channel = Channel.CreateUnbounded<DevicePollMessage>();
    private readonly FakeLifetime _lifetime = new();

    private PollingWorker Worker(IDeviceConnector connector, TimeSpan? timeout = null) =>
        new(_channel.Reader, Build.Processor(_repository, connector, timeout), _lifetime,
            NullLogger<PollingWorker>.Instance);

    private void Enqueue(int count)
    {
        for (var i = 0; i < count; i++)
        {
            _channel.Writer.TryWrite(new DevicePollMessage(Guid.NewGuid(), Manufacturer.VoltEV));
        }
    }

    [Theory]
    [InlineData("error")]    // vendor API error
    [InlineData("hang")]     // vendor hangs until our poll timeout
    [InlineData("canceled")] // vendor client's own timeout, not a shutdown
    [InlineData("bug")]      // unexpected exception
    public async Task Worker_continues_after_a_failed_poll(string failure)
    {
        var calls = 0;
        var connector = new FakeConnector(async token =>
        {
            if (++calls > 1) return 70;
            if (failure == "hang") await Task.Delay(Timeout.Infinite, token);
            if (failure == "canceled") throw new TaskCanceledException();
            if (failure == "bug") throw new InvalidOperationException("boom");
            throw new HttpRequestException("boom");
        });
        Enqueue(2);
        _channel.Writer.Complete();
        var worker = Worker(connector, TimeSpan.FromMilliseconds(50));

        await worker.StartAsync(CancellationToken.None);
        await worker.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Single(await _repository.GetAllAsync(CancellationToken.None));
        Assert.True(_lifetime.StopRequested);
    }

    [Fact]
    public async Task Worker_skips_an_unknown_manufacturer()
    {
        _channel.Writer.TryWrite(new DevicePollMessage(Guid.NewGuid(), (Manufacturer)99));
        Enqueue(1);
        _channel.Writer.Complete();
        var worker = Worker(new FakeConnector(_ => Task.FromResult(70)));

        await worker.StartAsync(CancellationToken.None);
        await worker.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Single(await _repository.GetAllAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Worker_stops_when_cancelled_during_a_poll()
    {
        var started = new TaskCompletionSource();
        var connector = new FakeConnector(async token =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            return 0;
        });
        Enqueue(2);
        var worker = Worker(connector);
        await worker.StartAsync(CancellationToken.None);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await worker.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2));

        Assert.True(worker.ExecuteTask!.IsCompletedSuccessfully);
        Assert.Empty(await _repository.GetAllAsync(CancellationToken.None));
        // The second message must still be queued: shutdown means stop, not "fail and carry on".
        Assert.True(_channel.Reader.TryRead(out _));
    }

    [Fact]
    public async Task End_to_end_drains_seeded_messages_into_one_record_per_device()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddDevicePolling(new VendorSimulationOptions { Latency = TimeSpan.Zero });
        using var host = builder.Build();
        // Resolve first: RunAsync disposes the host when it finishes.
        var repository = host.Services.GetRequiredService<IDeviceStateRepository>();

        await host.RunAsync().WaitAsync(TimeSpan.FromSeconds(10));

        var states = await repository.GetAllAsync(CancellationToken.None);
        var expected = SeedProducer.Messages.Select(m => m.DeviceId).Distinct().Count();
        Assert.Equal(expected, states.Count);
    }

    [Fact]
    public async Task Repeating_producer_continues_into_the_next_message_batch()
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
        for (var i = 0; i <= SeedProducer.Messages.Count; i++)
        {
            received.Add(await channel.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
        }
        await producer.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(SeedProducer.Messages[0], received[^1]);
    }
}
