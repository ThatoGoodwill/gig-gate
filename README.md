# GigGate

GigGate is a township-first event ticketing platform. It gives organisers a way to publish events and ticket tiers, customers a short reservation window and a ticket wallet, and assigned door staff a reliable way to admit each ticket once.

The project is built for the Bitcube capstone brief. Money is stored as integer cents (ZAR), timestamps are handled in South African time at the product boundary, and personal data is kept out of operational logs.

## Project status

- ASP.NET Core 10 API with PostgreSQL and EF Core.
- Ten-minute inventory holds with an expiry worker; all ticket tiers share event capacity and the API enforces a maximum of 10 tickets per order.
- Signed mock-payment webhooks with idempotent processing and late-payment refunds.
- Signed QR tickets and atomic single admission.
- Next.js 16 frontend with public event discovery, organiser image uploads, homepage artwork, ticket checkout and door tools.
- OpenAPI 3.1.1 contract at `openapi/v1.json`, served at `/openapi/v1.json`; Scalar reference at `/scalar/v1`.
- PostgreSQL-backed service and HTTP integration tests, including the four capstone concurrency proofs.
- Docker Compose local environment and CI checks.

## Architecture

| Component | Location | Responsibility |
| --- | --- | --- |
| API | `src/GigGate.Api` | Authentication, event discovery/management, reservations, checkout, webhooks, wallet and door scanning |
| Mock payment provider | `src/GigGate.MockPayments` | Accepts simulated payments and sends signed, delayed, duplicated or out-of-order webhooks |
| Web app | `web` | Next.js App Router customer-facing frontend |
| API tests | `tests/GigGate.Api.Tests` | PostgreSQL Testcontainers tests and HTTP-level acceptance proofs |
| Contract | `openapi/v1.json` | Committed API contract used to generate frontend TypeScript types |
| Decisions | `docs/decisions` | Architecture decision records |
| AI log | `docs/ai-log.md` | AI suggestions retained, rejected and corrected during development |

## Run locally with Docker Compose

Requirements: Docker Engine with the Compose plugin.

```bash
cp .env.example .env
docker compose up --build
```

Services:

- Web: http://localhost:3000
- API health: http://localhost:8080/api/v1/health
- OpenAPI JSON: http://localhost:8080/openapi/v1.json
- Scalar API reference: http://localhost:8080/scalar/v1
- Mock payment provider health: http://localhost:8081/health

New event cover uploads are stored as binary data in PostgreSQL's `EventImages` table. Docker Compose retains the separate `giggate-event-images` volume at `/app/uploads` only as a legacy filesystem fallback for older images; new uploads do not depend on that volume. The PostgreSQL volume therefore contains both relational records and new image bytes. Back up the database volume to preserve uploaded artwork. The checked-in `.env.example` contains local-only development secrets. Replace every secret with a strong, unique value before sharing the environment or deploying it. Never commit `.env`.

Stop the services:

```bash
docker compose down
```

Remove the local database volume only when you intentionally want to delete local data:

```bash
docker compose down --volumes
```

## Run the API and tests without Compose

Requirements: .NET SDK 10 and Docker (the integration tests start PostgreSQL through Testcontainers).

Set the required configuration in your shell. These are development-only example values:

```bash
export ConnectionStrings__Default="Host=localhost;Port=5432;Database=giggate;Username=giggate;Password=giggate-local-password"
export Jwt__Secret="giggate-local-jwt-secret-at-least-32-bytes-long"
export GigGate__WebhookSecret="giggate-local-webhook-secret"
export GigGate__QrSecret="giggate-local-qr-secret"
export PaymentProvider__BaseUrl="http://localhost:8081"
```

Start PostgreSQL and the mock provider, then run:

```bash
dotnet restore tests/GigGate.Api.Tests
dotnet build tests/GigGate.Api.Tests --configuration Release
dotnet test tests/GigGate.Api.Tests --configuration Release
```

The API currently creates its schema with EF Core `EnsureCreated()`. EF Core migrations are a known follow-up before production deployment.

## Frontend

Requirements: Node.js 24.x and npm.

```bash
cd web
npm ci
npm run generate:api
npm run typecheck
npm run lint
npm test
npm run build
npx playwright install chromium
npm run test:e2e
npm run dev
```

The frontend includes public event discovery and detail pages, registration and sign-in, a ten-minute reservation and mock-checkout flow, a customer ticket wallet, an organiser dashboard for event creation, ticket-tier setup, publishing and event-scoped staff assignment, and a door-staff screen that accepts a scanned or pasted signed QR payload. Sign-in uses an HttpOnly session cookie and the UI provides sign-out. The door screen currently uses keyboard-wedge/manual input; camera-based QR capture remains follow-up work. The frontend reads the server-side API origin from `GIGGATE_API_URL`. Copy `web/.env.example` to `web/.env.local` for local development. Do not place server secrets in `NEXT_PUBLIC_*` variables.

## Demo walkthrough

1. Start the stack with `docker compose up --build` and open http://localhost:3000.
2. Register an organiser account, open **Organise**, create an event with a future South African sales window and total capacity, upload its JPEG/PNG/WebP cover image (up to 5 MB), add ticket tiers by name and price only, then publish it. GigGate shares capacity across all tiers; organisers do not allocate ticket quantities.
3. Register a separate door-staff account. From the organiser dashboard, assign that account to the event with the **Door staff** role.
4. In a separate browser/private window, register a customer account, open the published event, reserve tickets and continue to mock checkout.
5. Open **My Tickets** after the provider webhook has been processed. Copy the signed entry code.
6. Sign in as the assigned door-staff account, open **Door staff**, choose the event and paste the signed code. A second scan of the same ticket must be refused.

