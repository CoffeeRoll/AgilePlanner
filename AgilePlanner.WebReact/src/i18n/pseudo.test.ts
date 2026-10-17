import { describe, expect, it } from "vitest";
import { pseudoize, pseudoizeCatalog } from "./pseudo";

const ACUTE = "\u0301";

describe("pseudoize", () => {
  it("brackets, accents and pads", () => {
    expect(pseudoize("Settings")).toBe(`[Se${ACUTE}tti${ACUTE}ngs~~~]`);
  });

  /** i18next finds placeholders by their exact text, so accenting one would break it. */
  it("leaves interpolation, nesting and Trans tags alone", () => {
    const out = pseudoize("Hi {{name}}, see $t(other.key) and <1>more</1>");
    expect(out).toContain("{{name}}");
    expect(out).toContain("$t(other.key)");
    expect(out).toContain("<1>");
    expect(out).toContain("</1>");
    expect(out).toContain(`mo${ACUTE}re${ACUTE}`);
    // A placeholder with a format, which the card editor's type note uses.
    expect(pseudoize("This {{type, lowercase}} groups")).toContain("{{type, lowercase}}");
    // A named tag, which <Trans> maps to a component: accented, it would match nothing. Not <b>,
    // which has no vowel to accent and so would pass whether or not the tag were protected.
    const named = pseudoize("<strong>{{count}} items</strong> will return");
    expect(named).toContain("<strong>");
    expect(named).toContain("</strong>");
    expect(named).toContain(`i${ACUTE}te${ACUTE}ms`);
    // A self-closing tag, which places a component with no words of its own: the program
    // timeline's icon.
    expect(pseudoize("use the <icon/> button")).toContain("<icon/>");
  });

  it("pads in proportion, as a longer language would", () => {
    expect(pseudoize("x".repeat(20)).match(/~+/)?.[0]).toHaveLength(6);
  });
});

describe("pseudoizeCatalog", () => {
  it("keeps every key and pseudoizes every string", () => {
    const out = pseudoizeCatalog({ a: { b: "Remove", c: { d: "Save" } } });
    expect(out.a.b).toBe(pseudoize("Remove"));
    expect(out.a.c.d).toBe(pseudoize("Save"));
  });
});
