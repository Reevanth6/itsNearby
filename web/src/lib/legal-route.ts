import { notFound, permanentRedirect } from "next/navigation";
import { isLocale } from "@/lib/i18n";

/**
 * The legal pages and the grievance page are English only in R0 (Kannada deferred, DEC-047 Q1):
 * `/kn/…` moves to the same page under `/en/` (308), so the apps' links never 404. The middleware
 * does this first; this is the page's own guard. Any other locale is a 404.
 */
export function requireEnglish(locale: string, englishPath: `/en/${string}`): void {
  if (locale === "en") return;
  if (isLocale(locale)) permanentRedirect(englishPath);
  notFound();
}
