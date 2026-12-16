import { NextResponse } from "next/server";

const apiUrl = process.env.GIGGATE_API_URL ?? "http://localhost:8080";
const safeName = /^[0-9a-f]{32}\.(jpg|png|webp)$/i;

export async function GET(_request: Request, { params }: { params: Promise<{ fileName: string }> }) {
  const { fileName } = await params;
  if (!safeName.test(fileName)) return new NextResponse(null, { status: 404 });
  try {
    const upstream = await fetch(new URL(`/api/v1/event-images/${fileName}`, apiUrl), { cache: "force-cache" });
    if (!upstream.ok) return new NextResponse(null, { status: upstream.status });
    const contentType = upstream.headers.get("content-type");
    if (!contentType || !["image/jpeg", "image/png", "image/webp"].includes(contentType))
      return new NextResponse(null, { status: 415 });
    return new NextResponse(await upstream.arrayBuffer(), {
      headers: { "content-type": contentType, "cache-control": "public, max-age=31536000, immutable", "x-content-type-options": "nosniff" },
    });
  } catch {
    return NextResponse.json({ title: "Image service unavailable" }, { status: 503 });
  }
}
