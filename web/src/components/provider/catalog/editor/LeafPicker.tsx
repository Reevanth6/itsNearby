"use client";

import { useEffect, useId, useMemo, useRef, useState } from "react";
import { getClusters, MAX_CATEGORY_QUERY_LENGTH } from "@/lib/api";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import {
  clusterNamesOf,
  pickerRowsOf,
  readOwnCategories,
  type OwnCategories,
  type PickerRow,
} from "./own-categories";
import { useProviderLocale } from "../../ProviderLocale";
import { useCategories } from "../../use-categories";
import { Titled } from "../Titled";

// The offer's category (ST-053 slice e2; design §41.10 "The picker", D-E2-2, E2-UX1): the
// business's own categories first, then a search of the others with each row's cluster. A row with
// children opens them; a leaf is chosen. Taxonomy names are drawn in their own <bdi> (S-87), and
// every row is shape-checked before it is drawn (S-99). Focus never falls to the page when a
// button it was on goes away (E2-UX-B3).

type Props = {
  ownCategoryIds: readonly string[];
  /** The chosen category's path, from its `ancestors` (null: none chosen yet). */
  chosenPath: readonly string[] | null;
  error: string | null;
  isLocked: boolean;
  onChoose: (row: PickerRow) => void;
};

export const CATEGORY_FIELD_ID = "offer-newItem-categoryId";
const YOURS_ID = "offer-picker-yours";
const SEARCH_ID = "offer-picker-search";

/** Where focus goes once the picker has drawn what a press asked for. */
type FocusTo = "opened" | "top" | "chosen";

export function LeafPicker({ ownCategoryIds, chosenPath, error, isLocked, onChoose }: Props) {
  const { locale } = useProviderLocale();
  const id = useId();
  const [isOpen, setIsOpen] = useState(chosenPath === null);
  const [trail, setTrail] = useState<PickerRow[]>([]);
  const heading = useRef<HTMLParagraphElement>(null);
  const chosenLine = useRef<HTMLParagraphElement>(null);
  const [focusTo, setFocusTo] = useState<{ to: FocusTo } | null>(null);
  const ownRead = useOwnCategories(ownCategoryIds, locale);
  useEffect(() => {
    if (focusTo === null) return;
    if (focusTo.to === "opened") heading.current?.focus();
    if (focusTo.to === "top")
      (document.getElementById(YOURS_ID) ?? document.getElementById(SEARCH_ID))?.focus();
    // The chosen line comes with the category's read; until then the fieldset holds focus.
    if (focusTo.to === "chosen" && chosenLine.current !== null) {
      chosenLine.current.focus();
      setFocusTo(null);
    }
  }, [focusTo, chosenPath]);

  const choose = (row: PickerRow) => {
    document.getElementById(CATEGORY_FIELD_ID)?.focus();
    setIsOpen(false);
    setTrail([]);
    setFocusTo({ to: "chosen" });
    onChoose(row);
  };
  const open = (row: PickerRow) => {
    setTrail((current) => [...current, row]);
    setFocusTo({ to: "opened" });
  };
  const back = () => {
    setTrail((current) => current.slice(0, -1));
    setFocusTo({ to: trail.length > 1 ? "opened" : "top" });
  };
  const change = () => {
    setIsOpen(true);
    setFocusTo({ to: "top" });
  };
  const rowActions = { locale, isLocked, choose, open };
  // A chosen category that then reads as gone leaves nothing chosen: the rows show again.
  const isPicking = isOpen || chosenPath === null;

  return (
    <fieldset
      className="offer-group"
      id={CATEGORY_FIELD_ID}
      tabIndex={-1}
      aria-describedby={`${id}-hint${error === null ? "" : ` ${id}-error`}`}
    >
      <legend>{tp(locale, "wp.offer.category.legend")}</legend>
      <p id={`${id}-hint`}>{tp(locale, "wp.offer.category.hint")}</p>
      {error !== null && (
        <p id={`${id}-error`} className="offer-problem">
          {error}
        </p>
      )}
      {chosenPath !== null && (
        <p ref={chosenLine} tabIndex={-1}>
          <Named
            locale={locale}
            copy="wp.offer.category.chosen"
            place="path"
            name={chosenPath.join(" › ")}
          />
        </p>
      )}
      {!isPicking && (
        <button type="button" disabled={isLocked} onClick={change}>
          {tp(locale, "wp.offer.category.change")}
        </button>
      )}
      {isPicking && trail.length > 0 && (
        <Opened trail={trail} heading={heading} back={back} actions={rowActions} />
      )}
      {isPicking && trail.length === 0 && (
        <>
          <OwnSection read={ownRead} actions={rowActions} />
          <SearchSection actions={rowActions} />
        </>
      )}
    </fieldset>
  );
}

