"use client";

import { useState } from "react";
import { Ticket } from "lucide-react";
import { Modal } from "@/components/modal";
import { ReservationPanel } from "@/components/reservation-panel";

type Props = {
  eventId: string;
  tiers: { id: string; name: string; priceCents: number; available: number }[];
  salesOpen: boolean;
  isSignedIn: boolean;
};

/** "Reserve Tickets" button that opens the compact reservation + checkout pop-up. */
export function ReserveTickets(props: Props) {
  const [open, setOpen] = useState(false);
  const soldOut = props.tiers.every((tier) => tier.available < 1);
  const unavailable = !props.salesOpen || soldOut;

  return (
    <>
      <button
        className="primary-button reserve-button"
        type="button"
        onClick={() => setOpen(true)}
        disabled={unavailable}
      >
        <Ticket size={18} aria-hidden="true" />
        {!props.salesOpen ? "Sales closed" : soldOut ? "Sold out" : "Reserve Tickets"}
      </button>

      <Modal
        open={open}
        onClose={() => setOpen(false)}
        keepMounted
        eyebrow="GIGGATE TICKETS"
        title="Reserve your tickets"
        description="Pick a ticket type. We hold your tickets for 10 minutes while you pay."
      >
        <ReservationPanel {...props} />
      </Modal>
    </>
  );
}
