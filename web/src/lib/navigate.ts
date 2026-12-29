// Leaves the page for another app's link (the dialer, maps): one place, so tests can watch it
// (jsdom can't).
export function openExternal(href: string): void {
  window.location.assign(href);
}

/**
 * Opens another site in this tab without telling it where the visitor was (ST-121 design §8): only
 * a link can say so, not the address bar.
 */
export function openWithoutReferrer(href: string): void {
  const link = document.createElement("a");
  link.href = href;
  link.rel = "noreferrer";
  link.click();
}

type PageLocation = Pick<
  Location,
  "href" | "pathname" | "search" | "reload" | "replace" | "assign"
>;

/**
 * Loads a page of this site as a new document: after a sign-in every part of it then starts from
 * the session, with the consents recorded. This very page keeps its history entry, with what the
 * results page left in it (DEC-026); another address of it takes the entry's place.
 * Never a move within the app: a page the browser kept has no session until it loads (`auth.ts`).
 * A path here never has a fragment.
 */
export function loadPage(path: string, location: PageLocation = window.location): void {
  const target = new URL(path, location.href);
  if (target.pathname !== location.pathname) location.assign(path);
  else if (target.search !== location.search) location.replace(path);
  else location.reload();
}
