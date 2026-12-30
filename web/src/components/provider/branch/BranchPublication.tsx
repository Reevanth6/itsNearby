"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useId, useRef, useState } from "react";
import type { CallGuard } from "@/lib/auth";
import {
  ARCHIVE_REASONS,
  archiveBranch,
  publishBranch,
  PUBLISH_PERMISSION,
  UNPUBLISH_REASONS,
  unpublishBranch,
} from "@/lib/branch-settings-api";
import {
  HIDDEN,
  PUBLISHABLE_STATUSES,
  PUBLISHED,
  readBranch,
  type BranchOutcome,
  type BranchRefusal,
  type ProviderBranch,
} from "@/lib/branches-api";
import { addressSpeakerOf, tpAs } from "@/lib/business-kind";
import { isProviderCopyKey, tp, type ProviderCopyKey } from "@/lib/copy-provider";
import type { BranchSummary } from "@/lib/provider-api";
import { randomId } from "@/lib/random-id";
import { branchName } from "../attention";
import { useBusinessWords } from "../business-words";
import { ConfirmSheet } from "../ConfirmSheet";
import { branchesPath } from "../paths";
import { useProviderLocale } from "../ProviderLocale";
import { businessPath, profilePath } from "../ProviderShell";
import { useBusiness } from "../useProviderBusiness";
import { BranchRefusalLine } from "./BranchRefusalLine";
import type { SectionProps } from "./BranchSections";

// Publishing a branch, and hiding or archiving it (ST-053 slice c2; AC-c8, AC-c9; design §33.3,
// §33.10 item 7). The checklist is API-40.6b's for this branch, read again after each save (m2),
// each line linking to what fixes it; no opening hours is a warning, never a blocker. Only the
// owner's permission shows the buttons (S-57, m4); the API decides either way.

const HOURS_MISSING = "hours_missing";
/** API-40.14's refusal of a hide on a branch that isn't published (`BranchNotPublished`). */
const NOT_PUBLISHED = "invalid_state_transition";

type PublicationProps = SectionProps & { summary: BranchSummary | null };

/** Where each check is fixed: a section of this page, the business, or nowhere the owner can. */
function checkTarget(code: string, businessId: string): string | null {
  switch (code) {
    case "business_not_verified":
      return businessPath(businessId);
    case "business_not_publishable":
      return profilePath(businessId);
    case "public_phone_missing":
      return "#branch-contacts";
    case "public_location_missing":
    case "location_under_review":
      return "#branch-location";
    case "service_area_missing":
      return "#branch-area";
    default:
      return null;
  }
}

function CheckList({ codes }: { codes: readonly string[] }) {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const speaker = useBusinessWords().isStay ? "stay" : "general";
  return (
    <ul>
      {codes.map((code) => {
        const key = `wp.publish.check.${code}`;
        // A check this page doesn't know is still said, never dropped.
        const text = tpAs(locale, speaker, isProviderCopyKey(key) ? key : "wp.publish.check.other");
        const target = checkTarget(code, business.id);
        return <li key={code}>{target === null ? text : <Link href={target}>{text}</Link>}</li>;
      })}
    </ul>
  );
}

