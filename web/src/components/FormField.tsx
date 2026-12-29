import type { ReactNode } from "react";
import { FieldError } from "./FieldError";

// A form's field (BUG-049, BUG-050): its name, its box, its hint and its problem, one under the
// other, with the hint and the problem read with the box.

/** What ties a box to its name, its hint and its problem. */
export type FieldControl = {
  id: string;
  "aria-invalid": boolean;
  "aria-describedby": string | undefined;
};

type FormFieldProps = {
  id: string;
  label: ReactNode;
  hint?: ReactNode;
  /** What is wrong now, if a press was refused for it. */
  problem?: string | null;
  isAlert?: boolean;
  children: (control: FieldControl) => ReactNode;
};

export function FormField({ id, label, hint, problem, isAlert, children }: FormFieldProps) {
  const hasHint = hint !== undefined;
  const isWrong = problem !== undefined && problem !== null;
  const described = [hasHint && `${id}-hint`, isWrong && `${id}-error`].filter(Boolean).join(" ");
  return (
    <div className="field">
      <label htmlFor={id}>{label}</label>
      {children({
        id,
        "aria-invalid": isWrong,
        "aria-describedby": described === "" ? undefined : described,
      })}
      {hasHint && (
        <p id={`${id}-hint`} className="muted">
          {hint}
        </p>
      )}
      <FieldError id={`${id}-error`} isAlert={isAlert}>
        {problem}
      </FieldError>
    </div>
  );
}
