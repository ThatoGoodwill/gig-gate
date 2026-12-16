import Link from "next/link";
import { cookies } from "next/headers";
import { ArrowRight, Ticket } from "lucide-react";
import { LogoutButton } from "@/components/logout-button";

/** One header for every page. Sign in / Get started only show to visitors who are not signed in. */
export async function SiteHeader({ exploreHref = "/" }: { exploreHref?: string }) {
  const isSignedIn = Boolean((await cookies()).get("giggate_session")?.value);

  return (
    <header className="shell topbar">
      <Link href="/" className="brand" aria-label="GigGate home">
        <span className="brand-mark" aria-hidden="true"><Ticket size={19} strokeWidth={2.6} /></span>
        <span>gig<span className="brand-word-accent">gate</span></span>
      </Link>
      <nav className="nav" aria-label="Main navigation">
        <Link href={exploreHref}>Explore events</Link>
        <Link href="/organiser">Organise</Link>
        <Link href="/door">Door staff</Link>
        <Link href="/tickets">My Tickets</Link>
        {isSignedIn ? (
          <LogoutButton />
        ) : (
          <>
            <Link href="/login">Sign in</Link>
            <Link href="/register" className="nav-cta">Get started <ArrowRight size={15} aria-hidden="true" /></Link>
          </>
        )}
      </nav>
    </header>
  );
}
