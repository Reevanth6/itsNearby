import type { Refusal } from "@/lib/verification-api";
import { StaffRefusalNotice } from "../StaffRefusalNotice";
import { REFUSAL_TEXT } from "./labels";

type Props = { refusal: Refusal; returnTo: string; onRetry?: () => void };

/** The refusals a fresh read can cure, and the button that does it. */
const RETRY_LABELS: Partial<Record<Refusal, string>> = {
  unavailable: "Try again",
  changed: "Reload the case",
  "not-a-match": "Reload the case",
};

/**
 * A refused read or action on a verification case, with the way forward: sign in, the
 * authenticator, try again, or (when the claim changed under a decision, 412) reload the case to
 * decide on what is there now.
 */
export function RefusalNotice({ refusal, returnTo, onRetry }: Props) {
  return (
    <StaffRefusalNotice
      refusal={refusal}
      returnTo={returnTo}
      texts={REFUSAL_TEXT}
      retryLabels={RETRY_LABELS}
      onRetry={onRetry}
    />
  );
}
