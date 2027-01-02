"use client";

import { useEffect, useRef, useState } from "react";
import {
  deleteEvidence,
  openEvidence,
  SHOWS_AADHAAR,
  type CaseEvidence,
  type OpenedEvidence,
  type Refusal,
} from "@/lib/verification-api";
import type { AppealMark } from "./appeal-files";
import { EVIDENCE_TYPE_LABELS, GEOTAG_LABELS, REFUSAL_TEXT, labelOf, plainOf } from "./labels";

// UX-AD-04 (design §5; security review ST-052 S-1, S-3): each opening is audited by the API. A file
// comes through the API with the session, shown from a blob URL that is revoked when it closes. The
// watermark names the staff member and the time: a deterrent, not a control (design §9 Q2).

const UPLOADED = new Intl.DateTimeFormat("en-IN", {
  timeZone: "Asia/Kolkata",
  dateStyle: "medium",
});
const WATERMARK_TIME = new Intl.DateTimeFormat("en-IN", {
  timeZone: "Asia/Kolkata",
  dateStyle: "short",
  timeStyle: "medium",
});

const typeOf = (item: CaseEvidence) => labelOf(EVIDENCE_TYPE_LABELS, item.evidenceType);

type Shown = { evidenceId: string; opened: OpenedEvidence; at: Date };

type Props = {
  caseId: string;
  evidence: CaseEvidence[];
  staffId: string;
  /** ST-093: the files an appeal sent, by id. */
  appealMarks: ReadonlyMap<string, AppealMark>;
  /** Called once a file was deleted (API-90.2b): the case is then another one. */
  onDeleted: () => void;
};

export function EvidencePanel({ caseId, evidence, staffId, appealMarks, onDeleted }: Props) {
  const [shown, setShown] = useState<Shown | null>(null);
  const [opening, setOpening] = useState<string | null>(null);
  const [refusal, setRefusal] = useState<Refusal | null>(null);
  // Focus goes back to the button that opened the viewer when it closes (WCAG 2.4.3).
  const opener = useRef<HTMLElement | null>(null);
  const heading = useRef<HTMLHeadingElement>(null);
  // An opening that ends after the panel is gone revokes its own URL, as no cleanup will (CS-40).
  const isMounted = useRef(true);
  useEffect(() => {
    isMounted.current = true;
    return () => {
      isMounted.current = false;
    };
  }, []);

  // A blob URL holds the file in memory until revoked: on close, on the next opening, and on
  // leaving.
  useEffect(() => {
    if (shown?.opened.kind !== "file") return;
    const url = shown.opened.url;
    return () => URL.revokeObjectURL(url);
  }, [shown]);

  async function open(item: CaseEvidence, reveal: "file" | "reference") {
    opener.current = document.activeElement as HTMLElement | null;
    setOpening(item.id);
    setRefusal(null);
    const outcome = await openEvidence(caseId, item.id, reveal);
    if (!isMounted.current) {
      if (outcome.status === "done" && outcome.value.kind === "file") {
        URL.revokeObjectURL(outcome.value.url);
      }
      return;
    }
    setOpening(null);
    if (outcome.status === "done")
      setShown({ evidenceId: item.id, opened: outcome.value, at: new Date() });
    else setRefusal(outcome.refusal);
  }

  async function remove(evidenceId: string) {
    setRefusal(null);
    const outcome = await deleteEvidence(caseId, evidenceId);
    if (!isMounted.current) return;
    if (outcome.status === "refused") {
      setRefusal(outcome.refusal);
      return;
    }
    setShown(null);
    // The button that opened the file goes with it, so focus goes to the list (WCAG 2.4.3).
    heading.current?.focus();
    onDeleted();
  }

  return (
    <section aria-labelledby="evidence-heading">
      <h2 id="evidence-heading" ref={heading} tabIndex={-1}>
        Evidence
      </h2>
      {evidence.length === 0 ? (
        <p>No evidence was attached.</p>
      ) : (
        <ul>
          {evidence.map((item) => (
            <li key={item.id}>
              {labelOf(EVIDENCE_TYPE_LABELS, item.evidenceType)}, uploaded{" "}
              {UPLOADED.format(new Date(item.uploadedAt))} ({plainOf(item.status)})
              <AppealLine mark={appealMarks.get(item.id)} />
              {item.geotagBand !== null && (
                <span>
                  {" "}
                  Location recorded in the photo (can be edited):{" "}
                  {labelOf(GEOTAG_LABELS, item.geotagBand)}.
                </span>
              )}
              {item.isPurged ? (
                <span>
                  {item.purgeReason === SHOWS_AADHAAR
                    ? " Deleted by staff: it showed an Aadhaar number."
                    : " Deleted under the retention rules."}
                </span>
              ) : (
                <>
                  {item.hasFile && (
                    <button
                      type="button"
                      disabled={opening !== null}
                      onClick={() => open(item, "file")}
                      aria-label={`Open file: ${typeOf(item)}`}
                    >
                      Open file
                    </button>
                  )}
                  {item.hasReference && (
                    <button
                      type="button"
                      disabled={opening !== null}
                      onClick={() => open(item, "reference")}
                      aria-label={`Show number: ${typeOf(item)}`}
                    >
                      Show number
                    </button>
                  )}
                </>
              )}
            </li>
          ))}
        </ul>
      )}
      <p className="muted">Every opening is recorded in the audit log with your name.</p>
      {refusal !== null && <p role="alert">{REFUSAL_TEXT[refusal]}</p>}
      {shown !== null && (
        <Viewer
          // A new viewer for each opening, so a half-made deletion never passes to another file.
          key={shown.at.getTime()}
          shown={shown}
          onDelete={() => remove(shown.evidenceId)}
          label={labelOf(
            EVIDENCE_TYPE_LABELS,
            evidence.find((item) => item.id === shown.evidenceId)?.evidenceType ?? "",
          )}
          watermark={`${staffId} · ${WATERMARK_TIME.format(shown.at)}`}
          onClose={() => {
            setShown(null);
            opener.current?.focus();
          }}
        />
      )}
    </section>
  );
}

