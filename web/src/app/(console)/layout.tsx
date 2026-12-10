import type { Metadata } from "next";
import { ForgetSearches } from "@/components/search/ForgetSearches";
import "../globals.css";

export const metadata: Metadata = {
  title: "itsNearby for businesses",
  description: "Manage your business, branches and catalog on itsNearby.",
};

// Root layout for the provider dashboard and admin console (ARC-07.3). English-first in R0.
// TODO(R0, ST-053): move console copy to t() and set <html lang> from the provider's chosen language (SCR-WP-*).
export default function ConsoleLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="en">
      <body>
        <ForgetSearches />
        {children}
      </body>
    </html>
  );
}
