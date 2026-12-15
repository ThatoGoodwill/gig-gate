import type { Metadata } from "next";
import "@fontsource-variable/geist";
import "./globals.css";
import { Providers } from "@/components/providers";

export const metadata: Metadata = {
  title: {
    default: "GigGate — Find your people. Feel the moment.",
    template: "%s | GigGate",
  },
  description:
    "Discover local experiences, book event tickets and get straight to the moments that bring South Africa together.",
  applicationName: "GigGate",
  openGraph: {
    title: "GigGate — Find your people. Feel the moment.",
    description:
      "Discover local experiences, book event tickets and get straight to the moments that bring South Africa together.",
    siteName: "GigGate",
    type: "website",
  },
  twitter: {
    card: "summary_large_image",
    title: "GigGate — Find your people. Feel the moment.",
    description: "Discover local experiences and book your next event with GigGate.",
  },
};

export default function RootLayout({ children }: Readonly<{ children: React.ReactNode }>) {
  return (
    <html lang="en-ZA">
      <body><Providers>{children}</Providers></body>
    </html>
  );
}
