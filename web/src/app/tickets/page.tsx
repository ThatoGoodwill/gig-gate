import Link from "next/link";
import { LogoutButton } from "@/components/logout-button";
import { TicketVisual } from "@/components/ticket-visual";
import { cookies } from "next/headers";
import { redirect } from "next/navigation";

export const metadata = {
  title: "My Tickets | GigGate",
  robots: { index: false, follow: false },
};

type Ticket = {
  ticketId: string;
  eventId: string;
  eventName: string;
  venue: string;
  coverImageUrl?: string | null;
  tierName: string;
  priceCents: number;
  orderAmountCents: number;
  currency: string;
  status: string;
  qrPayload: string;
};

const money = (cents: number) => new Intl.NumberFormat("en-ZA", {
  style: "currency",
  currency: "ZAR",
}).format(cents / 100);

export default async function TicketsPage() {
  const token = (await cookies()).get("giggate_session")?.value;
  if (!token) redirect("/login?next=/tickets");

  const apiUrl = process.env.GIGGATE_API_URL ?? "http://localhost:8080";
  let upstream: Response | null = null;
  try {
    upstream = await fetch(new URL("/api/v1/me/tickets", apiUrl), {
      headers: { authorization: `Bearer ${token}`, accept: "application/json" },
      cache: "no-store",
    });
  } catch {
    upstream = null;
  }
  if (upstream?.status === 401) redirect("/login?next=/tickets");
  const tickets: Ticket[] = upstream?.ok ? await upstream.json() as Ticket[] : [];

  return (
    <>
      <header className="shell topbar">
        <Link href="/" className="brand"><span className="brand-mark">G</span><span>GigGate</span></Link>
        <nav className="nav"><Link href="/">Explore events</Link><Link href="/organiser">Organise</Link><Link href="/door">Door staff</Link><LogoutButton /></nav>
      </header>
      <main className="shell tickets-page">
        <div className="section-head">
          <div><h1>My Tickets</h1><p>Your purchased tickets and signed entry codes.</p></div>
          <Link href="/" className="secondary-button button-link">Explore events</Link>
        </div>
        {tickets.length === 0 ? (
          <div className="empty-state">
            <h2>No tickets yet</h2>
            <p>After a payment is confirmed, your tickets will appear here.</p>
            <Link href="/" className="primary-button button-link">Find an event</Link>
          </div>
        ) : (
          <div className="tickets-list">
            {tickets.map((ticket) => (
              <TicketVisual
                key={ticket.ticketId}
                ticketId={ticket.ticketId}
                eventName={ticket.eventName}
                venue={ticket.venue}
                coverImageUrl={ticket.coverImageUrl}
                tierName={ticket.tierName}
                priceCents={ticket.priceCents}
                orderAmountCents={ticket.orderAmountCents}
                currency={ticket.currency}
                status={ticket.status}
                qrPayload={ticket.qrPayload}
              />
            ))}
          </div>
        )}
      </main>
    </>
  );
}
