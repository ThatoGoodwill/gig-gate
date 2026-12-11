# 0003 – Signed QR tickets and single admission

**Status:** Accepted – 11 Dec 2026

## Decision
- QR payload: `v1.<ticketId>.<eventId>.<base64url(HMAC-SHA256(secret, "v1.<ticketId>.<eventId>"))>`. Contains ids only, no personal data (POPIA).
- Admission is one conditional update: `UPDATE tickets SET status='Admitted', admitted_at=@now, admitted_by=@staff WHERE id=@id AND event_id=@event AND status='Issued'`. Rows affected = 1 means admitted; 0 means rejected (already used, refunded or wrong event).

## Options weighed
- **Asymmetric signatures (Ed25519):** scanner could verify offline without holding a secret. Better for the offline stretch goal, but adds key handling for no must-have gain. Revisit if offline scanning is built.
- **HMAC (chosen):** simple, fast, secret stays on the server; the scanner always calls the API anyway.
- Read-then-write for admission: lets two simultaneous scans both pass. Rejected.

## Cost
A leaked HMAC secret lets anyone forge tickets; the secret lives in environment configuration only and is rotatable via the `v1` prefix.
