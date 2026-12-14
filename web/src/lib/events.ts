import "server-only";

export type EventSummary = {
  id: string;
  name: string;
  venue: string;
  salesStart: string;
  salesEnd: string;
};

const apiUrl = process.env.GIGGATE_API_URL ?? "http://localhost:8080";

export async function getPublishedEvents(): Promise<EventSummary[]> {
  try {
    const response = await fetch(new URL("/api/v1/events", apiUrl), {
      next: { revalidate: 30 },
      headers: { accept: "application/json" },
    });
    if (!response.ok) return [];
    return (await response.json()) as EventSummary[];
  } catch {
    // Keep the public landing page useful while the local API is not running.
    return [];
  }
}

export function formatSouthAfricanDate(value: string): string {
  return new Intl.DateTimeFormat("en-ZA", {
    dateStyle: "medium",
    timeStyle: "short",
    timeZone: "Africa/Johannesburg",
  }).format(new Date(value));
}
