using DevicePolling.Worker.Connectors;
using DevicePolling.Worker.Domain;

namespace DevicePolling.Tests;

public class ConnectorTests
{
    private static readonly VendorSimulationOptions Fast =
        new() { Latency = TimeSpan.Zero, AcmeFailEveryNthCall = 2 };

    private static ConnectorFactory Factory() => new(
    [
        new AcmeSolarConnector(Fast, TimeProvider.System),
        new VoltEvConnector(Fast, TimeProvider.System)
    ]);

    [Theory]
    [InlineData(Manufacturer.AcmeSolar, typeof(AcmeSolarConnector))]
    [InlineData(Manufacturer.VoltEV, typeof(VoltEvConnector))]
    public void Factory_resolves_connector_for_manufacturer(Manufacturer manufacturer, Type expected)
    {
        Assert.Equal(expected, Factory().GetConnector(manufacturer).GetType());
    }

    [Fact]
    public void Factory_rejects_unknown_manufacturer()
    {
        Assert.Throws<NotSupportedException>(() => Factory().GetConnector((Manufacturer)99));
    }

    [Fact]
    public void Factory_rejects_duplicate_registration()
    {
        var volt = new VoltEvConnector(Fast, TimeProvider.System);

        Assert.Throws<ArgumentException>(() => new ConnectorFactory([volt, volt]));
    }

    [Fact]
    public async Task AcmeSolar_fails_on_every_nth_call()
    {
        var acme = new AcmeSolarConnector(Fast, TimeProvider.System);

        await acme.GetDevicePropertiesAsync(Guid.NewGuid(), CancellationToken.None);

        await Assert.ThrowsAsync<HttpRequestException>(
            () => acme.GetDevicePropertiesAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task Stub_latency_honours_cancellation()
    {
        var slow = new VoltEvConnector(
            new VendorSimulationOptions { Latency = TimeSpan.FromMinutes(1) }, TimeProvider.System);
        using var source = new CancellationTokenSource(TimeSpan.FromMilliseconds(20));

        await Assert.ThrowsAsync<TaskCanceledException>(
            () => slow.GetBatteryPercentAsync(Guid.NewGuid(), source.Token));
    }
}