/** "New with the appeal" on the open appeal's files; an earlier appeal's say which sent them. */
function AppealLine({ mark }: { mark: AppealMark | undefined }) {
  if (mark === undefined) return null;
  if (mark.isOpen) return <strong> New with the appeal.</strong>;
  return <span> Sent with the appeal of {UPLOADED.format(new Date(mark.at))}.</span>;
}

type ViewerProps = {
  shown: Shown;
  label: string;
  watermark: string;
  onClose: () => void;
  onDelete: () => Promise<void>;
};

function Viewer({ shown, label, watermark, onClose, onDelete }: ViewerProps) {
  const { opened } = shown;
  const close = useRef<HTMLButtonElement>(null);
  useEffect(() => close.current?.focus(), [shown]);
  return (
    <div className="evidence-viewer" role="region" aria-label={`${label}, opened`}>
      <button ref={close} type="button" onClick={onClose}>
        Close
      </button>
      <div className="evidence-frame" onContextMenu={(event) => event.preventDefault()}>
        {opened.kind === "reference" ? (
          <p className="evidence-reference">{opened.reference}</p>
        ) : opened.kind === "not-shown" ? (
          <p>This type of file ({opened.mimeType || "unknown"}) can&apos;t be shown here.</p>
        ) : opened.mimeType === "application/pdf" ? (
          <iframe src={`${opened.url}#toolbar=0`} title={label} />
        ) : (
          // eslint-disable-next-line @next/next/no-img-element -- a blob URL, not optimisable
          <img src={opened.url} alt={label} draggable={false} />
        )}
        <div className="evidence-watermark" aria-hidden="true">
          {watermark}
        </div>
      </div>
      {opened.kind !== "reference" && <DeleteFile onDelete={onDelete} />}
    </div>
  );
}

/** DEC-128: offered beside the open file only, and asked twice, as nothing brings the file back. */
function DeleteFile({ onDelete }: { onDelete: () => Promise<void> }) {
  const [isAsking, setIsAsking] = useState(false);
  const [isDeleting, setIsDeleting] = useState(false);
  const start = useRef<HTMLButtonElement>(null);
  const keep = useRef<HTMLButtonElement>(null);
  const wasAsked = useRef(false);
  // The focus goes to the question, and back to the first button when the file is kept (WCAG 2.4.3).
  useEffect(() => {
    if (isAsking) keep.current?.focus();
    else if (wasAsked.current) start.current?.focus();
    wasAsked.current = isAsking;
  }, [isAsking]);

  if (!isAsking) {
    return (
      <button ref={start} type="button" onClick={() => setIsAsking(true)}>
        This file shows an Aadhaar number
      </button>
    );
  }
  return (
    <div role="group" aria-labelledby="delete-file-question">
      <p id="delete-file-question">
        Delete this file for good? Nobody can bring it back. The claimant reads that it showed an
        Aadhaar number, and your name is recorded.
      </p>
      <div className="delete-file-answers">
        <button ref={keep} type="button" disabled={isDeleting} onClick={() => setIsAsking(false)}>
          Keep the file
        </button>
        <button
          type="button"
          disabled={isDeleting}
          aria-busy={isDeleting}
          onClick={async () => {
            setIsDeleting(true);
            await onDelete();
            // For a refusal: a deletion that went through has closed the viewer, and this with it.
            setIsDeleting(false);
          }}
        >
          {isDeleting ? "Deleting…" : "Delete the file"}
        </button>
      </div>
    </div>
  );
}
