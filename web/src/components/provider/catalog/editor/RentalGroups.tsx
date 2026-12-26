"use client";

import { BRAND_NAME } from "@/lib/brand";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { RENTAL_PAPERS, RENTAL_TERMS, rentPeriodsOf, type RentPeriod } from "@/lib/rental";
import { isStayCategory } from "@/lib/stay";
import { CheckField, Group, RadioGroup, SelectField, TextField } from "./fields";
import { frameOf, type PartProps } from "./form-parts";
import { attributeInputId } from "./offer-errors";
import { Preview } from "./PriceGroup";
import { asksWhoStays } from "./StayGroups";
import "./rental.css";

// A rental's own groups (ST-110; design Docs/design/ST-110-rental-offers.md §3; DEC-085), in a
// category that defines the terms. The rent is the offer's price with a period as its unit; the
// terms are its attributes. While creating, the shortest rental and the deposit sit with the rent;
// while editing, with the service details, whose stamp confirms them.

type TermName = keyof typeof RENTAL_TERMS;

export function RentGroup(props: PartProps) {
  const { locale, draft, update } = props;
  const isCreating = props.edit === undefined;
  return (
    <Group
      legend={tp(locale, asksWhoStays(props) ? "wp.stay.rent" : "wp.rental.legend")}
      header={props.edit?.headerOf("price")}
    >
      <div className="rent-periods">
        <RadioGroup
          {...frameOf(props, "priceUnit", "wp.rental.per", { isRequired: true })}
          options={rentPeriodsOf(props.category).map((period) => ({
            value: period,
            label: tp(locale, `wp.rental.per.${period}`),
          }))}
          value={draft.unit}
          onChange={(period) =>
            // Both languages' pages say the period, so the owner types neither.
            update({ unit: period, unitKn: tp("kn", `wp.rental.per.${period as RentPeriod}`) })
          }
        />
      </div>
      <TextField
        {...frameOf(props, "priceAmount", "wp.rental.amount", {
          hint: "wp.offer.price.amountHint",
          isRequired: true,
        })}
        value={draft.amount}
        onChange={(value) => update({ amount: value })}
        inputMode="decimal"
      />
      <CheckField
        {...frameOf(props, "priceType", "wp.rental.isLowest")}
        isChecked={draft.priceType === "STARTING_AT"}
        onChange={(isLowest) => update({ priceType: isLowest ? "STARTING_AT" : "FIXED" })}
      />
      {isCreating && <Terms {...props} />}
      <Preview {...props} />
      {isCreating && <p className="offer-hint">{tp(locale, "wp.offer.price.confirms")}</p>}
    </Group>
  );
}

/** On edit only: the shortest rental and the deposit, under the stamp of the service's details. */
export function RentalTermsGroup(props: PartProps) {
  const legend = isStayCategory(props.category) ? "wp.stay.terms" : "wp.rental.terms";
  return (
    <Group legend={tp(props.locale, legend)} header={props.edit?.headerOf("details")}>
      <Terms {...props} />
    </Group>
  );
}

function Terms(props: PartProps) {
  const { locale, category } = props;
  const periods = category.attributes.flatMap(({ key, choices }) =>
    key === RENTAL_TERMS.minimumPeriod ? choices : [],
  );
  return (
    <>
      <div className="shortest-rental">
        <TextField
          {...termOf(
            props,
            "minimum",
            isStayCategory(category) ? "wp.stay.minimum" : "wp.rental.minimum",
          )}
          {...valueOf(props, "minimum")}
          inputMode="numeric"
        />
        <SelectField
          {...termOf(props, "minimumPeriod", "wp.rental.minimumPeriod")}
          {...valueOf(props, "minimumPeriod")}
          options={periods.map(({ value, label }) => ({
            value,
            label: label ?? value,
          }))}
          empty={tp(locale, "wp.rental.minimumPeriod.choose")}
        />
      </div>
      <TextField
        {...termOf(props, "deposit", "wp.rental.deposit")}
        hint={tp(locale, "wp.rental.depositHint", { brand: BRAND_NAME })}
        {...valueOf(props, "deposit")}
      />
    </>
  );
}

export function BringGroup(props: PartProps) {
  const { locale, category } = props;
  const isAsked = (key: string) => category.attributes.some((attribute) => attribute.key === key);
  return (
    <Group
      legend={tp(locale, isStayCategory(category) ? "wp.stay.bring" : "wp.rental.bringLegend")}
    >
      {/* A PG asks for no driving licence. */}
      {RENTAL_PAPERS.filter((paper) => isAsked(RENTAL_TERMS[paper])).map((paper) => {
        const { value, onChange } = valueOf(props, paper);
        return (
          <CheckField
            key={paper}
            {...termOf(props, paper, `wp.rental.${paper}`)}
            isChecked={value === "true"}
            // Unticked is "not said", so nothing is stored for it.
            onChange={(isChecked) => onChange(isChecked ? "true" : "")}
          />
        );
      })}
      <TextField
        {...termOf(props, "bring", "wp.rental.bring")}
        hint={tp(locale, "wp.offer.attr.textHint")}
        {...valueOf(props, "bring")}
      />
    </Group>
  );
}

/** A term's frame: its input's id is by its place in the category, as every detail's (S-90). */
function termOf(props: PartProps, name: TermName, label: ProviderCopyKey) {
  const key = RENTAL_TERMS[name];
  const index = props.category.attributes.findIndex((attribute) => attribute.key === key);
  return frameOf(props, `attributes.${key}`, label, { id: attributeInputId(index) });
}

function valueOf({ draft, update }: PartProps, name: TermName) {
  const key = RENTAL_TERMS[name];
  return {
    value: draft.attributes.get(key) ?? "",
    onChange: (next: string) => update({ attributes: new Map([...draft.attributes, [key, next]]) }),
  };
}
