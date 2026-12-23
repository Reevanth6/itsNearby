"use client";

import { useEffect, useId, useRef, useState } from "react";
import type { FieldProblem } from "@/lib/auth";
import { CATEGORY_CLOSED } from "@/lib/category-closed";
import { createBusiness, type ClaimsOutcome, type CreatedBusiness } from "@/lib/claims-api";
import { tp } from "@/lib/copy-provider";
import { ClaimsRefusalLine } from "../claim/ClaimsRefusalLine";
import { useAttemptKey } from "../claim/useClaimAction";
import { MAXIMUM_LENGTH, MINIMUM_NAME_LENGTH, problemText } from "../profile-form";
import { useProviderLocale } from "../ProviderLocale";
import { useCallGuard } from "../use-call-guard";
import { useFocusOnRefusal } from "../use-focus-on-refusal";
import { useIsOnline } from "../useIsOnline";
import { Candidates, TooManySearches } from "./Candidates";
import { CategoryPicker, type ChosenCategory } from "./CategoryPicker";
import type { ChosenBusiness } from "./Onboarding";

// Step 2, "Basics", for a business that isn't listed (ST-053 slice f; design §27.2, §28.3 U34,
// U46, U47; API-40.3; AC-f2): its names, categories and description. A name match found since
// the check is a 409 that lists the candidates again, with focus on them (U34).

export type BasicsForm = {
  name: string;
  nameKn: string;
  primary: ChosenCategory | null;
  more: ChosenCategory[];
  description: string;
  /** The person saw candidates and chose "None of these" (API-40.3's acknowledgeDuplicates). */
  acknowledged: boolean;
};

export const EMPTY_BASICS: BasicsForm = {
  name: "",
  nameKn: "",
  primary: null,
  more: [],
  description: "",
  acknowledged: false,
};

type Props = {
  form: BasicsForm;
  onChange: (next: BasicsForm) => void;
  onBack: () => void;
  onCreated: (business: ChosenBusiness) => void;
  onClaim: (business: ChosenBusiness) => void;
};

type TextField = "displayName" | "displayNameKn" | "description";

/** The API fields this form shows an error under (the text fields and the category picker). */
const FORM_FIELDS = [
  "displayName",
  "displayNameKn",
  "description",
  "primaryCategoryId",
  "categoryIds",
];

