import { render } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { BAR_HEIGHT, useBarRoom } from "./use-bar-room";

// ST-066 (UX review U-5): the page's room for the contact bar follows its height. That nothing is
// covered is the e2e's to show (profile-offers.spec.ts): jsdom lays nothing out.

function Bar({ isShown = true }: { isShown?: boolean }) {
  const bar = useBarRoom();
  return isShown ? <div ref={bar} /> : null;
}

describe("the contact bar's room", () => {
  const observers: { resized: ResizeObserverCallback; disconnect: () => void }[] = [];
  const room = () => document.documentElement.style.getPropertyValue(BAR_HEIGHT);
  beforeEach(() => {
    observers.length = 0;
    vi.stubGlobal(
      "ResizeObserver",
      class {
        observe = vi.fn();
        disconnect = vi.fn();
        constructor(public resized: ResizeObserverCallback) {
          observers.push(this);
        }
      },
    );
  });
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("is its height each time that changes, and nothing once it has gone", () => {
    const { unmount } = render(<Bar />);
    for (const offsetHeight of [65, 178]) {
      const entry = { target: { offsetHeight } } as unknown as ResizeObserverEntry;
      observers[0].resized([entry], {} as ResizeObserver);
      expect(room()).toBe(`${offsetHeight}px`);
    }
    unmount();
    expect(observers[0].disconnect).toHaveBeenCalled();
    expect(room()).toBe("");
  });

  it("watches nothing without a bar", () => {
    render(<Bar isShown={false} />);
    expect(observers).toHaveLength(0);
  });
});
