"use client";

import { useState } from "react";
import { ConfirmSheet } from "@/components/provider/ConfirmSheet";
import { askFor, closingBusinesses, type ClosingBusiness } from "@/lib/account-api";
import { ApiError } from "@/lib/auth";
import { format, t, type CopyKey, type Locale } from "@/lib/i18n";
import { useCodeSheet } from "./use-code-sheet";

type Props = { locale: Locale; businesses: ClosingBusiness[]; onDeleted: () => void };

/**
 * ID-05.1, ID-05.2, V2-LIF-01.2 (ST-115): closes the account. It says what happens to each shop
 * first, asks, and then asks for a code; nothing can bring the account back (DEC-092 item 3).
 */
export function DeleteBox({ locale, businesses, onDeleted }: Props) {
  const [shops, setShops] = useState(businesses);
  const [isAsking, setIsAsking] = useState(false);
  const [isReading, setIsReading] = useState(false);
  const [problem, setProblem] = useState<CopyKey | null>(null);
  const code = useCodeSheet(locale, "ACCOUNT_DELETION", async (token) => {
    try {
      await askFor("ACCOUNT_DELETION", token);
    } catch (error) {
      if (!(error instanceof ApiError) || error.code !== "last_platform_admin") throw error;
      code.close();
      return setProblem("account.delete.lastAdmin");
    }
    onDeleted();
  });

  /** The list is read again: a co-owner may have left since the page opened (design §2). */
  async function ask(): Promise<void> {
    setProblem(null);
    setIsReading(true);
    try {
      setShops(await closingBusinesses());
      setIsAsking(true);
    } catch {
      setProblem("account.failed");
    } finally {
      setIsReading(false);
    }
  }

  const text = (key: CopyKey) => t(locale, key);
  const ownerless = shops.filter(({ outcome }) => LOSES_ITS_OWNER.has(outcome));
  return (
    <section className="account-box" aria-labelledby="account-delete">
      <h2 id="account-delete">{text("account.delete.title")}</h2>
      <p>{text("account.delete.body")}</p>
      {shops.length > 0 && (
        <>
          <h3>{text("account.delete.shops")}</h3>
          <ul className="account-shops">
            {shops.map((shop) => (
              <li key={shop.id}>
                <strong>{shop.name}</strong>
                <span>{text(`account.delete.${shop.outcome}`)}</span>
                {shop.outcome === "STAYS_UNMANAGED" && !shop.hasPublicPlace && (
                  <span>{text("account.delete.fromHome")}</span>
                )}
              </li>
            ))}
          </ul>
        </>
      )}
      <details>
        <summary>{text("account.delete.stays")}</summary>
        <ul>
          {ownerless.length > 0 && <li>{text("account.delete.stays.shop")}</li>}
          <li>{text("account.delete.stays.papers")}</li>
          <li>{text("account.delete.stays.claim")}</li>
          <li>{text("account.delete.stays.agreed")}</li>
          <li>{text("account.delete.stays.log")}</li>
          <li>{text("account.delete.stays.codes")}</li>
        </ul>
      </details>
      <button
        type="button"
        className="account-danger"
        disabled={isReading || code.isSending}
        onClick={() => void ask()}
      >
        {text("account.delete.button")}
      </button>
      {problem !== null && (
        <p role="alert" className="error">
          {text(problem)}
        </p>
      )}
      {code.notice}
      <ConfirmSheet
        isOpen={isAsking}
        title={text("account.delete.ask")}
        description={
          ownerless.length === 0
            ? text("account.delete.forGood")
            : format(text("account.delete.noOwner"), { names: listOf(ownerless, locale) })
        }
        keepLabel={text("account.delete.keep")}
        confirmLabel={text("account.delete.sendCode")}
        canConfirm
        isSending={false}
        onKeep={() => setIsAsking(false)}
        onConfirm={() => {
          setIsAsking(false);
          void code.ask();
        }}
      />
      {code.sheet}
    </section>
  );
}

const LOSES_ITS_OWNER: ReadonlySet<string> = new Set(["STAYS_UNMANAGED", "STAYS_SUSPENDED"]);

const listOf = (shops: ClosingBusiness[], locale: Locale) =>
  new Intl.ListFormat(`${locale}-IN`).format(shops.map((shop) => shop.name));
