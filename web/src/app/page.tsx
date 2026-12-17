import { SiteHeader } from "@/components/site-header";
import Link from "next/link";
import { ArrowRight, Sparkles, Ticket } from "lucide-react";
import { EventDiscovery } from "@/components/event-discovery";
import { getPublishedEvents } from "@/lib/events";

export const dynamic = "force-dynamic";

export default async function HomePage() {
  const events = await getPublishedEvents();

  return (
    <>
      <SiteHeader />

      <main>
        <section className="home-hero">
          <div className="hero-grid-glow" aria-hidden="true" />
          <div className="shell hero-inner">
            <div className="hero-copy">
              <div className="eyebrow">
                <span className="eyebrow-pulse" /> THE NEXT BIG THING STARTS HERE
              </div>
              <h1>Find your people.<br /><span>Feel the moment.</span></h1>
              <p>
                From hometown link-ups to nights worth remembering,
                discover the events bringing South Africa together.
              </p>
              <div className="hero-actions">
                <Link href="#events" className="primary-button hero-button">
                  Explore events <ArrowRight size={17} />
                </Link>
                <Link href="/organiser" className="hero-secondary-link">
                  I&apos;m hosting an event
                </Link>
              </div>
              <div className="hero-proof">
                <span><Sparkles size={15} /> Discover local experiences</span>
                <i aria-hidden="true" />
                <span><Ticket size={15} /> Keep every ticket close</span>
              </div>
            </div>

            <div className="hero-art" aria-label="Abstract electric-blue event-inspired artwork">
              <div className="hero-art-orbit orbit-one" />
              <div className="hero-art-orbit orbit-two" />
              <div className="hero-art-core"><Ticket size={76} strokeWidth={1.15} /></div>
              <div className="hero-art-label label-top">YOUR NIGHT. YOUR WAY.</div>
              <div className="hero-art-label label-bottom">GATE OPEN <span>●</span></div>
              <div className="hero-art-spark spark-one">✳</div>
              <div className="hero-art-spark spark-two">✦</div>
            </div>
          </div>

          <div className="shell hero-bottomline">
            <span>DISCOVER</span><span className="hero-line" />
            <span>BOOK</span><span className="hero-line" />
            <span>SHOW UP</span>
          </div>
        </section>

        <section
          id="events"
          className="shell events-section"
          aria-labelledby="events-heading"
        >
          <div className="section-head events-section-head">
            <div>
              <div className="eyebrow section-eyebrow">MAKE A PLAN</div>
              <h2 id="events-heading">Your next story starts <span>here.</span></h2>
              <p>Find something worth stepping out for.</p>
            </div>
            <span className="event-count">
              <strong>{events.length.toString().padStart(2, "0")}</strong>
              <span>EVENTS<br />TO EXPLORE</span>
            </span>
          </div>

          {events.length === 0 ? (
            <div className="empty-state">
              <div className="empty-state-icon"><Ticket size={25} /></div>
              <h3>The scene is warming up.</h3>
              <p>
                No events have been published yet. Check back soon or be the
                first to bring people together.
              </p>
              <Link href="/organiser" className="secondary-button button-link">
                Create an event <ArrowRight size={15} />
              </Link>
            </div>
          ) : (
            <EventDiscovery events={events} />
          )}
        </section>

        <section className="shell host-banner">
          <div className="host-banner-mark"><Ticket size={25} /></div>
          <div>
            <span className="eyebrow">GOT SOMETHING GOING ON?</span>
            <h2>Make it an event. <span>Make it GigGate.</span></h2>
            <p>Bring your crowd together. We&apos;ll help get them through the gate.</p>
          </div>
          <Link href="/organiser" className="secondary-button host-banner-button">
            Start organising <ArrowRight size={16} />
          </Link>
        </section>
      </main>

      <footer className="shell footer">
        <Link href="/" className="footer-brand">gig<span>gate</span></Link>
        <span>Made for the moments that bring us together.</span>
        <span>© {new Date().getFullYear()} GigGate</span>
      </footer>
    </>
  );
}
