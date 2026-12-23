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
  staffUserPath,
} from "@/components/admin/enforcement/labels";
import { Refusal, StaffFrame } from "@/components/admin/enforcement/StaffFrame";
import { restoreSession, useSession } from "@/lib/auth";
import { findUser, type EnforcementOutcome, type StaffUser } from "@/lib/enforcement-api";

// ST-081 slice 3 (design §3, §7; API-90.15): an admin finds a person by their whole number. It is
// never kept: not in the address, and gone from the field once it is found.

const MOBILE = /^(?:\+?91|0)?([6-9]\d{9})$/;

export default function FindPersonPage() {
  const session = useSession();
  useEffect(() => {
    void restoreSession();
  }, []);
  return (
    <StaffFrame
      session={session}
      title={USERS_COPY.title}
      guest={USERS_COPY.guest}
      pagePath={USERS_PATH}
    >
      <h1>{USERS_COPY.title}</h1>
      {/* Another person signed in from another tab starts with an empty page (UX-AD-05). */}
      <Search key={session.user?.id} />
      <p>
        <Link href={BUSINESSES_PATH}>{BUSINESSES_COPY.title}</Link>
      </p>
    </StaffFrame>
  );
}

function Search() {
  const ids = useId();
  const [phone, setPhone] = useState("");
  const [isInvalid, setIsInvalid] = useState(false);
  const [isSearching, setIsSearching] = useState(false);
  const [found, setFound] = useState<EnforcementOutcome<StaffUser | null> | null>(null);
  const field = useRef<HTMLInputElement>(null);
  // Only the latest search's answer shows (CS-40).
  const latest = useRef(0);

  async function search() {
    const digits = MOBILE.exec(phone.normalize("NFKC").replace(/[\s()-]/g, ""))?.[1];
    setIsInvalid(digits === undefined);
    if (digits === undefined) {
      field.current?.focus();
      return;
    }
    const mine = ++latest.current;
    setIsSearching(true);
    setFound(null);
    const outcome = await findUser(`+91${digits}`);
    if (mine !== latest.current) return;
    setIsSearching(false);
    setFound(outcome);
    if (outcome.status === "done" && outcome.value !== null) setPhone("");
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
          {USERS_COPY.label}
          <input
            ref={field}
            type="tel"
            value={phone}
            maxLength={20}
            autoComplete="off"
            aria-invalid={isInvalid}
            aria-describedby={`${ids}-hint${isInvalid ? ` ${ids}-problem` : ""}`}
            onChange={(event) => {
              setPhone(event.target.value);
              setIsInvalid(false);
            }}
          />
        </label>
        <p id={`${ids}-hint`} className="muted">
          {USERS_COPY.hint}
        </p>
        {isInvalid && (
          <p id={`${ids}-problem`} role="alert">
            {USERS_COPY.invalid}
          </p>
        )}
        <button type="submit" disabled={isSearching}>
          {isSearching ? USERS_COPY.searching : USERS_COPY.search}
        </button>
      </form>
      {found?.status === "refused" && (
        <Refusal refusal={found.refusal} pagePath={USERS_PATH} onRetry={() => void search()} />
      )}
      <p role="status">
        {found?.status === "done" && found.value === null && USERS_COPY.none}
        {found?.status === "done" && found.value !== null && (
          <>
            {USERS_COPY.found}:{" "}
            <Link href={staffUserPath(found.value.id)}>{found.value.maskedPhone}</Link>,{" "}
            {labelOf(STATUS_LABELS, found.value.status)}
          </>
        )}
      </p>
    </>
  );
}
