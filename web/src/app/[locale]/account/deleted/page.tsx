import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { BrandLogo } from "@/components/BrandLogo";
import { isLocale, t } from "@/lib/i18n";

type DeletedPageProps = { params: Promise<{ locale: string }> };

export const metadata: Metadata = { robots: { index: false, follow: false } };

/**
 * Where a deleted account ends (ST-115 design §2). It reads no session and asks nobody to sign in:
 * the site's header would do both.
 */
export default async function AccountDeletedPage({ params }: DeletedPageProps) {
  const { locale } = await params;
  if (!isLocale(locale)) notFound();
  return (
    <main className="account">
      <Link href={`/${locale}`} className="brand">
        <BrandLogo />
      </Link>
      <h1>{t(locale, "account.deleted.title")}</h1>
      <p>{t(locale, "account.deleted.body")}</p>
      <p className="account-small">{t(locale, "account.deleted.search")}</p>
      <p>
        <Link href={`/${locale}`} className="action">
          {t(locale, "account.deleted.home")}
        </Link>
      </p>
    </main>
  );
}
