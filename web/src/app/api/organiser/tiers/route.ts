import { cookies } from "next/headers";
import { NextResponse } from "next/server";
import { z } from "zod";

const apiUrl = process.env.GIGGATE_API_URL ?? "http://localhost:8080";
const schema = z.object({
  eventId: z.string().uuid(),
  name: z.string().trim().min(1).max(100),
  priceCents: z.number().int().min(0).max(100000000),
  allocation: z.number().int().min(1).max(100000),
});

export async function POST(request: Request) {
  const token = (await cookies()).get("giggate_session")?.value;
  if (!token) return NextResponse.json({ title: "Sign in required" }, { status: 401 });
  const parsed = schema.safeParse(await request.json().catch(() => null));
  if (!parsed.success) return NextResponse.json({ title: "Invalid ticket tier details" }, { status: 400 });

  try {
    const { eventId, ...body } = parsed.data;
    const upstream = await fetch(new URL(`/api/v1/events/${eventId}/tiers`, apiUrl), {
      method: "POST",
      headers: { authorization: `Bearer ${token}`, "content-type": "application/json", accept: "application/json" },
      body: JSON.stringify(body),
      cache: "no-store",
    });
    const payload = await upstream.json().catch(() => null);
    return NextResponse.json(payload ?? {}, { status: upstream.status });
  } catch {
    return NextResponse.json({ title: "Service unavailable" }, { status: 503 });
  }
}
