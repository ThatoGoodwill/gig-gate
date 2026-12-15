import type { Metadata } from "next";
import "@fontsource-variable/geist";
import "./globals.css";
import { Providers } from "@/components/providers";

export const metadata: Metadata = {
  title: {
    default: "GigGate — Find your next experience",
    template: "%s | GigGate",
  },
  description: "Discover local events and secure your tickets with GigGate.",
  openGraph: {
    title: "GigGate — Find your next experience",
    description: "Discover local events and secure your tickets with GigGate.",
    type: "website",
  },
};

export default function RootLayout({ children }: Readonly<{ children: React.ReactNode }>) {
  return (
    <html lang="en-ZA">
      <body><Providers>{children}</Providers></body>
    </html>
  );
}
