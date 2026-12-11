# 0002 – Webhook idempotency and late payments

**Status:** Accepted – 11 Dec 2026

## Decision
1. Verify an HMAC-SHA256 signature over the **raw request body** (constant-time compare, timestamp tolerance) before parsing.
2. Insert the provider `event_id` into `webhook_events` with a **unique index**, in the same transaction as the business effect. A duplicate hits the unique violation (or an `ON CONFLICT DO NOTHING` returning 0 rows) and is acknowledged with 200 without repeating anything.
3. The event is marked processed only when the transaction commits, so a crash mid-way leaves no half-processed record and the provider's retry applies it.
4. Reservation state is a small state machine: `Active -> Paid | Expired`. Transitions are conditional updates (`WHERE status = 'Active'`), so the expiry worker and a payment racing each other produce exactly one winner.
5. **Late payment policy (strict):** a payment for an `Expired` reservation never revives it. We try to re-acquire inventory with the same atomic update as a fresh reservation; if that fails, we record a `Refund` row and issue no ticket.

## Options weighed
- Dedupe in application memory or by checking "exists" first: races under parallel delivery. Rejected.
- Revive the expired hold silently: can oversell, which breaks the one rule that matters. Rejected.
- Always refund late payments, even when stock exists: simpler but punishes the customer needlessly. Rejected in favour of re-acquire-or-refund.

## Cost
Out-of-order events (e.g. `payment.failed` after `payment.succeeded`) need an explicit transition table; unknown transitions are recorded as ignored, not applied.
