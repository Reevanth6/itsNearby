"use client";

import { useId } from "react";
import { setContacts, type ContactsAnswer } from "@/lib/branch-settings-api";
import { tp } from "@/lib/copy-provider";
import { useProviderLocale } from "../ProviderLocale";
import {
  contactProblems,
  contactsOf,
  contactValuesOf,
  isSameContacts,
  MAX_PHONES,
  phoneField,
  withEmail,
  withoutPhone,
  withPhoneAdded,
  unmatchedWhatsAppOf,
  type ContactValues,
} from "./branch-settings-form";
import { BranchRefusalLine } from "./BranchRefusalLine";
import { SectionForm, type SectionProps } from "./BranchSections";
import { TextInput } from "./TextInput";
import { useBranchSection } from "./useBranchSection";

// A branch's contacts (ST-053 slice c2; AC-c7; design §33.3; API-40.9): one to three phones with
// one customers call first, WhatsApp as one of them, and an email that customers see only when
// the owner ticks it (ST-041 S-5); a changed address is unticked again (S-59).

export function ContactsSection(props: SectionProps) {
  const { locale } = useProviderLocale();
  const section = useBranchSection<ContactValues, ContactsAnswer>({
    ...props,
    section: "contacts",
    saved: contactValuesOf(props.branch),
    isSame: isSameContacts,
    problemsOf: (typed) => contactProblems(typed, locale),
    onSaved: (answer) => props.amend({ contacts: answer.contacts, version: answer.version }),
  });
  const { values } = section;
  const save = () => {
    if (!section.check()) return;
    const contacts = contactsOf(values);
    void section.send((guard) => setContacts(props.current(), contacts, guard));
  };
  const isDisabled = section.isSending;
  const unmatched = unmatchedWhatsAppOf(props.branch);
  const unmatchedId = useId();
  return (
    <SectionForm id="branch-contacts" title="wp.contacts.title" section={section} onSave={save}>
      <p>{tp(locale, "wp.contacts.hint")}</p>
      <PhoneList
        values={values}
        problems={section.problems}
        isDisabled={isDisabled}
        onChange={section.change}
      />
      <WhatsAppChoice
        values={values}
        isDisabled={isDisabled}
        describedBy={unmatched === null ? undefined : unmatchedId}
        onChange={section.change}
      />
      <UnmatchedWhatsApp id={unmatchedId} number={unmatched} />
      <TextInput
        label="wp.contacts.email"
        value={values.email}
        problem={section.problems.email}
        isDisabled={isDisabled}
        inputMode="email"
        onChange={(email) => section.change(withEmail(values, email))}
      />
      <label>
        <input
          type="checkbox"
          checked={values.isEmailPublic}
          disabled={isDisabled || values.email.trim() === ""}
          onChange={(event) => section.change({ ...values, isEmailPublic: event.target.checked })}
        />
        {tp(locale, "wp.contacts.emailPublic")}
      </label>
      <BranchRefusalLine refusal={section.refusal} onReload={props.onReload} />
    </SectionForm>
  );
}

type PartProps = {
  values: ContactValues;
  isDisabled: boolean;
  onChange: (next: ContactValues) => void;
};

/** Each phone with "Remove" (while there are two or more), which one is first, and "Add". */
function PhoneList(props: PartProps & { problems: Partial<Record<string, string>> }) {
  const { locale } = useProviderLocale();
  const { values, isDisabled, onChange } = props;
  const name = useId();
  const typed = (index: number, phone: string) =>
    onChange({
      ...values,
      phones: values.phones.map((at, place) => (place === index ? phone : at)),
    });
  return (
    <>
      {values.phones.map((phone, index) => (
        // The phones have no ids of their own; their places are what the primary choice names.
        <div key={index}>
          <TextInput
            label="wp.contacts.phone"
            labelValues={{ number: index + 1 }}
            hint={tp(locale, "wp.contacts.phoneHint")}
            value={phone}
            problem={props.problems[phoneField(index)]}
            isDisabled={isDisabled}
            inputMode="tel"
            onChange={(next) => typed(index, next)}
          />
          {values.phones.length > 1 && (
            <button
              type="button"
              disabled={isDisabled}
              onClick={() => onChange(withoutPhone(values, index))}
            >
              {tp(locale, "wp.contacts.removePhone", { number: index + 1 })}
            </button>
          )}
        </div>
      ))}
      {values.phones.length > 1 && (
        <fieldset>
          <legend>{tp(locale, "wp.contacts.primaryLegend")}</legend>
          {values.phones.map((phone, index) => (
            <label key={index}>
              <input
                type="radio"
                name={name}
                checked={values.primaryPhone === index}
                disabled={isDisabled}
                onChange={() => onChange({ ...values, primaryPhone: index })}
              />
              {phone.trim() === "" ? tp(locale, "wp.contacts.phone", { number: index + 1 }) : phone}
            </label>
          ))}
        </fieldset>
      )}
      {values.phones.length < MAX_PHONES && (
        <button
          type="button"
          disabled={isDisabled}
          onClick={() => onChange(withPhoneAdded(values))}
        >
          {tp(locale, "wp.contacts.addPhone")}
        </button>
      )}
    </>
  );
}

/**
 * The saved WhatsApp number the choice can't hold, said before a save removes it; the choice is
 * described by it, so a screen reader says it there (WCAG 1.3.1).
 */
function UnmatchedWhatsApp({ id, number }: { id: string; number: string | null }) {
  const { locale } = useProviderLocale();
  if (number === null) return null;
  return <p id={id}>{tp(locale, "wp.contacts.whatsAppUnmatched", { number })}</p>;
}

/** WhatsApp as one of the phones, or none (API-40.9: it must be one of them). */
function WhatsAppChoice(props: PartProps & { describedBy: string | undefined }) {
  const { values, isDisabled, onChange } = props;
  const { locale } = useProviderLocale();
  const id = useId();
  return (
    <div className="field">
      <label htmlFor={id}>{tp(locale, "wp.contacts.whatsApp")}</label>
      <select
        id={id}
        value={values.whatsApp === null ? "" : String(values.whatsApp)}
        disabled={isDisabled}
        aria-describedby={props.describedBy}
        onChange={(event) =>
          onChange({
            ...values,
            whatsApp: event.target.value === "" ? null : Number(event.target.value),
          })
        }
      >
        <option value="">{tp(locale, "wp.contacts.whatsAppNone")}</option>
        {values.phones.map((phone, index) => (
          <option key={index} value={String(index)}>
            {phone.trim() === "" ? tp(locale, "wp.contacts.phone", { number: index + 1 }) : phone}
          </option>
        ))}
      </select>
    </div>
  );
}
