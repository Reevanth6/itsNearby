"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { useState, type FormEvent } from "react";
import { when } from "@/components/admin/branches/format";
import { labelOf, RETRY_LABELS, staffBusinessPath } from "@/components/admin/enforcement/labels";
import {
  DoneLine,
  StaffFrame,
  StaleNotice,
  useSaid,
} from "@/components/admin/enforcement/StaffFrame";
import { useStaffRead } from "@/components/admin/enforcement/useStaffRead";
import { DueMark } from "@/components/admin/reports/DueMark";
import {
  ANSWER_LABELS,
  EVENT_LABELS,
  MAX_NOTE,
  OUTCOME_LABELS,
  REASON_LABELS,
  REPORT_REFUSALS,
  reportPath,
  REPORTS_PATH,
  STAFF_OUTCOMES,
  whyText,
} from "@/components/admin/reports/labels";
import { OfferNow } from "@/components/admin/reports/OfferNow";
import { StaffRefusalNotice } from "@/components/admin/StaffRefusalNotice";
import { FieldError } from "@/components/FieldError";
import { FormField } from "@/components/FormField";
import { useFieldProblems } from "@/components/use-field-problems";
import { profilePath } from "@/lib/branch-path";
import type { EnforcementRefusal } from "@/lib/enforcement-api";
import type { FieldProblems } from "@/lib/field-problems";
import { displayPhone } from "@/lib/phone";
import {
  askShop,
  decideReport,
  readReport,
  type ReportCase,
  type ReportOutcome,
} from "@/lib/report-admin-api";

// AD-07, the part R0 needs (ST-071 design §6, DEC-093): one report case. Staff don't change a
// shop's facts here: they ask the shop, suspend it on its own page, or close the case.

export default function ReportCasePage() {
  const { caseId } = useParams<{ caseId: string }>();
  const { session, loaded, isStale, reload } = useStaffRead(caseId, readReport);
  const { said, say } = useSaid(caseId);
  const pagePath = reportPath(caseId);
  const onDone = (line: string) => {
    say(line);
    reload();
  };
  return (
    <StaffFrame session={session} title="Report" guest="to see this report." pagePath={pagePath}>
      <p>
        <Link href={REPORTS_PATH}>All reports</Link>
      </p>
      <h1>{loaded?.status === "done" ? titleOf(loaded.value) : "Report"}</h1>
      <DoneLine said={said} />
      <StaleNotice isStale={isStale} onRetry={reload} />
      {loaded === null && <p aria-busy="true">Loading the report…</p>}
      {loaded?.status === "refused" && (
        <Refusal refusal={loaded.refusal} pagePath={pagePath} onRetry={reload} />
      )}
      {loaded?.status === "done" && (
        <Case
          // A new version is a new form: a choice made about the old one isn't sent for it.
          key={loaded.value.summary.version}
          report={loaded.value}
          pagePath={pagePath}
          onDone={onDone}
          onReload={reload}
        />
      )}
    </StaffFrame>
  );
}

const titleOf = ({ summary }: ReportCase) =>
  `${labelOf(REASON_LABELS, summary.reason)}: ${summary.offer?.title ?? summary.businessName}`;

type CaseProps = {
  report: ReportCase;
  pagePath: string;
  onDone: (line: string) => void;
  onReload: () => void;
};

function Case({ report, pagePath, onDone, onReload }: CaseProps) {
  return (
    <>
      <Where report={report} />
      <div className="report-case">
        <div>
          <ShopNow report={report} />
          <Said report={report} />
        </div>
        <div>
          <Standing report={report} />
          {report.summary.outcome === null && (
            <Actions report={report} pagePath={pagePath} onDone={onDone} onReload={onReload} />
          )}
        </div>
      </div>
      <History report={report} />
    </>
  );
}

function Where({ report }: { report: ReportCase }) {
  const { now, businessId, branchId } = report;
  return (
    <p className="muted">
      {now !== null && now.localityName !== null && `${now.localityName} · `}
      <Link href={staffBusinessPath(businessId)}>Open the business</Link> (to suspend it)
      {now !== null && (
        <>
          {" · "}
          <Link href={profilePath("en", branchId)}>See its page</Link>
        </>
      )}
    </p>
  );
}

function ShopNow({ report: { now, offerNow, summary, branchId } }: { report: ReportCase }) {
  return (
    <section>
      <h2>What customers see</h2>
      {now === null ? (
        <p>Nothing: this shop isn&apos;t public now.</p>
      ) : (
        <dl>
          {summary.offer !== null && <OfferNow offer={offerNow} branchId={branchId} />}
          <dt>Branch</dt>
          <dd>
            <bdi>{now.name}</bdi>
          </dd>
          <dt>Phone</dt>
          <dd>{now.phone === null ? "None" : displayPhone(now.phone)}</dd>
          <dt>Address</dt>
          <dd>{now.address ?? "Only its area is shown"}</dd>
        </dl>
      )}
    </section>
  );
}

