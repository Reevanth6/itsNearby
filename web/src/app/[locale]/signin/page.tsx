import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { isLocale, t } from "@/lib/i18n";
import { safeReturnTo } from "@/lib/returnTo";
import { SignInForm } from "./sign-in-form";

type SignInPageProps = {
  params: Promise<{ locale: string }>;
  searchParams: Promise<{ returnTo?: string | string[] }>;
};

// SCR-WC-12 sign-in (02 §4.1: not indexed).
export const metadata: Metadata = { robots: { index: false, follow: false } };

export default async function SignInPage({ params, searchParams }: SignInPageProps) {
  const { locale } = await params;
  if (!isLocale(locale)) notFound();
  const { returnTo } = await searchParams;

  return (
    <main>
      <h1>{t(locale, "signin.title")}</h1>
      <SignInForm locale={locale} returnTo={safeReturnTo(returnTo, locale)} />
    </main>
  );
}
