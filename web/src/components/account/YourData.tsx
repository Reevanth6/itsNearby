"use client";

import { useEffect, useState } from "react";
import { SignInLink } from "@/components/signin/SignInLink";
import {
  accountRequests,
  closingBusinesses,
  type AccountRequest,
  type ClosingBusiness,
} from "@/lib/account-api";
import { restoreSession, signOut, useSession } from "@/lib/auth";
import { forgetThisDevice } from "@/lib/forget-device";
import { format, t, type Locale } from "@/lib/i18n";
import { loadPage } from "@/lib/navigate";
import { DeleteBox } from "./DeleteBox";
import { DownloadBox } from "./DownloadBox";

/** SCR-MC-15 on the web (ST-115): the person's file, and closing their account. */
export function YourData({ locale }: { locale: Locale }) {
  const session = useSession();
  const [isLeaving, setIsLeaving] = useState(false);
  useEffect(() => {
    void restoreSession();
  }, []);

  async function leave() {
    setIsLeaving(true);
    forgetThisDevice();
    await signOut();
    // Its own page: it reads no session, as this account no longer has one (design §2).
    loadPage(`/${locale}/account/deleted`);
  }

  if (isLeaving) return <p role="status">{t(locale, "account.delete.leaving")}</p>;
  // Nothing until the session is known: a returning user never sees "Sign in" flash first.
  if (session.status === "unknown") return null;
  if (session.status === "guest")
    return (
      <p>
        <SignInLink
          locale={locale}
          returnTo={`/${locale}/account`}
          title={t(locale, "account.signIn")}
        >
          {t(locale, "account.signIn")}
        </SignInLink>
      </p>
    );
  return (
    <>
      <p className="account-phone">
        {format(t(locale, "account.signedInAs"), { phone: session.user.phoneMasked })}
      </p>
      <AccountBoxes key={session.user.id} locale={locale} onDeleted={() => void leave()} />
    </>
  );
}

type Account = { requests: AccountRequest[]; businesses: ClosingBusiness[] };

function AccountBoxes({ locale, onDeleted }: { locale: Locale; onDeleted: () => void }) {
  const [account, setAccount] = useState<Account | "loading" | "failed">("loading");
  const [attempt, setAttempt] = useState(0);
  useEffect(() => {
    Promise.all([accountRequests(), closingBusinesses()]).then(
      ([requests, businesses]) => setAccount({ requests, businesses }),
      () => setAccount("failed"),
    );
  }, [attempt]);

  if (account === "loading") return <p role="status">{t(locale, "account.loading")}</p>;
  if (account === "failed")
    return (
      <div role="alert">
        <p>{t(locale, "account.failed")}</p>
        <button
          type="button"
          onClick={() => {
            setAccount("loading");
            setAttempt(attempt + 1);
          }}
        >
          {t(locale, "account.retry")}
        </button>
      </div>
    );
  return (
    <>
      <DownloadBox locale={locale} requests={account.requests} />
      <DeleteBox locale={locale} businesses={account.businesses} onDeleted={onDeleted} />
    </>
  );
}
