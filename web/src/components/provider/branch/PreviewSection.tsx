"use client";

import { useEffect, useState } from "react";
import { OpenNowLine } from "@/components/profile/OpenNowLine";
import { ProfileHours } from "@/components/profile/ProfileHours";
import { ProfileLocation } from "@/components/profile/ProfileLocation";
import { readPreview, type BranchPreview } from "@/lib/branch-preview-api";
import {
  DRAFT,
  PUBLISHED,
  SERVICE_AREA_ONLY,
  type BranchOutcome,
  type ProviderBranch,
} from "@/lib/branches-api";
import { tpAs } from "@/lib/business-kind";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { isBusinessClosed, shopTitleOf } from "@/lib/profile-names";
import { useProviderLocale } from "../ProviderLocale";
import { LoadingState } from "../ProviderParts";
import { BranchRefusalLine } from "./BranchRefusalLine";
import "@/components/profile/profile.css";

// "What customers will see" (ST-053 slice c2; AC-c6; design §33.3, §33.10 item 8; security S-54,
// S-55, architect M3): the preview read's allowlisted fields, rendered by the public profile's own
// components in the profile's own style (BUG-088). Contacts are plain text: no call, chat or map
// link and no contact-click event, so the preview sends nothing but its own read. Read again for
// each version of the branch, and an answer for an earlier one dropped. The waiting line comes
// from `locationReview` alone, never from the pending address (S-55).

export function PreviewSection({
  branch,
  person,
  onReload,
}: {
  branch: ProviderBranch;
  /** The signed-in person the branch was read for (S-56). */
  person: string;
  onReload: () => void;
}) {
  const { locale } = useProviderLocale();
  const preview = usePreviewRead(branch, person);
  return (
    <section aria-labelledby="branch-preview">
      <h2 id="branch-preview">{tp(locale, "wp.preview.title")}</h2>
      {branch.status !== PUBLISHED && <p>{tp(locale, "wp.preview.notPublic")}</p>}
      {branch.locationReview !== null && branch.status !== DRAFT && (
        <p role="note">{tp(locale, "wp.preview.waiting")}</p>
      )}
      {preview.read === null ? (
        <LoadingState onRetry={preview.reload} />
      ) : preview.read.status === "found" ? (
        <PreviewCard preview={preview.read.value} />
      ) : (
        <BranchRefusalLine refusal={preview.read} onReload={onReload} />
      )}
    </section>
  );
}

function PreviewCard({ preview }: { preview: BranchPreview }) {
  const { locale } = useProviderLocale();
  const { title, branchLine } = shopTitleOf(preview, locale);
  const isServiceArea = preview.locationType === SERVICE_AREA_ONLY;
  return (
    <article className="profile">
      <h3>{title}</h3>
      {branchLine !== null && <p>{branchLine}</p>}
      <OpenNowLine locale={locale} branch={preview} isBusinessClosed={isBusinessClosed(preview)} />
      {isServiceArea && (
        <p>{tpAs(locale, preview.isStay ? "stay" : "general", "wp.preview.noAddress")}</p>
      )}
      <ProfileLocation locale={locale} branch={preview} />
      <PreviewContacts contacts={preview.contacts} />
      <ProfileHours locale={locale} hours={preview.hours} />
    </article>
  );
}

/**
 * Each kind's label, checked when built rather than cast (architect review of main's c2 code): the
 * preview's reader keeps only these kinds (`CONTACT_KINDS`), so a new one fails the build here.
 */
const CONTACT_LABELS = {
  PHONE: "wp.preview.contact.PHONE",
  WHATSAPP: "wp.preview.contact.WHATSAPP",
  EMAIL: "wp.preview.contact.EMAIL",
} as const satisfies Record<BranchPreview["contacts"][number]["kind"], ProviderCopyKey>;

/** The public contacts as text only (S-54): what customers would see, never a link. */
function PreviewContacts({ contacts }: { contacts: BranchPreview["contacts"] }) {
  const { locale } = useProviderLocale();
  return (
    <>
      <h3>{tp(locale, "wp.preview.contacts")}</h3>
      {contacts.length === 0 ? (
        <p>{tp(locale, "wp.preview.noContacts")}</p>
      ) : (
        <ul>
          {contacts.map((contact) => (
            <li key={`${contact.kind}:${contact.value}`}>
              {tp(locale, CONTACT_LABELS[contact.kind])}: {contact.value}
            </li>
          ))}
        </ul>
      )}
    </>
  );
}

/**
 * The preview for this person, branch and language, read again for each version; the last one
 * stays shown meanwhile, and an answer for an earlier version is dropped (m6).
 */
function usePreviewRead(
  branch: Pick<ProviderBranch, "id" | "version" | "locationType">,
  userId: string,
) {
  const { locale } = useProviderLocale();
  const { id, version, locationType } = branch;
  const key = `${userId}:${id}:${locale}`;
  const [read, setRead] = useState<{ key: string; outcome: BranchOutcome<BranchPreview> }>();
  const [reloads, setReloads] = useState(0);
  useEffect(() => {
    // Another person signing in remounts the page (ProviderLocaleProvider), so this read ends.
    const controller = new AbortController();
    const guard = { signal: controller.signal, userId };
    void readPreview({ id, locationType }, locale, guard).then((outcome) => {
      if (!controller.signal.aborted) setRead({ key, outcome });
    });
    return () => controller.abort();
  }, [id, version, locationType, locale, userId, key, reloads]);
  return {
    read: read?.key === key ? read.outcome : null,
    reload: () => setReloads((count) => count + 1),
  };
}
