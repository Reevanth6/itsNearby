import type { NextConfig } from "next";
import {
  CLOSED_POLICY,
  commonHeaders,
  pagePolicy,
  type HeaderSettings,
} from "./src/lib/security-headers";

// Fixed at build, as the browser bundle's own copies are: each environment builds its own image
// (ST-053 design §30.1 item 4).
const settings: HeaderSettings = {
  apiBaseUrl: process.env.NEXT_PUBLIC_API_BASE_URL,
  uploadOrigin: process.env.NEXT_PUBLIC_EVIDENCE_UPLOAD_ORIGIN,
  isDevelopment: process.env.NODE_ENV === "development",
};
// The middleware writes the pages' policy; made here once, so that a setting that isn't https (or
// http on loopback) fails the build, not every page.
pagePolicy(settings, "", false);

const nextConfig: NextConfig = {
  reactStrictMode: true,
  poweredByHeader: false,
  // Security headers (DEC-059 item 4, security S-33; src/lib/security-headers.ts). The policy here
  // is the closed one; the middleware puts a page's own in its place (ST-092 design §4).
  headers: () =>
    Promise.resolve([
      {
        source: "/:path*",
        headers: [
          ...commonHeaders(settings),
          { key: "Content-Security-Policy", value: CLOSED_POLICY },
        ],
      },
    ]),
};

export default nextConfig;
