"use client";

import { useRef, useState } from "react";
import {
  GEOCODED_ADDRESS,
  lookUpAddress,
  OWNER_GPS,
  type BranchOutcome,
  type BranchRefusal,
  type ProviderBranch,
  type ShopLocationInput,
} from "@/lib/branches-api";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { isCloseEnough, takeShopFix, type ShopFix } from "@/lib/shop-fix";
import { useProviderLocale } from "../ProviderLocale";
import { addressTextOf, lookupKeyOf, questionOf, type AddressValues } from "./branch-form";
import { BranchRefusalLine } from "./BranchRefusalLine";
import type { BranchWrites } from "./useBranchWrites";

// A shop's point (ST-053 slice c1; design §33.3, §33.10 item 5; AC-c2, AC-c3, AC-c4): the phone's
// GPS, asked for only inside the tap (D029), or the address looked up (API-40.6a) and confirmed.
// The point lives in this state only and is dropped after the save; a save sends the address
// too, which the API needs either way (architect m3), and geocodes it again (m7, M4). Another
// person signing in remounts the page (`ProviderLocaleProvider`), so no fix outlives its person
// and the save's guard is always theirs (S-56).

type Props = {
  values: AddressValues;
  /** Shows the address's problems under its fields; whether there were none. */
  checkAddress: () => boolean;
  save: (location: ShopLocationInput) => Promise<BranchOutcome<ProviderBranch> | null>;
  writes: BranchWrites;
  saveLabel: ProviderCopyKey;
  /** Counts the page's reloads of the branch: one answers a refusal's "reload". */
  reloads: number;
  onReload: () => void;
};

/** A look-up's answer, for the address it was asked for. */
type Lookup = { question: string; confidence: number };

export function ShopLocation(props: Props) {
  const { locale } = useProviderLocale();
  const state = useShopLocation(props);
  const isBusy = props.writes.sending !== null || state.isLocating;
  const lookUpButton = useRef<HTMLButtonElement>(null);
  const isGpsRefused =
    state.problem === "wp.branch.gpsBlocked" || state.problem === "wp.branch.gpsFailed";
  return (
    <div className="shop-location">
      <p>{tp(locale, "wp.branch.gpsHint")}</p>
      <button type="button" disabled={isBusy} onClick={() => void state.locate()}>
        {tp(locale, "wp.branch.gps")}
      </button>
      <p role="status">{state.notice === null ? "" : tp(locale, state.notice, state.values)}</p>
      {state.problem !== null && <p role="alert">{tp(locale, state.problem)}</p>}
      {isGpsRefused && (
        <button type="button" onClick={() => lookUpButton.current?.focus()}>
          {tp(locale, "wp.branch.useAddress")}
        </button>
      )}
      <button
        ref={lookUpButton}
        type="button"
        disabled={isBusy}
        onClick={() => void state.lookUp()}
      >
        {tp(locale, props.writes.sending === "lookup" ? "wp.branch.lookingUp" : "wp.branch.lookUp")}
      </button>
      {state.lookupsLeft !== null && (
        <p>{tp(locale, "wp.branch.lookupsLeft", { count: state.lookupsLeft })}</p>
      )}
      <Confirmation lookup={state.confirmed} addressText={addressTextOf(props.values)} />
      <BranchRefusalLine refusal={state.refusal} onReload={props.onReload} />
      <button type="button" disabled={isBusy} onClick={() => void state.saveLocation()}>
        {tp(locale, props.saveLabel)}
      </button>
    </div>
  );
}

/** "Confirm your shop location", or why this address can't be saved by itself (confidence 0). */
function Confirmation({ lookup, addressText }: { lookup: Lookup | null; addressText: string }) {
  const { locale } = useProviderLocale();
  if (lookup === null) return null;
  if (lookup.confidence <= 0) return <p role="alert">{tp(locale, "wp.branch.tooRough")}</p>;
  return (
    <div>
      <h3>{tp(locale, "wp.branch.confirmTitle")}</h3>
      <p>{tp(locale, "wp.branch.confirmBody", { address: addressText })}</p>
    </div>
  );
}

