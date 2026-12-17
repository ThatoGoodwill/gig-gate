import { cookies } from "next/headers";
import { NextResponse } from "next/server";
import { z } from "zod";

const apiUrl = process.env.GIGGATE_API_URL ?? "http://localhost:8080";
const uuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[1-8][0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i;

const schema = z.object({
  name: z.string().trim().min(1).max(200),
  description: z.string().max(4000),
  venue: z.string().trim().min(1).max(200),
  capacity: z.number().int().min(1).max(100000),
  salesStart: z.iso.datetime(),
  salesEnd: z.iso.datetime(),
});

type Context = { params: Promise<{ eventId: string }> };

async function getToken() {
  return (await cookies()).get("giggate_session")?.value;
}

export async function PUT(request: Request, { params }: Context) {
  const token = await getToken();
  if (!token) return NextResponse.json({ title: "Sign in required" }, { status: 401 });

  const { eventId } = await params;
  if (!uuid.test(eventId)) return NextResponse.json({ title: "Invalid event" }, { status: 400 });

  const parsed = schema.safeParse(await request.json().catch(() => null));
  if (!parsed.success) return NextResponse.json({ title: "Invalid event details" }, { status: 400 });

  try {
    const upstream = await fetch(new URL(`/api/v1/events/${eventId}`, apiUrl), {
      method: "PUT",
      headers: {
        authorization: `Bearer ${token}`,
        "content-type": "application/json",
        accept: "application/json",
      },
      body: JSON.stringify(parsed.data),
      cache: "no-store",
    });
    const payload = upstream.status === 204 ? null : await upstream.json().catch(() => null);
    return payload === null
      ? new NextResponse(null, { status: upstream.status })
      : NextResponse.json(payload, { status: upstream.status });
  } catch {
    return NextResponse.json({ title: "Event service unavailable" }, { status: 503 });
  }
}

export async function DELETE(_request: Request, { params }: Context) {
  const token = await getToken();
  if (!token) return NextResponse.json({ title: "Sign in required" }, { status: 401 });

  const { eventId } = await params;
  if (!uuid.test(eventId)) return NextResponse.json({ title: "Invalid event" }, { status: 400 });

  try {
    const upstream = await fetch(new URL(`/api/v1/events/${eventId}`, apiUrl), {
      method: "DELETE",
      headers: { authorization: `Bearer ${token}`, accept: "application/json" },
      cache: "no-store",
    });
    const payload = upstream.status === 204 ? null : await upstream.json().catch(() => null);
    return payload === null
      ? new NextResponse(null, { status: upstream.status })
      : NextResponse.json(payload, { status: upstream.status });
  } catch {
    return NextResponse.json({ title: "Event service unavailable" }, { status: 503 });
  }
}
