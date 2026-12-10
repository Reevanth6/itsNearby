const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** An id as the API writes them, checked before one from a URL is sent to it. */
export function isUuid(value: unknown): value is string {
  return typeof value === "string" && UUID.test(value);
}
