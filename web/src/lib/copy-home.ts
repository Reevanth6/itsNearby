// Copy for the home (ST-119, SCR-MC-03/04): the shops near the visitor, removing one recent search,
// and the place read from what is typed. Kannada is on hold (owner, 2026-12-13): English stands in.

export const englishHome = {
  "home.nearby": "Nearby",
  "home.nearby.loading": "Loading businesses near you",
  "home.nearby.emptyNear":
    "We're still adding verified businesses near {locality}. Search to see more listings.",
  "home.nearby.emptyNearYou":
    "We're still adding verified businesses near you. Search to see more listings.",
  "search.recent.remove": "Remove {text} from your recent searches",
  "search.recent.removeFailed": "We couldn't remove that search. Try again.",
  "search.inPlace": "In {place}",
};

export const kannadaHome: Record<keyof typeof englishHome, string> = { ...englishHome };
