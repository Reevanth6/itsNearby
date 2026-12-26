import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { YourData } from "@/components/account/YourData";
import { SiteHeader } from "@/components/SiteHeader";
import { BRAND_NAME } from "@/lib/brand";
import { isLocale, t } from "@/lib/i18n";

type AccountPageProps = { params: Promise<{ locale: string }> };

export async function generateMetadata({ params }: AccountPageProps): Promise<Metadata> {
  const { locale } = await params;
  return {
    title: `${t(isLocale(locale) ? locale : "en", "account.title")} · ${BRAND_NAME}`,
    robots: { index: false, follow: false },
  };
}

/** SCR-MC-15 on the web (ST-115, B4): download what we hold about you, or close your account. */
export default async function AccountPage({ params }: AccountPageProps) {
  const { locale } = await params;
  if (!isLocale(locale)) notFound();
  return (
    <main className="account">
      <SiteHeader locale={locale} path="/account" />
      <h1>{t(locale, "account.title")}</h1>
      <YourData locale={locale} />
    </main>
  );
}
