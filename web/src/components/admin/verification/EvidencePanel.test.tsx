import { act, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Outcome, OpenedEvidence } from "@/lib/verification-api";
import { EvidencePanel } from "./EvidencePanel";
import { aCase } from "./fixtures";

// UX-AD-04 (design §5; S-1, S-3): evidence opens through the API, under a watermark, and the file
// is let go of when the viewer closes.

const api = vi.hoisted(() => ({
  openEvidence:
    vi.fn<
      (caseId: string, evidenceId: string, reveal: string) => Promise<Outcome<OpenedEvidence>>
    >(),
}));
vi.mock("@/lib/verification-api", () => api);

const revokeObjectURL = vi.fn();

beforeEach(() => {
  api.openEvidence.mockReset();
  revokeObjectURL.mockReset();
  URL.revokeObjectURL = revokeObjectURL;
});

afterEach(() => vi.useRealTimers());

function renderPanel(evidence = aCase().evidence) {
  return render(<EvidencePanel caseId="case-1" evidence={evidence} staffId="user-1" />);
}

async function click(name: string) {
  await act(async () => fireEvent.click(screen.getByRole("button", { name })));
}

describe("EvidencePanel", () => {
  it("lists the evidence, and a purged file as deleted", () => {
    renderPanel();
    expect(screen.getByText(/GST certificate, uploaded/)).toBeInTheDocument();
    expect(screen.getByText(/Deleted under the retention rules/)).toBeInTheDocument();
    expect(screen.getAllByRole("button", { name: "Open file: GST certificate" })).toHaveLength(1);
  });

  it("shows a storefront photo's band as what the photo records", () => {
    const evidence = aCase().evidence.map((item) => ({ ...item, geotagBand: "WITHIN_100_M" }));
    renderPanel(evidence);
    expect(
      screen.getAllByText(
        /Location recorded in the photo \(can be edited\): within 100 m of the storefront\./,
      ),
    ).toHaveLength(2);
  });

  it("says when there is no evidence", () => {
    renderPanel([]);
    expect(screen.getByText("No evidence was attached.")).toBeInTheDocument();
  });

  it("opens an image under the watermark and revokes it on close", async () => {
    vi.useFakeTimers({ toFake: ["Date"] });
    vi.setSystemTime(new Date("2026-12-15T06:30:00Z"));
    api.openEvidence.mockResolvedValue({
      status: "done",
      value: { kind: "file", url: "blob:a", mimeType: "image/png" },
    });
    renderPanel();
    screen.getByRole("button", { name: "Open file: GST certificate" }).focus();
    await click("Open file: GST certificate");
    expect(api.openEvidence).toHaveBeenCalledWith("case-1", "evidence-1", "file");
    const image = screen.getByRole("img", { name: "GST certificate" });
    expect(image).toHaveAttribute("src", "blob:a");
    expect(screen.getByText(/user-1 · 15\/12\/26/)).toBeInTheDocument();
    expect(fireEvent.contextMenu(image)).toBe(false);

    expect(screen.getByRole("button", { name: "Close" })).toHaveFocus();
    await click("Close");
    expect(revokeObjectURL).toHaveBeenCalledWith("blob:a");
    expect(screen.getByRole("button", { name: "Open file: GST certificate" })).toHaveFocus();
    expect(screen.queryByRole("region", { name: /opened/ })).toBeNull();
  });

  it("opens a PDF in a frame and revokes it when leaving", async () => {
    api.openEvidence.mockResolvedValue({
      status: "done",
      value: { kind: "file", url: "blob:b", mimeType: "application/pdf" },
    });
    const { unmount } = renderPanel();
    await click("Open file: GST certificate");
    expect(screen.getByTitle("GST certificate")).toHaveAttribute("src", "blob:b#toolbar=0");
    unmount();
    expect(revokeObjectURL).toHaveBeenCalledWith("blob:b");
  });

  it("shows a revealed number, with nothing to revoke", async () => {
    api.openEvidence.mockResolvedValue({
      status: "done",
      value: { kind: "reference", reference: "29ABCDE1234F1Z5" },
    });
    renderPanel();
    await click("Show number: GST certificate");
    expect(screen.getByText("29ABCDE1234F1Z5")).toBeInTheDocument();
    await click("Close");
    expect(revokeObjectURL).not.toHaveBeenCalled();
  });

  it("says when a file's type can't be shown", async () => {
    api.openEvidence.mockResolvedValue({
      status: "done",
      value: { kind: "not-shown", mimeType: "" },
    });
    renderPanel();
    await click("Open file: GST certificate");
    expect(
      screen.getByText(/This type of file \(unknown\) can't be shown here/),
    ).toBeInTheDocument();
    expect(screen.queryByRole("img")).toBeNull();
  });

  it("revokes a file that arrives after the panel is gone", async () => {
    let finish: (value: Outcome<OpenedEvidence>) => void = () => {};
    api.openEvidence.mockReturnValue(new Promise((resolve) => (finish = resolve)));
    const { unmount } = renderPanel();
    await click("Open file: GST certificate");
    unmount();
    await act(async () =>
      finish({ status: "done", value: { kind: "file", url: "blob:late", mimeType: "image/png" } }),
    );
    expect(revokeObjectURL).toHaveBeenCalledWith("blob:late");
  });

  it("drops a reference or refusal that arrives after the panel is gone", async () => {
    let finish: (value: Outcome<OpenedEvidence>) => void = () => {};
    api.openEvidence.mockReturnValue(new Promise((resolve) => (finish = resolve)));
    const { unmount } = renderPanel();
    await click("Show number: GST certificate");
    unmount();
    await act(async () => finish({ status: "refused", refusal: "purged" }));
    expect(revokeObjectURL).not.toHaveBeenCalled();
  });

  it("explains a refusal", async () => {
    api.openEvidence.mockResolvedValue({ status: "refused", refusal: "purged" });
    renderPanel();
    await click("Open file: GST certificate");
    expect(screen.getByRole("alert")).toBeInTheDocument();
  });

  it("names an opened item it no longer lists by its code", async () => {
    api.openEvidence.mockResolvedValue({
      status: "done",
      value: { kind: "reference", reference: "X" },
    });
    const evidence = aCase().evidence;
    const { rerender } = renderPanel(evidence);
    await click("Show number: GST certificate");
    rerender(<EvidencePanel caseId="case-1" evidence={[]} staffId="user-1" />);
    expect(screen.getByRole("region", { name: ", opened" })).toBeInTheDocument();
  });
});
