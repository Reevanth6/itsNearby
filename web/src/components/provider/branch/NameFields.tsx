"use client";

import type { NameValues, Problems } from "./branch-form";
import { TextInput } from "./TextInput";

// A branch's names (ST-053 slice c1; AC-c11): the name, and its Kannada name, which the list shows
// on a Kannada page.

export function NameFields(props: {
  values: NameValues;
  problems: Problems;
  isDisabled: boolean;
  onChange: (next: NameValues) => void;
}) {
  const { values, problems, isDisabled, onChange } = props;
  return (
    <>
      <TextInput
        label="wp.branch.name"
        value={values.name}
        problem={problems.name}
        isDisabled={isDisabled}
        onChange={(name) => onChange({ ...values, name })}
      />
      <TextInput
        label="wp.branch.nameKn"
        value={values.nameKn}
        problem={problems.nameKn}
        isDisabled={isDisabled}
        lang="kn"
        onChange={(nameKn) => onChange({ ...values, nameKn })}
      />
    </>
  );
}
