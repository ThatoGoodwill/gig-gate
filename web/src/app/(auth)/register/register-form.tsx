"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { z } from "zod";
import { zodResolver } from "@hookform/resolvers/zod";

const schema = z.object({
  displayName: z.string().trim().min(1).max(80),
  email: z.email(),
  password: z.string().min(8).max(128),
});
type Values = z.infer<typeof schema>;

export function RegisterForm({ redirectTo }: { redirectTo: string }) {
  const router = useRouter();
  const [serverError, setServerError] = useState("");
  const { register, handleSubmit, formState: { errors, isSubmitting } } = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: { displayName: "", email: "", password: "" },
  });

  async function submit(values: Values) {
    setServerError("");
    const response = await fetch("/api/auth/register", {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify(values),
    });
    if (!response.ok) {
      const problem = await response.json().catch(() => null);
      setServerError(problem?.detail ?? problem?.title ?? "Account creation failed. Check your details and try again.");
      return;
    }
    router.replace(redirectTo);
    router.refresh();
  }

  return (
    <form className="auth-form" onSubmit={handleSubmit(submit)} noValidate>
      <label className="form-field">
        Your name
        <input autoComplete="name" {...register("displayName")} />
        {errors.displayName && <span className="field-error">{errors.displayName.message}</span>}
      </label>
      <label className="form-field">
        Email address
        <input type="email" autoComplete="email" {...register("email")} />
        {errors.email && <span className="field-error">{errors.email.message}</span>}
      </label>
      <label className="form-field">
        Password
        <input type="password" autoComplete="new-password" {...register("password")} />
        {errors.password && <span className="field-error">{errors.password.message}</span>}
        <span className="field-hint">Use at least 8 characters.</span>
      </label>
      {serverError && <p className="form-error" role="alert">{serverError}</p>}
      <button className="primary-button" type="submit" disabled={isSubmitting}>
        {isSubmitting ? "Creating account…" : "Create account"}
      </button>
      <p className="form-footnote">Already have an account? <Link href="/login">Sign in</Link></p>
    </form>
  );
}
