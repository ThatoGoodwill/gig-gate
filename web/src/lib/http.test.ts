import { afterAll, afterEach, beforeAll, describe, expect, it } from "vitest";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";
import { requestJson } from "./http";

const server = setupServer(
  http.post("https://giggate.test/api/reservations", () =>
    HttpResponse.json({
      reservationId: "a4b8f9f7-0d2c-4d4e-8e62-3a75e49b5c21",
      expiresAt: "2026-12-16T08:10:00Z",
      amountCents: 25000,
      currency: "ZAR",
    }, { status: 201 }),
  ),
  http.post("https://giggate.test/api/conflict", () =>
    HttpResponse.json({
      type: "about:blank",
      title: "Inventory conflict",
      detail: "There are not enough tickets available.",
    }, { status: 409, headers: { "content-type": "application/problem+json" } }),
  ),
);

beforeAll(() => server.listen({ onUnhandledRequest: "error" }));
afterEach(() => server.resetHandlers());
afterAll(() => server.close());

describe("requestJson", () => {
  it("returns a successful reservation response", async () => {
    const reservation = await requestJson<{ reservationId: string; amountCents: number }>(
      "https://giggate.test/api/reservations",
      { method: "POST" },
      "Reservation failed",
    );
    expect(reservation.amountCents).toBe(25000);
    expect(reservation.reservationId).toBe("a4b8f9f7-0d2c-4d4e-8e62-3a75e49b5c21");
  });

  it("surfaces problem details for a refused request", async () => {
    await expect(requestJson(
      "https://giggate.test/api/conflict",
      { method: "POST" },
      "Reservation failed",
    )).rejects.toThrow("There are not enough tickets available.");
  });
});
