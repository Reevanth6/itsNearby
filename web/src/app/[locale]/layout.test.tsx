import { Children, isValidElement, type ReactElement, type ReactNode } from "react";
import { describe, expect, it } from "vitest";
import { HistoryWatch } from "@/components/search/HistoryWatch";
import { BRAND_NAME } from "@/lib/brand";
import { expectNotFound } from "@/test/expect-not-found";
import LocaleLayout, { dynamicParams, generateMetadata, generateStaticParams } from "./layout";

// Root layouts render <html>, which cannot be mounted inside a test container, so the returned
// element is inspected directly.
async function renderLayout(locale: string): Promise<ReactElement<{ lang: string }>> {
  const element = await LocaleLayout({
    children: <p>page</p>,
    params: Promise.resolve({ locale }),
  });
  if (!isValidElement(element)) throw new Error("layout did not return an element");
  return element as ReactElement<{ lang: string }>;
}

describe("customer root layout", () => {
  it.each(["en", "kn"])("sets the page language to the route locale (%s)", async (locale) => {
    // BUG-001 regression, WCAG 2.1 AA 3.1.1
    const html = await renderLayout(locale);

    expect(html.type).toBe("html");
    expect(html.props.lang).toBe(locale);
  });

  it("loads the results page's history store on every page (DEC-026 item 7)", async () => {
    const html = await renderLayout("en");
    const body = (html.props as unknown as { children: ReactElement<{ children: ReactNode }> })
      .children;

    const types = Children.toArray(body.props.children).map((child) =>
      isValidElement(child) ? child.type : null,
    );

    expect(types).toContain(HistoryWatch);
  });

  it("returns 404 for an unsupported locale", async () => {
    await expectNotFound(renderLayout("fr"));
  });

  it("pre-renders both language trees and rejects any other locale at the router", () => {
    expect(generateStaticParams()).toEqual([{ locale: "en" }, { locale: "kn" }]);
    expect(dynamicParams).toBe(false);
  });

  it("uses translated title and description", async () => {
    const metadata = await generateMetadata({ params: Promise.resolve({ locale: "kn" }) });

    expect(metadata.title).toBe(BRAND_NAME);
    expect(metadata.description).toBe("ಬೆಂಗಳೂರಿನಲ್ಲಿ ನಿಮ್ಮ ಹತ್ತಿರದ ಉತ್ಪನ್ನಗಳು, ಅಂಗಡಿಗಳು ಮತ್ತು ಸೇವೆಗಳನ್ನು ಹುಡುಕಿ");
  });

  it("falls back to English metadata for an unsupported locale", async () => {
    const metadata = await generateMetadata({ params: Promise.resolve({ locale: "fr" }) });

    expect(metadata.description).toBe("Find products, shops and services near you in Bengaluru");
  });
});
