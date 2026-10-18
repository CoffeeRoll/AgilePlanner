import { i18n } from "./i18n";

/**
 * Text core shows on a plugin's behalf: a settings field's label, the heading over a plugin's card
 * fields. Read from the plugin's own catalog when it has the key, and otherwise the English the
 * plugin declared, so nothing a plugin declares can show up blank
 * (AgilePlanner.Plugins/Specs/Internationalization.md 2.3).
 *
 * The keys are built from field keys, which are stored data and so already stable:
 * `settings.<field>.label`, `fields.<field>.placeholder`, `fields.title`.
 */
export function pluginText(namespace: string | null | undefined, key: string, english: string): string {
  // The casts here are because i18next's types know core's namespace only: a plugin's exists at
  // run time.
  if (!namespace || !i18n.exists(key, { ns: namespace } as never)) return english;
  return String(i18n.t(key as never, { ns: namespace } as never));
}

/**
 * One option of a plugin's select field, from the field's `options` object in the plugin's
 * catalog. Looked up in the object rather than by a key ending in the value, because the value is
 * the plugin's data, and a dot in it would split the key. Only the label is translated: the value
 * stored is still the one the plugin declared.
 */
export function pluginOptionText(namespace: string | null | undefined, optionsKey: string, value: string): string {
  if (!namespace) return value;
  const options: unknown = i18n.t(optionsKey as never, { ns: namespace, returnObjects: true } as never);
  const text = options !== null && typeof options === "object" ? (options as Record<string, unknown>)[value] : undefined;
  return typeof text === "string" ? text : value;
}
