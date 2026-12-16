"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";

type MyEvent = { eventId: string; name: string; role: string; isPublished: boolean; salesStart: string };
type Props = { initialEvents: MyEvent[] };
type DialogState = "create" | "tier" | "staff" | null;

export function OrganiserDashboard({ initialEvents }: Props) {
  const router = useRouter();
  const [events, setEvents] = useState(initialEvents);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [message, setMessage] = useState("");
  const [dialog, setDialog] = useState<DialogState>(null);
  const [activeEventId, setActiveEventId] = useState("");

  useEffect(() => {
    if (!dialog) return;
    function closeOnEscape(event: KeyboardEvent) {
      if (event.key === "Escape" && !busy) setDialog(null);
    }
    window.addEventListener("keydown", closeOnEscape);
    return () => window.removeEventListener("keydown", closeOnEscape);
  }, [dialog, busy]);

  function openDialog(next: Exclude<DialogState, null>, eventId = "") {
    setError("");
    setMessage("");
    setActiveEventId(eventId);
    setDialog(next);
  }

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
      setDialog(null);
      setMessage("Draft event created. Add a ticket tier before publishing.");
      const refreshed = await fetch("/api/organiser/events", { cache: "no-store" });
      if (refreshed.ok) setEvents(await refreshed.json() as MyEvent[]);
      router.refresh();
    } catch { setError("The event service could not be reached."); }
    finally { setBusy(false); }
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
      setDialog(null);
      setMessage("Ticket tier added. You can add another tier or publish this event.");
      router.refresh();
    } catch { setError("The ticket tier service could not be reached."); }
    finally { setBusy(false); }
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
      setDialog(null);
      setMessage("Event role assigned. The account can now access the event's staff tools.");
    } catch { setError("The staff assignment service could not be reached."); }
    finally { setBusy(false); }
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
    } catch { setError("The publishing service could not be reached."); }
    finally { setBusy(false); }
  }

  return (
    <>
      <div className="organiser-toolbar">
        <p>Manage your events, ticket tiers and event staff.</p>
        <button className="primary-button" type="button" onClick={() => openDialog("create")}>＋ Create event</button>
      </div>

      <section className="organiser-events organiser-events-full">
        <div className="organiser-list-heading"><div><h2>Your events</h2><p>Drafts and published events in one place.</p></div><span className="organiser-total">{events.length} {events.length === 1 ? "event" : "events"}</span></div>
        {events.length === 0 ? (
          <div className="organiser-empty"><span className="organiser-empty-icon">✦</span><h3>Your next event starts here.</h3><p>Create an event, add ticket options and publish it for everyone to discover.</p><button className="primary-button" type="button" onClick={() => openDialog("create")}>Create your first event</button></div>
        ) : (
          <div className="organiser-event-list">
            {events.map((event) => (
              <article className="organiser-event-card" key={event.eventId}>
                <div className="organiser-event-heading">
                  <div><span className={`event-tag ${event.isPublished ? "event-status-published" : ""}`}>{event.isPublished ? "Published" : "Draft"}</span><h3>{event.name}</h3><p>{event.role}</p></div>
                  <div className="organiser-card-actions">
                    {event.isPublished ? <Link href={`/events/${event.eventId}`} className="secondary-button button-link">View event</Link> : <button className="primary-button" type="button" disabled={busy} onClick={() => publish(event.eventId)}>Publish</button>}
                    <button className="secondary-button" type="button" onClick={() => openDialog("tier", event.eventId)} disabled={busy || event.isPublished}>＋ Ticket tier</button>
                    <button className="secondary-button" type="button" onClick={() => openDialog("staff", event.eventId)} disabled={busy}>＋ Staff</button>
                  </div>
                </div>
              </article>
            ))}
          </div>
        )}
      </section>

      {error && !dialog && <p className="form-error organiser-feedback" role="alert">{error}</p>}
      {message && <p className="success-message organiser-feedback" role="status">{message}</p>}

      {dialog && (
        <div className="compact-modal-backdrop" role="presentation" onMouseDown={(event) => { if (event.target === event.currentTarget && !busy) setDialog(null); }}>
          <section className="compact-modal" role="dialog" aria-modal="true" aria-labelledby="organiser-dialog-title">
            <div className="compact-modal-header">
              <div><span className="eyebrow">GIGGATE ORGANISER</span><h2 id="organiser-dialog-title">{dialog === "create" ? "Create an event" : dialog === "tier" ? "Add ticket tier" : "Assign event staff"}</h2><p>{dialog === "create" ? "Add the essentials. You can manage tickets after creating your draft." : dialog === "tier" ? "Set the ticket name, price and available allocation." : "Give a registered account access to this event."}</p></div>
              <button className="compact-modal-close" type="button" aria-label="Close dialog" onClick={() => setDialog(null)} disabled={busy}>×</button>
            </div>
            {dialog === "create" && (
              <form action={createEvent} className="organiser-form compact-form">
                <label className="form-field">Event name<input name="name" required maxLength={200} placeholder="e.g. Summer Link Up" /></label>
                <label className="form-field">Venue<input name="venue" required maxLength={200} placeholder="Venue and town" /></label>
                <label className="form-field">Description<textarea name="description" rows={2} maxLength={4000} placeholder="What should guests expect?" /></label>
                <label className="form-field">Total capacity<input name="capacity" type="number" min={1} max={100000} required placeholder="e.g. 500" /></label>
                <div className="compact-form-grid">
                  <label className="form-field">Sales start (SAST)<input name="salesStart" type="datetime-local" required /></label>
                  <label className="form-field">Sales end (SAST)<input name="salesEnd" type="datetime-local" required /></label>
                </div>
                <p className="field-hint artwork-storage-note">Event background image uploads will appear here once persistent image storage is connected. Your draft and existing ticket flow remain unchanged.</p>
                {error && <p className="form-error" role="alert">{error}</p>}
                <div className="compact-modal-actions"><button className="secondary-button" type="button" onClick={() => setDialog(null)} disabled={busy}>Cancel</button><button className="primary-button" type="submit" disabled={busy}>{busy ? "Creating…" : "Create draft event"}</button></div>
              </form>
            )}
            {dialog === "tier" && (
              <form action={(form) => addTier(activeEventId, form)} className="organiser-form compact-form">
                <label className="form-field">Tier name<input name="tierName" required maxLength={100} placeholder="General admission" /></label>
                <div className="compact-form-grid"><label className="form-field">Price (R)<input name="priceRand" type="number" min={0} step="0.01" required placeholder="150.00" /></label><label className="form-field">Allocation<input name="allocation" type="number" min={1} required placeholder="100" /></label></div>
                {error && <p className="form-error" role="alert">{error}</p>}
                <div className="compact-modal-actions"><button className="secondary-button" type="button" onClick={() => setDialog(null)} disabled={busy}>Cancel</button><button className="primary-button" type="submit" disabled={busy}>{busy ? "Adding…" : "Add ticket tier"}</button></div>
              </form>
            )}
            {dialog === "staff" && (
              <form action={(form) => assignStaff(activeEventId, form)} className="organiser-form compact-form">
                <label className="form-field">Account email<input name="email" type="email" required placeholder="staff@example.com" /></label>
                <label className="form-field">Event role<select name="role" defaultValue="DoorStaff"><option value="DoorStaff">Door staff</option><option value="Organiser">Organiser</option></select></label>
                {error && <p className="form-error" role="alert">{error}</p>}
                <div className="compact-modal-actions"><button className="secondary-button" type="button" onClick={() => setDialog(null)} disabled={busy}>Cancel</button><button className="primary-button" type="submit" disabled={busy}>{busy ? "Assigning…" : "Assign role"}</button></div>
              </form>
            )}
          </section>
        </div>
      )}
    </>
  );
}
