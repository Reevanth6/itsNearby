"use client";

import { useEffect, useId, useRef, useState } from "react";
import { FieldError } from "@/components/FieldError";
import { useFieldProblems } from "@/components/use-field-problems";
import { CATEGORY_CLOSED } from "@/lib/category-closed";
import { createBusiness, type ClaimsOutcome, type CreatedBusiness } from "@/lib/claims-api";
import { tp } from "@/lib/copy-provider";
import { codesOf, type FieldProblems } from "@/lib/field-problems";
import type { Locale } from "@/lib/i18n";
import { ClaimsRefusalLine } from "../claim/ClaimsRefusalLine";
import { useAttemptKey } from "../claim/useClaimAction";
import { MAXIMUM_LENGTH, MINIMUM_NAME_LENGTH, problemText } from "../profile-form";
import { useProviderLocale } from "../ProviderLocale";
import { useCallGuard } from "../use-call-guard";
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

/** No main category chosen: this step's own code, beside the API's. */
const PRIMARY_MISSING = "primary_missing";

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

  const fields = useFieldProblems(business, problemsOf, readSent);
  const guard = useCallGuard();
  const create = async (acknowledged: boolean) => {
    if (!fields.check() || isRunning.current) return;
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
    else {
      if (outcome.status === "invalid") fields.refuseUnseen(codesOf(outcome.fields));
      setAnswer(outcome);
    }
  };

  const fieldError = (field: TextField): string | null => {
    const code = fields.problems[field];
    return code === undefined ? null : problemText({ field, code }, locale);
  };
  const categoryError = categoryProblem(fields.problems, locale);

  return (
    <form
      ref={fields.form}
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

type Business = { displayName: string; primaryCategoryId: string; categoryIds: string[] };

/** What this step can tell by itself, as the API's codes by the API's field names. */
function problemsOf({ displayName, primaryCategoryId }: Business): FieldProblems {
  return {
    ...(displayName.length < MINIMUM_NAME_LENGTH && { displayName: "too_short" }),
    ...(primaryCategoryId === "" && { primaryCategoryId: PRIMARY_MISSING }),
  };
}

/** What was sent of a field. The categories are one choice: a change of either answers both. */
function readSent(business: Business, field: string): unknown {
  return field === "primaryCategoryId" || field === "categoryIds"
    ? [business.primaryCategoryId, ...business.categoryIds].join()
    : Reflect.get(business, field);
}

/** The picker's error: the API's, or a missing main category once the person tried to go on. */
function categoryProblem(problems: FieldProblems, locale: Locale): string | null {
  switch (problems.primaryCategoryId ?? problems.categoryIds) {
    case undefined:
      return null;
    case PRIMARY_MISSING:
      return tp(locale, "wp.onb.basics.primaryRequired");
    case CATEGORY_CLOSED:
      return tp(locale, "wp.category.closed");
    default:
      return tp(locale, "wp.error.invalid");
  }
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
      <FieldError id={`${id}-error`}>{error}</FieldError>
    </p>
  );
}
