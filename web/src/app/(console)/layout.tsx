import type { Metadata } from "next";
import { ForgetSearches } from "@/components/search/ForgetSearches";
import "../globals.css";

export const metadata: Metadata = {
  title: "itsNearby for businesses",
  description: "Manage your business, branches and catalog on itsNearby.",
};

// Root layout for the provider dashboard and admin console (ARC-07.3). The server's frame is
// English; the provider pages set <html lang> in the browser from the person's language (ST-053
// design §17.3). TODO(R0, ST-053): the admin console's copy through t(); it stays English (UX M1).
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
