"use client";

import Link from "next/link";
import { useState } from "react";

type Tier = { id: string; name: string; priceCents: number; available: number };
type Hold = { reservationId: string; expiresAt: string; amountCents: number; currency: string };
type Props = { eventId: string; tiers: Tier[]; salesOpen: boolean; isSignedIn: boolean };

const money = (cents: number) => new Intl.NumberFormat("en-ZA", {
  style: "currency",
  currency: "ZAR",
}).format(cents / 100);

export function ReservationPanel({ eventId, tiers, salesOpen, isSignedIn }: Props) {
  const [tierId, setTierId] = useState(tiers[0]?.id ?? "");
  const [quantity, setQuantity] = useState(1);
  const [hold, setHold] = useState<Hold | null>(null);
  const [providerReference, setProviderReference] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  async function reserve(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError("");
    setBusy(true);
    try {
      const response = await fetch("/api/reservations", {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify({ eventId, tierId, quantity }),
      });
      const body = await response.json();
      if (!response.ok) {
        setError(body.detail ?? body.title ?? "We could not reserve those tickets.");
        return;
      }
      setHold(body as Hold);
      setProviderReference("");
    } catch {
      setError("The reservation service could not be reached. Please try again.");
    } finally {
      setBusy(false);
    }
  }

  async function checkout() {
    if (!hold) return;
    setError("");
    setBusy(true);
    try {
      const response = await fetch("/api/checkout", {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify({ reservationId: hold.reservationId }),
      });
      const body = await response.json();
      if (!response.ok) {
        setError(body.detail ?? body.title ?? "Checkout could not be started.");
        return;
      }
      setProviderReference(body.providerReference ?? "Payment accepted by the mock provider");
    } catch {
      setError("The payment service could not be reached. Your hold remains time-limited.");
    } finally {
      setBusy(false);
    }
  }

  const selectedTier = tiers.find((tier) => tier.id === tierId);

  return (
    <aside className="reservation-panel">
      <h2>Choose your tickets</h2>
      {!isSignedIn ? (
        <>
          <p>Sign in or create an account to reserve tickets.</p>
          <Link className="primary-button button-link" href={`/login?next=/events/${eventId}`}>Sign in to continue</Link>
        </>
      ) : hold ? (
        <div className="hold-confirmation">
          <span className="event-tag">10-minute hold created</span>
          <p className="hold-total">{money(hold.amountCents)}</p>
          <p>Your tickets are held until {new Date(hold.expiresAt).toLocaleString("en-ZA", { timeZone: "Africa/Johannesburg" })}.</p>
          {!providerReference ? (
            <button className="primary-button" type="button" onClick={checkout} disabled={busy}>
              {busy ? "Starting checkout…" : "Continue to payment"}
            </button>
          ) : (
            <>
              <p className="success-message">Mock payment started. Reference: <code>{providerReference}</code></p>
              <Link className="secondary-button button-link" href="/tickets">Open My Tickets</Link>
              <p className="field-hint">The provider sends its signed payment notification asynchronously. Refresh My Tickets after a moment to see issued tickets.</p>
            </>
          )}
          <button className="text-button" type="button" onClick={() => setHold(null)}>Choose different tickets</button>
        </div>
      ) : (
        <form onSubmit={reserve} className="reservation-form">
          <label className="form-field">
            Ticket type
            <select value={tierId} onChange={(event) => setTierId(event.target.value)} required>
              {tiers.map((tier) => (
                <option key={tier.id} value={tier.id} disabled={tier.available < 1}>
                  {tier.name} · {money(tier.priceCents)} · {tier.available} available
                </option>
              ))}
            </select>
          </label>
          <label className="form-field">
            Quantity
            <input type="number" min={1} max={Math.min(10, selectedTier?.available ?? 1)} value={quantity}
              onChange={(event) => setQuantity(Number(event.target.value))} />
          </label>
          {selectedTier && <p className="estimated-total">Estimated total <strong>{money(selectedTier.priceCents * quantity)}</strong></p>}
          {error && <p className="form-error" role="alert">{error}</p>}
          <button className="primary-button" type="submit" disabled={busy || !salesOpen || !selectedTier || selectedTier.available < 1}>
            {busy ? "Reserving…" : "Reserve for 10 minutes"}
          </button>
        </form>
      )}
      {!salesOpen && !hold && <p className="field-hint">Ticket sales are currently closed.</p>}
      {error && hold && <p className="form-error" role="alert">{error}</p>}
    </aside>
  );
}
