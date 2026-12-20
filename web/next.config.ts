import type { NextConfig } from "next";
import { commonHeaders, sitePolicy, type HeaderSettings } from "./src/lib/security-headers";

// Fixed at build, as the browser bundle's own copies are: each environment builds its own image
// (ST-053 design §30.1 item 4). A setting that isn't https (or http on loopback) fails the build.
const settings: HeaderSettings = {
  apiBaseUrl: process.env.NEXT_PUBLIC_API_BASE_URL,
  uploadOrigin: process.env.NEXT_PUBLIC_EVIDENCE_UPLOAD_ORIGIN,
  isDevelopment: process.env.NODE_ENV === "development",
};

// Every path but the consoles, whose policy carries a nonce the middleware makes per response.
const CUSTOMER_PATHS = "/:path((?!provider(?:/|$)|admin(?:/|$)).*)";

const nextConfig: NextConfig = {
  reactStrictMode: true,
  poweredByHeader: false,
  // Security headers (DEC-059 item 4, security S-33; src/lib/security-headers.ts).
  headers: () =>
    Promise.resolve([
      { source: "/:path*", headers: commonHeaders() },
      {
        source: CUSTOMER_PATHS,
        headers: [{ key: "Content-Security-Policy", value: sitePolicy(settings) }],
      },
    ]),
};

export default nextConfig;
