"use client";

import { useId, useRef, useState } from "react";
import { LocalitySearch } from "@/components/location/LocalitySearch";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import type { Choice } from "@/lib/location";
import { useProviderLocale } from "../ProviderLocale";
import type { AddressField, AddressValues, Problems } from "./branch-form";
import { TextInput } from "./TextInput";

// A branch's address (ST-053 slice c1; design §33.3): a shop's, which customers see, or a
// service-area provider's own, which they never do (S-58: no point, the locality by name). The
// locality is chosen with the customer site's search (API-20.7).

type LocalityChoice = Extract<Choice, { source: "LOCALITY" }>;

type Props = {
  kind: "shop" | "private";
  values: AddressValues;
  problems: Problems;
  isDisabled: boolean;
  onChange: (field: AddressField, value: string | AddressValues["locality"]) => void;
};

export function AddressFields({ kind, values, problems, isDisabled, onChange }: Props) {
  const line1Label = kind === "shop" ? "wp.branch.line1" : "wp.branch.privateLine1";
  const text = (field: Exclude<AddressField, "locality">, label: ProviderCopyKey) => (
    <TextInput
      label={label}
      value={values[field]}
      problem={problems[field]}
      isDisabled={isDisabled}
      inputMode={field === "pincode" ? "numeric" : undefined}
      onChange={(value) => onChange(field, value)}
    />
  );
  return (
    <>
      {text("line1", line1Label)}
      {kind === "private" && text("line2", "wp.branch.line2")}
      {text("landmark", "wp.branch.landmark")}
      <LocalityField
        locality={values.locality}
        problem={problems.locality}
        isDisabled={isDisabled}
        onChoose={(locality) => onChange("locality", locality)}
      />
      {text("pincode", "wp.branch.pincode")}
    </>
  );
}

/** The chosen locality by name with "Change locality", or the search until one is chosen. */
function LocalityField(props: {
  locality: AddressValues["locality"];
  problem: string | undefined;
  isDisabled: boolean;
  onChoose: (locality: AddressValues["locality"]) => void;
}) {
  const { locale } = useProviderLocale();
  const [isSearching, setIsSearching] = useState(false);
  const search = useRef<HTMLInputElement>(null);
  const errorId = `${useId()}-error`;
  const problem = props.problem;
  if (props.locality !== null && !isSearching) {
    return (
      <div>
        <p>{tp(locale, "wp.branch.locality", { locality: props.locality.name })}</p>
        <button type="button" disabled={props.isDisabled} onClick={() => setIsSearching(true)}>
          {tp(locale, "wp.branch.changeLocality")}
        </button>
      </div>
    );
  }
  return (
    <div>
      <LocalitySearch
        ref={search}
        locale={locale}
        errorId={problem === undefined ? undefined : errorId}
        onChoose={(choice) => {
          setIsSearching(false);
          // LocalitySearch's choice is always a locality's, with its id and name.
          const locality = choice as LocalityChoice;
          props.onChoose({ id: locality.localityId as string, name: locality.label });
        }}
      />
      {problem !== undefined && <p id={errorId}>{problem}</p>}
    </div>
  );
}
