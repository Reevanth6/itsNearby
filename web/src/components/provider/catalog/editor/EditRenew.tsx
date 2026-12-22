"use client";

import { tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import type { StartFocus } from "../offer-notice";
import { renewStepsOf, type Model } from "./edit-model";
import { focusElement, focusInput } from "./ErrorSummary";
import { kindOf, priceFieldsOf } from "./offer-draft";
import { fieldIdOf } from "./offer-errors";
import type { OfferEdit } from "./useOfferEdit";

// Renewing an ended offer, and where the list's "Change price" and "Renew" open the editor
// (ST-053 slice e3b; design §43.11; D-E3-10, E3-UX7, E3-UX9, S-104). The box names the three steps,
// each with its state in words; it is static, and the page's status region says each result.

export const RENEW_TITLE_ID = "edit-renew-title";

type Props = { locale: Locale; edit: OfferEdit; model: Model; canPublish: boolean };

/** E3-UX7 b to e: "To show it to customers again", for an EXPIRED offer that can be changed. */
export function RenewBox(props: Props) {
  const { locale, edit, model } = props;
  const steps = renewStepsOf(model, edit.validity.firstDay, edit.confirmedParts);
  if (steps === null) return null;
  const done = (isDone: boolean) => isDone && <> {tp(locale, "wp.offer.edit.renew.done")}</>;
  return (
    <section className="notice" aria-labelledby={RENEW_TITLE_ID}>
      <h2 id={RENEW_TITLE_ID} tabIndex={-1}>
        {tp(locale, "wp.offer.edit.renew.title")}
      </h2>
      <ol>
        <li>
          {tp(locale, "wp.offer.edit.renew.step1")}
          {done(steps.hasDate)}{" "}
          <button type="button" onClick={() => focusInput(fieldIdOf("validUntil"))}>
            {tp(locale, "wp.offer.edit.renew.toDate")}
          </button>
        </li>
        <li>
          {tp(locale, "wp.offer.edit.renew.step2")}
          {done(steps.hasPrice)}{" "}
          <button type="button" onClick={() => focusPrice(model)}>
            {tp(locale, "wp.offer.edit.renew.toPrice")}
          </button>
        </li>
        <li>
          {tp(
            locale,
            props.canPublish ? "wp.offer.edit.renew.step3" : "wp.offer.edit.renew.step3Draft",
          )}
        </li>
      </ol>
    </section>
  );
}

/**
 * E3-UX9: the amount when the price type takes one, else the price type chosen, or its first
 * choice when none is (a fieldset can't take focus), scrolled to the centre as `focusInput` does.
 */
export function focusPrice(model: Model) {
  const { draft, base } = model;
  if (priceFieldsOf(draft.priceType, kindOf(base.category, draft)).amount)
    return focusInput(fieldIdOf("priceAmount"));
  const name = fieldIdOf("priceType");
  // E3b-UX-m4: a price type cleared (D-E3-1) has none checked, so its first choice.
  const checked = document.querySelector<HTMLInputElement>(`input[name="${name}"]:checked`);
  focusElement(checked ?? document.querySelector<HTMLInputElement>(`input[name="${name}"]`));
}

/**
 * Where the list sent the editor (S-104): the price, or an ended offer's renew box. An offer no
 * longer EXPIRED draws no box, so "Renew" then starts nowhere.
 */
export function focusStart(start: StartFocus, model: Model) {
  if (start === "price") return focusPrice(model);
  document.getElementById(RENEW_TITLE_ID)?.focus();
}
