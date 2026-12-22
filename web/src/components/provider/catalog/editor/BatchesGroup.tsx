"use client";

import { useEffect, useRef, useState } from "react";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import { dayName } from "@/lib/hours-text";
import { Group, idsOf, SelectField, TextField, type FieldFrame } from "./fields";
import type { PartProps } from "./form-parts";
import { AGE_GROUPS, BATCH_DAYS, isoDayOf, LEVELS, MAX_BATCHES } from "./offer-batches";
import { EMPTY_BATCH, takesBatches, type BatchDraft } from "./offer-draft";
import { batchInputId } from "./offer-errors";

// Class batches (ST-053 slice e2; 08 G-3, AC-e8; design §41.10, E2-UX11): information only, no
// seat or booking (INV-01). A fieldset per batch; day names from Intl; focus goes to a batch just
// added, and to "Add a batch" after a removal, which is said in the status line.

export function BatchesGroup(props: PartProps) {
  const { locale, category, kind, draft, update } = props;
  // `count`: each removal is a new line, so a second "Batch 1 removed." is announced too (B9).
  const [said, setSaid] = useState<{ n: number; count: number } | null>(null);
  const [focusTarget, setFocusTarget] = useState<{ id: string } | null>(null);
  const addButton = useRef<HTMLButtonElement>(null);
  useEffect(() => {
    if (focusTarget === null) return;
    const target = document.getElementById(focusTarget.id) ?? addButton.current;
    target?.focus();
  }, [focusTarget]);
  if (!takesBatches(category, kind)) return null;

  const { batches } = draft;
  const change = (index: number, next: Partial<BatchDraft>) =>
    update({ batches: batches.map((batch, at) => (at === index ? { ...batch, ...next } : batch)) });
  const add = () => {
    update({ batches: [...batches, EMPTY_BATCH] });
    setSaid(null);
    setFocusTarget({ id: batchInputId(batches.length, "days") });
  };
  const remove = (index: number) => {
    update({ batches: batches.filter((_, at) => at !== index) });
    setSaid((last) => ({ n: index + 1, count: (last?.count ?? 0) + 1 }));
    setFocusTarget({ id: "" });
  };
  const isFull = batches.length >= MAX_BATCHES;
  return (
    <Group legend={tp(locale, "wp.offer.batches.legend")} header={props.edit?.headerOf("batches")}>
      <p className="offer-hint">{tp(locale, "wp.offer.batches.info")}</p>
      {batches.map((batch, index) => (
        <Batch
          key={index}
          index={index}
          batch={batch}
          parts={props}
          change={change}
          remove={remove}
        />
      ))}
      <p role="status">
        {said !== null && (
          <span key={said.count}>{tp(locale, "wp.offer.batch.removed", { n: said.n })}</span>
        )}
      </p>
      {isFull ? (
        <p>{tp(locale, "wp.offer.batches.full", { max: MAX_BATCHES })}</p>
      ) : (
        <button ref={addButton} type="button" disabled={props.isLocked} onClick={add}>
          {tp(locale, "wp.offer.batch.add")}
        </button>
      )}
    </Group>
  );
}

type BatchProps = {
  index: number;
  batch: BatchDraft;
  parts: PartProps;
  change: (index: number, next: Partial<BatchDraft>) => void;
  remove: (index: number) => void;
};

function Batch({ index, batch, parts, change, remove }: BatchProps) {
  const { locale, isLocked } = parts;
  const n = index + 1;
  const frame = (part: string, label: ProviderCopyKey): FieldFrame => ({
    id: batchInputId(index, part),
    locale,
    label: tp(locale, label),
    problem: parts.problems.get(`batches[${index}].${part}`) ?? null,
    isLocked,
    alsoDescribedBy: parts.edit?.describedByOf("batches"),
  });
  return (
    <fieldset className="offer-batch">
      <legend>{tp(locale, "wp.offer.batch.legend", { n })}</legend>
      <Days index={index} batch={batch} parts={parts} change={change} />
      <Time
        frame={frame("startTime", "wp.offer.batch.start")}
        value={batch.startTime}
        onChange={(startTime) => change(index, { startTime })}
      />
      <Time
        frame={frame("endTime", "wp.offer.batch.end")}
        value={batch.endTime}
        onChange={(endTime) => change(index, { endTime })}
      />
      <SelectField
        {...frame("ageGroup", "wp.offer.batch.ageGroup")}
        options={AGE_GROUPS.map((value) => ({ value, label: tp(locale, `wp.offer.age.${value}`) }))}
        empty={tp(locale, "wp.offer.attr.notSaid")}
        value={batch.ageGroup}
        onChange={(ageGroup) => change(index, { ageGroup })}
      />
      <SelectField
        {...frame("level", "wp.offer.batch.level")}
        options={LEVELS.map((value) => ({ value, label: tp(locale, `wp.offer.level.${value}`) }))}
        empty={tp(locale, "wp.offer.attr.notSaid")}
        value={batch.level}
        onChange={(level) => change(index, { level })}
      />
      <TextField
        {...frame("note", "wp.offer.batch.note")}
        hint={tp(locale, "wp.offer.batch.noteHint")}
        value={batch.note}
        onChange={(note) => change(index, { note })}
      />
      <button type="button" disabled={isLocked} onClick={() => remove(index)}>
        {tp(locale, "wp.offer.batch.remove", { n })}
      </button>
    </fieldset>
  );
}

function Days({ index, batch, parts, change }: Omit<BatchProps, "remove">) {
  const { locale, isLocked } = parts;
  const id = batchInputId(index, "days");
  const problem = parts.problems.get(`batches[${index}].days`) ?? null;
  const described = idsOf(
    problem === null ? undefined : `${id}-error`,
    parts.edit?.describedByOf("batches"),
  );
  const toggle = (day: string, isOn: boolean) =>
    change(index, {
      days: BATCH_DAYS.filter((code) => (code === day ? isOn : batch.days.includes(code))),
    });
  return (
    <fieldset className="offer-days" aria-describedby={described}>
      <legend>
        {tp(locale, "wp.offer.batch.days")}{" "}
        <span className="offer-required">({tp(locale, "wp.offer.field.required")})</span>
      </legend>
      {BATCH_DAYS.map((day, at) => (
        <label key={day}>
          <input
            id={at === 0 ? id : undefined}
            type="checkbox"
            checked={batch.days.includes(day)}
            aria-describedby={described}
            disabled={isLocked}
            onChange={(event) => toggle(day, event.target.checked)}
          />
          {dayName(locale, isoDayOf(day))}
        </label>
      ))}
      {problem !== null && (
        <span id={`${id}-error`} className="offer-problem">
          {problem}
        </span>
      )}
    </fieldset>
  );
}

function Time(props: { frame: FieldFrame; value: string; onChange: (value: string) => void }) {
  const { frame } = props;
  return (
    <p className="offer-field">
      <label htmlFor={frame.id}>
        {frame.label}{" "}
        <span className="offer-required">({tp(frame.locale, "wp.offer.field.required")})</span>
      </label>
      <input
        id={frame.id}
        type="time"
        value={props.value}
        disabled={frame.isLocked}
        aria-invalid={frame.problem !== null}
        aria-describedby={idsOf(
          frame.problem === null ? undefined : `${frame.id}-error`,
          frame.alsoDescribedBy,
        )}
        onChange={(event) => props.onChange(event.target.value)}
      />
      {frame.problem !== null && (
        <span id={`${frame.id}-error`} className="offer-problem">
          {frame.problem}
        </span>
      )}
    </p>
  );
}
