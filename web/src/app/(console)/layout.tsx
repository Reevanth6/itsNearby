import type { Metadata } from "next";
import { FaultWatch } from "@/components/faults/FaultWatch";
import { ForgetSearches } from "@/components/search/ForgetSearches";
import { BRAND_NAME } from "@/lib/brand";
import "../globals.css";

export const metadata: Metadata = {
  title: `${BRAND_NAME} for businesses`,
  description: `Manage your business, branches and catalog on ${BRAND_NAME}.`,
};

// Every console page is rendered per request, so its scripts carry the nonce of the policy the
// middleware sets on that response (ST-053 design §30.1 item 2); a static page would have none.
export const dynamic = "force-dynamic";

// Root layout for the provider dashboard and admin console (ARC-07.3). The server's frame is
// English; the provider pages set <html lang> in the browser from the person's language (ST-053
// design §17.3). TODO(R0, ST-053): the admin console's copy through t(); it stays English (UX M1).
export default function ConsoleLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="en">
      <body>
        <FaultWatch />
        <ForgetSearches />
        {children}
      </body>
    </html>
  );
}
