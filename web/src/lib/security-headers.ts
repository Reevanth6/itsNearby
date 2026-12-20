// The site's security headers (ST-053 slice f; DEC-059 item 4; security S-33; design §30 item 1,
// §30.1 items 1, 2 and 4). `next.config.ts` and the middleware both build them here, so this file
// imports nothing through "@/" and nothing that runs only in a browser.
//
// - Customer pages: a static policy. Next.js bootstraps with inline scripts, and only a per-request
//   nonce removes `'unsafe-inline'`; a nonce makes a page dynamic, and these pages need ISR
//   (ARC-07.1) and speed (owner, 2026-12-10).
// - `/provider` and `/admin`: they hold the access token in page memory and need no ISR, so each
//   response gets its own nonce, and only scripts carrying it (or loaded by them) run.
// - Every page: no framing by another site, no plugins, no `<base>` hijack, forms only to the site,
//   and connections (fetch, XHR, every redirect hop) only to the site, the API and upload store.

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

type PolicyParts = { script: string; object: string; frameAncestors: string };

function policy(settings: HeaderSettings, parts: PolicyParts): string {
  // React's refresh in `next dev` evaluates code; a built site never does.
  const script = settings.isDevelopment ? `${parts.script} 'unsafe-eval'` : parts.script;
  return [
    "default-src 'self'",
    `script-src ${script}`,
    "style-src 'self' 'unsafe-inline'",
    "img-src 'self' data: blob:",
    "font-src 'self'",
    `connect-src ${connectSources(settings)}`,
    // The admin evidence viewer shows a file from a blob URL (EvidencePanel.tsx).
    "frame-src blob:",
    `object-src ${parts.object}`,
    "base-uri 'self'",
    "form-action 'self'",
    `frame-ancestors ${parts.frameAncestors}`,
  ].join("; ");
}

/** The customer pages' policy (design §30 item 1). */
export function sitePolicy(settings: HeaderSettings): string {
  return policy(settings, {
    script: "'self' 'unsafe-inline'",
    object: "'none'",
    frameAncestors: "'none'",
  });
}

/**
 * A console page's policy, with this response's nonce (§30.1 item 2). A blob frame inherits its
 * page's policy, so on the admin case page, which shows evidence (`EvidencePanel`), the viewer's
 * frame needs `object-src blob:` for Chromium's PDF viewer and `frame-ancestors 'self'` to sit in
 * the page. `frame-ancestors` overrides `X-Frame-Options`, so that page can be framed by the site's
 * own pages; every other console page refuses all framing (security S-46).
 */
export function consolePolicy(
  settings: HeaderSettings,
  nonce: string,
  showsEvidence: boolean,
): string {
  return policy(settings, {
    script: `'self' 'nonce-${nonce}' 'strict-dynamic'`,
    object: showsEvidence ? "blob:" : "'none'",
    frameAncestors: showsEvidence ? "'self'" : "'none'",
  });
}

/**
 * Whether a path is a console page, whose policy the middleware sets per response. In any letter
 * case, as next.config's `headers()` leaves them out (security S-45).
 */
export function isConsolePath(pathname: string): boolean {
  return /^\/(provider|admin)(\/|$)/i.test(pathname);
}

/** Whether a console path is the admin case page, the one page that shows evidence in a frame. */
export function isEvidenceViewerPath(pathname: string): boolean {
  return /^\/admin\/verification\/[^/]+\/?$/i.test(pathname);
}

const PERMISSIONS_POLICY = "geolocation=(self), camera=(), microphone=(), payment=(), usb=()";

/** Headers every response gets, whatever its policy. */
export function commonHeaders(): Header[] {
  return [
    // A results URL holds what was searched and from where (security review ST-035, S-3).
    { key: "Referrer-Policy", value: "strict-origin-when-cross-origin" },
    { key: "X-Frame-Options", value: "DENY" },
    { key: "X-Content-Type-Options", value: "nosniff" },
    // ST-053 security S-60: location for this site's own pages only (the shop's GPS and the
    // customer's "Use current location"); no page uses the camera, microphone, payments or USB.
    { key: "Permissions-Policy", value: PERMISSIONS_POLICY },
  ];
}