function useShopLocation(props: Props) {
  const [heldFix, setHeldFix] = useState<ShopFix | null>(null);
  const [lookup, setLookup] = useState<Lookup | null>(null);
  const [lookupsLeft, setLookupsLeft] = useState<number | null>(null);
  const [notice, setNotice] = useState<ProviderCopyKey | null>(null);
  const [problem, setProblem] = useState<ProviderCopyKey | null>(null);
  const [refusal, setRefusal] = useState<BranchRefusal | null>(null);
  const [isLocating, setIsLocating] = useState(false);
  const [seenReloads, setSeenReloads] = useState(props.reloads);
  // React's "state from the previous render", as the page's sections do.
  if (seenReloads !== props.reloads) {
    setSeenReloads(props.reloads);
    setRefusal(null);
  }
  // A second tap while a fix is on its way does nothing (architect m6).
  const isFixPending = useRef(false);
  const question = lookupKeyOf(props.values);
  // A look-up holds only for the address it was asked about.
  const confirmed = lookup?.question === question ? lookup : null;

  const start = () => {
    setNotice(null);
    setProblem(null);
    setRefusal(null);
  };

  const locate = async () => {
    if (isFixPending.current) return;
    isFixPending.current = true;
    start();
    setHeldFix(null);
    setIsLocating(true);
    setNotice("wp.branch.gpsWaiting");
    const outcome = await takeShopFix();
    // A fix after the page went (a sign-out, another person or branch) goes with its state.
    isFixPending.current = false;
    setIsLocating(false);
    setNotice(null);
    if (outcome.status !== "fixed") {
      setProblem(outcome.status === "blocked" ? "wp.branch.gpsBlocked" : "wp.branch.gpsFailed");
      return;
    }
    if (!isCloseEnough(outcome.fix)) {
      setProblem("wp.branch.gpsTooFar");
      return;
    }
    setHeldFix(outcome.fix);
    setNotice("wp.branch.gpsAccuracy");
  };

  const lookUp = async () => {
    start();
    if (!props.checkAddress()) return;
    const asked = question;
    const outcome = await props.writes.run("lookup", (guard) =>
      lookUpAddress(questionOf(props.values), guard),
    );
    if (outcome === null) return;
    if (outcome.status !== "found") {
      setRefusal(outcome);
      return;
    }
    setLookupsLeft(outcome.value.lookupsLeft);
    setLookup({ question: asked, confidence: outcome.value.confidence });
  };

  const saveLocation = async () => {
    start();
    if (!props.checkAddress()) return;
    const chosen = chosenLocation(heldFix, confirmed, addressTextOf(props.values));
    if (chosen === null) {
      setProblem("wp.branch.needsLocation");
      return;
    }
    const outcome = await props.save(chosen);
    if (outcome === null) return;
    if (outcome.status !== "found") {
      setRefusal(outcome);
      return;
    }
    // The point goes once it is saved (Q4); every save checks the address too (M4).
    setHeldFix(null);
    setLookup(null);
    setLookupsLeft((left) => (left === null ? null : Math.max(0, left - 1)));
  };

  const values = { m: heldFix?.accuracyM ?? 0 };
  return {
    ...{ notice, problem, refusal, lookupsLeft, confirmed, isLocating, values },
    ...{ locate, lookUp, saveLocation },
  };
}

/** The GPS fix if there is one, else a confirmed address; null when neither can be saved. */
function chosenLocation(
  heldFix: ShopFix | null,
  confirmed: Lookup | null,
  addressText: string,
): ShopLocationInput | null {
  if (heldFix !== null) {
    const { lat, lon, accuracyM } = heldFix;
    return { source: OWNER_GPS, addressText, lat, lon, accuracyM };
  }
  if (confirmed === null || confirmed.confidence <= 0) return null;
  return { source: GEOCODED_ADDRESS, addressText };
}
