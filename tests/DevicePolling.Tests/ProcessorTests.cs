using DevicePolling.Worker.Connectors;
using DevicePolling.Worker.Domain;
using DevicePolling.Worker.Persistence;

namespace DevicePolling.Tests;

public class ProcessorTests
{
    private readonly InMemoryDeviceStateRepository _repository = new();
    private readonly DevicePollMessage _message = new(Guid.NewGuid(), Manufacturer.VoltEV);

    [Fact]
    public async Task Repeated_polls_update_a_single_record()
    {
        var battery = 80;
        var processor = Build.Processor(_repository, new FakeConnector(_ => Task.FromResult(battery--)));

        await processor.ProcessAsync(_message, CancellationToken.None);
        await processor.ProcessAsync(_message, CancellationToken.None);

        var state = Assert.Single(await _repository.GetAllAsync(CancellationToken.None));
        Assert.Equal(79, state.BatteryPercent);
    }

    [Fact]
    public async Task Unsupported_capabilities_are_left_null()
    {
        var processor = Build.Processor(_repository, new FakeConnector(_ => Task.FromResult(50)));

        var state = await processor.ProcessAsync(_message, CancellationToken.None);

        Assert.Null(state.PowerWatts);
        Assert.Null(state.IsOnline);
    }

    [Fact]
    public async Task Failed_poll_keeps_last_good_record()
    {
        var fail = false;
        var processor = Build.Processor(_repository, new FakeConnector(
            _ => fail ? throw new HttpRequestException("boom") : Task.FromResult(60)));
        var saved = await processor.ProcessAsync(_message, CancellationToken.None);

        fail = true;
        await Assert.ThrowsAsync<HttpRequestException>(
            () => processor.ProcessAsync(_message, CancellationToken.None));

        Assert.Equal(saved, await _repository.GetAsync(_message.DeviceId, CancellationToken.None));
    }

    [Fact]
    public async Task Older_reading_does_not_overwrite_newer_one()
    {
        var now = DateTimeOffset.UtcNow;
        var newer = new DeviceState(_message.DeviceId, _message.Manufacturer, 90, null, true, now);

        await _repository.UpsertAsync(newer, CancellationToken.None);
        await _repository.UpsertAsync(
            newer with { BatteryPercent = 10, LastPolledAtUtc = now.AddMinutes(-1) },
            CancellationToken.None);

        Assert.Equal(newer, await _repository.GetAsync(_message.DeviceId, CancellationToken.None));
    }

    [Theory]
    [InlineData(Manufacturer.AcmeSolar, false, true)]
    [InlineData(Manufacturer.VoltEV, true, false)]
    public async Task Real_connectors_fill_only_what_they_support(
        Manufacturer manufacturer, bool hasBattery, bool hasPower)
    {
        var options = new VendorSimulationOptions { Latency = TimeSpan.Zero, AcmeFailEveryNthCall = 0 };
        IDeviceConnector connector = manufacturer == Manufacturer.AcmeSolar
            ? new AcmeSolarConnector(options, TimeProvider.System)
            : new VoltEvConnector(options, TimeProvider.System);

        var state = await Build.Processor(_repository, connector).ProcessAsync(
            _message with { Manufacturer = manufacturer }, CancellationToken.None);

        Assert.Equal(hasBattery, state.BatteryPercent.HasValue);
        Assert.Equal(hasPower, state.PowerWatts.HasValue);
        Assert.True(state.IsOnline.HasValue);
    }

    [Fact]
    public async Task Acme_poll_reads_all_properties_in_one_vendor_call()
    {
        var connector = new AcmeSolarConnector(
            new VendorSimulationOptions
            {
                Latency = TimeSpan.Zero,
                AcmeFailEveryNthCall = 2
            },
            TimeProvider.System);

        var state = await Build.Processor(_repository, connector).ProcessAsync(
            _message with { Manufacturer = Manufacturer.AcmeSolar }, CancellationToken.None);

        Assert.Null(state.BatteryPercent);
        Assert.True(state.PowerWatts.HasValue);
        Assert.True(state.IsOnline.HasValue);
    }

