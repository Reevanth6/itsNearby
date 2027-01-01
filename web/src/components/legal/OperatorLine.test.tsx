import { render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { Lookup } from "@/lib/api";
import type { LegalPolicies } from "@/lib/legal";
import { OperatorLine } from "./OperatorLine";

const getLegalPolicies = vi.hoisted(() => vi.fn<() => Promise<Lookup<LegalPolicies>>>());
vi.mock("@/lib/legal", () => ({ getLegalPolicies }));

const legal: LegalPolicies = {
  policies: [],
  grievanceOfficer: { name: "Officer", email: "officer@example.invalid" },
};
const operator = {
  legalName: "Example Services Private Limited",
  registeredOffice: "1 Test Road, Bengaluru 560001",
  companyNumber: "U00000KA2027PTC000000",
  customerCareEmail: "care@example.invalid",
  customerCarePhone: "080 0000 0000",
};

describe("the line that names the company, under every page (BUG-098)", () => {
  it.each([
    ["en", "Run by Example Services Private Limited · care@example.invalid"],
    ["kn", "ನಡೆಸುವವರು: Example Services Private Limited · care@example.invalid"],
  ] as const)("names it and its customer care in %s", async (locale, line) => {
    getLegalPolicies.mockResolvedValue({ status: "found", value: { ...legal, operator } });

    const { container } = render(await OperatorLine({ locale }));

    expect(container).toHaveTextContent(line);
    expect(screen.getByRole("link")).toHaveAttribute("href", "mailto:care@example.invalid");
  });

  it.each([
    ["the API doesn't answer", { status: "unavailable" }],
    ["an older API doesn't name it", { status: "found", value: legal }],
  ] as const)("is empty when %s", async (_, answer) => {
    getLegalPolicies.mockResolvedValue(answer);

    expect(await OperatorLine({ locale: "en" })).toBeNull();
  });
});
