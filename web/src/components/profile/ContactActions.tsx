"use client";

import { useEffect, useRef } from "react";
import { Icon } from "@/components/Icon";
import { SignInLink } from "@/components/signin/SignInLink";
import { takeChosenAction } from "@/lib/chosen-action";
import { sendContactClick, type ContactKind } from "@/lib/contact-click";
import type { ContactLinks } from "@/lib/contact-links";
import { format, t, type Locale } from "@/lib/i18n";
import { openExternal, openWithoutReferrer } from "@/lib/navigate";
import { displayPhone, spokenPhone } from "@/lib/phone";
import type { ProfileAction } from "@/lib/profile-action";
import type { LocationType } from "@/lib/profile-api";
import { useBarRoom } from "./use-bar-room";
import { useBranchContacts } from "./use-branch-contacts";

export type ContactActionsProps = {
  locale: Locale;
  branchId: string;
  /** The business name, for the actions' accessible names ("Call Sharma Hardware"). */
  name: string;
  /** The page's canonical path, e.g. "/en/b/sharma-hardware-…": sign-in comes back here. */
  returnPath: string;
  locationType: LocationType;
  isPermanentlyClosed: boolean;
  /** Whether a guest who signs in finds a number (BUG-035). */
  hasPhone: boolean;
  /**
   * Whether a guest who signs in finds a website (ST-121). Left out on an item's page, which shows
   * the bar without the shop's website, to a signed-in visitor too.
   */
  hasWebsite?: boolean;
  /** The action a guest chose before signing in (`?action=`), run once when the contacts arrive. */
  pendingAction: ProfileAction | null;
};

/**
 * Call, WhatsApp, Directions and Website on the profile (ST-042 design §4, ADR-12, ID-01.1,
 * DEC-033, ST-121). Guests get sign-in links that come back with the action; signed-in users get
 * the phone and links from their own read. Actions are links, not buttons, since they navigate (UX
 * review §13); each tap is counted (ENG-04), but for the website's.
 */
export function ContactActions(props: ContactActionsProps) {
  // A closed branch reads no contacts and runs no pending action (SCR-MC-07, DEC-034).
  const contacts = useBranchContacts(props.branchId, !props.isPermanentlyClosed);
  usePendingAction(props, contacts.status === "ready" ? contacts.links : null);
  const bar = useBarRoom();
  const isRetried = useRef(false);
  useEffect(() => {
    // Try again goes once it has worked, so focus moves to what it brought.
    if (contacts.status === "ready" && isRetried.current) bar.current?.querySelector("a")?.focus();
  }, [bar, contacts.status]);
  // The banner says calls and directions are off (SCR-MC-07; DEC-034 keeps the data, the page hides
  // the buttons).
  if (props.isPermanentlyClosed) return null;
  // Nothing to sign in for: no number (BUG-035), no website, and a service area has no Directions.
  const isEmptyForGuests =
    !props.hasPhone && !props.hasWebsite && props.locationType === "SERVICE_AREA_ONLY";
  if (contacts.status === "sign-in" && isEmptyForGuests) return null;

  const label = format(t(props.locale, "a11y.contactBar"), { name: props.name });
  return (
    <div ref={bar} className="contact-bar" role="group" aria-label={label}>
      {contacts.status === "sign-in" && <GuestActions {...props} />}
      {contacts.status === "failed" && (
        <>
          <p role="status">{t(props.locale, "profile.contactsFailed")}</p>
          <button
            type="button"
            className="action"
            onClick={() => {
              isRetried.current = true;
              contacts.retry();
            }}
          >
            {t(props.locale, "results.retry")}
          </button>
        </>
      )}
      {contacts.status === "ready" && <SignedInActions {...props} links={contacts.links} />}
    </div>
  );
}

function GuestActions(props: ContactActionsProps) {
  const { locale, name, returnPath, locationType, hasPhone } = props;
  return (
    <>
      {hasPhone && (
        <SignInLink
          locale={locale}
          className="action"
          returnTo={`${returnPath}?action=call`}
          title={format(t(locale, "signin.toCall"), { name })}
        >
          <Icon name="phone" />
          <span>
            {t(locale, "profile.signInToCall")} <span className="visually-hidden">{name}</span>
          </span>
        </SignInLink>
      )}
      {/* A service area has no Directions at all, not even behind sign-in (UX review §13). */}
      {locationType !== "SERVICE_AREA_ONLY" && (
        <SignInLink
          locale={locale}
          className="action"
          returnTo={`${returnPath}?action=directions`}
          title={format(t(locale, "signin.forDirections"), { name })}
        >
          <Icon name="directions" />
          <span>
            {/* The button is one word; where it leads is still said (WCAG 2.4.4). */}
            {t(locale, "common.action.directions")}{" "}
            <span className="visually-hidden">
              {name}, {t(locale, "a11y.signInFirst")}
            </span>
          </span>
        </SignInLink>
      )}
      {props.hasWebsite && (
        <SignInLink
          locale={locale}
          className="action"
          returnTo={`${returnPath}?action=website`}
          title={format(t(locale, "signin.forWebsite"), { name })}
        >
          <Icon name="globe" />
          <span>
            {t(locale, "common.action.website")}{" "}
            <span className="visually-hidden">
              {name}, {t(locale, "a11y.signInFirst")}
            </span>
          </span>
        </SignInLink>
      )}
    </>
  );
}

