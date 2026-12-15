import { cookies } from "next/headers";
import { NextResponse } from "next/server";
import { z } from "zod";

const apiUrl = process.env.GIGGATE_API_URL ?? "http://localhost:8080";
const schema = z.object({ eventId: z.string().uuid() });

export async function POST(request: Request) {
  const token = (await cookies()).get("giggate_session")?.value;
  if (!token) return NextResponse.json({ title: "Sign in required" }, { status: 401 });
  const parsed = schema.safeParse(await request.json().catch(() => null));
  if (!parsed.success) return NextResponse.json({ title: "Invalid event" }, { status: 400 });

  try {
    const upstream = await fetch(new URL(`/api/v1/events/${parsed.data.eventId}/publish`, apiUrl), {
      method: "POST",
      headers: { authorization: `Bearer ${token}` },
      cache: "no-store",
    });
    if (upstream.status === 204) return new NextResponse(null, { status: 204 });
    const payload = await upstream.json().catch(() => null);
    return NextResponse.json(payload ?? {}, { status: upstream.status });
  } catch {
    return NextResponse.json({ title: "Service unavailable" }, { status: 503 });
  }
}
