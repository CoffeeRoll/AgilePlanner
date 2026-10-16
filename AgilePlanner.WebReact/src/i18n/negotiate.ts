/**
 * Which locale the app renders in (Specs/Internationalization.md 5.1).
 *
 * First match wins:
 *
 * 1. The user's own choice, stored server-side so it follows them between devices.
 * 2. The browser's languages, in the reader's order.
 * 3. en-US.
 *
 * Pure, so the rule is tested without a browser or a server. LocaleGate supplies the inputs.
 */
import type { UserPreferencesDto } from "../types";

/** The source language (Specs/CodeStandards.md 4.4), and the answer when nothing else matches. */
export const DEFAULT_LOCALE = "en-US";

/**
 * The locale to apply once the server has answered, or null while it has not.
 *
 * A FAILED answer still settles, on the browser and en-US. A preference is a convenience, and no
 * convenience is worth a page that never loads.
 */
export function settledLocale(
  prefs: UserPreferencesDto | undefined,
  failed: boolean,
  browser: readonly string[],
): string | null {
  if (!prefs && !failed) return null;
  // Without the server's list, the one locale certain to be renderable is the source language.
  return negotiateLocale(prefs?.locale, browser, prefs?.supportedLocales ?? [DEFAULT_LOCALE]);
}

/**
 * The supported locale to render in, spelled as the server spells it.
 *
 * @param stored    The user's saved choice, or null when they never made one.
 * @param browser   `navigator.languages`, most preferred first.
 * @param supported What this deployment can render, from the server.
 */
export function negotiateLocale(
  stored: string | null | undefined,
  browser: readonly string[],
  supported: readonly string[],
): string {
  // Exact only. The server validated it, and if it is no longer supported the browser's own list
  // is a better guess than a sibling of something the user picked on purpose.
  const chosen = stored ? exact(stored, supported) : undefined;
  if (chosen) return chosen;

  // Each browser language gets an exact match and then a same-language one BEFORE the next
  // language is tried. A reader who lists de-AT first wants German, even German from Germany,
  // more than the English they listed second.
  for (const tag of browser) {
    const match = exact(tag, supported) ?? sameLanguage(tag, supported);
    if (match) return match;
  }

  return DEFAULT_LOCALE;
}

/** BCP 47 tags compare case-insensitively: "en-us" is en-US. */
function exact(tag: string, supported: readonly string[]): string | undefined {
  const wanted = tag.trim().toLowerCase();
  return supported.find((s) => s.toLowerCase() === wanted);
}

function sameLanguage(tag: string, supported: readonly string[]): string | undefined {
  const wanted = languageAndScript(tag);
  return wanted ? supported.find((s) => languageAndScript(s) === wanted) : undefined;
}

/**
 * "de-AT" -> "de-Latn". The script, filled in by `maximize`, is what keeps zh-TW (Traditional)
 * from matching zh-CN (Simplified): both are "zh", and a reader of one cannot read the other.
 */
function languageAndScript(tag: string): string | undefined {
  try {
    const { language, script } = new Intl.Locale(tag.trim()).maximize();
    return `${language}-${script ?? ""}`;
  } catch {
    // Not a well-formed tag. Browsers do not send these; skipping one beats failing the page.
    return undefined;
  }
}
