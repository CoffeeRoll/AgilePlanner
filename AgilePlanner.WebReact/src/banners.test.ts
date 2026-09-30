import { describe, expect, it } from "vitest";
import {
  activeProjectId,
  bannerBackground,
  dismissBanner,
  externalLinkProps,
  hasContent,
  isDismissed,
  isHexColor,
  isInternalHref,
  moveBanner,
  pruneDismissals,
  segmentColor,
  visibleBanners,
} from "./banners";
import type { BannerDto, BannerSegmentDto } from "./types";

/**
 * Banner rendering decisions (AP-24).
 *
 * The server decides what a banner may contain and refuses the rest; this covers the half that
 * happens afterwards, in the browser, where the same value can still be rendered two different
 * ways. Both directions are wrong in ways nobody reports as a bug: an internal path opened as an
 * external link reloads the app and loses unsaved work, and an external URL routed internally
 * lands on a route that does not exist.
 */

const segment = (over: Partial<BannerSegmentDto> = {}): BannerSegmentDto => ({
  text: "Maintenance on Saturday",
  ...over,
});

describe("isInternalHref", () => {
  it("routes app paths internally", () => {
    expect(isInternalHref("/projects")).toBe(true);
    expect(isInternalHref("/projects/1/board")).toBe(true);
  });

  it("does not route absolute URLs internally", () => {
    expect(isInternalHref("https://example.com")).toBe(false);
    expect(isInternalHref("http://example.com")).toBe(false);
  });

  it("does not treat a protocol-relative URL as an app path", () => {
    // The whole trap in one case: it begins with a slash, so a naive check calls it internal,
    // and it points at somebody else's origin. The server refuses to store one; this agrees, so
    // the rule holds whichever layer happens to run.
    expect(isInternalHref("//evil.example.com/path")).toBe(false);
  });
});

describe("externalLinkProps", () => {
  it("severs the opener on external links", () => {
    // Without noopener the opened page can navigate this one through window.opener. Administrators
    // author these, but that is not a reason to hand out a window handle.
    const props = externalLinkProps();
    expect(props.rel).toContain("noopener");
    expect(props.rel).toContain("noreferrer");
    expect(props.target).toBe("_blank");
  });
});

describe("bannerBackground", () => {
  it("survives a colour being typed one character at a time", () => {
    // THE REGRESSION. The colour field is bound live, so its value passes through "#" on the way
    // to "#c62828". MUI's getContrastText throws on "#", and a throw during render unmounted the
    // whole app: typing the first character of any colour blanked the entire page.
    for (const partial of ["#", "", "   ", "#ggg", "red", "rgb(255,0,0)"]) {
      expect(bannerBackground(partial, "#ffffff")).toBe("#ffffff");
    }
  });

  it("uses a complete hex colour once there is one", () => {
    expect(bannerBackground("#c62828", "#ffffff")).toBe("#c62828");
    expect(bannerBackground("#fff", "#ffffff")).toBe("#fff");
    expect(bannerBackground("  #fff  ", "#ffffff")).toBe("#fff");
  });

  it("agrees with the server about what a colour is", () => {
    // Same shape the service enforces on save, so a value cannot render one way and be refused
    // when it is stored.
    expect(isHexColor("#c62828")).toBe(true);
    expect(isHexColor("#FFF")).toBe(true);
    expect(isHexColor("#fff; background-image: url(x)")).toBe(false);
    expect(isHexColor(null)).toBe(false);
  });
});

describe("segmentColor", () => {
  it("prefers the segment's own colour", () => {
    expect(segmentColor(segment({ color: "#c62828" }), "#000")).toBe("#c62828");
  });

  it("falls back when no colour was chosen", () => {
    expect(segmentColor(segment(), "#111")).toBe("#111");
    expect(segmentColor(segment({ color: null }), "#111")).toBe("#111");
  });

  it("falls back for anything that is not a hex colour", () => {
    // Including the half-typed values the editor produces, which would otherwise reach CSS as a
    // declaration with no usable value.
    for (const bad of ["", "   ", "#", "red", "rgb(0,0,0)"]) {
      expect(segmentColor(segment({ color: bad }), "#111")).toBe("#111");
    }
  });
});

describe("activeProjectId", () => {
  it("finds the project on any page inside one", () => {
    expect(activeProjectId("/projects/12")).toBe(12);
    expect(activeProjectId("/projects/12/board")).toBe(12);
    expect(activeProjectId("/projects/12/settings")).toBe(12);
    expect(activeProjectId("/projects/12/sprints/3")).toBe(12);
  });

  it("finds none outside a project", () => {
    // The dashboard is the case that matters: no project is in view, so no project's notices are.
    expect(activeProjectId("/")).toBeNull();
    expect(activeProjectId("/projects")).toBeNull();
    expect(activeProjectId("/search")).toBeNull();
  });

  it("only matches at the start of the path", () => {
    // An unanchored match would pick a project out of any path that merely mentions one, and
    // show its banners on a page that has nothing to do with it.
    expect(activeProjectId("/plugins/projects/5")).toBeNull();
    expect(activeProjectId("/foo/projects/5/board")).toBeNull();
  });

  it("refuses anything that is not a real project id", () => {
    expect(activeProjectId("/projects/abc")).toBeNull();
    expect(activeProjectId("/projects/0")).toBeNull();
    expect(activeProjectId("/projects/-1")).toBeNull();
  });
});

