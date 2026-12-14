import Link from "next/link";
import type { Metadata } from "next";

export const metadata: Metadata = {
  title: "Sign in",
  robots: { index: false, follow: false },
};

export default function LoginPage() {
  return (
    <main className="shell" style={{ paddingBlock: 72, maxWidth: 520 }}>
      <Link href="/" className="brand">
        <span className="brand-mark">G</span> GigGate
      </Link>
      <h1 style={{ marginTop: 52, fontSize: "2.4rem", letterSpacing: "-.06em" }}>
        Welcome back
      </h1>
      <p style={{ color: "var(--muted)", lineHeight: 1.6 }}>
        Sign in to manage your bookings and tickets.
      </p>
      <p style={{ color: "var(--muted)", marginTop: 36 }}>
        Sign-in form is the next implementation step. Your account will connect
        to the GigGate API.
      </p>
    </main>
  );
}
