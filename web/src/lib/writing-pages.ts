import { locales } from "./i18n";

/** Signing in, a complaint, and "Report wrong info" of a shop or one of its offers. */
const WRITING_PAGES = new RegExp(`^/(?:${locales.join("|")})/(?:signin|grievance|b/.+/report)$`);

/**
 * Whether people write on the page at `path`, its language included. What they wrote is kept in the
 * page alone, so signing in doesn't load the page again and its foot leads to a new tab (BUG-052).
 * Their form is in `ForOnePerson`, so it isn't there for the next one either.
 */
export const isWritingPage = (path: string): boolean => WRITING_PAGES.test(path);
