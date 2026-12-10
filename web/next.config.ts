import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  reactStrictMode: true,
  poweredByHeader: false,
  // A results URL holds what was searched and from where. It never leaves in a Referer, whatever
  // the browser's default (security review ST-035, S-3).
  headers: () =>
    Promise.resolve([
      {
        source: "/:path*",
        headers: [{ key: "Referrer-Policy", value: "strict-origin-when-cross-origin" }],
      },
    ]),
};

export default nextConfig;
