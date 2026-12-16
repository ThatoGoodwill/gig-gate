import Link from "next/link";
import Image from "next/image";
import { ArrowRight, CalendarDays, MapPin, Sparkles, Ticket } from "lucide-react";
import { formatSouthAfricanDate, getPublishedEvents } from "@/lib/events";

export const dynamic = "force-dynamic";

export default async function HomePage() {
  const events = await getPublishedEvents();
  const featuredCover = events.find((event) => event.coverImageUrl)?.coverImageUrl;

  return (
    <>
      <header className="shell topbar">
        <Link href="/" className="brand" aria-label="GigGate home">
          <span className="brand-mark" aria-hidden="true"><Ticket size={19} strokeWidth={2.6} /></span>
          <span>gig<span className="brand-word-accent">gate</span></span>
        </Link>
        <nav className="nav" aria-label="Main navigation">
          <Link href="#events">Explore events</Link>
          <Link href="/organiser">Organise</Link>
          <Link href="/door">Door staff</Link>
          <Link href="/tickets">My Tickets</Link>
          <Link href="/login">Sign in</Link>
          <Link href="/register" className="nav-cta">Get started <ArrowRight size={15} aria-hidden="true" /></Link>
        </nav>
      </header>

      <main>
        <section className="home-hero">
          {featuredCover && <Image src={featuredCover} alt="" fill priority sizes="100vw" className="home-hero-background" unoptimized />}
          <div className="hero-grid-glow" aria-hidden="true" />
          <div className="shell hero-inner">
            <div className="hero-copy">
              <div className="eyebrow"><span className="eyebrow-pulse" /> THE NEXT BIG THING STARTS HERE</div>
              <h1>Find your people.<br /><span>Feel the moment.</span></h1>
              <p>
                From hometown link-ups to nights worth remembering,
                discover the events bringing South Africa together.
              </p>
              <div className="hero-actions">
                <Link href="#events" className="primary-button hero-button">Explore events <ArrowRight size={17} /></Link>
                <Link href="/organiser" className="hero-secondary-link">I&apos;m hosting an event</Link>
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
            <span>DISCOVER</span><span className="hero-line" /><span>BOOK</span><span className="hero-line" /><span>SHOW UP</span>
          </div>
        </section>

        <section id="events" className="shell events-section" aria-labelledby="events-heading">
          <div className="section-head events-section-head">
            <div>
              <div className="eyebrow section-eyebrow">MAKE A PLAN</div>
              <h2 id="events-heading">Your next story starts <span>here.</span></h2>
              <p>Find something worth stepping out for.</p>
            </div>
            <span className="event-count"><strong>{events.length.toString().padStart(2, "0")}</strong><span>EVENTS<br />TO EXPLORE</span></span>
          </div>

          <div className="event-grid">
            {events.length === 0 ? (
              <div className="empty-state">
                <div className="empty-state-icon"><Ticket size={25} /></div>
                <h3>The scene is warming up.</h3>
                <p>No events have been published yet. Check back soon or be the first to bring people together.</p>
                <Link href="/organiser" className="secondary-button button-link">Create an event <ArrowRight size={15} /></Link>
              </div>
            ) : events.map((event, index) => (
              <Link className="event-card" href={`/events/${event.id}`} key={event.id}>
                <div className={`event-card-art event-art-${index % 3}`}>
                  {event.coverImageUrl ? (
                    <Image src={event.coverImageUrl} alt={`${event.name} event cover`} fill sizes="(max-width: 680px) 100vw, (max-width: 900px) 50vw, 33vw" className="event-cover-image" unoptimized />
                  ) : (
                    <>
                      <span className="event-art-kicker">GIGGATE PRESENTS</span>
                      <span className="event-art-symbol"><Ticket size={43} strokeWidth={1.1} /></span>
                      <span className="event-art-index">{String(index + 1).padStart(2, "0")}</span>
                      <span className="event-art-bottom">LIVE EXPERIENCES</span>
                    </>
                  )}
                </div>
                <div className="event-card-content">
                  <span className="event-tag"><span className="event-tag-dot" /> Tickets & event info</span>
                  <h3>{event.name}</h3>
                  <p className="event-venue"><MapPin size={14} /> {event.venue}</p>
                  <div className="event-meta">
                    <span><CalendarDays size={14} /> Sales open</span>
                    <span>{formatSouthAfricanDate(event.salesStart)}</span>
                  </div>
                  <span className="event-card-action">View event <ArrowRight size={15} /></span>
                </div>
              </Link>
            ))}
          </div>
        </section>

        <section className="shell host-banner">
          <div className="host-banner-mark"><Ticket size={25} /></div>
          <div><span className="eyebrow">GOT SOMETHING GOING ON?</span><h2>Make it an event. <span>Make it GigGate.</span></h2><p>Bring your crowd together. We&apos;ll help get them through the gate.</p></div>
          <Link href="/organiser" className="secondary-button host-banner-button">Start organising <ArrowRight size={16} /></Link>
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
