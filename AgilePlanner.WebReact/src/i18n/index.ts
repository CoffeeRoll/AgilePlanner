import i18next from "i18next";
import { initReactI18next } from "react-i18next";
import enUS from "./locales/en-US.json";
import { DEFAULT_LOCALE } from "./negotiate";

/**
 * The app's i18next instance, and the one place the active locale is held.
 *
 * Everything locale-sensitive reads it from here: text through `t`, dates through `formatDate`,
 * and the page's `lang` attribute through the listener below. One owner is what keeps them from
 * disagreeing. Text in one language beside dates in another is the bug this work started from
 * (Specs/Internationalization.md 2.2).
 *
 * This module holds the locale. LocaleGate chooses it.
 */
export const i18n = i18next.createInstance();

// Registered before init, so init's own change sets `lang` on first load too. Guarded because
// tests import this under node, where there is no document.
i18n.on("languageChanged", (locale) => {
  if (typeof document !== "undefined") document.documentElement.lang = locale;
});

void i18n.use(initReactI18next).init({
  lng: DEFAULT_LOCALE,
  fallbackLng: DEFAULT_LOCALE,
  // Look up exactly the locale chosen. The default also tries the bare language ("en"), which
  // has no catalog of its own.
  load: "currentOnly",
  resources: { [DEFAULT_LOCALE]: { translation: enUS } },
  // React escapes what it renders. Escaping here as well would put "&amp;" on screen.
  interpolation: { escapeValue: false },
  // The catalog is bundled, so there is nothing to wait for, and the first render has it.
  initAsync: false,
});
