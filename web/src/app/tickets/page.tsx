import { SiteHeader } from "@/components/site-header";
import Link from "next/link";
import { TicketWallet } from "@/components/ticket-wallet";
import { cookies } from "next/headers";
import { redirect } from "next/navigation";

export const metadata = {
  title: "My Tickets | GigGate",
  robots: { index: false, follow: false },
};

export default async function TicketsPage() {
  const token = (await cookies()).get("giggate_session")?.value;

  if (!token) redirect("/login?next=/tickets");

  return (
    <>
      <SiteHeader />
      <main className="shell tickets-page">
        <div className="section-head">
          <div>
            <h1>My Tickets</h1>
            <p>Manage your purchased tickets and admission passes.</p>
          </div>

          <Link href="/" className="secondary-button button-link">
            Explore events
          </Link>
        </div>

        <TicketWallet />
      </main>
    </>
  );
}
