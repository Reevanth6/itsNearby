import { render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { BRAND_NAME } from "@/lib/brand";
import { CLOSED_KINDS } from "@/lib/closed-kinds";
import { englishBusiness, kannadaBusiness } from "@/lib/copy-business";
import { expectNotFound } from "@/test/expect-not-found";
import { GUEST, startAs } from "@/test/session-store";
import ForBusiness, { generateMetadata } from "./page";

// BUG-051 (02 §4, SCR-WC-13): what a listing is, that it is free, and how to start.
vi.mock("@/lib/auth", async () => (await import("@/test/session-store")).auth);

const props = (locale: string) => ({ params: Promise.resolve({ locale }) });
const partOf = (title: string) =>
  within(screen.getByRole("heading", { level: 3, name: title, hidden: true }).closest("li")!);

beforeEach(() => startAs(GUEST));

describe("the page for businesses", () => {
  it("ENT-01: says that the listing is free and what is in it", async () => {
    render(await ForBusiness(props("en")));

    expect(
      screen.getByRole("heading", { level: 1, name: "List your shop or service for free" }),
    ).toBeVisible();
    expect(partOf("Free, and stays free").getByText(/up to 5 branches/)).toHaveTextContent(
      "None of it needs a payment.",
    );
  });

  it("D010, DEC-114: no payment changes the order of results; an ad would be marked", async () => {
    render(await ForBusiness(props("en")));

    const fair = partOf("The order of results can't be bought");
    expect(fair.getByText(/^Results are ordered by/)).toHaveTextContent(
      "Payment never changes that order. When we add advertisements, each will be marked " +
        "“Ad” and shown apart from the normal results.",
    );
  });

  it("D001: says that customers call the business, with nobody in between", async () => {
    render(await ForBusiness(props("en")));

    expect(partOf("Customers call you directly").getByText(/No commission/)).toBeVisible();
  });

  it("LOC-05: promises a private address only to who goes to their customers", async () => {
    render(await ForBusiness(props("en")));

    expect(
      partOf("Work from home and visit customers? Your address stays private").getByText(
        /never your address/,
      ),
    ).toHaveTextContent("If they come to you instead, your address is shown.");
  });

  it("says before anybody signs in who can't join: outside Bengaluru, closed kinds", async () => {
    render(await ForBusiness(props("en")));

    expect(screen.getByText(/is for businesses in Bengaluru/)).toBeVisible();
    expect(partOf("Find your business, or add it").getByText(/can't join yet/)).toBeVisible();
  });

  it("BUG-081: names only closed kinds: a vet or an optician can join", async () => {
    render(await ForBusiness(props("en")));

    expect(
      partOf("Find your business, or add it").getByText(/such as doctors' clinics, home tutors/),
    ).toBeVisible();
    const notYet = within(screen.getByText("Who can't join yet, and why").closest("details")!);
    expect(notYet.getAllByRole("listitem", { hidden: true })).toHaveLength(CLOSED_KINDS.length);
    expect(
      partOf("Doctors' clinics, dentists, hospitals, Ayurveda and homeopathy").getByText(
        "We can't check a medical registration yet. Medicine shops, opticians and vets can join.",
      ),
    ).toBeInTheDocument();
  });

  it("08 §5 Q1: says what is never allowed", async () => {
    render(await ForBusiness(props("en")));

    expect(screen.getByRole("heading", { level: 2, name: "Who can join" })).toHaveAttribute(
      "id",
      "who-can-join",
    );
    expect(screen.getByText(/Alcohol, tobacco and vapes, weapons/)).toBeVisible();
  });

  it("DEC-061: says that the code comes by WhatsApp", async () => {
    render(await ForBusiness(props("en")));

    expect(partOf("Sign in with your mobile number").getByText(/to your WhatsApp/)).toBeVisible();
  });

  it("PROV-01: says to claim a business that is listed already", async () => {
    render(await ForBusiness(props("en")));

    expect(
      partOf("Find your business, or add it").getByText(/already on .+, claim it/),
    ).toBeVisible();
  });

  it("keeps both lists lists where the browser drops the role with the markers", async () => {
    const { container } = render(await ForBusiness(props("en")));

    for (const list of [".promises", ".start-steps"])
      expect(container.querySelector(list)).toHaveAttribute("role", "list");
  });

  it("PROV-02.2: names the papers before anybody signs in", async () => {
    render(await ForBusiness(props("en")));

    const steps = partOf("Show that you run it");
    expect(steps.getByText(/one document and one photo of your shop front/)).toHaveTextContent(
      // DEC-106 item 2.
      "If you have no shop, for example because you work from home or go to your customers, " +
        "send a photo of your tools or of you at work instead.",
    );
    for (const paper of [/GST/, /shop and establishment/, /trade licence/, /Udyam/, /water bill/])
      expect(steps.getByText(paper)).toBeVisible();
  });

  it("leads to sign-in and the first step, twice, and to a business listed already", async () => {
    render(await ForBusiness(props("en")));

    const starts = screen.getAllByRole("link", { name: "List your business" });
    expect(starts.map((start) => start.getAttribute("href"))).toEqual(
      Array(2).fill("/en/signin?returnTo=%2Fprovider%2Fonboarding"),
    );
    expect(
      screen.getByRole("link", { name: "Already run your listing here? Manage your business" }),
    ).toHaveAttribute("href", "/provider");
  });

  it("has a title, a description and an address of its own for search engines", async () => {
    expect(await generateMetadata(props("en"))).toMatchObject({
      title: `List your shop or service for free – ${BRAND_NAME}`,
      description: expect.stringContaining("call you themselves"),
      alternates: { canonical: "/en/for-business" },
    });
  });

  // Fails once the page has Kannada words: then take the mark away, in the page and here (ST-106).
  it("WCAG 3.1.2: marks its words as English on the Kannada page too", async () => {
    render(await ForBusiness(props("kn")));

    expect(kannadaBusiness).toEqual(englishBusiness);
    const heading = screen.getByRole("heading", { level: 1 });
    expect(heading.closest("[lang]")).toHaveAttribute("lang", "en");
    expect(screen.getByRole("banner").closest("[lang]")).toBeNull();
  });

  it("isn't there in a language the site doesn't have", async () => {
    await expectNotFound(ForBusiness(props("fr")));
    expect(await generateMetadata(props("fr"))).toEqual({});
  });
});
