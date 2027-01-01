import type { Metadata } from "next";
import { Suspense } from "react";
import { FaultWatch } from "@/components/faults/FaultWatch";
import { OperatorLine } from "@/components/legal/OperatorLine";
import { ForgetSearches } from "@/components/search/ForgetSearches";
import { HistoryWatch } from "@/components/search/HistoryWatch";
import { SignInSheetHost } from "@/components/signin/SignInSheet";
import { SiteFooter } from "@/components/SiteFooter";
import { isLocale, t } from "@/lib/i18n";
import { shareMetadata } from "@/lib/share-metadata";
import { siteUrl } from "@/lib/site";
import "../globals.css";

type LocaleLayoutProps = {
  children: React.ReactNode;
  params: Promise<{ locale: string }>;
};

// Every page is rendered per request, so its scripts carry the nonce of the policy the middleware
// sets on that response (ST-092 design §4, DEC-094); a stored page would have none. Said here, so
// that a page that names its addresses (`generateStaticParams`) isn't stored either. What the API
// answered stays stored, as each read names its own time.
export const dynamic = "force-dynamic";

export async function generateMetadata({
  params,
}: Pick<LocaleLayoutProps, "params">): Promise<Metadata> {
  const { locale } = await params;
  const pageLocale = isLocale(locale) ? locale : "en";
  const title = t(pageLocale, "app.name");
  return {
    metadataBase: siteUrl(),
    title,
    description: t(pageLocale, "home.tagline"),
    ...shareMetadata(pageLocale, title),
  };
}

// Root layout for customer pages. The page language follows the route so screen readers and
// browsers use Kannada on /kn (BUG-001, WCAG 2.1 AA 3.1.1, D013). A first part that is no language
// (/admin/typo) is drawn in English, for the page that says so: a throw here would be a blank page.
export default async function LocaleLayout({ children, params }: LocaleLayoutProps) {
  const { locale: asked } = await params;
  const locale = isLocale(asked) ? asked : "en";

  return (
    <html lang={locale}>
      <body>
        <FaultWatch />
        <ForgetSearches />
        <HistoryWatch />
        <SignInSheetHost locale={locale}>{children}</SignInSheetHost>
        <SiteFooter locale={locale}>
          <Suspense>
            <OperatorLine locale={locale} />
          </Suspense>
        </SiteFooter>
      </body>
    </html>
  );
}
