"use client";

import Link from "next/link";
import type { ProviderBranch } from "@/lib/branches-api";
import { addressSpeakerOf, tpAs } from "@/lib/business-kind";
import { tp } from "@/lib/copy-provider";
import { canMakeStandee } from "@/lib/standee";
import { branchStandeePath } from "../paths";
import { useProviderLocale } from "../ProviderLocale";
import { useBusiness } from "../useProviderBusiness";
import { useStandeeSite } from "./StandeeSite";

type StandeeCardProps = { branch: Pick<ProviderBranch, "id" | "status" | "locationType"> };

/** The way to the QR standee on a branch's page, or when it will be there (ST-098). */
export function StandeeCard({ branch }: StandeeCardProps) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  if (useStandeeSite() === null) return null;
  const canMake = canMakeStandee(business, branch.status);
  return (
    <section aria-labelledby="standee-title">
      <h2 id="standee-title">{tp(locale, "wp.standee.title")}</h2>
      <p>
        {canMake
          ? tpAs(locale, addressSpeakerOf(branch), "wp.standee.about")
          : tp(locale, "wp.standee.notYet")}
      </p>
      {canMake && (
        <Link className="action primary" href={branchStandeePath(business.id, branch.id)}>
          {tp(locale, "wp.standee.make")}
        </Link>
      )}
    </section>
  );
}
