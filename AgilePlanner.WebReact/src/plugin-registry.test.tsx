import type { ReactElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { ThemeProvider, createTheme } from "@mui/material";
import { beforeAll, describe, expect, it } from "vitest";
import { Trans, useTranslation, type CardSlotContext, type FrontendPluginFactory } from "@agileplanner/plugin-sdk";
import { apiErrorMessage } from "./apiError";
import { i18n } from "./i18n";
import { setPluginCatalogs } from "./i18n/pluginTranslations";
import { hostFor } from "./plugin-loader";
import {
  cardActions,
  labelOf,
  pluginNavItems,
  pluginRoutes,
  registerPlugins,
  requirementTabs,
  slotContributions,
} from "./plugin-registry";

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

/**
 * A plugin that stays off phones (`hideOnPhone`, Specs/MobileLayout.md D12) renders nothing on a
 * phone and marks its menu items and pages for the host to leave off one. A plugin may instead
 * hide one page, and one that says nothing is left as it is.
 */
describe("a plugin that stays off phones", () => {
  /** The screen, as useIsPhone reads it when there is no window: a phone's or a desktop's. */
  const onScreen = (phone: boolean, node: ReactElement) =>
    renderToStaticMarkup(
      <ThemeProvider theme={createTheme({ components: { MuiUseMediaQuery: { defaultProps: { defaultMatches: phone } } } })}>
        {node}
      </ThemeProvider>,
    );

  const Panel = ({ text }: { text: string }) => <aside>{text}</aside>;
  const desk: FrontendPluginFactory = () => ({
    key: "desk",
    hideOnPhone: true,
    navItems: [{ label: "Desk", icon: <span />, path: "/desk", order: 60 }],
    routes: [{ path: "/desk", Component: () => <p>desk</p> }],
    slots: [{ slot: "test:panel", Component: () => <Panel text="desk panel" /> }],
    CardAction: () => <button>Desk action</button>,
    requirementTab: {
      id: "desk",
      label: "Desk view",
      usePresence: () => ({ show: true, preferred: true }),
      View: () => <p>desk view</p>,
    },
  });
  const partly: FrontendPluginFactory = () => ({
    key: "partly",
    navItems: [
      { label: "Partly desk", icon: <span />, path: "/partly-desk", order: 70, hideOnPhone: true },
      { label: "Partly", icon: <span />, path: "/partly", order: 80 },
    ],
    routes: [
      { path: "/partly-desk", Component: () => <p>partly desk</p>, hideOnPhone: true },
      { path: "/partly", Component: () => <p>partly</p> },
    ],
    slots: [{ slot: "test:panel", Component: () => <Panel text="partly panel" /> }],
  });

  beforeAll(() => {
    registerPlugins([
      { plugin: desk(hostFor("desk", "Test.Plugins.Desk")), namespace: "Test.Plugins.Desk" },
      { plugin: partly(hostFor("partly", "Test.Plugins.Partly")), namespace: "Test.Plugins.Partly" },
    ]);
  });

  const panels = (phone: boolean) =>
    onScreen(
      phone,
      <>
        {slotContributions("test:panel").map(({ key, Component }) => (
          <Component key={key} />
        ))}
      </>,
    );

  it("marks every menu item and page of its own, and only the ones a plugin marks alone", () => {
    expect(pluginNavItems.map((i) => [i.path, !!i.hideOnPhone])).toEqual([
      ["/desk", true],
      ["/partly-desk", true],
      ["/partly", false],
    ]);
    expect(pluginRoutes.map((r) => [r.path, !!r.hideOnPhone])).toEqual([
      ["/desk", true],
      ["/partly-desk", true],
      ["/partly", false],
    ]);
  });

  it("renders its slot contributions and card action on a desktop", () => {
    const Action = cardActions[0].Action;

    expect(panels(false)).toBe("<aside>desk panel</aside><aside>partly panel</aside>");
    expect(onScreen(false, <Action {...({} as CardSlotContext)} />)).toBe("<button>Desk action</button>");
  });

  it("renders none of them on a phone, where a plugin that says nothing keeps its own", () => {
    const Action = cardActions[0].Action;

    expect(panels(true)).toBe("<aside>partly panel</aside>");
    expect(onScreen(true, <Action {...({} as CardSlotContext)} />)).toBe("");
  });

  it("offers its requirement view on a desktop and not on a phone", () => {
    const [tab] = requirementTabs;
    const Presence = ({ ctx }: { ctx: Parameters<typeof tab.usePresence>[0] }) => <>{String(tab.usePresence(ctx).show)}</>;
    const ctx = {} as Parameters<typeof tab.usePresence>[0];

    expect(onScreen(false, <Presence ctx={ctx} />)).toBe("true");
    expect(onScreen(true, <Presence ctx={ctx} />)).toBe("false");
  });
});