export function PublishSection(props: PublicationProps) {
  const { locale } = useProviderLocale();
  const { business, refresh } = useBusiness();
  const { branch, summary } = props;
  const [refused, setRefused] = useState<readonly string[]>([]);
  const [refusal, setRefusal] = useState<BranchRefusal | null>(null);
  const [warnings, setWarnings] = useState<readonly string[]>([]);
  const [isPublished, setIsPublished] = useState(false);
  // One key per version sent: a retry after a lost answer is the same publish (API-40.13).
  const attempt = useRef<{ version: number; key: string } | null>(null);
  const canPublish = business.permissions.includes(PUBLISH_PERMISSION);
  const blockers = summary?.publishBlockers ?? [];
  const isHoursMissing = summary?.hasHours === false || warnings.includes(HOURS_MISSING);
  const publish = async () => {
    setRefused([]);
    setRefusal(null);
    setIsPublished(false);
    const current = props.current();
    if (attempt.current?.version !== current.version)
      attempt.current = { version: current.version, key: randomId() };
    const { key } = attempt.current;
    const outcome = await props.writes.run("publish", (guard) =>
      publishBranch(current, key, guard),
    );
    if (outcome === null) return;
    if (outcome.status === "found") {
      // S-65: a replayed answer holds no private address (S-53). A publish never changes it, and a
      // key is reused only for the version this page read, so the page's own stays true.
      props.onSaved({ ...outcome.value.branch, privateAddress: branch.privateAddress });
      setWarnings(outcome.value.warnings);
      setIsPublished(true);
      refresh();
    } else if (outcome.status === "invalid" && outcome.fields.length > 0) {
      setRefused(outcome.fields.map((field) => field.code));
    } else {
      setRefusal(outcome);
    }
  };
  return (
    <section aria-labelledby="branch-publish">
      <h2 id="branch-publish">{tp(locale, "wp.publish.title")}</h2>
      <p>{tp(locale, "wp.publish.status", { status: statusLabel(branch.status, locale) })}</p>
      {summary !== null &&
        (blockers.length === 0 ? (
          <p>{tp(locale, "wp.publish.ready")}</p>
        ) : (
          <>
            <p>{tp(locale, "wp.publish.checks")}</p>
            <CheckList codes={blockers} />
          </>
        ))}
      {isHoursMissing && (
        <p role="note">{tpAs(locale, addressSpeakerOf(branch), "wp.publish.hoursMissing")}</p>
      )}
      {!canPublish && <p>{tp(locale, "wp.publish.ownerOnly")}</p>}
      {canPublish && PUBLISHABLE_STATUSES.has(branch.status) && (
        <button
          type="button"
          disabled={props.writes.sending !== null}
          aria-busy={props.writes.sending === "publish"}
          onClick={() => void publish()}
        >
          {tp(locale, "wp.publish.publish")}
        </button>
      )}
      {refused.length > 0 && (
        <div role="alert">
          <p>{tp(locale, "wp.publish.refused")}</p>
          <CheckList codes={refused} />
        </div>
      )}
      <BranchRefusalLine refusal={refusal} onReload={props.onReload} />
      {/* Not once it is hidden again, which the part below says (BUG-058). */}
      <p role="status">
        {isPublished && branch.status === PUBLISHED ? tp(locale, "wp.publish.published") : ""}
      </p>
    </section>
  );
}

function statusLabel(status: string, locale: Parameters<typeof tp>[0]): string {
  const key = `wp.branches.status.${status}`;
  return isProviderCopyKey(key) ? tp(locale, key) : status;
}

type Sheet = "hide" | "archive" | null;

/**
 * The branch a 412's reload found, shown only once the write's answer is taken: a reload that
 * lands after the page went is dropped with it (architect review of main's c2 code).
 */
type Reloaded = { branch: ProviderBranch | null };

/**
 * Hide or archive (AC-c9): each asks in a sheet with DEC-051's reasons, and closes only when the
 * write is done, its refusal said inside it. Neither write is idempotent (m5): a 412, or a hide
 * refused as not published, reads the branch again, and one that is already hidden (or archived,
 * 404) counts as done.
 */
