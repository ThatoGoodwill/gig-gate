# 0001 – How reservations avoid overselling

**Status:** Accepted – 11 Dec 2026; clarified 17 Dec 2026

## Decision
The event's total capacity is the single inventory pool shared by every ticket tier. A tier defines a ticket name and price; it does not reserve or own a separate allocation. Customers can buy up to 10 tickets per reservation. Reserve inventory with a single atomic, conditional SQL `UPDATE` on the event row inside a transaction. Only if that update affects one row does the service increment the selected tier's reporting counter and create the ten-minute reservation. Tier allocation remains as a legacy compatibility field, not as an availability limit.

## Options weighed
1. **Count rows, then insert (check-then-act).** Simple, but two requests both see "10 left" and both insert. This is the classic AI-generated bug.
2. **`SELECT ... FOR UPDATE` on the event row, then count.** Correct, serialises everything per event, easy to explain. Holds a lock across application round trips.
3. **Serializable isolation with retries.** Correct but needs retry logic and loses throughput under contention.
4. **Atomic conditional `UPDATE` on the event capacity (chosen).** The database decides in one statement; no lock is held across round trips; rejected requests change nothing.

## Why
With 10 tickets left, 50 simultaneous one-ticket requests across multiple ticket tiers result in exactly 10 successful holds and 40 conflicts. Every tier competes for the same event counter. Sold-out tiers remain visible with a `SOLD OUT` label but are omitted from the purchase selector. The API enforces a maximum of 10 tickets per order; the UI limit is not trusted as a security boundary.

## Cost
Counters are denormalised and must be kept consistent with reservations. Every state transition (reserve, expire, cancel, pay and refund) must adjust event counters and tier reporting counters in the same transaction. A reconciliation test asserts `held`/`sold` equal what the reservation and ticket rows imply.
