"use client";

import { useEffect, useRef, useState } from "react";
import type { CSSProperties } from "react";
import { QRCodeSVG } from "qrcode.react";
import JsBarcode from "jsbarcode";

type TicketVisualProps = {
  ticketId: string;
  eventName: string;
  venue: string;
  tierName: string;
  priceCents: number;
  orderAmountCents: number;
  currency: string;
  status: string;
  qrPayload: string;
  coverImageUrl?: string | null;
};

const money = (cents: number, currency: string) =>
  new Intl.NumberFormat("en-ZA", {
    style: "currency",
    currency,
  }).format(cents / 100);

export function TicketVisual(ticket: TicketVisualProps) {
  const barcodeRef = useRef<SVGSVGElement>(null);
  const [accent, setAccent] = useState("#3987ff");

  const ticketNumber = `GG-${ticket.ticketId.replaceAll("-", "").slice(0, 12).toUpperCase()}`;

  // Extract a representative colour from the event cover image.
  useEffect(() => {
    if (!ticket.coverImageUrl) return;

    const image = new window.Image();
    image.crossOrigin = "anonymous";

    image.onload = () => {
      const canvas = document.createElement("canvas");
      canvas.width = 32;
      canvas.height = 32;

      const context = canvas.getContext("2d");
      if (!context) return;

      context.drawImage(image, 0, 0, 32, 32);

      try {
        const pixels = context.getImageData(0, 0, 32, 32).data;
        let red = 0;
        let green = 0;
        let blue = 0;
        let count = 0;

        for (let i = 0; i < pixels.length; i += 4) {
          const r = pixels[i];
          const g = pixels[i + 1];
          const b = pixels[i + 2];

          const maximum = Math.max(r, g, b);
          const minimum = Math.min(r, g, b);
          const saturation = maximum === 0 ? 0 : (maximum - minimum) / maximum;

          if (saturation > 0.25 && maximum > 45 && maximum < 245) {
            red += r;
            green += g;
            blue += b;
            count++;
          }
        }

        if (count > 0) {
          setAccent(
            `rgb(${Math.round(red / count)}, ${Math.round(green / count)}, ${Math.round(blue / count)})`
          );
        }
      } catch {
        // Keep the default GigGate accent if the image cannot be sampled.
      }
    };

    image.src = ticket.coverImageUrl;
    return () => {
      image.onload = null;
    };
  }, [ticket.coverImageUrl]);

  // Generate a real Code 128 barcode for the ticket reference.
  useEffect(() => {
    if (!barcodeRef.current) return;

    JsBarcode(barcodeRef.current, ticketNumber, {
      format: "CODE128",
      displayValue: true,
      fontSize: 11,
      height: 43,
      margin: 0,
      lineColor: "#101827",
      background: "#ffffff",
    });
  }, [ticketNumber]);

  const style = {
    "--ticket-accent": accent,
  } as CSSProperties;

  return (
    <article className="real-ticket" style={style}>
      {ticket.coverImageUrl && (
        // eslint-disable-next-line @next/next/no-img-element
        <img className="real-ticket-cover" src={ticket.coverImageUrl} alt="" />
      )}
      <div className="real-ticket-overlay" />
      <div className="real-ticket-art">
        {!ticket.coverImageUrl && (
          <div className="ticket-art-fallback">GIGGATE</div>
        )}
        <div className="real-ticket-brand">
          <span className="brand-mark">G</span>
          <span>GIGGATE</span>
        </div>
        <span className={`real-ticket-status status-${ticket.status}`}>
          {ticket.status}
        </span>
        <div className="real-ticket-event">
          <span>YOUR EVENT PASS</span>
          <h2>{ticket.eventName}</h2>
          <p>{ticket.venue}</p>
        </div>
      </div>

      <div className="real-ticket-body">
        <div className="ticket-tier-row">
          <div>
            <span className="ticket-label">TICKET TYPE</span>
            <strong>{ticket.tierName}</strong>
          </div>
          <div className="ticket-price">
            <span className="ticket-label">TICKET PRICE</span>
            <strong>{money(ticket.priceCents, ticket.currency)}</strong>
          </div>
        </div>

        <div className="ticket-perforation">
          <span />
          <span />
        </div>

        <div className="ticket-code-area">
          <div className="ticket-qr">
            <QRCodeSVG
              value={ticket.qrPayload}
              size={158}
              level="M"
              marginSize={2}
              bgColor="#ffffff"
              fgColor="#101827"
              title="Signed GigGate admission QR code"
            />
            <span>SCAN FOR ENTRY</span>
          </div>

          <div className="ticket-reference">
            <span className="ticket-label">TICKET REFERENCE</span>
            <strong>{ticketNumber}</strong>
            <svg ref={barcodeRef} aria-label="Code 128 ticket reference barcode" />
            <span className="ticket-barcode-note">
              Reference barcode · QR is used for admission
            </span>
          </div>
        </div>

        <div className="ticket-footer">
          <div>
            <span className="ticket-label">ORDER TOTAL</span>
            <strong>{money(ticket.orderAmountCents, ticket.currency)}</strong>
          </div>
          <span className="ticket-footer-brand">GIGGATE · YOUR MOMENT STARTS HERE</span>
        </div>
      </div>
    </article>
  );
}
