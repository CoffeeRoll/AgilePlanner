import { useState } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it } from "vitest";
import { useAdjustOnChange } from "./useAdjustOnChange";

/** Shows the state the hook adjusted, and how many times it adjusted it. */
function Probe({ value, rebuild = false }: { value: string; rebuild?: boolean }) {
  const [shown, setShown] = useState("not adjusted");
  const [times, setTimes] = useState(0);
  // A fresh array on every render, which is what the hook's second rule forbids.
  const deps = rebuild ? [value, {}] : [value];
  useAdjustOnChange(deps, () => {
    setShown(value);
    setTimes((n) => n + 1);
  });
  return (
    <span>
      {shown}/{times}
    </span>
  );
}

describe("useAdjustOnChange", () => {
  // Before anything is drawn: the markup already holds the adjusted state, which an effect would
  // only have set after the first paint.
  it("adjusts on the first render, once, before it is drawn", () => {
    expect(renderToStaticMarkup(<Probe value="AGP" />)).toBe("<span>AGP/1</span>");
  });

  it("stops with an error when a dependency is rebuilt on every render", () => {
    expect(() => renderToStaticMarkup(<Probe value="AGP" rebuild />)).toThrow(/Too many re-renders/);
  });
});