type RowActions = {
  locale: Locale;
  isLocked: boolean;
  choose: (row: PickerRow) => void;
  open: (row: PickerRow) => void;
};

/** A provider-facing sentence with a Taxonomy text in it, the text in its own <bdi>. */
function Named(props: { locale: Locale; copy: ProviderCopyKey; place: string; name: string }) {
  const text = tp(props.locale, props.copy, { [props.place]: "{title}" });
  return <Titled text={text} name={{ text: props.name, lang: undefined }} />;
}

function Rows({
  rows,
  clusters,
  actions,
}: {
  rows: readonly PickerRow[];
  clusters?: ReadonlyMap<string, string>;
  actions: RowActions;
}) {
  const { locale, isLocked } = actions;
  const id = useId();
  return (
    <ul className="offer-picker-rows">
      {rows.map((row, index) => {
        const cluster = row.cluster === null ? undefined : clusters?.get(row.cluster);
        // Two rows of one name differ by their cluster, so it describes the button (E2-UX-B5);
        // the id is the row's place, never its Taxonomy id (S-90).
        const clusterId = `${id}-cluster-${index}`;
        return (
          <li key={row.id}>
            <button
              type="button"
              disabled={isLocked}
              aria-describedby={cluster === undefined ? undefined : clusterId}
              onClick={() => (row.hasChildren ? actions.open(row) : actions.choose(row))}
            >
              <Named
                locale={locale}
                copy={row.hasChildren ? "wp.offer.category.open" : "wp.offer.category.choose"}
                place="category"
                name={row.name}
              />
            </button>
            {cluster !== undefined && (
              <>
                {" "}
                <bdi id={clusterId} className="offer-picker-cluster">
                  {cluster}
                </bdi>
              </>
            )}
          </li>
        );
      })}
    </ul>
  );
}

function Opened(props: {
  trail: readonly PickerRow[];
  heading: React.RefObject<HTMLParagraphElement | null>;
  back: () => void;
  actions: RowActions;
}) {
  const { locale, isLocked } = props.actions;
  const parent = props.trail[props.trail.length - 1] as PickerRow;
  const above = props.trail.length > 1 ? props.trail[props.trail.length - 2] : undefined;
  const filter = useMemo(() => ({ parentId: parent.id }), [parent.id]);
  const { found, retry } = useCategories(locale, filter);
  return (
    <>
      <p ref={props.heading} tabIndex={-1}>
        <Named
          locale={locale}
          copy="wp.offer.category.parent"
          place="category"
          name={parent.name}
        />
      </p>
      <button type="button" disabled={isLocked} onClick={props.back}>
        {above === undefined ? (
          tp(locale, "wp.offer.category.top")
        ) : (
          <Named locale={locale} copy="wp.offer.category.up" place="category" name={above.name} />
        )}
      </button>
      <Answer found={found} retry={retry} locale={locale}>
        {(rows) => <Rows rows={rows} actions={props.actions} />}
      </Answer>
    </>
  );
}

/** The business's own categories, read once for the picker's life (not again at each Change). */
function useOwnCategories(ids: readonly string[], locale: Locale) {
  const [attempt, setAttempt] = useState(0);
  const [own, setOwn] = useState<OwnCategories | null>(null);
  const key = ids.join(",");
  useEffect(() => {
    let isCurrent = true;
    setOwn(null);
    void readOwnCategories(key === "" ? [] : key.split(","), locale).then((answer) => {
      if (isCurrent) setOwn(answer);
    });
    return () => {
      isCurrent = false;
    };
  }, [key, locale, attempt]);
  return { own, retry: () => setAttempt((count) => count + 1) };
}

