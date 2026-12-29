import { useEffect, useRef, useState } from "react";

type Outcome<T, R> = { status: "done"; value: T } | { status: "refused"; refusal: R };

/**
 * Sends one change of the staff's, first preparing what is sent with it (its key, a grant). When
 * the change's answer is lost, the change may be made: what was sent is kept, so "Try again"
 * replays the stored answer instead of making a second change (API-03).
 */
export function useKeptChange<S, R extends string>(
  call: (sent: S) => Promise<Outcome<unknown, R | "unavailable">>,
  onDone: () => void,
) {
  const [isSending, setIsSending] = useState(false);
  const [refusal, setRefusal] = useState<R | "unavailable" | null>(null);
  const [kept, setKept] = useState<S | null>(null);
  const isMounted = useRef(true);
  useEffect(() => {
    isMounted.current = true;
    return () => {
      isMounted.current = false;
    };
  }, []);

  async function send(prepare: () => Promise<Outcome<S, R | "unavailable">>) {
    setIsSending(true);
    setRefusal(null);
    let sent = kept;
    if (sent === null) {
      const prepared = await prepare();
      if (!isMounted.current) return;
      if (prepared.status === "refused") return refuse(prepared.refusal, null);
      sent = prepared.value;
    }
    const outcome = await call(sent);
    if (!isMounted.current) return;
    if (outcome.status === "refused") {
      return refuse(outcome.refusal, outcome.refusal === "unavailable" ? sent : null);
    }
    setIsSending(false);
    onDone();
  }

  function refuse(next: R | "unavailable", keep: S | null) {
    setIsSending(false);
    setRefusal(next);
    setKept(keep);
  }

  return {
    isSending,
    refusal,
    /** The answer was lost: the next press sends the same change again. */
    isRetry: kept !== null,
    send,
    clearRefusal: () => setRefusal(null),
  };
}
