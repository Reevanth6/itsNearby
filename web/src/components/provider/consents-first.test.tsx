import { act, render, screen } from "@testing-library/react";
import { expect, it, vi } from "vitest";
import { ApiError } from "@/lib/api-problem";
import { branchRefusalOf } from "@/lib/branches-api";
import { claimsRefusalOf } from "@/lib/claims-api";
import { providerRefusalOf } from "@/lib/provider-api";
import { signedIn } from "@/test/consents";
import { BranchRefusalLine } from "./branch/BranchRefusalLine";
import { ClaimsRefusalLine } from "./claim/ClaimsRefusalLine";
import { ProviderLocaleProvider } from "./ProviderLocale";
import { SaveRefusal } from "./SaveRefusal";

// BUG-038: a save that waited for new Terms wasn't stopped by the connection, so no page says so.
const owner = vi.hoisted(() => ({ session: null as unknown }));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/auth")>()),
  useSession: () => owner.session,
  restoreSession: () => Promise.resolve(),
}));
vi.mock("next/navigation", () => ({ usePathname: () => "/provider" }));

const refused = new ApiError(403, "consent_required", null);
const reload = () => undefined;

it.each([
  ["a business", <SaveRefusal key="b" refusal={providerRefusalOf(refused)} onReload={reload} />],
  ["a branch", <BranchRefusalLine key="s" refusal={branchRefusalOf(refused)} onReload={reload} />],
  ["a claim", <ClaimsRefusalLine key="c" refusal={claimsRefusalOf(refused)} />],
])("says that the save of %s can be tried again", async (_what, line) => {
  owner.session = signedIn("u1");

  await act(async () => void render(<ProviderLocaleProvider>{line}</ProviderLocaleProvider>));

  expect(screen.getByRole("alert")).toHaveTextContent("This didn't go through yet. Try again.");
});
