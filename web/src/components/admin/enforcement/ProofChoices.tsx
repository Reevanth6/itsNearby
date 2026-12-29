"use client";

import { FieldError } from "@/components/FieldError";
import { FORM_COPY, PROOF_LABELS } from "./labels";

type Props = {
  id: string;
  chosen: readonly string[];
  isDisabled: boolean;
  problem?: string | null;
  onChange: (chosen: string[]) => void;
};

/** What showed whose a stolen account is (ST-122, DEC-109): at least two, as codes only. */
export function ProofChoices({ id, chosen, isDisabled, problem, onChange }: Props) {
  const isWrong = problem !== undefined && problem !== null;
  return (
    <fieldset disabled={isDisabled} aria-describedby={`${id}-hint`}>
      <legend>{FORM_COPY.proofs}</legend>
      <p id={`${id}-hint`}>{FORM_COPY.proofsHint}</p>
      {Object.entries(PROOF_LABELS).map(([code, label]) => (
        <label key={code} className="check">
          <input
            type="checkbox"
            checked={chosen.includes(code)}
            aria-invalid={isWrong}
            aria-describedby={isWrong ? `${id}-error` : undefined}
            onChange={(event) =>
              onChange(
                event.target.checked ? [...chosen, code] : chosen.filter((other) => other !== code),
              )
            }
          />
          {label}
        </label>
      ))}
      <FieldError id={`${id}-error`}>{problem}</FieldError>
    </fieldset>
  );
}
