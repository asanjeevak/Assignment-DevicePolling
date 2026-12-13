# Device polling worker

Needs the .NET 8 SDK (a newer SDK and runtime also work).

```bash
dotnet build
dotnet test
dotnet run --project src/DevicePolling.Worker
```

The demo continuously cycles through sample poll messages until you press Enter. It includes valid
polls, an unsupported manufacturer, a simulated AcmeSolar API failure, and a simulated call that
exceeds the poll timeout. A bounded in-memory channel applies backpressure; Ctrl+C also cancels the
worker. The `AddDevicePolling` registration defaults to finite mode for hosts and tests that should
finish automatically.

See [ARCHITECTURE.md](ARCHITECTURE.md), [DESIGN.md](DESIGN.md) for the architecture walkthrough, design trade-offs, persistence ordering guidance, and Use case, sequence diagrams..
