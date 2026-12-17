import { cookies } from "next/headers";
import { NextResponse } from "next/server";
import { z } from "zod";

const idSchema = z.string().uuid();
const bodySchema = z.object({ email: z.string().trim().pipe(z.email().max(254)) });
const apiUrl = process.env.GIGGATE_API_URL ?? "http://localhost:8080";

export async function POST(
  request: Request,
  { params }: { params: Promise<{ ticketId: string }> },
) {
  const token = (await cookies()).get("giggate_session")?.value;
  if (!token) return NextResponse.json({ title: "Sign in required" }, { status: 401 });

  const { ticketId } = await params;
  const id = idSchema.safeParse(ticketId);
  const body = bodySchema.safeParse(await request.json().catch(() => null));
  if (!id.success || !body.success) {
    return NextResponse.json({ title: "Enter a valid email address" }, { status: 400 });
  }

  try {
    const upstream = await fetch(new URL(`/api/v1/me/tickets/${id.data}/email`, apiUrl), {
      method: "POST",
      headers: {
        authorization: `Bearer ${token}`,
        accept: "application/json",
        "content-type": "application/json",
      },
      body: JSON.stringify({ email: body.data.email }),
      cache: "no-store",
    });
    const payload = await upstream.json().catch(() => null);
    return NextResponse.json(payload ?? {}, { status: upstream.status });
  } catch {
    return NextResponse.json({ title: "Service unavailable" }, { status: 503 });
  }
}
