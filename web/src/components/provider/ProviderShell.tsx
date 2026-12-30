"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useState, type MouseEvent, type ReactNode } from "react";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import type { MyBusiness, ProviderBusiness } from "@/lib/provider-api";
import { BusinessWordsContext, useReadWords } from "./business-words";
import { OfferNoticeProvider, useOfferNotice } from "./catalog/offer-notice";
import { ConfirmSheet } from "./ConfirmSheet";
import { branchesPath, PROVIDER_HOME_PATH } from "./paths";
import { useProviderLocale } from "./ProviderLocale";
import { HeaderEnd, HomeLogo, LoadingState, PlainHeader } from "./ProviderParts";
import { ProviderRefusalNotice, SignInLink } from "./ProviderRefusalNotice";
import { isSuspended, SuspendedNotice } from "./suspension";
import { BusinessContext, useShellReads } from "./useProviderBusiness";

// The frame of a business's pages (ST-053 slice b; design §12 "Shell", §17.3): a skip link; a
// header with the business switcher, the role badge, the language switch and the account; the
// business menu; and the page. The business id lives only in the URL (AC-b2). A branch's page has
// its own switcher (slice c1); "View public listing" comes with slice c2. The `provider` class
// gives every control a 48 px target (U12).

const MAIN_ID = "provider-main";

/** The roles in the order the badge names one: the widest first. */
const ROLE_ORDER = ["OWNER", "DRAFT_CREATOR", "BRANCH_MANAGER", "CATALOG_EDITOR"] as const;

export function businessPath(businessId: string): string {
  return `/provider/b/${encodeURIComponent(businessId)}`;
}

export function profilePath(businessId: string): string {
  return `${businessPath(businessId)}/profile`;
}

/** The business's name in the page's language: its Kannada name heads a Kannada page (AC-b10). */
export function businessName(business: ProviderBusiness, locale: Locale): string {
  return kannadaOr(business.displayName, business.displayNameKn, locale);
}

/** A listed business's name in the page's language (U23). */
export function listedName(business: MyBusiness, locale: Locale): string {
  return kannadaOr(business.name, business.nameKn, locale);
}

/** Whether a name shown on this page is its Kannada one, for its `lang` (UX-I18N-01). */
export function isKannadaName(nameKn: string | null, locale: Locale): boolean {
  return locale === "kn" && nameKn !== null;
}

function kannadaOr(name: string, nameKn: string | null, locale: Locale): string {
  return isKannadaName(nameKn, locale) ? (nameKn as string) : name;
}

export function ProviderShell({
  businessId,
  children,
}: {
  businessId: string;
  children: ReactNode;
}) {
  const { locale, session } = useProviderLocale();
  const reads = useShellReads(businessId, session.user?.id ?? null);
  const words = useReadWords(reads.business?.status === "found" ? reads.business.value : null);
  const pathname = usePathname();
  if (session.status !== "signed-in") {
    return (
      <>
        <PlainHeader />
        <main id={MAIN_ID} className="provider">
          <SignInLink returnTo={pathname} />
        </main>
      </>
    );
  }
  const { business } = reads;
  if (business === null) {
    return (
      <>
        <PlainHeader />
        <main id={MAIN_ID} className="provider">
          <LoadingState onRetry={reads.reload} />
        </main>
      </>
    );
  }
  if (business.status !== "found") {
    return (
      <>
        <PlainHeader />
        <main id={MAIN_ID} className="provider">
          <ProviderRefusalNotice refusal={business} returnTo={pathname} onRetry={reads.reload} />
        </main>
      </>
    );
  }
  return (
    <OfferNoticeProvider userId={session.user.id}>
      <a className="skip-link" href={`#${MAIN_ID}`}>
        {tp(locale, "wp.shell.skipToContent")}
      </a>
      <Header business={business.value} businesses={reads.businesses} />
      <BusinessMenu businessId={businessId} pathname={pathname} />
      <main id={MAIN_ID} className="provider">
        <BusinessContext.Provider
          value={{
            business: business.value,
            replace: reads.replace,
            reload: reads.reload,
            refresh: reads.refresh,
          }}
        >
          {isSuspended(business.value) && <SuspendedNotice text="wp.suspended.business" />}
          <BusinessWordsContext.Provider value={words}>{children}</BusinessWordsContext.Provider>
        </BusinessContext.Provider>
      </main>
    </OfferNoticeProvider>
  );
}

