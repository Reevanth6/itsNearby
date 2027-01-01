"use client";

import { useRouter, useSearchParams } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { readMyBusinesses } from "@/lib/provider-api";
import { useTabTitle } from "@/lib/use-page-title";
import { ONBOARDING_PATH } from "../paths";
import { useProviderLocale } from "../ProviderLocale";
import { LoadingState, PlainHeader } from "../ProviderParts";
import { SignInLink } from "../ProviderRefusalNotice";
import { BasicsStep, type BasicsForm, EMPTY_BASICS } from "./BasicsStep";
import { FindStep, type FindForm } from "./FindStep";
import { RelationshipStep } from "./RelationshipStep";

// SCR-WP-02, `/provider/onboarding` (ST-053 slice f; design §27.2, §28.3 U34, §30.1 item 7;
// AC-f1, AC-f2): find the business, add it if it isn't listed, then say how you're related; the
// claim's page comes next. Only the step is in the URL (S-37): what was typed stays in this page's
// memory, so Back keeps it and a reload starts again. A step without its state goes to step 1.

export type Step = "find" | "basics" | "relationship";

const STEPS: readonly Step[] = ["find", "basics", "relationship"];

const STEP_TITLES: Readonly<Record<Step, ProviderCopyKey>> = {
  find: "wp.onb.step.find",
  basics: "wp.onb.step.basics",
  relationship: "wp.onb.step.relationship",
};

/** The business the claim is for: chosen from the check, created in step 2, or from home. */
export type ChosenBusiness = { businessId: string; name: string };

export function Onboarding() {
  const { session } = useProviderLocale();
  const userId = session.user?.id ?? null;
  return (
    <>
      <PlainHeader hasHomeLink />
      <main className="provider">
        {userId === null ? (
          <SignInLink returnTo={ONBOARDING_PATH} />
        ) : (
          // Another person starts again, with nothing of the last one's typing (S-36).
          <Wizard key={userId} />
        )}
      </main>
    </>
  );
}

function Wizard() {
  const { locale } = useProviderLocale();
  const router = useRouter();
  const params = useSearchParams();
  const [find, setFind] = useState<FindForm>({ name: "", phone: "" });
  const [basics, setBasics] = useState<BasicsForm>(EMPTY_BASICS);
  const [chosen, setChosen] = useState<ChosenBusiness | null>(null);
  const fromHome = useBusinessFromHome(params.get("business"));
  const business = chosen ?? (fromHome.status === "found" ? fromHome.business : null);
  const step = stepOf(params.get("step"), business, find);
  const heading = useRef<HTMLHeadingElement>(null);
  const title = tp(locale, STEP_TITLES[step]);
  useTabTitle(
    tp(locale, "wp.shell.pageTitleHome", { page: `${title} – ${tp(locale, "wp.onb.title")}` }),
  );
  // U34: each step's heading takes focus, so a screen reader starts at the step.
  useEffect(() => heading.current?.focus(), [step]);

  const go = (next: Step) => router.push(`${ONBOARDING_PATH}?step=${next}`);
  if (fromHome.status === "reading") return <LoadingState onRetry={fromHome.retry} />;
  return (
    <>
      <h1>{tp(locale, "wp.onb.title")}</h1>
      {/* U54: a list, not a landmark (it has no links); the current step is shown as well. */}
      <ol className="provider-steps" aria-label={tp(locale, "wp.onb.steps")}>
        {STEPS.map((item) => (
          <li key={item} aria-current={item === step ? "step" : undefined}>
            {tp(locale, STEP_TITLES[item])}
          </li>
        ))}
      </ol>
      <h2 ref={heading} tabIndex={-1}>
        <span className="provider-step-count">
          {tp(locale, "wp.onb.stepCount", { step: STEPS.indexOf(step) + 1, total: STEPS.length })}
        </span>{" "}
        {title}
      </h2>
      {step === "find" && (
        <FindStep
          form={find}
          onChange={setFind}
          onClaim={(candidate) => {
            setChosen(candidate);
            go("relationship");
          }}
          onCreate={(acknowledged) => {
            setBasics((current) => ({ ...current, name: current.name || find.name, acknowledged }));
            go("basics");
          }}
        />
      )}
      {step === "basics" && (
        <BasicsStep
          form={basics}
          onChange={setBasics}
          onBack={() => go("find")}
          onCreated={(created) => {
            setChosen(created);
            go("relationship");
          }}
          onClaim={(candidate) => {
            setChosen(candidate);
            go("relationship");
          }}
        />
      )}
      {step === "relationship" && business !== null && (
        <RelationshipStep
          business={business}
          onChange={() => {
            setChosen(null);
            go("find");
          }}
        />
      )}
    </>
  );
}

/** U34: a step whose state is gone (a reload, a shared link) is step 1. */
function stepOf(param: string | null, business: ChosenBusiness | null, find: FindForm): Step {
  if (param === "relationship" && business !== null) return "relationship";
  if (param === "basics" && find.name.trim() !== "") return "basics";
  return "find";
}

type FromHome =
  | { status: "none" }
  | { status: "reading"; retry: () => void }
  | { status: "found"; business: ChosenBusiness };

/**
 * `?business=` from home's "Start verification" (§30.1 item 7): honoured only for a business in
 * the caller's own list (API-40.1), which also gives step 3 its name; anything else is step 1.
 */
function useBusinessFromHome(businessId: string | null): FromHome {
  const { locale } = useProviderLocale();
  const [read, setRead] = useState<FromHome>({ status: "none" });
  const [reloads, setReloads] = useState(0);
  useEffect(() => {
    if (businessId === null) {
      setRead({ status: "none" });
      return;
    }
    setRead({ status: "reading", retry: () => setReloads((count) => count + 1) });
    let isCurrent = true;
    void readMyBusinesses().then((outcome) => {
      if (!isCurrent) return;
      const own =
        outcome.status === "found"
          ? outcome.value.find((item) => item.id === businessId)
          : undefined;
      if (own === undefined) setRead({ status: "none" });
      else {
        const name = locale === "kn" && own.nameKn !== null ? own.nameKn : own.name;
        setRead({ status: "found", business: { businessId: own.id, name } });
      }
    });
    return () => {
      isCurrent = false;
    };
  }, [businessId, locale, reloads]);
  return read;
}
