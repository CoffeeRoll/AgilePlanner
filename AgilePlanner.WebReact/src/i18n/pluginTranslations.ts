import type { BackendModule, ReadCallback, ResourceKey } from "i18next";
import { DEFAULT_LOCALE } from "./negotiate";
import { PSEUDO_LOCALE, pseudoizeCatalog } from "./pseudo";

/**
 * Where each plugin's translations come from: an i18next backend that reads a plugin's catalog
 * into a namespace of its own (AgilePlanner.Plugins/Specs/Internationalization.md 2.1).
 *
 * Core's catalog is bundled into the app, and a plugin's cannot be: the plugin arrives after the
 * app is built. So a plugin's sentences load into a namespace named after its package id
 * (`AgilePlanner.Plugins.Triage`), from the `locales/<locale>.json` its package ships. A backend
 * rather than bundles added by hand, because a backend is what i18next calls when the language
 * changes: the new language's files load before anything renders in it, and a language a plugin
 * does not ship falls back to en-US, the way a missing core key does.
 */

/** One plugin's catalogs: each locale it ships, and how to read that file. */
export type PluginCatalogs = Readonly<Record<string, () => Promise<unknown>>>;

const catalogs = new Map<string, PluginCatalogs>();

/**
 * Tells the backend which plugins have catalogs, by namespace. Replaces what it knew, as the
 * plugin registry does, so loading the plugins twice does not leave two of anything.
 */
export function setPluginCatalogs(entries: ReadonlyMap<string, PluginCatalogs>): void {
  catalogs.clear();
  for (const [namespace, locales] of entries) catalogs.set(namespace, locales);
}

/** The namespaces with catalogs, which the loader has i18next load before it constructs plugins. */
export const pluginNamespaces = (): string[] => [...catalogs.keys()];

export const pluginCatalogBackend: BackendModule = {
  type: "backend",
  init() {},
  read(language: string, namespace: string, callback: ReadCallback) {
    // The pseudo-locale is en-US's words made strange, for a plugin's catalog as for core's.
    const pseudo = language === PSEUDO_LOCALE;
    const read = catalogs.get(namespace)?.[pseudo ? DEFAULT_LOCALE : language];
    if (!read) {
      // Core's own namespace is bundled, so this is a plugin without a catalog or a language the
      // plugin does not ship. Nothing, and i18next falls back to en-US.
      callback(null, {});
      return;
    }
    read().then(
      (catalog) => callback(null, (pseudo ? pseudoizeCatalog(catalog) : catalog) as ResourceKey),
      (error: unknown) => {
        // One plugin's unreadable file costs that plugin its translations, not the app its start:
        // its text falls back to the English the plugin itself passes.
        console.error(`Could not load the ${language} translations of ${namespace}.`, error);
        callback(null, {});
      },
    );
  },
};
