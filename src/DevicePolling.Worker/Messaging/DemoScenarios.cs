using DevicePolling.Worker.Domain;

namespace DevicePolling.Worker.Messaging;

public static class DemoScenarios
{
    public static readonly Guid HangingCar = Guid.Parse("44444444-4444-4444-4444-444444444444");
    public static readonly Guid CancellingCar = Guid.Parse("55555555-5555-5555-5555-555555555555");

    private static readonly Guid Solar = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Car = Guid.Parse("33333333-3333-3333-3333-333333333333");

    public static IReadOnlyList<(string Name, DevicePollMessage Message)> All { get; } =
    [
        ("valid solar inverter", new(Solar, Manufacturer.AcmeSolar)),
        ("valid car", new(Car, Manufacturer.VoltEV)),
        ("solar again (AcmeSolar fails some calls)", new(Solar, Manufacturer.AcmeSolar)),
        ("invalid: unknown manufacturer", new(Car, (Manufacturer)99)),
        ("invalid: empty device id", new(Guid.Empty, Manufacturer.VoltEV)),
        ("vendor hangs, expect timeout", new(HangingCar, Manufacturer.VoltEV)),
        ("vendor client cancels", new(CancellingCar, Manufacturer.VoltEV))
    ];
}