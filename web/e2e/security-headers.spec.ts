import { expect, test, type Page } from "@playwright/test";

// ST-053 slice f (DEC-059 item 4, security S-33; design §30 item 1, §30.1 items 1 and 2): the
// built site's security headers, and what the browser does under them.

const PNG_BASE64 =
  "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAE" +
  "hQGAhKmMIQAAAABJRU5ErkJggg==";
const PDF_TEXT =
  "%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj " +
  "2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj " +
  "3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 200]>>endobj\n" +
  "trailer<</Root 1 0 R>>\n%%EOF";

function policyMessages(page: Page): string[] {
  const messages: string[] = [];
  page.on("console", (message) => {
    if (/Content Security Policy|Refused to/i.test(message.text())) messages.push(message.text());
  });
  return messages;
}

test("a customer page refuses framing and sniffing, with the static policy", async ({ page }) => {
  const response = await page.goto("/en");
  const headers = response?.headers() ?? {};
  expect(headers["x-frame-options"]).toBe("DENY");
  expect(headers["x-content-type-options"]).toBe("nosniff");
  expect(headers["content-security-policy"]).toContain("frame-ancestors 'none'");
  expect(headers["content-security-policy"]).toContain("script-src 'self' 'unsafe-inline'");
});

test("S-60: every page allows location for itself only, and no camera or payments", async ({
  page,
}) => {
  const policy = "geolocation=(self), camera=(), microphone=(), payment=(), usb=()";
  for (const path of ["/en", "/provider"]) {
    const response = await page.goto(path);
    expect(response?.headers()["permissions-policy"], path).toBe(policy);
  }
});

test("S-45, S-52: each page has one policy, a console path in any letter case too", async ({
  page,
}) => {
  const paths = [
    "/en",
    "/provider",
    "/admin/verification/case-1",
    "/Provider",
    "/PROVIDER/claims/x",
  ];
  for (const path of paths) {
    const response = await page.goto(path);
    const headers = (await response?.headersArray()) ?? [];
    const policies = headers.filter(
      (header) => header.name.toLowerCase() === "content-security-policy",
    );
    expect(policies, path).toHaveLength(1);
    if (path !== "/en") expect(policies[0].value, path).toContain("'nonce-");
  }
});

test("a console page runs only scripts with its response's nonce, and still works", async ({
  page,
}) => {
  const messages = policyMessages(page);
  const response = await page.goto("/provider");
  const policy = response?.headers()["content-security-policy"] ?? "";
  const nonce = /'nonce-([^']+)'/.exec(policy)?.[1];
  expect(nonce).toBeDefined();
  const html = (await response?.text()) ?? "";
  const scripts = html.match(/<script[^>]*>/g) ?? [];
  expect(scripts.length).toBeGreaterThan(0);
  for (const script of scripts) expect(script).toContain(`nonce="${nonce}"`);
  // Hydrated: the guest gate is the client's answer.
  await expect(page.getByRole("link", { name: "Sign in to manage your business" })).toBeVisible();
  expect(messages).toEqual([]);
});

test("the admin viewer's blob frame and image load under its page's policy", async ({ page }) => {
  const messages = policyMessages(page);
  await page.goto("/admin/verification/case-1");
  const isImageShown = await page.evaluate(
    async ({ png, pdf }) => {
      // As EvidencePanel shows a file: from a blob URL, a PDF in a frame and a photo as an image.
      const frame = document.createElement("iframe");
      frame.src = `${URL.createObjectURL(new Blob([pdf], { type: "application/pdf" }))}#toolbar=0`;
      document.body.append(frame);
      const bytes = Uint8Array.from(atob(png), (character) => character.charCodeAt(0));
      const image = document.createElement("img");
      image.src = URL.createObjectURL(new Blob([bytes], { type: "image/png" }));
      document.body.append(image);
      await new Promise((resolve) => setTimeout(resolve, 1_500));
      return image.naturalWidth === 1;
    },
    { png: PNG_BASE64, pdf: PDF_TEXT },
  );
  expect(isImageShown).toBe(true);
  expect(messages).toEqual([]);
});

test("a page can't send to an origin the policy doesn't name", async ({ page }) => {
  const messages = policyMessages(page);
  await page.goto("/provider");
  const outcome = await page.evaluate(
    () =>
      new Promise<string>((resolve) => {
        const request = new XMLHttpRequest();
        request.open("PUT", "https://elsewhere.invalid/evidence");
        request.onerror = () => resolve("refused");
        request.onload = () => resolve("sent");
        request.send("bytes");
      }),
  );
  expect(outcome).toBe("refused");
  expect(messages.join("\n")).toContain("connect-src");
});
