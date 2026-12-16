# AI use log

I used AI assistants (Claude and ChatGPT) while building GigGate. This log records what I asked for, what I kept, and what I rejected or corrected. **The author must review every line below and add their own entries; the panel will ask about these.**

## What I asked for
- A first pass at the architecture, decision records, and the reservation / webhook / expiry / scan services with their proof tests.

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
6. **Adding a separate object-storage service for event artwork.** Rejected MinIO / a new cloud bucket for this capstone iteration because the agreed environment is the existing local PostgreSQL + Docker Compose stack. Kept image bytes on the API filesystem in a dedicated Docker named volume and stored only the public image path in the event row. Revisit shared object storage before multi-instance production deployment.
7. **Putting image bytes or base64 data in PostgreSQL.** Rejected because event artwork is a file asset, not relational business data; storing it separately keeps the database smaller and lets the API serve validated image files.
8. **Disabling the browser smoke test after the homepage redesign.** Rejected. Updated the stale heading assertions to match the redesigned public homepage instead of removing the test. Updated event-creation test helpers to upload test artwork when the new publish rule was introduced.
