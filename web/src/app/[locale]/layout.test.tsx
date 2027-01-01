import { Children, isValidElement, Suspense, type ReactElement, type ReactNode } from "react";
import { describe, expect, it } from "vitest";
import { OperatorLine } from "@/components/legal/OperatorLine";
import { HistoryWatch } from "@/components/search/HistoryWatch";
import { SiteFooter } from "@/components/SiteFooter";
import { BRAND_NAME } from "@/lib/brand";
import LocaleLayout, { dynamic, generateMetadata } from "./layout";

type HtmlProps = { lang: string; children: ReactElement<{ children: ReactNode }> };

// Root layouts render <html>, which cannot be mounted inside a test container, so the returned
// element is inspected directly.
async function renderLayout(locale: string): Promise<ReactElement<HtmlProps>> {
  const element = await LocaleLayout({
    children: <p>page</p>,
    params: Promise.resolve({ locale }),
  });
  if (!isValidElement(element)) throw new Error("layout did not return an element");
  return element as ReactElement<HtmlProps>;
}

const partsOf = (html: ReactElement<HtmlProps>) =>
  Children.toArray(html.props.children.props.children).filter((part) => isValidElement(part));

describe("customer root layout", () => {
  it.each(["en", "kn"])("sets the page language to the route locale (%s)", async (locale) => {
    // BUG-001 regression, WCAG 2.1 AA 3.1.1
    const html = await renderLayout(locale);

    expect(html.type).toBe("html");
    expect(html.props.lang).toBe(locale);
  });

  it("loads the results page's history store on every page (DEC-026 item 7)", async () => {
    const parts = partsOf(await renderLayout("en"));

    expect(parts.map(({ type }) => type)).toContain(HistoryWatch);
  });

  it.each([
    ["en", "en"],
    ["kn", "kn"],
    ["admin", "en"],
  ])("ends every page of /%s with the legal links, in %s (BUG-052)", async (asked, locale) => {
    const last = partsOf(await renderLayout(asked)).at(-1);

    // BUG-098: no page waits for the line that names the company.
    const line = { type: Suspense, props: { children: { type: OperatorLine, props: { locale } } } };
    expect(last).toMatchObject({ type: SiteFooter, props: { locale, children: line } });
  });

  it("draws an address without a language in English, as a throw is a blank page", async () => {
    expect((await renderLayout("admin")).props.lang).toBe("en");
  });

  it("renders every page for its request, so its scripts can carry a nonce (ST-092)", () => {
    expect(dynamic).toBe("force-dynamic");
  });

  it("uses translated title and description", async () => {
    const metadata = await generateMetadata({ params: Promise.resolve({ locale: "kn" }) });

    expect(metadata.title).toBe(BRAND_NAME);
    expect(metadata.description).toBe("ಬೆಂಗಳೂರಿನಲ್ಲಿ ನಿಮ್ಮ ಹತ್ತಿರದ ಉತ್ಪನ್ನಗಳು, ಅಂಗಡಿಗಳು ಮತ್ತು ಸೇವೆಗಳನ್ನು ಹುಡುಕಿ");
  });

  it("gives every page the branded picture for a shared link (BUG-043)", async () => {
    const metadata = await generateMetadata({ params: Promise.resolve({ locale: "en" }) });

    expect(metadata.openGraph).toMatchObject({ title: BRAND_NAME, siteName: BRAND_NAME });
    expect(metadata.openGraph).toMatchObject({ images: [{ url: "/brand/share-card.png" }] });
    expect(metadata.metadataBase).toBeInstanceOf(URL);
  });

  it("falls back to English metadata for an unsupported locale", async () => {
    const metadata = await generateMetadata({ params: Promise.resolve({ locale: "fr" }) });

    expect(metadata.description).toBe("Find products, shops and services near you in Bengaluru");
  });
});