type OwnRead = ReturnType<typeof useOwnCategories>;

function OwnSection({ read, actions }: { read: OwnRead; actions: RowActions }) {
  const { locale } = actions;
  const { own } = read;
  if (own?.status === "found" && own.rows.length === 0) return null;
  return (
    <section aria-labelledby={YOURS_ID}>
      <h2 id={YOURS_ID} tabIndex={-1}>
        {tp(locale, "wp.offer.category.yours")}
      </h2>
      {own === null && <div aria-busy="true" className="provider-skeleton" />}
      {own?.status === "found" && <Rows rows={own.rows} actions={actions} />}
      {own?.status === "unavailable" && <Failed locale={locale} retry={read.retry} />}
    </section>
  );
}

function SearchSection({ actions }: { actions: RowActions }) {
  const { locale, isLocked } = actions;
  const id = useId();
  const [query, setQuery] = useState("");
  const [search, setSearch] = useState<{ q: string } | null>(null);
  const { found, retry } = useCategories(locale, search);
  const clusters = useClusterNames(locale);
  const find = () => setSearch(query.trim() === "" ? null : { q: query.trim() });
  const isNone =
    search !== null && found !== null && "value" in found && pickerRowsOf(found.value).length === 0;
  return (
    <section aria-labelledby={`${id}-others`}>
      <h2 id={`${id}-others`}>{tp(locale, "wp.offer.category.others")}</h2>
      <p>
        <label htmlFor={SEARCH_ID}>{tp(locale, "wp.offer.category.search")}</label>
        <input
          id={SEARCH_ID}
          type="search"
          dir="auto"
          value={query}
          maxLength={MAX_CATEGORY_QUERY_LENGTH}
          disabled={isLocked}
          onChange={(event) => setQuery(event.target.value)}
          onKeyDown={(event) => {
            // Enter searches here instead of saving the whole form.
            if (event.key === "Enter") {
              event.preventDefault();
              find();
            }
          }}
        />
        <button type="button" disabled={isLocked} onClick={find}>
          {tp(locale, "wp.offer.category.find")}
        </button>
      </p>
      {/* There before a search, so "No categories match" is announced (E2-UX-B2). */}
      <p role="status">{isNone ? tp(locale, "wp.offer.category.none") : ""}</p>
      {search !== null && (
        <Answer found={found} retry={retry} locale={locale} isNoneSaid>
          {(rows) => <Rows rows={rows} clusters={clusters} actions={actions} />}
        </Answer>
      )}
    </section>
  );
}

function Answer(props: {
  found: { status: "found"; value: readonly unknown[] } | { status: string } | null;
  retry: () => void;
  locale: Locale;
  /** The section says "none" in its own status region. */
  isNoneSaid?: boolean;
  children: (rows: readonly PickerRow[]) => React.ReactNode;
}) {
  const { found, locale } = props;
  if (found === null) return <div aria-busy="true" className="provider-skeleton" />;
  if (!("value" in found)) return <Failed locale={locale} retry={props.retry} />;
  const rows = pickerRowsOf(found.value);
  if (rows.length > 0) return <>{props.children(rows)}</>;
  return props.isNoneSaid === true ? null : <p>{tp(locale, "wp.offer.category.none")}</p>;
}

function Failed({ locale, retry }: { locale: Locale; retry: () => void }) {
  return (
    <div role="alert">
      <p>{tp(locale, "wp.offer.category.failed")}</p>
      <button type="button" onClick={retry}>
        {tp(locale, "wp.common.retry")}
      </button>
    </div>
  );
}

/** DEC-010's cluster names for the search rows; none if they can't be read (no cluster shown). */
function useClusterNames(locale: Locale): ReadonlyMap<string, string> {
  const [names, setNames] = useState<ReadonlyMap<string, string>>(new Map());
  useEffect(() => {
    let isCurrent = true;
    void getClusters(locale, { shortcuts: false }).then((answer) => {
      if (!isCurrent) return;
      setNames(answer.status === "found" ? clusterNamesOf(answer.value) : new Map());
    });
    return () => {
      isCurrent = false;
    };
  }, [locale]);
  return names;
}
