import { render } from "@testing-library/react";
import { expect, it, vi } from "vitest";
import { SignInPageForm } from "./SignInPageForm";

const router = vi.hoisted(() => ({ replace: vi.fn() }));
vi.mock("next/navigation", () => ({ useRouter: () => router }));
const form = vi.hoisted(() => ({ props: {} as { onSignedIn: () => void; onBrowse?: unknown } }));
vi.mock("./SignInForm", () => ({
  SignInForm: (props: typeof form.props) => {
    form.props = props;
    return null;
  },
}));

it("gives the sign-in page's place in the history to where the person was going", () => {
  render(<SignInPageForm locale="en" returnTo="/en/b/ravi-plumbing-ab12?action=call" />);

  form.props.onSignedIn();

  expect(router.replace).toHaveBeenCalledExactlyOnceWith("/en/b/ravi-plumbing-ab12?action=call");
  expect(form.props.onBrowse).toBeUndefined();
});
