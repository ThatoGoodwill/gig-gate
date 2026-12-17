import Link from "next/link";
import type { Metadata } from "next";
import { RegisterForm } from "./register-form";

export const metadata: Metadata = {
  title: "Create account | GigGate",
  robots: { index: false, follow: false },
};

export default async function RegisterPage({ searchParams }: { searchParams: Promise<{ next?: string }> }) {
  const params = await searchParams;
  const redirectTo = params.next?.startsWith("/") && !params.next.startsWith("//") ? params.next : "/tickets";
  return (
    <main className="auth-shell">
      <Link href="/" className="brand"><span className="brand-mark">G</span> GigGate</Link>
      <section className="auth-card">
        <h1>Create your account</h1>
        <p>Join GigGate to reserve tickets and keep your entry codes together.</p>
        <RegisterForm redirectTo={redirectTo} />
      </section>
    </main>
  );
}
