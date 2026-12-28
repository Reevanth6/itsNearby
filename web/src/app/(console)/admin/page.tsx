"use client";

import Link from "next/link";
import { StaffFrame } from "@/components/admin/enforcement/StaffFrame";
import { STAFF_PAGES } from "@/components/admin/staff-pages";
import { useSession } from "@/lib/auth";

// Admin and moderator console (OPS-01, ARC-07.3). The API enforces roles; route gating here is only
// for UX.
export default function AdminHome() {
  return (
    <StaffFrame
      session={useSession()}
      title="Staff console"
      guest="to use the staff console."
      pagePath="/admin"
    >
      <h1>Staff console</h1>
      <ul className="grid">
        {STAFF_PAGES.map(({ href, title }) => (
          <li key={href} className="card">
            <Link href={href}>{title}</Link>
          </li>
        ))}
      </ul>
    </StaffFrame>
  );
}
