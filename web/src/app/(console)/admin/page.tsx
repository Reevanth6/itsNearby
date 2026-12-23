import Link from "next/link";

// Admin and moderator console (OPS-01, ARC-07.3). The API enforces roles; route gating here is only for UX.
export default function AdminHome() {
  return (
    <main>
      <h1>Admin console</h1>
      <ul>
        <li>
          <Link href="/admin/verification">Verification queue (claims)</Link>
        </li>
        <li>
          <Link href="/admin/branches">Branches to check (shop locations and phone changes)</Link>
        </li>
        <li>
          <Link href="/admin/business-renames">
            Names to check (new names of verified businesses)
          </Link>
        </li>
        <li>
          <Link href="/admin/businesses">Find a business (and suspend it)</Link>
        </li>
        <li>
          <Link href="/admin/users">Find a person (and lock the account)</Link>: Platform Admins
          only
        </li>
        <li>Taxonomy management</li>
        <li>Reports and moderation</li>
        <li>Audit log</li>
        <li>
          <Link href="/admin/zero-results">Searches that found nothing</Link>
        </li>
      </ul>
    </main>
  );
}
