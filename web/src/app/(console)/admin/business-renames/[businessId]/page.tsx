"use client";

import { when } from "@/components/admin/branches/format";
import { RENAME_COPY } from "@/components/admin/renames/labels";
import { WaitingItemPage } from "@/components/admin/reviews/WaitingItemPage";
import {
  decideRename,
  findRename,
  type RenameItem,
  type RenameNames,
} from "@/lib/business-rename-api";

// ST-053 slice b0b (§21.3, §22.2, DEC-056): one waiting rename, its public facts, and the
// decision.

export default function NameCheckPage() {
  return (
    <WaitingItemPage
      copy={RENAME_COPY}
      review={{ find: findRename, decide: decideRename }}
      titleOf={(item) => item.pending.displayName}
      askedFor={(item) => <BothNames item={item} />}
      moreFacts={(item) => <PreviousNames item={item} />}
      guidance={RENAME_COPY.impersonation}
    />
  );
}

function BothNames({ item }: { item: RenameItem }) {
  return (
    <>
      <dt>{RENAME_COPY.current}</dt>
      <dd>
        <Names names={item.current} />
      </dd>
      <dt>{RENAME_COPY.pending}</dt>
      <dd>
        <Names names={item.pending} />
      </dd>
    </>
  );
}

function PreviousNames({ item }: { item: RenameItem }) {
  if (item.previous === null) return null;
  return (
    <>
      <dt>{RENAME_COPY.previous}</dt>
      <dd>
        <Names names={item.previous} /> {RENAME_COPY.replacedAt} {when(item.previous.replacedAt)}.
      </dd>
    </>
  );
}

function Names({ names }: { names: RenameNames }) {
  return (
    <>
      {names.displayName} ({RENAME_COPY.kannada}:{" "}
      <span lang="kn">{names.displayNameKn ?? RENAME_COPY.noKannada}</span>)
    </>
  );
}
