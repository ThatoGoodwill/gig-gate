import { cookies } from "next/headers";
import { NextResponse } from "next/server";

const apiUrl = process.env.GIGGATE_API_URL ?? "http://localhost:8080";

export async function GET() {
  const token = (await cookies()).get("giggate_session")?.value;
  if (!token) {
    return NextResponse.json({ title: "Sign in required" }, { status: 401 });
  }

  try {
    const upstream = await fetch(new URL("/api/v1/me/tickets", apiUrl), {
      headers: {
        authorization: `Bearer ${token}`,
        accept: "application/json",
      },
      cache: "no-store",
    });

    const payload = await upstream.json().catch(() => []);
    return NextResponse.json(payload, {
      status: upstream.status,
      headers: { "Cache-Control": "no-store" },
    });
  } catch {
    return NextResponse.json(
      { title: "Ticket service unavailable" },
      { status: 503 },
    );
  }
}
