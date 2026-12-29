import { businessReview, isWaitingItem, type WaitingItem } from "@/lib/business-review-api";
import { isObject, isText, isTextOrNull } from "@/lib/shape";

// The staff review of verified businesses' websites (ST-121 design §5, §8; DEC-107).

/** A link, and the host a browser opens in its ASCII form: a look-alike letter reads as "xn--…". */
export type WebsiteLink = { url: string; host: string | null };

/** One waiting link; `current` is the one customers get now, null for none. */
export type WebsiteItem = WaitingItem & {
  displayName: string;
  displayNameKn: string | null;
  current: WebsiteLink | null;
  pending: WebsiteLink;
  operationalStatus: string;
};

export const {
  list: listWebsites,
  find: findWebsite,
  decide: decideWebsite,
} = businessReview<WebsiteItem>({
  path: "/v1/admin/business-websites",
  name: "Business website",
  isItem: isWebsiteItem,
  // The link as well as its time: only what staff opened may be shown to customers.
  fenceOf: (item) => ({ website: item.pending.url }),
});

function isLink(value: unknown): value is WebsiteLink {
  return isObject(value) && isText(value.url) && isTextOrNull(value.host);
}

function isWebsiteItem(value: unknown): value is WebsiteItem {
  return (
    isWaitingItem(value) &&
    isText(value.displayName) &&
    isTextOrNull(value.displayNameKn) &&
    (value.current === null || isLink(value.current)) &&
    isLink(value.pending) &&
    isText(value.operationalStatus)
  );
}
