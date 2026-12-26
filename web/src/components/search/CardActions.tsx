"use client";

import Link from "next/link";
import { Icon, type IconName } from "@/components/Icon";
import { SignInLink } from "@/components/signin/SignInLink";
import { isPlainTap, rememberChosenAction } from "@/lib/chosen-action";
import { sendContactClick } from "@/lib/contact-click";
import { format, t, type CopyKey, type Locale } from "@/lib/i18n";
import type { ResultCard } from "@/lib/search-answer";

type CardActionsProps = {
  locale: Locale;
  card: ResultCard;
  /** The card's profile path, e.g. "/en/b/sharma-hardware-…". */
  profileHref: string;
  /** 1-based, across the pages loaded (ENG-04: the click says where it came from). */
  rankPosition: number;
};

/**
 * Call and Directions on a first-party card (ST-042 design §4, ADR-12, DEC-033), outside the
 * title's link so no control sits inside another (UX review §13). "Directions" is one word for a
 * guest too, as in the approved drawings (DEC-082). A guest signs in and comes back
 * to the profile, which runs the action. A signed-in user calls from the card, with the tap
 * counted; Directions opens the profile, where the point is read (cards carry none). The profile
 * builds the maps link only from its own read (`directionsHrefOf`: the right, a public point, never
 * a service area), never from the query string, so `?action=directions` can't open more.
 */
export function CardActions({ locale, card, profileHref, rankPosition }: CardActionsProps) {
  const { contact } = card;
  if (contact === null) return null;
  const directionsHref = `${profileHref}?action=directions`;

  if (contact.access === "SIGN_IN_REQUIRED") {
    return (
      <div className="card-actions">
        {contact.hasPhone && (
          <SignInLink
            locale={locale}
            className="action"
            returnTo={`${profileHref}?action=call`}
            title={format(t(locale, "signin.toCall"), { name: card.name })}
          >
            <ActionName
              locale={locale}
              icon="phone"
              copyKey="profile.signInToCall"
              name={card.name}
            />
          </SignInLink>
        )}
        {contact.hasDirections && (
          <SignInLink
            locale={locale}
            className="action"
            returnTo={directionsHref}
            title={format(t(locale, "signin.forDirections"), { name: card.name })}
          >
            <ActionName
              locale={locale}
              icon="directions"
              copyKey="common.action.directions"
              // One word on the button; where it leads is still said (WCAG 2.4.4).
              name={`${card.name}, ${t(locale, "a11y.signInFirst")}`}
            />
          </SignInLink>
        )}
      </div>
    );
  }
  if (contact.callHref === null && !contact.hasDirections) return null;
  const placement = { resultKind: card.kind, rankPosition };
  return (
    <div className="card-actions">
      {contact.callHref !== null && (
        <a
          className="action"
          href={contact.callHref}
          onClick={() => sendContactClick(card.branchId, "CALL", placement)}
        >
          <ActionName locale={locale} icon="phone" copyKey="common.action.call" name={card.name} />
        </a>
      )}
      {contact.hasDirections && (
        <Link
          className="action"
          href={directionsHref}
          onClick={(event) => {
            if (isPlainTap(event)) rememberChosenAction(directionsHref);
          }}
        >
          <ActionName
            locale={locale}
            icon="directions"
            copyKey="common.action.directions"
            name={card.name}
          />
        </Link>
      )}
    </div>
  );
}

/** "Call", read as "Call Sharma Hardware": several cards on a page have the same actions. */
function ActionName({
  locale,
  icon,
  copyKey,
  name,
}: {
  locale: Locale;
  icon: IconName;
  copyKey: CopyKey;
  name: string;
}) {
  return (
    <>
      <Icon name={icon} />
      <span>
        {t(locale, copyKey)} <span className="visually-hidden">{name}</span>
      </span>
    </>
  );
}
