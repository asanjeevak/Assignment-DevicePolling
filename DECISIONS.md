# Decisions

## Time spent
About 1.5 hours on implementation and validation (approximate), 30 minutes on anlaysis/understanding requirements; the rest of the time was spent on implementing the solution, modifications, and running test cases using LLM.

## Three decisions
- **One small interface per capability.** The worker asks each connector what it can do, and anything
  unsupported stays null. I rejected one large interface, which would force connectors to throw
  NotSupportedException.
- **Polling boundary:** `DevicePollingService` owns connector resolution, capability aggregation, and persistence behind `IDeviceConnectorFactory` and `IDeviceStateRepository`; the worker only consumes messages and isolates failures. This adds a focused seam but makes the use case independently testable.
- **A poll is all or nothing.** If any call fails or times out, I keep the last good record. Saving part
  of a reading would mix old and new values under one timestamp. A vendor error also doesn't mean the
  device is offline.
- **Capabilities:** Separate interfaces expose only readings or commands a connector supports; unsupported readings remain `null`. Switching is a command, not evidence of the current on/off state, so it isn't added to the polled snapshot. I have included a DeviceSnapshot as a complete state instead of pulling individual properties.
- **Persistence:** Use an in-memory dictionary keyed by `DeviceId` to demonstrate upsert without database setup. EF Core with in-memory SQLite would test relational constraints more realistically, but adds provider/dependency setup and is not required by the no-database scope. I rejected EF Core InMemory (it doesn't behave like a relational database) and SQLite (it requires more setup than this).

## What I'd do next
Add a durable repository with a unique `DeviceId` key and integration tests against the selected database, while retaining the repository interface.

## How I used AI
I used an AI assistant to clarify the requirements, compare design tradeoffs, implement the solution, and draft tests and decision notes. I reviewed the code and verified the behavior with the test suite and a console run; I kept the simpler in-memory approach instead of implementing both persistence options.
