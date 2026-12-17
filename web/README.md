# GigGate Web

Next.js 16 App Router frontend for GigGate.

## Requirements

- Node.js 24.x (matches the Bitcube class demo engine range).
- The GigGate API running locally at the URL configured in `GIGGATE_API_URL`.

## Setup

```bash
cd web
cp .env.example .env.local
npm install
npm run dev
```

Open http://localhost:3000.

## Quality checks

```bash
npm run typecheck
npm run lint
npm test
npm run build
```

## API client generation

The API's committed OpenAPI contract is the source of truth. Once the backend publishes `../openapi/v1.json`, run:

```bash
npm run generate:api
```

Generated types are written to `src/api/schema.d.ts`; do not edit that file manually.

## Dependency policy

All direct dependency versions are pinned exactly (no caret or tilde ranges). Keep Node 24.x and commit the generated `package-lock.json` after running `npm install`.
