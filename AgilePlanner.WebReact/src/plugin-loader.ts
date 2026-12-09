import type { FrontendPluginFactory, PluginHost } from "@agileplanner/plugin-sdk";
import { SDK_MAJOR } from "@agileplanner/plugin-sdk";
import { config } from "./config";
import { i18n } from "./i18n";
import { pluginNamespaces, setPluginCatalogs, type PluginCatalogs } from "./i18n/pluginTranslations";
import { registerPlugins, type RegisteredPlugin } from "./plugin-registry";
import { fetchPastRateLimit } from "./rateLimit";

/**
 * Finds the frontend plugins and constructs them, before the app renders.
 *
 * Two discovery paths, for one honest reason: in development a plugin is source in the workspace
 * and Vite can compile it with hot reload, while in production it is a bundle that arrived
 * separately and may have been installed after the app was built. Making development go through
 * the network path would mean building four plugins before every `npm run dev`.
 *
 * The seam is narrow on purpose - both paths produce the same `RegisteredPlugin[]` and hand it to
 * the same registry, so nothing downstream can tell them apart.
 *
 * Both load every plugin's translations first, for the reader's language, so a factory's `host.t`
 * and a plugin's first render already have their words
 * (AgilePlanner.Plugins/Specs/Internationalization.md 2.1).
 */

/** What the server says about one installed plugin (FrontendPluginDto). */
interface FrontendPluginManifest {
  id: string;
  /** The plugin's package id, which names the namespace its translations load into. */
  package: string;
  entry: string;
  integrity: string;
  sdk: string;
  version: string;
}

/** Where one plugin's translations are (PluginTranslationsDto). */
interface PluginTranslationsManifest {
  package: string;
  locales: Record<string, string>;
}

/**
 * Whether this app can run a plugin built against `range`.
 *
 * Majors only, and only the shape the build writes ("^1"). A plugin built for an SDK the app no
 * longer speaks must be refused HERE, with its id and both versions named - the alternative is a
 * TypeError from inside the plugin's own render, attributed to the plugin.
 *
 * Exported for its test. It is two lines, but they are the gate every plugin passes through:
 * too strict and nothing loads, too loose and an incompatible plugin runs anyway.
 */
export function sdkIsCompatible(range: string): boolean {
  // "^1" is what the build writes; "1" and "~1" are what a person writes by hand, and all three
  // mean the same major. Anything else is refused rather than guessed at.
  const major = /^[\^~]?(\d+)$/.exec(range.trim())?.[1];
  return major !== undefined && Number(major) === SDK_MAJOR;
}

/**
 * The handle a plugin is constructed with, scoped to it: its id, the reader's language, and the
 * sentences of its own catalog. Exported for its test.
 */
export function hostFor(id: string, namespace: string): PluginHost {
  return {
    id,
    // A getter, because the reader can change language after the plugin is constructed.
    get locale() {
      return i18n.language;
    },
    t: (key, values) => String(i18n.t(key as never, { ...values, ns: namespace } as never)),
  };
}

/** Constructs a plugin from its module, or explains why it could not. */
function construct(id: string, namespace: string, module: unknown, source: string): RegisteredPlugin | null {
  const factory = (module as { default?: FrontendPluginFactory } | null)?.default;
  if (typeof factory !== "function") {
    console.error(`Plugin ${source} does not default-export a factory; skipping.`);
    return null;
  }
  try {
    // The host handle is scoped to the plugin, and its id comes from the manifest in production
    // and the directory name in development - the same string either way.
    return { plugin: factory(hostFor(id, namespace)), namespace };
  } catch (error) {
    console.error(`Plugin ${source} threw while constructing; skipping.`, error);
    return null;
  }
}

/**
 * Hands the plugins' catalogs to i18next and loads them for the reader's language. Later
 * languages load when the reader picks one (i18n/pluginTranslations.ts).
 */
async function loadTranslations(catalogs: ReadonlyMap<string, PluginCatalogs>): Promise<void> {
  setPluginCatalogs(catalogs);
  if (catalogs.size > 0) {
    await i18n.loadNamespaces(pluginNamespaces());
  }
}

/** The plugin directory a workspace path is in: `gitea` for `.../AgilePlanner.Plugins/gitea/...`. */
const workspaceDirectory = (path: string) => /AgilePlanner\.Plugins\/([^/]+)\//.exec(path)?.[1] ?? path;

/**
 * Development: plugin sources in the workspace, compiled by Vite.
 *
 * Plugins live in a SIBLING REPOSITORY, so finding them reaches outside core - deliberately, and
 * only in workspace-plugins.ts. It is development convenience: `npm run dev` compiles plugin
 * sources with hot reload if that checkout is present, and finds nothing if it is not, which is a
 * working app with no plugins rather than a broken one.
 *
 * Production never takes this path, and never carries it either. `import.meta.env.DEV` is
 * statically false in a production build, so the branch calling this function is eliminated, and
 * the dynamic import below with it. That is what keeps a development convenience from becoming a
 * build dependency on a sibling checkout. Eliminating a function does not drop the static imports
 * an eager glob in it compiles to, which is why the import is dynamic: see workspace-plugins.ts.
 */
