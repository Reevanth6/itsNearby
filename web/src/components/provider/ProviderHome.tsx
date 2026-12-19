"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { tp } from "@/lib/copy-provider";
import { readMyBusinesses, type MyBusiness, type ProviderOutcome } from "@/lib/provider-api";
import { useProviderLocale } from "./ProviderLocale";
import { LoadingState, PlainHeader, usePageTitle } from "./ProviderParts";
import { DASHBOARD_PATH, ProviderRefusalNotice, SignInLink } from "./ProviderRefusalNotice";
import { businessPath, isKannadaName, listedName } from "./ProviderShell";

// `/provider` (ST-053 slice b; design §17.3; AC-b1, AC-b2): no business → the way to create or
// claim one (the app until slice f's wizard); one → straight to it; several → a list to choose
// from. The chosen id goes only in the URL, never in storage.

export function ProviderHome() {
  const { session } = useProviderLocale();
  const userId = session.user?.id ?? null;
  const [read, setRead] = useState<ProviderOutcome<MyBusiness[]> | null>(null);
  const [reloads, setReloads] = useState(0);
  const router = useRouter();

  useEffect(() => {
    setRead(null);
    if (userId === null) return;
    let isCurrent = true;
    void readMyBusinesses().then((next) => {
      if (!isCurrent) return;
      if (next.status === "found" && next.value.length === 1) {
        router.replace(businessPath(next.value[0].id));
        return;
      }
      setRead(next);
    });
    return () => {
      isCurrent = false;
    };
  }, [userId, reloads, router]);

  const reload = () => setReloads((count) => count + 1);
  return (
    <>
      <PlainHeader />
      <main className="provider">
        <HomeBody read={userId === null ? "signed-out" : read} onRetry={reload} />
      </main>
    </>
  );
}

function HomeBody(props: {
  read: ProviderOutcome<MyBusiness[]> | "signed-out" | null;
  onRetry: () => void;
}) {
  const { read } = props;
  if (read === "signed-out") return <SignInLink returnTo={DASHBOARD_PATH} />;
  if (read === null) return <LoadingState onRetry={props.onRetry} />;
  if (read.status !== "found") {
    return (
      <ProviderRefusalNotice refusal={read} returnTo={DASHBOARD_PATH} onRetry={props.onRetry} />
    );
  }
  return read.value.length === 0 ? <NoBusiness /> : <Choose businesses={read.value} />;
}

function NoBusiness() {
  const { locale } = useProviderLocale();
  const heading = tp(locale, "wp.overview.noBusiness");
  usePageTitle(tp(locale, "wp.shell.pageTitleHome", { page: heading }));
  return (
    <>
      <h1>{heading}</h1>
      <p>{tp(locale, "wp.overview.noBusinessBody")}</p>
    </>
  );
}

function Choose({ businesses }: { businesses: MyBusiness[] }) {
  const { locale } = useProviderLocale();
  const heading = tp(locale, "wp.shell.chooseBusiness");
  usePageTitle(tp(locale, "wp.shell.pageTitleHome", { page: heading }));
  return (
    <>
      <h1>{heading}</h1>
      <ul>
        {businesses.map((business) => (
          <li key={business.id}>
            <Link
              href={businessPath(business.id)}
              lang={isKannadaName(business.nameKn, locale) ? "kn" : undefined}
            >
              {listedName(business, locale)}
            </Link>
          </li>
        ))}
      </ul>
    </>
  );
}
