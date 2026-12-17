# Decisions

## Time spent
About 1.5 hours on implementation and validation (approximate), 30 minutes on analysis/understanding requirements; the rest of the time was spent on implementing the solution, modifications, and running test cases using LLM.

## Three decisions
- **One small interface per capability.** The worker asks each connector what it can do, and anything unsupported stays null. I rejected one large interface, which would force connectors to throw `NotSupportedException`.
- **Polling boundary:** `DevicePollingService` owns connector resolution, capability aggregation, and persistence behind `IDeviceConnectorFactory` and `IDeviceStateRepository`; the worker only consumes messages and isolates failures. This adds a focused seam but makes the use case independently testable.
- **A poll is all or nothing.** If any call fails or times out, I keep the last good record. Saving part of a reading would mix old and new values under one timestamp. A vendor error also doesn't mean the device is offline.
- **Capabilities:** Separate interfaces expose only readings or commands a connector supports; unsupported readings remain `null`. Switching is a command, not evidence of the current on/off state, so it isn't added to the polled snapshot. I have included a DeviceSnapshot as a complete state instead of pulling individual properties.
- **Persistence:** Use an in-memory dictionary keyed by `DeviceId` to demonstrate upsert without database setup. EF Core with in-memory SQLite would test relational constraints more realistically, but adds provider/dependency setup and is not required by the no-database scope. I rejected EF Core InMemory (it doesn't behave like a relational database) and SQLite (it requires more setup than this).

## What I'd do next
Move the project from `net8.0` to a supported target and consider the `.slnx` format if the toolchain permits it. The .NET 8 end-of-support date was November 10, 2026; as of this revision date, December 17, 2026, that date has passed. Microsoft's current policy lists .NET 10 as supported LTS through November 14, 2028: [official support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core).

Then add a durable repository with a unique `DeviceId` key and provider-specific atomic conditional upsert, with integration tests against the selected database. Keep `IDeviceStateRepository` as the application boundary.

## How I used AI
I used an AI assistant to clarify the requirements, compare design tradeoffs, implement the solution, and draft tests and decision notes. I reviewed the code and verified the behavior with the test suite and a console run; I kept the simpler in-memory approach instead of implementing both persistence options.
