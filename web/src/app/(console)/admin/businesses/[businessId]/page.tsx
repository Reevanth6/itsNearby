"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { when } from "@/components/admin/branches/format";
import { REASON_LABELS as FLAG_LABELS } from "@/components/admin/branches/labels";
import { EnforcementAction } from "@/components/admin/enforcement/EnforcementAction";
import {
  BUSINESSES_PATH,
  BUSINESS_COPY,
  DIMENSION_LABELS,
  FRAME_COPY,
  LOCATION_LABELS,
  REASON_LABELS,
  STATUS_LABELS,
  labelOf,
  staffBusinessPath,
  staffUserPath,
} from "@/components/admin/enforcement/labels";
import {
  DoneLine,
  Reason,
  Refusal,
  StaffFrame,
  StaleNotice,
  useSaid,
} from "@/components/admin/enforcement/StaffFrame";
import {
  useMayActAsPlatformAdmin,
  useStaffRead,
} from "@/components/admin/enforcement/useStaffRead";
import { RENAMES_PATH } from "@/components/admin/renames/labels";
import { itemPathOf } from "@/components/admin/reviews/copy";
import { WebsiteCard } from "@/components/admin/websites/WebsiteCard";
import {
  readStaffBusiness,
  type BusinessStatuses,
  type StaffBranch,
  type StaffBusiness,
} from "@/lib/enforcement-api";

// SCR-AD-13, the part R0 needs (ST-081 slice 3; design §3, §7): one business, who is behind it,
// its website (ST-121), its branches and history, and suspending it or one branch.

const SUSPENDED = "SUSPENDED";

export default function StaffBusinessPage() {
  const { businessId } = useParams<{ businessId: string }>();
  const { session, loaded, isStale, reload } = useStaffRead(businessId, readStaffBusiness);
  const { said, say } = useSaid(businessId);
  const pagePath = staffBusinessPath(businessId);
  return (
    <StaffFrame
      session={session}
      title={BUSINESS_COPY.title}
      guest={BUSINESS_COPY.guest}
      pagePath={pagePath}
    >
      <p>
        <Link href={BUSINESSES_PATH}>{BUSINESS_COPY.back}</Link>
      </p>
      <h1>{loaded?.status === "done" ? loaded.value.name : BUSINESS_COPY.title}</h1>
      <DoneLine said={said} />
      <StaleNotice isStale={isStale} onRetry={reload} />
      {loaded === null && <p aria-busy="true">{BUSINESS_COPY.loading}</p>}
      {loaded?.status === "refused" && (
        <Refusal refusal={loaded.refusal} pagePath={pagePath} onRetry={reload} />
      )}
      {loaded?.status === "done" && (
        <Business
          key={loaded.value.id}
          business={loaded.value}
          pagePath={pagePath}
          reload={reload}
          say={say}
        />
      )}
    </StaffFrame>
  );
}

type PartProps = { business: StaffBusiness; pagePath: string; reload: () => void };

function Business({
  business,
  pagePath,
  reload,
  say,
}: PartProps & { say: (line: string) => void }) {
  const may = useMayActAsPlatformAdmin();
  const onDone = (line: string) => {
    say(line);
    reload();
  };
  const onReload = () => {
    say(FRAME_COPY.reloaded);
    reload();
  };
  const { statuses } = business;
  const change = { kind: "businesses", id: business.id } as const;
  return (
    <>
      <dl>
        <dt>State</dt>
        <dd>{labelOf(STATUS_LABELS, statuses.isArchived ? "ARCHIVED" : statuses.operational)}</dd>
        <dt>Shown to customers</dt>
        <dd>{shownLine(statuses)}</dd>
        <dt>Verification</dt>
        <dd>{labelOf(STATUS_LABELS, statuses.verification)}</dd>
        <dt>Management</dt>
        <dd>{labelOf(STATUS_LABELS, statuses.management)}</dd>
        {business.previousNames !== null && (
          <>
            <dt>Earlier name</dt>
            <dd>
              {business.previousNames.displayName}, until {when(business.previousNames.replacedAt)}
            </dd>
          </>
        )}
      </dl>
      {business.suspension !== null && (
        <Reason label={BUSINESS_COPY.suspendedOn} reason={business.suspension} />
      )}
      {business.hasRenameWaiting && (
        <p>
          <Link href={itemPathOf(RENAMES_PATH, business.id)}>{BUSINESS_COPY.renameWaiting}</Link>
        </p>
      )}
      {may === false && <p>{BUSINESS_COPY.adminOnly}</p>}
      {may === true && !statuses.isArchived && (
        <EnforcementAction
          // A change ends its form: the next one is about another state.
          key={statuses.operational}
          change={
            statuses.operational === SUSPENDED
              ? { ...change, action: "reinstate", version: business.version }
              : { ...change, action: "suspend" }
          }
          returnTo={pagePath}
          onDone={onDone}
          onReload={onReload}
        />
      )}
      <WebsiteCard
        businessId={business.id}
        website={business.website}
        isArchived={statuses.isArchived}
        returnTo={pagePath}
        onDone={onDone}
        onReload={onReload}
      />
      <People business={business} canOpen={may !== false} />
      <Branches
        business={business}
        pagePath={pagePath}
        reload={onReload}
        mayActAsPlatformAdmin={may === true && !statuses.isArchived}
        onDone={onDone}
      />
      <History business={business} />
    </>
  );
}

