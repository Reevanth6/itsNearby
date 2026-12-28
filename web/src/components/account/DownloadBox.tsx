"use client";

import { useEffect, useRef, useState } from "react";
import { explain, noticeToShow, type ShownNotice } from "@/app/[locale]/signin/sign-in-errors";
import { accountRequests, askFor, downloadFile, type AccountRequest } from "@/lib/account-api";
import { ApiError } from "@/lib/auth";
import { format, t, type CopyKey, type Locale } from "@/lib/i18n";
import { useCodeSheet } from "./use-code-sheet";

/** The worker makes a file within seconds; after a minute the page stops looking (design §2). */
const POLL_MS = 3_000;
const POLLS = 20;
const USUAL_MS = POLL_MS * POLLS;

type FileState =
  | { name: "none" | "slow" }
  | { name: "preparing"; since: number }
  | { name: "gone"; id: string }
  | { name: "ready"; id: string; until: string };

/** ID-05.3 (ST-115): asks for the person's file, waits for it and downloads it for its 7 days. */
export function DownloadBox({ locale, requests }: { locale: Locale; requests: AccountRequest[] }) {
  const [file, setFile] = useState(() => firstStateOf(requests));
  // One for each minute of looking for the file; none while there is nothing to look for.
  const [round, setRound] = useState(() => (isBeingMade(file) ? 1 : 0));
  const [isSaving, setIsSaving] = useState(false);
  const [problem, setProblem] = useState<ShownNotice | null>(null);
  const status = useRef<HTMLParagraphElement>(null);
  const hasAsked = useRef(false);
  const code = useCodeSheet(locale, "DATA_EXPORT", async (token) => {
    if (file.name === "ready") return save(file.id, token);
    // BUG-036: asked again, the API starts the work once more if it had failed for good.
    const before = file.name === "gone" ? { oldFileId: file.id } : { isRepeat: isBeingMade(file) };
    await askFor("DATA_EXPORT", token, before);
    hasAsked.current = true;
    setFile({ name: "preparing", since: Date.now() });
    setRound((rounds) => rounds + 1);
  });

  useEffect(() => {
    // The button that opened the sheet is gone by the time it closes, so the focus goes to what
    // took its place.
    if (code.isOpen || !hasAsked.current) return;
    hasAsked.current = false;
    status.current?.focus();
  }, [code.isOpen]);

  useEffect(() => {
    if (round === 0) return;
    let polls = 0;
    let isLooking = true;
    const stop = () => {
      isLooking = false;
      clearInterval(timer);
    };
    const look = (latest: AccountRequest[]) => {
      const found = fileIn(latest);
      // Still being made: what is shown stays, also that it takes long.
      if (!isLooking || isBeingMade(found)) return;
      stop();
      setFile(found);
    };
    const timer = setInterval(() => {
      polls += 1;
      if (polls <= POLLS) return void accountRequests().then(look, () => undefined); // the next may
      clearInterval(timer); // but an answer still on its way may bring the file
      setFile({ name: "slow" });
    }, POLL_MS);
    return stop;
  }, [round]);

  /** The browser that asked with a code needs no other for a while; later it does (S-2). */
  async function save(id: string, token?: string): Promise<void> {
    try {
      await downloadFile(id, token);
    } catch (error) {
      if (!(error instanceof ApiError) || error.status !== 404) throw error;
      setFile({ name: "gone", id });
    }
  }

  async function download(id: string): Promise<void> {
    setProblem(null);
    setIsSaving(true);
    try {
      await save(id);
    } catch (error) {
      if (error instanceof ApiError && error.code === "step_up_required") await code.ask();
      else setProblem(whyNot(error, locale));
    } finally {
      setIsSaving(false);
    }
  }

  const text = (key: CopyKey) => t(locale, key);
  return (
    <section className="account-box" aria-labelledby="account-file">
      <h2 id="account-file">{text("account.file.title")}</h2>
      {file.name !== "ready" && (
        <>
          <p>{text("account.file.body")}</p>
          <p className="account-small">{text("account.file.leftOut")}</p>
        </>
      )}
      {/* Always there, so that a change in it is read out. */}
      <p
        ref={status}
        tabIndex={-1}
        role="status"
        className={file.name === "ready" ? "account-ready" : undefined}
      >
        {statusText(file, locale)}
      </p>
      {file.name === "ready" && (
        <>
          <button type="button" disabled={isSaving} onClick={() => void download(file.id)}>
            {text("account.file.download")}
          </button>
          <p className="account-small">{text("account.file.stays")}</p>
          <p className="account-small">{text("account.file.notYou")}</p>
        </>
      )}
      {(file.name === "none" || file.name === "gone" || file.name === "slow") && (
        <button type="button" disabled={code.isHeld} onClick={() => void code.ask()}>
          {text(file.name === "slow" ? "account.file.again" : "account.file.get")}
        </button>
      )}
      {problem !== null && (
        <p role="alert" className="error">
          {problem.text}
        </p>
      )}
      {code.notice}
      {code.sheet}
    </section>
  );
}

/** Why the file didn't come; a wait is said once, as the button stays on. */
function whyNot(error: unknown, locale: Locale): ShownNotice | null {
  const { notice, waitSeconds = 0 } = explain(error, "send", 0);
  return noticeToShow(notice, locale, () => waitSeconds);
}

function statusText(file: FileState, locale: Locale): string {
  if (file.name === "none") return "";
  const said = t(locale, `account.file.${file.name}`);
  return file.name === "ready" ? format(said, { date: lastDay(file.until, locale) }) : said;
}

/** The newest file that is there or being made; `requests` are newest first. */
function fileIn(requests: AccountRequest[]): FileState {
  for (const { kind, status, requestedAt, fileId, readyUntil } of requests) {
    if (kind !== "DATA_EXPORT") continue;
    if (fileId !== null && readyUntil !== null)
      return { name: "ready", id: fileId, until: readyUntil };
    if (status === "REQUESTED") return { name: "preparing", since: Date.parse(requestedAt) };
  }
  return { name: "none" };
}

const isBeingMade = ({ name }: FileState) => name === "preparing" || name === "slow";

/** As the page opens: a file asked for longer ago than one takes can be asked for again. */
function firstStateOf(requests: AccountRequest[]): FileState {
  const file = fileIn(requests);
  const isLate = file.name === "preparing" && Date.now() - file.since > USUAL_MS;
  return isLate ? { name: "slow" } : file;
}

function lastDay(until: string, locale: Locale): string {
  return new Intl.DateTimeFormat(`${locale}-IN`, {
    dateStyle: "medium",
    timeZone: "Asia/Kolkata",
  }).format(new Date(until));
}
