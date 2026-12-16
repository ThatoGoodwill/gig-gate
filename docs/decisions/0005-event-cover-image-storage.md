# 0005 – Event cover image storage

**Status:** Accepted – 16 Dec 2026

## Decision
- Organisers upload one cover image per event through an event-scoped, authenticated endpoint.
- Accept JPEG, PNG and WebP only; validate the file signature rather than trusting the browser-provided MIME type. Limit uploads to 5 MB and generate an opaque server-side filename.
- Store image bytes on the API filesystem under GigGate:UploadsPath. Docker Compose mounts a dedicated giggate-event-images named volume at /app/uploads; PostgreSQL stores only the image URL and whether the new event requires artwork.
- Public discovery and event detail responses expose the cover URL. Event cards and detail pages display the image; the first published event with artwork also supplies a subtle homepage hero backdrop. The Next.js same-origin image route proxies reads to the API.
- New events require a cover image before publishing. The additive schema update defaults the requirement to false for existing events, preserving legacy drafts and published events.

## Options weighed
- **Store bytes in PostgreSQL:** rejected because artwork is file content, not relational business data, and would unnecessarily grow database backups.
- **Add MinIO or a cloud object-storage dependency now:** rejected because the agreed demo environment uses local Docker Compose and PostgreSQL. A separate storage service would add setup and operational complexity before it is needed.
- **Use the container's writable layer only:** rejected because container recreation would lose uploaded images. A named volume persists independently of the API container.

## Consequences and limits
- Local Compose uploads survive API container rebuilds and recreation, provided the giggate-event-images volume is retained.
- The database volume remains separate and is not recreated by this feature.
- This filesystem approach suits the single-instance capstone demo. Multi-instance production deployment should move to shared object storage or a persistent shared filesystem, with backup, retention and image-processing policies.
