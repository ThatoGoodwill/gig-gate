import "server-only";

import { api } from "@/api/client";

export { formatSouthAfricanDate } from "./dates";

export type EventSummary = {
  id: string;
  name: string;
  venue: string;
  salesStart: string;
  salesEnd: string;
  coverImageUrl?: string | null;
};

export async function getPublishedEvents(): Promise<EventSummary[]> {
  try {
    const { data, error } = await api.GET("/api/v1/events");
    if (error || !data) return [];

    // The current OpenAPI document describes response status codes but does not
    // yet include response schemas. Keep the API DTO shape explicit at this boundary.
    return data as EventSummary[];
  } catch {
    // Keep the public landing page useful while the local API is not running.
    return [];
  }
}
