import AxeBuilder from "@axe-core/playwright";
import { BUSINESS_ID, pastTheWidth } from "./catalog-kit";
import { BRANCH, CLAIM, misplaced, signedInBrowser } from "./form-kit";
import { ScriptedApi } from "./scripted-api";
import { expect, test, type Locator, type Page } from "./watched";

// BUG-050 (UX-04): a form that can't be sent says so in one way on every page (NFR-11, WCAG 1.4.1,
// 3.3.1). Each problem stands in words and in the error colour under its box, whose edge has the
// colour too; the focus is on the first; and a message goes as soon as its field is right.

const SHOP = "/en/b/sharma-hardware-0193b000-0000-7000-8000-0000000000aa";

type Form = {
  name: string;
  path: string;
  within: string;
  isGuest?: true;
  /** Its hint isn't under the box: the +91 beside the number, the report's line over its words. */
  hasOwnLayout?: true;
  open?: (page: Page) => Promise<void>;
  send: string;
  /** What is said, in the page's order. */
  says: string[];
  /** Makes every field right that was refused, and presses nothing. */
  correct: (form: Locator) => Promise<void>;
};

const nextWeek = () => new Date(Date.now() + 7 * 86_400_000).toISOString().slice(0, 10);

const FORMS: Form[] = [
  {
    name: "signing in",
    path: "/en/signin",
    within: "main form",
    isGuest: true,
    hasOwnLayout: true,
    send: "Send code",
    says: [
      "Enter a 10-digit Indian mobile number starting with 6, 7, 8 or 9.",
      "Accept the Terms of Use and the Privacy Notice to continue.",
    ],
    correct: async (form) => {
      await form.getByLabel("Mobile number").fill("9999900001");
      await form.getByRole("checkbox", { name: /^I accept/ }).check();
    },
  },
  {
    name: "a complaint",
    path: "/en/grievance",
    within: "form[aria-labelledby=raise-title]",
    isGuest: true,
    send: "Send",
    says: [
      "Choose what your complaint is about.",
      "Describe the problem in 20 to 2000 characters.",
      "Give an email or a mobile number so we can reply.",
    ],
    correct: async (form) => {
      await form.getByLabel("What is it about?").selectOption({ index: 1 });
      await form.getByLabel("What happened?").fill("The shop shows my home address.");
      await form.getByLabel("Email").fill("me@example.com");
    },
  },
  {
    name: "a ticket's check",
    path: "/en/grievance",
    within: "form[aria-labelledby=check-title]",
    isGuest: true,
    send: "Check",
    says: ["Enter your ticket number.", "Enter the email or mobile number you gave."],
    correct: async (form) => {
      await form.getByLabel("Ticket number").fill("GRV-ABCD2345");
      await form.getByLabel("Email or mobile number you gave").fill("me@example.com");
    },
  },
  {
    name: "a report with nothing chosen",
    path: SHOP,
    within: "main form",
    isGuest: true,
    hasOwnLayout: true,
    open: (page) => page.getByRole("link", { name: "Report wrong info" }).click(),
    send: "Send report",
    says: ["Choose what is wrong."],
    correct: (form) => form.getByLabel("The opening hours").check(),
  },
  {
    name: "a customer's report",
    path: SHOP,
    within: "main form",
    isGuest: true,
    hasOwnLayout: true,
    open: async (page) => {
      await page.getByRole("link", { name: "Report wrong info" }).click();
      await page.getByLabel("This may be a fraud").check();
    },
    send: "Send report",
    says: ["Say what happened, in 10 to 500 characters."],
    correct: (form) => form.getByLabel("What happened?").fill("They took money and never came."),
  },
  {
    name: "what a claimant prepares",
    path: CLAIM,
    within: "main form",
    open: async (page) => {
      await page.getByLabel("Business name").fill("L");
      await page.getByLabel("Website (starts with https://)").fill("lakshmi.in");
    },
    send: "Keep for later",
    says: ["Use at least 2 characters.", "Enter a web address that starts with https://"],
    correct: async (form) => {
      await form.getByLabel("Business name").fill("Lakshmi Stores");
      await form.getByLabel("Website (starts with https://)").fill("https://lakshmi.in");
    },
  },
  {
    name: "a new branch",
    path: `/provider/b/${BUSINESS_ID}/branches/new`,
    within: "main form",
    send: "Add branch",
    says: [
      "Use 2 to 120 characters.",
      "Enter the shop or door number, building and street.",
      "Type your area, then choose it from the list.",
      "Enter a Bengaluru pincode (560xxx or 562xxx).",
    ],
    correct: async (form) => {
      await form.getByLabel("Branch name", { exact: true }).fill("Jayanagar");
      await form.getByLabel("Shop or door number, building and street").fill("14, 2nd Cross");
      await form.getByRole("searchbox", { name: "Search for an area" }).fill("j nagar");
      await form.getByRole("button", { name: "J P Nagar" }).click();
      await form.getByLabel("Pincode").fill("560047");
    },
  },
  {
    name: "a branch's phones",
    path: BRANCH,
    within: "section[aria-labelledby=branch-contacts] form",
    open: async (page) => {
      const phones = page.locator("section[aria-labelledby=branch-contacts] form");
      await phones.getByLabel("Email (optional)").fill("shop");
      await phones.getByLabel("Phone number 1").fill("12345");
    },
    send: "Save",
    says: [
      "Enter a 10-digit mobile number or a Bengaluru landline.",
      "Enter an email address like name@example.com.",
    ],
    correct: async (form) => {
      await form.getByLabel("Phone number 1").fill("98450 12340");
      await form.getByLabel("Email (optional)").fill("shop@example.com");
    },
  },
  {
    name: "a closure's reopening date",
    path: `/provider/b/${BUSINESS_ID}/profile`,
    within: "main form:has([name=operational-status])",
    open: async (page) => {
      await page.getByRole("radio", { name: "Temporarily closed" }).check();
      await page.getByRole("radio", { name: "Renovation" }).check();
      await page.getByLabel("Reopens on (optional)").fill("2026-01-01");
    },
    send: "Save business status",
    says: ["Choose today or a later date."],
    correct: (form) => form.getByLabel("Reopens on (optional)").fill(nextWeek()),
  },
  {
    name: "a holiday",
    path: `${BRANCH}/hours`,
    within: "form[aria-labelledby=special-add]",
    open: (page) => page.getByRole("radio", { name: "Special hours" }).check(),
    send: "Add",
    says: ["Choose a date.", "Choose a date.", "Choose a time.", "Choose a time."],
    correct: async (form) => {
      await form.getByLabel("From").fill(nextWeek());
      await form.getByLabel("To", { exact: true }).fill(nextWeek());
      await form.getByLabel("Opens").fill("10:00");
      await form.getByLabel("Closes").fill("14:00");
    },
  },
  {
    name: "a complaint's decision",
    path: "/admin/grievances/grievance-1",
    within: "main form:has(fieldset)",
    send: "Save the decision",
    says: ["Write at least 10 characters."],
    correct: (form) => form.getByLabel("Note to the complainant").fill("We took the photo down."),
  },
  {
    name: "a new name's decision",
    path: `/admin/business-renames/${BUSINESS_ID}`,
    within: "main form",
    open: (page) => page.getByRole("radio", { name: "Keep the current name" }).check(),
    send: "Save decision",
    says: ["Choose a reason.", "Say why, in at least 10 characters."],
    correct: async (form) => {
      await form.getByLabel("Reason").selectOption({ index: 1 });
      await form.getByLabel(/^Note/).fill("The sign over the shop has another name.");
    },
  },
  {
    name: "a website's decision",
    path: `/admin/business-websites/${BUSINESS_ID}`,
    within: "main form",
    open: (page) => page.getByRole("radio", { name: "Don't show it" }).check(),
    send: "Save decision",
    says: ["Choose a reason.", "Say why, in at least 10 characters."],
    correct: async (form) => {
      await form.getByLabel("Reason").selectOption({ index: 1 });
      await form.getByLabel(/^Note/).fill("The page belongs to another shop.");
    },
  },
  {
    name: "a website that customers no longer get",
    path: `/admin/businesses/${BUSINESS_ID}`,
    within: "main .enforcement-form",
    open: (page) => page.getByRole("button", { name: "Stop showing it" }).click(),
    send: "Stop showing it",
    says: ["Choose a reason.", "Say why, in at least 10 characters."],
    correct: async (form) => {
      await form.getByLabel("Reason").selectOption({ index: 1 });
      await form.getByLabel(/^Note/).fill("The page belongs to another shop.");
    },
  },
  {
    name: "a search for a business",
    path: "/admin/businesses",
    within: "main form",
    send: "Search",
    says: ["Type at least 3 characters."],
    correct: (form) => form.getByRole("textbox").fill("Lakshmi"),
  },
];

