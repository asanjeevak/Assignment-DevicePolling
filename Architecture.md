# Architecture and Design Rationale

## Scope and flow

The solution is deliberately a small console assignment, not a production polling platform. Its main path is:

```mermaid
graph LR
  P[Finite producer] --> Q[Channel of poll messages]
  Q --> W[DevicePollingWorker]
  W --> S[DevicePollingService]
  S --> F[IDeviceConnectorFactory]
  F --> C[Capability connector]
  S --> R[IDeviceStateRepository]
  R --> M[In-memory dictionary keyed by DeviceId]
```

This is a small .NET worker demonstration of a poll request becoming one current device state. It uses simulated vendor connectors, a bounded in-process channel, and a process-local repository; it is not a production queue, API integration, or database.

```mermaid
flowchart LR
    SP[SeedProducer] -->|DevicePollMessage| CH[Bounded Channel<br/>capacity 100]
    CH -->|ReadAllAsync| W[PollingWorker<br/>one at a time]
    W --> P[DevicePollProcessor]
    P -->|manufacturer| F[ConnectorFactory]
    F -->|connector| P
    P --> R[DeviceStateReader]
    R -->|snapshot or supported capabilities| V[AcmeSolar / VoltEV]
    V --> R
    R -->|DeviceState| P
    P -->|successful read only| RP[IDeviceStateRepository]
    RP --> D[ConcurrentDictionary<br/>keyed by DeviceId]
```

The host offers two producer modes. Normal `dotnet run --project src/DevicePolling.Worker` continuously cycles `DemoScenarios.All`; Enter cancels the producer, completes the channel, and lets the worker process already-buffered messages before it asks the host to stop. Ctrl+C cancels the host token, including an active poll, and does not promise a queue drain. `dotnet run --project src/DevicePolling.Worker -- --once` writes the fixed seven-message batch, completes the channel, and exits; it does not register the console listener.

The worker owns channel consumption and the per-message failure boundary. The polling service owns the use case: choose a connector, read only its supported telemetry, form a normalized snapshot, and upsert it. Connectors simulate cancellable latency; the VoltEV stub has one deterministic failure ID so failure behavior can be tested reliably.

## Component responsibilities

| Component | Responsibility and boundary |
| --- | --- |
| `SeedProducer` / `DemoScenarios` | Demonstration-only input: fixed messages for one-shot mode or seven named scenarios in continuous mode. It completes the writer when it stops. |
| `Channel<DevicePollMessage>` | Bounded capacity 100, configured for one reader and one writer. Full-channel writes wait; messages are not durable and are not recoverable after process failure. |
| `PollingWorker` | Reads sequentially, invokes the processor, logs success/failure, isolates a failed message, and stops on host cancellation. After normal channel completion it calls `StopApplication`. |
| `DevicePollProcessor` | Validates non-empty `DeviceId`, resolves the vendor connector, applies a read timeout, and calls repository upsert only after a successful read. |
| `ConnectorFactory` | Indexes explicitly injected connectors by the `Manufacturer` enum. Unknown values throw `NotSupportedException`; duplicate registrations fail during dictionary construction. |
| `DeviceStateReader` | Timestamps the poll start, chooses a grouped snapshot when available, otherwise reads only implemented telemetry contracts, then returns normalized `DeviceState`. |
| Manufacturer connectors | Simulate calls, latency, values, and configured failures/cancellation; they do not call real APIs. |
| `IDeviceStateRepository` | Repository boundary. `InMemoryDeviceStateRepository` stores the current state in a `ConcurrentDictionary`; it is not durable. |

The application is intentionally kept in one worker project. DI registration is explicit in `ServiceRegistration`; `Program` is the composition root. The processor and reader are small test seams, not evidence of a multi-service production architecture.

## Connector contracts and actual behavior

The base `IDeviceConnector` identifies the manufacturer. Read and command abilities are composed separately: `IBatteryReporter`, `IPowerReporter`, `IOnlineStatusReporter`, and `ISwitchable`. `ISnapshotReporter` is an optional grouped-read contract. `DeviceSnapshot` uses nullable values to represent fields absent from that vendor response.

| Connector | Implemented contracts | Polling behavior today |
| --- | --- | --- |
| `AcmeSolarConnector` | `IDeviceConnector`, `IPowerReporter`, `IOnlineStatusReporter`, `ISnapshotReporter` | `DeviceStateReader` chooses the snapshot: power and online status are reported, battery is `null`. Simulated latency and every-Nth-call failure are active by default; every-Nth-call hanging is configurable and disabled by default. |
| `VoltEvConnector` | `IDeviceConnector`, `IBatteryReporter`, `IOnlineStatusReporter`, `ISwitchable`, `ISnapshotReporter` | The reader chooses the snapshot: battery and online status are reported, power is `null`. The switch operation is a command and is never invoked by polling. Device IDs can be configured to hang or to throw a vendor-owned cancellation. |

