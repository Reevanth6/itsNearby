import type { WebsiteLink } from "@/lib/business-website-api";
import { websiteHrefOf } from "@/lib/website-link";
import { WEBSITE_COPY } from "./labels";

/**
 * Opens a business's website for staff, telling the site nothing of us (ST-121 design §8). Only a
 * link whose host could be read is offered: nobody opens one without seeing where it leads.
 */
export function OpenWebsiteLink({ link }: { link: WebsiteLink }) {
  const href = websiteHrefOf(link.url);
  if (href === null || link.host === null) return null;
  return (
    <>
      <br />
      <a href={href} target="_blank" rel="noopener noreferrer">
        {WEBSITE_COPY.open} <span className="visually-hidden">({link.host})</span>
      </a>
    </>
  );
}
