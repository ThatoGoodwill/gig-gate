import { cookies } from "next/headers";
import { NextResponse } from "next/server";
import { z } from "zod";

const schema = z.object({
  reservationId: z.string().uuid(),
  providerReference: z.string().min(1).max(200),
});

const apiUrl = process.env.GIGGATE_API_URL ?? "http://localhost:8080";

export async function POST(request: Request) {
  const token = (await cookies()).get("giggate_session")?.value;

  if (!token) {
    return NextResponse.json(
      { title: "Sign in required" },
      { status: 401 },
    );
  }

  const parsed = schema.safeParse(
    await request.json().catch(() => null),
  );

  if (!parsed.success) {
    return NextResponse.json(
      { title: "Invalid payment status request" },
      { status: 400 },
    );
  }

  const { reservationId, providerReference } = parsed.data;

  try {
    const path =
      `/api/v1/reservations/${reservationId}/payment-status/` +
      encodeURIComponent(providerReference);

    const upstream = await fetch(new URL(path, apiUrl), {
      headers: {
        authorization: `Bearer ${token}`,
        accept: "application/json",
      },
      cache: "no-store",
    });

    const payload = await upstream.json().catch(() => ({}));

    return NextResponse.json(payload, {
      status: upstream.status,
      headers: { "Cache-Control": "no-store" },
    });
  } catch {
    return NextResponse.json(
      { title: "Payment service unavailable" },
      { status: 503 },
    );
  }
}
