"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { useState } from "react";
import { when } from "@/components/admin/branches/format";
import { EnforcementAction } from "@/components/admin/enforcement/EnforcementAction";
import {
  ROLE_LABELS,
  STATUS_LABELS,
  USERS_PATH,
  USER_COPY,
  labelOf,
  staffBusinessPath,
  staffUserPath,
} from "@/components/admin/enforcement/labels";
import { DoneLine, Reason, Refusal, StaffFrame } from "@/components/admin/enforcement/StaffFrame";
import { useStaffRead } from "@/components/admin/enforcement/useStaffRead";
import { readStaffUser, type StaffUser, type StaffUserBusiness } from "@/lib/enforcement-api";

// SCR-AD-14, the part R0 needs (ST-081 slice 3; design §5, §7): one person, the businesses they
// have a part in, and locking their account. A Platform Admin's page: anyone else gets the API's no.

const LOCKED = "LOCKED";

export default function StaffUserPage() {
  const { userId } = useParams<{ userId: string }>();
  const { session, loaded, reload } = useStaffRead(userId, readStaffUser);
  const pagePath = staffUserPath(userId);
  const title =
    loaded?.status === "done" ? `${USER_COPY.title}: ${loaded.value.maskedPhone}` : USER_COPY.title;
  return (
    <StaffFrame
      session={session}
      title={USER_COPY.title}
      guest={USER_COPY.guest}
      pagePath={pagePath}
    >
      <p>
        <Link href={USERS_PATH}>{USER_COPY.back}</Link>
      </p>
      <h1>{title}</h1>
      {loaded === null && <p aria-busy="true">{USER_COPY.loading}</p>}
      {loaded?.status === "refused" && (
        <Refusal refusal={loaded.refusal} pagePath={pagePath} onRetry={reload} />
      )}
      {loaded?.status === "done" && (
        <Person key={loaded.value.id} user={loaded.value} pagePath={pagePath} reload={reload} />
      )}
    </StaffFrame>
  );
}

function Person({
  user,
  pagePath,
  reload,
}: {
  user: StaffUser;
  pagePath: string;
  reload: () => void;
}) {
  const [done, setDone] = useState<string | null>(null);
  const isLocked = user.status === LOCKED;
  return (
    <>
      <DoneLine line={done} />
      <dl>
        <dt>Account</dt>
        <dd>{labelOf(STATUS_LABELS, user.status)}</dd>
        <dt>Joined</dt>
        <dd>{when(user.createdAt)}</dd>
        {user.isStaff && (
          <>
            <dt>Staff</dt>
            <dd>Works in this console</dd>
          </>
        )}
      </dl>
      {user.lock !== null && <Reason label={USER_COPY.lockedOn} reason={user.lock} />}
      {isLocked && <p>{USER_COPY.dataRights}</p>}
      {(isLocked || user.status === "ACTIVE") && (
        <EnforcementAction
          key={user.status}
          change={{ kind: "users", id: user.id, action: isLocked ? "unlock" : "lock" }}
          returnTo={pagePath}
          onDone={(line) => {
            setDone(line);
            reload();
          }}
          onReload={reload}
        />
      )}
      <section aria-labelledby="businesses-heading">
        <h2 id="businesses-heading">Businesses</h2>
        {user.businesses.length === 0 && <p>{USER_COPY.noBusinesses}</p>}
        <ul>
          {user.businesses.map((business) => (
            <li key={business.id}>
              <Link href={staffBusinessPath(business.id)}>{business.name}</Link>,{" "}
              {labelOf(STATUS_LABELS, business.operationalStatus)}. {partOf(business)}.
              {business.isOwnerRoleMissing && ` ${USER_COPY.ownerMissing}`}
            </li>
          ))}
        </ul>
      </section>
    </>
  );
}

const CLAIM_LABELS: Readonly<Record<string, string>> = {
  DRAFT: "Started a claim",
  SUBMITTED: "Claim sent",
  IN_REVIEW: "Claim in review",
  INFO_REQUESTED: "Claim waits for their answer",
  APPROVED: "Claim approved",
  REJECTED: "Claim rejected",
  WITHDRAWN: "Claim withdrawn",
  APPEALED: "Claim appealed",
  REVOKED: "Claim taken away",
  EXPIRED: "Claim expired",
};

/** Their part in it: roles first, then whether they made the listing, then their latest claim. */
function partOf(business: StaffUserBusiness): string {
  const parts = business.roles.map((role) => labelOf(ROLE_LABELS, role));
  if (business.isCreator) parts.push("Created the listing");
  if (business.claimStatus !== null) parts.push(labelOf(CLAIM_LABELS, business.claimStatus));
  return parts.join(", ");
}
