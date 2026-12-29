"use client";

import { WaitingItemPage } from "@/components/admin/reviews/WaitingItemPage";
import { WEBSITE_COPY } from "@/components/admin/websites/labels";
import {
  decideWebsite,
  findWebsite,
  type WebsiteItem,
  type WebsiteLink,
} from "@/lib/business-website-api";
import { websiteHrefOf } from "@/lib/website-link";

// ST-121 (design §8; DEC-107): one waiting website, both links with the host a browser opens, the
// business's public facts, and the decision.

export default function WebsiteCheckPage() {
  return (
    <WaitingItemPage
      copy={WEBSITE_COPY}
      review={{ find: findWebsite, decide: decideWebsite }}
      titleOf={(item) => item.displayName}
      askedFor={(item) => <BothLinks item={item} />}
      moreFacts={(item) => <BusinessState item={item} />}
      guidance={WEBSITE_COPY.guidance}
    />
  );
}

function BothLinks({ item }: { item: WebsiteItem }) {
  return (
    <>
      <dt>{WEBSITE_COPY.current}</dt>
      <dd>{item.current === null ? WEBSITE_COPY.none : <LinkToOpen link={item.current} />}</dd>
      <dt>{WEBSITE_COPY.pending}</dt>
      <dd>
        <LinkToOpen link={item.pending} />
      </dd>
    </>
  );
}

/**
 * The address as it was typed, where it leads, and a link that tells the site nothing of us. Only
 * a link whose host could be read is offered: nobody opens one without seeing where it leads.
 */
function LinkToOpen({ link }: { link: WebsiteLink }) {
  const href = websiteHrefOf(link.url);
  return (
    <>
      <span className="address-text">{link.url}</span>
      <br />
      {WEBSITE_COPY.opens}{" "}
      <strong className="address-text">{link.host ?? WEBSITE_COPY.unreadable}</strong>
      {href !== null && link.host !== null && (
        <>
          <br />
          <a href={href} target="_blank" rel="noopener noreferrer">
            {WEBSITE_COPY.open} <span className="visually-hidden">({link.host})</span>
          </a>
        </>
      )}
    </>
  );
}

/** Design §5: a suspended or closed business is listed too, and staff are told. */
function BusinessState({ item }: { item: WebsiteItem }) {
  const states: Readonly<Partial<Record<string, string>>> = WEBSITE_COPY.states;
  const state = states[item.operationalStatus];
  if (state === undefined) return null;
  return (
    <>
      <dt>{WEBSITE_COPY.state}</dt>
      <dd>{state}</dd>
    </>
  );
}
