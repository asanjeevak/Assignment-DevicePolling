# Device Polling Worker — Use Cases, Class and Sequence Design

## 1. Use cases and operating modes

```mermaid
flowchart LR
    Producer([SeedProducer]) -->|publish poll request| Queue[(Bounded in-process channel)]
    Queue --> Consume((Consume one message))
    Consume --> Poll((Validate and poll device))
    Poll --> Vendor[Simulated manufacturer connector]
    Poll -->|successful read only| Save((Upsert current state))
    Poll -.->|failure logged; next message| Consume
    Enter([Operator presses Enter]) --> StopProducer((Stop producer))
    StopProducer --> Complete((Complete channel; drain queued items))
    Complete --> StopHost((Worker requests host stop))
    CtrlC([Ctrl+C / host stopping token]) --> Cancel((Cancel active poll; stop without drain guarantee))
```

`--once` writes the fixed seven-message batch and exits after channel completion; the console listener is not registered. Default execution repeats the seven named `DemoScenarios.All` cases. Enter cancels only the producer through `StopSignal`, which completes the writer; the worker reads the remaining buffered messages and stops the host at normal completion. Ctrl+C cancels the host token, which stops an active poll and does not guarantee draining the buffered tail.

## 2. Component and dependency view

```mermaid
flowchart LR
    SP[SeedProducer] -->|WriteAsync| CH[[Bounded Channel<br/>100; single reader/writer]]
    CH -->|ReadAllAsync| W[PollingWorker]
    W --> P[DevicePollProcessor]
    P --> F[ConnectorFactory]
    F --> A[AcmeSolarConnector]
    F --> V[VoltEvConnector]
    P --> R[DeviceStateReader]
    R --> A
    R --> V
    P --> RP[IDeviceStateRepository]
    RP --> DB[ConcurrentDictionary<br/>one current state per DeviceId]
    CL[ConsoleStopListener] --> SS[StopSignal]
    SS --> SP
    HOST[Host stopping token] -.-> W
```

`ServiceRegistration` registers the channel, connectors, factory, processor, reader, repository, producer, and worker. `Program` chooses `Continuous = !once`, a two-second poll timeout for the demo, and the configured hanging/cancelling VoltEV IDs. `PollingOptions` otherwise defaults to ten seconds. The console listener is wired only for continuous mode.

## 3. Class and contract map

```mermaid
classDiagram
    class IDeviceConnector {
        <<interface>>
        Manufacturer
    }
    class IBatteryReporter {
        <<interface>>
        GetBatteryPercentAsync()
    }
    class IPowerReporter {
        <<interface>>
        GetPowerWattsAsync()
    }
    class IOnlineStatusReporter {
        <<interface>>
        IsOnlineAsync()
    }
    class ISwitchable {
        <<interface>>
        SetSwitchAsync()
    }
    class ISnapshotReporter {
        <<interface>>
        GetSnapshotAsync()
    }
    class IDeviceStateRepository {
        <<interface>>
        UpsertAsync()
        GetAsync()
        GetAllAsync()
    }
    IDeviceConnector <|.. AcmeSolarConnector
    IPowerReporter <|.. AcmeSolarConnector
    IOnlineStatusReporter <|.. AcmeSolarConnector
    ISnapshotReporter <|.. AcmeSolarConnector
    IDeviceConnector <|.. VoltEvConnector
    IBatteryReporter <|.. VoltEvConnector
    IOnlineStatusReporter <|.. VoltEvConnector
    ISwitchable <|.. VoltEvConnector
    ISnapshotReporter <|.. VoltEvConnector
    IDeviceStateRepository <|.. InMemoryDeviceStateRepository
    PollingWorker --> DevicePollProcessor
    DevicePollProcessor --> ConnectorFactory
    DevicePollProcessor --> DeviceStateReader
    DevicePollProcessor --> IDeviceStateRepository
    DeviceStateReader ..> DeviceState : creates
```

Both production connectors implement `ISnapshotReporter`, so the reader uses one grouped request for each current vendor. AcmeSolar's snapshot has power and online status; VoltEV's has battery and online status. The individual capability interfaces remain useful fallback contracts. The reader calls supported fallbacks sequentially. `ISwitchable` is a command and does not participate in polling.

## 4. Sequence: successful poll