/** Whether customers see it now: a suspension hides a published business too. */
function shownLine(statuses: BusinessStatuses): string {
  if (statuses.isArchived) return BUSINESS_COPY.notShown;
  if (statuses.operational === SUSPENDED) return BUSINESS_COPY.notShownSuspended;
  return labelOf(STATUS_LABELS, statuses.publication);
}

function People({ business, canOpen }: { business: StaffBusiness; canOpen: boolean }) {
  return (
    <section aria-labelledby="people-heading">
      <h2 id="people-heading">People</h2>
      {business.people.length === 0 && <p>{BUSINESS_COPY.noPeople}</p>}
      <ul>
        {business.people.map((person) => (
          <li key={person.userId}>
            {canOpen ? (
              <Link href={staffUserPath(person.userId)}>{person.maskedPhone}</Link>
            ) : (
              person.maskedPhone
            )}
            ,{" "}
            {[person.isOwner && "owner", person.isCreator && "created the listing"]
              .filter(Boolean)
              .join(", ")}
            . Account: {labelOf(STATUS_LABELS, person.accountStatus)}
          </li>
        ))}
      </ul>
    </section>
  );
}

type BranchesProps = PartProps & { mayActAsPlatformAdmin: boolean; onDone: (line: string) => void };

function Branches(props: BranchesProps) {
  const { business } = props;
  return (
    <section aria-labelledby="branches-heading">
      <h2 id="branches-heading">Branches</h2>
      {business.branches.length === 0 && <p>{BUSINESS_COPY.noBranches}</p>}
      <ul className="enforcement-branches">
        {business.branches.map((branch) => (
          <li key={branch.id}>
            <Branch {...props} branch={branch} />
          </li>
        ))}
      </ul>
    </section>
  );
}

function Branch({
  branch,
  pagePath,
  reload,
  mayActAsPlatformAdmin,
  onDone,
}: BranchesProps & { branch: StaffBranch }) {
  const change = { kind: "branches", id: branch.id } as const;
  const isSuspended = branch.status === SUSPENDED;
  return (
    <>
      <p>
        <strong>{branch.name}</strong>
        {branch.localityName !== null && `, ${branch.localityName}`} (
        {labelOf(LOCATION_LABELS, branch.locationType)}): {labelOf(STATUS_LABELS, branch.status)}
        {branch.openFlags.length > 0 &&
          `. To check: ${branch.openFlags.map((flag) => labelOf(FLAG_LABELS, flag)).join("; ")}`}
      </p>
      {branch.suspension !== null && (
        <Reason label={BUSINESS_COPY.suspendedOn} reason={branch.suspension} />
      )}
      {mayActAsPlatformAdmin && (isSuspended || branch.status === "PUBLISHED") && (
        <EnforcementAction
          key={branch.status}
          change={
            isSuspended
              ? { ...change, action: "reinstate", version: branch.version }
              : { ...change, action: "suspend" }
          }
          subject={branch.name}
          returnTo={pagePath}
          onDone={onDone}
          onReload={reload}
        />
      )}
    </>
  );
}

function History({ business }: { business: StaffBusiness }) {
  return (
    <section aria-labelledby="history-heading">
      <h2 id="history-heading">History</h2>
      {business.history.length === 0 && <p>{BUSINESS_COPY.noHistory}</p>}
      <ul>
        {business.history.map((move, index) => (
          <li key={`${move.at}-${index}`}>
            {when(move.at)}. {labelOf(DIMENSION_LABELS, move.dimension)}:{" "}
            {move.from !== null && `${labelOf(STATUS_LABELS, move.from)} → `}
            {labelOf(STATUS_LABELS, move.to)} ({labelOf(REASON_LABELS, move.reasonCode)})
          </li>
        ))}
      </ul>
    </section>
  );
}