The selection order is **snapshot first, otherwise individual supported capabilities**. Individual fallback calls are sequential. Both production stubs implement `ISnapshotReporter`, so neither uses the fallback path during normal polling; `Snapshot_is_preferred_over_separate_calls` verifies the precedence with a spy. There is no `IDevicePropertiesReporter` in the current source.

## Poll, errors, and cancellation

`DevicePollProcessor` rejects `Guid.Empty`, resolves the manufacturer, creates a timeout token linked to the worker's stopping token, and waits for the read using both that token and `Task.WaitAsync`. A timeout independent of host shutdown becomes `TimeoutException`; the worker logs it and moves to the next message. If a connector ignores cancellation, `WaitAsync` bounds how long the processor waits but cannot terminate the connector's underlying operation. A real HTTP adapter must propagate cancellation and also have an appropriate request timeout.

The worker treats host shutdown cancellation as an exit, vendor-owned cancellation as a per-message cancellation, `HttpRequestException`/timeout as expected failures, invalid IDs and unknown manufacturers as rejected messages, and other exceptions as errors with stack information. It does not retry or dead-letter. A failed read does not upsert partial telemetry; the previous repository state remains unchanged.

## Current-state upsert invariant

The repository is keyed by `DeviceId`. `ConcurrentDictionary.AddOrUpdate` ensures one in-process entry per key; the update delegate is side-effect-free because the dictionary may invoke it more than once. Incoming state replaces current state when its poll-start `LastPolledAtUtc` is equal or later; an older reading is ignored. For an accepted update, a `null` telemetry field retains its previous value, while `0` and `false` are valid replacements. Equal timestamps are accepted, so the latest dictionary update wins the tie.

This is a current-state projection, not history. Null-preservation can leave a retained reading stale and cannot distinguish unsupported, omitted, unavailable, or explicitly cleared. Poll-start UTC timestamps help order overlapping work in one process but are not a cross-host ordering authority. A database implementation would need a unique `DeviceId` key and a provider-appropriate atomic conditional upsert; its behavior must be integration-tested against the chosen provider.

## Patterns and why they fit

| Pattern | Use here | Why this choice | Tradeoff / alternative |
| --- | --- | --- | --- |
| Simple factory | `DeviceConnectorFactory` maps `Manufacturer` to a connector explicitly. | The supported set is small and closed; a switch is obvious, easy to test, and avoids `IServiceProvider` as a service locator. | Adding a manufacturer changes the enum and mapping. A keyed registration/catalog is justified only when the connector set or runtime configuration grows. |
| Capability composition (Interface Segregation) | Connectors implement only battery, power, online, or switch-command and a complete state (which includes all properties) interfaces they actually support. | Consumers can discover the exact supported behavior without a god interface or fake values. Unsupported snapshot readings remain `null`. | The polling service has a small type-check per capability; this is clearer than reflection or a generic capability framework at this scale. |
| Application service | `DevicePollingService` coordinates one device poll independently from channel mechanics. | It gives the use case a focused test seam and keeps transport concerns out of state aggregation. | It is one extra class; putting this logic in the worker is viable only while the use case remains trivial. |
| Repository port + in-memory adapter | `IDeviceStateRepository` separates state operations from the dictionary implementation. | Upsert semantics can be tested without infrastructure, and a durable adapter can replace it later. | State is process-local and lost on exit; this is not database durability or a concurrency guarantee. |
| Producer-consumer | `Channel<DevicePollMessage>` feeds an asynchronous finite worker. | `Channel<T>` is a standard .NET primitive with asynchronous reads and cancellation support, adequate for the assignment's queue substitute. | The sample uses an unbounded channel and one consumer; production throughput/backpressure and durable delivery require explicit design. |

The factory is a small explicit mapping (often called a simple factory), not a claim that every GoF factory variant is needed. The channel worker catches ordinary exceptions per message so a vendor failure does not stop later work; cancellation is rethrown. A failed poll does not upsert a partial snapshot.

## Decision factors and tradeoffs

