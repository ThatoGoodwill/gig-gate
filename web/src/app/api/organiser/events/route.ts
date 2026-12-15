import { cookies } from "next/headers";
import { NextResponse } from "next/server";
import { z } from "zod";

const apiUrl = process.env.GIGGATE_API_URL ?? "http://localhost:8080";
const schema = z.object({
  name: z.string().trim().min(1).max(200),
  description: z.string().max(4000),
  venue: z.string().trim().min(1).max(200),
  capacity: z.number().int().min(1).max(100000),
  salesStart: z.iso.datetime(),
  salesEnd: z.iso.datetime(),
});

export async function GET() {
  const token = (await cookies()).get("giggate_session")?.value;
  if (!token) return NextResponse.json({ title: "Sign in required" }, { status: 401 });
  try {
    const upstream = await fetch(new URL("/api/v1/me/events", apiUrl), {
      headers: { authorization: `Bearer ${token}`, accept: "application/json" },
      cache: "no-store",
    });
    const payload = await upstream.json().catch(() => null);
    return NextResponse.json(payload ?? [], { status: upstream.status });
  } catch {
    return NextResponse.json({ title: "Service unavailable" }, { status: 503 });
  }
}

export async function POST(request: Request) {
  const token = (await cookies()).get("giggate_session")?.value;
  if (!token) return NextResponse.json({ title: "Sign in required" }, { status: 401 });
  const parsed = schema.safeParse(await request.json().catch(() => null));
  if (!parsed.success) return NextResponse.json({ title: "Invalid event details" }, { status: 400 });

  try {
    const upstream = await fetch(new URL("/api/v1/events", apiUrl), {
      method: "POST",
      headers: { authorization: `Bearer ${token}`, "content-type": "application/json", accept: "application/json" },
      body: JSON.stringify(parsed.data),
      cache: "no-store",
    });
    const payload = await upstream.json().catch(() => null);
    return NextResponse.json(payload ?? {}, { status: upstream.status });
  } catch {
    return NextResponse.json({ title: "Service unavailable" }, { status: 503 });
  }
}
