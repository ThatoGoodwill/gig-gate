"use client";

import Link from "next/link";
import { useMutation } from "@tanstack/react-query";
import { useState } from "react";

type Tier = { id: string; name: string; priceCents: number; available: number };
type Hold = { reservationId: string; expiresAt: string; amountCents: number; currency: string };
type Props = { eventId: string; tiers: Tier[]; salesOpen: boolean; isSignedIn: boolean };

const money = (cents: number) => new Intl.NumberFormat("en-ZA", {
  style: "currency",
  currency: "ZAR",
}).format(cents / 100);

async function readProblem(response: Response, fallback: string) {
  const body = await response.json().catch(() => null);
  if (!response.ok) throw new Error(body?.detail ?? body?.title ?? fallback);
  return body;
}

export function ReservationPanel({ eventId, tiers, salesOpen, isSignedIn }: Props) {
  const [tierId, setTierId] = useState(tiers[0]?.id ?? "");
  const [quantity, setQuantity] = useState(1);
  const [hold, setHold] = useState<Hold | null>(null);
  const [providerReference, setProviderReference] = useState("");

  const reserveMutation = useMutation({
    mutationFn: async (request: { eventId: string; tierId: string; quantity: number }) => {
      const response = await fetch("/api/reservations", {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify(request),
      });
      return await readProblem(response, "We could not reserve those tickets.") as Hold;
    },
    onSuccess: (reservation) => {
      setHold(reservation);
      setProviderReference("");
      checkoutMutation.reset();
    },
  });

  const checkoutMutation = useMutation({
    mutationFn: async (reservationId: string) => {
      const response = await fetch("/api/checkout", {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify({ reservationId }),
      });
      return await readProblem(response, "Checkout could not be started.") as { providerReference?: string };
    },
    onSuccess: (checkout) => setProviderReference(checkout.providerReference ?? "Payment accepted by the mock provider"),
  });

  const busy = reserveMutation.isPending || checkoutMutation.isPending;
  const error = reserveMutation.error?.message ?? checkoutMutation.error?.message ?? "";
  const selectedTier = tiers.find((tier) => tier.id === tierId);

  function reserve(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    reserveMutation.mutate({ eventId, tierId, quantity });
  }

  function checkout() {
    if (hold) checkoutMutation.mutate(hold.reservationId);
  }

  function chooseDifferentTickets() {
    setHold(null);
    setProviderReference("");
    reserveMutation.reset();
    checkoutMutation.reset();
  }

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
              {checkoutMutation.isPending ? "Starting checkout…" : "Continue to payment"}
            </button>
          ) : (
            <>
              <p className="success-message">Mock payment started. Reference: <code>{providerReference}</code></p>
              <Link className="secondary-button button-link" href="/tickets">Open My Tickets</Link>
              <p className="field-hint">The provider sends its signed payment notification asynchronously. Refresh My Tickets after a moment to see issued tickets.</p>
            </>
          )}
          <button className="text-button" type="button" onClick={chooseDifferentTickets}>Choose different tickets</button>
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
            {reserveMutation.isPending ? "Reserving…" : "Reserve for 10 minutes"}
          </button>
        </form>
      )}
      {!salesOpen && !hold && <p className="field-hint">Ticket sales are currently closed.</p>}
      {error && hold && <p className="form-error" role="alert">{error}</p>}
    </aside>
  );
}
