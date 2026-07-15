# Architecture Decision Records

One short file per decision made while designing RushHour. The point isn't ceremony,
it's to force to articulate *what* is chosen and *why*.

Suggested format per file (`0001-title.md`, `0002-title.md`, ...):

```
# <number>. <title>

## Context
What problem / constraint forced a decision?

## Options considered
- Option A - trade-offs
- Option B - trade-offs

## Decision
What's picked.

## Consequences
What this makes easy, what it makes hard, what will be revisited later.
```

First candidates to write as it goes:
- how inventory avoids overselling across instances
- how reservations are held (TTL)
- idempotency of the reserve endpoint
- the waiting-room/queue.
