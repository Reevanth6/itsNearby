"use client";

import { useEffect, useState } from "react";
import { getCategory } from "@/lib/api";
import { standeeLine, type StandeeLine } from "@/lib/standee";

type LineRead = { status: "found"; value: StandeeLine } | { status: "unavailable" };

/**
 * What the standee says for these categories (DEC-083). A category that can't be read is asked for
 * again, never guessed: the words go on paper. An answer for other categories is dropped.
 */
export function useStandeeLine(categoryIds: readonly string[]) {
  const key = categoryIds.join(",");
  const [read, setRead] = useState<{ key: string; outcome: LineRead }>();
  const [attempt, setAttempt] = useState(0);
  useEffect(() => {
    let isCurrent = true;
    const ids = key === "" ? [] : key.split(",");
    void Promise.all(ids.map((id) => getCategory(id, "en"))).then((answers) => {
      if (!isCurrent) return;
      const outcome: LineRead = answers.some((answer) => answer.status === "unavailable")
        ? { status: "unavailable" }
        : {
            status: "found",
            value: standeeLine(
              answers.map((answer) => (answer.status === "found" ? answer.value : null)),
            ),
          };
      setRead({ key, outcome });
    });
    return () => {
      isCurrent = false;
    };
  }, [key, attempt]);
  return {
    read: read?.key === key ? read.outcome : null,
    reload: () => setAttempt((count) => count + 1),
  };
}
