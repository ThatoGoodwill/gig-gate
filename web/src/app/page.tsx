import Link from "next/link";
import { CalendarDays, MapPin, Ticket } from "lucide-react";
import { formatSouthAfricanDate, getPublishedEvents } from "@/lib/events";

export const dynamic = "force-dynamic";

export default async function HomePage() {
  const events = await getPublishedEvents();

  return (
    <>
      <header className="shell topbar">
        <Link href="/" className="brand" aria-label="GigGate home">
          <span className="brand-mark">G</span>
          <span>GigGate</span>
        </Link>
        <nav className="nav" aria-label="Main navigation">
          <Link href="#events">Explore events</Link>
          <Link href="/organiser">Organise</Link>
          <Link href="/door">Door staff</Link>
          <Link href="/tickets">My Tickets</Link>
          <Link href="/login">Sign in</Link>
          <Link href="/register" className="nav-cta">Get started</Link>
        </nav>
      </header>

      <main className="shell">
        <section className="hero">
          <div className="eyebrow">Your city. Your people. Your moment.</div>
          <h1>Make room for <span>good times.</span></h1>
          <p>
            Find the events bringing your community together. Book securely,
            keep your tickets close, and get straight to the moments that matter.
          </p>
        </section>

        <section id="events" aria-labelledby="events-heading">
          <div className="section-head">
            <div>
              <h2 id="events-heading">Events worth showing up for</h2>
              <p>Discover what is happening around you.</p>
            </div>
            <span className="event-tag">{events.length} published</span>
          </div>

          <div className="event-grid">
            {events.length === 0 ? (
              <div className="empty-state">
                <Ticket size={26} aria-hidden="true" />
                <h3>No events published yet</h3>
                <p>New events will appear here as soon as organisers publish them.</p>
              </div>
            ) : events.map((event) => (
              <Link className="event-card" href={`/events/${event.id}`} key={event.id}>
                <div>
                  <span className="event-tag">Live event</span>
                  <h3>{event.name}</h3>
                  <p><MapPin size={14} style={{ display: "inline", verticalAlign: "-2px" }} /> {event.venue}</p>
                </div>
                <div className="event-meta">
                  <span><CalendarDays size={13} style={{ display: "inline", verticalAlign: "-2px" }} /> Sales open</span>
                  <span>{formatSouthAfricanDate(event.salesStart)}</span>
                </div>
              </Link>
            ))}
          </div>
        </section>
      </main>

      <footer className="shell footer">
        GigGate · Built for the moments that bring us together.
      </footer>
    </>
  );
}
