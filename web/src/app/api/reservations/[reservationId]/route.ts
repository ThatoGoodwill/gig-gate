import { cookies } from "next/headers";
import { NextResponse } from "next/server";

const apiUrl = process.env.GIGGATE_API_URL ?? "http://localhost:8080";

export async function DELETE(
  _request: Request,
  { params }: { params: Promise<{ reservationId: string }> },
) {
  const token = (await cookies()).get("giggate_session")?.value;

  if (!token) {
    return NextResponse.json(
      { title: "Sign in required" },
      { status: 401 },
    );
  }

  const { reservationId } = await params;

  if (!/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(reservationId)) {
    return NextResponse.json(
      { title: "Invalid reservation ID" },
      { status: 400 },
    );
  }

  try {
    const upstream = await fetch(
      new URL(`/api/v1/reservations/${reservationId}`, apiUrl),
      {
        method: "DELETE",
        headers: {
          authorization: `Bearer ${token}`,
          accept: "application/json",
        },
        cache: "no-store",
      },
    );

    if (upstream.status === 204) {
      return new NextResponse(null, { status: 204 });
    }

    const payload = await upstream.json().catch(() => null);
    return NextResponse.json(payload ?? {}, { status: upstream.status });
  } catch {
    return NextResponse.json(
      { title: "Service unavailable" },
      { status: 503 },
    );
  }
}
