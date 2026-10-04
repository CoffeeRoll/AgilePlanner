/**
 * The published `@agileplanner/plugin-sdk` has no runtime of its own — this stub is what ships
 * as its JavaScript, and executing it means something went wrong.
 *
 * The SDK is a HOST-PROVIDED RUNTIME (Specs/FrontendPlugins.md). A plugin compiles against the
 * package's types, marks the specifier external, and the browser resolves it through the host's
 * import map to `/shared/agileplanner-plugin-sdk.js` — the app's own live instance, with the app's
 * store, the app's `api` slice and the app's plugin registry already attached.
 *
 * Shipping a real implementation here would be actively harmful: a plugin that bundled it would
 * get a second `api` slice wired to no store, and components whose registry is empty. So the
 * package ships this instead, and says so loudly rather than half-working.
 */
const message =
  "@agileplanner/plugin-sdk has no standalone runtime — the host provides it at runtime through " +
  "its import map. Seeing this means the module was BUNDLED instead of left external. Check that " +
  "your Vite config uses agilePlannerPlugin() from '@agileplanner/plugin-sdk/build', which marks " +
  "it external for you.";

throw new Error(message);
