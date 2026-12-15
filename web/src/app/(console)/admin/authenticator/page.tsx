import { Suspense } from "react";
import { AuthenticatorScreen } from "@/components/admin/AuthenticatorScreen";

// ST-091: the staff code prompt and set-up (UX-AD-01). Client-rendered: the return path is in the
// query, and the API decides everything.
export default function AuthenticatorPage() {
  return (
    <main>
      <h1>Confirm it&apos;s you</h1>
      <Suspense fallback={<p className="muted">Loading…</p>}>
        <AuthenticatorScreen />
      </Suspense>
    </main>
  );
}
