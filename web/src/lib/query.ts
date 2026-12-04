/** `?name=value&…` for the parameters that are set, or "" when none are, so links never end in a bare "?". */
export function queryString(params: Record<string, string | undefined>): string {
  const query = new URLSearchParams(
    Object.entries(params).filter((param): param is [string, string] => param[1] !== undefined),
  ).toString();
  return query === "" ? "" : `?${query}`;
}
