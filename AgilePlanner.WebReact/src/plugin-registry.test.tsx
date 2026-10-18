import { renderToStaticMarkup } from "react-dom/server";
import { beforeAll, describe, expect, it } from "vitest";
import { Trans, useTranslation, type FrontendPluginFactory } from "@agileplanner/plugin-sdk";
import { apiErrorMessage } from "./apiError";
import { i18n } from "./i18n";
import { setPluginCatalogs } from "./i18n/pluginTranslations";
import { hostFor } from "./plugin-loader";
import { labelOf, pluginNavItems, pluginRoutes, registerPlugins, slotContributions } from "./plugin-registry";

/**
 * A plugin translated end to end, the way a third party would write one: its catalog loaded the
 * way the loader loads it, constructed with the host the loader gives it, and registered.
 * (AgilePlanner.Plugins/Specs/Internationalization.md, phase 1: proven on a test plugin.)
 */
const POKER = "Test.Plugins.Poker";
const WIKI = "Test.Plugins.Wiki";

const pokerCatalog = {
  nav: { title: "Planning poker" },
  page: {
    heading: "Estimate together",
    voted_one: "<b>{{count}} vote</b> is in.",
    voted_other: "<b>{{count}} votes</b> are in.",
  },
  errors: { sessionNotOpen: "The session isn't open yet." },
};
const wikiCatalog = { panel: { title: "Linked wiki page" } };

function PokerPage() {
  const { t } = useTranslation();
  return (
    <section>
      <h1>{t("page.heading")}</h1>
      <Trans i18nKey="page.voted" count={3} components={{ b: <b /> }} />
      {slotContributions("poker:panel").map(({ key, Component }) => (
        <Component key={key} />
      ))}
    </section>
  );
}

function WikiPanel() {
  const { t } = useTranslation();
  return <aside>{t("panel.title")}</aside>;
}

const poker: FrontendPluginFactory = (host) => ({
  key: "poker",
  navItems: [{ label: () => host.t("nav.title"), icon: <span />, path: "/poker", order: 50 }],
  routes: [{ path: "/poker", Component: PokerPage }],
});

const wiki: FrontendPluginFactory = () => ({
  key: "wiki",
  slots: [{ slot: "poker:panel", Component: WikiPanel }],
});

describe("a translated plugin", () => {
  beforeAll(async () => {
    setPluginCatalogs(
      new Map([
        [POKER, { "en-US": async () => pokerCatalog }],
        [WIKI, { "en-US": async () => wikiCatalog }],
      ]),
    );
    await i18n.loadNamespaces([POKER, WIKI]);
    registerPlugins([
      { plugin: poker(hostFor("poker", POKER)), namespace: POKER },
      { plugin: wiki(hostFor("wiki", WIKI)), namespace: WIKI },
    ]);
  });

  it("labels its menu item from its own catalog, when the menu renders", () => {
    expect(labelOf(pluginNavItems[0].label)).toBe("Planning poker");
  });

  it("writes its page from its own catalog, plurals and markup included", () => {
    const Page = pluginRoutes[0].Component;
    const html = renderToStaticMarkup(<Page />);

    expect(html).toContain("<h1>Estimate together</h1>");
    expect(html).toContain("<b>3 votes</b> are in.");
  });

  /** The scope belongs to the component, not to the page it lands on. */
  it("keeps its own catalog for what it contributes to another plugin's page", () => {
    const Page = pluginRoutes[0].Component;

    expect(renderToStaticMarkup(<Page />)).toContain("<aside>Linked wiki page</aside>");
  });

  it("is told the reader's language", () => {
    expect(hostFor("poker", POKER).locale).toBe(i18n.language);
  });

  it("has its refusals read from its own catalog", () => {
    const refusal = { status: 400, data: { code: `${POKER}:sessionNotOpen`, args: {}, detail: "English." } };

    expect(apiErrorMessage(refusal)).toBe("The session isn't open yet.");
  });

  it("says so when a plugin's text is read outside a plugin's component", () => {
    expect(() => renderToStaticMarkup(<WikiPanel />)).toThrow(/outside a plugin's component/);
  });
});
