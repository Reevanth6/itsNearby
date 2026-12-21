import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError, type CallGuard } from "@/lib/auth";
import {
  addSpecialHours,
  clearLiveStatus,
  readLiveStatusOptions,
  readSchedule,
  removeSpecialHours,
  setHours,
  setLiveStatus,
} from "./branch-hours-api";

// ST-053 slice d (design §36.8; API-40.10, 40.11, 40.12, the schedule and the options reads;
// security S-56, S-69): the hours and live-status client, its headers, its allowlists and the
// shape checks that make another answer unavailable.

const auth = vi.hoisted(() => ({
  getWithSession: vi.fn<(path: string, guard?: unknown) => Promise<Response>>(),
  sendWithSession:
    vi.fn<
      (
        path: string,
        method: string,
        body: unknown,
        headers?: Record<string, string>,
        guard?: unknown,
      ) => Promise<Response>
    >(),
}));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ApiError: (await importOriginal<typeof import("@/lib/auth")>()).ApiError,
  getWithSession: auth.getWithSession,
  sendWithSession: auth.sendWithSession,
}));

function json(body: unknown): Response {
  return new Response(JSON.stringify(body), { headers: { "Content-Type": "application/json" } });
}

const guard: CallGuard = { signal: new AbortController().signal, userId: "user-1" };
const BRANCH = "/v1/provider/branches/a%2Fb";

const regular = () => ({
  scheduleKind: "OPENING",
  dayOfWeek: 1,
  opensAt: "09:00",
  closesAt: "18:00",
});
const special = () => ({
  id: "s-1",
  dateFrom: "2026-12-25",
  dateTo: "2026-12-25",
  kind: "CLOSED",
  opensAt: null,
  closesAt: null,
  note: "Christmas",
});
const newSpecial = () => {
  const { dateFrom, dateTo, kind, opensAt, closesAt, note } = special();
  return { dateFrom, dateTo, kind, opensAt, closesAt, note };
};
const hoursBody = (): Record<string, unknown> => ({
  version: 4,
  regularHours: [regular()],
  specialHours: [special()],
});
const scheduleBody = (): Record<string, unknown> => ({
  branchId: "a/b",
  name: "Jayanagar",
  nameKn: null,
  ...hoursBody(),
  liveStatus: {
    status: "BUSY",
    setAt: "2026-12-21T10:00:00Z",
    expiresAt: "2026-12-21T12:00:00Z",
    isCurrent: true,
  },
  liveStatusTag: "7",
  isOpenNow: true,
  untilClosingEndsAt: "2026-12-21T12:30:00Z",
});
const optionsBody = (): Record<string, unknown> => ({
  durationsHours: [1, 2, 4],
  defaultHours: 2,
  maxHours: 12,
});
const answerBody = (): Record<string, unknown> => ({
  status: "AVAILABLE",
  setAt: "2026-12-21T10:00:00Z",
  expiresAt: "2026-12-21T12:00:00Z",
  tag: "8",
});

let warn: ReturnType<typeof vi.spyOn>;

beforeEach(() => {
  auth.getWithSession.mockReset();
  auth.sendWithSession.mockReset();
  warn = vi.spyOn(console, "warn").mockImplementation(() => {});
});

afterEach(() => vi.restoreAllMocks());

const unavailable = { status: "unavailable" };

describe("setHours (API-40.10)", () => {
  it("S-56: puts the whole week at the version read, with the guard", async () => {
    auth.sendWithSession.mockResolvedValue(json(hoursBody()));
    await setHours({ id: "a/b", version: 3 }, [regular()], guard);
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      `${BRANCH}/hours`,
      "PUT",
      { regular: [regular()] },
      { "If-Match": '"3"' },
      guard,
    );
  });

  it("S-69: keeps the hours only, never the branch's address or other fields", async () => {
    const body = {
      ...hoursBody(),
      privateAddress: { line1: "12, 4th Block" },
      regularHours: [{ ...regular(), secret: 1 }],
      specialHours: [{ ...special(), evidence: "x" }],
    };
    auth.sendWithSession.mockResolvedValue(json(body));
    const saved = await setHours({ id: "a/b", version: 3 }, [], guard);
    expect(saved).toEqual({
      status: "found",
      value: { version: 4, regularHours: [regular()], specialHours: [special()] },
    });
  });

  it("answers a refusal as the branch pages do", async () => {
    auth.sendWithSession.mockRejectedValue(new ApiError(412, "version_conflict", null));
    expect(await setHours({ id: "a/b", version: 3 }, [], guard)).toEqual({ status: "conflict" });
  });

  it.each([
    ["no version", { version: "4" }],
    ["no regular list", { regularHours: null }],
    ["a regular range without a kind", { regularHours: [{ ...regular(), scheduleKind: 1 }] }],
    ["a regular range without a day", { regularHours: [{ ...regular(), dayOfWeek: "1" }] }],
    ["a regular range without an opening", { regularHours: [{ ...regular(), opensAt: null }] }],
    ["a regular range without a close", { regularHours: [{ ...regular(), closesAt: 9 }] }],
    ["a regular range that isn't an object", { regularHours: [null] }],
    ["no special list", { specialHours: {} }],
    ["a special row without an id", { specialHours: [{ ...special(), id: null }] }],
    ["a special row with a numeric note", { specialHours: [{ ...special(), note: 5 }] }],
    ["a special row that isn't an object", { specialHours: ["row"] }],
  ])("is unavailable for an answer with %s", async (_, change) => {
    auth.sendWithSession.mockResolvedValue(json({ ...hoursBody(), ...change }));
    expect(await setHours({ id: "a/b", version: 3 }, [], guard)).toEqual(unavailable);
    expect(warn).toHaveBeenCalledWith("Branch answer could not be read");
  });

  it("is unavailable for an answer that isn't an object", async () => {
    auth.sendWithSession.mockResolvedValue(json(null));
    expect(await setHours({ id: "a/b", version: 3 }, [], guard)).toEqual(unavailable);
  });
});

