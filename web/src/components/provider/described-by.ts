// A field's `aria-describedby` (ST-053 slice f; design §12): its hint, then its error while one is
// shown, so a screen reader reads both in that order.

export function describedBy(hintId: string, errorId: string, isErrorShown: boolean): string {
  return isErrorShown ? `${hintId} ${errorId}` : hintId;
}
