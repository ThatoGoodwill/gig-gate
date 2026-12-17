"use client";

import Link from "next/link";
import Image from "next/image";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";

type MyEvent = { eventId: string; name: string; role: string; isPublished: boolean; salesStart: string; salesEnd: string; description: string; venue: string; capacity: number; coverImageUrl?: string | null };
type Props = { initialEvents: MyEvent[] };
type DialogState = "create" | "edit" | "tier" | "staff" | "image" | "delete" | null;

export function OrganiserDashboard({ initialEvents }: Props) {
  const router = useRouter();
  const [events, setEvents] = useState(initialEvents);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [message, setMessage] = useState("");
  const [dialog, setDialog] = useState<DialogState>(null);
  const [activeEventId, setActiveEventId] = useState("");
  const [coverPreview, setCoverPreview] = useState("");
  const activeEvent = events.find((event) => event.eventId === activeEventId);

  useEffect(() => () => { if (coverPreview) URL.revokeObjectURL(coverPreview); }, [coverPreview]);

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
    setCoverPreview("");
    setDialog(next);
  }

  async function sendCoverImage(eventId: string, file: File) {
    const form = new FormData();
    form.append("file", file);
    return await fetch(`/api/organiser/events/${eventId}/image`, { method: "POST", body: form });
  }

  async function refreshEvents() {
    const refreshed = await fetch("/api/organiser/events", { cache: "no-store" });
    if (refreshed.ok) setEvents(await refreshed.json() as MyEvent[]);
    router.refresh();
  }

  async function createEvent(form: FormData) {
    setBusy(true); setError(""); setMessage("");
    const coverImage = form.get("coverImage");
    if (!(coverImage instanceof File) || coverImage.size === 0) { setError("Choose an event cover image before creating the event."); setBusy(false); return; }
    if (coverImage.size > 5 * 1024 * 1024) { setError("The cover image must be 5 MB or smaller."); setBusy(false); return; }
    const salesStart = new Date(`${String(form.get("salesStart"))}+02:00`).toISOString();
    const salesEnd = new Date(`${String(form.get("salesEnd"))}+02:00`).toISOString();
    try {
      const response = await fetch("/api/organiser/events", {
        method: "POST", headers: { "content-type": "application/json" },
        body: JSON.stringify({ name: form.get("name"), description: form.get("description") ?? "", venue: form.get("venue"), capacity: Number(form.get("capacity")), salesStart, salesEnd }),
      });
      const body = await response.json().catch(() => null);
      if (!response.ok || !body?.id) { setError(body?.detail ?? body?.title ?? "Could not create the event."); return; }
      const imageResponse = await sendCoverImage(String(body.id), coverImage);
      await refreshEvents();
      if (!imageResponse.ok) {
        const imageError = await imageResponse.json().catch(() => null);
        setActiveEventId(String(body.id)); setDialog("image");
        setError(imageError?.detail ?? "The draft was created, but its image upload failed. Choose the image again.");
        return;
      }
      setDialog(null);
      setMessage("Draft event and cover image saved. Add a ticket tier before publishing.");
    } catch { setError("The event service could not be reached."); }
    finally { setBusy(false); }
  }

  async function updateEvent(eventId: string, form: FormData) {
    setBusy(true); setError(""); setMessage("");
    try {
      const salesStart = new Date(`${String(form.get("salesStart"))}+02:00`).toISOString();
      const salesEnd = new Date(`${String(form.get("salesEnd"))}+02:00`).toISOString();
      const response = await fetch(`/api/organiser/events/${eventId}`, {
        method: "PUT",
        headers: { "content-type": "application/json" },
        body: JSON.stringify({
          name: form.get("name"),
          description: form.get("description") ?? "",
          venue: form.get("venue"),
          capacity: Number(form.get("capacity")),
          salesStart,
          salesEnd,
        }),
      });
      const body = response.status === 204 ? null : await response.json().catch(() => null);
      if (!response.ok) {
        setError(body?.detail ?? body?.title ?? "Could not update the event.");
        return;
      }
      setDialog(null);
      setMessage("Event details updated successfully.");
      await refreshEvents();
    } catch {
      setError("The event service could not be reached.");
    } finally {
      setBusy(false);
    }
  }

  async function uploadCover(eventId: string, form: FormData) {
    const file = form.get("coverImage");
    if (!(file instanceof File) || file.size === 0) { setError("Choose an image to upload."); return; }
    if (file.size > 5 * 1024 * 1024) { setError("The cover image must be 5 MB or smaller."); return; }
    setBusy(true); setError(""); setMessage("");
    try {
      const response = await sendCoverImage(eventId, file);
      const body = await response.json().catch(() => null);
      if (!response.ok) { setError(body?.detail ?? body?.title ?? "Could not upload the cover image."); return; }
      setEvents((current) => current.map((event) => event.eventId === eventId ? { ...event, coverImageUrl: body.coverImageUrl } : event));
      setDialog(null); setMessage("Event cover image saved."); await refreshEvents();
    } catch { setError("The image service could not be reached."); }
    finally { setBusy(false); }
  }

  async function addTier(eventId: string, form: FormData) {
    setBusy(true); setError(""); setMessage("");
    const price = Number(form.get("priceRand"));
    const allocation = Number(form.get("allocation"));
    try {
      const response = await fetch("/api/organiser/tiers", {
        method: "POST", headers: { "content-type": "application/json" },
        body: JSON.stringify({
          eventId, name: form.get("tierName"), priceCents: Math.round(price * 100), allocation,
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

  async function deleteEvent(eventId: string) {
    const event = events.find((item) => item.eventId === eventId);
    if (!event) return;

    setBusy(true); setError(""); setMessage("");
    try {
      const response = await fetch(`/api/organiser/events/${eventId}`, { method: "DELETE" });
      const body = response.status === 204 ? null : await response.json().catch(() => null);
      if (!response.ok) {
        setError(body?.detail ?? body?.title ?? "Could not delete the event.");
        return;
      }
      setEvents((current) => current.filter((item) => item.eventId !== eventId));
      setDialog(null);
      setMessage("Event deleted.");
      router.refresh();
    } catch {
      setError("The event service could not be reached.");
    } finally {
      setBusy(false);
    }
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
                  <div className="organiser-event-identity">{event.coverImageUrl && <Image src={event.coverImageUrl} alt="" width={76} height={58} className="organiser-event-thumb" unoptimized />}<div><span className={`event-tag ${event.isPublished ? "event-status-published" : ""}`}>{event.isPublished ? "Published" : "Draft"}</span><h3>{event.name}</h3><p>{event.role}</p></div></div>
                  <div className="organiser-card-actions">
                    {event.isPublished ? <Link href={`/events/${event.eventId}`} className="secondary-button button-link">View event</Link> : <button className="primary-button" type="button" disabled={busy || !event.coverImageUrl} onClick={() => publish(event.eventId)}>Publish</button>}<button className="secondary-button" type="button" disabled={busy} onClick={() => openDialog("image", event.eventId)}>{event.coverImageUrl ? "Change cover" : "＋ Cover image"}</button>
                    <button className="secondary-button" type="button" onClick={() => openDialog("tier", event.eventId)} disabled={busy || event.isPublished}>＋ Ticket tier</button>
                    <button className="secondary-button" type="button" onClick={() => openDialog("staff", event.eventId)} disabled={busy}>＋ Staff</button>
                    {event.role === "Organiser" && <button className="secondary-button" type="button" onClick={() => openDialog("edit", event.eventId)} disabled={busy}>Edit</button>}
                    {event.role === "Organiser" && <button className="secondary-button" type="button" onClick={() => openDialog("delete", event.eventId)} disabled={busy}>Delete</button>}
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
              <div><span className="eyebrow">GIGGATE ORGANISER</span><h2 id="organiser-dialog-title">{dialog === "create" ? "Create an event" : dialog === "edit" ? "Edit event details" : dialog === "tier" ? "Add ticket tier" : dialog === "image" ? "Event cover image" : dialog === "delete" ? "Delete event?" : "Assign event staff"}</h2><p>{dialog === "create" ? "Add the essentials and choose the image guests will see." : dialog === "edit" ? "Update the event information and sales window." : dialog === "tier" ? "Set the ticket name and price. GigGate manages availability from the event capacity." : dialog === "image" ? "Upload a JPEG, PNG or WebP image up to 5 MB." : dialog === "delete" ? "Review this action before permanently removing the event." : "Give a registered account access to this event."}</p></div>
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
                <label className="form-field">Event cover image (required)<input name="coverImage" type="file" accept="image/jpeg,image/png,image/webp" required onChange={(event) => { const file = event.target.files?.[0]; setCoverPreview(file ? URL.createObjectURL(file) : ""); }} /><span className="field-hint">JPEG, PNG or WebP · maximum 5 MB</span></label>{coverPreview && <Image src={coverPreview} alt="Selected event cover preview" width={466} height={180} className="cover-image-preview" unoptimized />}
                {error && <p className="form-error" role="alert">{error}</p>}
                <div className="compact-modal-actions"><button className="secondary-button" type="button" onClick={() => setDialog(null)} disabled={busy}>Cancel</button><button className="primary-button" type="submit" disabled={busy}>{busy ? "Creating…" : "Create draft event"}</button></div>
              </form>
            )}
            {dialog === "delete" && activeEvent && (
              <div className="organiser-form compact-form">
                <p>
                  You are about to permanently delete <strong>{activeEvent.name}</strong>.
                  This action cannot be undone.
                </p>
                <p className="field-hint">
                  Events with issued tickets or payment history cannot be deleted.
                  Their financial records must be preserved.
                </p>
                {error && <p className="form-error" role="alert">{error}</p>}
                <div className="compact-modal-actions">
                  <button
                    className="secondary-button"
                    type="button"
                    onClick={() => setDialog(null)}
                    disabled={busy}
                  >
                    Cancel
                  </button>
                  <button
                    className="primary-button"
                    type="button"
                    onClick={() => deleteEvent(activeEvent.eventId)}
                    disabled={busy}
                  >
                    {busy ? "Deleting…" : "Delete event"}
                  </button>
                </div>
              </div>
            )}
            {dialog === "edit" && activeEvent && (
              <form action={(form) => updateEvent(activeEvent.eventId, form)} className="organiser-form compact-form">
                <label className="form-field">Event name<input name="name" required maxLength={200} defaultValue={activeEvent.name} /></label>
                <label className="form-field">Venue<input name="venue" required maxLength={200} defaultValue={activeEvent.venue} /></label>
                <label className="form-field">Description<textarea name="description" rows={2} maxLength={4000} defaultValue={activeEvent.description} /></label>
                <label className="form-field">Total capacity<input name="capacity" type="number" min={1} max={100000} required defaultValue={activeEvent.capacity} /></label>
                <div className="compact-form-grid">
                  <label className="form-field">Sales start (SAST)<input name="salesStart" type="datetime-local" required defaultValue={new Date(new Date(activeEvent.salesStart).getTime() + 2 * 60 * 60 * 1000).toISOString().slice(0, 16)} /></label>
                  <label className="form-field">Sales end (SAST)<input name="salesEnd" type="datetime-local" required defaultValue={new Date(new Date(activeEvent.salesEnd).getTime() + 2 * 60 * 60 * 1000).toISOString().slice(0, 16)} /></label>
                </div>
                {error && <p className="form-error" role="alert">{error}</p>}
                <div className="compact-modal-actions"><button className="secondary-button" type="button" onClick={() => setDialog(null)} disabled={busy}>Cancel</button><button className="primary-button" type="submit" disabled={busy}>{busy ? "Saving…" : "Save event changes"}</button></div>
              </form>
            )}
            {dialog === "image" && (
              <form action={(form) => uploadCover(activeEventId, form)} className="organiser-form compact-form">
                <label className="form-field">Choose cover image<input name="coverImage" type="file" accept="image/jpeg,image/png,image/webp" required onChange={(event) => { const file = event.target.files?.[0]; setCoverPreview(file ? URL.createObjectURL(file) : ""); }} /><span className="field-hint">JPEG, PNG or WebP · maximum 5 MB</span></label>
                {coverPreview && <Image src={coverPreview} alt="Selected event cover preview" width={466} height={180} className="cover-image-preview" unoptimized />}
                {error && <p className="form-error" role="alert">{error}</p>}
                <div className="compact-modal-actions"><button className="secondary-button" type="button" onClick={() => setDialog(null)} disabled={busy}>Cancel</button><button className="primary-button" type="submit" disabled={busy}>{busy ? "Uploading…" : "Save cover image"}</button></div>
              </form>
            )}
            {dialog === "tier" && (
              <form action={(form) => addTier(activeEventId, form)} className="organiser-form compact-form">
                <label className="form-field">Tier name<input name="tierName" required maxLength={100} placeholder="General admission" /></label>
                <label className="form-field">Ticket price (R)<input name="priceRand" type="number" min={0} step="0.01" required placeholder="150.00" /></label>
                <label className="form-field">Ticket allocation<input name="allocation" type="number" min={1} max={100000} step={1} required placeholder="50" /></label>
                <p className="field-hint">Choose how many tickets belong to this tier. Combined tier allocations cannot exceed the event capacity.</p>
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
