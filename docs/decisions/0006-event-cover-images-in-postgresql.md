# 0006 – Event cover images stored in PostgreSQL

**Status:** Accepted – 17 Dec 2026. Supersedes the earlier filesystem-storage decision recorded as ADR 0005. The earlier decision remains visible in Git history; this is the current active storage decision.

## Problem

The API previously wrote cover images to its container filesystem. Render's ephemeral filesystem does not survive restarts or redeployments, while event rows retain their cover URLs. The web proxy also previously used long-lived caching, which could make an already-visited phone appear to work while a fresh browser received a missing image.

## Decision

- Store validated JPEG, PNG and WebP bytes (maximum 5 MiB, signature checked) in an `EventImages` PostgreSQL table with filename, content type, bytes and creation timestamp.
- Keep the public URL shape `/api/event-images/<guid>.<ext>`; the API serves it at `/api/v1/event-images/{fileName}`.
- Look up PostgreSQL first, then fall back to the legacy uploads folder for files that still exist. Docker Compose retains its named uploads volume only for this legacy fallback; new uploads are not written there.
- Return `Cache-Control: no-store` for missing/invalid images. Successful opaque, never-reused filenames may be cached immutably.
- Upload stores the new image and updates the event URL in a database transaction, then removes the previous database image row.
- The Next.js proxy fetches with `cache: no-store` and does not cache unsuccessful responses.
- Create the table additively at startup because `EnsureCreated` does not add tables to an existing database.

## Consequences

- New covers survive API restarts and redeployments without a paid persistent disk.
- Files already lost from the old ephemeral disk cannot be recovered; affected organisers must re-upload them.
- Image bytes count toward Neon database storage and backups. At larger scale, move the implementation behind the same URL to S3-compatible object storage.
