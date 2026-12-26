"use client";

import { useId, useRef, useState } from "react";
import { LocalitySearch } from "@/components/location/LocalitySearch";
import { RADIUS, setServiceAreas, type ServiceAreasAnswer } from "@/lib/branch-settings-api";
import type { ProviderBranch } from "@/lib/branches-api";
import { tp } from "@/lib/copy-provider";
import type { Choice } from "@/lib/location";
import { ConfirmSheet } from "../ConfirmSheet";
import { useProviderLocale } from "../ProviderLocale";
import { useBusiness } from "../useProviderBusiness";
import {
  areaLocalityOf,
  areaProblems,
  areasOf,
  areaValuesOf,
  hasDrawnArea,
  hasLocalities,
  isSameArea,
  MAX_RADIUS_KM,
  minRadiusKmOf,
  type AreaLocality,
  type AreaValues,
} from "./branch-settings-form";
import { BranchRefusalLine } from "./BranchRefusalLine";
import { SectionForm, type SectionProps } from "./BranchSections";
import { TextInput } from "./TextInput";
import { useIsStay } from "./use-is-stay";
import { useBranchSection } from "./useBranchSection";

// Where a service-area or hybrid branch works (ST-053 slice c2; AC-c5; design §33.3, §33.10 item
// 6): a distance around its locality, and the localities it lists already (BUG-025).
// A drawn area (the app's) can't be edited here; a save replaces it, so it asks first (M1).

export function ServiceAreaSection(props: SectionProps) {
  const { locale } = useProviderLocale();
  const { branch } = props;
  // A PG that shows only its area doesn't go to work there: it is where people find it (ST-114).
  const isStay = useIsStay(useBusiness().business.primaryCategoryId);
  const [isTrimmed, setIsTrimmed] = useState(false);
  const [isConfirming, setIsConfirming] = useState(false);
  const section = useBranchSection<AreaValues, ServiceAreasAnswer>({
    ...props,
    section: "area",
    saved: areaValuesOf(branch, locale),
    isSame: isSameArea,
    onSaved: (answer) => {
      setIsTrimmed(answer.isTrimmed);
      props.amend({ serviceAreas: answer.areas, version: answer.version });
    },
  });
  const send = async () => {
    const areas = areasOf(section.values);
    const outcome = await section.send((guard) => setServiceAreas(props.current(), areas, guard));
    // The sheet closes only once the areas are replaced; a refusal is said inside it.
    if (outcome?.status === "found") setIsConfirming(false);
  };
  const reloadFromSheet = () => {
    setIsConfirming(false);
    props.onReload();
  };
  const save = () => {
    setIsTrimmed(false);
    if (!section.check(areaProblems(section.values, branch, locale))) return;
    if (hasDrawnArea(branch)) setIsConfirming(true);
    else void send();
  };
  const min = minRadiusKmOf(branch.locationType);
  const isListing = hasLocalities(branch);
  return (
    <SectionForm
      id="branch-area"
      title={isStay ? "wp.stay.area.title" : "wp.area.title"}
      section={section}
      onSave={save}
    >
      <p>
        {tp(
          locale,
          isStay ? "wp.stay.area.hint" : isListing ? "wp.area.hint" : "wp.area.hintDistance",
        )}
      </p>
      <SavedAreas branch={branch} />
      <TextInput
        label="wp.area.radius"
        hint={tp(locale, isListing ? "wp.area.radiusHint" : "wp.area.radiusOnlyHint", {
          min,
          max: MAX_RADIUS_KM,
        })}
        value={section.values.radiusKm}
        problem={section.problems.radiusKm}
        isDisabled={section.isSending}
        inputMode="decimal"
        onChange={(radiusKm) => section.change({ ...section.values, radiusKm })}
      />
      {isListing && (
        <LocalityList
          localities={section.values.localities}
          problem={section.problems.localities}
          isDisabled={section.isSending}
          onChange={(localities) => section.change({ ...section.values, localities })}
        />
      )}
      {isTrimmed && <p role="note">{tp(locale, "wp.area.trimmed")}</p>}
      {!isConfirming && <BranchRefusalLine refusal={section.refusal} onReload={props.onReload} />}
      <ConfirmSheet
        isOpen={isConfirming}
        title={tp(locale, "wp.area.replaceTitle")}
        description={tp(locale, "wp.area.replaceBody")}
        keepLabel={tp(locale, "wp.area.keep")}
        confirmLabel={tp(locale, "wp.area.replace")}
        canConfirm
        isSending={section.isSending}
        onKeep={() => setIsConfirming(false)}
        onConfirm={() => void send()}
      >
        <BranchRefusalLine refusal={section.refusal} onReload={reloadFromSheet} />
      </ConfirmSheet>
    </SectionForm>
  );
}

/** What customers are told now: the distance, the localities, or that an area was drawn. */
function SavedAreas({ branch }: { branch: ProviderBranch }) {
  const { locale } = useProviderLocale();
  const radius = branch.serviceAreas.find((area) => area.kind === RADIUS);
  const around = radius?.aroundLocality ?? null;
  const aroundName =
    around === null ? null : locale === "kn" ? (around.nameKn ?? around.name) : around.name;
  if (branch.serviceAreas.length === 0) return <p>{tp(locale, "wp.area.none")}</p>;
  return (
    <>
      {radius !== undefined &&
        (aroundName === null ? (
          <p>{tp(locale, "wp.area.around", { km: radius.radiusKm as number })}</p>
        ) : (
          <p>
            {tp(locale, "wp.area.aroundLocality", {
              km: radius.radiusKm as number,
              locality: aroundName,
            })}
          </p>
        ))}
      {hasDrawnArea(branch) && <p role="note">{tp(locale, "wp.area.drawn")}</p>}
    </>
  );
}

/** The chosen localities, each with "Remove", and the search to add one (up to 30). */
function LocalityList(props: {
  localities: AreaLocality[];
  problem: string | undefined;
  isDisabled: boolean;
  onChange: (localities: AreaLocality[]) => void;
}) {
  const { locale } = useProviderLocale();
  const search = useRef<HTMLInputElement>(null);
  const errorId = `${useId()}-error`;
  const { localities, problem } = props;
  const add = (choice: Choice) => {
    const locality = areaLocalityOf(choice);
    if (locality === null || localities.some((chosen) => chosen.id === locality.id)) return;
    props.onChange([...localities, locality]);
  };
  return (
    <fieldset>
      <legend>{tp(locale, "wp.area.localities")}</legend>
      {localities.length > 0 && (
        <ul>
          {localities.map((locality) => {
            const name = locality.name ?? tp(locale, "wp.area.unnamed");
            return (
              <li key={locality.id}>
                {name}{" "}
                <button
                  type="button"
                  disabled={props.isDisabled}
                  aria-label={tp(locale, "wp.area.remove", { locality: name })}
                  onClick={() => props.onChange(localities.filter((at) => at.id !== locality.id))}
                >
                  ×
                </button>
              </li>
            );
          })}
        </ul>
      )}
      <LocalitySearch
        ref={search}
        locale={locale}
        errorId={problem === undefined ? undefined : errorId}
        onChoose={add}
      />
      {problem !== undefined && <p id={errorId}>{problem}</p>}
    </fieldset>
  );
}
