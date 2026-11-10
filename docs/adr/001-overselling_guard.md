# 001. Overselling Guard

## Context
The problem is the existence of a realistic user scenario where multiple requests are expected to land simultaneously, causing the system to oversell certain events.

## Options considered
- A repeated guard, in C#, checking whether there are remaining tickets, and only selling (at the I/O level) if there are any left. - The trade-off is that, in multithreaded/multi-instance systems like RushHour, requests can run simultaneously. For example, a request may pass the conditional check and, right after that, before it writes, another thread/instance consumes the last ticket via I/O, causing an oversell.
- A guard (CAS) at the database level, independent of which request arrives first or of the system's architecture (multiple instances, threads, etc.). - The rule lives at the DB level, which might go against the modern stigma of keeping project config at the code level.

## Decision
Compare-And-Swap (CAS) in SQL.

## Consequences
This makes overselling impossible, but it also makes the rule hard to find, except through this document. In this agentic era, there might be a need to create an interface, or something similar, that indicates in the code that a certain I/O operation is being compared and swapped.

- It prevents overselling by checking, in SQL, at the write level, whether there is any ticket left.

```sql
WITH updated_inventory AS (
    UPDATE inventory
    SET available = available - @quantity
    WHERE event_id = @eventId AND available >= @quantity
    RETURNING available
)
SELECT
    (SELECT available FROM updated_inventory) AS "NewlyAvailable",
    available AS "PreviouslyAvailable"
FROM inventory
WHERE event_id = @eventId
```

- The endpoint has no negative consequences when tickets are sold out, and it does not rely on instance or thread handling, being agnostic to frameworks and infrastructure and relying only on real-time data. This makes it a strong fit for an endpoint that may be requested under high concurrency.
- It is impossible for the same data to be used in concurrent CAS comparisons, because of Postgres row locks. In other words, one action has to wait for the other to finish, and when it does, the waiting action validates against the new value, making the CAS accurate.
