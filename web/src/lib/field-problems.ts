import type { FieldProblem } from "./api-problem";

// What a form says of its fields after a press it refused (BUG-050, NFR-11, 02 §11): a message
// goes as soon as its field is right, and says what is wrong now while it isn't. A field the press
// didn't refuse stays quiet until the next press, so nothing turns red under the person's hands.

/** Each field's problem by the field's name: the page's words, or a code they are made from. */
export type FieldProblems<P = string> = Partial<Record<string, P>>;

/** The API's field errors as codes by field; of several on one field, the first is said. */
export function codesOf(fields: readonly FieldProblem[]): FieldProblems {
  const codes: FieldProblems = {};
  for (const { field, code } of fields) codes[field] ??= code;
  return codes;
}

/**
 * A refused press: what was wrong, what the form held, and whether the form's own check finds
 * these problems in the values again. It can't find what the API said, or a half-typed date.
 */
export type Refusal<V extends object, P = string> = {
  canRecheck: boolean;
  problems: FieldProblems<P>;
  values: V;
};

/** What a form holds in a field, to tell whether it was edited since. */
export type ReadField<V extends object> = (values: V, field: string) => unknown;

/**
 * The problems of the last refused press as they stand with `values`. The form can check its own
 * again; what only the API can tell (a phone number in a name) stays until the field is edited.
 */
export function problemsNow<V extends object, P = string>(
  refusal: Refusal<V, P> | null,
  values: V,
  problemsOf: (values: V) => FieldProblems<P>,
  read: ReadField<V> = Reflect.get,
): FieldProblems<P> {
  const still: FieldProblems<P> = {};
  if (refusal === null) return still;
  const now = problemsOf(values);
  for (const [field, said] of Object.entries(refusal.problems)) {
    const isUntouched = read(values, field) === read(refusal.values, field);
    const problem = now[field] ?? (!refusal.canRecheck && isUntouched ? said : undefined);
    if (problem !== undefined) still[field] = problem;
  }
  return still;
}
