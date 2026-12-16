import { expect, test } from "@playwright/test";
import { ScriptedApi } from "./scripted-api";

// ST-080 slice 3 (LEG-01, LEG-04, DEC-047 Q1): the legal pages and the grievance form in a browser.

test("a Kannada legal link opens the English page, with its version and the draft notice", async ({
  page,
}) => {
  const response = await page.goto("/kn/legal/privacy");

  expect(new URL(page.url()).pathname).toBe("/en/legal/privacy");
  expect(response?.status()).toBe(200);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Privacy Notice");
  await expect(page.getByRole("note")).toContainText("Draft: legal review pending.");
  await expect(page.getByText("Version 2026-12-01, in effect from 1 December 2026")).toBeVisible();
  await expect(page.getByText("grievance@itsnearby.invalid")).toBeVisible();
});

test("a guest raises a grievance, gets a ticket number and checks it", async ({ page }) => {
  const api = new ScriptedApi()
    .on("POST /v1/grievances", () => ({
      status: 201,
      body: {
        ticketNumber: "GRV-ABCD2345",
        status: "RECEIVED",
        acknowledgeBy: "2026-12-17T09:00:00Z",
        resolveBy: "2026-12-31T09:00:00Z",
      },
    }))
    .on("POST /v1/grievances/status", () => ({
      status: 200,
      body: {
        ticketNumber: "GRV-ABCD2345",
        status: "RECEIVED",
        category: "PRIVACY",
        acknowledgeBy: "2026-12-17T09:00:00Z",
        resolveBy: "2026-12-31T09:00:00Z",
        outcome: null,
      },
    }));
  await api.attach(page);
  await page.goto("/kn/grievance");
  expect(new URL(page.url()).pathname).toBe("/en/grievance");

  await page.getByRole("button", { name: "Send" }).click();
  await expect(page.getByLabel("What is it about?")).toHaveAttribute("aria-invalid", "true");

  await page.getByLabel("What is it about?").selectOption("PRIVACY");
  await page
    .getByLabel("What happened?")
    .fill("The listing shows my home address, please remove it.");
  await page.getByLabel("Email", { exact: true }).fill("me@example.com");
  await page.getByRole("button", { name: "Send" }).click();

  await expect(page.getByText("GRV-ABCD2345")).toBeVisible();
  const raised = api.calls.find((call) => call.path === "/v1/grievances");
  expect(raised?.body).toEqual({
    category: "PRIVACY",
    description: "The listing shows my home address, please remove it.",
    contactEmail: "me@example.com",
  });
  expect(raised?.headers["idempotency-key"]).toBeTruthy();
  expect(raised?.headers["x-device-id"]).toBeTruthy();

  await page.getByLabel("Ticket number").fill("GRV-ABCD2345");
  await page.getByLabel("Email or mobile number you gave").fill("me@example.com");
  await page.getByRole("button", { name: "Check" }).click();
  await expect(page.getByText("Received: waiting to be acknowledged")).toBeVisible();
});
