"use client";

import Link from "next/link";
import { useEffect, useId, useRef, useState } from "react";
import type { Claim } from "@/lib/claims-api";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { acceptedTypes } from "@/lib/evidence-upload";
import type { Locale } from "@/lib/i18n";
import { randomId } from "@/lib/random-id";
import { describedBy } from "../described-by";
import { useProviderLocale } from "../ProviderLocale";
import { useFocusOnRefusal } from "../use-focus-on-refusal";
import { useIsOnline } from "../useIsOnline";
import { attachableTypes, evidenceTypeText } from "./claim-text";
import {
  resumeEvidence,
  uploadEvidence,
  type UploadEnd,
  type UploadRequest,
  type UploadStage,
} from "./upload-chain";

// "Add a file" (ST-053 slice f; design §27.3, §28.2 S-32, S-34 to S-37, §28.3 U33, U40): the
// type first, then the file, a GSTIN for a GST certificate, and the box beside the privacy
// notice. One file at a time; its row says each stage in one polite region. Leaving the page,
// signing out or another person stops it (the view unmounts and the task aborts).

/** API-40.19's GSTIN (`Gstin.cs`), checked here first so the person can fix it before uploading. */
const GSTIN = /^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z]$/;
const GST_CERTIFICATE = "GST_CERTIFICATE";
const STOREFRONT_PHOTO = "STOREFRONT_PHOTO";

type Phase =
  | { kind: "idle" }
  | { kind: "running"; stage: UploadStage; percent: number }
  | { kind: "ended"; end: UploadEnd };

type Props = {
  claim: Claim;
  onChanged: () => void;
  /** True when an upload starts, false when it ends, however it ends (W-UX8). */
  onBusy: (isBusy: boolean) => void;
};

const STAGE_KEYS: Readonly<Record<UploadStage, ProviderCopyKey>> = {
  preparing: "wp.upload.preparing",
  uploading: "wp.upload.uploadingStage",
  checking: "wp.upload.checking",
};

