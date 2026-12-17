import { cookies } from "next/headers";
import { NextResponse } from "next/server";

const apiUrl = process.env.GIGGATE_API_URL ?? "http://localhost:8080";
const uuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[1-8][0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i;

export async function POST(request: Request, { params }: { params: Promise<{ eventId: string }> }) {
  const token = (await cookies()).get("giggate_session")?.value;
  if (!token) return NextResponse.json({ title: "Sign in required" }, { status: 401 });
  const { eventId } = await params;
  if (!uuid.test(eventId)) return NextResponse.json({ title: "Invalid event" }, { status: 400 });
  const incoming = await request.formData().catch(() => null);
  const file = incoming?.get("file");
  if (!(file instanceof File) || file.size < 1 || file.size > 5 * 1024 * 1024)
    return NextResponse.json({ title: "Choose an image up to 5 MB" }, { status: 400 });
  const outgoing = new FormData();
  outgoing.append("file", file, file.name);
  try {
    const upstream = await fetch(new URL(`/api/v1/events/${eventId}/image`, apiUrl), {
      method: "POST", headers: { authorization: `Bearer ${token}`, accept: "application/json" },
      body: outgoing, cache: "no-store",
    });
    const payload = await upstream.json().catch(() => null);
    return NextResponse.json(payload ?? {}, { status: upstream.status });
  } catch {
    return NextResponse.json({ title: "Image service unavailable" }, { status: 503 });
  }
}
