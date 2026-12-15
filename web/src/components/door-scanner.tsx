"use client";

import { useState } from "react";

type DoorEvent = { eventId: string; name: string; role: string };
type Props = { events: DoorEvent[] };

export function DoorScanner({ events }: Props) {
  const assigned = events.filter((event) => event.role === "DoorStaff");
  const [eventId, setEventId] = useState(assigned[0]?.eventId ?? "");
  const [qrPayload, setQrPayload] = useState("");
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<{ ok: boolean; message: string } | null>(null);

  async function scan(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setBusy(true);
    setResult(null);
    try {
      const response = await fetch("/api/door/scan", {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify({ eventId, qrPayload: qrPayload.trim() }),
      });
      const body = await response.json().catch(() => null);
      if (!response.ok) {
        setResult({ ok: false, message: body?.detail ?? body?.title ?? "Ticket could not be admitted." });
        return;
      }
      setResult({ ok: true, message: "Ticket admitted. This ticket cannot be admitted again." });
      setQrPayload("");
    } catch {
      setResult({ ok: false, message: "The scanning service could not be reached." });
    } finally {
      setBusy(false);
    }
  }

  if (assigned.length === 0) {
    return <div className="empty-state"><h2>No door assignments</h2><p>An organiser must assign your account as DoorStaff for an event before you can scan tickets.</p></div>;
  }

  return (
    <section className="scanner-panel">
      <h2>Verify a ticket</h2>
      <p>Choose the event, then scan or paste the ticket's signed code. Admission is recorded once, even if two scanners submit it together.</p>
      <form className="scanner-form" onSubmit={scan}>
        <label className="form-field">Event
          <select value={eventId} onChange={(event) => setEventId(event.target.value)}>
            {assigned.map((item) => <option key={item.eventId} value={item.eventId}>{item.name}</option>)}
          </select>
        </label>
        <label className="form-field">Signed QR code
          <textarea value={qrPayload} onChange={(event) => setQrPayload(event.target.value)} rows={3} required maxLength={1000} autoFocus placeholder="Scan or paste the signed ticket code" />
        </label>
        <button className="primary-button" type="submit" disabled={busy || !eventId || !qrPayload.trim()}>
          {busy ? "Checking ticket…" : "Verify and admit"}
        </button>
      </form>
      {result && <p className={result.ok ? "scan-success" : "form-error"} role="status">{result.message}</p>}
    </section>
  );
}
