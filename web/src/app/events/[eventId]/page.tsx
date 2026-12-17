import { SiteHeader } from "@/components/site-header";
import Link from "next/link";
import type { Metadata } from "next";
import { cookies } from "next/headers";
import { notFound } from "next/navigation";
import { api } from "@/api/client";
import { ReservationPanel } from "@/components/reservation-panel";

type EventDetail = {
  id: string;
  name: string;
  description: string;
  venue: string;
  salesStart: string;
  salesEnd: string;
  salesOpen: boolean;
  coverImageUrl?: string | null;
  tiers: { id: string; name: string; priceCents: number; available: number }[];
};

export async function generateMetadata({ params }: { params: Promise<{ eventId: string }> }): Promise<Metadata> {
  const { eventId } = await params;
  const { data, error } = await api.GET("/api/v1/events/{eventId}", {
    params: { path: { eventId } },
  });
  if (error || !data) return { title: "Event not found | GigGate", robots: { index: false, follow: false } };

  const event = data as unknown as EventDetail;
  return {
    title: `${event.name} | GigGate`,
    description: event.description,
    openGraph: {
      title: event.name,
      description: event.description,
      siteName: "GigGate",
      type: "website",
      ...(event.coverImageUrl ? { images: [event.coverImageUrl] } : {}),
    },
  };
}

const date = (value: string) => new Date(value).toLocaleString("en-ZA", {
  dateStyle: "medium",
  timeStyle: "short",
  timeZone: "Africa/Johannesburg",
});
const money = (cents: number) => new Intl.NumberFormat("en-ZA", {
  style: "currency",
  currency: "ZAR",
}).format(cents / 100);

export default async function EventPage({ params }: { params: Promise<{ eventId: string }> }) {
  const { eventId } = await params;
  const { data, error } = await api.GET("/api/v1/events/{eventId}", {
    params: { path: { eventId } },
  });
  if (error || !data) notFound();

  const event = data as unknown as EventDetail;
  const isSignedIn = Boolean((await cookies()).get("giggate_session")?.value);

  return (
    <>
      <SiteHeader />
      <main
        className="shell event-detail"
        style={{
          backgroundImage: event.coverImageUrl
            ? `url("${event.coverImageUrl}")`
            : undefined,
        }}
      >
        <Link href="/" className="back-link">← All events</Link>

        {event.coverImageUrl ? (
          <div className="event-detail-cover">
            <img
              src={event.coverImageUrl}
              alt={`${event.name} event cover`}
            />
          </div>
        ) : null}
        
        <div className="event-detail-grid">
          <section className="event-detail-copy">
            <span className="event-tag">{event.salesOpen ? "Tickets on sale" : "Sales closed"}</span>
            <h1>{event.name}</h1>
            <p className="event-description">{event.description}</p>
            <dl className="event-facts">
              <div><dt>Venue</dt><dd>{event.venue}</dd></div>
              <div><dt>Sales open</dt><dd>{date(event.salesStart)}</dd></div>
              <div><dt>Sales close</dt><dd>{date(event.salesEnd)}</dd></div>
            </dl>
            <section className="tier-list" aria-labelledby="tiers-heading">
              <h2 id="tiers-heading">Ticket options</h2>
              {event.tiers.map((tier) => (
                <div className="tier-row" key={tier.id}>
                  <div><strong>{tier.name}</strong><span>{tier.available > 0 ? "Available" : "SOLD OUT"}</span></div>
                  <strong>{money(tier.priceCents)}</strong>
                </div>
              ))}
            </section>
          </section>
          <ReservationPanel eventId={event.id} tiers={event.tiers} salesOpen={event.salesOpen} isSignedIn={isSignedIn} />
        </div>
      </main>
    </>
  );
}
