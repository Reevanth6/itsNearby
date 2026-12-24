// ST-098 (DEC-083 item 5): the QR standee stays switched off until the brand name and the web
// address are final, because a printed code can't be changed.

/**
 * The site a printed code leads to, read on the server; null while standees are switched off. It
 * takes both settings, so a code never holds an address that nobody chose.
 */
export function standeeSite(): string | null {
  const address = process.env.WEB_SITE_URL?.trim();
  if (process.env.WEB_QR_STANDEE !== "on" || !address || !URL.canParse(address)) return null;
  const { origin, protocol, hostname } = new URL(address);
  return protocol === "https:" || hostname === "localhost" ? origin : null;
}
