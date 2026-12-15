import "server-only";

import createClient from "openapi-fetch";
import type { paths } from "./schema";

const baseUrl = process.env.GIGGATE_API_URL ?? "http://localhost:8080";

// Server-only typed client. Browser code must call a same-origin route handler
// rather than exposing the API origin or a bearer token to client-side bundles.
export const api = createClient<paths>({ baseUrl });
