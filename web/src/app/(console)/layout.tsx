import type { Metadata } from "next";
import "../globals.css";

export const metadata: Metadata = {
  title: "itsNearby for businesses",
  description: "Manage your business, branches and catalog on itsNearby.",
};

// Root layout for the provider dashboard and admin console (ARC-07.3). These consoles are English-first
// in R0; Kannada for providers arrives with the provider screens (SCR-WP-*).
export default function ConsoleLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="en">
      <body>{children}</body>
    </html>
  );
}
