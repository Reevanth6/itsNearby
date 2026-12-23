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
import { useMayEnforce } from "@/components/admin/enforcement/useStaffRead";
import { restoreSession, useSession } from "@/lib/auth";
import {
  findBusinesses,
  isPhoneLike,
  type EnforcementOutcome,
  type FoundBusiness,
} from "@/lib/enforcement-api";

// ST-081 slice 3 (design §3, §7; API-90.26): staff find a business by name or id, suspended and
// archived ones too. A phone number is refused before it is sent (security S-13).

const MIN_LENGTH = 3;

export default function FindBusinessPage() {
  const session = useSession();
  const may = useMayEnforce();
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

function Search() {
  const ids = useId();
  const [text, setText] = useState("");
  const [problem, setProblem] = useState<string | null>(null);
  const [isSearching, setIsSearching] = useState(false);
  const [found, setFound] = useState<EnforcementOutcome<FoundBusiness[]> | null>(null);
  const field = useRef<HTMLInputElement>(null);
  // Only the latest search's answer shows (CS-40).
  const latest = useRef(0);

  async function search() {
    const typed = text.trim();
    const wrong =
      typed.length < MIN_LENGTH
        ? BUSINESSES_COPY.tooShort
        : isPhoneLike(typed)
          ? BUSINESSES_COPY.phone
          : null;
    setProblem(wrong);
    if (wrong !== null) {
      field.current?.focus();
      return;
    }
    const mine = ++latest.current;
    setIsSearching(true);
    setFound(null);
    const outcome = await findBusinesses(typed);
    if (mine !== latest.current) return;
    setIsSearching(false);
    setFound(outcome);
  }

  return (
    <>
      <form
        role="search"
        noValidate
        onSubmit={(event: FormEvent) => {
          event.preventDefault();
          void search();
        }}
      >
        <label>
          {BUSINESSES_COPY.label}
          <input
            ref={field}
            value={text}
            maxLength={100}
            autoComplete="off"
            aria-invalid={problem !== null}
            aria-describedby={`${ids}-hint${problem === null ? "" : ` ${ids}-problem`}`}
            onChange={(event) => {
              setText(event.target.value);
              setProblem(null);
            }}
          />
        </label>
        <p id={`${ids}-hint`} className="muted">
          {BUSINESSES_COPY.hint}
        </p>
        {problem !== null && (
          <p id={`${ids}-problem`} role="alert">
            {problem}
          </p>
        )}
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
      {businesses.length > 0 && (
        <table className="report">
          <caption>{BUSINESSES_COPY.caption}</caption>
          <thead>
            <tr>
              {BUSINESSES_COPY.columns.map((column) => (
                <th key={column} scope="col">
                  {column}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {businesses.map((business) => (
              <tr key={business.id}>
                <th scope="row">
                  <Link href={staffBusinessPath(business.id)}>{business.name}</Link>
                </th>
                <td>{business.localityName}</td>
                <td>
                  {labelOf(
                    STATUS_LABELS,
                    business.statuses.isArchived ? "ARCHIVED" : business.statuses.operational,
                  )}
                </td>
                <td>{labelOf(STATUS_LABELS, business.statuses.verification)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </>
  );
}

function countLine(count: number): string {
  if (count === 0) return BUSINESSES_COPY.none;
  return count === 1 ? "1 business found." : `${count} businesses found.`;
}
