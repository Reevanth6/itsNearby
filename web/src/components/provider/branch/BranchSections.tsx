"use client";

import { useEffect, useRef } from "react";
import type { CallGuard } from "@/lib/auth";
import {
  DRAFT,
  HYBRID,
  updateBranch,
  type BranchChanges,
  type ProviderBranch,
  type ShopLocationInput,
} from "@/lib/branches-api";
import { tpAs } from "@/lib/business-kind";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { useBusinessWords } from "../business-words";
import { BRANCH_LOCATION_ID } from "../paths";
import { useProviderLocale } from "../ProviderLocale";
import { AddressFields } from "./AddressFields";
import {
  addressProblems,
  addressValuesOf,
  isSameAddress,
  nameProblems,
  nameValuesOf,
  privateAddressOf,
  type AddressKind,
  type AddressValues,
  type NameValues,
} from "./branch-form";
import { BranchRefusalLine } from "./BranchRefusalLine";
import { NameFields } from "./NameFields";
import { ShopLocation } from "./ShopLocation";
import { useBranchSection } from "./useBranchSection";
import type { BranchWrites } from "./useBranchWrites";

// SCR-WP-06's sections that slice c1 builds (ST-053; design §12, §33.3): the name, the type (fixed
// once added), a shop's location and a service-area provider's private address; and the props
// and the form every section shares (c2's too). Each saves at the page's latest version (m1, Q2).

export type SectionProps = {
  branch: ProviderBranch;
  writes: BranchWrites;
  reloads: number;
  /** Sends the section's changes at the page's latest version. */
  update: (changes: BranchChanges, guard: CallGuard) => ReturnType<typeof updateBranch>;
  /** The branch's id and the page's latest version, for c2's writes (m1). */
  current: () => Pick<ProviderBranch, "id" | "version">;
  onSaved: (next: ProviderBranch) => void;
  /** Takes the part of the branch a c2 save answers (its areas or contacts, and the version). */
  amend: (changes: Partial<ProviderBranch>) => void;
  onReload: () => void;
};

export function NameSection(props: SectionProps) {
  const { locale } = useProviderLocale();
  const section = useBranchSection<NameValues>({
    ...props,
    section: "name",
    saved: nameValuesOf(props.branch),
    isSame: (first, second) => first.name === second.name && first.nameKn === second.nameKn,
    problemsOf: (values) => nameProblems(values, locale),
  });
  const save = () => {
    if (!section.check()) return;
    const { name, nameKn } = section.values;
    void section.send((guard) => props.update({ name: name.trim(), nameKn: nameKn.trim() }, guard));
  };
  return (
    <SectionForm id="branch-name" title="wp.branch.nameTitle" section={section} onSave={save}>
      <NameFields
        values={section.values}
        problems={section.problems}
        isDisabled={section.isSending}
        onChange={(next) => section.change(next)}
      />
      <BranchRefusalLine refusal={section.refusal} onReload={props.onReload} />
    </SectionForm>
  );
}

/**
 * A place to stay reads what customers see of its address (DEC-112); a branch of both kinds, which
 * it isn't offered (ST-114), keeps the words that say so.
 */
export function TypeSection({ branch }: { branch: ProviderBranch }) {
  const { locale } = useProviderLocale();
  const { isStay } = useBusinessWords();
  const speaker = isStay && branch.locationType !== HYBRID ? "stay" : "general";
  return (
    <section aria-labelledby="branch-type">
      <h2 id="branch-type">{tpAs(locale, speaker, "wp.branch.typeTitle")}</h2>
      <p>{tpAs(locale, speaker, `wp.branch.type.${branch.locationType}` as ProviderCopyKey)}</p>
      <p>{tpAs(locale, speaker, "wp.branch.typeFixed")}</p>
    </section>
  );
}

/** A shop's location (AC-c2, AC-c3, AC-c10): what customers see now, and a new one to save. */
export function LocationSection(props: SectionProps) {
  const { locale } = useProviderLocale();
  const section = useAddressSection(props, "location", "shop");
  const heading = useRef<HTMLHeadingElement>(null);
  // The overview's "confirm its location" leads here (ST-119 slice 5). The browser looks for
  // the part when the page opens, and the branch is read after that.
  useEffect(() => {
    if (window.location.hash === `#${BRANCH_LOCATION_ID}`) heading.current?.focus();
  }, []);
  const save = (location: ShopLocationInput) => {
    const { locality, pincode } = section.values;
    const changes = {
      publicLocation: location,
      localityId: (locality as { id: string }).id,
      pincode: pincode.trim(),
    };
    return section.send((guard) => props.update(changes, guard));
  };
  return (
    <section aria-labelledby={BRANCH_LOCATION_ID}>
      <h2 id={BRANCH_LOCATION_ID} ref={heading} tabIndex={-1}>
        {tp(locale, "wp.branch.locationTitle")}
      </h2>
      <SavedLocation branch={props.branch} />
      <form ref={section.form} noValidate onSubmit={(event) => event.preventDefault()}>
        <StaleLine isStale={section.isStale} />
        <AddressFields
          kind="shop"
          values={section.values}
          problems={section.problems}
          isDisabled={section.isSending}
          onChange={(field, value) => section.change({ ...section.values, [field]: value })}
        />
        <ShopLocation
          values={section.values}
          checkAddress={section.check}
          save={save}
          writes={props.writes}
          saveLabel="wp.branch.saveLocation"
          reloads={props.reloads}
          onReload={props.onReload}
        />
        <SavedLine isSaved={section.isSaved} />
      </form>
    </section>
  );
}

