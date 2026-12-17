import { NextResponse } from "next/server";

export const dynamic = "force-dynamic";
export const revalidate = 0;

const apiUrl = process.env.GIGGATE_API_URL ?? "http://localhost:8080";
const safeName = /^[0-9a-f]{32}\.(jpg|png|webp)$/i;

export async function GET(
  _request: Request,
  { params }: { params: Promise<{ fileName: string }> },
) {
  const { fileName } = await params;

  if (!safeName.test(fileName)) {
    return new NextResponse(null, {
      status: 404,
      headers: { "cache-control": "no-store" },
    });
  }

  try {
    // Event covers are mutable deployment data. Do not let Next.js cache a
    // missing response or keep a stale copy after an image is replaced.
    const upstream = await fetch(
      new URL(`/api/v1/event-images/${fileName}`, apiUrl),
      { cache: "no-store" },
    );

    if (!upstream.ok) {
      return new NextResponse(null, {
        status: upstream.status,
        headers: {
          "cache-control": "no-store",
          "x-content-type-options": "nosniff",
        },
      });
    }

    const contentType = upstream.headers.get("content-type");
    if (!contentType || !["image/jpeg", "image/png", "image/webp"].includes(contentType)) {
      return new NextResponse(null, {
        status: 415,
        headers: {
          "cache-control": "no-store",
          "x-content-type-options": "nosniff",
        },
      });
    }

    return new NextResponse(await upstream.arrayBuffer(), {
      headers: {
        "content-type": contentType,
        "cache-control": "no-store, max-age=0",
        "x-content-type-options": "nosniff",
      },
    });
  } catch {
    return NextResponse.json(
      { title: "Image service unavailable" },
      {
        status: 503,
        headers: { "cache-control": "no-store" },
      },
    );
  }
}
