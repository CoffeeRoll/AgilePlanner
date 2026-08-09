import type { FrontendPlugin, FrontendPluginFactory } from "@agileplanner/plugin-sdk";
import { SDK_MAJOR } from "@agileplanner/plugin-sdk";
import { config } from "./config";
import { registerPlugins } from "./plugin-registry";

/**
 * Finds the frontend plugins and constructs them, before the app renders.
 *
 * Two discovery paths, for one honest reason: in development a plugin is source in the workspace
 * and Vite can compile it with hot reload, while in production it is a bundle that arrived
 * separately and may have been installed after the app was built. Making development go through
 * the network path would mean building four plugins before every `npm run dev`.
 *
 * The seam is narrow on purpose — both paths produce the same `FrontendPlugin[]` and hand it to
 * the same registry, so nothing downstream can tell them apart.
 */

/** What the server says about one installed plugin (FrontendPluginDto). */
interface FrontendPluginManifest {
  id: string;
  entry: string;
  integrity: string;
  sdk: string;
  version: string;
}

/**
 * Whether this app can run a plugin built against `range`.
 *
 * Majors only, and only the shape the build writes ("^1"). A plugin built for an SDK the app no
 * longer speaks must be refused HERE, with its id and both versions named — the alternative is a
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

/** Constructs a plugin from its module, or explains why it could not. */
function construct(id: string, module: unknown, source: string): FrontendPlugin | null {
  const factory = (module as { default?: FrontendPluginFactory } | null)?.default;
  if (typeof factory !== "function") {
    console.error(`Plugin ${source} does not default-export a factory; skipping.`);
    return null;
  }
  try {
    // The host handle is scoped to the plugin, and its id comes from the manifest in production
    // and the directory name in development — the same string either way.
    return factory({ id });
  } catch (error) {
    console.error(`Plugin ${source} threw while constructing; skipping.`, error);
    return null;
  }
}

/**
 * Development: plugin sources in the workspace, compiled by Vite.
 *
 * `import.meta.env.DEV` is statically true or false, so this whole branch — and with it every
 * plugin's source — is eliminated from a production build. That elimination is what keeps a
 * development convenience from becoming a build dependency on a sibling checkout.
 */
function loadFromWorkspace(): FrontendPlugin[] {
  // Plugins live in a SIBLING REPOSITORY now, so this reaches outside core — deliberately, and
  // only here. It is development convenience: `npm run dev` compiles plugin sources with hot
  // reload if that checkout is present, and finds nothing if it is not, which is a working app
  // with no plugins rather than a broken one. Production never takes this path.
  const modules = import.meta.glob<{ default: FrontendPluginFactory }>(
    "../../../AgilePlanner.Plugins/*/web/src/index.tsx",
    { eager: true },
  );

  return Object.keys(modules)
    .sort() // deterministic plugin (and therefore hook) order
    .map((path) => {
      const id = /AgilePlanner\.Plugins\/([^/]+)\/web\//.exec(path)?.[1].toLowerCase() ?? path;
      return construct(id, modules[path], path);
    })
    .filter((p): p is FrontendPlugin => p !== null);
}

/**
 * Production: ask the server what is installed, then import each bundle.
 *
 * Imports run in parallel and are settled individually, because one plugin that 404s or throws on
 * import must cost only itself. The app has to render either way.
 */
async function loadFromServer(): Promise<FrontendPlugin[]> {
  let manifests: FrontendPluginManifest[];
  try {
    const response = await fetch(`${config.apiUrl}/api/v1/plugins/frontend`);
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
        // @vite-ignore: the URL is only known at runtime, which is the entire point — Vite must
        // not try to resolve or bundle it.
        const module: unknown = await import(/* @vite-ignore */ `${config.apiUrl}${manifest.entry}`);
        return construct(manifest.id, module, manifest.id);
      } catch (error) {
        console.error(`Plugin "${manifest.id}" failed to load; skipping.`, error);
        return null;
      }
    }),
  );

  // Sorted by id so plugin (and therefore hook) order does not depend on how fast each downloaded.
  return loaded
    .filter((p): p is FrontendPlugin => p !== null)
    .sort((a, b) => a.key.localeCompare(b.key));
}

/**
 * Loads the plugins and publishes them to the registry. Resolves even when everything failed:
 * plugins are additive, and an app that will not start because a plugin is unreachable is worse
 * than an app without that plugin.
 */
export async function loadPlugins(): Promise<void> {
  registerPlugins(import.meta.env.DEV ? loadFromWorkspace() : await loadFromServer());
}