function SignedInActions(props: ContactActionsProps & { links: ContactLinks }) {
  const { locale, branchId, name, pendingAction, links } = props;
  const tap = (kind: ContactKind) => () => sendContactClick(branchId, kind);
  return (
    <>
      {/* The number in full (ID-01.1), read digit by digit (SCR-WC-05, UX review §13). */}
      {links.call !== null && (
        <a className="action call" href={links.call.href} onClick={tap("CALL")}>
          <Icon name="phone" />
          <span>
            {t(locale, "common.action.call")} <span className="visually-hidden">{name}</span>
            <span className="phone" aria-hidden="true">
              {displayPhone(links.call.phone)}
            </span>
            <span className="visually-hidden">
              {", "}
              {format(t(locale, "a11y.phone"), { digits: spokenPhone(links.call.phone) })}
            </span>
          </span>
        </a>
      )}
      {links.call === null && pendingAction === "call" && <p>{t(locale, "profile.noPhone")}</p>}
      {links.whatsAppHref !== null && (
        <a
          className="action"
          href={links.whatsAppHref}
          target="_blank"
          rel="noopener noreferrer"
          onClick={tap("WHATSAPP")}
        >
          {t(locale, "common.action.whatsapp")} <span className="visually-hidden">{name}</span>
        </a>
      )}
      {links.directionsHref !== null && (
        <a
          className="action"
          href={links.directionsHref}
          target="_blank"
          rel="noopener noreferrer"
          onClick={tap("DIRECTIONS")}
        >
          <Icon name="directions" />
          <span>
            {t(locale, "common.action.directions")} <span className="visually-hidden">{name}</span>
          </span>
        </a>
      )}
      {props.hasWebsite !== undefined && (
        <WebsiteAction
          locale={locale}
          name={name}
          href={links.websiteHref}
          isAwaited={pendingAction === "website"}
        />
      )}
    </>
  );
}

/** The website staff approved, by the visitor's own read; no tap is counted (ST-121 design §10). */
function WebsiteAction(props: {
  locale: Locale;
  name: string;
  href: string | null;
  /** The visitor pressed Website before signing in: if it has gone since, the page says so. */
  isAwaited: boolean;
}) {
  const { locale, name, href, isAwaited } = props;
  if (href === null) return isAwaited ? <p>{t(locale, "profile.noWebsite")}</p> : null;
  return (
    <a className="action" href={href} target="_blank" rel="noopener noreferrer">
      <Icon name="globe" />
      <span>
        {t(locale, "common.action.website")} <span className="visually-hidden">{name}</span>
      </span>
    </a>
  );
}

/**
 * Runs the action chosen before signing in (or on a results card), if this tab holds its mark,
 * once (a ref, so React's strict-mode double effect can't run it twice), then takes `action` out
 * of the URL so a reload or Back doesn't call again (design §4, §8).
 */
function usePendingAction(
  { branchId, hasWebsite, pendingAction }: ContactActionsProps,
  links: ContactLinks | null,
): void {
  const hasRun = useRef(false);

  useEffect(() => {
    if (pendingAction === null || links === null || hasRun.current) return;
    hasRun.current = true;
    const url = new URL(window.location.href);
    url.searchParams.delete("action");
    window.history.replaceState(window.history.state, "", url);
    // Only an action tapped in this tab runs: an address alone, passed around, calls nobody.
    if (!takeChosenAction(url.pathname, pendingAction)) return;
    if (pendingAction === "website") {
      // In this tab, unlike a press: a browser blocks a new one that no press asked for (design §8).
      if (hasWebsite !== undefined && links.websiteHref !== null) {
        openWithoutReferrer(links.websiteHref);
      }
      return;
    }
    const target = pendingAction === "call" ? (links.call?.href ?? null) : links.directionsHref;
    if (target === null) return;
    sendContactClick(branchId, pendingAction === "call" ? "CALL" : "DIRECTIONS");
    openExternal(target);
  }, [branchId, hasWebsite, pendingAction, links]);
}
