"use client";

// ST-035 (DEC-026 item 7; design note, section 4a): loads the results page's history store on
// every page of the site. It then hears Back or Forward to a results entry from any page, before
// Next.js can write that entry's state anew without its kept point.
import "@/lib/results-history";

/** Shows nothing: its import is what matters. */
export function HistoryWatch(): null {
  return null;
}
