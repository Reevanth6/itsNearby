const COMMIT = /^[0-9a-f]{40}$/;

/** The commit this web was built from, set by the build; anything else is a local one. */
export function releaseId(built: string | undefined): string {
  return built !== undefined && COMMIT.test(built) ? built : "local";
}