Use separate accounts/browser sessions to demonstrate the event-scoped roles. The local mock provider is intentionally not a real payment processor.

## API overview

All application routes are prefixed with `/api/v1`.

| Method | Route | Access | Purpose |
| --- | --- | --- | --- |
| POST | `/auth/register` | Public | Create an account |
| POST | `/auth/login` | Public | Sign in and receive a bearer token |
| GET | `/events` | Public | List published events |
| GET | `/events/{eventId}` | Public | Read a published event and ticket availability |
| GET | `/me/events` | Signed in | List events managed by the current user |
| POST | `/events` | Signed in | Create an event |
| POST | `/events/{eventId}/tiers` | Event organiser | Add a ticket tier |
| POST | `/events/{eventId}/image` | Event organiser | Upload a JPEG, PNG or WebP event cover (max 5 MB) |
| GET | `/event-images/{fileName}` | Public | Read an uploaded event cover image |
| POST | `/events/{eventId}/publish` | Event organiser | Publish an event |
| GET/POST | `/events/{eventId}/members` | Event organiser | List or assign event-scoped staff |
| POST | `/events/{eventId}/reservations` | Signed in | Create a ten-minute ticket hold |
| POST | `/reservations/{reservationId}/checkout` | Reservation owner | Start mock-provider checkout |
| GET | `/reservations/{reservationId}/payment-status/{providerReference}` | Reservation owner | Read mock-provider status while waiting for the verified webhook |
| GET | `/me/tickets/page` | Signed in | Search, filter and paginate the current user's tickets |
| GET | `/me/tickets` | Signed in | List the current user's issued tickets |
| POST | `/events/{eventId}/scan` | Assigned door staff | Verify and admit a signed QR ticket |
| POST | `/webhooks/payments` | Signed provider signature | Process a payment webhook |
| GET | `/api/v1/health` | Public | API health |

Errors use `application/problem+json` and include a `correlationId`. Reservation amounts and payment amounts are integer ZAR cents. The payment webhook signature is sent in `X-GigGate-Signature`.

## Hard-problem proofs

These are automated integration tests against the real HTTP API and PostgreSQL Testcontainers database. They are not claims based only on mocks.

| Acceptance proof | Test | Expected result |
| --- | --- | --- |
| AC-001: 50 simultaneous reservation requests with 10 tickets available | `AC001_Fifty_simultaneous_reservation_requests_for_the_last_ten_tickets_succeed_exactly_ten_times` | Exactly 10 HTTP 201 responses and 40 HTTP 409 responses; inventory counters remain consistent |
| AC-002: same signed webhook delivered three times | `AC002_The_same_signed_webhook_delivered_three_times_produces_one_payment_and_one_set_of_tickets` | One payment, one webhook ledger entry, and one set of tickets |
| AC-003: payment arrives after hold expiry and sell-out | `AC003_A_late_payment_after_expiry_and_sell_out_is_refunded_and_no_ticket_is_issued` | Late payment is refunded; no ticket is issued to the expired reservation |
| AC-004: simultaneous scans of one ticket | `AC004_Simultaneous_scans_of_the_same_ticket_admit_exactly_one_person` | One scan is admitted; concurrent replays are refused |
| Full payment flow | `A_purchase_through_the_mock_provider_with_duplicate_and_stale_webhooks_ends_in_one_payment_and_one_admission` | Reservation, checkout, mock provider, duplicate/out-of-order webhooks, wallet and door scan complete in one integration test |

Run the proofs with `dotnet test tests/GigGate.Api.Tests --configuration Release`.

## Security and privacy notes

- Secrets are supplied through environment configuration; do not commit real credentials.
- QR payloads contain ticket/event identifiers and an HMAC signature, not customer personal information.
- Event roles are stored per event and checked server-side.
- Duplicate provider events are idempotent; late or invalid payments are not allowed to issue tickets.
- Do not put names, email addresses, phone numbers, QR payloads or payment details in logs, analytics, crash reports or notifications.
- The mock provider is for development and demonstration only. It is not a real payment processor.
- Login rate limiting, EF Core migrations, production secret management and deployment hardening remain production-readiness work.

## Engineering records

- [Architecture decisions](docs/decisions/)
- [AI use log](docs/ai-log.md)
- [OpenAPI contract](openapi/v1.json)

## Proof links

- Repository: https://github.com/ThatoGoodwill/gig-gate
- PR #1 – mock payment service: https://github.com/ThatoGoodwill/gig-gate/pull/1
- PR #2 – accounts, event roles and ticket tiers: https://github.com/ThatoGoodwill/gig-gate/pull/2
- PR #3 – reservation and door API: https://github.com/ThatoGoodwill/gig-gate/pull/3
- PR #4 – frontend: https://github.com/ThatoGoodwill/gig-gate/pull/4

- Live web application: https://giggate-web.onrender.com
- API health: https://giggate-api.onrender.com/api/v1/health
- OpenAPI contract: https://giggate-api.onrender.com/openapi/v1.json
- Interactive API reference: https://giggate-api.onrender.com/scalar/v1
- Mock payment provider health: https://giggate-mock-payments.onrender.com/health

The deployed mock payment provider is for demonstration only; it is not a real payment processor.
