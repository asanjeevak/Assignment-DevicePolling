using DevicePolling.Worker;
using DevicePolling.Worker.Connectors;
using DevicePolling.Worker.Messaging;
using DevicePolling.Worker.Polling;

var once = args.Contains("--once"); // send the fixed set and exit

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.AddSimpleConsole(o =>
{
    o.SingleLine = true;
    o.TimestampFormat = "HH:mm:ss.fff ";
});

builder.Services.AddDevicePolling(
    new VendorSimulationOptions
    {
        HangingDevices = new HashSet<Guid> { DemoScenarios.HangingCar },
        VendorCancelDevices = new HashSet<Guid> { DemoScenarios.CancellingCar }
    },
    new PollingOptions { PollTimeout = TimeSpan.FromSeconds(2) },
    new ProducerOptions { Continuous = !once });

if (!once)
{
    builder.Services.AddSingleton(Console.In);
    builder.Services.AddHostedService<ConsoleStopListener>();
}

await builder.Build().RunAsync();