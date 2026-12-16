import Link from "next/link";
import Image from "next/image";
import type { Metadata } from "next";
import { cookies } from "next/headers";
import { notFound } from "next/navigation";
import { CalendarDays, MapPin, Clock } from "lucide-react";
import { api } from "@/api/client";
import { SiteHeader } from "@/components/site-header";
import { ReserveTickets } from "@/components/reserve-tickets";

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
  const cheapest = event.tiers.length ? Math.min(...event.tiers.map((tier) => tier.priceCents)) : null;

  return (
    <>
      {/* The event's own uploaded cover becomes the page background. */}
      {event.coverImageUrl && (
        <div className="event-backdrop" aria-hidden="true">
          <Image src={event.coverImageUrl} alt="" fill priority sizes="100vw" className="event-cover-image" unoptimized />
        </div>
      )}
      <SiteHeader />
      <main className="shell event-detail">
        <Link href="/" className="back-link">← All events</Link>
        <section className="event-hero">
          <span className="event-tag">{event.salesOpen ? "Tickets on sale" : "Sales closed"}</span>
          <h1>{event.name}</h1>
          <ul className="event-meta" aria-label="Event details">
            <li><MapPin size={16} aria-hidden="true" /> {event.venue}</li>
            <li><CalendarDays size={16} aria-hidden="true" /> Sales open {date(event.salesStart)}</li>
            <li><Clock size={16} aria-hidden="true" /> Sales close {date(event.salesEnd)}</li>
          </ul>
          {event.description && <p className="event-description">{event.description}</p>}

          <div className="event-cta">
            <ReserveTickets eventId={event.id} tiers={event.tiers} salesOpen={event.salesOpen} isSignedIn={isSignedIn} />
            {cheapest !== null && <span className="event-from-price">From <strong>{money(cheapest)}</strong></span>}
          </div>

          <section className="tier-list" aria-labelledby="tiers-heading">
            <h2 id="tiers-heading">Ticket options</h2>
            {event.tiers.map((tier) => (
              <div className="tier-row" key={tier.id}>
                <div><strong>{tier.name}</strong><span>{tier.available > 0 ? `${tier.available} available` : "Sold out"}</span></div>
                <strong>{money(tier.priceCents)}</strong>
              </div>
            ))}
          </section>
        </section>
      </main>
    </>
  );
}