async function loadFromWorkspace(): Promise<RegisteredPlugin[]> {
  const workspace = await import("./workspace-plugins").catch((error: unknown) => {
    // Every plugin entry is imported with that module, so one that throws at its top level fails
    // them all. main.tsx relies on the loader never rejecting, so the app starts without plugins.
    console.error("Could not import the workspace plugins; continuing without them.", error);
    return null;
  });
  if (workspace === null) {
    return [];
  }
  const { entries, projectFiles, localeFiles } = workspace;

  const packageOf = new Map(
    projectFiles.map((path) => [workspaceDirectory(path), /([^/]+)\.csproj$/.exec(path)?.[1] ?? path]),
  );

  const catalogs = new Map<string, Record<string, () => Promise<unknown>>>();
  for (const [path, read] of Object.entries(localeFiles)) {
    const namespace = packageOf.get(workspaceDirectory(path));
    const locale = /([^/]+)\.json$/.exec(path)?.[1];
    if (namespace && locale) catalogs.set(namespace, { ...catalogs.get(namespace), [locale]: read });
  }
  await loadTranslations(catalogs);

  return Object.keys(entries)
    .sort() // deterministic plugin (and therefore hook) order
    .map((path) => {
      const directory = workspaceDirectory(path);
      const id = directory.toLowerCase();
      return construct(id, packageOf.get(directory) ?? id, entries[path], path);
    })
    .filter((p): p is RegisteredPlugin => p !== null);
}

/**
 * Production: which plugins ship translations, and where.
 *
 * Its own list rather than a field of the frontend one, because a plugin with no frontend can
 * still have words the host shows for it: Triage's card fields.
 */
async function fetchTranslations(): Promise<Map<string, PluginCatalogs>> {
  const catalogs = new Map<string, PluginCatalogs>();
  try {
    const response = await fetchPastRateLimit(`${config.apiUrl}/api/v1/plugins/translations`);
    if (!response.ok) {
      console.error(`Could not list plugin translations (HTTP ${response.status}); plugins will show their English.`);
      return catalogs;
    }
    for (const entry of (await response.json()) as PluginTranslationsManifest[]) {
      const locales = Object.entries(entry.locales).map(([locale, url]) => [locale, () => fetchJson(`${config.apiUrl}${url}`)]);
      catalogs.set(entry.package, Object.fromEntries(locales));
    }
  } catch (error) {
    // Offline, or the API is down: the plugins, if they load at all, show their English.
    console.error("Could not list plugin translations; plugins will show their English.", error);
  }
  return catalogs;
}

async function fetchJson(url: string): Promise<unknown> {
  const response = await fetchPastRateLimit(url);
  if (!response.ok) {
    throw new Error(`HTTP ${response.status} for ${url}`);
  }
  return response.json();
}

/**
 * Production: ask the server what is installed, then import each bundle.
 *
 * Imports run in parallel and are settled individually, because one plugin that 404s or throws on
 * import must cost only itself. The app has to render either way.
 */
async function loadFromServer(): Promise<RegisteredPlugin[]> {
  // Asked for at once, beside the plugin list, so the two round trips overlap.
  const translations = fetchTranslations();

  let manifests: FrontendPluginManifest[];
  try {
    // Past the rate limiter, as every call the store makes is: asked for before anyone signs in, it
    // counts against the address's smaller allowance, and a refusal here would start the app with
    // no plugins and no word of why.
    const response = await fetchPastRateLimit(`${config.apiUrl}/api/v1/plugins/frontend`);
    if (!response.ok) {
      console.error(`Could not list plugins (HTTP ${response.status}); continuing without them.`);
      return [];
    }
    manifests = (await response.json()) as FrontendPluginManifest[];
  } catch (error) {
    // Offline, or the API is down. The app itself is precached and still works.
    console.error("Could not list plugins; continuing without them.", error);
    return [];
  }

  // Before any plugin is constructed. It covers the plugins with no frontend as well, whose words
  // the host shows for them.
  await loadTranslations(await translations);

  const loaded = await Promise.all(
    manifests.map(async (manifest) => {
      if (!sdkIsCompatible(manifest.sdk)) {
        console.error(
          `Plugin "${manifest.id}" ${manifest.version} was built for plugin-sdk ${manifest.sdk}, ` +
            `but this app provides ${SDK_MAJOR}. Skipping it.`,
        );
        return null;
      }
      try {
        // @vite-ignore: the URL is only known at runtime, which is the entire point - Vite must
        // not try to resolve or bundle it.
        const module: unknown = await import(/* @vite-ignore */ `${config.apiUrl}${manifest.entry}`);
        return construct(manifest.id, manifest.package || manifest.id, module, manifest.id);
      } catch (error) {
        console.error(`Plugin "${manifest.id}" failed to load; skipping.`, error);
        return null;
      }
    }),
  );

  // Sorted by key so plugin (and therefore hook) order does not depend on how fast each downloaded.
  return loaded
    .filter((p): p is RegisteredPlugin => p !== null)
    .sort((a, b) => a.plugin.key.localeCompare(b.plugin.key));
}

/**
 * Loads the plugins and publishes them to the registry. Resolves even when everything failed:
 * plugins are additive, and an app that will not start because a plugin is unreachable is worse
 * than an app without that plugin.
 */
export async function loadPlugins(): Promise<void> {
  registerPlugins(import.meta.env.DEV ? await loadFromWorkspace() : await loadFromServer());
}
