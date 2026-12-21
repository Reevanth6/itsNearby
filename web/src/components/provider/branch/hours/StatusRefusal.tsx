"use client";

import { IN_PROGRESS_CODE, NOT_ALLOWED_CODE } from "@/lib/branch-hours-api";
import type { BranchRefusal } from "@/lib/branches-api";
import { tp } from "@/lib/copy-provider";
import { useProviderLocale } from "../../ProviderLocale";
import { waitText } from "../../wait-text";
import { BranchRefusalLine } from "../BranchRefusalLine";

// Why a live-status change did nothing (ST-053 slice d; design §36.8 item 8; AC-d11, AC-d13).
// A 412 or a 422 has already been followed by a fresh read, so the line says what happened and
// the page shows what is true now.

export function StatusRefusal(props: { refusal: BranchRefusal | null; onReload: () => void }) {
  const { locale } = useProviderLocale();
  const { refusal } = props;
  if (refusal === null) return null;
  switch (refusal.status) {
    case "conflict":
      return <p role="alert">{tp(locale, "wp.status.error.changed")}</p>;
    case "rate-limited":
      // The API's Retry-After is an upper bound (an hour), so the line says "within".
      return (
        <p role="alert">
          {refusal.retryAfterSeconds === null
            ? tp(locale, "wp.status.error.tooManyLater")
            : tp(locale, "wp.status.error.tooMany", {
                time: waitText(refusal.retryAfterSeconds, locale),
              })}
        </p>
      );
    case "refused":
      if (refusal.code === NOT_ALLOWED_CODE)
        return <p role="alert">{tp(locale, "wp.status.error.notAllowed")}</p>;
      if (refusal.code === IN_PROGRESS_CODE)
        return <p role="alert">{tp(locale, "wp.status.error.inProgress")}</p>;
      break;
  }
  return <BranchRefusalLine refusal={refusal} onReload={props.onReload} />;
}
