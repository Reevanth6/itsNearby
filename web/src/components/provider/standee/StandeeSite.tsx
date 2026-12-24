"use client";

import { createContext, useContext, type ReactNode } from "react";

// The server's setting for the owner's pages (ST-098, `lib/standee-site.ts`), read per request, so
// standees are switched on without a new build.

const StandeeSiteContext = createContext<string | null>(null);

export function StandeeSiteProvider(props: { site: string | null; children: ReactNode }) {
  return <StandeeSiteContext value={props.site}>{props.children}</StandeeSiteContext>;
}

/** The site a printed code leads to; null while standees are switched off. */
export function useStandeeSite(): string | null {
  return useContext(StandeeSiteContext);
}
