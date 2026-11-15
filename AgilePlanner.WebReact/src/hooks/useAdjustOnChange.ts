import { useState } from "react";

/**
 * Runs `adjust` while rendering, on the first render and whenever one of `deps` differs from the
 * render before: React's pattern for resetting or deriving state when a prop changes
 * (react.dev, "You Might Not Need an Effect", adjusting some state when a prop changes).
 *
 * An effect doing the same would first draw the component with the old state, then draw it again.
 * This adjusts before anything is drawn.
 *
 * Two rules, both React's:
 *
 * - `adjust` sets only this component's own state. It is not the place for anything that reaches
 *   outside the component (storage written, a request sent): that stays in an effect.
 * - Every one of `deps` keeps its identity from one render to the next unless it really changed,
 *   compared as an effect compares them. One rebuilt on every render of this component (an object
 *   or array literal, `data ?? []` written here) adjusts, and so renders, without end, which React
 *   stops with an error. A prop is fine: this component rendering again does not rebuild it.
 */
export function useAdjustOnChange(deps: readonly unknown[], adjust: () => void): void {
  const [seen, setSeen] = useState<readonly unknown[] | null>(null);
  const changed =
    seen === null || seen.length !== deps.length || seen.some((value, i) => !Object.is(value, deps[i]));
  if (changed) {
    setSeen(deps);
    adjust();
  }
}
