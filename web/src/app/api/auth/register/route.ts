import { NextResponse } from "next/server";
import { z } from "zod";

const schema = z.object({
  email: z.email(),
  displayName: z.string().trim().min(1).max(80),
  password: z.string().min(8).max(128),
});

const apiUrl = process.env.GIGGATE_API_URL ?? "http://localhost:8080";

export async function POST(request: Request) {
  const parsed = schema.safeParse(await request.json().catch(() => null));
  if (!parsed.success) {
    return NextResponse.json(
      { title: "Invalid registration details", detail: "Check your name, email and password (8–128 characters)." },
      { status: 400 },
    );
  }

  let upstream: Response;
  try {
    upstream = await fetch(new URL("/api/v1/auth/register", apiUrl), {
      method: "POST",
      headers: { "content-type": "application/json", accept: "application/json" },
      body: JSON.stringify(parsed.data),
      cache: "no-store",
    });
  } catch {
    return NextResponse.json({ title: "Service unavailable", detail: "The GigGate API could not be reached." }, { status: 503 });
  }

  const payload = await upstream.json().catch(() => null) as
    | { token?: string; userId?: string; displayName?: string; title?: string; detail?: string }
    | null;

  if (!upstream.ok || !payload?.token) {
    return NextResponse.json(payload ?? { title: "Registration failed" }, { status: upstream.status || 502 });
  }

  const response = NextResponse.json({ userId: payload.userId, displayName: payload.displayName });
  response.cookies.set("giggate_session", payload.token, {
    httpOnly: true,
    secure: process.env.NODE_ENV === "production",
    sameSite: "lax",
    path: "/",
    maxAge: 8 * 60 * 60,
  });
  return response;
}
