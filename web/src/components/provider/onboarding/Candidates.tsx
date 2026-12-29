"use client";

import type { DuplicateCandidate } from "@/lib/claims-api";
import { tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import { waitText } from "@/lib/wait-text";
import { useProviderLocale } from "../ProviderLocale";
import { SupportLink } from "../ProviderParts";
import type { ChosenBusiness } from "./Onboarding";

// The businesses a check or a create found (ST-053 slice f; design §27.2, §28.3 U31, U32): each
// by its name only, never a score or an area; "Claim this" when it can be claimed, otherwise that
// it has a verified owner and the way to support (no team invites exist yet). Then "None of these".

type Props = {
  heading: string;
  candidates: readonly DuplicateCandidate[];
  onClaim: (business: ChosenBusiness) => void;
  onNone: () => void;
};

export function Candidates({ heading, candidates, onClaim, onNone }: Props) {
  const { locale } = useProviderLocale();
  return (
    <>
      <p>{heading}</p>
      <ul>
        {candidates.map((candidate) => (
          <li key={candidate.businessId}>
            <span dir="auto">{candidate.name}</span>{" "}
            {candidate.claimable ? (
              <button
                type="button"
                aria-label={tp(locale, "wp.onb.find.claimLabel", { business: candidate.name })}
                onClick={() => onClaim({ businessId: candidate.businessId, name: candidate.name })}
              >
                {tp(locale, "wp.onb.find.claim")}
              </button>
            ) : (
              <>
                <span>{tp(locale, "wp.onb.find.notClaimable")}</span>
                <SupportLink />
              </>
            )}
          </li>
        ))}
      </ul>
      <button type="button" onClick={onNone}>
        {tp(locale, "wp.onb.find.noneOfThese")}
      </button>
    </>
  );
}

/** U32: the wait in words; without a Retry-After, none is made up (U22). */
export function TooManySearches({
  retryAfterSeconds,
  locale,
}: {
  retryAfterSeconds: number | null;
  locale: Locale;
}) {
  return (
    <p role="alert">
      {retryAfterSeconds === null
        ? tp(locale, "wp.onb.find.tooManyLater")
        : tp(locale, "wp.onb.find.tooMany", { time: waitText(retryAfterSeconds, locale) })}
    </p>
  );
}
