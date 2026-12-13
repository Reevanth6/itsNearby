// A URL slug as the API writes them (03 §3, migrations 0037/0038): lowercase ASCII words joined by
// single hyphens. Checked before a slug from a URL or an answer goes into a path or a request.
const SLUG = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;

export function isSlug(value: unknown): value is string {
  return typeof value === "string" && SLUG.test(value);
}