```mermaid
sequenceDiagram
    participant Producer as SeedProducer
    participant Channel as Bounded Channel
    participant Worker as PollingWorker
    participant Processor as DevicePollProcessor
    participant Factory as ConnectorFactory
    participant Reader as DeviceStateReader
    participant Vendor as Selected connector
    participant Repo as In-memory repository

    Producer->>Channel: WriteAsync(DevicePollMessage)
    Worker->>Channel: ReadAllAsync(stoppingToken)
    Channel-->>Worker: next message
    Worker->>Processor: ProcessAsync(message, stoppingToken)
    Processor->>Processor: reject Guid.Empty
    Processor->>Factory: GetConnector(Manufacturer)
    Factory-->>Processor: connector (or NotSupportedException)
    Processor->>Reader: ReadAsync(connector, id, linked timeout token)
    alt connector supports ISnapshotReporter
        Reader->>Vendor: GetSnapshotAsync(id, token)
        Vendor-->>Reader: grouped DeviceSnapshot
    else no snapshot reporter
        Reader->>Vendor: Sequential calls for supported capabilities only
        Vendor-->>Reader: supported values
    end
    Note over Reader,Vendor: AcmeSolar and VoltEV both use the snapshot branch today
    Reader-->>Processor: normalized DeviceState, timestamped at poll start
    Processor->>Repo: UpsertAsync after successful read
    Processor-->>Worker: DeviceState
    Worker->>Worker: log SAVED
```

The message carries `DeviceId` and `Manufacturer`. The normalized current state carries nullable battery, power, and online fields plus `LastPolledAtUtc`; switch commands are not polled. An empty ID is rejected before connector resolution. An unregistered manufacturer fails at the factory. Repository upsert is not reached for either condition or for a failed read.

## 5. Sequence: vendor failure, timeout, rejection, and continuation

```mermaid
sequenceDiagram
    participant Worker as PollingWorker
    participant Processor as DevicePollProcessor
    participant Reader as DeviceStateReader
    participant Vendor as Connector
    participant Repo as Repository

    Worker->>Processor: ProcessAsync(message, stoppingToken)
    Processor->>Reader: ReadAsync with linked timeout/shutdown token
    Reader->>Vendor: Snapshot or capability call
    alt vendor HTTP failure
        Vendor-->>Reader: HttpRequestException
        Reader-->>Processor: exception
        Processor-->>Worker: exception; no upsert
        Worker->>Worker: warning log; continue next message
    else poll timeout
        Processor->>Processor: timeout source fires; WaitAsync bounds wait
        Processor-->>Worker: TimeoutException; no upsert
        Worker->>Worker: warning log; continue next message
    else vendor-owned cancellation
        Vendor-->>Processor: OperationCanceledException
        Processor-->>Worker: non-shutdown cancellation
        Worker->>Worker: cancellation log; continue next message
    else host shutdown
        Worker->>Processor: stopping token cancelled
        Processor-->>Worker: cancellation propagates; no upsert
        Worker->>Worker: shutdown log; exit
    end
    Note over Processor,Repo: Failure before a successful read leaves the last saved record unchanged
```

The worker also catches invalid-ID/unknown-manufacturer exceptions as rejected messages, and catches unexpected exceptions with stack information. A vendor call that ignores cancellation may keep running after `WaitAsync` lets the processor stop waiting; cancellation is cooperative, not thread termination.

## 6. Sequence: finite completion, Enter, and Ctrl+C

```mermaid
sequenceDiagram
    participant Operator
    participant Listener as ConsoleStopListener
    participant Signal as StopSignal
    participant Producer as SeedProducer
    participant Channel
    participant Worker as PollingWorker
    participant Host as Host lifetime

    alt finite --once batch
        Producer->>Channel: Write fixed batch
        Producer->>Channel: TryComplete
        Worker->>Channel: ReadAllAsync until completion; drain batch
        Worker->>Host: StopApplication after channel ends
    else Enter in continuous mode
        Operator->>Listener: Enter
        Listener->>Signal: Stop()
        Signal->>Producer: cancel producer token
        Producer->>Channel: TryComplete
        Worker->>Channel: drain queued messages, then finish
        Worker->>Host: StopApplication
    else Ctrl+C / host shutdown
        Host-->>Worker: stopping token cancellation
        Worker->>Worker: cancel active poll and exit
        Note over Worker,Channel: No promise to drain buffered messages
    end
```

The in-memory channel is not durable. Even the normal producer-stop drain only applies while the process remains alive; abrupt failure can lose buffered messages. The test `Worker_stops_when_cancelled_during_a_poll` explicitly verifies that shutdown cancels the active poll and leaves a second message unread.

## 7. Interpreting buffer and poll-order behavior

The channel's 100 slots count buffered messages, not the active poll; a full channel waits for a read and backpressures the producer. Because the worker awaits one poll at a time, a slow connector delays messages behind it. The state timestamp is captured when the read starts; the repository uses it to reject an older-started result that arrives late, but equal timestamps are accepted and wall-clock time is not a cross-host ordering guarantee.
