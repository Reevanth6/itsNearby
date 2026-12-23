"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { ContactDecisionForm } from "@/components/admin/branches/ContactDecisionForm";
import { PhoneChanges, PhonesTable } from "@/components/admin/branches/ContactDetails";
import { DecisionArea, FlaggedItemPage } from "@/components/admin/branches/FlaggedItemPage";
import { when } from "@/components/admin/branches/format";
import { CONTACT_COPY, REASON_LABELS, labelOf } from "@/components/admin/branches/labels";
import { contactPath } from "@/components/admin/branches/paths";
import { useFlaggedItem, type FlaggedItem } from "@/components/admin/branches/useFlaggedItem";
import { staffBusinessPath } from "@/components/admin/enforcement/labels";
import { findContact, type ContactItem } from "@/lib/branch-review-api";

// ST-051 slice 5 (§26.4, §29, §31, DEC-053): one flagged phone change. The phones are public
// already; the only decision is "mark as checked", and a takeover is escalated, not cleared (S-15).

export default function ContactCheckPage() {
  const { branchId } = useParams<{ branchId: string }>();
  const flagged = useFlaggedItem("contacts", branchId, findContact);
  const pagePath = contactPath(branchId);
  return (
    <FlaggedItemPage flagged={flagged} pagePath={pagePath}>
      {(item) => <ContactCheck item={item} flagged={flagged} pagePath={pagePath} />}
    </FlaggedItemPage>
  );
}

type Props = { item: ContactItem; flagged: FlaggedItem<ContactItem>; pagePath: string };

function ContactCheck({ item, flagged, pagePath }: Props) {
  return (
    <>
      <dl>
        <dt>Reason</dt>
        <dd>{labelOf(REASON_LABELS, item.reason)}</dd>
        <dt>Flagged on</dt>
        <dd>{when(item.flaggedSince)}</dd>
        <dt>Changes in 30 days</dt>
        <dd>{item.changesIn30Days}</dd>
      </dl>
      <p>{CONTACT_COPY.context}</p>
      <p>
        <strong>{CONTACT_COPY.takeover}</strong>{" "}
        <Link href={staffBusinessPath(item.businessId)}>{CONTACT_COPY.openBusiness}</Link>
      </p>
      <PhonesTable item={item} />
      <PhoneChanges item={item} />
      <DecisionArea
        flagged={flagged}
        pagePath={pagePath}
        savedLine={flagged.saved === null ? null : CONTACT_COPY.done}
        form={
          <ContactDecisionForm
            isSending={flagged.isSending}
            onDecide={(decision) => flagged.send(item, decision)}
          />
        }
      />
    </>
  );
}
