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
});
