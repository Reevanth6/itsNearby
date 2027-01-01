"use client";

import { useEffect, useRef, useState } from "react";
import { readClaim, type Claim, type ClaimsOutcome } from "@/lib/claims-api";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import type { ProviderRefusal } from "@/lib/provider-api";
import { useTabTitle } from "@/lib/use-page-title";
import { namedLine } from "../named-line";
import { claimPath } from "../paths";
import { useProviderLocale } from "../ProviderLocale";
import { LoadingState, PlainHeader } from "../ProviderParts";
import { ProviderRefusalNotice, SignInLink } from "../ProviderRefusalNotice";
import { useIsOnline } from "../useIsOnline";
import { dateTimeText, statusText } from "./claim-text";
import { ClaimPanel, ClaimSummary } from "./ClaimPanels";

// SCR-WP-03, `/provider/claims/{claimId}` (ST-053 slice f; design §27.2, §28.3 U35; AC-f3, AC-f4):
// the claim's status and the one action it needs first, then its panel, then what happened. The
// claim is read for the signed-in person; a sign-out or another person unmounts the claim's view,
// which stops its uploads and drops what was typed (S-36, §30 item 6).

export function ClaimPage({ claimId }: { claimId: string }) {
  const { session } = useProviderLocale();
  const userId = session.user?.id ?? null;
  const { read, isReading, hasReloadFailed, reload, replace } = useClaim(claimId, userId);
  return (
    <>
      <PlainHeader hasHomeLink />
      <main className="provider">
        {userId === null ? (
          <SignInLink returnTo={claimPath(claimId)} />
        ) : read === null ? (
          <LoadingState onRetry={reload} />
        ) : read.status !== "found" ? (
          <ProviderRefusalNotice
            refusal={readRefusalOf(read)}
            returnTo={claimPath(claimId)}
            onRetry={reload}
          />
        ) : (
          <ClaimView
            key={`${userId}:${claimId}`}
            claim={read.value}
            isReading={isReading}
            hasReloadFailed={hasReloadFailed}
            replace={replace}
            reload={reload}
          />
        )}
      </main>
    </>
  );
}

/** A read that got no answer now and may later; a claim that is gone, or a sign-out, isn't one. */
function isPassing(read: ClaimsOutcome<Claim>): boolean {
  return read.status !== "found" && read.status !== "not-found" && read.status !== "signed-out";
}

/** A read's refusal as slice b's notice says it: 403/404 one message, the rest a retry. */
function readRefusalOf(read: Exclude<ClaimsOutcome<Claim>, { status: "found" }>): ProviderRefusal {
  if (read.status === "not-found" || read.status === "signed-out") return { status: read.status };
  return { status: "unavailable" };
}

/**
 * API-40.21's item, read again for another claim or person; a late answer is dropped. A reload of
 * the same claim keeps the page until the answer comes (UX U49): its lines ("Added", "File
 * removed") stay to be read out, and focus stays where it was. `isReading` is true meanwhile: the
 * files shown may not be the claim's (ST-093, W-UX8). A reload that gets no answer keeps the page
 * and what is typed there (`hasReloadFailed`), still reading as far as sending goes.
 */
function useClaim(claimId: string, userId: string | null) {
  const [read, setRead] = useState<ClaimsOutcome<Claim> | null>(null);
  const [reloads, setReloads] = useState(0);
  const [isReading, setIsReading] = useState(false);
  const [hasReloadFailed, setHasReloadFailed] = useState(false);
  const hasClaim = useRef(false);
  const readFor = useRef<string | null>(null);
  useEffect(() => {
    const key = `${userId}:${claimId}`;
    if (readFor.current !== key) {
      setRead(null);
      hasClaim.current = false;
    }
    readFor.current = key;
    if (userId === null) return;
    let isCurrent = true;
    void readClaim(claimId).then((next) => {
      if (!isCurrent) return;
      if (hasClaim.current && isPassing(next)) {
        setHasReloadFailed(true);
        return;
      }
      hasClaim.current = next.status === "found";
      setRead(next);
      setIsReading(false);
      setHasReloadFailed(false);
    });
    return () => {
      isCurrent = false;
    };
  }, [claimId, userId, reloads]);
  return {
    read,
    isReading,
    hasReloadFailed,
    reload: () => {
      setIsReading(true);
      setHasReloadFailed(false);
      setReloads((count) => count + 1);
    },
    replace: (next: Claim) => {
      setRead({ status: "found", value: next });
      setIsReading(false);
      setHasReloadFailed(false);
    },
  };
}

type ViewProps = {
  claim: Claim;
  isReading: boolean;
  hasReloadFailed: boolean;
  replace: (next: Claim) => void;
  reload: () => void;
};

function ClaimView({ claim, isReading, hasReloadFailed, replace, reload }: ViewProps) {
  const { locale } = useProviderLocale();
  const summary = useRef<HTMLDivElement>(null);
  // U56: offline, every action is disabled; this says why, once, above them all (§12).
  const isOnline = useIsOnline();
  // Each action that succeeded puts focus on the summary and says what it did (U35, U58). The line
  // is cleared first and set after, so a second "Sent" is announced too.
  const [lastAction, setLastAction] = useState<{ line: ProviderCopyKey } | null>(null);
  const [statusLine, setStatusLine] = useState<ProviderCopyKey | null>(null);
  useEffect(() => {
    if (lastAction === null) return;
    summary.current?.focus();
    setStatusLine(lastAction.line);
  }, [lastAction]);
  useTabTitle(
    tp(locale, "wp.shell.pageTitle", {
      page: tp(locale, "wp.claim.pageTitle"),
      business: claim.target.name,
    }),
  );
  const acted = (next: Claim) => {
    replace(next);
    setStatusLine(null);
    setLastAction({ line: next.status === "WITHDRAWN" ? "wp.claim.withdrawn" : "wp.claim.sent" });
  };
  return (
    <>
      <h1>{namedLine(locale, "wp.claim.title", claim.target.name)}</h1>
      <div ref={summary} tabIndex={-1}>
        <ClaimSummary claim={claim} />
      </div>
      <p role="status">{statusLine === null ? "" : tp(locale, statusLine)}</p>
      {!isOnline && <p>{tp(locale, "wp.common.offline")}</p>}
      {hasReloadFailed && (
        <ProviderRefusalNotice
          refusal={{ status: "unavailable" }}
          returnTo={claimPath(claim.id)}
          onRetry={reload}
        />
      )}
      <ClaimPanel claim={claim} isReading={isReading} onActed={acted} onReload={reload} />
      <Timeline claim={claim} locale={locale} />
    </>
  );
}

/** U35: what happened, oldest first, the latest marked. */
function Timeline({ claim, locale }: { claim: Claim; locale: Locale }) {
  const last = claim.history.length - 1;
  return (
    <section aria-labelledby="claim-history">
      <h2 id="claim-history">{tp(locale, "wp.claim.history")}</h2>
      <ol>
        {claim.history.map((entry, index) => (
          <li
            key={`${entry.status}:${entry.at}`}
            aria-current={index === last ? "step" : undefined}
          >
            {statusText(entry.status, locale)} –{" "}
            <time dateTime={entry.at}>{dateTimeText(entry.at, locale)}</time>
          </li>
        ))}
      </ol>
    </section>
  );
}
