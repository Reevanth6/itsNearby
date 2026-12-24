import { apiBaseUrl } from "@/lib/api";
import { apiFetch } from "@/lib/faults/steps";
import type { Locale } from "@/lib/i18n";
import { PRICE_TYPES, type PriceType } from "@/lib/price-types";
import { isObject, isText } from "@/lib/shape";
import { timeoutSignal } from "@/lib/timeout";

// The category an offer is made in, as the editor needs it (ST-053 slice e2; design §41.10, D-E15,
// S-90, S-95): `GET /v1/categories/{id}` read in the browser, without the session (Taxonomy is
// public), and copied field by field. `lib/api.ts`'s `getCategory` is the server pages' read
// (revalidated, its answer trusted as typed); this one checks every field, because what it keeps
// becomes the form's fields: an attribute of a type the page doesn't know, or with a value that
// isn't text, is dropped and counted, never drawn.

const TIMEOUT_MS = 5_000;

export const ATTRIBUTE_KINDS = ["TEXT", "NUMBER", "UNIT_NUMBER", "BOOLEAN", "ENUM"] as const;
export type AttributeKind = (typeof ATTRIBUTE_KINDS)[number];
export type CategoryKind = "PRODUCT" | "SERVICE" | "MIXED";

/** An ENUM's code and its label in the page's language (DEC-062); null when none is recorded. */
export type EnumChoice = { value: string; label: string | null };

export type AttributeDefinition = {
  key: string;
  kind: AttributeKind;
  label: string;
  unit: string | null;
  isRequired: boolean;
  /** It decides which product it is: sent in `newItem.attributes` (design §9.4). */
  isIdentity: boolean;
  /** An ENUM's codes, in their order; empty for the other kinds. */
  choices: EnumChoice[];
};

/** The effective profile's rules the editor follows (08 §2; ST-060 §4–§6). */
export type OfferRules = {
  allowedPriceTypes: readonly PriceType[];
  isStockTracked: boolean;
  areBatchesAllowed: boolean;
  isDirectoryOnly: boolean;
  isRestricted: boolean;
};

export type OfferCategory = {
  id: string;
  name: string;
  kind: CategoryKind;
  /** The breadcrumb's names, the category's own last (E-UX9). */
  path: string[];
  rules: OfferRules;
  attributes: AttributeDefinition[];
  /** Attributes dropped because the page can't draw them (said once, §41.2 item 3). */
  skipped: number;
};

export type OfferCategoryRead =
  { status: "found"; value: OfferCategory } | { status: "gone" } | { status: "unavailable" };

const CATEGORY_KINDS: readonly string[] = ["PRODUCT", "SERVICE", "MIXED"];

export async function readOfferCategory(id: string, locale: Locale): Promise<OfferCategoryRead> {
  const path = `/v1/categories/${encodeURIComponent(id)}?lang=${locale}`;
  try {
    const response = await apiFetch(`${apiBaseUrl()}${path}`, {
      signal: timeoutSignal(TIMEOUT_MS),
    });
    if (response.status === 404) return { status: "gone" };
    if (!response.ok) return { status: "unavailable" };
    const category = offerCategoryOf(await response.json());
    return category === null ? { status: "unavailable" } : { status: "found", value: category };
  } catch {
    // Unreachable or too slow: the form offers "Try again" and nothing to save.
    return { status: "unavailable" };
  }
}

/** The answer's fields the editor uses, or null when one of them isn't of its shape. */
export function offerCategoryOf(body: unknown): OfferCategory | null {
  if (!isObject(body) || !isText(body.id) || !isText(body.name)) return null;
  if (typeof body.kind !== "string" || !CATEGORY_KINDS.includes(body.kind)) return null;
  const rules = rulesOf(body.profile);
  const ancestors = namesOf(body.ancestors);
  if (rules === null || ancestors === null || !Array.isArray(body.attributes)) return null;
  const attributes = body.attributes.map(attributeOf);
  const kept = attributes.filter((item): item is AttributeDefinition => item !== null);
  return {
    id: body.id,
    name: body.name,
    kind: body.kind as CategoryKind,
    path: [...ancestors, body.name],
    rules,
    attributes: kept,
    skipped: attributes.length - kept.length,
  };
}

function rulesOf(profile: unknown): OfferRules | null {
  if (!isObject(profile) || !Array.isArray(profile.allowedPriceTypes)) return null;
  const flags = [
    profile.isStockTracked,
    profile.areBatchesAllowed,
    profile.isDirectoryOnly,
    profile.isRestricted,
  ];
  if (flags.some((flag) => typeof flag !== "boolean")) return null;
  const allowed: readonly unknown[] = profile.allowedPriceTypes;
  return {
    // 01 §5.2's order, whatever order the profile lists them in; a type the page doesn't know is
    // left out, so it is never offered.
    allowedPriceTypes: PRICE_TYPES.filter((type) => allowed.includes(type)),
    isStockTracked: profile.isStockTracked as boolean,
    areBatchesAllowed: profile.areBatchesAllowed as boolean,
    isDirectoryOnly: profile.isDirectoryOnly as boolean,
    isRestricted: profile.isRestricted as boolean,
  };
}

function namesOf(ancestors: unknown): string[] | null {
  if (!Array.isArray(ancestors)) return null;
  const names = ancestors.map((item: unknown) => (isObject(item) ? item.name : null));
  return names.every(isText) ? names : null;
}

function attributeOf(item: unknown): AttributeDefinition | null {
  if (!isObject(item) || !isText(item.key) || !isText(item.label)) return null;
  const kind = ATTRIBUTE_KINDS.find((known) => known === item.dataType);
  if (kind === undefined) return null;
  if (typeof item.isRequired !== "boolean" || typeof item.isIdentity !== "boolean") return null;
  if (item.unit !== null && !isText(item.unit)) return null;
  const choices = kind === "ENUM" ? choicesOf(item.enumOptions) : [];
  if (choices === null) return null;
  return {
    key: item.key,
    kind,
    label: item.label,
    unit: item.unit,
    isRequired: item.isRequired,
    isIdentity: item.isIdentity,
    choices,
  };
}

/** An ENUM without codes can't be filled in, so it is dropped like an unknown kind. */
function choicesOf(options: unknown): EnumChoice[] | null {
  if (!Array.isArray(options) || options.length === 0) return null;
  const choices = options.map((option: unknown) =>
    isObject(option) && isText(option.value) && (option.label === null || isText(option.label))
      ? { value: option.value, label: option.label }
      : null,
  );
  return choices.every((choice) => choice !== null) ? choices : null;
}
