using DevicePolling.Worker;
using DevicePolling.Worker.Connectors;
using DevicePolling.Worker.Polling;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddDevicePolling(
    simulation: new VendorSimulationOptions { AcmeTimeoutEveryNthCall = 7 },
    polling: new PollingOptions { PollTimeout = TimeSpan.FromSeconds(1) },
    repeatMessages: true);

await builder.Build().RunAsync();
