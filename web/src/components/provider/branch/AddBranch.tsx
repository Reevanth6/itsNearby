"use client";

import { usePathname, useRouter } from "next/navigation";
import { useRef, useState } from "react";
import {
  CREATE_BRANCH_PERMISSION,
  createBranch,
  HYBRID,
  LOCATION_TYPES,
  SERVICE_AREA_ONLY,
  STOREFRONT,
  type BranchOutcome,
  type BranchRefusal,
  type NewBranch,
  type PlaceInput,
  type ProviderBranch,
  type ShopLocationInput,
} from "@/lib/branches-api";
import { tp } from "@/lib/copy-provider";
import { randomId } from "@/lib/random-id";
import { branchPath } from "../paths";
import { useProviderLocale } from "../ProviderLocale";
import { usePageTitle } from "../ProviderParts";
import { ProviderRefusalNotice } from "../ProviderRefusalNotice";
import { businessName } from "../ProviderShell";
import { isSuspended } from "../suspension";
import { useFocusOnRefusal } from "../use-focus-on-refusal";
import { useBusiness } from "../useProviderBusiness";
import { AddressFields } from "./AddressFields";
import {
  addressProblems,
  EMPTY_ADDRESS,
  hasProblems,
  hasPublicPoint,
  nameProblems,
  privateAddressOf,
  serverProblems,
  type AddressValues,
  type NameValues,
  type Problems,
} from "./branch-form";
import { BranchRefusalLine } from "./BranchRefusalLine";
import { NameFields } from "./NameFields";
import { ShopLocation } from "./ShopLocation";
import { useIsStay } from "./use-is-stay";
import { useBranchWrites } from "./useBranchWrites";

// "Add branch" (ST-053 slice c1; design §33.2; AC-c1): an owner's new draft branch, with its
// location in the same form, as API-40.6 needs it. The control shows by `permissions` (S-57, m4);
// the API decides either way. One Idempotency-Key per body sent: a lost answer adds no second
// branch, and a changed body (a new fix, the address instead) is a new attempt.

export function AddBranch() {
  const { locale } = useProviderLocale();
  const { business } = useBusiness();
  const pathname = usePathname();
  const router = useRouter();
  const heading = tp(locale, "wp.branches.add");
  usePageTitle(
    tp(locale, "wp.shell.pageTitle", { page: heading, business: businessName(business, locale) }),
  );
  if (!business.permissions.includes(CREATE_BRANCH_PERMISSION)) {
    return (
      <ProviderRefusalNotice
        refusal={{ status: "not-found" }}
        returnTo={pathname}
        onRetry={router.refresh}
      />
    );
  }
  return (
    <>
      <h1>{heading}</h1>
      {isSuspended(business) ? (
        <p>{tp(locale, "wp.suspended.readOnly")}</p>
      ) : (
        <NewBranchForm businessId={business.id} primaryCategoryId={business.primaryCategoryId} />
      )}
    </>
  );
}

type NewBranchProps = { businessId: string; primaryCategoryId: string };

function NewBranchForm({ businessId, primaryCategoryId }: NewBranchProps) {
  const { locale } = useProviderLocale();
  const isStayBusiness = useIsStay(primaryCategoryId);
  const router = useRouter();
  const writes = useBranchWrites();
  const { form, refused } = useFocusOnRefusal();
  const [names, setNames] = useState<NameValues>({ name: "", nameKn: "" });
  const [locationType, setLocationType] = useState(STOREFRONT);
  // A PG isn't offered "both"; chosen before its category was read, the choice stays in sight.
  const isStay = isStayBusiness && locationType !== HYBRID;
  // Security S-61: a private address typed under "Service area only" never becomes a shop's
  // public one, so each kind keeps its own; storefront and hybrid share the public one.
  const [addresses, setAddresses] = useState({ shop: EMPTY_ADDRESS, home: EMPTY_ADDRESS });
  const kind = hasPublicPoint(locationType) ? "shop" : "home";
  const address = addresses[kind];
  const setAddress = (next: AddressValues) => setAddresses((all) => ({ ...all, [kind]: next }));
  const [problems, setProblems] = useState<Problems>({});
  const [refusal, setRefusal] = useState<BranchRefusal | null>(null);
  const attempt = useRef<{ body: string; key: string } | null>(null);

  const check = (): boolean => {
    const found = { ...nameProblems(names, locale), ...addressProblems(address, locale) };
    setProblems(found);
    if (hasProblems(found)) refused();
    return !hasProblems(found);
  };

  const create = async (place: PlaceInput) => {
    setRefusal(null);
    const branch: NewBranch = {
      businessId,
      name: names.name.trim(),
      nameKn: names.nameKn.trim() === "" ? null : names.nameKn.trim(),
      locationType,
      ...place,
    };
    const body = JSON.stringify(branch);
    if (attempt.current?.body !== body) attempt.current = { body, key: randomId() };
    const { key } = attempt.current;
    const outcome = await writes.run("create", (guard) => createBranch(branch, key, guard));
    if (outcome !== null) answered(outcome);
    return outcome;
  };

  const answered = (outcome: BranchOutcome<ProviderBranch>) => {
    if (outcome.status === "found") {
      router.push(branchPath(businessId, outcome.value.id));
    } else if (outcome.status === "invalid" && outcome.fields.length > 0) {
      setProblems(serverProblems(outcome.fields, locale));
      refused();
    } else if (!hasPublicPoint(locationType)) {
      // A shop's refusal is said by its location part, beside its button.
      setRefusal(outcome);
    }
  };

  const shopPlace = (location: ShopLocationInput): PlaceInput => ({
    publicLocation: location,
    localityId: (address.locality as { id: string }).id,
    pincode: address.pincode.trim(),
  });

  const isSending = writes.sending !== null;
  return (
    <form
      ref={form}
      noValidate
      onSubmit={(event) => {
        event.preventDefault();
        if (!check()) return;
        const localityId = (address.locality as { id: string }).id;
        void create({ privateAddress: privateAddressOf(address), localityId });
      }}
    >
      <NameFields values={names} problems={problems} isDisabled={isSending} onChange={setNames} />
      <TypeChoice
        value={locationType}
        isStay={isStay}
        isDisabled={isSending}
        onChange={setLocationType}
      />
      {hasPublicPoint(locationType) ? (
        <ShopPart
          {...{ address, problems, isSending, writes, check }}
          onChange={setAddress}
          onReload={router.refresh}
          save={(location) => create(shopPlace(location))}
        />
      ) : (
        <PrivatePart
          {...{ address, problems, isSending, refusal, isStay }}
          onChange={setAddress}
          onReload={router.refresh}
        />
      )}
    </form>
  );
}

