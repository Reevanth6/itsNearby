const REFRESH_LOCK = "itsnearby-refresh";

let lastTurn: Promise<unknown> = Promise.resolve();

/**
 * Runs what uses the refresh cookie one at a time, in the order asked, across this browser's tabs:
 * two uses at once would present one cookie twice, or let the answer to a sign-out remove the
 * cookie of the next sign-in (DEC-009). Web Locks need a secure context (https, or localhost in
 * development) and iOS 15.4, and storage; without them only this tab takes turns.
 */
export async function oneTabAtATime<T>(work: () => Promise<T>): Promise<T> {
  // Only ever called from the browser (effects and event handlers).
  const locks = navigator.locks as LockManager | undefined;
  let hasBegun = false;
  try {
    if (locks)
      return await locks.request(REFRESH_LOCK, () => {
        hasBegun = true;
        return work();
      });
  } catch (error) {
    // Refused before the work began: a browser that denies storage denies its lock too.
    if (hasBegun) throw error;
  }
  const turn = lastTurn.then(work);
  lastTurn = turn.catch(() => undefined);
  return turn;
}