/** What the form says of its fields, and what isn't said or drawn as on the other forms. */
function refusal(page: Page, within: string) {
  return page.evaluate((scope) => {
    const form = document.querySelector(scope)!;
    const probe = form.appendChild(document.createElement("i"));
    probe.style.color = "var(--error)";
    const errorColour = getComputedStyle(probe).color;
    probe.remove();
    const faults: string[] = [];
    const messages = [...form.querySelectorAll<HTMLElement>(".field-error")];
    const wrong = [...form.querySelectorAll<HTMLElement>('[aria-invalid="true"]')];
    const describes = (message: Element, control: Element) =>
      (control.getAttribute("aria-describedby") ?? "").split(" ").includes(message.id);
    for (const control of wrong) {
      const name = (control as HTMLInputElement).labels?.[0]?.textContent ?? control.id;
      const isChoice = control.matches("[type=checkbox], [type=radio]");
      // By the control itself, a choice too: a phone's screen reader doesn't read its fieldset's.
      const said = messages.find((message) => describes(message, control));
      if (said === undefined) faults.push(`"${name}" is marked wrong without a word`);
      else if (said.getBoundingClientRect().top < control.getBoundingClientRect().bottom)
        faults.push(`the message of "${name}" isn't under it`);
      if (!isChoice && getComputedStyle(control).borderTopColor !== errorColour)
        faults.push(`the edge of "${name}" isn't in the error colour`);
    }
    for (const message of messages) {
      const { color, fontWeight } = getComputedStyle(message);
      if (color !== errorColour || Number(fontWeight) < 700)
        faults.push(`"${message.textContent}" doesn't look like an error`);
    }
    return {
      says: messages.map((message) => message.textContent),
      marked: wrong.length,
      isFirstFocused: wrong.length > 0 && wrong[0] === document.activeElement,
      faults,
    };
  }, within);
}

