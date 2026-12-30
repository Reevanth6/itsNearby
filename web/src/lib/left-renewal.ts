// BUG-070: a page can be left while it renews the session. The browser still takes the answer, a
// new refresh cookie (`keepalive`), but nothing tells the next page when. If that page used the old
// cookie meanwhile, the API would see it used twice and end the session (DEC-098). So a renewal is
// noted as it begins, and whoever uses the cookie next gives an unfinished one time to be answered.

const BEGAN_KEY = "itsnearby.renewalBegan";
/** From its beginning. Longer would keep a person waiting whose renewal was lost on the way. */
const ANSWER_WAIT_MS = 3_000;

/** This page's own: it knows how that one ended, and never waits for it. */
let own: string | null = null;

/** Runs a renewal. When it fails the note stays: the API may have taken the cookie all the same. */
export async function noting<T>(renewal: () => Promise<T>): Promise<T> {
  own = String(Date.now());
  store(own);
  const answer = await renewal();
  // Without the browser's lock another tab may have begun its own meanwhile, and noted that.
  if (stored() === own) store(null);
  return answer;
}

/** Waits for a renewal that a page now gone, or a tab without the browser's lock, didn't finish. */
export async function untilLeftRenewalIsAnswered(): Promise<void> {
  const began = stored();
  if (began === null || began === own) return;
  const waitMs = Number(began) + ANSWER_WAIT_MS - Date.now();
  // A clock that was set back would ask for hours.
  if (waitMs > 0 && waitMs <= ANSWER_WAIT_MS)
    await new Promise((resolve) => setTimeout(resolve, waitMs));
}

function stored(): string | null {
  try {
    return localStorage.getItem(BEGAN_KEY);
  } catch {
    return null;
  }
}

function store(began: string | null): void {
  try {
    if (began === null) localStorage.removeItem(BEGAN_KEY);
    else localStorage.setItem(BEGAN_KEY, began);
  } catch {
    // Storage blocked: as before, a page left in the middle may cost the session.
  }
}