function Said({ report }: { report: ReportCase }) {
  return (
    <section>
      <h2>What people said ({report.summary.people})</h2>
      <ul>
        {report.texts.map((text, index) => (
          <li key={`${text.at}:${index}`}>
            {when(text.at)}:{" "}
            {text.details === null ? (
              <span className="muted">No words</span>
            ) : (
              <bdi>“{text.details}”</bdi>
            )}
          </li>
        ))}
      </ul>
      <p className="muted">Who they are isn&apos;t shown to anyone, staff included.</p>
    </section>
  );
}

function Standing({ report }: { report: ReportCase }) {
  const { summary, shopAnswer, shopAnsweredAt } = report;
  return (
    <section>
      <h2>Where it stands</h2>
      <p>{standingOf(report)}</p>
      {summary.outcome === null && (
        <p>
          Look at it by <DueMark report={summary} />
        </p>
      )}
      {shopAnswer !== null && shopAnsweredAt !== null && (
        <p>
          The shop&apos;s answer: {labelOf(ANSWER_LABELS, shopAnswer)} {when(shopAnsweredAt)}
        </p>
      )}
    </section>
  );
}

function History({ report }: { report: ReportCase }) {
  return (
    <section>
      <h2>History</h2>
      <ol>
        {report.history.map((event, index) => (
          <li key={`${event.at}:${index}`}>
            {when(event.at)}: {labelOf(EVENT_LABELS, event.kind)}
            {event.code !== null && `. ${codeOf(event.kind, event.code)}`}
            {event.note !== null && (
              <>
                {" "}
                <bdi>“{event.note}”</bdi>
              </>
            )}
          </li>
        ))}
      </ol>
      <p className="muted">
        Case number: <span className="case-number">{report.summary.id}</span>
      </p>
    </section>
  );
}

function standingOf({ summary }: ReportCase): string {
  if (summary.outcome !== null && summary.closedAt !== null)
    return `Closed ${when(summary.closedAt)}: ${labelOf(OUTCOME_LABELS, summary.outcome)}`;
  if (summary.why !== null) return whyText(summary.why, summary.people);
  return `With the shop until ${when(summary.staffFrom)}`;
}

const codeOf = (kind: string, code: string) =>
  labelOf(kind === "SHOP_ANSWERED" ? ANSWER_LABELS : OUTCOME_LABELS, code);

const problemsOf = ({ outcome }: { outcome: string }): FieldProblems =>
  outcome === "" ? { outcome: "Choose what you found." } : {};

function Actions({ report, pagePath, onDone, onReload }: CaseProps) {
  const [outcome, setOutcome] = useState("");
  const [note, setNote] = useState("");
  const { form, problems, check } = useFieldProblems({ outcome }, problemsOf);
  const [isSending, setSending] = useState(false);
  const [refusal, setRefusal] = useState<EnforcementRefusal | null>(null);

  async function send(call: () => Promise<ReportOutcome<ReportCase>>, line: string) {
    setSending(true);
    setRefusal(null);
    const answer = await call();
    setSending(false);
    if (answer.status === "done") onDone(line);
    else setRefusal(answer.refusal);
  }

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!check()) return;
    void send(() => decideReport(report.summary, { outcome, note }), "The report is closed.");
  }

  const wrong = {
    "aria-invalid": problems.outcome !== undefined,
    "aria-describedby": problems.outcome && "decision-problem",
  };
  return (
    <form ref={form} onSubmit={submit} noValidate aria-labelledby="decision-title">
      <h2 id="decision-title">Your decision</h2>
      <fieldset>
        <legend>What did you find?</legend>
        {STAFF_OUTCOMES.map((option) => (
          <label key={option}>
            <input
              type="radio"
              name="outcome"
              value={option}
              checked={outcome === option}
              onChange={() => setOutcome(option)}
              {...wrong}
            />
            {OUTCOME_LABELS[option]}
          </label>
        ))}
        <FieldError id="decision-problem">{problems.outcome}</FieldError>
      </fieldset>
      <FormField
        id="decision-note"
        label="Note for staff (optional)"
        hint="No names or phone numbers. Only staff read it."
      >
        {(control) => (
          <textarea
            {...control}
            value={note}
            maxLength={MAX_NOTE}
            onChange={(event) => setNote(event.target.value)}
          />
        )}
      </FormField>
      <div className="rental-answers">
        <button type="submit" className="primary" disabled={isSending}>
          {isSending ? "Saving…" : "Close the report"}
        </button>
        {report.canAskShop && (
          <button
            type="button"
            disabled={isSending}
            onClick={() =>
              void send(() => askShop(report.summary), "The shop is asked again. It has 3 days.")
            }
          >
            Ask the shop again
          </button>
        )}
      </div>
      {refusal !== null && <Refusal refusal={refusal} pagePath={pagePath} onRetry={onReload} />}
    </form>
  );
}

function Refusal(props: { refusal: EnforcementRefusal; pagePath: string; onRetry: () => void }) {
  return (
    <StaffRefusalNotice
      refusal={props.refusal}
      returnTo={props.pagePath}
      texts={REPORT_REFUSALS}
      retryLabels={RETRY_LABELS}
      onRetry={props.onRetry}
    />
  );
}
