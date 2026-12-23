import { fireEvent, render, screen } from "@testing-library/react";
import { expect, it, vi } from "vitest";
import { BranchRefusalLine } from "./BranchRefusalLine";

// ST-081 security review: staff suspended the branch while its owner had the page open.

vi.mock("next/navigation", () => ({ usePathname: () => "/provider/b/business-1" }));
vi.mock("../ProviderLocale", () => ({ useProviderLocale: () => ({ locale: "en" }) }));

it("says a change refused for the branch's state wasn't saved, and offers the reload", () => {
  const onReload = vi.fn();
  render(
    <BranchRefusalLine
      refusal={{ status: "refused", code: "invalid_state_transition" }}
      onReload={onReload}
    />,
  );
  expect(screen.getByRole("alert")).toHaveTextContent(
    "This can't be changed now. Nothing was saved. Reload to see why.",
  );
  fireEvent.click(screen.getByRole("button"));
  expect(onReload).toHaveBeenCalledTimes(1);
});
