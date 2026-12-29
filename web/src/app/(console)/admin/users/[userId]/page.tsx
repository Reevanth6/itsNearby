"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { when } from "@/components/admin/branches/format";
import { EnforcementAction } from "@/components/admin/enforcement/EnforcementAction";
import {
  CLAIM_LABELS,
  FRAME_COPY,
  ROLE_LABELS,
  STATUS_LABELS,
  USERS_PATH,
  USER_COPY,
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
import { useStaffRead } from "@/components/admin/enforcement/useStaffRead";
import { readStaffUser, type StaffUser, type StaffUserBusiness } from "@/lib/enforcement-api";

// SCR-AD-14, the part R0 needs (ST-081 slice 3; design §5, §7): one person, the businesses they
// have a part in, and locking their account. A Platform Admin's page: anyone
// else gets the API's no.

const LOCKED = "LOCKED";

export default function StaffUserPage() {
  const { userId } = useParams<{ userId: string }>();
  const { session, loaded, isStale, reload } = useStaffRead(userId, readStaffUser);
  const { said, say } = useSaid(userId);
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
      <DoneLine said={said} />
      <StaleNotice isStale={isStale} onRetry={reload} />
      {loaded === null && <p aria-busy="true">{USER_COPY.loading}</p>}
      {loaded?.status === "refused" && (
        <Refusal refusal={loaded.refusal} pagePath={pagePath} onRetry={reload} />
      )}
      {loaded?.status === "done" && (
        <Person
          key={loaded.value.id}
          user={loaded.value}
          pagePath={pagePath}
          reload={reload}
          say={say}
        />
      )}
    </StaffFrame>
  );
}

function Person({
  user,
  pagePath,
  reload,
  say,
}: {
  user: StaffUser;
  pagePath: string;
  reload: () => void;
  say: (line: string) => void;
}) {
  const isLocked = user.status === LOCKED;
  return (
    <>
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
          change={
            isLocked
              ? {
                  kind: "users",
                  id: user.id,
                  action: "unlock",
                  lockReason: user.lock?.reasonCode ?? null,
                }
              : { kind: "users", id: user.id, action: "lock" }
          }
          returnTo={pagePath}
          onDone={(line) => {
            say(line);
            reload();
          }}
          onReload={() => {
            say(FRAME_COPY.reloaded);
            reload();
          }}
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

/** Their part in it: roles first, then whether they made the listing, then their latest claim. */
function partOf(business: StaffUserBusiness): string {
  const parts = business.roles.map((role) => labelOf(ROLE_LABELS, role));
  if (business.isCreator) parts.push("Created the listing");
  if (business.claimStatus !== null) parts.push(labelOf(CLAIM_LABELS, business.claimStatus));
  return parts.join(", ");
}
