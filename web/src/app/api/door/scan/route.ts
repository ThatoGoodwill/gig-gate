import { cookies } from "next/headers";
import { NextResponse } from "next/server";
import { z } from "zod";

const apiUrl = process.env.GIGGATE_API_URL ?? "http://localhost:8080";
const schema = z.object({ eventId: z.string().uuid(), qrPayload: z.string().min(1).max(1000) });

export async function POST(request: Request) {
  const token = (await cookies()).get("giggate_session")?.value;
  if (!token) return NextResponse.json({ title: "Sign in required" }, { status: 401 });
  const parsed = schema.safeParse(await request.json().catch(() => null));
  if (!parsed.success) return NextResponse.json({ title: "Enter a valid signed ticket code" }, { status: 400 });

  try {
    const upstream = await fetch(new URL(`/api/v1/events/${parsed.data.eventId}/scan`, apiUrl), {
      method: "POST",
      headers: { authorization: `Bearer ${token}`, "content-type": "application/json", accept: "application/json" },
      body: JSON.stringify({ qrPayload: parsed.data.qrPayload }),
      cache: "no-store",
    });
    const payload = await upstream.json().catch(() => null);
    return NextResponse.json(payload ?? {}, { status: upstream.status });
  } catch {
    return NextResponse.json({ title: "Service unavailable" }, { status: 503 });
  }
}
