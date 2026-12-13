using DevicePolling.Worker.Domain;

namespace DevicePolling.Worker.Connectors;

public sealed class ConnectorFactory(IEnumerable<IDeviceConnector> connectors)
{
    // ToDictionary throws on a duplicate registration, so misconfiguration fails fast.
    private readonly Dictionary<Manufacturer, IDeviceConnector> _connectors =
        connectors.ToDictionary(c => c.Manufacturer);

    public IDeviceConnector GetConnector(Manufacturer manufacturer) =>
        _connectors.TryGetValue(manufacturer, out var connector)
            ? connector
            : throw new NotSupportedException($"No connector registered for '{manufacturer}'.");
}
