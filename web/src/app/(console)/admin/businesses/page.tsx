"use client";

import Link from "next/link";
import { useEffect, useId, useRef, useState, type FormEvent } from "react";
import {
  BUSINESSES_COPY,
  BUSINESSES_PATH,
  STATUS_LABELS,
  USERS_COPY,
  USERS_PATH,
  labelOf,
  staffBusinessPath,
} from "@/components/admin/enforcement/labels";
import { Refusal, StaffFrame } from "@/components/admin/enforcement/StaffFrame";
import { useMayActAsPlatformAdmin } from "@/components/admin/enforcement/useStaffRead";
import { FormField } from "@/components/FormField";
import { useFieldProblems } from "@/components/use-field-problems";
import { restoreSession, useSession } from "@/lib/auth";
import {
  findBusinesses,
  isPhoneLike,
  type EnforcementOutcome,
  type FoundBusiness,
} from "@/lib/enforcement-api";

import type { FieldProblems } from "@/lib/field-problems";

// ST-081 slice 3 (design §3, §7; API-90.26): staff find a business by name or id, suspended and
// archived ones too. A phone number is refused before it is sent (security S-13).

const MIN_LENGTH = 3;

export default function FindBusinessPage() {
  const session = useSession();
  const may = useMayActAsPlatformAdmin();
  useEffect(() => {
    void restoreSession();
  }, []);
  return (
    <StaffFrame
      session={session}
      title={BUSINESSES_COPY.title}
      guest={BUSINESSES_COPY.guest}
      pagePath={BUSINESSES_PATH}
    >
      <h1>{BUSINESSES_COPY.title}</h1>
      {/* Another person signed in from another tab starts with an empty page (UX-AD-05). */}
      <Search key={session.user?.id} />
      {may === true && (
        <p>
          <Link href={USERS_PATH}>{USERS_COPY.title}</Link>
        </p>
      )}
    </StaffFrame>
  );
}

function problemsOf({ text }: { text: string }): FieldProblems {
  const typed = text.trim();
  if (typed.length < MIN_LENGTH) return { text: BUSINESSES_COPY.tooShort };
  return isPhoneLike(typed) ? { text: BUSINESSES_COPY.phone } : {};
}

function Search() {
  const ids = useId();
  const [text, setText] = useState("");
  const { form, problems, check } = useFieldProblems({ text }, problemsOf);
  const [isSearching, setIsSearching] = useState(false);
  const [found, setFound] = useState<EnforcementOutcome<FoundBusiness[]> | null>(null);
  // Only the latest search's answer shows (CS-40).
  const latest = useRef(0);

  async function search() {
    if (!check()) return;
    const mine = ++latest.current;
    setIsSearching(true);
    setFound(null);
    const outcome = await findBusinesses(text.trim());
    if (mine !== latest.current) return;
    setIsSearching(false);
    setFound(outcome);
  }

  return (
    <>
      <form
        ref={form}
        role="search"
        noValidate
        onSubmit={(event: FormEvent) => {
          event.preventDefault();
          void search();
        }}
      >
        <FormField
          id={ids}
          label={BUSINESSES_COPY.label}
          hint={BUSINESSES_COPY.hint}
          problem={problems.text}
        >
          {(control) => (
            <input
              {...control}
              value={text}
              maxLength={100}
              autoComplete="off"
              onChange={(event) => setText(event.target.value)}
            />
          )}
        </FormField>
        <button type="submit" disabled={isSearching}>
          {isSearching ? BUSINESSES_COPY.searching : BUSINESSES_COPY.search}
        </button>
      </form>
      <Found found={found} onRetry={() => void search()} />
    </>
  );
}

function Found({
  found,
  onRetry,
}: {
  found: EnforcementOutcome<FoundBusiness[]> | null;
  onRetry: () => void;
}) {
  if (found?.status === "refused") {
    return <Refusal refusal={found.refusal} pagePath={BUSINESSES_PATH} onRetry={onRetry} />;
  }
  const businesses = found?.value ?? [];
  return (
    <>
      <p role="status">{found !== null && countLine(businesses.length)}</p>
      {/* A list, not a table: four columns don't fit a phone (WCAG 1.4.10). */}
      {businesses.length > 0 && (
        <ul aria-label={BUSINESSES_COPY.listLabel}>
          {businesses.map((business) => (
            <li key={business.id}>
              <Link href={staffBusinessPath(business.id)}>{business.name}</Link>
              {business.localityName !== null && `, ${business.localityName}`}.{" "}
              {labelOf(
                STATUS_LABELS,
                business.statuses.isArchived ? "ARCHIVED" : business.statuses.operational,
              )}
              . {labelOf(STATUS_LABELS, business.statuses.verification)}.
            </li>
          ))}
        </ul>
      )}
    </>
  );
}

function countLine(count: number): string {
  if (count === 0) return BUSINESSES_COPY.none;
  return count === 1 ? "1 business found." : `${count} businesses found.`;
}
