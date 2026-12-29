import { confirming, SHARED_REFUSALS, type ReviewCopy } from "@/components/admin/reviews/copy";

// Console copy for the staff review of businesses' websites (ST-121 design §5, §8; DEC-107).
// English-first in R0, as the rest of the console.

export const WEBSITES_PATH = "/admin/business-websites";

export const WEBSITE_COPY = {
  listPath: WEBSITES_PATH,
  title: "Websites to check",
  intro:
    "Links that verified businesses want customers to see, oldest request first. Customers see " +
    "a new link only after you approve it.",
  guest: "to check websites.",
  caption: "Websites waiting for a check, oldest first",
  columns: ["Business", "New website", "Customers see now", "Asked on"],
  loading: "Loading websites…",
  empty: "No websites to check.",
  itemTitle: "Website to check",
  loadingItem: "Loading the website…",
  current: "Customers see now",
  none: "No website",
  pending: "The owner asked for",
  open: "Open it in a new tab",
  opens: "It opens",
  unreadable: "no address a browser can open",
  state: "Business now",
  states: {
    SUSPENDED: "Suspended. Customers don't see the shop, so they don't see its website either.",
    PERMANENTLY_CLOSED: "Closed for good. Customers see no buttons on its page.",
    TEMPORARILY_CLOSED: "Closed for now.",
  },
  guidance:
    "Before you approve, open the link. It must be this business's own page and open without a " +
    "warning. Look at the name after “It opens”: letters that copy another site's name show " +
    "there as “xn--”. Reject a page of another business, a chat or group link, a short link that " +
    "leads somewhere else, an app to download, or anything unsafe or meant for adults.",
  approve: "Show this website to customers",
  reject: "Don't show it",
  reasons: {
    APPROVE: {
      OWN_WEBSITE: "It is the business's own website",
      OWN_PAGE_ELSEWHERE: "It is the business's own page on another site",
    },
    REJECT: {
      OTHER_BUSINESS: "It belongs to another business",
      CHAT_OR_GROUP: "It opens a chat or a group",
      APP_DOWNLOAD: "It downloads an app or a file",
      UNSAFE_OR_ADULT: "Unsafe, or meant for adults",
      DOES_NOT_OPEN: "It doesn't open",
      OTHER: "Other",
    },
  },
  confirmApprove: confirming("Customers will see this website on the business's page."),
  confirmReject: confirming(
    "This link will be dropped, and customers keep seeing what they see now.",
  ),
  doneApprove: "Customers now see this website.",
  doneReject: "The link was dropped. Customers see what they saw before.",
  back: "Back to websites to check",
  refusals: {
    ...SHARED_REFUSALS,
    invalid:
      "This can't be saved. Check the decision and the note. A link that breaks our rules for " +
      "websites can only be rejected.",
    "conflict-of-interest":
      "You hold or held a role on this business, created it, claimed it, or asked for a link " +
      "that waits, so another staff member must decide.",
    "not-found":
      "This business has no website waiting. Someone may have decided it, the owner took it " +
      "back, or the business is no longer verified.",
    changed:
      "The owner changed this link since you opened it. Reload it to see what waits now, and " +
      "open the new one before you decide.",
  },
  retryLabels: { unavailable: "Try again", changed: "Reload the website" },
} as const satisfies ReviewCopy & Record<string, unknown>;

/** The website's card on the staff's page of a business (design §8 item 4; DEC-107 items 5, 6). */
export const WEBSITE_CARD_COPY = {
  title: "Website",
  host: "Address it opens",
  previous: "Before that",
  waiting: "A website waits for a check",
  stop: "Stop showing it",
  heading: "Stop showing this website",
  consequence:
    "Customers stop seeing this link straight away. The shop itself stays. The owner can ask " +
    "for a link again, and it waits for our team.",
  done: "Customers no longer see the website. The shop itself stays.",
  refusals: {
    ...WEBSITE_COPY.refusals,
    invalid: "This can't be saved. Check the reason and the note.",
    "conflict-of-interest":
      "You hold or held a role on this business, created it, claimed it, or asked for a link " +
      "that waits, so another staff member must do this.",
    "not-found":
      "Customers see no website of this business now. Someone took it away, or the owner did.",
    changed:
      "Customers see another website since you opened this page. Reload it, and look at that one.",
  },
  retryLabels: { changed: "Reload", "not-found": "Reload" },
} as const;