export function EvidenceUpload({ claim, onChanged, onBusy }: Props) {
  const { locale, session } = useProviderLocale();
  const isOnline = useIsOnline();
  const id = useId();
  const task = useRef<AbortController | null>(null);
  // The request a Retry or Refresh sends again; dropped once it is added or cancelled (S-34).
  const lastRequest = useRef<UploadRequest | null>(null);
  const [evidenceType, setEvidenceType] = useState<string | null>(null);
  const [file, setFile] = useState<File | null>(null);
  const [gstin, setGstin] = useState("");
  const [isAttested, setIsAttested] = useState(false);
  const [isChecked, setIsChecked] = useState(false);
  // A new key gives a new, empty file input: a file input's value can only be cleared, not set.
  const [fileInputKey, setFileInputKey] = useState(0);
  const [phase, setPhase] = useState<Phase>({ kind: "idle" });
  useEffect(() => () => task.current?.abort(), []);

  const userId = session.user?.id ?? "";
  const problems = formProblems({ evidenceType, file, gstin, isAttested });
  const isRunning = phase.kind === "running";

  const run = async (
    start: (context: Parameters<typeof uploadEvidence>[1]) => Promise<UploadEnd>,
  ) => {
    // One file at a time: a second start while one runs (a submit the disabled button didn't stop).
    if (task.current !== null) return;
    const controller = new AbortController();
    task.current = controller;
    onBusy(true);
    setPhase({ kind: "running", stage: "preparing", percent: 0 });
    const end = await start({
      signal: controller.signal,
      userId,
      onStage: (stage, percent) => {
        if (!controller.signal.aborted) setPhase({ kind: "running", stage, percent });
      },
    }).catch((): UploadEnd => {
      // A fault (the file can't be read, hashing fails) ends the upload instead of leaving it
      // on "Preparing…" (security review of slice f, note 1; CS-17).
      console.warn("Upload stopped by an unexpected error");
      return { kind: "problem", problem: "failed" };
    });
    task.current = null;
    onBusy(false);
    setPhase({ kind: "ended", end });
    if (end.kind === "added" || end.kind === "aborted") lastRequest.current = null;
    if (end.kind === "added") clearForm();
    if (end.kind === "added" || end.kind === "claim-changed" || mayBeAttached(end)) onChanged();
  };

  const clearForm = () => {
    // S-37: the GSTIN goes once it is attached; the file input forgets its file.
    setFile(null);
    setGstin("");
    // The box is ticked for each file, as the person may share one file and not the next.
    setIsAttested(false);
    setIsChecked(false);
    setFileInputKey((key) => key + 1);
  };

  const focus = useFocusOnRefusal();
  const send = () => {
    setIsChecked(true);
    if (problems.length > 0 || evidenceType === null || file === null) {
      focus.refused();
      return;
    }
    const reference = evidenceType === GST_CERTIFICATE && gstin !== "" ? gstin : null;
    const request = {
      ticketKey: randomId(),
      claimId: claim.id,
      businessId: claim.target.businessId,
      evidenceType,
      file,
      reference,
    };
    lastRequest.current = request;
    void run((context) => uploadEvidence(request, context));
  };

  const retry = () => {
    const request = lastRequest.current as UploadRequest;
    void run((context) => uploadEvidence(request, context));
  };

  const refresh = (mediaId: string) => {
    const request = lastRequest.current as UploadRequest;
    void run((context) => resumeEvidence(request, mediaId, context));
  };

  const shown = (problem: FormProblem) =>
    isChecked && problems.includes(problem) ? problem : null;
  return (
    <section aria-labelledby={`${id}-title`}>
      <h3 id={`${id}-title`}>{tp(locale, "wp.upload.title")}</h3>
      <p>{tp(locale, "wp.upload.leaveWarning")}</p>
      <form
        ref={focus.form}
        noValidate
        onSubmit={(event) => {
          event.preventDefault();
          send();
        }}
      >
        <fieldset aria-describedby={shown("type") === null ? undefined : `${id}-type-error`}>
          <legend>{tp(locale, "wp.upload.typeLegend")}</legend>
          {attachableTypes(claim).map((type) => (
            <label key={type}>
              <input
                type="radio"
                name={`${id}-type`}
                value={type}
                checked={evidenceType === type}
                aria-invalid={shown("type") !== null}
                onChange={() => setEvidenceType(type)}
              />
              {evidenceTypeText(type, locale)}
            </label>
          ))}
          {shown("type") !== null && (
            <span id={`${id}-type-error`}>{tp(locale, "wp.upload.typeRequired")}</span>
          )}
        </fieldset>
        <p>
          <label htmlFor={`${id}-file`}>{tp(locale, "wp.upload.file")}</label>
          <span id={`${id}-file-hint`}>
            {tp(
              locale,
              evidenceType === STOREFRONT_PHOTO
                ? "wp.upload.fileHint.photo"
                : "wp.upload.fileHint.document",
            )}
          </span>
          <input
            key={fileInputKey}
            id={`${id}-file`}
            type="file"
            accept={acceptedTypes(evidenceType ?? "").join(",")}
            aria-describedby={describedBy(
              `${id}-file-hint`,
              `${id}-file-error`,
              shown("file") !== null,
            )}
            aria-invalid={shown("file") !== null}
            onChange={(event) => setFile(event.target.files?.[0] ?? null)}
          />
          {shown("file") !== null && (
            <span id={`${id}-file-error`}>{tp(locale, "wp.upload.fileRequired")}</span>
          )}
        </p>
        {evidenceType === GST_CERTIFICATE && (
          <p>
            <label htmlFor={`${id}-gstin`}>{tp(locale, "wp.upload.gstin")}</label>
            <span id={`${id}-gstin-hint`}>{tp(locale, "wp.upload.gstinHint")}</span>
            <input
              id={`${id}-gstin`}
              value={gstin}
              maxLength={15}
              autoComplete="off"
              spellCheck={false}
              aria-describedby={describedBy(
                `${id}-gstin-hint`,
                `${id}-gstin-error`,
                shown("gstin") !== null,
              )}
              aria-invalid={shown("gstin") !== null}
              onChange={(event) => setGstin(event.target.value.toUpperCase().replace(/\s/g, ""))}
            />
            {shown("gstin") !== null && (
              <span id={`${id}-gstin-error`}>{tp(locale, "wp.upload.gstinInvalid")}</span>
            )}
          </p>
        )}
        <p id={`${id}-privacy`}>
          {tp(locale, "wp.upload.privacy")}{" "}
          <Link href={`/${locale}/legal/privacy`}>{tp(locale, "wp.upload.privacyLink")}</Link>
        </p>
        <p>
          <label>
            <input
              type="checkbox"
              checked={isAttested}
              aria-describedby={describedBy(
                `${id}-privacy`,
                `${id}-attest-error`,
                shown("attest") !== null,
              )}
              aria-invalid={shown("attest") !== null}
              onChange={(event) => setIsAttested(event.target.checked)}
            />
            {tp(locale, "wp.upload.attest")}
          </label>
          {shown("attest") !== null && (
            <span id={`${id}-attest-error`}>{tp(locale, "wp.upload.attestRequired")}</span>
          )}
        </p>
        <button type="submit" disabled={isRunning || !isOnline}>
          {tp(locale, "wp.upload.send")}
        </button>
      </form>
      <UploadRow
        phase={phase}
        onCancel={() => task.current?.abort()}
        onRetry={retry}
        onRefresh={refresh}
      />
    </section>
  );
}