function ShopPart(props: {
  address: AddressValues;
  problems: Problems;
  isSending: boolean;
  writes: ReturnType<typeof useBranchWrites>;
  check: () => boolean;
  onReload: () => void;
  onChange: (next: AddressValues) => void;
  save: (location: ShopLocationInput) => Promise<BranchOutcome<ProviderBranch> | null>;
}) {
  const { address } = props;
  return (
    <>
      <AddressFields
        kind="shop"
        values={address}
        problems={props.problems}
        isDisabled={props.isSending}
        onChange={(field, value) => props.onChange({ ...address, [field]: value })}
      />
      <ShopLocation
        values={address}
        checkAddress={props.check}
        save={props.save}
        writes={props.writes}
        saveLabel="wp.branches.add"
        reloads={0}
        onReload={props.onReload}
      />
    </>
  );
}

function PrivatePart(props: {
  address: AddressValues;
  problems: Problems;
  isSending: boolean;
  isStay: boolean;
  refusal: BranchRefusal | null;
  onReload: () => void;
  onChange: (next: AddressValues) => void;
}) {
  const { locale } = useProviderLocale();
  const { address } = props;
  return (
    <>
      <p>
        <span aria-hidden="true">🔒 </span>
        {tp(locale, "wp.branch.privateAddress")}
      </p>
      <p>{tp(locale, props.isStay ? "wp.stay.privateHint" : "wp.branch.privateHint")}</p>
      <AddressFields
        kind="private"
        values={address}
        problems={props.problems}
        isDisabled={props.isSending}
        onChange={(field, value) => props.onChange({ ...address, [field]: value })}
      />
      <BranchRefusalLine refusal={props.refusal} onReload={props.onReload} />
      <button type="submit" disabled={props.isSending}>
        {tp(locale, "wp.branches.add")}
      </button>
    </>
  );
}

const STAY_TYPES = [STOREFRONT, SERVICE_AREA_ONLY] as const;

/**
 * The three location types (01 §4.4), as radios; fixed once the branch is added. People come to a
 * PG either way, so it is asked what they see of its address (ST-114, DEC-091 item 4).
 */
function TypeChoice(props: {
  value: string;
  isStay: boolean;
  isDisabled: boolean;
  onChange: (next: string) => void;
}) {
  const { locale } = useProviderLocale();
  const { isStay } = props;
  const types = isStay ? STAY_TYPES : LOCATION_TYPES;
  return (
    <fieldset>
      <legend>{tp(locale, isStay ? "wp.stay.addressLegend" : "wp.branch.typeLegend")}</legend>
      {types.map((type) => (
        <label key={type}>
          <input
            type="radio"
            name="location-type"
            value={type}
            checked={props.value === type}
            disabled={props.isDisabled}
            onChange={() => props.onChange(type)}
          />{" "}
          {tp(
            locale,
            isStay && type !== HYBRID ? `wp.stay.address.${type}` : `wp.branch.type.${type}`,
          )}
        </label>
      ))}
      <p>{tp(locale, "wp.branch.typeFixed")}</p>
    </fieldset>
  );
}