export function ManageSection(props: SectionProps) {
  const { locale } = useProviderLocale();
  const { business, refresh } = useBusiness();
  const router = useRouter();
  const { branch } = props;
  const [sheet, setSheet] = useState<Sheet>(null);
  const [reason, setReason] = useState<string | null>(null);
  const [refusal, setRefusal] = useState<BranchRefusal | null>(null);
  const [isHidden, setIsHidden] = useState(false);
  if (!business.permissions.includes(PUBLISH_PERMISSION)) return null;
  const open = (next: Sheet) => {
    setReason(null);
    setRefusal(null);
    setIsHidden(false);
    setSheet(next);
  };
  const reread = (guard: CallGuard) => readBranch(branch.id, guard);
  const hide = async (code: string) => {
    const reloaded: Reloaded = { branch: null };
    const outcome = await props.writes.run("hide", (guard) =>
      unpublishBranch(props.current(), code, guard).then((sent) =>
        isMaybeDone(sent) ? afterRefusal(sent, reloaded, guard) : sent,
      ),
    );
    if (outcome === null) return;
    if (reloaded.branch !== null) props.onSaved(reloaded.branch);
    if (outcome.status !== "found") return setRefusal(outcome);
    props.onSaved(outcome.value.branch);
    setSheet(null);
    setIsHidden(true);
    refresh();
  };
  // Only a 412 or "not published" may mean someone else hid it first; any other refusal (a
  // permission, a suspended business) is said as it came.
  const isMaybeDone = (sent: BranchOutcome<unknown>): sent is BranchRefusal =>
    sent.status === "conflict" || (sent.status === "refused" && sent.code === NOT_PUBLISHED);
  // A hide that a reload shows done is done; any other state is the conflict it was.
  const afterRefusal = async (
    sent: BranchRefusal,
    reloaded: Reloaded,
    guard: CallGuard,
  ): Promise<BranchOutcome<{ branch: ProviderBranch }>> => {
    const latest = await reread(guard);
    if (latest.status !== "found") return sent;
    if (latest.value.status === HIDDEN) return { status: "found", value: { branch: latest.value } };
    reloaded.branch = latest.value;
    return { status: "conflict" };
  };
  const archive = async (code: string) => {
    const reloaded: Reloaded = { branch: null };
    const outcome = await props.writes.run("archive", async (guard) => {
      const sent = await archiveBranch(props.current(), code, guard);
      if (sent.status !== "conflict") return sent;
      const latest = await reread(guard);
      if (latest.status !== "found") return latest;
      // Someone else's change in between: the page shows it, and the sheet says so.
      reloaded.branch = latest.value;
      return sent;
    });
    if (outcome === null) return;
    if (reloaded.branch !== null) props.onSaved(reloaded.branch);
    // 204, or 404: the branch is gone either way, so its page is too.
    if (outcome.status === "found" || outcome.status === "not-found") {
      refresh();
      router.push(branchesPath(business.id));
      return;
    }
    setRefusal(outcome);
  };
  const name = branchName(branch, locale);
  const sending = props.writes.sending;
  return (
    <section aria-labelledby="branch-manage">
      <h2 id="branch-manage">{tp(locale, "wp.publish.manageTitle")}</h2>
      {branch.status === PUBLISHED && (
        <button type="button" disabled={sending !== null} onClick={() => open("hide")}>
          {tp(locale, "wp.publish.hide")}
        </button>
      )}
      <button type="button" disabled={sending !== null} onClick={() => open("archive")}>
        {tp(locale, "wp.publish.archive")}
      </button>
      <p role="status">
        {isHidden && branch.status === HIDDEN ? tp(locale, "wp.publish.hidden") : ""}
      </p>
      <ConfirmSheet
        isOpen={sheet !== null}
        title={tp(locale, sheet === "hide" ? "wp.publish.hideTitle" : "wp.publish.archiveTitle", {
          branch: name,
        })}
        description={tp(
          locale,
          sheet === "hide" ? "wp.publish.hideBody" : "wp.publish.archiveBody",
        )}
        keepLabel={tp(locale, "wp.publish.keep")}
        confirmLabel={tp(
          locale,
          sheet === "hide" ? "wp.publish.hideConfirm" : "wp.publish.archiveConfirm",
        )}
        canConfirm={reason !== null}
        isSending={sending !== null}
        onKeep={() => setSheet(null)}
        onConfirm={() =>
          void (sheet === "hide" ? hide(reason as string) : archive(reason as string))
        }
      >
        <ReasonGroup
          codes={sheet === "hide" ? UNPUBLISH_REASONS : ARCHIVE_REASONS}
          prefix={sheet === "hide" ? "wp.publish.reason." : "wp.publish.archiveReason."}
          reason={reason}
          onChange={setReason}
        />
        <BranchRefusalLine refusal={refusal} onReload={props.onReload} />
      </ConfirmSheet>
    </section>
  );
}

/** §20 U5: the reasons as a radio group with a visible legend; one is required, no free text. */
function ReasonGroup(props: {
  codes: readonly string[];
  prefix: string;
  reason: string | null;
  onChange: (reason: string) => void;
}) {
  const { locale } = useProviderLocale();
  const name = useId();
  return (
    <fieldset>
      <legend>{tp(locale, "wp.publish.reasonLegend")}</legend>
      {props.codes.map((code) => (
        <label key={code}>
          <input
            type="radio"
            name={name}
            value={code}
            checked={props.reason === code}
            onChange={() => props.onChange(code)}
          />
          {tp(locale, `${props.prefix}${code}` as ProviderCopyKey)}
        </label>
      ))}
    </fieldset>
  );
}
