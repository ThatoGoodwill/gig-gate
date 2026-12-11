# 0001 – How reservations avoid overselling

**Status:** Accepted – 11 Dec 2026

## Decision
Reserve inventory with a single atomic, conditional SQL `UPDATE` per counter inside one transaction. Each ticket tier and each event keeps a `held` and a `sold` counter. A reservation succeeds only if both `UPDATE ... WHERE sold + held + @qty <= limit` statements affect one row.

## Options weighed
1. **Count rows, then insert (check-then-act).** Simple, but two requests both see "10 left" and both insert. This is the classic AI-generated bug.
2. **`SELECT ... FOR UPDATE` on the event row, then count.** Correct, serialises everything per event, easy to explain. Holds a lock across application round trips.
3. **Serializable isolation with retries.** Correct but needs retry logic and loses throughput under contention.
4. **Atomic conditional `UPDATE` on counters (chosen).** The database decides in one statement; no lock is held across round trips; rejected requests change nothing.

## Why
Under 50 parallel requests for the last 10 tickets, the conditional update lets PostgreSQL's row lock order the writers. Exactly 10 see `rows affected = 1`; the rest see 0 and get a 409. The event-level update is taken first, the tier update second, always in that order, so there are no deadlocks.

## Cost
Counters are denormalised and must be kept consistent with reservations. Every state transition (reserve, expire, pay, refund) must adjust them in the same transaction. A reconciliation test asserts `held`/`sold` equal what the reservation and ticket rows imply.