describe("addSpecialHours and removeSpecialHours (API-40.11)", () => {
  it("posts the row with its Idempotency-Key and keeps the listed fields only", async () => {
    auth.sendWithSession.mockResolvedValue(json({ ...special(), branchId: "a/b", extra: true }));
    const added = await addSpecialHours("a/b", newSpecial(), "key-1", guard);
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      `${BRANCH}/special-hours`,
      "POST",
      newSpecial(),
      { "Idempotency-Key": "key-1" },
      guard,
    );
    expect(added).toEqual({ status: "found", value: special() });
  });

  it("is unavailable for a row of another shape", async () => {
    auth.sendWithSession.mockResolvedValue(json({ ...special(), kind: null }));
    expect(await addSpecialHours("a/b", newSpecial(), "key-1", guard)).toEqual(unavailable);
  });

  it("answers an overlap as a refusal with its code", async () => {
    auth.sendWithSession.mockRejectedValue(new ApiError(409, "conflict", null));
    expect(await addSpecialHours("a/b", newSpecial(), "key-1", guard)).toEqual({
      status: "refused",
      code: "conflict",
    });
  });

  it("deletes a row by its id, escaped, with no body or key (204)", async () => {
    auth.sendWithSession.mockResolvedValue(new Response(null, { status: 204 }));
    expect(await removeSpecialHours("a/b", "s/1", guard)).toEqual({ status: "found", value: null });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      `${BRANCH}/special-hours/s%2F1`,
      "DELETE",
      undefined,
      undefined,
      guard,
    );
  });
});

describe("readSchedule", () => {
  it("S-56, S-69: reads with the guard and keeps the schedule's fields only", async () => {
    const body: Record<string, unknown> = {
      ...scheduleBody(),
      businessId: "biz",
      privateAddress: "12, 4th Block",
    };
    body.liveStatus = { ...(body.liveStatus as object), setBy: "user-2" };
    auth.getWithSession.mockResolvedValue(json(body));
    const read = await readSchedule("a/b", guard);
    expect(auth.getWithSession).toHaveBeenCalledWith(`${BRANCH}/schedule`, guard);
    expect(read).toEqual({ status: "found", value: scheduleBody() });
  });

  it("reads a branch with no status, no hours known and no Kannada name", async () => {
    const body = {
      ...scheduleBody(),
      nameKn: "ಜಯನಗರ",
      liveStatus: null,
      isOpenNow: null,
      untilClosingEndsAt: null,
    };
    auth.getWithSession.mockResolvedValue(json(body));
    expect(await readSchedule("a/b", guard)).toEqual({ status: "found", value: body });
  });

  it.each([
    ["no hours", { version: null }],
    ["no branch id", { branchId: 1 }],
    ["no name", { name: undefined }],
    ["no tag", { liveStatusTag: 7 }],
    ["a numeric Kannada name", { nameKn: 3 }],
    ["a status that isn't an object", { liveStatus: "BUSY" }],
    ["a status without its times", { liveStatus: { status: "BUSY", isCurrent: true } }],
    [
      "a status whose currency isn't a boolean",
      {
        liveStatus: {
          status: "BUSY",
          setAt: "2026-12-21T10:00:00Z",
          expiresAt: "2026-12-21T12:00:00Z",
          isCurrent: "yes",
        },
      },
    ],
    ["an open-now that isn't a boolean", { isOpenNow: "true" }],
    ["a numeric closing time", { untilClosingEndsAt: 12 }],
  ])("is unavailable for a schedule with %s", async (_, change) => {
    auth.getWithSession.mockResolvedValue(json({ ...scheduleBody(), ...change }));
    expect(await readSchedule("a/b", guard)).toEqual(unavailable);
  });

  it("is unavailable for a schedule that isn't an object", async () => {
    auth.getWithSession.mockResolvedValue(json("schedule"));
    expect(await readSchedule("a/b", guard)).toEqual(unavailable);
  });

  it("answers a branch the caller can't reach as not found", async () => {
    auth.getWithSession.mockRejectedValue(new ApiError(404, "not_found", null));
    expect(await readSchedule("a/b", guard)).toEqual({ status: "not-found" });
  });
});

