"use client";

import { usePathname, useSearchParams } from "next/navigation";
import { Suspense, useEffect } from "react";
import { urlShown } from "@/lib/results-history";

// ST-035 (DEC-026 item 7; design note, section 4a): loads the results page's history store on
// every page of the site. It then hears Back or Forward to a results entry from any page, before
// Next.js can write that entry's state anew without its kept point, and it hears each URL the site
// shows after that.

/** Shows nothing. */
export function HistoryWatch() {
  // `useSearchParams` in a page Next.js renders ahead of time needs a boundary of its own.
  return (
    <Suspense fallback={null}>
      <UrlWatch />
    </Suspense>
  );
}

function UrlWatch(): null {
  const path = usePathname();
  const query = useSearchParams().toString();
  useEffect(() => urlShown(path, query), [path, query]);
  return null;
}
