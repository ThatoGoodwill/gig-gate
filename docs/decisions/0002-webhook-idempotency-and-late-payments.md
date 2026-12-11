# 0002 – Webhook idempotency and late payments

**Status:** Accepted – 11 Dec 2026 (late-payment policy corrected the same day to match SRS section 8)

## Decision
1. Verify an HMAC-SHA256 signature over the **raw request bytes** (`t=<unix>,v1=<hex>` over `"<t>.<body>"`, constant-time compare, 5-minute timestamp tolerance) before parsing anything.
2. Insert the provider `event_id` into `WebhookEvents` (primary key) with `ON CONFLICT DO NOTHING`, in the same transaction as the business effect. 0 rows inserted means a duplicate: acknowledge, change nothing. A concurrent duplicate blocks on the first insert's uncommitted key and then sees the conflict, so three parallel deliveries still produce one effect.
3. The event is only recorded when the transaction commits, so a crash mid-way leaves nothing behind and the provider's retry applies it (UC-009 A5).
4. Reservation state is a small machine: `Active -> Paid | Expired`. Each transition is a conditional update (`WHERE "Status" = Active`), so the expiry worker and a payment racing each other produce exactly one winner.
5. **Late payment policy (strict, per SRS section 8):** a payment for an expired reservation is never turned into tickets. It is recorded as a `Refunded` payment plus a `Refund` row. If the worker has not swept the reservation yet, the webhook expires it itself (releasing its hold) before refunding.
6. A second payment for an already-paid reservation (different provider reference) is also refunded. A filtered unique index allows only one `Accepted` payment per reservation (FR-036), enforced by the database.
7. An amount that differs from the reservation total is refunded, never accepted.

## Options weighed
- Dedupe by "SELECT exists, then insert": races under parallel delivery. Rejected.
- Revive the expired hold silently: can oversell. Rejected.
- Re-acquire inventory for a late payer if stock exists, refund only if sold out: kinder to the customer and allowed by FR-035, but it is not the stricter policy the SRS assumes, and it adds a second inventory path that must be proven safe. Deferred; can be added later behind this decision.

## Cost
Some late payers who could have been served are refunded and must buy again. Out-of-order events (e.g. `payment.failed` after `payment.succeeded`) are recorded and ignored rather than applied.
