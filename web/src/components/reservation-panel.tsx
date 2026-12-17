"use client";

import Link from "next/link";
import { useMutation } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { requestJson } from "@/lib/http";

type Tier = {
  id: string;
  name: string;
  priceCents: number;
  available: number;
};

type Hold = {
  reservationId: string;
  expiresAt: string;
  amountCents: number;
  currency: string;
};

type WalletTicket = {
  reservationId: string;
};

type Props = {
  eventId: string;
  tiers: Tier[];
  salesOpen: boolean;
  isSignedIn: boolean;
};

const money = (cents: number) =>
  new Intl.NumberFormat("en-ZA", {
    style: "currency",
    currency: "ZAR",
  }).format(cents / 100);

function countdown(seconds: number) {
  const minutes = Math.floor(seconds / 60);
  const remaining = seconds % 60;
  return `${String(minutes).padStart(2, "0")}:${String(remaining).padStart(2, "0")}`;
}

export function ReservationPanel({
  eventId,
  tiers,
  salesOpen,
  isSignedIn,
}: Props) {
  const [tierId, setTierId] = useState(tiers.find((tier) => tier.available > 0)?.id ?? tiers[0]?.id ?? "");
  const [quantity, setQuantity] = useState(1);
  const [hold, setHold] = useState<Hold | null>(null);
  const [providerReference, setProviderReference] = useState("");
  const [checkoutOpen, setCheckoutOpen] = useState(false);
  const [paymentStatus, setPaymentStatus] = useState<
    "idle" | "pending" | "failed" | "confirmed" | "refunded" | "unavailable"
  >("idle");
  const [paymentState, setPaymentState] = useState<
    "idle" | "pending" | "paid" | "expired"
  >("idle");
  const [now, setNow] = useState(0);
  const [modalOpen, setModalOpen] = useState(false);

  const availableTiers = tiers.filter((tier) => tier.available > 0);
  const selectedTier = availableTiers.find((tier) => tier.id === tierId) ?? availableTiers[0];
  const currentQuantity = quantity;
  const remainingSeconds = hold
    ? Math.max(0, Math.ceil((Date.parse(hold.expiresAt) - now) / 1000))
    : 0;

  const reserveMutation = useMutation({
    mutationFn: async (request: {
      eventId: string;
      tierId: string;
      quantity: number;
    }) =>
      requestJson<Hold>(
        "/api/reservations",
        {
          method: "POST",
          headers: { "content-type": "application/json" },
          body: JSON.stringify(request),
        },
        "We could not reserve those tickets.",
      ),
    onSuccess: (reservation) => {
      setHold(reservation);
      setProviderReference("");
      setCheckoutOpen(false);
      setPaymentStatus("idle");
      setPaymentState("idle");
    },
  });

  const checkoutMutation = useMutation({
    mutationFn: async (reservationId: string) =>
      requestJson<{
        providerReference: string;
        status: string;
      }>(
        "/api/checkout",
        {
          method: "POST",
          headers: { "content-type": "application/json" },
          body: JSON.stringify({ reservationId }),
        },
        "DemoPay could not start. Your reservation has not been marked as paid.",
      ),
    onSuccess: (checkout) => {
      setProviderReference(checkout.providerReference);
      setPaymentState("pending");
    },
  });

  const cancelMutation = useMutation({
    mutationFn: async (reservationId: string) => {
      const response = await fetch(
        `/api/reservations/${reservationId}`,
        { method: "DELETE", cache: "no-store" },
      );

      if (!response.ok) {
        const problem = await response.json().catch(() => null);
        throw new Error(
          problem?.detail ??
          problem?.title ??
          "We could not cancel this reservation. Please try again.",
        );
      }
    },
    onSuccess: () => {
      setHold(null);
      setProviderReference("");
      setCheckoutOpen(false);
      setPaymentStatus("idle");
      setPaymentState("idle");
      reserveMutation.reset();
      checkoutMutation.reset();
    },
  });

  const busy =
    reserveMutation.isPending ||
    checkoutMutation.isPending ||
    cancelMutation.isPending;
  const error =
    cancelMutation.error?.message ??
    reserveMutation.error?.message ??
    checkoutMutation.error?.message ??
    "";

  // Keep the hold countdown current while the checkout is open.
  useEffect(() => {
    if (!hold) return;

    const initialUpdate = window.setTimeout(() => setNow(Date.now()), 0);
    const timer = window.setInterval(() => setNow(Date.now()), 1000);

    return () => {
      window.clearTimeout(initialUpdate);
      window.clearInterval(timer);
    };
  }, [hold]);

  // Check the exact reservation in the customer's wallet.
  // A ticket appears only after the API has processed the signed payment webhook.
  useEffect(() => {
    if (!hold || !providerReference || paymentState === "paid") return;

    let cancelled = false;

    async function checkWallet() {
      try {
        const response = await fetch("/api/tickets", {
          method: "GET",
          cache: "no-store",
        });

        if (!response.ok) return;

        const tickets = (await response.json()) as WalletTicket[];
        const issued = tickets.filter(
          (ticket) => ticket.reservationId === hold?.reservationId,
        ).length;

        if (!cancelled && issued >= quantityForHold) {
          setPaymentState("paid");
        }
      } catch {
        // A temporary wallet-check failure must not change payment status.
      }
    }

    const quantityForHold = hold ? currentQuantity : 0;
    void checkWallet();

    const timer = window.setInterval(() => {
      void checkWallet();
    }, 2500);

    return () => {
      cancelled = true;
      window.clearInterval(timer);
    };
  }, [hold, providerReference, paymentState, currentQuantity]);

  function reserve(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    checkoutMutation.reset();
    if (!selectedTier) return;
    reserveMutation.mutate({ eventId, tierId: selectedTier.id, quantity });
  }

  function startDemoPay() {
    if (hold && remainingSeconds > 0) {
      checkoutMutation.mutate(hold.reservationId);
    }
  }

  function chooseDifferentTickets() {
    if (!hold || paymentState === "paid" || providerReference) return;
    cancelMutation.mutate(hold.reservationId);
  }


  useEffect(() => {
    if (!hold || !providerReference) {
      return;
    }

    let active = true;
    let checking = false;

    async function checkPayment() {
      if (checking || !active) return;
      checking = true;

      try {
        const response = await fetch("/api/payment-status", {
          method: "POST",
          headers: { "content-type": "application/json" },
          body: JSON.stringify({
            reservationId: hold!.reservationId,
            providerReference,
          }),
          cache: "no-store",
        });

        if (!response.ok) {
          if (active) setPaymentStatus("unavailable");
          return;
        }

        const result = await response.json() as {
          status?: string;
        };

        if (!active) return;

        if (
          result.status === "pending" ||
          result.status === "failed" ||
          result.status === "confirmed" ||
          result.status === "refunded"
        ) {
          setPaymentStatus(result.status);

          // A verified payment-status response also completes the checkout UI.
          if (result.status === "confirmed") {
            setPaymentState("paid");
          }
        } else {
          setPaymentStatus("unavailable");
        }
      } catch {
        if (active) setPaymentStatus("unavailable");
      } finally {
        checking = false;
      }
    }

    void checkPayment();

    const timer = window.setInterval(() => {
      if (
        paymentStatus !== "confirmed" &&
        paymentStatus !== "failed" &&
        paymentStatus !== "refunded"
      ) {
        void checkPayment();
      }
    }, 1500);

    return () => {
      active = false;
      window.clearInterval(timer);
    };
  }, [hold, providerReference, paymentStatus]);

  return (
    <>
      <button
        className="primary-button reserve-trigger"
        type="button"
        onClick={() => setModalOpen(true)}
        disabled={!hold && availableTiers.length === 0}
      >
        {hold ? "View reservation" : availableTiers.length === 0 ? "Sold out" : "Reserve Tickets"}
      </button>

      {modalOpen && (
        <div
          className="compact-modal-backdrop"
          onMouseDown={(event) => {
            if (event.target === event.currentTarget && !busy) {
              setModalOpen(false);
            }
          }}
        >
          <section
            className="compact-modal reservation-modal"
            role="dialog"
            aria-modal="true"
            aria-labelledby="reservation-modal-title"
          >
            <div className="compact-modal-header">
              <div>
                <span className="eyebrow">GIGGATE CHECKOUT</span>
                <h2 id="reservation-modal-title">Reserve tickets</h2>
                <p>Choose your tickets and complete your reservation securely.</p>
              </div>
              <button
                className="compact-modal-close"
                type="button"
                aria-label="Close reservation"
                onClick={() => setModalOpen(false)}
                disabled={busy}
              >
                ×
              </button>
            </div>

            <div className="reservation-panel reservation-panel-modal">

      {!isSignedIn ? (
        <>
          <p>Sign in or create an account to reserve tickets.</p>
          <Link
            className="primary-button button-link"
            href={`/login?next=/events/${eventId}`}
          >
            Sign in to continue
          </Link>
        </>
      ) : hold ? (
        <div className="hold-confirmation">
          <span className="event-tag">10-minute reservation</span>

          <div className="checkout-summary">
            <div>
              <span>Ticket type</span>
              <strong>{selectedTier?.name ?? "Selected ticket"}</strong>
            </div>
            <div>
              <span>Quantity</span>
              <strong>{quantity}</strong>
            </div>
            <div className="checkout-total">
              <span>Total to pay</span>
              <strong>{money(hold.amountCents)}</strong>
            </div>
          </div>

          <div className={`hold-countdown ${remainingSeconds === 0 ? "hold-expired" : ""}`}>
            <span>{remainingSeconds > 0 ? "Complete payment before" : "Reservation time ended"}</span>
            <strong>{countdown(remainingSeconds)}</strong>
          </div>

          {paymentState === "paid" ? (
            <div className="payment-state payment-state-success" role="status">
              <span className="payment-state-icon">✓</span>
              <div>
                <strong>Payment confirmed!</strong>
                <p>Your tickets have been issued and are ready in your wallet.</p>
              </div>
              <Link className="primary-button button-link" href="/tickets">
                View my tickets
              </Link>
            </div>
          ) : paymentState === "pending" ? (
            <div className="payment-state payment-state-pending" role="status">
              <span className="payment-spinner" aria-hidden="true" />
              <div>
                <strong>Waiting for payment confirmation</strong>
                <p>
                  DemoPay has received your payment request. GigGate is securely
                  waiting for the provider notification before issuing tickets.
                </p>
                <span className="payment-reference">
                  Reference: <code>{providerReference}</code>
                </span>
              </div>
              <Link className="secondary-button button-link" href="/tickets">
                Open My Tickets
              </Link>
              <p className="field-hint">
                Keep this page open. We check your ticket wallet automatically.
                Do not pay again while this request is processing.
              </p>
            </div>
          ) : remainingSeconds === 0 ? (
            <div className="payment-state payment-state-expired" role="status">
              <strong>Your reservation has expired</strong>
              <p>
                No ticket has been issued for this reservation. A payment
                received after expiry is handled by the backend refund rules.
              </p>
              <button
                className="secondary-button"
                type="button"
                onClick={chooseDifferentTickets}
              >
                {cancelMutation.isPending ? "Releasing tickets…" : "Choose tickets again"}
              </button>
            </div>
          ) : (
            <>
              {!checkoutOpen ? (
                <>
                  <p className="field-hint">
                    Your tickets are reserved. Continue to review your order
                    and choose the payment confirmation step.
                  </p>

                  <button
                    className="primary-button demopay-button"
                    type="button"
                    onClick={() => setCheckoutOpen(true)}
                    disabled={busy || remainingSeconds === 0}
                  >
                    Continue Payment
                  </button>

                  <button
                    className="text-button"
                    type="button"
                    onClick={chooseDifferentTickets}
                    disabled={busy}
                  >
                    {cancelMutation.isPending ? "Releasing tickets…" : "Cancel reservation and release tickets"}
                  </button>
                </>
              ) : (
                <>
                  <div className="demopay-choice">
                    <span className="demopay-mark">G</span>
                    <div>
                      <strong>GigGate DemoPay</strong>
                      <span>Secure simulated payment for this demo</span>
                    </div>
                    <span className="demopay-selected">Selected</span>
                  </div>

                  <div className="checkout-summary">
                    <div>
                      <span>Order total</span>
                      <strong>{money(hold.amountCents)}</strong>
                    </div>
                    <div>
                      <span>Payment method</span>
                      <strong>GigGate DemoPay</strong>
                    </div>
                  </div>

                  <p className="demopay-notice">
                    Demo payment only. No real bank card, EFT or mobile-wallet
                    payment is processed. You will not be asked for banking details.
                  </p>

                  {error && <p className="form-error" role="alert">{error}</p>}

                  <button
                    className="primary-button demopay-button"
                    type="button"
                    onClick={startDemoPay}
                    disabled={busy || remainingSeconds === 0}
                  >
                    {checkoutMutation.isPending
                      ? "Starting DemoPay…"
                      : `Confirm Payment · ${money(hold.amountCents)}`}
                  </button>

                  <button
                    className="text-button"
                    type="button"
                    onClick={() => setCheckoutOpen(false)}
                    disabled={busy}
                  >
                    Back to reservation
                  </button>

                  {!providerReference && (
                    <button
                      className="text-button"
                      type="button"
                      onClick={chooseDifferentTickets}
                      disabled={busy}
                    >
                      {cancelMutation.isPending
                        ? "Releasing tickets…"
                        : "Cancel reservation and release tickets"}
                    </button>
                  )}
                </>
              )}
            </>
          )}
        </div>
      ) : (
        <form onSubmit={reserve} className="reservation-form">
          {availableTiers.length === 0 ? (
            <p className="field-hint" role="status">All ticket types are sold out.</p>
          ) : <label className="form-field">
            Ticket type
            <select
              value={tierId}
              onChange={(event) => setTierId(event.target.value)}
              required
            >
              {tiers.map((tier) => (
                <option key={tier.id} value={tier.id} disabled={tier.available <= 0}>
                  {tier.name} · {money(tier.priceCents)}{tier.available <= 0 ? " · SOLD OUT" : ` · ${tier.available} available`}
                </option>
              ))}
            </select>
          </label>}

          {availableTiers.length > 0 && <label className="form-field">
            Quantity
            <input
              type="number"
              min={1}
              max={Math.min(10, selectedTier?.available ?? 1)}
              value={quantity}
              onChange={(event) =>
                setQuantity(
                  Math.max(
                    1,
                    Math.min(
                      10,
                      selectedTier?.available ?? 1,
                      Number(event.target.value) || 1,
                    ),
                  ),
                )
              }
            />
          </label>}

          {selectedTier && (
            <p className="estimated-total">
              Estimated total{" "}
              <strong>{money(selectedTier.priceCents * quantity)}</strong>
            </p>
          )}

          {error && <p className="form-error" role="alert">{error}</p>}

          <button
            className="primary-button"
            type="submit"
            disabled={
              busy ||
              !salesOpen ||
              !selectedTier ||
              selectedTier.available < 1
            }
          >
            {reserveMutation.isPending ? "Reserving…" : "Reserve for 10 minutes"}
          </button>
        </form>
      )}

      {!salesOpen && !hold && (
        <p className="field-hint">Ticket sales are currently closed.</p>
      )}

      {providerReference && paymentStatus !== "idle" && (
        <p className="field-hint" role="status" aria-live="polite">
          {paymentStatus === "pending" && "Payment processing. Waiting for verified confirmation…"}
          {paymentStatus === "failed" && "Payment declined. No tickets have been issued. Your reservation remains subject to its hold expiry."}
          {paymentStatus === "confirmed" && "Payment confirmed. Your tickets have been issued. Open My Tickets to view them."}
          {paymentStatus === "refunded" && "This payment was refunded. No tickets are available for this payment."}
          {paymentStatus === "unavailable" && "We cannot retrieve payment status right now. Please wait and check again."}
        </p>
      )}
            </div>
          </section>
        </div>
      )}
    </>
  );
}
