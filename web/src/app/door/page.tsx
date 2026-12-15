import Link from "next/link";
import { LogoutButton } from "@/components/logout-button";
import { cookies } from "next/headers";
import { redirect } from "next/navigation";
import { DoorScanner } from "@/components/door-scanner";

export const metadata = {
  title: "Door scanning | GigGate",
  robots: { index: false, follow: false },
};

type DoorEvent = { eventId: string; name: string; role: string };

export default async function DoorPage() {
  const token = (await cookies()).get("giggate_session")?.value;
  if (!token) redirect("/login?next=/door");
  const apiUrl = process.env.GIGGATE_API_URL ?? "http://localhost:8080";
  let upstream: Response | null = null;
  try {
    upstream = await fetch(new URL("/api/v1/me/events", apiUrl), {
      headers: { authorization: `Bearer ${token}`, accept: "application/json" },
      cache: "no-store",
    });
  } catch { upstream = null; }
  if (upstream?.status === 401) redirect("/login?next=/door");
  const events: DoorEvent[] = upstream?.ok ? await upstream.json() as DoorEvent[] : [];

  return (
    <>
      <header className="shell topbar">
        <Link href="/" className="brand"><span className="brand-mark">G</span><span>GigGate</span></Link>
        <nav className="nav"><Link href="/">Explore events</Link><Link href="/organiser">Organise</Link><Link href="/tickets">My Tickets</Link><LogoutButton /></nav>
      </header>
      <main className="shell door-page">
        <div className="section-head"><div><h1>Door staff</h1><p>Verify signed tickets and record one-time admission.</p></div></div>
        <DoorScanner events={events} />
      </main>
    </>
  );
}
