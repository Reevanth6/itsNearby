// What an API answer's field is, checked before it is used (CS-17). Apart from any API's own file, as
// a server page may use these and not the session (`auth.ts`), which only a browser has.

export function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

export const isText = (value: unknown): value is string => typeof value === "string";
export const isTextOrNull = (value: unknown): boolean => value === null || isText(value);
export const isNumber = (value: unknown): value is number =>
  typeof value === "number" && Number.isFinite(value);
