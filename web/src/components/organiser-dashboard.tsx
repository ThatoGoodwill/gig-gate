"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";

type MyEvent = { eventId: string; name: string; role: string; isPublished: boolean; salesStart: string };
type Props = { initialEvents: MyEvent[] };

export function OrganiserDashboard({ initialEvents }: Props) {
  const router = useRouter();
  const [events, setEvents] = useState(initialEvents);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [message, setMessage] = useState("");

  async function createEvent(form: FormData) {
    setBusy(true); setError(""); setMessage("");
    const salesStart = new Date(`${String(form.get("salesStart"))}+02:00`).toISOString();
    const salesEnd = new Date(`${String(form.get("salesEnd"))}+02:00`).toISOString();
    try {
      const response = await fetch("/api/organiser/events", {
        method: "POST", headers: { "content-type": "application/json" },
        body: JSON.stringify({
          name: form.get("name"), description: form.get("description") ?? "", venue: form.get("venue"),
          capacity: Number(form.get("capacity")), salesStart, salesEnd,
        }),
      });
      const body = await response.json();
      if (!response.ok) { setError(body.detail ?? body.title ?? "Could not create the event."); return; }
      setMessage("Draft event created. Add at least one ticket tier before publishing.");
      const refreshed = await fetch("/api/organiser/events", { cache: "no-store" });
      if (refreshed.ok) setEvents(await refreshed.json() as MyEvent[]);
      router.refresh();
    } catch {
      setError("The event service could not be reached.");
    } finally { setBusy(false); }
  }

  async function addTier(eventId: string, form: FormData) {
    setBusy(true); setError(""); setMessage("");
    const price = Number(form.get("priceRand"));
    try {
      const response = await fetch("/api/organiser/tiers", {
        method: "POST", headers: { "content-type": "application/json" },
        body: JSON.stringify({
          eventId, name: form.get("tierName"), priceCents: Math.round(price * 100), allocation: Number(form.get("allocation")),
        }),
      });
      const body = await response.json().catch(() => null);
      if (!response.ok) { setError(body?.detail ?? body?.title ?? "Could not add the ticket tier."); return; }
      setMessage("Ticket tier added. You can add another tier or publish this event.");
      router.refresh();
    } catch {
      setError("The ticket tier service could not be reached.");
    } finally { setBusy(false); }
  }

  async function assignStaff(eventId: string, form: FormData) {
    setBusy(true); setError(""); setMessage("");
    try {
      const response = await fetch("/api/organiser/members", {
        method: "POST", headers: { "content-type": "application/json" },
        body: JSON.stringify({ eventId, email: form.get("email"), role: form.get("role") }),
      });
      const body = response.status === 204 ? null : await response.json().catch(() => null);
      if (!response.ok) { setError(body?.detail ?? body?.title ?? "Could not assign this account."); return; }
      setMessage("Event role assigned. The account can now access the event's staff tools.");
    } catch {
      setError("The staff assignment service could not be reached.");
    } finally { setBusy(false); }
  }

  async function publish(eventId: string) {
    setBusy(true); setError(""); setMessage("");
    try {
      const response = await fetch("/api/organiser/publish", {
        method: "POST", headers: { "content-type": "application/json" }, body: JSON.stringify({ eventId }),
      });
      const body = response.status === 204 ? null : await response.json().catch(() => null);
      if (!response.ok) { setError(body?.detail ?? body?.title ?? "Could not publish this event."); return; }
      setEvents((current) => current.map((event) => event.eventId === eventId ? { ...event, isPublished: true } : event));
      setMessage("Event published. It is now visible in public event discovery.");
      router.refresh();
    } catch {
      setError("The publishing service could not be reached.");
    } finally { setBusy(false); }
  }

  return (
    <div className="organiser-layout">
      <section className="organiser-create">
        <h2>Create an event</h2>
        <p>Start with the event details and sales window. You can add ticket tiers next.</p>
        <form action={createEvent} className="organiser-form">
          <label className="form-field">Event name<input name="name" required maxLength={200} /></label>
          <label className="form-field">Venue<input name="venue" required maxLength={200} /></label>
          <label className="form-field">Description<textarea name="description" rows={3} maxLength={4000} /></label>
          <label className="form-field">Total capacity<input name="capacity" type="number" min={1} max={100000} required /></label>
          <label className="form-field">Ticket sales start (South African time)<input name="salesStart" type="datetime-local" required /></label>
          <label className="form-field">Ticket sales end (South African time)<input name="salesEnd" type="datetime-local" required /></label>
          <button className="primary-button" type="submit" disabled={busy}>{busy ? "Saving…" : "Create draft event"}</button>
        </form>
      </section>

      <section className="organiser-events">
        <h2>Your events</h2>
        {events.length === 0 ? <p className="field-hint">No events yet. Create your first event to get started.</p> : (
          <div className="organiser-event-list">
            {events.map((event) => (
              <article className="organiser-event-card" key={event.eventId}>
                <div className="organiser-event-heading">
                  <div><span className="event-tag">{event.isPublished ? "Published" : "Draft"}</span><h3>{event.name}</h3><p>{event.role}</p></div>
                  {event.isPublished && <Link href={`/events/${event.eventId}`} className="secondary-button button-link">View event</Link>}
                </div>
                {!event.isPublished && (
                  <>
                    <form action={(form) => addTier(event.eventId, form)} className="tier-create-form">
                      <label className="form-field">Tier name<input name="tierName" required maxLength={100} placeholder="General admission" /></label>
                      <label className="form-field">Price (R)<input name="priceRand" type="number" min={0} step="0.01" required /></label>
                      <label className="form-field">Allocation<input name="allocation" type="number" min={1} required /></label>
                      <button className="secondary-button" type="submit" disabled={busy}>Add tier</button>
                    </form>
                    <button className="primary-button" type="button" disabled={busy} onClick={() => publish(event.eventId)}>Publish event</button>
                  </>
                )}
                <form action={(form) => assignStaff(event.eventId, form)} className="member-form">
                  <label className="form-field">Assign staff account<input name="email" type="email" required placeholder="staff@example.com" /></label>
                  <label className="form-field">Event role
                    <select name="role" defaultValue="DoorStaff">
                      <option value="DoorStaff">Door staff</option>
                      <option value="Organiser">Organiser</option>
                    </select>
                  </label>
                  <button className="secondary-button" type="submit" disabled={busy}>Assign role</button>
                </form>
              </article>
            ))}
          </div>
        )}
      </section>
      {error && <p className="form-error" role="alert">{error}</p>}
      {message && <p className="success-message" role="status">{message}</p>}
    </div>
  );
}
