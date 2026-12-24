// Whether the page now opening was opened from the results page (ST-097c), so that its "Back to
// results" can step back to the list, kept at its place (DEC-026). Any doubt shows no link: a
// reload, a shared address and a page in between are not a way back to a list.

let hasJustLeftResults = false;

/**
 * The results page is going. React runs this in the same turn as the next page's first effects,
 * which may ask; whoever asks later came from somewhere else.
 */
export function leaveResults(): void {
  hasJustLeftResults = true;
  setTimeout(() => {
    hasJustLeftResults = false;
  }, 0);
}

export function cameFromResults(): boolean {
  return hasJustLeftResults;
}
