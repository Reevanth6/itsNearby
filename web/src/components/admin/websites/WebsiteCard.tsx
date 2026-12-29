"use client";

import Link from "next/link";
import { when } from "@/components/admin/branches/format";
import { itemPathOf } from "@/components/admin/reviews/copy";
import type { StaffWebsite } from "@/lib/business-website-api";
import { WEBSITES_PATH, WEBSITE_CARD_COPY, WEBSITE_COPY } from "./labels";
import { OpenWebsiteLink } from "./OpenWebsiteLink";
import { StopShowing } from "./StopShowing";

// The website on the staff's page of a business (ST-121 design §8 item 4; DEC-107 items 5 and 6):
// the link customers get, the one they saw before, whether one waits, and "Stop showing it". A
// business that never had a link has no card.

type Props = {
  businessId: string;
  website: StaffWebsite;
  /** An archived business has no link to take away: the API answers 404. */
  isArchived: boolean;
  returnTo: string;
  onDone: (line: string) => void;
  onReload: () => void;
};

export function WebsiteCard({ businessId, website, isArchived, ...page }: Props) {
  const { current, previous, isWaiting } = website;
  if (current === null && previous === null && !isWaiting) return null;
  return (
    <section aria-labelledby="website-heading">
      <h2 id="website-heading">{WEBSITE_CARD_COPY.title}</h2>
      <dl>
        <dt>{WEBSITE_COPY.current}</dt>
        <dd>
          <span className="address-text">{current?.url ?? WEBSITE_COPY.none}</span>
          {current !== null && <OpenWebsiteLink link={current} />}
        </dd>
        {current !== null && (
          <>
            <dt>{WEBSITE_CARD_COPY.host}</dt>
            <dd className="address-text">{current.host ?? WEBSITE_COPY.unreadable}</dd>
          </>
        )}
        {previous !== null && (
          <>
            <dt>{WEBSITE_CARD_COPY.previous}</dt>
            <dd className="address-text">
              {previous.url}, until {when(previous.endedAt)}
            </dd>
          </>
        )}
      </dl>
      {isWaiting && (
        <p>
          <Link href={itemPathOf(WEBSITES_PATH, businessId)}>{WEBSITE_CARD_COPY.waiting}</Link>
        </p>
      )}
      {current !== null && !isArchived && (
        // Another link ends the form: its reason was about the one before.
        <StopShowing key={current.url} businessId={businessId} website={current.url} {...page} />
      )}
    </section>
  );
}
