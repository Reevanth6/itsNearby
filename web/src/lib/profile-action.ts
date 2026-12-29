// The actions a profile URL may ask to run after sign-in (ST-042 design §4, ST-121; security review
// S-3: a choice of three, never a value taken from the URL).
export const PROFILE_ACTIONS = ["call", "directions", "website"] as const;
export type ProfileAction = (typeof PROFILE_ACTIONS)[number];

/** The first `action` query value if it is one of them; null for anything else. */
export function profileActionOf(value: string | string[] | undefined): ProfileAction | null {
  const first = Array.isArray(value) ? value[0] : value;
  return PROFILE_ACTIONS.find((action) => action === first) ?? null;
}
