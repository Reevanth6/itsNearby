"use client";

import { useState } from "react";
import {
  problemsNow,
  type FieldProblems,
  type ReadField,
  type Refusal,
} from "@/lib/field-problems";
import { useFocusOnRefusal } from "./use-focus-on-refusal";

/**
 * What a form says of its fields (BUG-050, NFR-11): nothing before a press; after one it refused,
 * each problem at its field until the field is right, with the focus on the first (WCAG 3.3.1).
 */
export function useFieldProblems<V extends object, P = string>(
  values: V,
  problemsOf: (values: V) => FieldProblems<P>,
  read?: ReadField<V>,
) {
  const { form, refused } = useFocusOnRefusal();
  const [refusal, setRefusal] = useState<Refusal<V, P> | null>(null);
  const refuse = (problems: FieldProblems<P>, isFromApi: boolean) => {
    setRefusal({ isFromApi, problems, values });
    refused();
  };
  /** Whether the values can be sent; what is wrong shows at the fields. */
  const check = (): boolean => {
    const found = problemsOf(values);
    if (Object.keys(found).length > 0) {
      refuse(found, false);
      return false;
    }
    setRefusal(null);
    return true;
  };
  return {
    form,
    problems: problemsNow(refusal, values, problemsOf, read),
    check,
    /** What the API said of the fields that were sent. */
    refuseSent: (problems: FieldProblems<P>) => refuse(problems, true),
  };
}