    [Fact]
    public async Task Connector_without_readable_capabilities_is_still_saved()
    {
        var state = await Build.Processor(_repository, new BareConnector())
            .ProcessAsync(_message, CancellationToken.None);

        Assert.Null(state.BatteryPercent);
        Assert.Null(state.PowerWatts);
        Assert.Null(state.IsOnline);
        Assert.Single(await _repository.GetAllAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Polling_never_operates_the_switch()
    {
        var connector = new SwitchSpyConnector();

        await Build.Processor(_repository, connector).ProcessAsync(_message, CancellationToken.None);

        Assert.Equal(0, connector.SwitchCalls);
    }

    [Fact]
    public async Task Timeout_applies_even_when_connector_ignores_the_token()
    {
        var never = new TaskCompletionSource<int>();
        var processor = Build.Processor(
            _repository, new FakeConnector(_ => never.Task), TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAsync<TimeoutException>(
            () => processor.ProcessAsync(_message, CancellationToken.None));

        Assert.Empty(await _repository.GetAllAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Acme_simulated_hang_is_converted_to_a_poll_timeout()
    {
        var connector = new AcmeSolarConnector(
            new VendorSimulationOptions
            {
                Latency = TimeSpan.Zero,
                AcmeFailEveryNthCall = 0,
                AcmeTimeoutEveryNthCall = 1
            },
            TimeProvider.System);
        var processor = Build.Processor(_repository, connector, TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAsync<TimeoutException>(
            () => processor.ProcessAsync(
                _message with { Manufacturer = Manufacturer.AcmeSolar }, CancellationToken.None));

        Assert.Empty(await _repository.GetAllAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Reading_is_stamped_with_the_time_the_poll_started()
    {
        var start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var clock = new ManualTimeProvider(start);
        var connector = new FakeConnector(_ =>
        {
            clock.Now = start.AddSeconds(30); // the vendor call takes 30 seconds
            return Task.FromResult(50);
        });

        var state = await Build.Processor(_repository, connector, clock: clock)
            .ProcessAsync(_message, CancellationToken.None);

        Assert.Equal(start, state.LastPolledAtUtc);
    }
    
    [Fact]
    public async Task Missing_values_do_not_erase_known_ones()
    {
        var now = DateTimeOffset.UtcNow;
        var full = new DeviceState(_message.DeviceId, _message.Manufacturer, 90, null, true, now);
        await _repository.UpsertAsync(full, CancellationToken.None);

        await _repository.UpsertAsync(
            full with { BatteryPercent = null, IsOnline = false, LastPolledAtUtc = now.AddMinutes(1) },
            CancellationToken.None);

        var state = await _repository.GetAsync(_message.DeviceId, CancellationToken.None);
        Assert.Equal(90, state!.BatteryPercent);
        Assert.Equal(false, state.IsOnline);
    }
    
    [Fact]
    public async Task Parallel_writes_leave_the_newest_reading()
    {
        var start = DateTimeOffset.UtcNow;

        await Task.WhenAll(Enumerable.Range(0, 1000).Select(i => Task.Run(() =>
            _repository.UpsertAsync(
                new DeviceState(_message.DeviceId, _message.Manufacturer, i, null, true,
                    start.AddSeconds(i)),
                CancellationToken.None))));

        var state = Assert.Single(await _repository.GetAllAsync(CancellationToken.None));
        Assert.Equal(999, state.BatteryPercent);
    }
    
    [Fact]
    public async Task Empty_device_id_is_rejected()
    {
        var processor = Build.Processor(_repository, new FakeConnector(_ => Task.FromResult(1)));

        await Assert.ThrowsAsync<ArgumentException>(() => processor.ProcessAsync(
            _message with { DeviceId = Guid.Empty }, CancellationToken.None));
    }
    
    [Fact]
    public async Task Snapshot_is_preferred_over_separate_calls()
    {
        var connector = new SnapshotSpyConnector();

        var state = await Build.Processor(_repository, connector)
            .ProcessAsync(_message, CancellationToken.None);

        Assert.Equal(1, connector.SnapshotCalls);
        Assert.Equal(0, connector.BatteryCalls);
        Assert.Equal(42, state.BatteryPercent);
    }
}
