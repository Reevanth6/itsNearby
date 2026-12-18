// The console's branch-check pages (ST-051 slice 5, §26.5).

export const BRANCHES_PATH = "/admin/branches";

export function locationPath(branchId: string): string {
  return `${BRANCHES_PATH}/locations/${encodeURIComponent(branchId)}`;
}

export function contactPath(branchId: string): string {
  return `${BRANCHES_PATH}/contacts/${encodeURIComponent(branchId)}`;
}