describe("readLiveStatusOptions (q7)", () => {
  it("reads the durations with the guard, and keeps a copy of the listed fields", async () => {
    const body = { ...optionsBody(), allowedStatuses: ["BUSY"] };
    auth.getWithSession.mockResolvedValue(json(body));
    const read = await readLiveStatusOptions(guard);
    expect(auth.getWithSession).toHaveBeenCalledWith("/v1/provider/live-status-options", guard);
    expect(read).toEqual({ status: "found", value: optionsBody() });
  });

  it.each([
    ["no durations", { durationsHours: "1,2,4" }],
    ["a duration that isn't a number", { durationsHours: [1, "2"] }],
    ["no default", { defaultHours: null }],
    ["no most", { maxHours: Number.NaN }],
  ])("is unavailable for options with %s", async (_, change) => {
    auth.getWithSession.mockResolvedValue(json({ ...optionsBody(), ...change }));
    expect(await readLiveStatusOptions(guard)).toEqual(unavailable);
  });

  it("is unavailable for options that aren't an object", async () => {
    auth.getWithSession.mockResolvedValue(json(null));
    expect(await readLiveStatusOptions(guard)).toEqual(unavailable);
  });
});

describe("setLiveStatus and clearLiveStatus (API-40.12)", () => {
  const read = { branchId: "a/b", liveStatusTag: "7" };

  it("AC-d10: puts the status at the tag read, with its key; keeps the answer", async () => {
    auth.sendWithSession.mockResolvedValue(json({ ...answerBody(), setBy: "user-2" }));
    const choice = { status: "AVAILABLE", durationHours: 2 };
    const sent = await setLiveStatus(read, choice, "key-1", guard);
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      `${BRANCH}/live-status`,
      "PUT",
      choice,
      { "If-Match": '"7"', "Idempotency-Key": "key-1" },
      guard,
    );
    expect(sent).toEqual({ status: "found", value: answerBody() });
  });

  it("sends an until-closing choice as it was chosen", async () => {
    auth.sendWithSession.mockResolvedValue(json(answerBody()));
    await setLiveStatus(read, { status: "BUSY", until: "CLOSING" }, "key-2", guard);
    expect(auth.sendWithSession.mock.calls[0]?.[2]).toEqual({ status: "BUSY", until: "CLOSING" });
  });

  it.each(["status", "setAt", "expiresAt", "tag"])(
    "is unavailable for an answer without its %s",
    async (key) => {
      auth.sendWithSession.mockResolvedValue(json({ ...answerBody(), [key]: null }));
      expect(await setLiveStatus(read, { status: "BUSY", durationHours: 1 }, "k", guard)).toEqual(
        unavailable,
      );
    },
  );

  it("is unavailable for an answer that isn't an object", async () => {
    auth.sendWithSession.mockResolvedValue(json([]));
    const sent = await setLiveStatus(read, { status: "BUSY", durationHours: 1 }, "k", guard);
    expect(sent).toEqual(unavailable);
  });

  it("AC-d11: answers a change elsewhere as a conflict", async () => {
    auth.sendWithSession.mockRejectedValue(new ApiError(412, "version_conflict", null));
    const sent = await setLiveStatus(read, { status: "BUSY", durationHours: 1 }, "k", guard);
    expect(sent).toEqual({ status: "conflict" });
  });

  it("clears at the tag read, with no key and no body (204)", async () => {
    auth.sendWithSession.mockResolvedValue(new Response(null, { status: 204 }));
    expect(await clearLiveStatus(read, guard)).toEqual({ status: "found", value: null });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      `${BRANCH}/live-status`,
      "DELETE",
      undefined,
      { "If-Match": '"7"' },
      guard,
    );
  });

  it("answers a lost clear as offline", async () => {
    auth.sendWithSession.mockRejectedValue(new ApiError(0, "network", null));
    expect(await clearLiveStatus(read, guard)).toEqual({ status: "offline" });
  });
});
