"use client";

import Link from "next/link";
import { tp } from "@/lib/copy-provider";
import { canMakeStandee } from "@/lib/standee";
import { branchStandeePath } from "../paths";
import { useProviderLocale } from "../ProviderLocale";
import { useBusiness } from "../useProviderBusiness";
import { useStandeeSite } from "./StandeeSite";

/** The way to the QR standee on a branch's page, or when it will be there (ST-098). */
export function StandeeCard({ branchId, status }: { branchId: string; status: string }) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  if (useStandeeSite() === null) return null;
  const canMake = canMakeStandee(business, status);
  return (
    <section aria-labelledby="standee-title">
      <h2 id="standee-title">{tp(locale, "wp.standee.title")}</h2>
      <p>{tp(locale, canMake ? "wp.standee.about" : "wp.standee.notYet")}</p>
      {canMake && (
        <Link className="action primary" href={branchStandeePath(business.id, branchId)}>
          {tp(locale, "wp.standee.make")}
        </Link>
      )}
    </section>
  );
}
