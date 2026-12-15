import Link from "next/link";
import type { Metadata } from "next";
import { LoginForm } from "./login-form";

export const metadata: Metadata = {
  title: "Sign in | GigGate",
  robots: { index: false, follow: false },
};

export default async function LoginPage({ searchParams }: { searchParams: Promise<{ next?: string }> }) {
  const params = await searchParams;
  const redirectTo = params.next?.startsWith("/") && !params.next.startsWith("//") ? params.next : "/tickets";
  return (
    <main className="auth-shell">
      <Link href="/" className="brand"><span className="brand-mark">G</span> GigGate</Link>
      <section className="auth-card">
        <h1>Welcome back</h1>
        <p>Sign in to manage your bookings and tickets.</p>
        <LoginForm redirectTo={redirectTo} />
      </section>
    </main>
  );
}