/** S-7: the claim is read again when the file may be on it, though the upload didn't say so. */
function mayBeAttached(end: UploadEnd): boolean {
  return (end.kind === "aborted" || end.kind === "problem") && end.mayBeAttached === true;
}

type FormProblem = "type" | "file" | "gstin" | "attest";

function formProblems(form: {
  evidenceType: string | null;
  file: File | null;
  gstin: string;
  isAttested: boolean;
}): FormProblem[] {
  const problems: FormProblem[] = [];
  if (form.evidenceType === null) problems.push("type");
  if (form.file === null) problems.push("file");
  if (form.evidenceType === GST_CERTIFICATE && form.gstin !== "" && !GSTIN.test(form.gstin))
    problems.push("gstin");
  if (!form.isAttested) problems.push("attest");
  return problems;
}

const PROBLEM_KEYS: Readonly<Record<string, ProviderCopyKey>> = {
  tooBig: "wp.upload.tooBig",
  wrongType: "wp.upload.wrongType",
  wrongTypePhoto: "wp.upload.wrongTypePhoto",
  dailyLimit: "wp.upload.dailyLimit",
  blocked: "wp.upload.blocked",
  connectionLost: "wp.upload.connectionLost",
  failed: "wp.upload.failed",
};

/** Problems a second try of the same file can mend; the others need another file or tomorrow. */
const RETRYABLE = new Set(["connectionLost", "failed"]);

type RowProps = {
  phase: Phase;
  onCancel: () => void;
  onRetry: () => void;
  onRefresh: (mediaId: string) => void;
};

/** U33: one polite region says each stage; the percentage is shown, not read out at every step. */
function UploadRow({ phase, onCancel, onRetry, onRefresh }: RowProps) {
  const { locale } = useProviderLocale();
  const end = phase.kind === "ended" ? phase.end : null;
  return (
    <div>
      <p role="status">{statusLine(phase, locale)}</p>
      {phase.kind === "running" && (
        <>
          {phase.stage === "uploading" && (
            <p aria-hidden="true">
              {tp(locale, "wp.upload.uploading", { percent: phase.percent })}
            </p>
          )}
          <button type="button" onClick={onCancel}>
            {tp(locale, "wp.upload.cancel")}
          </button>
        </>
      )}
      {phase.kind === "ended" &&
        phase.end.kind === "problem" &&
        RETRYABLE.has(phase.end.problem) && (
          <button type="button" onClick={onRetry}>
            {tp(locale, "wp.upload.retry")}
          </button>
        )}
      {end?.kind === "still-checking" && (
        <button type="button" onClick={() => onRefresh(end.mediaId)}>
          {tp(locale, "wp.upload.refresh")}
        </button>
      )}
    </div>
  );
}

function statusLine(phase: Phase, locale: Locale): string {
  if (phase.kind === "idle") return "";
  if (phase.kind === "running") {
    return tp(locale, STAGE_KEYS[phase.stage]);
  }
  switch (phase.end.kind) {
    case "added":
      return tp(locale, "wp.upload.added");
    case "aborted":
      return tp(locale, "wp.upload.cancelled");
    case "still-checking":
      return tp(locale, "wp.upload.stillChecking");
    case "claim-changed":
      return tp(locale, "wp.claim.changed");
    case "signed-out":
      return tp(locale, "wp.common.signedOut");
    default:
      return tp(locale, PROBLEM_KEYS[phase.end.problem]);
  }
}
