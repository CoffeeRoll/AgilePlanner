import { createContext, createElement, useContext, type ReactElement, type ReactNode } from "react";
import { Trans as I18nextTrans, useTranslation as useI18nextTranslation } from "react-i18next";
import type { PluginTranslate } from "./contract";

/**
 * Whose plugin is rendering: its package id, which names the namespace its sentences live in.
 *
 * Set by the host around every component a plugin contributes (plugin-registry.ts), so a plugin's
 * component never names its own plugin, and a component one plugin contributes to another's page
 * still reads its own catalog. Not exported to plugins: they read their namespace through
 * useTranslation and Trans, and have no business setting one.
 */
export const PluginNamespace = createContext<string | null>(null);

function useNamespace(caller: string): string {
  const namespace = useContext(PluginNamespace);
  if (namespace === null) {
    // The host renders every plugin component inside its scope, so this is a component rendered
    // some other way. Saying so beats showing the reader keys.
    throw new Error(`${caller} was called outside a plugin's component, so there is no plugin catalog to read.`);
  }
  return namespace;
}

/**
 * Sentences from this plugin's own catalog, for a component: the `useTranslation` core's pages
 * use, bound to the plugin's namespace. It re-renders when the reader changes language, and its
 * `t` has everything core's has: plurals from a `count`, nesting, and the `lowercase` and `day`
 * formatters.
 *
 * The language comes back with it, but not the i18next instance behind it: a plugin reads the
 * language, and the reader chooses it.
 */
export function useTranslation(): { t: PluginTranslate; locale: string } {
  const namespace = useNamespace("useTranslation");
  const { t, i18n } = useI18nextTranslation(namespace as never, { useSuspense: false });
  return { t: t as unknown as PluginTranslate, locale: i18n.language };
}

/** What Trans takes: react-i18next's own props, less the ones that would pick another catalog. */
export interface TransProps {
  i18nKey: string;
  /** Numbers for the sentence's placeholders. Text goes in as a component's children instead. */
  values?: Record<string, unknown>;
  /** Picks the plural form, as in `t`. */
  count?: number;
  components?: readonly ReactElement[] | Readonly<Record<string, ReactElement>>;
  children?: ReactNode;
}

/**
 * A sentence with markup inside it, from this plugin's catalog: core's own `Trans`, bound to the
 * plugin's namespace, so a plugin can lay out a sentence exactly as core can.
 *
 * Core's rules come with it. Text from data goes in as a self-closing tag whose component carries
 * it as children, never through `values`, so React escapes it; and no tag is named after an element
 * HTML keeps empty (`link`, `img`, `br`), which would put the words after it instead of inside.
 */
export function Trans(props: TransProps): ReactElement {
  const namespace = useNamespace("Trans");
  return createElement(I18nextTrans, { ...(props as object), ns: namespace } as never);
}