describe("dismissals", () => {
  const banner = (over: Partial<BannerDto> = {}): BannerDto => ({
    id: 1,
    segments: [{ text: "Notice" }],
    isActive: true,
    isDismissible: true,
    sortOrder: 0,
    createdAt: "2026-09-28T10:00:00Z",
    updatedAt: "2026-09-28T10:00:00Z",
    createdByName: "admin",
    ...over,
  });

  it("hides only the exact version that was dismissed", () => {
    const b = banner();
    const dismissed = dismissBanner({}, b);

    expect(isDismissed(b, dismissed)).toBe(true);
    // The same banner after an administrator edits it. Storing WHICH VERSION was hidden is what
    // makes this reappear, with nothing server-side to clear and nothing to remember to clear.
    expect(isDismissed(banner({ updatedAt: "2026-09-28T11:00:00Z" }), dismissed)).toBe(false);
  });

  it("never hides a banner that is not dismissible, whatever is stored", () => {
    // The guard that must not depend on stored state being well formed. This is a file on the
    // reader's own machine, and the one banner that must always be seen is exactly the one worth
    // hiding by hand.
    const pinned = banner({ isDismissible: false });
    const tampered = { "1": pinned.updatedAt };

    expect(visibleBanners([pinned], tampered)).toEqual([pinned]);
  });

  it("hides a dismissed banner and leaves the others", () => {
    const hidden = banner({ id: 1 });
    const shown = banner({ id: 2 });
    const dismissed = dismissBanner({}, hidden);

    expect(visibleBanners([hidden, shown], dismissed)).toEqual([shown]);
  });

  it("forgets banners that no longer exist", () => {
    // Otherwise the map grows for the life of the browser as banners come and go.
    const live = banner({ id: 2 });
    const stale = { "1": "whenever", "2": live.updatedAt };

    expect(pruneDismissals(stale, [live])).toEqual({ "2": live.updatedAt });
  });

  it("survives storage that returns nothing", () => {
    // readJsonPref falls back to {} when site data is blocked or cleared, and the strip has to
    // render rather than fail for a reader whose only mistake was browsing privately.
    expect(visibleBanners([banner()], {})).toHaveLength(1);
  });
});

describe("moveBanner", () => {
  it("moves a banner down into the target's place", () => {
    expect(moveBanner([1, 2, 3], 1, 3)).toEqual([2, 3, 1]);
  });

  it("moves a banner up into the target's place", () => {
    // The direction the off-by-one hides in. Removing the dragged item first shifts every later
    // index down by one, so an implementation that reads the destination BEFORE removing is
    // correct going up and one short going down, or the reverse.
    expect(moveBanner([1, 2, 3], 3, 1)).toEqual([3, 1, 2]);
  });

  it("moves between neighbours in both directions", () => {
    expect(moveBanner([1, 2, 3], 1, 2)).toEqual([2, 1, 3]);
    expect(moveBanner([1, 2, 3], 2, 1)).toEqual([2, 1, 3]);
  });

  it("keeps every banner, so a drag can never lose one", () => {
    const before = [4, 7, 1, 9];
    const after = moveBanner(before, 7, 9);
    expect([...after].sort()).toEqual([...before].sort());
    expect(after).toHaveLength(before.length);
  });

  it("does nothing for a no-op or a stale drag", () => {
    // A banner somebody else deleted while the drag was in flight must not reshuffle the rest.
    expect(moveBanner([1, 2, 3], 2, 2)).toEqual([1, 2, 3]);
    expect(moveBanner([1, 2, 3], 99, 2)).toEqual([1, 2, 3]);
    expect(moveBanner([1, 2, 3], 2, 99)).toEqual([1, 2, 3]);
  });
});

describe("hasContent", () => {
  it("drops an untouched row but keeps a space somebody typed", () => {
    // The distinction that makes spacing possible at all. Each segment is its own field, so the
    // gap between two of them has to be typed at the end of one or the start of the next. A
    // whitespace segment is a separator; only a truly empty one is a row nobody filled in.
    expect(hasContent(segment({ text: "" }))).toBe(false);
    expect(hasContent(segment({ text: " " }))).toBe(true);
    expect(hasContent(segment({ text: "Real" }))).toBe(true);
  });
});
