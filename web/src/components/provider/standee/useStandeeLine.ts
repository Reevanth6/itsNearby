"use client";

import { useEffect, useState } from "react";
import { getCategory, type CategoryDetail, type Lookup } from "@/lib/api";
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
    const show = (outcome: LineRead) => {
      if (isCurrent) setRead({ key, outcome });
    };
    Promise.all(ids.map((id) => getCategory(id, "en")))
      .then((answers) => show(lineOf(answers)))
      // An answer of another shape: said as one that couldn't be read, not left loading (CS-15).
      .catch(() => show({ status: "unavailable" }));
    return () => {
      isCurrent = false;
    };
  }, [key, attempt]);
  return {
    read: read?.key === key ? read.outcome : null,
    reload: () => setAttempt((count) => count + 1),
  };
}

function lineOf(answers: Lookup<CategoryDetail>[]): LineRead {
  if (answers.some((answer) => answer.status === "unavailable")) return { status: "unavailable" };
  const categories = answers.map((answer) => (answer.status === "found" ? answer.value : null));
  return { status: "found", value: standeeLine(categories) };
}
