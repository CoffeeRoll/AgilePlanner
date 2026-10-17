import { renderToStaticMarkup } from "react-dom/server";
import { I18nextProvider, Trans } from "react-i18next";
import { describe, expect, it } from "vitest";
import { i18n } from "./index";

/**
 * A sentence with markup inside it goes through <Trans>, so a translation can move the bold part
 * where its own word order needs it. Rendered to a string, which needs no DOM.
 */
describe("Trans with the catalog", () => {
  const render = (count: number) =>
    renderToStaticMarkup(
      <I18nextProvider i18n={i18n}>
        <Trans i18nKey="planning.complete.returned" count={count} values={{ points: 8 }} components={{ b: <b /> }} />
      </I18nextProvider>,
    );

  it("keeps the bold part and picks the plural", () => {
    expect(render(1)).toBe("<b>1 unfinished item (8 pts)</b> will return to the backlog for re-planning.");
    expect(render(3)).toBe("<b>3 unfinished items (8 pts)</b> will return to the backlog for re-planning.");
  });

  /** A component mid-sentence: one that wraps the catalog's words, and one with none of its own. */
  it("puts a link or an icon where the sentence says", () => {
    const link = renderToStaticMarkup(
      <I18nextProvider i18n={i18n}>
        <Trans i18nKey="timeline.disabledAdmin" components={{ a: <a href="/settings" /> }} />
      </I18nextProvider>,
    );
    expect(link).toContain('Enable it under <a href="/settings">Settings');
    expect(link).toContain("Features</a>.");

    const icon = renderToStaticMarkup(
      <I18nextProvider i18n={i18n}>
        <Trans i18nKey="timeline.program.introAssign" components={{ icon: <i /> }} />
      </I18nextProvider>,
    );
    expect(icon).toContain(" <i></i> button to assign child-project epics");
  });

  /**
   * Only numbers are interpolated into a <Trans> string. Text that has to sit inside one, like a
   * card ref, is a self-closing tag whose component carries it as children, and React renders
   * children as text: even a ref that looks like markup stays text.
   */
  it("carries text inside the sentence as a tag's children, never as markup", () => {
    const html = renderToStaticMarkup(
      <I18nextProvider i18n={i18n}>
        <Trans
          i18nKey="transfer.import.willCreateRange"
          count={3}
          components={{ b: <b />, first: <span>AP-10</span>, last: <span>{"<b>AP-12</b>"}</span> }}
        />
      </I18nextProvider>,
    );
    expect(html).toBe("<b>3 tasks will be created</b> as <span>AP-10</span> to <span>&lt;b&gt;AP-12&lt;/b&gt;</span>.");
  });
});