export function BasicsStep({ form, onChange, onBack, onCreated, onClaim }: Props) {
  const { locale } = useProviderLocale();
  const isOnline = useIsOnline();
  const id = useId();
  const [isChecked, setIsChecked] = useState(false);
  const [isSending, setIsSending] = useState(false);
  const [answer, setAnswer] = useState<Exclude<
    ClaimsOutcome<CreatedBusiness>,
    { status: "found" }
  > | null>(null);
  const candidates = useRef<HTMLDivElement>(null);
  const isMounted = useRef(true);
  // A ref, not `isSending`: two sends before the next render must still see the first (lessons).
  const isRunning = useRef(false);
  useEffect(() => {
    isMounted.current = true;
    return () => {
      isMounted.current = false;
    };
  }, []);
  useEffect(() => {
    if (answer?.status === "duplicates") candidates.current?.focus();
  }, [answer]);

  const business = {
    displayName: form.name.trim(),
    displayNameKn: form.nameKn.trim() === "" ? null : form.nameKn.trim(),
    primaryCategoryId: form.primary?.id ?? "",
    categoryIds: form.more.map((item) => item.id),
    description: form.description.trim() === "" ? null : form.description.trim(),
  };
  // One key for each body: with and without the acknowledgement, which the API stores apart.
  const content = JSON.stringify(business);
  const keys = {
    plain: useAttemptKey(`${content}:plain`),
    acknowledged: useAttemptKey(`${content}:ack`),
  };
  const isNameShort = business.displayName.length < MINIMUM_NAME_LENGTH;
  const fields = answer?.status === "invalid" ? answer.fields : [];

  const focus = useFocusOnRefusal();
  const guard = useCallGuard();
  const create = async (acknowledged: boolean) => {
    setIsChecked(true);
    if (isNameShort || form.primary === null) {
      focus.refused();
      return;
    }
    if (isRunning.current) return;
    isRunning.current = true;
    setIsSending(true);
    setAnswer(null);
    const key = acknowledged ? keys.acknowledged : keys.plain;
    const outcome = await createBusiness(business, acknowledged, key, guard());
    isRunning.current = false;
    if (!isMounted.current) return;
    setIsSending(false);
    if (outcome.status === "found")
      onCreated({ businessId: outcome.value.id, name: outcome.value.displayName });
    else setAnswer(outcome);
  };

  const fieldError = (field: TextField): string | null => {
    const problem = fields.find((item) => item.field === field);
    if (problem !== undefined) return problemText(problem, locale);
    if (field === "displayName" && isChecked && isNameShort) {
      return tp(locale, "wp.error.tooShort", { min: MINIMUM_NAME_LENGTH });
    }
    return null;
  };
  const categoryError = categoryProblem(fields, isChecked && form.primary === null, locale);

  return (
    <form
      ref={focus.form}
      noValidate
      onSubmit={(event) => {
        event.preventDefault();
        void create(form.acknowledged);
      }}
    >
      <TextInput
        id={`${id}-name`}
        label={tp(locale, "wp.onb.find.name")}
        value={form.name}
        field="displayName"
        error={fieldError("displayName")}
        onChange={(name) => onChange({ ...form, name })}
      />
      <TextInput
        id={`${id}-name-kn`}
        label={tp(locale, "wp.onb.basics.nameKn")}
        value={form.nameKn}
        field="displayNameKn"
        lang="kn"
        error={fieldError("displayNameKn")}
        onChange={(nameKn) => onChange({ ...form, nameKn })}
      />
      <CategoryPicker
        primary={form.primary}
        more={form.more}
        error={categoryError}
        onPrimary={(primary, more) => onChange({ ...form, primary, more })}
        onMore={(more) => onChange({ ...form, more })}
      />
      <TextInput
        id={`${id}-description`}
        label={tp(locale, "wp.onb.basics.description")}
        value={form.description}
        field="description"
        isLong
        error={fieldError("description")}
        onChange={(description) => onChange({ ...form, description })}
      />
      <div ref={candidates} tabIndex={-1}>
        {answer?.status === "duplicates" && (
          <Candidates
            heading={tp(locale, "wp.onb.basics.duplicates")}
            candidates={answer.candidates}
            onClaim={onClaim}
            onNone={() => {
              onChange({ ...form, acknowledged: true });
              void create(true);
            }}
          />
        )}
      </div>
      {answer?.status === "rate-limited" ? (
        <TooManySearches retryAfterSeconds={answer.retryAfterSeconds} locale={locale} />
      ) : (
        answer?.status !== "duplicates" && (
          <ClaimsRefusalLine refusal={answer} formFields={FORM_FIELDS} />
        )
      )}
      {!isOnline && <p>{tp(locale, "wp.common.offline")}</p>}
      <button type="button" onClick={onBack}>
        {tp(locale, "wp.onb.back")}
      </button>{" "}
      <button type="submit" disabled={isSending || !isOnline} aria-busy={isSending}>
        {tp(locale, "wp.onb.continue")}
      </button>
    </form>
  );
}

/** The picker's error: the API's, or a missing main category once the person tried to go on. */
function categoryProblem(
  fields: readonly FieldProblem[],
  isPrimaryMissing: boolean,
  locale: Parameters<typeof tp>[0],
): string | null {
  const problem = fields.find(
    (item) => item.field === "categoryIds" || item.field === "primaryCategoryId",
  );
  if (problem?.code === CATEGORY_CLOSED) return tp(locale, "wp.category.closed");
  if (problem !== undefined) return tp(locale, "wp.error.invalid");
  return isPrimaryMissing ? tp(locale, "wp.onb.basics.primaryRequired") : null;
}

type InputProps = {
  id: string;
  label: string;
  value: string;
  field: TextField;
  error: string | null;
  lang?: string;
  isLong?: boolean;
  onChange: (next: string) => void;
};

/** U47: the API's limits, `lang="kn"` on the Kannada name; the error is read with the field. */
function TextInput({ id, label, value, field, error, lang, isLong, onChange }: InputProps) {
  const max = MAXIMUM_LENGTH[field] as number;
  const common = {
    id,
    value,
    maxLength: max,
    lang,
    dir: "auto" as const,
    "aria-invalid": error !== null,
    "aria-describedby": error === null ? undefined : `${id}-error`,
  };
  return (
    <p>
      <label htmlFor={id}>{label}</label>
      {isLong === true ? (
        <textarea {...common} onChange={(event) => onChange(event.target.value)} />
      ) : (
        <input {...common} onChange={(event) => onChange(event.target.value)} />
      )}
      {error !== null && <span id={`${id}-error`}>{error}</span>}
    </p>
  );
}