- **Polling service vs. worker does everything:** choose the service because polling is the application use case and channel consumption is transport. This is easier to unit-test in isolation. The extra class is intentionally only one focused boundary.
- **Switch command vs. state reading:** `ISwitchCommand` represents an action. It cannot prove the device's actual state, so it is not included in the telemetry snapshot. A future status read should be a separate capability.
- **In-memory dictionary vs. SQLite/relational storage:** the dictionary is the smallest mechanism that proves `DeviceId`-keyed upsert and matches the no-database requirement. SQLite can verify relational persistence behavior, but adds a provider and setup. A real durable implementation should enforce a unique device key and perform an atomic upsert in its chosen database; SQLite in-memory behavior alone does not establish SQL Server/PostgreSQL equivalence.
- **Sequential processing vs. concurrency:** the current worker processes one message at a time, so the dictionary needs no synchronization. Parallel consumers would need a thread-safe repository, controlled per-device ordering, and clear handling of overlapping polls.
- **Failure handling vs. retries:** deterministic failure plus continue-on-error demonstrates the requirement. Retries, backoff, dead-lettering, and delivery guarantees are intentionally excluded; they need idempotency and operational policy, not just another catch block.
- **Nullable readings:** `null` means unsupported/not reported; `0` and `false` remain valid values. This avoids conflating capability absence with a real reading.

## SOLID, DRY, and Clean Architecture

- **Single Responsibility:** the worker consumes messages; the polling service performs the poll use case; connectors implement vendor behavior; the repository stores current state.
- **Open/Closed (limited):** capability contracts let polling handle new combinations without a connector-specific branch. The explicit manufacturer enum/factory still changes when adding a manufacturer; a plugin system would be unnecessary for two fixed stubs.
- **Liskov Substitution:** any connector returned through `IDeviceConnectorFactory` can be used by the polling flow; each optional capability is only relied on when that connector implements its contract.
- **Interface Segregation:** battery, power, online status, and switching are separate contracts; no connector is forced to support unrelated operations.
- **Dependency Inversion:** `DevicePollingService` depends on `IDeviceConnectorFactory` and `IDeviceStateRepository` abstractions. `Program.cs` is the composition root and supplies concrete adapters; the service does not locate dependencies globally.
- **DRY:** one polling path handles all manufacturers by capability checks, and one repository upsert operation handles both first writes and updates. Manufacturer values and read methods are not duplicated into separate worker flows.
- **Clean Architecture (principles, not a full layered deployment):** the use case is separated from channel transport and storage implementation, dependencies are injected at the composition root, and ports isolate connector selection and persistence. The assignment intentionally keeps these boundaries in one small project rather than adding Domain/Application/Infrastructure projects, a DI container, or a mediator. Those layers become useful when independent deployment, multiple use cases/adapters, or team ownership justifies the overhead.
## Decisions and trade-offs

| Choice | Why it fits this assignment | Cost / when to revisit |
| --- | --- | --- |
| Capability composition | Avoids a god interface and fake unsupported readings; commands remain separate from telemetry. | Runtime type checks and fixed snapshot precedence are simple now; a capability registry is warranted only if the set becomes dynamic or hard to reason about. |
| Explicit enum-based factory | Dependencies are visible; unknown vendors and duplicate registrations fail clearly without `IServiceProvider` service location. | A new manufacturer requires enum, connector, registration, and tests; dynamic plugin discovery would require a different design. |
| Processor/reader split | Keeps one poll and capability aggregation independently testable from channel mechanics. | A few extra types; reasonable seams for the current flow, not a reason to add multiple projects or a mediator. |
| Bounded `Channel<T>` and sequential worker | Demonstrates async producer/consumer behavior and backpressure with no broker dependency. | One slow vendor delays later messages; no durability, acknowledgement, replay, or cross-process consumption. |
| In-memory current-state repository | Demonstrates an upsert and stale-write rule without database setup. | Volatile and process-local; no database transaction or multi-instance guarantee. |
| All-or-nothing poll | Simple and consistent: a supported read failure leaves the last good record untouched. | A valid field from a partially failed poll is discarded; adopt per-capability partial commits only if the product defines their semantics. |
| Null-preserving merge | Missing values do not erase last-known telemetry. | Can mask stale values and cannot represent explicit clearing; clarify completeness and freshness requirements before changing the model. |

## Test evidence and boundaries

On 2026-12-17, `dotnet test DevicePolling.sln` passed **38 tests: 0 failed, 0 skipped** on `net8.0` (8 connector, 17 processor/repository, 7 worker, 5 producer/listener, and 1 registration/backpressure case). Coverlet reports **88.03% line coverage (265/301)** and **96.77% branch coverage (60/62)**. The top-level `Program.cs` is not executed by the unit-test process; a separate `dotnet run --project src/DevicePolling.Worker -- --once` completed successfully and that observed run saved six messages while isolating one simulated AcmeSolar failure.

## Deliberate limits and next steps

This is not production-ready: the repository is volatile and single-consumer, connector failures are swallowed after isolation (there is no logging), and there is no retry, timeout policy, durable queue, or telemetry. If evolving it, first add structured failure logging and a durable repository with a unique device key; then design bounded concurrency and retry/dead-letter behavior around vendor limits and idempotency. Do not add these until those operating requirements exist.
