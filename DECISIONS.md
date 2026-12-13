# Decisions

## Time spent
About _ hours.

## Three decisions
- **One small interface per capability.** The worker asks each connector what it can do, and anything
  unsupported stays null. I rejected one large interface, which would force connectors to throw
  NotSupportedException, and a flags enum, which can drift from what the code really does.
- **A poll is all or nothing.** If any call fails or times out, I keep the last good record. Saving part
  of a reading would mix old and new values under one timestamp. A vendor error also doesn't mean the
  device is offline.
- **In-memory storage behind a repository.** A ConcurrentDictionary gives one record per device and
  ignores older readings. I rejected EF Core InMemory (it doesn't behave like a relational database)
  and SQLite (more setup than this needs).

## What I'd do next
Retry with backoff and a circuit breaker per vendor, because a failed message is currently dropped.
After that: a durable queue with dead-lettering, a real database and bounded parallel polling.

## How I used AI
I used Claude for design options, the first version of the code and the tests.
One thing I changed, rejected or double-checked: _
