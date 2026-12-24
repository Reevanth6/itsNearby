"use client";

import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useEffect, useState } from "react";
import { restoreSession, useSession } from "@/lib/auth";
import { AUTHENTICATOR_ENTRY } from "@/lib/brand";
import { signInHref } from "@/lib/returnTo";
import { authenticatorHref, safeAdminReturn, verify } from "@/lib/staff-factor";
import { AuthenticatorSetup } from "./AuthenticatorSetup";
import { CodeForm } from "./CodeForm";
import { FACTOR_MESSAGES } from "./factor-messages";

// ST-091 (01 §1.3–1.4, UX-AD-01, DEC-040): staff type the code from their authenticator app once
// per session, again after 30 idle minutes, and at least every 12 hours. Staff without an app set
// up get the set-up steps. Then back to the admin page they came from.

export function AuthenticatorScreen() {
  const session = useSession();
  const router = useRouter();
  const returnTo = safeAdminReturn(useSearchParams().get("returnTo"));
  const [isSettingUp, setIsSettingUp] = useState(false);
  const [isSignedOut, setIsSignedOut] = useState(false);

  useEffect(() => {
    void restoreSession();
  }, []);

  if (session.status === "unknown") return <p className="muted">Loading…</p>;
  // A guest, or a session that ended while here: sign in, then back to this prompt.
  if (session.status === "guest" || isSignedOut)
    return (
      <p>
        <Link href={signInHref("en", authenticatorHref(returnTo))}>Sign in</Link> with your staff
        account first.
      </p>
    );

  const done = () => router.replace(returnTo);
  if (isSettingUp)
    return (
      <>
        <h2>Set up an authenticator app</h2>
        <AuthenticatorSetup onVerified={done} />
      </>
    );
  return (
    <>
      <p>
        Open your authenticator app and enter the 6-digit code it shows for {AUTHENTICATOR_ENTRY}.
      </p>
      <CodeForm
        label="Authenticator code"
        submitLabel="Continue"
        autoComplete="off"
        onSubmit={async (code) => {
          const outcome = await verify(code);
          if (outcome.status === "verified") {
            done();
            return null;
          }
          if (outcome.status === "not-enrolled") setIsSettingUp(true);
          if (outcome.status === "signed-out") setIsSignedOut(true);
          return FACTOR_MESSAGES[outcome.status];
        }}
      />
      <p>
        New staff member, or no app set up yet?{" "}
        <button type="button" className="link" onClick={() => setIsSettingUp(true)}>
          Set up an authenticator app
        </button>
      </p>
    </>
  );
}