function Header({
  business,
  businesses,
}: {
  business: ProviderBusiness;
  businesses: MyBusiness[];
}) {
  const { locale } = useProviderLocale();
  const leave = useGuardedLeave();
  const role = ROLE_ORDER.find((name) => business.roles.includes(name));
  return (
    <header className="provider-header">
      <HomeLogo onClick={leave.onLink(PROVIDER_HOME_PATH)} />
      <Switcher business={business} businesses={businesses} />
      {role !== undefined && (
        <p className="provider-role">
          {tp(locale, "wp.shell.role", {
            role: tp(locale, `wp.shell.role.${role}` as ProviderCopyKey),
          })}
        </p>
      )}
      <HeaderEnd askFirst={(end) => leave.ask(end, "wp.offer.leave.signOutBody")} />
      {leave.sheet}
    </header>
  );
}

/**
 * A select of the caller's businesses when there are several, else the business's name. It moves
 * only on "Open": a select that navigates on change takes a keyboard user to the next business on
 * the first arrow key (WCAG 3.2.2, UX §26 U11).
 */
function Switcher({
  business,
  businesses,
}: {
  business: ProviderBusiness;
  businesses: MyBusiness[];
}) {
  const { locale } = useProviderLocale();
  const leave = useGuardedLeave();
  const [chosen, setChosen] = useState(business.id);
  const name = businessName(business, locale);
  if (businesses.length < 2) {
    const lang = isKannadaName(business.displayNameKn, locale) ? "kn" : undefined;
    return (
      <p className="provider-business" lang={lang}>
        {name}
      </p>
    );
  }
  return (
    <form
      onSubmit={(event) => {
        event.preventDefault();
        // B10: Open asks first too while the editor holds what was typed.
        if (chosen !== business.id) leave.go(businessPath(chosen));
      }}
    >
      <label>
        {tp(locale, "wp.shell.chooseBusiness")}{" "}
        <select value={chosen} onChange={(event) => setChosen(event.target.value)}>
          {businesses.map((item) => (
            <option
              key={item.id}
              value={item.id}
              lang={isKannadaName(item.nameKn, locale) ? "kn" : undefined}
            >
              {listedName(item, locale)}
            </option>
          ))}
        </select>
      </label>{" "}
      <button type="submit">{tp(locale, "wp.shell.switchGo")}</button>
      {leave.sheet}
    </form>
  );
}

/**
 * While the offer editor holds what was typed, leaving through the shell asks first, through the
 * same sheet as the editor's Cancel (ST-053 slice e2, E2-UX6); Back isn't guarded.
 */
function useGuardedLeave() {
  const { locale } = useProviderLocale();
  const router = useRouter();
  const { isUnsaved, setUnsaved } = useOfferNotice();
  const [waiting, setWaiting] = useState<{ leave: () => void; body: ProviderCopyKey } | null>(null);
  const ask = (leave: () => void, body: ProviderCopyKey = "wp.offer.leave.body") =>
    isUnsaved ? setWaiting({ leave, body }) : leave();
  const go = (href: string) => ask(() => router.push(href));
  /** For a link: it goes by itself while there is nothing to ask. */
  const onLink = (href: string) => (event: MouseEvent) => {
    if (!isUnsaved) return;
    event.preventDefault();
    go(href);
  };
  const sheet = waiting !== null && (
    <ConfirmSheet
      isOpen
      title={tp(locale, "wp.offer.leave.title")}
      description={tp(locale, waiting.body)}
      keepLabel={tp(locale, "wp.offer.leave.keep")}
      confirmLabel={tp(locale, "wp.offer.leave.confirm")}
      canConfirm
      isSending={false}
      onKeep={() => setWaiting(null)}
      onConfirm={() => {
        setUnsaved(false);
        setWaiting(null);
        waiting.leave();
      }}
    />
  );
  return { ask, go, onLink, sheet };
}

/** The business menu; its links go through `useGuardedLeave`. */
function BusinessMenu({ businessId, pathname }: { businessId: string; pathname: string }) {
  const { locale } = useProviderLocale();
  const leave = useGuardedLeave();
  const items = [
    { href: businessPath(businessId), label: tp(locale, "wp.shell.overview") },
    { href: profilePath(businessId), label: tp(locale, "wp.profile.title") },
    { href: branchesPath(businessId), label: tp(locale, "wp.branches.title") },
  ];
  return (
    <nav className="provider-menu" aria-label={tp(locale, "wp.shell.menu")}>
      <ul>
        {items.map((item) => (
          <li key={item.href}>
            <Link
              href={item.href}
              aria-current={item.href === pathname ? "page" : undefined}
              onClick={leave.onLink(item.href)}
            >
              {item.label}
            </Link>
          </li>
        ))}
      </ul>
      {leave.sheet}
    </nav>
  );
}
