# 0004 – Identity and event-scoped roles

**Status:** Accepted – 14 Dec 2026

## Decision
- Accounts use email + password. Passwords are hashed with PBKDF2-HMAC-SHA256 (600,000 iterations, 16-byte random salt, stored as `v1.<iterations>.<salt>.<hash>` so the cost can rise later).
- Sign-in returns a signed JWT (HS256, 8 hours). It carries only `sub` and `email`.
- **Roles are not in the token.** They live in `EventMembers (EventId, UserId, Role)` and are looked up on every request by `EventAccess`. A user can be an organiser at one event and door staff at another (SRS section 2).
- Every service method that does event work takes the acting user id and checks the role itself. Endpoints stay thin, so a new endpoint cannot forget the check (NFR-010, NFR-017).
- Errors are `application/problem+json` with a `correlationId` that is also echoed in the `X-Correlation-Id` header and attached to log lines.

## Options weighed
- **Roles as token claims:** one fewer query per request, but removing someone from an event would not take effect until their token expired. For a door scanner that is the wrong trade-off. Rejected.
- **Global roles (user.IsOrganiser):** contradicts the SRS. Rejected.
- **Cookie sessions:** simpler for a browser, but the scanner and any future mobile client want a bearer token. Revisit if the frontend proxies the API.

## Cost
One indexed membership lookup per protected call. Login has no rate limit yet; that is a known gap before any real deployment.
