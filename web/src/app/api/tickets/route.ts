import { cookies } from "next/headers";
import { NextRequest, NextResponse } from "next/server";

const apiUrl = process.env.GIGGATE_API_URL ?? "http://localhost:8080";

export async function GET(request: NextRequest) {
  const token = (await cookies()).get("giggate_session")?.value;

  if (!token) {
    return NextResponse.json({ title: "Sign in required" }, { status: 401 });
  }

  const incoming = request.nextUrl.searchParams;
  const hasPagination = ["page", "pageSize", "status", "search"].some(
    (key) => incoming.has(key),
  );

  const path = hasPagination
    ? "/api/v1/me/tickets/page"
    : "/api/v1/me/tickets";

  const query = new URLSearchParams();

  if (hasPagination) {
    query.set("page", incoming.get("page") ?? "1");
    query.set("pageSize", incoming.get("pageSize") ?? "25");
    query.set("status", incoming.get("status") ?? "all");

    const search = incoming.get("search");
    if (search) query.set("search", search.slice(0, 100));
  }

  try {
    const url = new URL(path, apiUrl);
    if (hasPagination) url.search = query.toString();

    const upstream = await fetch(url, {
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
      { title: "Ticket service unavailable" },
      { status: 503 },
    );
  }
}
