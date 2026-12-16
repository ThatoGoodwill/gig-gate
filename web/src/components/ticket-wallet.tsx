"use client";

import { useEffect, useState } from "react";
import { Modal } from "@/components/modal";
import { TicketVisual } from "@/components/ticket-visual";

export type WalletTicket = {
  ticketId: string;
  eventId: string;
  eventName: string;
  venue: string;
  coverImageUrl?: string | null;
  tierName: string;
  priceCents: number;
  orderAmountCents: number;
  currency: string;
  status: string;
  qrPayload: string;
};

type TicketPage = {
  items: WalletTicket[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
};

const filters = [
  { value: "all", label: "All tickets" },
  { value: "upcoming", label: "Upcoming" },
  { value: "used", label: "Used" },
  { value: "refunded", label: "Refunded" },
];

export function TicketWallet() {
  const [tickets, setTickets] = useState<WalletTicket[]>([]);
  const [selectedTicket, setSelectedTicket] =
    useState<WalletTicket | null>(null);
  const [filter, setFilter] = useState("all");
  const [search, setSearch] = useState("");
  const [debouncedSearch, setDebouncedSearch] = useState("");
  const [page, setPage] = useState(1);
  const [totalCount, setTotalCount] = useState(0);
  const [totalPages, setTotalPages] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [retryCount, setRetryCount] = useState(0);
  const [emailTicket, setEmailTicket] = useState<WalletTicket | null>(null);
  const [emailAddress, setEmailAddress] = useState("");
  const [emailState, setEmailState] = useState<"idle" | "sending" | "sent">("idle");
  const [emailError, setEmailError] = useState("");

  useEffect(() => {
    const timeout = window.setTimeout(() => {
      setDebouncedSearch(search.trim());
      setPage(1);
    }, 300);

    return () => window.clearTimeout(timeout);
  }, [search]);

  useEffect(() => {
    if (!selectedTicket) return;

    function handleKeyDown(event: KeyboardEvent) {
      if (event.key === "Escape") setSelectedTicket(null);
    }

    document.addEventListener("keydown", handleKeyDown);
    return () => document.removeEventListener("keydown", handleKeyDown);
  }, [selectedTicket]);

  useEffect(() => {
    const controller = new AbortController();

    async function loadTickets() {
      setLoading(true);
      setError("");

      const params = new URLSearchParams({
        page: String(page),
        pageSize: "25",
        status: filter,
      });

      if (debouncedSearch) params.set("search", debouncedSearch);

      try {
        const response = await fetch(`/api/tickets?${params.toString()}`, {
          cache: "no-store",
          signal: controller.signal,
        });

        if (!response.ok) {
          const details = await response.text();
          throw new Error(
            `Ticket request failed (${response.status}): ${details.slice(0, 500)}`,
          );
        }

        const result = (await response.json()) as TicketPage;

        if (!Array.isArray(result.items)) {
          throw new Error("The ticket API returned an unexpected response.");
        }

        setTickets(result.items ?? []);
        setTotalCount(result.totalCount ?? 0);
        setTotalPages(result.totalPages ?? 0);
      } catch (err) {
        if (err instanceof Error && err.name === "AbortError") return;

        setError(
          err instanceof Error ? err.message : "Unable to load tickets.",
        );
        setTickets([]);
      } finally {
        if (!controller.signal.aborted) setLoading(false);
      }
    }

    void loadTickets();

    return () => controller.abort();
  }, [page, filter, debouncedSearch, retryCount]);

  function openEmailDialog(ticket: WalletTicket) {
    setEmailTicket(ticket);
    setEmailAddress("");
    setEmailState("idle");
    setEmailError("");
  }

  async function sendTicketEmail(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!emailTicket || emailState === "sending") return;

    setEmailState("sending");
    setEmailError("");

    try {
      const response = await fetch(`/api/tickets/${emailTicket.ticketId}/email`, {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify({ email: emailAddress.trim() }),
      });
      const payload = (await response.json().catch(() => null)) as
        | { title?: string; detail?: string }
        | null;

      if (!response.ok) {
        setEmailError(payload?.detail ?? payload?.title ?? "The ticket could not be emailed.");
        setEmailState("idle");
        return;
      }
      setEmailState("sent");
    } catch {
      setEmailError("The service could not be reached. Please try again.");
      setEmailState("idle");
    }
  }

  function changeFilter(value: string) {
    setFilter(value);
    setPage(1);
  }

  return (
    <>
      <section className="ticket-wallet">
        <div className="ticket-wallet-heading">
          <div>
            <span className="ticket-wallet-eyebrow">YOUR GIGGATE WALLET</span>
            <h2>Your event passes</h2>
            <p>Find and manage your tickets in one place.</p>
          </div>

          <span className="ticket-wallet-count">
            {totalCount} {totalCount === 1 ? "ticket" : "tickets"}
          </span>
        </div>

        <div className="ticket-wallet-controls">
          <div className="ticket-wallet-filters" aria-label="Filter tickets">
            {filters.map((item) => (
              <button
                key={item.value}
                type="button"
                className={`ticket-filter ${filter === item.value ? "active" : ""}`}
                aria-pressed={filter === item.value}
                onClick={() => changeFilter(item.value)}
              >
                {item.label}
              </button>
            ))}
          </div>

          <input
            className="ticket-wallet-search"
            type="search"
            value={search}
            onChange={(event) => setSearch(event.target.value)}
            placeholder="Search event or ticket reference..."
            aria-label="Search tickets"
            maxLength={100}
          />
        </div>

        {error && (
          <div className="ticket-wallet-message" role="alert">
            {error}
            <button
              type="button"
              onClick={() => setRetryCount((current) => current + 1)}
            >
              Retry
            </button>
          </div>
        )}

        {loading ? (
          <p className="ticket-wallet-message">Loading your tickets...</p>
        ) : !error && tickets.length === 0 ? (
          <div className="ticket-wallet-empty">
            <h3>{totalCount === 0 ? "No tickets yet" : "No matching tickets"}</h3>
            <p>
              {totalCount === 0
                ? "Your confirmed event tickets will appear here."
                : "Try another filter or search term."}
            </p>
          </div>
        ) : (
          <div className="ticket-wallet-list">
            {tickets.map((ticket) => (
              <article className="ticket-wallet-row" key={ticket.ticketId}>
                {ticket.coverImageUrl ? (
                  // eslint-disable-next-line @next/next/no-img-element
                  <img
                    className="ticket-wallet-cover"
                    src={ticket.coverImageUrl}
                    alt=""
                  />
                ) : (
                  <div className="ticket-wallet-cover ticket-wallet-cover-default">
                    <span>GG</span>
                  </div>
                )}

                <div className="ticket-wallet-info">
                  <h3>{ticket.eventName}</h3>
                  <p>{ticket.venue}</p>
                  <div className="ticket-wallet-meta">
                    <span>{ticket.tierName}</span>
                    <span>
                      Ref: {ticket.ticketId.slice(0, 8).toUpperCase()}
                    </span>
                  </div>
                </div>

                <div className="ticket-wallet-actions">
                  <button
                    type="button"
                    className="ticket-wallet-view"
                    onClick={() => setSelectedTicket(ticket)}
                  >
                    View ticket
                  </button>
                  <button
                    type="button"
                    className="ticket-wallet-email"
                    disabled={ticket.status !== "issued"}
                    title={ticket.status !== "issued" ? "Only valid tickets can be emailed" : undefined}
                    onClick={() => openEmailDialog(ticket)}
                  >
                    Send by email
                  </button>
                </div>
              </article>
            ))}
          </div>
        )}

        {!loading && totalPages > 1 && (
          <div className="ticket-wallet-pagination">
            <span>
              Page {page} of {totalPages}
            </span>

            <div>
              <button
                type="button"
                className="secondary-button"
                disabled={page <= 1}
                onClick={() => setPage((current) => current - 1)}
              >
                Previous
              </button>
              <button
                type="button"
                className="secondary-button"
                disabled={page >= totalPages}
                onClick={() => setPage((current) => current + 1)}
              >
                Next
              </button>
            </div>
          </div>
        )}
      </section>

      {selectedTicket && (
        <div
          className="compact-modal-backdrop ticket-modal-backdrop"
          onClick={() => setSelectedTicket(null)}
        >
          <section
            className="compact-modal ticket-modal"
            role="dialog"
            aria-modal="true"
            aria-labelledby="ticket-modal-title"
            onClick={(event) => event.stopPropagation()}
          >
            <div className="compact-modal-header">
              <div>
                <span className="eyebrow">GIGGATE DIGITAL PASS</span>
                <h2 id="ticket-modal-title">Your ticket</h2>
                <p>{selectedTicket.eventName}</p>
              </div>

              <button
                type="button"
                className="compact-modal-close"
                aria-label="Close ticket"
                onClick={() => setSelectedTicket(null)}
              >
                ×
              </button>
            </div>

            <TicketVisual
              ticketId={selectedTicket.ticketId}
              eventName={selectedTicket.eventName}
              venue={selectedTicket.venue}
              coverImageUrl={selectedTicket.coverImageUrl}
              tierName={selectedTicket.tierName}
              priceCents={selectedTicket.priceCents}
              orderAmountCents={selectedTicket.orderAmountCents}
              currency={selectedTicket.currency}
              status={selectedTicket.status}
              qrPayload={selectedTicket.qrPayload}
            />

            <p className="ticket-modal-note">
              Present this QR code to authorised GigGate door staff for
              admission. Each ticket can only be used once.
            </p>

            <div className="compact-modal-actions">
              <button
                type="button"
                className="secondary-button"
                onClick={() => setSelectedTicket(null)}
              >
                Close ticket
              </button>
            </div>
          </section>
        </div>
      )}

      <Modal
        open={emailTicket !== null}
        onClose={() => setEmailTicket(null)}
        locked={emailState === "sending"}
        eyebrow="GIGGATE TICKETS"
        title="Send ticket by email"
        description={emailTicket ? `${emailTicket.eventName} · ${emailTicket.tierName}` : undefined}
      >
        {emailState === "sent" ? (
          <div className="organiser-form compact-form">
            <p className="success-message" role="status">
              Ticket sent. It may take a minute to arrive; check spam if you cannot see it.
            </p>
            <div className="compact-modal-actions">
              <button className="primary-button" type="button" onClick={() => setEmailTicket(null)}>
                Done
              </button>
            </div>
          </div>
        ) : (
          <form onSubmit={sendTicketEmail} className="organiser-form compact-form">
            <label className="form-field">
              Recipient email
              <input
                type="email"
                required
                maxLength={254}
                autoComplete="email"
                placeholder="name@example.com"
                value={emailAddress}
                onChange={(event) => setEmailAddress(event.target.value)}
              />
            </label>
            <p className="field-hint">
              The email contains this ticket&apos;s entry QR code. Anyone who has it can use the ticket
              once, so only send it to people you trust.
            </p>
            {emailError && <p className="form-error" role="alert">{emailError}</p>}
            <div className="compact-modal-actions">
              <button
                className="secondary-button"
                type="button"
                onClick={() => setEmailTicket(null)}
                disabled={emailState === "sending"}
              >
                Cancel
              </button>
              <button className="primary-button" type="submit" disabled={emailState === "sending"}>
                {emailState === "sending" ? "Sending…" : "Send ticket"}
              </button>
            </div>
          </form>
        )}
      </Modal>
    </>
  );
}
