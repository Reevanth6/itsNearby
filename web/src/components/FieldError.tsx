import type { ReactNode } from "react";

// A field's problem (BUG-050, NFR-11, WCAG 3.3.1): one look on every form, at the field it is about
// and named by the field's `aria-describedby`. A span, as a fieldset, a label's row or a paragraph
// may hold it; the style sheet gives it its own line.

type FieldErrorProps = {
  id: string;
  /** Read out at once, for a form that doesn't move the focus to the field. */
  isAlert?: boolean;
  /** What is wrong; nothing is no message. */
  children: ReactNode;
};

export function FieldError({ id, isAlert = false, children }: FieldErrorProps) {
  if (children === undefined || children === null) return null;
  return (
    <span id={id} className="field-error" role={isAlert ? "alert" : undefined}>
      {children}
    </span>
  );
}
