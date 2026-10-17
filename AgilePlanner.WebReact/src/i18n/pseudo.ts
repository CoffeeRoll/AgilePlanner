import { prefKeys } from "../prefs";
import { readPref } from "../storage";

/**
 * en-XA, a pseudo-locale for checking the translation work (Specs/Internationalization.md 8.1).
 *
 * Every catalog string comes out bracketed, accented and padded: "Settings" reads "[Settings~~~]"
 * with each vowel accented. Text on screen WITHOUT the brackets never went through `t`, which is
 * the one thing English alone cannot show, because it renders correctly either way. The padding is
 * roughly how much longer German runs, so a layout that only fits English shows that too.
 *
 * Off unless switched on, in any build. In the browser console:
 *
 *     localStorage.setItem("agileplanner.i18n.pseudo", "1")      then reload
 *     localStorage.removeItem("agileplanner.i18n.pseudo")        then reload, to switch off
 *
 * Not in the language picker, so no user meets it by accident. Not development-only either, so it
 * works on a deployed instance, which is where this gets tested.
 */
export const PSEUDO_LOCALE = "en-XA";

/** Read once at startup. Switching needs a reload, which is fine for a testing aid. */
export const pseudoEnabled = (): boolean => readPref(prefKeys.pseudoLocale) === "1";

// A combining acute after each vowel renders it accented. One escape keeps the source ASCII
// (Specs/CodeStandards.md 4.3), where a table of accented letters would not.
const ACUTE = "\u0301";

// Interpolation, nesting and <Trans> tags, numbered or named (<1>, <b>), pass through untouched,
// or i18next could not find them.
const TOKEN = /(\{\{[^}]*\}\}|\$t\([^)]*\)|<\/?[A-Za-z0-9]+\s*\/?>)/;

/** Brackets, accents every vowel and pads. Placeholders such as {{name}} are left alone. */
export function pseudoize(text: string): string {
  const body = text
    .split(TOKEN)
    // split() with a capture group puts the tokens at the odd indexes.
    .map((part, i) => (i % 2 === 1 ? part : part.replace(/[aeiouAEIOU]/g, (vowel) => vowel + ACUTE)))
    .join("");
  return `[${body}${"~".repeat(Math.ceil(text.length * 0.3))}]`;
}

/** The same catalog with every string pseudoized, so en-XA has every key en-US has. */
export function pseudoizeCatalog<T>(catalog: T): T {
  if (typeof catalog === "string") return pseudoize(catalog) as T;
  return Object.fromEntries(
    Object.entries(catalog as Record<string, unknown>).map(([key, value]) => [key, pseudoizeCatalog(value)]),
  ) as T;
}