/** What customers see now, and a location waiting for staff (AC-c10, m7: the save's answer). */
function SavedLocation({ branch }: { branch: ProviderBranch }) {
  const { locale } = useProviderLocale();
  const addressText = branch.publicLocation?.addressText ?? null;
  const pending = branch.locationReview?.pending?.addressText ?? null;
  return (
    <>
      <p>
        {addressText === null
          ? tp(locale, "wp.branch.noLocation")
          : tp(locale, "wp.branch.current", { address: addressText })}
      </p>
      {branch.isLocationApproximate && <p>{tp(locale, "wp.branch.approximate")}</p>}
      {branch.locationReview !== null && (
        <div role="note">
          <p>
            {tp(
              locale,
              // A draft was never shown, so there is no earlier location (BUG-028).
              branch.status === DRAFT
                ? "wp.branch.locationWaitingNew"
                : "wp.branch.locationWaiting",
            )}
          </p>
          {pending !== null && (
            <p>{tp(locale, "wp.branch.pendingAddress", { address: pending })}</p>
          )}
        </div>
      )}
    </>
  );
}

/** A service-area provider's own address (S-58): private, never looked up, no point sent. */
export function PrivateAddressSection(props: SectionProps) {
  const { locale } = useProviderLocale();
  const { isStay } = useBusinessWords();
  const section = useAddressSection(props, "private", "private");
  const save = () => {
    if (!section.check()) return;
    const changes = {
      privateAddress: privateAddressOf(section.values),
      localityId: (section.values.locality as { id: string }).id,
    };
    void section.send((guard) => props.update(changes, guard));
  };
  return (
    <SectionForm id="branch-private" title="wp.branch.privateTitle" section={section} onSave={save}>
      <p>
        <span aria-hidden="true">🔒 </span>
        {tp(locale, "wp.branch.privateAddress")}
      </p>
      <p>{tp(locale, isStay ? "wp.stay.privateHint" : "wp.branch.privateHint")}</p>
      <AddressFields
        kind="private"
        values={section.values}
        problems={section.problems}
        isDisabled={section.isSending}
        onChange={(field, value) => section.change({ ...section.values, [field]: value })}
      />
      <BranchRefusalLine refusal={section.refusal} onReload={props.onReload} />
    </SectionForm>
  );
}

function useAddressSection(props: SectionProps, name: string, kind: AddressKind) {
  const { locale } = useProviderLocale();
  return useBranchSection<AddressValues>({
    ...props,
    section: name,
    saved: addressValuesOf(props.branch, locale),
    isSame: isSameAddress,
    problemsOf: (values) => addressProblems(values, kind, locale),
  });
}

type Section = ReturnType<typeof useBranchSection<NameValues>>;

/** A section's `h2` and its form, with the save button and its lines (U58). */
export function SectionForm(props: {
  id: string;
  title: ProviderCopyKey;
  section: Pick<Section, "form" | "isStale" | "isSaved" | "isSending" | "hasChanges">;
  onSave: () => void;
  children: React.ReactNode;
}) {
  const { locale } = useProviderLocale();
  const { section } = props;
  return (
    <section aria-labelledby={props.id}>
      <h2 id={props.id}>{tp(locale, props.title)}</h2>
      <form
        ref={section.form}
        noValidate
        onSubmit={(event) => {
          event.preventDefault();
          props.onSave();
        }}
      >
        <StaleLine isStale={section.isStale} />
        {props.children}
        <button type="submit" disabled={!section.hasChanges || section.isSending}>
          {tp(locale, "wp.common.save")}
        </button>
        <SavedLine isSaved={section.isSaved} />
      </form>
    </section>
  );
}

function StaleLine({ isStale }: { isStale: boolean }) {
  const { locale } = useProviderLocale();
  return isStale ? <p role="alert">{tp(locale, "wp.branch.changedElsewhere")}</p> : null;
}

function SavedLine({ isSaved }: { isSaved: boolean }) {
  const { locale } = useProviderLocale();
  return <p role="status">{isSaved ? tp(locale, "wp.common.saved") : ""}</p>;
}
