// An API problem (03 §4.2) as the web reads it: its status, code, `Retry-After` and `errors[]`.
// Split out of auth.ts (CS-10); auth.ts re-exports `ApiError` and `FieldProblem`.

/** One item of a problem's `errors[]` (03 §4.2): the field it is about and a lower-case code. */
export type FieldProblem = { field: string; code: string };

/**
 * An API problem (03 §4.2). `status` 0 with code `network` means the API could not be reached.
 * `fieldErrors` is the problem's `errors[]`, so a form can show each under its field. `candidates`
 * is API-40.3's 409 list as sent, unparsed: the caller that expects it checks its shape (ST-053
 * design §30 item 3).
 */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string,
    readonly retryAfterSeconds: number | null,
    readonly fieldErrors: readonly FieldProblem[] = [],
    readonly candidates: unknown = undefined,
  ) {
    super(code);
    this.name = "ApiError";
  }
}

/** The problem in a failed response; a body that isn't problem+json keeps code "unknown". */
export async function problemOf(response: Response): Promise<ApiError> {
  const retryAfter = Number.parseInt(response.headers.get("Retry-After") ?? "", 10);
  let code = "unknown";
  let fieldErrors: FieldProblem[] = [];
  let candidates: unknown = undefined;
  try {
    const body = (await response.json()) as {
      code?: unknown;
      errors?: unknown;
      candidates?: unknown;
    };
    if (typeof body.code === "string") code = body.code;
    fieldErrors = fieldProblemsOf(body.errors);
    candidates = body.candidates;
  } catch {
    // Not problem+json (a proxy error page): keep "unknown".
  }
  return new ApiError(
    response.status,
    code,
    Number.isNaN(retryAfter) ? null : retryAfter,
    fieldErrors,
    candidates,
  );
}

/** The well-formed items of `errors[]`; anything else in it is left out, never guessed at. */
function fieldProblemsOf(errors: unknown): FieldProblem[] {
  if (!Array.isArray(errors)) return [];
  return errors.flatMap((item: unknown) => {
    const { field, code } = (item ?? {}) as { field?: unknown; code?: unknown };
    return typeof field === "string" && typeof code === "string" ? [{ field, code }] : [];
  });
}
