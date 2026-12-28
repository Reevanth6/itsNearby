// The site's security headers (ST-053 slice f; DEC-059 item 4; security S-33; ST-092, DEC-094).
// `next.config.ts` and the middleware both build them here, so this file imports nothing through
// "@/" and nothing that runs only in a browser.
//
// - Every address gets the closed policy from `next.config.ts`: nothing may load, run or be framed.
// - On a page, customer or console, the middleware puts the page's own policy in its place, with a
//   nonce made for that response: only scripts carrying it (or loaded by them) run. A nonce can't
//   be stored, so every page is rendered for its request.
// - An address that both forget is refused everything, never allowed everything.

export const DEFAULT_API_ORIGIN = "http://localhost:5080";
/** The compose store (ADR-15); production sets the Spaces origin (ST-084). */
export const DEFAULT_UPLOAD_ORIGIN = "http://localhost:9000";

const LOOPBACK_HOSTS = new Set(["localhost", "127.0.0.1", "[::1]"]);

/** The parts of the environment the headers depend on, all fixed at build. */
export type HeaderSettings = {
  apiBaseUrl: string | undefined;
  uploadOrigin: string | undefined;
  isDevelopment: boolean;
};

export type Header = { key: string; value: string };

/** Whether a URL's host is this machine's: the only place plain http is allowed (S-41). */
export function isLoopback(url: URL): boolean {
  return LOOPBACK_HOSTS.has(url.hostname);
}

/**
 * The origin of a configured URL: https, or http on loopback. Anything else throws, so a wrong
 * setting fails the build instead of shipping a policy that blocks or allows the wrong place.
 */
export function trustedOrigin(value: string | undefined, fallback: string, name: string): string {
  const text = value === undefined || value.trim() === "" ? fallback : value.trim();
  let url: URL;
  try {
    url = new URL(text);
  } catch {
    throw new Error(`${name} must be an absolute URL`);
  }
  const isAllowed = url.protocol === "https:" || (url.protocol === "http:" && isLoopback(url));
  if (!isAllowed) throw new Error(`${name} must be https, or http on loopback`);
  return url.origin;
}

/** The upload store's origin, as the PUT checks it and `connect-src` names it (S-31). */
export function uploadOriginOf(settings: Pick<HeaderSettings, "uploadOrigin">): string {
  return trustedOrigin(
    settings.uploadOrigin,
    DEFAULT_UPLOAD_ORIGIN,
    "NEXT_PUBLIC_EVIDENCE_UPLOAD_ORIGIN",
  );
}

function connectSources(settings: HeaderSettings): string {
  const api = trustedOrigin(settings.apiBaseUrl, DEFAULT_API_ORIGIN, "NEXT_PUBLIC_API_BASE_URL");
  return ["'self'", api, uploadOriginOf(settings)].join(" ");
}

/**
 * What an address gets that isn't a page: the site's files and routes. Inline styles stay, as the
 * logo's file has one for the dark theme; a style can't run code.
 */
export const CLOSED_POLICY = [
  "default-src 'none'",
  "style-src 'unsafe-inline'",
  "base-uri 'none'",
  "form-action 'none'",
  "frame-ancestors 'none'",
].join("; ");

/**
 * A page's policy, with this response's nonce (ST-053 design §30.1 item 2; ST-092 design §4). A
 * blob frame inherits its page's policy, so on the admin case page, which shows evidence
 * (`EvidencePanel`), the viewer's frame needs `object-src blob:` for Chromium's PDF viewer and
 * `frame-ancestors 'self'` to sit in the page. `frame-ancestors` overrides `X-Frame-Options`, so
 * that page can be framed by the site's own pages; every other page refuses all framing (security
 * S-46).
 */
export function pagePolicy(
  settings: HeaderSettings,
  nonce: string,
  showsEvidence: boolean,
): string {
  // React's refresh in `next dev` evaluates code; a built site never does.
  const evaluation = settings.isDevelopment ? " 'unsafe-eval'" : "";
  return [
    "default-src 'self'",
    `script-src 'self' 'nonce-${nonce}' 'strict-dynamic'${evaluation}`,
    "style-src 'self' 'unsafe-inline'",
    "img-src 'self' data: blob:",
    "font-src 'self'",
    `connect-src ${connectSources(settings)}`,
    // The admin evidence viewer shows a file from a blob URL (EvidencePanel.tsx).
    "frame-src blob:",
    `object-src ${showsEvidence ? "blob:" : "'none'"}`,
    "base-uri 'self'",
    "form-action 'self'",
    `frame-ancestors ${showsEvidence ? "'self'" : "'none'"}`,
  ].join("; ");
}

/**
 * What the site serves that isn't a page, by exact name: a file of `public/`, a metadata route or a
 * route handler. A new one is added here, or it is served as a page that isn't there; the
 * middleware's test finds it. Exact, so `/api/other` is an unknown page, with a page's policy
 * (security S-45).
 */
const FILES = new Set([
  "/api/revalidate",
  "/apple-icon.png",
  "/brand/pin.svg",
  "/brand/share-card.png",
  "/icon.svg",
  "/robots.txt",
  "/sitemap.xml",
]);

export function isFile(pathname: string): boolean {
  return FILES.has(pathname) || /^\/sitemaps\/[^/]+$/.test(pathname);
}

/** Whether a path is the admin case page, the one page that shows evidence in a frame. */
export function isEvidenceViewerPath(pathname: string): boolean {
  return /^\/admin\/verification\/[^/]+\/?$/i.test(pathname);
}

const PERMISSIONS_POLICY = "geolocation=(self), camera=(), microphone=(), payment=(), usb=()";

/**
 * A year: once a browser has seen the site over https, it asks for nothing of it over http. No
 * `preload`: joining the browsers' built-in list can't be undone quickly, so it is the owner's
 * decision to make separately.
 */
const TRANSPORT_SECURITY = "max-age=31536000; includeSubDomains";

/** Headers every response gets, whatever its policy. */
export function commonHeaders({ isDevelopment }: Pick<HeaderSettings, "isDevelopment">): Header[] {
  // NFR-08 (security scan 2026-12-26). Not while developing, where the site is plain http on this
  // machine; a browser ignores the header over http anyway, so a built site run locally is safe.
  const transport = isDevelopment
    ? []
    : [{ key: "Strict-Transport-Security", value: TRANSPORT_SECURITY }];
  return [
    ...transport,
    // A results URL holds what was searched and from where (security review ST-035, S-3).
    { key: "Referrer-Policy", value: "strict-origin-when-cross-origin" },
    { key: "X-Frame-Options", value: "DENY" },
    { key: "X-Content-Type-Options", value: "nosniff" },
    // ST-053 security S-60: location for this site's own pages only (the shop's GPS and the
    // customer's "Use current location"); no page uses the camera, microphone, payments or USB.
    { key: "Permissions-Policy", value: PERMISSIONS_POLICY },
  ];
}
