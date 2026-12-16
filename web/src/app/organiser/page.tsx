import Link from "next/link";
import { LogoutButton } from "@/components/logout-button";
import { cookies } from "next/headers";
import { redirect } from "next/navigation";
import { OrganiserDashboard } from "@/components/organiser-dashboard";

export const metadata = {
  title: "Organiser dashboard | GigGate",
  robots: { index: false, follow: false },
};

type MyEvent = { eventId: string; name: string; role: string; isPublished: boolean; salesStart: string; coverImageUrl?: string | null };

export default async function OrganiserPage() {
  const token = (await cookies()).get("giggate_session")?.value;
  if (!token) redirect("/login?next=/organiser");

  const apiUrl = process.env.GIGGATE_API_URL ?? "http://localhost:8080";
  let upstream: Response | null = null;
  try {
    upstream = await fetch(new URL("/api/v1/me/events", apiUrl), {
      headers: { authorization: `Bearer ${token}`, accept: "application/json" },
      cache: "no-store",
    });
  } catch { upstream = null; }
  if (upstream?.status === 401) redirect("/login?next=/organiser");
  const events: MyEvent[] = upstream?.ok ? await upstream.json() as MyEvent[] : [];

  return (
    <>
      <header className="shell topbar">
        <Link href="/" className="brand"><span className="brand-mark">G</span><span>GigGate</span></Link>
        <nav className="nav"><Link href="/">Explore events</Link><Link href="/tickets">My Tickets</Link><LogoutButton /></nav>
      </header>
      <main className="shell organiser-page">
        <div className="section-head"><div><h1>Organiser dashboard</h1><p>Create, price and publish your events.</p></div></div>
        <OrganiserDashboard initialEvents={events} />
      </main>
    </>
  );
}
