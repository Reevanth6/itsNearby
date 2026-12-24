import Link from "next/link";
import { STAFF_PAGES } from "@/components/admin/staff-pages";

// Admin and moderator console (OPS-01, ARC-07.3). The API enforces roles; route gating here is only
// for UX.
export default function AdminHome() {
  return (
    <main>
      <h1>Admin console</h1>
      <ul className="grid">
        {STAFF_PAGES.map(({ href, title }) => (
          <li key={href} className="card">
            <Link href={href}>{title}</Link>
          </li>
        ))}
      </ul>
    </main>
  );
}
