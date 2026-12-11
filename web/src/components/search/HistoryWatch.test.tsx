import { render } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { HistoryWatch } from "./HistoryWatch";

// ST-035 (DEC-026 item 7): what the layout puts on every page so the results page's history store
// hears Back from any of them (`results-history.test.ts` tests the store).

describe("the history watch", () => {
  it("shows nothing", () => {
    const { container } = render(<HistoryWatch />);

    expect(container).toBeEmptyDOMElement();
  });
});
