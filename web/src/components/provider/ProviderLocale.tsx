"use client";

import {
  createContext,
  Fragment,
  useContext,
  useEffect,
  useLayoutEffect,
  useRef,
  useState,
  type ReactNode,
} from "react";
import { ConsentsSheetHost } from "@/components/signin/ConsentsSheetHost";
import { restoreSession, useSession, type Session } from "@/lib/auth";
import type { Locale } from "@/lib/i18n";
import { isOfferedLocale } from "@/lib/offered-locales";
import { saveLanguage } from "@/lib/provider-api";

// The provider pages' language (ST-053 slice b; design §17.3, §20 U1; UX-I18N-01, NFR-11.4): the
// account's language once the session is known; before sign-in the browser's (the first of
// `kn` or `en` it lists); otherwise English. While Kannada isn't offered it is always English, also
// for an account that chose Kannada (ST-096). The admin console stays English (UX M1).

/** The page language, and a switch to the other one that is saved to the account when it can be. */
export type ProviderLocaleState = {
  locale: Locale;
  session: Session;
  /** True when the last switch changed this tab only, because the account couldn't be told. */
  isUnsaved: boolean;
  choose: (next: Locale) => void;
};

const ProviderLocaleContext = createContext<ProviderLocaleState | null>(null);

/** The provider pages' language; only inside `ProviderLocaleProvider`. */
export function useProviderLocale(): ProviderLocaleState {
  const state = useContext(ProviderLocaleContext);
  if (state === null) throw new Error("useProviderLocale outside ProviderLocaleProvider");
  return state;
}

/** The first offered language the browser lists, else English. */
export function browserLocale(languages: readonly string[]): Locale {
  for (const language of languages) {
    const primary = language.toLowerCase().split("-")[0];
    if (isOfferedLocale(primary)) return primary;
  }
  return "en";
}

function resolve(session: Session, chosen: Locale | null): Locale | null {
  if (chosen !== null) return chosen;
  if (session.status === "unknown") return null;
  // An account language this page doesn't know, or doesn't offer, falls back as a guest's does (§12
  // M1, UX §26 U25).
  if (session.status === "guest" || !isOfferedLocale(session.user.preferredLocale)) {
    return browserLocale(navigator.languages);
  }
  return session.user.preferredLocale;
}

/**
 * Until the session is known, the skeleton of a page and no words (§20 U1): a Kannada user never
 * sees English first. Then it sets `<html lang>`, which the `:lang(kn)` rules follow.
 */
export function ProviderLocaleProvider({ children }: { children: ReactNode }) {
  const session = useSession();
  const [chosen, setChosen] = useState<Locale | null>(null);
  const [isUnsaved, setIsUnsaved] = useState(false);
  const locale = resolve(session, chosen);
  const userId = session.user?.id ?? null;
  // Which person a save belongs to: a late answer after a sign-out or another sign-in is dropped.
  const owner = useRef(userId);

  useEffect(() => {
    void restoreSession();
  }, []);

  // A switch belongs to the person who made it: another sign-in starts from their own language.
  useEffect(() => {
    owner.current = userId;
    setChosen(null);
    setIsUnsaved(false);
  }, [userId]);

  // Before the first paint, so no frame has the other language's line height (UX §26 U24).
  useLayoutEffect(() => {
    if (locale === null) return;
    document.documentElement.lang = locale;
    return () => {
      document.documentElement.lang = "en";
    };
  }, [locale]);

  if (locale === null) {
    return (
      <main aria-busy="true">
        <div className="provider-skeleton" />
      </main>
    );
  }
  const choose = (next: Locale) => {
    setChosen(next);
    setIsUnsaved(false);
    if (session.status !== "signed-in") return;
    const asking = userId;
    void saveLanguage(next).then((isSaved) => {
      if (owner.current === asking) setIsUnsaved(!isSaved);
    });
  };
  return (
    <ProviderLocaleContext.Provider value={{ locale, session, isUnsaved, choose }}>
      {/* Another person, even straight from the last one: the pages start again, so nothing read or
          typed for the last person is painted for a frame (security S-11, S-28). */}
      <Fragment key={userId ?? "guest"}>
        <ConsentsSheetHost locale={locale}>{children}</ConsentsSheetHost>
      </Fragment>
    </ProviderLocaleContext.Provider>
  );
}
