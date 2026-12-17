# AI use log

I used AI assistants (Claude and ChatGPT) while building GigGate. This log records what I asked for, what I kept, and what I rejected or corrected. **The author must review every line below and add their own entries; the panel will ask about these.**

## What I asked for
- A first pass at the architecture, decision records, and the reservation / webhook / expiry / scan services with their proof tests.
- Help reviewing the deployed application, correcting event-image persistence, and improving public event discovery and responsive navigation without removing working flows.

## What I kept
- Atomic conditional `UPDATE` counters for inventory instead of check-then-insert (ADR 0001).
- Webhook idempotency via the provider event id as a primary key, claimed in the same transaction as the effect (ADR 0002).
- HMAC-signed, ids-only QR payloads and a single conditional `UPDATE` for admission (ADR 0003).

## Rejected or corrected
1. **Late payments: re-acquire inventory vs always refund.** The assistant first wrote ADR 0002 so a late payer would be given tickets again if stock remained. That contradicts the SRS (section 8: "stricter initial policy will refund payments associated with expired reservations") and adds a second inventory path to prove safe. Corrected to always refund; the re-acquire option is recorded as deferred.
2. **Test fixture compiled against the wrong xunit major version.** The assistant wrote an `IAsyncLifetime` returning `ValueTask` (xunit v3) while referencing xunit 2.x (`Task`). Caught on review and fixed.
3. **`TreatWarningsAsErrors` on code the assistant could not compile.** Removed so unrelated warnings cannot block the build; revisit once the build is green.
4. **Tests shared one database with no cleanup.** Two tests failed in CI (expected 12 released, got 13; expected 1, got 13) because the expiry sweep correctly released a leftover hold created by another test. The production code was right; the tests lacked isolation. Fixed by truncating all tables before each test.
5. **Test factory that would have removed the web server.** The assistant's first draft of the API test factory removed every hosted service to silence the expiry sweeper, but the web server itself is a hosted service, so every request would have failed. Caught while reviewing before pushing; it now removes only the sweeper.
6. **Initial filesystem-only image storage.** The first implementation wrote event artwork to the API filesystem and used a dedicated Docker named volume so local Compose data survived API container recreation. That was reasonable for the local demo, but it was not durable on Render's ephemeral filesystem: redeployments could remove files while event rows still referenced them. ADR 0005 recorded this initial decision and was later superseded.
7. **Revisiting PostgreSQL image storage.** PostgreSQL byte storage was initially rejected to avoid increasing relational database size. After the deployed environment exposed the ephemeral-filesystem problem, the implementation changed: new validated uploads are stored in the `EventImages` PostgreSQL table and the API keeps a legacy filesystem fallback for older files. ADR 0006 records the current decision. The trade-off is larger database storage and backups; shared object storage remains the preferred future option if image volume or deployment scale grows.
8. **Disabling the browser smoke test after the homepage redesign.** Rejected. Updated the stale heading assertions to match the redesigned public homepage instead of removing the test. Updated event-creation test helpers to upload test artwork when the new publish rule was introduced.

9. **Replacing organiser-entered tier allocations with one shared event inventory.** The first version asked organisers to allocate a separate quantity to every tier. That could strand tickets in one tier while another tier sold out and made the customer-facing allocation count confusing. Changed the rule: organisers set event capacity and tier prices; all tiers compete for the same atomic event-level counter. Added a two-tier, 50-request concurrency proof and a server-side maximum of 10 tickets per order. Existing tier allocation columns remain only for database compatibility; they no longer decide availability.
