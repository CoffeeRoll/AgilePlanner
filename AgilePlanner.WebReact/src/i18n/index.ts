import i18next, { type i18n as I18n } from "i18next";
import { initReactI18next } from "react-i18next";
import { parseDay } from "../components/timeline/dates";
import { formatDate } from "../format";
import { enUS } from "./locales/en-US";
import { DEFAULT_LOCALE } from "./negotiate";
import { pluginCatalogBackend } from "./pluginTranslations";
import { PSEUDO_LOCALE, pseudoEnabled, pseudoizeCatalog } from "./pseudo";

/**
 * The app's i18next instance, and the one place the active locale is held.
 *
 * Everything locale-sensitive reads it from here: text through `t`, dates through `formatDate`,
 * and the page's `lang` attribute through the listener below. One owner is what keeps them from
 * disagreeing. Text in one language beside dates in another is the bug this work started from
 * (Specs/Internationalization.md 2.2).
 *
 * This module holds the locale. LocaleGate chooses it.
 *
 * Typed explicitly: the plugin SDK's declaration build cannot name the inferred type (TS2883).
 */
export const i18n: I18n = i18next.createInstance();

/** True when the en-XA pseudo-locale is switched on (pseudo.ts). It then overrides every choice. */
export const pseudoActive = pseudoEnabled();

/** The locale the app starts in, and goes back to when nobody is signed in. */
export const BASE_LOCALE = pseudoActive ? PSEUDO_LOCALE : DEFAULT_LOCALE;

// Registered before init, so init's own change sets `lang` on first load too. Guarded because
// tests import this under node, where there is no document.
i18n.on("languageChanged", (locale) => {
  if (typeof document !== "undefined") document.documentElement.lang = locale;
});

void i18n.use(initReactI18next).use(pluginCatalogBackend).init({
  lng: BASE_LOCALE,
  fallbackLng: DEFAULT_LOCALE,
  // Look up exactly the locale chosen. The default also tries the bare language ("en"), which
  // has no catalog of its own.
  load: "currentOnly",
  resources: {
    [DEFAULT_LOCALE]: { translation: enUS },
    // Built from en-US at startup, and only when switched on, so it costs nothing otherwise.
    ...(pseudoActive ? { [PSEUDO_LOCALE]: { translation: pseudoizeCatalog(enUS) } } : {}),
  },
  // React escapes what it renders. Escaping here as well would put "&amp;" on screen.
  interpolation: { escapeValue: false },
  // The catalog is bundled, so there is nothing to wait for, and the first render has it.
  initAsync: false,
  // Core's catalog is bundled and a plugin's is not: it loads through the backend above, into a
  // namespace of its own (pluginTranslations.ts). This lets the two live side by side.
  partialBundledLanguages: true,
});

// `{{type, lowercase}}`: English lowercases a type name mid-sentence ("This epic groups..."),
// German capitalizes every noun. A formatter puts that choice in the catalog, where each language
// makes its own, instead of in code that would make it for all of them.
i18n.services.formatter?.add("lowercase", (value: unknown) => String(value).toLowerCase());

// `{{start, day}}`: a calendar day an error sends as an ISO date ("2026-10-16"), written the way
// the app writes one. parseDay reads only the date part, so a day stored at UTC midnight does not
// show as the day before west of UTC. A range's open end reads "open" (apiError.ts sends it as "").
// format.ts imports this module too, which is safe: neither uses the other until something is
// formatted, long after both have loaded.
i18n.services.formatter?.add("day", (value: unknown) =>
  value == null || value === "" ? i18n.t("common.openDay") : formatDate(parseDay(String(value)), "monthDayYear"),
);
