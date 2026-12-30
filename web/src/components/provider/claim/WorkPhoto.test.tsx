import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Claim } from "@/lib/claims-api";
import { aClaim, anEvidence } from "../claim-fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { missingEvidence } from "./claim-text";
import { EvidenceSection } from "./EvidenceSection";
import type { ChainContext, UploadEnd, UploadRequest } from "./upload-chain";

// ST-120 (DEC-106 item 2, DEC-108; design Docs/design/ST-120-work-photo.md §2, §4): a claim whose
// business has no shop on record takes a photo of the person's work in place of the shop front.
// The claim says so in `requiredEvidence`; the page has no rule of its own.

vi.mock("@/lib/auth", () => ({
  useSession: () => ({
    status: "signed-in",
    user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
  }),
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("next/navigation", () => ({ usePathname: () => "/provider/claims/claim-1" }));
vi.mock("@/lib/provider-api", () => ({ saveLanguage: vi.fn(() => Promise.resolve(true)) }));
const chain = vi.hoisted(() => ({
  uploadEvidence: vi.fn<(request: UploadRequest, context: ChainContext) => Promise<UploadEnd>>(),
}));
vi.mock("./upload-chain", () => chain);

const WORK_PHOTO = "Photo of your tools, or of you at work (only if you have no shop)";
const SHOP_PHOTO = "Photo of your shop front (with the name board, if you have one)";

const ofAShop = aClaim().requiredEvidence;
const withoutAShop = ofAShop.map((group) =>
  group.kind === "PRESENCE" ? { ...group, anyOf: [...group.anyOf, "WORK_PHOTO"] } : group,
);

async function renderSection(claim: Claim) {
  return act(async () => render(section(claim)));
}

const section = (claim: Claim) => (
  <ProviderLocaleProvider>
    <EvidenceSection claim={claim} onReload={vi.fn()} onBusy={vi.fn()} />
  </ProviderLocaleProvider>
);

const fileInput = () => screen.getByLabelText("Choose the file");

beforeEach(() => chain.uploadEvidence.mockReset());

describe("a claim on a business without a shop", () => {
  it("asks for the shop front or, without a shop, for the tools or them at work", async () => {
    await renderSection(aClaim({ requiredEvidence: withoutAShop }));
    expect(screen.getByText(/one photo of your shop front/)).toHaveTextContent(
      "If you have no shop, for example because you work from home or go to your customers, " +
        "add a photo of your tools or of you at work instead.",
    );
    const photos = screen.getAllByRole("radio").slice(-2);
    expect(photos[0]).toHaveAccessibleName(SHOP_PHOTO);
    expect(photos[1]).toHaveAccessibleName(WORK_PHOTO);
  });

  it("asks to leave other people and the home out of it, and takes a photo only", async () => {
    await renderSection(aClaim({ requiredEvidence: withoutAShop }));
    fireEvent.click(screen.getByRole("radio", { name: SHOP_PHOTO }));
    expect(fileInput()).toHaveAccessibleDescription("JPG or PNG, up to 10 MB.");
    fireEvent.click(screen.getByRole("radio", { name: WORK_PHOTO }));
    expect(fileInput()).toHaveAccessibleDescription(
      "JPG or PNG, up to 10 MB. Leave out other people, and anything that shows where you or a " +
        "customer lives.",
    );
    expect(fileInput()).toHaveAttribute("accept", "image/jpeg,image/png");
  });

  it("sends it as a work photo", async () => {
    chain.uploadEvidence.mockResolvedValue({ kind: "added" });
    await renderSection(aClaim({ requiredEvidence: withoutAShop }));
    fireEvent.click(screen.getByRole("radio", { name: WORK_PHOTO }));
    const file = new File(["png"], "tools.png", { type: "image/png" });
    fireEvent.change(fileInput(), { target: { files: [file] } });
    fireEvent.click(screen.getByRole("checkbox", { name: /I may share these files/ }));
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Upload" })));
    expect(chain.uploadEvidence.mock.calls[0][0]).toMatchObject({
      evidenceType: "WORK_PHOTO",
      file,
    });
  });

  it("still needs one of the two photos, and is content with either", () => {
    const claim = aClaim({ requiredEvidence: withoutAShop, evidence: [anEvidence()] });
    expect(missingEvidence(claim)).toEqual(["wp.claim.needPhotoOrWork"]);
    for (const evidenceType of ["WORK_PHOTO", "STOREFRONT_PHOTO"]) {
      const photo = anEvidence({ id: "photo", evidenceType });
      expect(missingEvidence({ ...claim, evidence: [anEvidence(), photo] })).toEqual([]);
    }
  });
});

describe("a claim on a business with a shop", () => {
  it("asks for the shop front alone", async () => {
    const claim = aClaim({ requiredEvidence: ofAShop });
    await renderSection(claim);
    expect(screen.getByText(/one photo of your shop front/)).toHaveTextContent(
      "Add one document from the list and one photo of your shop front. You can add up to 5 files.",
    );
    expect(screen.queryByRole("radio", { name: WORK_PHOTO })).toBeNull();
    expect(missingEvidence(claim)).toEqual(["wp.claim.needDocument", "wp.claim.needPhoto"]);
  });

  it("says why the work photo sent before isn't enough", () => {
    const work = anEvidence({ id: "photo", evidenceType: "WORK_PHOTO" });
    const claim = aClaim({ requiredEvidence: ofAShop, evidence: [anEvidence(), work] });
    expect(missingEvidence(claim)).toEqual(["wp.claim.needPhotoNotWork"]);
  });

  it("forgets a work photo that was chosen before the shop was added", async () => {
    const { rerender } = await renderSection(aClaim({ requiredEvidence: withoutAShop }));
    fireEvent.click(screen.getByRole("radio", { name: WORK_PHOTO }));
    await act(async () => rerender(section(aClaim({ requiredEvidence: ofAShop }))));
    expect(fileInput()).toHaveAccessibleDescription("PDF, JPG or PNG, up to 10 MB.");
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Upload" })));
    expect(screen.getByText("Choose what the file is.")).toBeVisible();
    expect(chain.uploadEvidence).not.toHaveBeenCalled();
  });
});
