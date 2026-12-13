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

The worker owns channel consumption and the per-message failure boundary. The polling service owns the use case: choose a connector, read only its supported telemetry, form a normalized snapshot, and upsert it. Connectors simulate cancellable latency; the VoltEV stub has one deterministic failure ID so failure behavior can be tested reliably.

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

## Deliberate limits and next steps

This is not production-ready: the repository is volatile and single-consumer, connector failures are swallowed after isolation (there is no logging), and there is no retry, timeout policy, durable queue, or telemetry. If evolving it, first add structured failure logging and a durable repository with a unique device key; then design bounded concurrency and retry/dead-letter behavior around vendor limits and idempotency. Do not add these until those operating requirements exist.
