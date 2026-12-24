import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { FaultWatch } from "@/components/faults/FaultWatch";
import { ForgetSearches } from "@/components/search/ForgetSearches";
import { HistoryWatch } from "@/components/search/HistoryWatch";
import { SignInSheetHost } from "@/components/signin/SignInSheet";
import { isLocale, t } from "@/lib/i18n";
import { offeredLocales } from "@/lib/offered-locales";
import "../globals.css";

type LocaleLayoutProps = {
  children: React.ReactNode;
  params: Promise<{ locale: string }>;
};

// Only the offered languages exist: any other is a 404 at the router, before layout code runs.
export const dynamicParams = false;

// Pre-render each offered language's tree (ARC-07.1, ST-096).
export function generateStaticParams() {
  return offeredLocales().map((locale) => ({ locale }));
}

export async function generateMetadata({
  params,
}: Pick<LocaleLayoutProps, "params">): Promise<Metadata> {
  const { locale } = await params;
  const pageLocale = isLocale(locale) ? locale : "en";
  return {
    title: t(pageLocale, "app.name"),
    description: t(pageLocale, "home.tagline"),
  };
}

// Root layout for customer pages. The page language follows the route so screen readers and browsers
// use Kannada on /kn (BUG-001, WCAG 2.1 AA 3.1.1, D013).
export default async function LocaleLayout({ children, params }: LocaleLayoutProps) {
  const { locale } = await params;
  if (!isLocale(locale)) notFound();

  return (
    <html lang={locale}>
      <body>
        <FaultWatch />
        <ForgetSearches />
        <HistoryWatch />
        <SignInSheetHost locale={locale}>{children}</SignInSheetHost>
      </body>
    </html>
  );
}
