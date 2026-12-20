// Next.js supports browsers older than AbortSignal.timeout (Safari 16 / Chrome 103): without this
// fallback every timed request there would fail at once.
export function timeoutSignal(ms: number): AbortSignal {
  if (typeof AbortSignal.timeout === "function") return AbortSignal.timeout(ms);
  const controller = new AbortController();
  setTimeout(() => controller.abort(), ms);
  return controller.signal;
}

/**
 * Aborts when the first of `signals` does, with the same fallback for older browsers. The
 * fallback takes its listeners off every signal once one aborts: a page's signal outlives its
 * calls (ST-053 slice f, `useCallGuard`), and each call's timeout always ends (CS-41).
 */
export function firstSignal(signals: readonly AbortSignal[]): AbortSignal {
  if (typeof AbortSignal.any === "function") return AbortSignal.any([...signals]);
  const controller = new AbortController();
  const stop = () => {
    for (const signal of signals) signal.removeEventListener("abort", onAbort);
  };
  function onAbort(this: AbortSignal) {
    stop();
    controller.abort(this.reason);
  }
  for (const signal of signals) {
    if (signal.aborted) {
      stop();
      controller.abort(signal.reason);
      break;
    }
    signal.addEventListener("abort", onAbort);
  }
  return controller.signal;
}
