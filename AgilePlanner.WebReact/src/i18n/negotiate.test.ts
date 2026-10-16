import { describe, expect, it } from "vitest";
import { DEFAULT_LOCALE, negotiateLocale, settledLocale } from "./negotiate";

/**
 * Only en-US ships, so in production every path below ends at en-US. The rule is pinned with a
 * longer list anyway: it is the part that has to be right on the day a second locale arrives, and
 * nothing on screen would show it being wrong before then.
 */
const SUPPORTED = ["en-US", "de-DE", "zh-Hans-CN"];

describe("negotiateLocale", () => {
  it("honors the user's saved choice over the browser", () => {
    expect(negotiateLocale("de-DE", ["en-US"], SUPPORTED)).toBe("de-DE");
  });

  it("returns the server's spelling of a tag, whatever case it arrived in", () => {
    expect(negotiateLocale("DE-de", [], SUPPORTED)).toBe("de-DE");
    expect(negotiateLocale(null, ["en-us"], SUPPORTED)).toBe("en-US");
  });

  /** A locale withdrawn after someone chose it must not strand them in it, or in an error. */
  it("ignores a saved choice the deployment no longer supports", () => {
    expect(negotiateLocale("fr-FR", ["de-DE"], SUPPORTED)).toBe("de-DE");
  });

  it("uses the browser when nothing is saved", () => {
    expect(negotiateLocale(null, ["de-DE", "en-US"], SUPPORTED)).toBe("de-DE");
    expect(negotiateLocale(undefined, ["de-DE"], SUPPORTED)).toBe("de-DE");
  });

  it("matches a regional variant to the same language", () => {
    expect(negotiateLocale(null, ["de-AT"], SUPPORTED)).toBe("de-DE");
  });

  /**
   * The ordering question. An exact match for the reader's SECOND language must not beat a
   * same-language match for their first.
   */
  it("prefers the reader's first language over an exact match for a later one", () => {
    expect(negotiateLocale(null, ["de-AT", "en-US"], SUPPORTED)).toBe("de-DE");
  });

  /** zh-TW is Traditional Chinese and zh-CN Simplified. Same "zh", not the same writing. */
  it("does not cross scripts", () => {
    expect(negotiateLocale(null, ["zh-TW"], SUPPORTED)).toBe(DEFAULT_LOCALE);
    expect(negotiateLocale(null, ["zh-CN"], SUPPORTED)).toBe("zh-Hans-CN");
  });

  it("falls back to en-US when nothing matches", () => {
    expect(negotiateLocale(null, ["fr-FR", "ja"], SUPPORTED)).toBe("en-US");
    expect(negotiateLocale(null, [], SUPPORTED)).toBe("en-US");
    expect(negotiateLocale("", [], SUPPORTED)).toBe("en-US");
  });

  it("skips a malformed tag rather than throwing", () => {
    expect(negotiateLocale(null, ["not a tag", "de-DE"], SUPPORTED)).toBe("de-DE");
  });

  /** What every user gets today: one supported locale, whatever the browser says. */
  it("gives en-US to everyone while it is the only locale", () => {
    expect(negotiateLocale(null, ["de-DE", "en-GB"], ["en-US"])).toBe("en-US");
  });
});

/** LocaleGate holds the app back until this is not null, so both ways it can end are pinned. */
describe("settledLocale", () => {
  it("waits while the server has not answered", () => {
    expect(settledLocale(undefined, false, ["de-DE"])).toBeNull();
  });

  it("settles on the saved choice once it has", () => {
    expect(settledLocale({ locale: "de-DE", supportedLocales: SUPPORTED }, false, ["en-US"])).toBe("de-DE");
  });

  /**
   * The case that matters most. If a failed request did not settle, every user would sit on a
   * spinner whenever the preferences endpoint failed.
   */
  it("settles on en-US when the request fails, whatever the browser says", () => {
    expect(settledLocale(undefined, true, ["de-DE"])).toBe(DEFAULT_LOCALE);
  });
});