async function expectReadable(page: Page, within: string) {
  for (const colorScheme of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme });
    const { violations } = await new AxeBuilder({ page }).include(within).analyze();
    expect(
      violations.map(({ id, nodes }) => `${id}: ${nodes.map((node) => node.html).join(" | ")}`),
      colorScheme,
    ).toEqual([]);
  }
}

for (const { name, path, within, isGuest, hasOwnLayout, open, send, says, correct } of FORMS)
  test(`BUG-050: ${name}: each problem is at its field until the field is right`, async ({
    context,
  }) => {
    if (isGuest) await new ScriptedApi().attach(context);
    else await signedInBrowser(context);
    const page = await context.newPage();
    await page.goto(path);
    await open?.(page);
    const form = page.locator(within);
    await expect(form).toBeVisible();
    // A page under a sticky bar, or one still reading who is signed in, has the button already.
    await expect(form.locator(".field-error")).toHaveCount(0);

    await form.getByRole("button", { name: send, exact: true }).click();

    await expect(form.locator(".field-error")).toHaveText(says);
    // Polled, here and below: the focus follows the messages, and the page draws itself again.
    await expect
      .poll(() => refusal(page, within))
      .toMatchObject({ says, isFirstFocused: true, faults: [] });
    await expectReadable(page, within);
    for (const width of [page.viewportSize()!.width, 320]) {
      await page.setViewportSize({ width, height: 800 });
      const message = `${width} px`;
      if (!hasOwnLayout)
        await expect
          .poll(async () => (await misplaced(page, within)).faults, { message })
          .toEqual([]);
      await expect.poll(() => pastTheWidth(page), { message }).toEqual([]);
    }

    await correct(form);

    await expect.poll(() => refusal(page, within)).toMatchObject({ says: [], marked: 0 });
  });
