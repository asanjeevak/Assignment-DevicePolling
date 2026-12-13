# Device polling service: design diagrams

## 1. Use cases

Mermaid has no use case diagram type, so this uses a flowchart.

```mermaid
flowchart LR
    producer([Message producer])
    operator([Operator])
    vendor([Vendor API, simulated])
    subgraph service[Device polling service]
        u1((Request a device poll))
        u2((Poll device state))
        u3((Store current state))
        u4((Handle vendor failure))
        u5((Reject bad message))
        u6((Stop cleanly))
    end
    producer --> u1
    u1 --> u2
    u2 --> vendor
    u2 -. includes .-> u3
    u4 -. extends .-> u2
    u5 -. extends .-> u1
    operator --> u6
```

## 2. Components

```mermaid
flowchart LR
    P[SeedProducer] --> C[[Bounded channel]] --> W[PollingWorker] --> PR[DevicePollProcessor]
    PR --> F[ConnectorFactory]
    PR --> RD[DeviceStateReader]
    PR --> RP[(In-memory repository)]
    F --> A[AcmeSolarConnector]
    F --> V[VoltEvConnector]
    RD --> A
    RD --> V
```

## 3. Classes

```mermaid
classDiagram
    class IDeviceConnector {
        <<interface>>
        +Manufacturer
    }
    class IBatteryReporter {
        <<interface>>
        +GetBatteryPercentAsync()
    }
    class IPowerReporter {
        <<interface>>
        +GetPowerWattsAsync()
    }
    class IOnlineStatusReporter {
        <<interface>>
        +IsOnlineAsync()
    }
    class ISwitchable {
        <<interface>>
        +SetSwitchAsync()
    }
    class ISnapshotReporter {
        <<interface>>
        +GetSnapshotAsync()
    }
    class IDeviceStateRepository {
        <<interface>>
        +UpsertAsync()
        +GetAsync()
        +GetAllAsync()
    }

    IDeviceConnector <|.. AcmeSolarConnector
    IPowerReporter <|.. AcmeSolarConnector
    IOnlineStatusReporter <|.. AcmeSolarConnector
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
    ConnectorFactory o-- IDeviceConnector
    DeviceStateReader ..> DeviceState : builds
```

## 4. Sequence: one poll

```mermaid
sequenceDiagram
    participant P as SeedProducer
    participant C as Channel
    participant W as PollingWorker
    participant PR as DevicePollProcessor
    participant F as ConnectorFactory
    participant R as DeviceStateReader
    participant V as Connector
    participant DB as Repository

    P->>C: WriteAsync(message)
    W->>C: ReadAllAsync
    C-->>W: message
    W->>PR: ProcessAsync(message, token)
    PR->>PR: reject empty DeviceId
    PR->>F: GetConnector(manufacturer)
    F-->>PR: connector
    PR->>R: ReadAsync with timeout
    alt connector has a snapshot
        R->>V: GetSnapshotAsync
        V-->>R: snapshot
    else separate capabilities
        R->>V: call each supported capability
        V-->>R: values
    end
    R-->>PR: DeviceState
    PR->>DB: UpsertAsync
    PR-->>W: DeviceState, logged as SAVED
```

## 5. Sequence: failure, timeout and shutdown

```mermaid
sequenceDiagram
    participant W as PollingWorker
    participant PR as DevicePollProcessor
    participant V as Connector

    W->>PR: ProcessAsync
    PR->>V: read, with linked token
    alt vendor error
        V-->>PR: HttpRequestException
        PR-->>W: log FAILED, continue
    else no answer within the limit
        PR->>PR: timeout token fires
        PR-->>W: TimeoutException, log TIMEOUT, continue
    else operator presses Ctrl+C
        W->>PR: shutdown token cancelled
        PR-->>W: OperationCanceledException, log SHUTDOWN, stop
    end
    Note over W,PR: Nothing is saved in any of these cases
```
